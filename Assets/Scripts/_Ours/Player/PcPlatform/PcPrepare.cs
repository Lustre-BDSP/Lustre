#if !SWITCH
// PC platform layer: turning the player's own game data into the data folder (PcData).
//
// Input: the extracted, decrypted ExeFS + RomFS of Pokemon Brilliant Diamond or Shining Pearl with the v1.3.0 update applied (the
// folder holding exefs/ + romfs/; the RomFS also as romfs/Data, romfs, Data, or a folder one level above). The ExeFS is for the
// code generator (docs/PLAYER_PACKAGING.md 1a): on the desktops (CoreCLR) the game's code is generated from it and the RomFS's
// metadata, checked, grafted into the player's game assembly and installed (PcGenerate) before the data conversion - the
// interactive first start then restarts into it. The same two folders in one .nup file (NupFile, an open format without encryption), or behind a
// phone's own chooser (PcChosenCopy), are read where they lie (MountedCopy). Lustre decrypts nothing: an .nsp / .xci is refused with what
// Lustre needs instead, not how to get it (wording: PLAYER_PACKAGING.md 1b). The version check uses the setup's fingerprints
// (globalgamemanagers, Dpr.bin of BDSP v1.3.0, one set per edition). The editions share their game data (PcEdition): when the data
// folder is converted already, the other edition's RomFS adds only its movies.
// Output (PcData.Root): AssetAssistant/ (every bundle the player uses, converted by PcConvert.BundleConverter, plus Dpr.bin),
// Audio/GeneratedSoundBanks/<Wwise platform>/ (the Switch banks, which Wwise's PC runtime plays as they are), Movie/, and
// last Lustre/data.json. A stopped conversion continues where it stopped (Lustre/progress.txt lists the finished bundles).
// Ships with the player (StreamingAssets/Lustre/converter/): shaders.pack, scripts.pack, bundles.txt - made from this
// player's own build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using PcConvert;
using UnityEngine;

namespace PcPlatform
{
    public sealed class PcPrepare
    {
        public enum Phase { Idle, Checking, Generating, Indexing, Converting, Copying, Done, Failed, Cancelled }

        // BDSP v1.3.0 (Switch): files every correct RomFS has byte-identical (setup/stages/check.py), per edition
        static readonly (string rel, string sha1, long size)[] Fingerprints =
        {
            ("globalgamemanagers", "761d0eacb7181b42079dabcf92187e2306496c33", 177356),
            ("StreamingAssets/AssetAssistant/Dpr.bin", "9c8159aa1aed650b9187d74b4e4d93d3174e7102", 5278300),
        };
        static readonly (string rel, string sha1, long size)[] PearlFingerprints =
        {
            ("globalgamemanagers", "5a0f60f87ecae0e4e48d2af851976a7a14cf06a3", 177356),
            ("StreamingAssets/AssetAssistant/Dpr.bin", "a78779e22470edf03bbcd4e56a840a544a648406", 5278300),
        };

        /// <summary>The checked RomFS is Shining Pearl (after Checking).</summary>
        public bool Pearl;
        /// <summary>The edition the copy has to be; null: either.</summary>
        public bool? WantPearl;
        /// <summary>It failed because of the copy that was picked, not because of this computer: another one is needed.</summary>
        public volatile bool WrongCopy;
        /// <summary>It failed because this phone does not give an app what making the game's code needs: a computer has to make the files.</summary>
        public volatile bool NeedsComputer;

        public volatile Phase Now = Phase.Idle;
        /// <summary>The phase a failure happened in (Checking: the input is not the right game data).</summary>
        public Phase FailedIn = Phase.Idle;
        public volatile string Status = "";
        public int Done, Total;
        volatile bool inGenerator;
        // the bundles by their size, by their number the bar would hardly move for the first minutes; the shader bundles are not among them
        Dictionary<string, long> sizes;
        long sizeTotal, sizeDone;
        IDisposable shaderStage;                 // (PcStageLog)
        int shadersLeft;                         // the shader bundles still at work: small files, but the longest work of all
        volatile ShaderCount shaderCount;
        readonly PcProgress bar = new PcProgress(PcTarget.Phone);

        /// <summary>How far the whole run is, 0 to 1. It never goes back (PcProgress).</summary>
        public double Share => bar.Share;
        /// <summary>The same in whole percents.</summary>
        public int Percent => (int)(bar.Share * 100);

        /// <summary>The game's shaders: how many are converted, and how many there are (0: not at it).</summary>
        public int ShadersDone => Now == Phase.Converting ? shaderCount?.Done ?? 0 : 0;
        public int ShadersTotal => Now == Phase.Converting ? shaderCount?.Total ?? 0 : 0;

        // the bundles, how far: the files by their size and the shaders by theirs, each for the time all workers together spend on them
        double FilesPart(double seconds, double fileSeconds, double shaderSeconds)
        {
            double files = sizeTotal > 0 ? Math.Clamp(Interlocked.Read(ref sizeDone) / (double)sizeTotal, 0, 1) : 1;
            double shaders = shaderCount?.Part(seconds, shaderSeconds * bar.Speed, PcProgress.ByTime) ?? 1;
            return (files * fileSeconds + shaders * shaderSeconds) / Math.Max(0.001, fileSeconds + shaderSeconds);
        }

        readonly System.Diagnostics.Stopwatch sinceStart = System.Diagnostics.Stopwatch.StartNew();
        /// <summary>Stop was asked for, but the work still goes on: the generator only stops at its end, a file once it is converted
        /// (for the biggest ones that is a minute).</summary>
        public bool Stopping => cancel && !Finished;
        /// <summary>... and the step now at work starts over at the next start.</summary>
        public bool StoppingAtEnd => cancel && inGenerator;
        /// <summary>Only the files with the game's shaders are left: few, and each takes minutes.</summary>
        public bool LastAreShaders => Now == Phase.Converting && shadersLeft > 0 && Total > 0 && Done >= Total;
        public readonly List<string> Errors = new List<string>();
        /// <summary>After Done: what the game has to do without (MissingParts.Text), to be read before it starts; null: nothing.</summary>
        public volatile string Notice;
        /// <summary>... or the opposite: the game was only checked, and is whole.</summary>
        public volatile bool Fine;
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> failed = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();   // the items of ForEach that threw
        volatile bool stopped;                  // ... one of them for a reason that is not the item's: a full drive, no memory
        public string DataFolder;                   // the RomFS Data folder found
        string outRoot;                          // the game's data file (PcConvert.PackFile), to the converter a folder
        PackFile Out => PackFiles.Mount(outRoot);
        readonly IShaderRewriter shaderRewriter;
        readonly int platform;
        readonly int clipsAs;                       // the platform number Unity loads bundles of here, where it refuses `platform`; else 0 (Staged)
        int workers;                             // (desktops: counted again when the conversion starts, Run)
        readonly bool gpuHasAstc;
        readonly bool gpuHasBc;            // false: BC textures -> ETC2 / EAC (Target)
        readonly string wwisePlatform, convDir;     // resolved on the main thread (Unity paths)
        volatile bool cancel;
        Thread thread;

        /// <summary>Call on the main thread (reads Unity's platform and GPU information). The shaders: the registered converter
        /// (ShaderRewriters.Default), else the uDPR shader pack.</summary>
        public PcPrepare(string outRoot) : this(outRoot, ShaderRewriters.Create()) { }

        /// <summary>Programmatic writer injection for owned developer checks. No player setting selects the incomplete runtime translator.</summary>
        public PcPrepare(string outRoot, IShaderRewriter shaderRewriter)
        {
            ShaderRewriteOutputGuard.RequireFresh(outRoot, shaderRewriter);
            this.shaderRewriter = shaderRewriter;
            this.outRoot = outRoot;
            PcMainThread.Init();                                            // (the clip upgrade asks the main thread for Unity's blobs)
            convDir = ConverterDir;
            language = PcCopyWords.Index(Application.systemLanguage.ToString());
            Target(out platform, out gpuHasAstc, out wwisePlatform, out workers, out gpuHasBc);
            if (PcTarget.Other && !PcTarget.Mac) clipsAs = Application.platform == RuntimePlatform.WindowsPlayer ? 19 : Application.platform == RuntimePlatform.OSXPlayer ? 2 : 24;
        }

        /// <summary>The packs and lists this player ships for its converter.</summary>
        public static string ConverterDir => Path.Combine(PcShipped.Dir, "converter");

        /// <summary>The packs a conversion needs: the shader pack only without a shader writer.</summary>
        static string[] PacksFor(IShaderRewriter writer) => writer == null ? new[] { "shaders.pack", "scripts.pack" } : new[] { "scripts.pack" };

        /// <summary>Why this player cannot convert, or null. The shader converter must be registered: no release carries a shaders.pack
        /// (shaders-7), so a start without it stops here, saying so.
        /// Then any converter pack the player lacks.</summary>
        static string Missing(IShaderRewriter writer, string conv)
        {
#if UNITY_STANDALONE || UNITY_EDITOR || UNITY_IOS || UNITY_ANDROID
            if (writer == null)
                return "This player has no shader converter (" + (ShaderRewriters.RegistrationError ?? "Lustre.ShaderConvert is not installed") +
                       "): a player converts the game's shaders itself and carries no shader pack.";
#endif
            foreach (var f in PacksFor(writer))
                if (!File.Exists(Path.Combine(conv, f))) return Incomplete(f);
            if (!File.Exists(PcData.Shipped("colours/" + TrinityColorFits.FileName)))
                return "This player is incomplete: StreamingAssets/Lustre/colours/" + TrinityColorFits.FileName + " is missing (it is part of the project).";
            return null;
        }

        static string cannotHere;
        static bool askedHere;

        /// <summary>Why this player cannot prepare the game on this computer, or null (looked at once). A Mac: its app holds what the preparation
        /// needs, and its shader libraries work; it plays a game file from another computer in any case.</summary>
        public static string CannotHere
        {
            get
            {
                if (askedHere) return cannotHere;
                askedHere = true;
                var writer = ShaderRewriters.Create();
                cannotHere = Missing(writer, ConverterDir);
                (writer as IDisposable)?.Dispose();
                if (cannotHere == null && ShaderRewriters.Check?.Invoke() is string shaders) cannotHere = "The shader converter does not work here: " + shaders;
                if (cannotHere != null) UnityEngine.Debug.Log("[PcPrepare] " + cannotHere);
                return cannotHere;
            }
        }

        /// <summary>The shader writer recorded with converted data (data.json "shaders", the journal, the Resources stamp): the
        /// registered converter's identity, "injected" for a developer's own writer (never reused by a normal run), null for the pack.</summary>
        string ShaderIdentity => shaderRewriter == null ? null : ShaderRewriters.IsDefault(shaderRewriter) ? ShaderRewriters.Identity : "injected";
        /// <summary>Converted data of this writer is what this run's writer makes (an earlier one with the same output included).</summary>
        bool MadeAsHere(string made) => made == ShaderIdentity || ShaderRewriters.IsDefault(shaderRewriter) && ShaderRewriters.Current(made);

        /// <summary>What the converted data is for (call on the main thread): the bundle platform, whether ASTC textures stay,
        /// Wwise's bank folder name, the worker threads.</summary>
        public static void Target(out int platform, out bool gpuHasAstc, out string wwisePlatform, out int workers) =>
            Target(out platform, out gpuHasAstc, out wwisePlatform, out workers, out _);

        internal static bool SoftwareRenderer()
        {
            string name = (SystemInfo.graphicsDeviceName ?? "").ToLowerInvariant();
            return name.Contains("llvmpipe") || name.Contains("softpipe") || name.Contains("swiftshader") || name.Contains("lavapipe");
        }

        /// <summary>The memory a converting worker holds at most, and what the process holds besides (the player, the converter's
        /// shared tables, the collector's step of garbage), in MB; the memory left when Target last ran.</summary>
        public const int WorkerMb = 600, BaseMb = 1500;

        /// <summary>The bundles that hold the game's shaders.</summary>
        static readonly string[] ShaderBundles = { "Dpr/shaders", "Effects/fxparticle" };
        public static long AvailableMb;

        static int systemRamMb;                  // SystemInfo.systemMemorySize (read on the main thread: Target)

        /// <summary>Desktops: workers by the memory really left to this process now (PcMemory: the system's available memory and the
        /// memory cgroup's limit, not the RAM fitted; and the managed heap's own limit where the runtime sets one - CoreCLR in a
        /// container takes 75% of its limit), each with what a converting worker holds at most and the process's own share kept
        /// aside. Phones: also at most one worker per 1.5 GB of RAM (measured with that rule: a Pixel 9, 7 workers, peak 2.8 GB); the memory
        /// left counts there too, because iOS ends an app long before the RAM is full (3.4 GB on an iPhone with 12 GB).</summary>
        static int ByMemory(bool phone)
        {
            long left = PcMemory.Available();
            long limit = phone ? 0 : GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;      // (IL2CPP's collector has no limit of its own; an empty GCMemoryInfo throws)
            if (limit > 0)
            {
                long heapRoom = Math.Max(0, limit - GC.GetTotalMemory(false));
                if (left < 0 || heapRoom < left) left = heapRoom;
            }
            AvailableMb = left >= 0 ? left >> 20 : systemRamMb;
            int byRam = (int)Math.Max(1, (AvailableMb - BaseMb) / WorkerMb);
            if (phone) byRam = Math.Min(byRam, systemRamMb / 1500);
            return Math.Max(1, Math.Min(Environment.ProcessorCount - 1, byRam));
        }

        static bool WorkersSet(out int w) => int.TryParse(PcEnvironment.Get("PREPARE_WORKERS"), out w) && w > 0;

        public static void Target(out int platform, out bool gpuHasAstc, out string wwisePlatform, out int workers, out bool gpuHasBc)
        {
            switch (PcTarget.Platform)
            {
                case RuntimePlatform.WindowsPlayer: case RuntimePlatform.WindowsEditor: platform = 19; break;
                case RuntimePlatform.OSXPlayer: case RuntimePlatform.OSXEditor: platform = 2; break;
                case RuntimePlatform.IPhonePlayer: platform = 9; break;
                case RuntimePlatform.Android: platform = 13; break;
                default: platform = 24; break;
            }
            // keep ASTC only where the GPU samples it; with no graphics device (-nographics, a headless --prepare) Unity reports every
            // format as supported, so decide by platform there: phones and tablets have ASTC, desktop GPUs mostly do not
            bool mobile = Application.platform == RuntimePlatform.IPhonePlayer || Application.platform == RuntimePlatform.Android;
            // (2026-12-02) a software renderer (Mesa's llvmpipe / softpipe, SwiftShader) also claims ASTC: a conversion under one kept
            // ASTC, and the GPU the data was then played on could not sample it (no sprites or models, "Failed to decompress ...
            // ASTC"). The data outlives the renderer it was converted under, so treat a software renderer like no device.
            gpuHasAstc = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || SoftwareRenderer()
                ? mobile
                : SystemInfo.SupportsTextureFormat(TextureFormat.ASTC_6x6);
            wwisePlatform = PcTarget.Ios ? "iOS" : PcTarget.Android ? "Android" : PcTarget.Mac ? "Mac" : PcData.WwiseBankFolder;
            if (PcTarget.Other) gpuHasAstc = true;                                                  // (every Apple silicon Mac, iPhone and iPad samples ASTC)
            systemRamMb = SystemInfo.systemMemorySize;
            workers = ByMemory(PcTarget.Phone);
            // (no cap for IL2CPP any more: its slowdown with more workers was Buffer.BlockCopy taking a process-wide lock per call and
            // boxed array writes on Boehm's one allocation lock, both gone - converter Mem.Copy / TypeValue.WritePrimArray.
            // a20 Linux player, 16 threads, 2026-11-21: the game's conversion 26.9 s with 15 workers, 36.5 s with 8, 58.7 s
            // with 3 - it was 361 s with 15 and 197 s with 3 before; the Lumi 2.2F import 12.4 / 13.4 / 16.9 s.)
            if (WorkersSet(out int w)) workers = w;                                                  // tests
            // phones and tablets: 8 MB of converter scratch per thread, not 64 (2026-11-21, a phone's conversion with 2 workers: peak
            // 1242 MB against 1417, the heap left to play 294 MB against 605, 63 s against 61)
            if (PcTarget.Phone) PcConvert.UnityFs.ScratchKeep = 8 << 20;
            // tests: a phone's conversion on a desktop (ASTC kept, the memory a phone needs), the per-thread scratch size
            if (PcEnvironment.Get("PREPARE_ASTC") == "1") gpuHasAstc = true;
            if (int.TryParse(PcEnvironment.Get("PREPARE_SCRATCH_MB"), out int mb) && mb >= 0) PcConvert.UnityFs.ScratchKeep = mb << 20;
            // BC textures: kept where the GPU reads BC (desktops, the Switch, M-chip iPads); transcoded to ETC2 / EAC where it reads
            // ETC2 but not BC (Android, iPhones, most iPads) - Unity would otherwise decompress each on the CPU at every load. With
            // no graphics device (a headless --prepare) by platform, as for ASTC. LUSTRE_PREPARE_NOBC=1: a phone's conversion on a desktop.
            gpuHasBc = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null
                ? !mobile
                : SystemInfo.SupportsTextureFormat(TextureFormat.DXT5) || !SystemInfo.SupportsTextureFormat(TextureFormat.ETC2_RGBA8);
            if (PcTarget.Other) gpuHasBc = PcTarget.Mac;                                           // (iPhones before the A17 Pro read no BC)
            if (PcEnvironment.Get("PREPARE_NOBC") == "1") gpuHasBc = false;
        }

        /// <summary>A converter pack the player lacks. A package always has them; a developer's own build gets them from
        /// setup/stages/release.py or build.py's player step (editor-14: a bare player failed its first start on a new --data).</summary>
        static string Incomplete(string pack) => "This player is incomplete: StreamingAssets/Lustre/converter/" + pack +
            " is missing (a package has it; for your own build, run setup/stages/release.py or build.py's player step).";

        /// <summary>A mod import into the data folder, set up as the game's conversion was (call on the main thread). Null and a
        /// problem when the player lacks its converter packs.</summary>
        public static ModImport ModImporter(string forBase, out string problem) => ModImporter(forBase, ShaderRewriters.Create(), out problem);

        /// <summary>The shared factory for first-run CLI and start-menu imports; null keeps their existing pack behavior.</summary>
        public static ModImport ModImporter(string forBase, IShaderRewriter shaderRewriter, out string problem)
        {
            problem = null;
            string conv = ConverterDir;
            problem = Missing(shaderRewriter, conv);
            if (problem != null) return null;
            Target(out int platform, out bool astc, out string wwise, out int workers, out bool bc);
            PcMainThread.Init();
            var imp = new ModImport
            {
                DataRoot = PcData.Root, ForBase = string.IsNullOrEmpty(forBase) ? PcMods.Vanilla : forBase,
                ForBaseExplicit = !string.IsNullOrEmpty(forBase),   // --mod-for: the mod's Dpr.bin suggestion does not replace it
                Platform = platform, GpuHasAstc = astc, GpuHasBc = bc, WwisePlatform = wwise, Workers = workers,
                Shaders = shaderRewriter == null ? new ShaderPack(File.ReadAllBytes(Path.Combine(conv, "shaders.pack"))) : null,
                ShaderRewriter = shaderRewriter,
                Scripts = PcGenerate.Scripts(conv),
                Log = Log, Room = PcPhoneWays.NoRoom,
                AsFile = PcTarget.Phone,                            // (as the computer's file for a phone)
                ClipBlobs = PcClipBlobs.CaptureFromWorker,
                Stage = name => PcStageLog.Next("mod: " + name, workers),
                Broke = x => PcStageLog.Failure(x.GetType().Name + ": " + x.Message, x.StackTrace),
            };
            imp.Begin = () => { PcStageLog.Begin("mod: " + imp.Download, workers); PcPrepareGc.Begin(workers); };
            imp.End = () =>
            {
                try { PcPrepareGc.End(); }
                finally { (shaderRewriter as IDisposable)?.Dispose(); PcStageLog.End(PcStageLog.How(imp.Now.ToString(), imp.Status)); }      // (one importer per import)
            };
            // a mod made for a game mod sits on that mod's files (its bundles may refer to the mod's new ones)
            imp.LayersFor = game =>
            {
                var gm = PcMods.Installed.Find(m => m.Code != null && m.Id == game);
                return gm != null ? new[] { gm.Dir } : new string[0];
            };
            if (!PcMods.Installed.Exists(m => m.Code != null && m.Id == imp.ForBase)) imp.ForBase = PcMods.Vanilla;
            imp.BaseLayers = imp.LayersFor(imp.ForBase);
            imp.InstalledDir = id => PcMods.Installed.Find(m => m.Id == id)?.Dir;
            imp.Bases = () =>
            {
                var l = new List<(string, string)> { (PcMods.Vanilla, Path.Combine(PcData.Root, "AssetAssistant", "Dpr.bin")) };
                foreach (var g in PcMods.Games) l.Add((g.Id, Path.Combine(g.Dir, "AssetAssistant", "Dpr.bin")));
                return l;
            };
            return imp;
        }

        // ------------------------------------------------------------------ the input folder

        /// <summary>The RomFS Data folder under / around what the player picked, or null and a problem the player can act on.</summary>
        public static string FindData(string picked, out string problem)
        {
            problem = null;
            if (string.IsNullOrWhiteSpace(picked)) { problem = "Pick the folder you extracted your game to."; return null; }
            picked = picked.Trim().Trim('"');
            string ext = Path.GetExtension(picked).ToLowerInvariant();
            if (PackFiles.Exists(picked) && (ext == ".nsp" || ext == ".xci" || ext == ".nsz" || ext == ".xcz"))
            {
                problem = "That is the game as one package file. Lustre does not decrypt games. It needs your game as two decrypted " +
                          "folders, ExeFS and RomFS, with the v1.3.0 update applied. Pick the folder that holds both.";
                return null;
            }
            if (!PackFolders.Exists(picked)) { problem = "That folder does not exist: " + picked; return null; }
            // folder names in any case (tools write romfs, RomFS or ROMFS; Linux and Android file systems tell them apart)
            var cands = new List<string> { picked, Sub(picked, "Data"), Sub(Sub(picked, "romfs"), "Data") };
            try
            {
                foreach (var sub in PackFolders.GetDirectories(picked))
                {
                    cands.Add(Sub(Sub(sub, "romfs"), "Data"));
                    cands.Add(Sub(sub, "Data"));
                }
            }
            catch (Exception) { }
            foreach (var c in cands)
                if (PackFiles.Exists(Path.Combine(c, "globalgamemanagers")) && PackFiles.Exists(Path.Combine(c, "StreamingAssets", "AssetAssistant", "Dpr.bin")))
                    return c;
            bool looksMod = PackFolders.Exists(Path.Combine(picked, "exefs")) && !PackFolders.Exists(Path.Combine(picked, "romfs", "Data", "StreamingAssets"))
                            || PackFolders.Exists(Path.Combine(picked, "StreamingAssets")) && !PackFiles.Exists(Path.Combine(picked, "globalgamemanagers"))
                            || PackFolders.Exists(Path.Combine(picked, "romfs", "Data", "StreamingAssets")) && !PackFiles.Exists(Path.Combine(picked, "romfs", "Data", "globalgamemanagers"));
            problem = looksMod
                ? "This looks like a mod, not the game. Pick the folder with the game's own RomFS (it holds romfs/Data, with " +
                  "StreamingAssets and globalgamemanagers inside); mods come after the game."
                : "No game data found there. Pick the folder you extracted your own Pokemon " + PcGenerate.Editions + " to: it holds " +
                  "romfs, with Data inside, and Data holds StreamingAssets and globalgamemanagers.";
            return null;
        }

        /// <summary>Whether `picked` can be the game, before the run: a .nup file with a game in it, or a folder with the game's data.</summary>
        public static bool Accepts(string picked, out string problem)
        {
            string file = picked?.Trim().Trim('"');
            if (!NupFile.Is(file)) return FindData(picked, out problem) != null;
            return Nup(file, out problem, out _) != null;
        }

        // (unread: it could not be opened or read, which says nothing about what is in it)
        static NupFile Nup(string file, out string problem, out bool unread)
        {
            problem = null;
            unread = false;
            try { return new NupFile(() => PackFiles.OpenRead(file)); }
            catch (BadCopyException x) { problem = x.Message; return null; }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { problem = SourceFiles.Sentence(x); unread = true; return null; }
        }

        // DIAGNOSTIC (2026-11-28, Android a22: every bundle path fails with "Null character in path"): the strings the conversion
        // builds its paths from, character by character (non-printing as \uXXXX - Android's log stops at a NUL), and what the file
        // APIs say about the first bundle. On with LUSTRE_PREPARE_PATHPROBE=1 (args.txt).
        static string Esc(string s)
        {
            if (s == null) return "(null)";
            var b = new System.Text.StringBuilder();
            foreach (char ch in s) { if (ch < 32 || ch > 126) b.Append("\\u").Append(((int)ch).ToString("X4")); else b.Append(ch); }
            return b.ToString() + " (length " + s.Length + ")";
        }

        void PathProbe(string srcAa, string listFile, List<string> rels)
        {
            Log("pathprobe: DataFolder " + Esc(DataFolder));
            Log("pathprobe: srcAa " + Esc(srcAa));
            Log("pathprobe: listFile " + Esc(listFile));
            try
            {
                byte[] raw = File.ReadAllBytes(listFile);
                string text = File.ReadAllText(listFile);
                int nul = 0; foreach (char ch in text) if (ch == '\0') nul++;
                Log("pathprobe: bundles.txt bytes " + raw.Length + ", ReadAllText chars " + text.Length + " (NUL chars " + nul + "), lines " + rels.Count);
                Log("pathprobe: bytes 0..24 " + BitConverter.ToString(raw, 0, Math.Min(24, raw.Length)));
            }
            catch (Exception x) { Log("pathprobe: reading bundles.txt: " + x.GetType().Name + ": " + x.Message); }
            for (int i = 0; i < Math.Min(3, rels.Count); i++) Log("pathprobe: rels[" + i + "] " + Esc(rels[i]));
            if (rels.Count == 0) return;
            string p = Path.Combine(srcAa, rels[0]);
            Log("pathprobe: combined " + Esc(p));
            void Try(string what, Func<string> f)
            {
                try { Log("pathprobe: " + what + " -> " + f()); }
                catch (Exception x) { Log("pathprobe: " + what + " threw " + x.GetType().Name + ": " + x.Message); }
            }
            Try("File.Exists", () => File.Exists(p).ToString());
            Try("Path.GetFullPath", () => Esc(Path.GetFullPath(p)));
            Try("new FileInfo().Length", () => new FileInfo(p).Length.ToString());
            Try("File.OpenRead().Length", () => { using (var f = File.OpenRead(p)) return f.Length.ToString(); });
            Try("FileInfo(srcAa/Dpr.bin).Length", () => new FileInfo(Path.Combine(srcAa, "Dpr.bin")).Length.ToString());
            Try("FileInfo(listFile).Length", () => new FileInfo(listFile).Length.ToString());
            Try("Directory.GetFiles(srcAa)[0]", () => Esc(Directory.GetFiles(srcAa)[0]));
        }

        /// <summary>dir/name, matching the name in any case when the exact one does not exist.</summary>
        static string Sub(string dir, string name)
        {
            string exact = Path.Combine(dir, name);
            if (PackFolders.Exists(exact) || !PackFolders.Exists(dir)) return exact;
            try
            {
                foreach (var d in PackFolders.GetDirectories(dir))
                    if (string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase)) return d;
            }
            catch (Exception) { }
            return exact;
        }

        /// <summary>Null when the Data folder is Brilliant Diamond or Shining Pearl v1.3.0 (which: pearl), else what is wrong.</summary>
        public static string CheckVersion(string data) => CheckVersion(data, out _);

        public static string CheckVersion(string data, out bool pearl)
        {
            pearl = false;
            var sums = new Dictionary<string, string>();
            foreach (var (rel, _, size) in Fingerprints)
            {
                string p = Path.Combine(data, rel.Replace('/', Path.DirectorySeparatorChar));
                if (!PackFiles.Exists(p)) return "The game data is incomplete: " + rel + " is missing.";
                sums[rel] = PackFiles.Length(p) == size ? Sha1(p) : "";
            }
            foreach (var set in new[] { Fingerprints, PearlFingerprints })
            {
                string bad = null;
                foreach (var (rel, sha1, _) in set) if (sums[rel] != sha1) { bad = rel; break; }
                if (bad == null) { pearl = set == PearlFingerprints; return null; }
            }
            string differs = sums["globalgamemanagers"] == Fingerprints[0].sha1 || sums["globalgamemanagers"] == PearlFingerprints[0].sha1
                ? Fingerprints[1].rel : Fingerprints[0].rel;
            return "This is not Pokemon Brilliant Diamond or Shining Pearl v1.3.0 (" + differs + " differs): a different game version, " +
                   "the update not applied when extracting, or a modded / damaged dump. Mods are added after the game, not mixed into it.";
        }

        static string Sha1(string path)
        {
            using (var s = PackFiles.OpenRead(path))
            using (var h = SHA1.Create())
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        // ------------------------------------------------------------------ the run

        bool incrementalGc;

        /// <summary>null: from the files kept in the prepared game (CanRenew).</summary>
        public void Start(string picked)
        {
            if (thread != null) throw new InvalidOperationException("already started");
            running = true;
            incrementalGc = UnityEngine.Scripting.GarbageCollector.isIncremental;   // (main thread only: read here for the clip pass's log line)
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            managedDir = PcTarget.Other ? PcGenerate.References() : PcMacApp.Managed();                      // (the app's copy: PcMacApp)
#else
            managedDir = PcTarget.Managed() ?? PcGenerate.References();                                    // (main thread: Unity's paths)
#endif
            thread = new Thread(() =>
            {
                try { PcStageLog.Begin("the game" + (PcTarget.Other ? " for " + PcTarget.For : ""), workers); PcPrepareGc.Begin(workers, false); Run(picked); }
                finally
                {
                    PcPrepareGc.End(); (shaderRewriter as IDisposable)?.Dispose();
                    if (Now == Phase.Failed) lock (Errors) foreach (string e in Errors) PcStageLog.Failure(e);
                    PcStageLog.End(PcStageLog.How(Now.ToString(), Status)); running = false;
                }   // (the writer holds per-thread compilers)
            })
                { IsBackground = true, Name = "Lustre prepare" };
            thread.Start();
        }

        public void Cancel() { cancel = true; }
        volatile bool running;                  // (until play's garbage collector is back: PcPrepareGc)
        public bool Finished => !running && (Now == Phase.Done || Now == Phase.Failed || Now == Phase.Cancelled);
        public void Wait() { thread?.Join(); }

        static void Log(string s) => UnityEngine.Debug.Log("[PcPrepare] " + s);    // thread-safe in Unity

        void Fail(string msg) { lock (Errors) Errors.Add(msg); Status = msg; FailedIn = Now; Now = Phase.Failed; }

        void Wrong(string msg) { WrongCopy = true; Fail(msg); }

        // ---- is the copy whole (GameFiles)?
        readonly int language;           // (of the system: PcCopyWords)
        GameFiles copy;

        bool Whole(bool onlyMovies)
        {
            step = "looking for the game's files";
            copy = GameFiles.Look(DataFolder, Pearl, onlyMovies);
            string First(List<string> names) => string.Join(", ", names.Take(5)) + (names.Count > 5 ? ", ..." : "");
            if (copy.Hidden.Count > 0) Log(copy.Hidden.Count + " files are there but not in the lists of their folders; they are used: " + First(copy.Hidden));
            if (copy.Missing.Count == 0) return true;
            Log(PcCopyWords.In(-1, PcCopyWords.Missing, copy.Missing.Count, copy.Needed) + " The first ones: " + First(copy.Missing));
            Wrong(PcCopyWords.In(language, package != null ? PcCopyWords.MissingInFile : PcCopyWords.Missing, copy.Missing.Count, copy.Needed));
            return false;
        }

        // the player's file that an entry is a copy of (PutTree), or null
        byte[] Original(string rel)
        {
            if (originals == null)
            {
                originals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (folder, to) in new[] { (GameFiles.Bank, "Audio/GeneratedSoundBanks/" + wwisePlatform), (GameFiles.Movie, "Movie") })
                    if (PackFolders.Exists(copy.At(folder)))
                        foreach (var f in copy.Below(folder)) originals[to + "/" + f.Substring(copy.At(folder).Length + 1).Replace('\\', '/')] = f;
            }
            return originals.TryGetValue(rel, out string file) ? PackFiles.ReadAllBytes(file) : null;
        }
        Dictionary<string, string> originals;

        // "Make it again" was chosen: is the rest of the prepared game whole? Nothing is changed by looking. null: it ends here, stopped or because nothing is wrong
        // (the disk did not give the file once, say).
        PackMend Look(List<string> named)
        {
            step = "checking the prepared game";
            PcStageLog.Next(step, 1);
            Status = PcCopyWords.In(language, PcCopyWords.Checking);
            double share = 0;
            bar.Checks();
            bar.Enter(PcProgress.Step.Checking);
            bar.Count(PcProgress.Step.Checking, _ => Volatile.Read(ref share));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var found = PackMend.Look(outRoot, Original, s => Volatile.Write(ref share, s), () => cancel);
            if (found == null) { Now = Phase.Cancelled; Status = "Stopped."; return null; }
            string First(List<string> names) => string.Join(", ", names.Take(20)) + (names.Count > 20 ? ", ..." : "");
            Log($"the prepared game: {found.Count} entries, {found.Bytes / 1048576} MB checked in {clock.Elapsed.TotalSeconds:F1} s, {found.Damaged.Count} damaged" + (found.Damaged.Count > 0 ? ": " + First(found.Damaged) : ""));
            var missing = named.Where(n => !found.Has(n)).ToList();
            if (missing.Count > 0) Log("not in it: " + First(missing));
            if (found.Damaged.Count + missing.Count > 0 || Lacks() > 0) return found;
            if (DataPlaces.Fact(outRoot, DataPlaces.Ready) == null) return found;                 // (an earlier run took the damaged parts out and was ended)
            PcBrokenGame.Repaired(outRoot);
            PcData.Invalidate();
            Log(PcCopyWords.In(-1, PcCopyWords.Fine));
            Notice = PcCopyWords.In(language, PcCopyWords.Fine);
            Fine = true;
            Status = "Done.";
            bar.Done();
            Now = Phase.Done;
            return null;
        }

        // Bundles the game's catalog names and a finished file does not have: made from a copy that lacked them, by a version that did not notice.
        // (What could not be made at the second try either is left out on purpose: MissingParts. Only from the same game and for the same graphics card:
        // nothing else can go on with the file.)
        int Lacks()
        {
            if (File.Exists(Path.Combine(convDir, "bundles.txt")) || Out.Fact("source") != Source ||
                Out.Fact("title") != (Pearl ? PcData.ShiningPearl : PcData.BrilliantDiamond) || !Out.TryGet("AssetAssistant/Dpr.bin", out var catalog)) return 0;
            if (!Out.Whole(catalog)) return 1;                                      // (it is damaged itself; it is always put anew)
            return BundleCatalog.Records(Out.Bytes(catalog)).Count(r => !Out.TryGet("AssetAssistant/" + r, out _) && !MissingParts.WasMissing(Out, "AssetAssistant/" + r));
        }

        // ---- a game kept as one .nup file (NupFile): read where it lies, as if it were a folder. Nothing is unpacked to the disk.
        IDisposable package;

        bool Open(ref string picked)
        {
            string file = picked.Trim().Trim('"');
            var nup = Nup(file, out string problem, out bool unread);
            if (nup == null) { if (unread) Fail(problem); else Wrong(problem); return false; }
            package = nup.Mount(picked = Path.Combine(Path.GetFullPath(file), "content"));      // (as MountedCopy keeps its root)
            return true;
        }

        // What only one run needs: the code's files (KeptPlace), and what an older version unpacked. (One run at a time: SetupLock.)
        static void Tidy()
        {
            foreach (string folder in new[] { KeptPlace, Path.Combine(PcPaths.Cache, "unpacked game") })
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { Log("not deleted: " + folder + ": " + x.Message); }
        }

        /// <summary>What was prepared before stays: only what this version changes is made again. (For the page; known soon after the start.)</summary>
        public bool Keeps => keeps;
        volatile bool keeps;

        /// <summary>The same for the page that asks for the player's copy: whether what lies in this file is of the kind this player makes.</summary>
        public static bool WouldKeep(string file) => DataPlaces.Fact(file, "source") == new PcPrepare(file).Source && PcData.OurTweens(file);

        const string Opening = "opening the data file";
        volatile string step = "starting";      // what the prepare thread does (the log names it when an exception stops it)

        void Run(string picked)
        {
            IDisposable held = null, registry = null;                       // (released when the run ends, failed or not)
            bool opened = false;
            try
            {
                held = SetupLock.TryTake(PcData.Folder, out string busy);
                if (held == null) { Now = Phase.Checking; Fail(busy); return; }
                PcChosenCopy.WaitForFiles(false);
                // (what a running game reads must not change under it)
                if (!DataUse.Alone(() => { })) { Now = Phase.Checking; Fail("Lustre is open in another window. Close that one, then try again: the game's data is about to be changed."); return; }
                ShaderRewriteOutputGuard.RequireFresh(outRoot, shaderRewriter);
                KeptShaders.Check();
                registry = PcConvert.GpuProgramIds.Hold();
                step = "checking the game data";
                Now = Phase.Checking;
                Status = "Checking the game data...";
                Tidy();
                PcStageLog.Next("reading", 1);
                if (picked == null)
                {
                    step = Opening;
                    PackUpdate.Off = true;
                    PackFiles.Close(PcData.Root);
                    if (!PcData.ReadyNow()) { Fail("There is no prepared game to bring up to date."); return; }
                    outRoot = PcData.Root;
                    if ((PcData.NewerGame ?? PcData.Newer(outRoot)) is string newerGame) { Fail(newerGame); return; }
                    PackFiles.MountForWriting(outRoot);
                    opened = true;
                    Renew();
                    return;
                }
                if (NupFile.Is(picked.Trim().Trim('"')) && !Open(ref picked)) return;
                DataFolder = FindData(picked, out string problem);
                if (DataFolder == null) { Wrong(problem); return; }
                string v = CheckVersion(DataFolder, out Pearl);
                if (v == null && WantPearl != null && WantPearl != Pearl)
                    v = "This is Pokemon " + (Pearl ? PcData.ShiningPearl : PcData.BrilliantDiamond) + ". Choose your copy of Pokemon " +
                        (Pearl ? PcData.BrilliantDiamond : PcData.ShiningPearl) + " here.";
                if (v != null) { Wrong(v); return; }
                Log("the game data: " + (Pearl ? "Shining Pearl" : "Brilliant Diamond") + " v1.3.0 at " + DataFolder);
                step = Opening;
                PackUpdate.Off = true;
                PackFiles.Close(PcData.Root);
                bool ready = PcData.ReadyNow();
                if (ready) outRoot = PcData.Root;
                else if (!File.Exists(outRoot)) outRoot = PcData.GameFile(Pearl);
                if ((PcData.NewerGame ?? PcData.Newer(outRoot) ?? PcData.Newer(PcData.GameFile(Pearl))) is string newer) { Fail(newer); return; }
                int lacking = ready ? Lacks() : 0;
                if (lacking > 0)
                {
                    Log("the prepared game lacks " + lacking + " bundles that the game's catalog names: they are made now");
                    ready = false;
                }
                // (before anything is made or changed)
                if ((!ready || !(Pearl ? PcEdition.HasPearl : PcEdition.HasDiamondMovies)) && !Whole(ready)) return;
                step = Opening;
                string damage = ready ? null : PackFile.Damage(outRoot);
                var repair = ready ? null : PcBrokenGame.ToRepair(outRoot);
                PackMend mend = null;
                if (repair != null && damage == null)
                {
                    if ((mend = Look(repair)) == null) return;
                    if (mend.SoundLost != null) damage = "your copy of the game has " + mend.SoundLost + " not as it was";
                    else if (mend.TooMuch && DataDisk.Problem(PcData.Folder, RoomFor(null)) == null) damage = "too much of it is not as it was written";      // (no room for a second one: mended where it is)
                }
                if (!ready)
                {
                    string room = DataDisk.Problem(PcData.Folder, RoomFor(damage == null && File.Exists(outRoot) ? outRoot : null));
                    string useless = damage != null ? outRoot : DataPlaces.Aside(outRoot);
                    if (room != null) { Fail(room + (File.Exists(useless) ? " You can delete the damaged " + useless + " to make room." : "")); return; }
                }
                if (damage != null)
                {
                    // (the rest that can be wrong with the player's files or this player is found out before the damaged file is touched)
                    step = "checking the game's code";
                    if (managedDir != null && !FindCode(picked, out _, out _, out _, out _)) return;
                    if (Missing(shaderRewriter, convDir) is string lacks) { Fail(lacks); return; }
                    Log("the prepared game is damaged and made again: " + damage);
                    step = Opening;
                    SetAside(outRoot);
                    PcBrokenGame.Repaired(outRoot);
                    step = "making the new data file";
                    outRoot = PcData.GameFile(Pearl);
                }
                if (mend != null && damage == null) PcBrokenGame.Begin(outRoot, repair);
                PackFiles.MountForWriting(outRoot);
                opened = true;
                if (damage != null) Out.SetFact(Mending, "1");
                if (mend != null && damage == null)
                {
                    mend.Prepare(Out, repair, Original);
                    Out.SetFact(Mending, "1");
                    Out.SetFact(DataPlaces.Ready, null);
                    Out.Commit();
                    PcBrokenGame.Repaired(outRoot);
                }
                else if (lacking > 0)
                {
                    Out.SetFact(DataPlaces.Ready, null);
                    Out.Commit();
                }
                if (Out.Recovered > 0) Log("the last run stopped: " + Out.Recovered + " finished files taken over");
                keeps = ready || Out.Fact("source") == Source && PcData.OurTweens(outRoot);
                if (!ready) StartOver();
                // the game's code: generated from the user's ExeFS + metadata before the long data conversion, so a missing or
                // mismatched ExeFS fails within a minute or two
                step = "generating the game's code";
                if (!Generate(picked, !ready)) return;
                Out.Commit();
                if (ready)                                                  // (converted already: the bundles are the same)
                {
                    StampRelease();
                    StampTime();                                                     // (newer than a small file beside it: PackUpdate)
                    bar.Enter(PcProgress.Step.Lists);
                    if (!ConvertResources(convDir, null)) return;                    // (a data folder converted before the product had them)
                    UpgradeMoveBundles();
                    UpgradeHomeColors();
                    if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return; }
                    bar.Enter(PcProgress.Step.Finishing);
                    AddEdition();
                    return;
                }
                string conv = convDir;
                string missing = Missing(shaderRewriter, conv);
                if (missing != null) { Fail(missing); return; }
                step = "listing the bundles";
                // the code generation took memory the workers need: hand it back, then count the workers by the memory left now (the
                // constructor counted them before it)
                PcPrepareGc.HandBack();
                if (!WorkersSet(out _)) workers = ByMemory(PcTarget.Phone);
                PcPrepareGc.Induce(workers);
                // the shader writer's work on threads of its own, as many as the workers, for both shader bundles together: each
                // thread holds a compiler and the programs it builds (ShaderRewriters.Scheduler)
                using (var shaderThreads = new OwnThreads(workers, "Lustre shaders"))
                {
                    ShaderRewriters.Scheduler = shaderThreads;
                    try { Convert(conv); }
                    finally { ShaderRewriters.Scheduler = null; }
                }
            }
            catch (Exception x) when (step == Opening && (x is IOException || x is UnauthorizedAccessException))
            {
                UnityEngine.Debug.LogException(x);
                Fail(Path.GetFileName(outRoot) + (x is UnauthorizedAccessException ? " may not be read or written. Check the rights of the file and its folder"
                    : " cannot be opened or renamed now, perhaps because another program is using it. Close that one") + ", then try again. Nothing was changed: " + outRoot);
            }
            catch (BadCopyException x) { Wrong(x.Message); }
            catch (Exception x)
            {
                UnityEngine.Debug.LogError("[PcPrepare] stopped while " + step);   // (IL2CPP's stack leaves inlined calls out)
                UnityEngine.Debug.LogException(x);                // (where it stopped, for the log; the window shows the message)
                Fail("The conversion stopped while " + step + ": " + x.GetType().Name + ": " + x.Message);
            }
            finally
            {
                // (what is finished stays, whatever stopped the run: the next one goes on from there)
                try { if (opened) PackFiles.Finish(held, outRoot); }
                catch (Exception x) { Fail("The prepared game could not be written: " + x.Message); }
                PackUpdate.Off = false;
                if (!opened) PackFiles.Close(outRoot);
                if (Now == Phase.Done)                                  // (whole and closed: what was damaged is of no more use)
                    try { File.Delete(DataPlaces.Aside(outRoot)); }
                    catch (Exception x) { Log(DataPlaces.Aside(outRoot) + " can be deleted: " + x.Message); }
                registry?.Dispose();
                package?.Dispose();
                PcChosenCopy.WaitForFiles(true);
                if (held != null) Tidy();
                held?.Dispose();
            }
        }

        static void SetAside(string file)
        {
            HeldFiles.Changing(file);
            PackFiles.Close(file);
            File.Move(file, DataPlaces.Aside(file), true);
        }

        /// <summary>Puts a file's bytes under a path of the data file.</summary>
        void Put(string rel, byte[] data)
        {
            Out.Put(rel, data);
            // now and then everything so far is made to count (a stop loses little either way: PackFile.Recover)
            if (committed.ElapsedMilliseconds < 30000 || Interlocked.CompareExchange(ref committing, 1, 0) != 0) return;
            try { Out.Commit(); }
            finally { committed.Restart(); committing = 0; }
        }

        readonly System.Diagnostics.Stopwatch committed = System.Diagnostics.Stopwatch.StartNew();
        int committing;

        // ------------------------------------------------------------------ the game's code (PcGenerate)

        string managedDir;                       // PcGenerate.References; null in a player that cannot make the game's code
        /// <summary>Managed/ now holds the grafted game assembly while this process still runs the shipped one: start again.</summary>
        public volatile bool RestartNeeded;

        // Generated into <data>/code/gen (every DLL the profile lists), grafted into <data>/code/Assembly-CSharp.dll, installed into
        // Managed/. A generation whose outputs still match the profile and a graft still current are kept. The ExeFS is found
        // beside the RomFS (picked/exefs, up to three folders above romfs/Data) or given by --exefs.
        // whole: the data is still to be converted after it, not only brought up to date.
        bool Generate(string picked, bool whole)
        {
            // (what an earlier run left, before this one puts anything; a file that is only brought up to date had its files long ago)
            bool goingOn = whole && Out.Count > 0;
            double files = whole ? 1 : picked != null && Out.Fact(HomeFact) != HomeVersion ? HomeShare : 0;
            if (managedDir == null)
            {
                Log("the game's code: not generated, this player has no assemblies to build it against");
                bar.Plan(false, false, files, false);
                return true;
            }
            Now = Phase.Generating;
            if (!FindCode(picked, out string exefs, out string metadata, out var profiles, out var profile)) return false;
            // the other edition added to converted data (its movies): the game code generated for the first one stays
            var installed = GraftedFor(profiles);
            if (Out.Fact(DataPlaces.Ready) != null && installed != null && installed != profile)
            {
                bar.Plan(false, false, files, false);
                Log("the game's code: keeping " + installed.Name + "'s (this " + profile.Name + " dump adds its movies)");
                return true;
            }
            if (picked != null && !PcTarget.Other) Keep(exefs, metadata);
            // built among the working files; what the player needs of it goes into the data file
            string gen = PcGenerate.GeneratedDir, code = PcGenerate.BuildDir;
            bool grafted = GraftedFor(profiles) == profile;
            bool there = PcGenerate.CheckOutputs(profile, gen).Count == 0, make = !there && (!grafted || !ResourcesCurrent);
            bar.Plan(make, !grafted, files, goingOn);
            if (there) Log("the game's code: generated already (" + gen + ")");
            else if (make)
            {
                Status = "Generating the game's code" + (picked == null ? "" : " from your ExeFS") + (PcTarget.Phone ? ". This is one of the longest steps." : ". This is the longest step: about 5 minutes on a fast PC, 15 or more on a slow one...");
                inGenerator = true;
                PcGenerate.Result r;
                PcStageLog.Next("code generation: reading the program", PcTarget.Phone ? 1 : 0);          // (the generator takes one worker on a phone)
                try { r = PcGenerate.Run(exefs, metadata, gen, m => { PcStageLog.Generator(m, PcTarget.Phone ? 1 : 0); Log(m); }, bar); }
                finally { inGenerator = false; }
                if (!r.Ok && r.NoThread && PcTarget.Phone)
                {
                    Log(r.Problem);
                    NeedsComputer = true;
                    Fail(PcCopyWords.In(language, PcCopyWords.NoThread) + " " + PcCopyWords.In(language, PcCopyWords.UseComputer));
                    return false;
                }
                if (!r.Ok) { if (r.BadInput) { Now = Phase.Checking; WrongCopy = true; } Fail(r.Problem); return false; }
                Log($"the game's code: {r.Profile.Name}, {r.Profile.Outputs.Count} DLLs, {r.Seconds:F0} s -> {gen}");
            }
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return false; }
            if (grafted) Log("the game assembly: built already");
            else
            {
                Status = "Putting the generated code into the game...";
                PcStageLog.Next("edit layer", 1);
                bar.Enter(PcProgress.Step.EditLayer);
                var g = PcGenerate.Graft(profile, gen, code, managedDir, Log);
                if (!g.Ok) { Fail(g.Problem); return false; }
                Log(g.Spliced > 0 ? $"the game assembly: {g.Spliced} generated methods, {g.Seconds:F0} s" : $"the game assembly: built, {g.Seconds:F0} s");
                foreach (var name in new[] { "Assembly-CSharp.dll", "DebugLog.dll", "graft.txt" })       // (graft.txt last: it says the build is whole)
                    if (File.Exists(Path.Combine(code, name))) { Put("code/" + name, File.ReadAllBytes(Path.Combine(code, name))); File.Delete(Path.Combine(code, name)); }
            }
            PcGenerate.WriteDebugViewTexts(metadata, Path.Combine(PcGameAssembly.CodeDirOf(outRoot), PcDebugViewText.FileName), Log);
            if (PcTarget.Other && PcTarget.Managed() == null) return true;      // (the player it is for puts the code in place: PcFirstRun)
            RestartNeeded |= PcGenerate.Install(PcGameAssembly.CodeDirOf(outRoot), managedDir, Log, out string installProblem);
            if (installProblem != null) { Fail(installProblem); return false; }
            return true;
        }

        // The ExeFS that goes with the game data, and what this player knows about its code; false: failed, and it said why.
        bool FindCode(string picked, out string exefs, out string metadata, out List<PcGenerate.Profile> profiles, out PcGenerate.Profile profile)
        {
            metadata = null; profiles = null; profile = null;
            if (picked == null)
            {
                exefs = KeptPlace;
                metadata = Path.Combine(KeptPlace, Path.GetFileName(KeptMetadata));
                Directory.CreateDirectory(KeptPlace);
                foreach (string rel in new[] { KeptMain, KeptMetadata })
                    if (Out.TryGet(rel, out var e)) File.WriteAllBytes(Path.Combine(KeptPlace, Path.GetFileName(rel)), Out.Bytes(e));
                profiles = PcGenerate.LoadProfiles(PcGenerate.Dir);
                profile = PcGenerate.Match(exefs, metadata, profiles, out string wrong);
                if (profile == null) Fail(wrong);
                return profile != null;
            }
            exefs = PcGenerate.FindExefs(PcArgs.Get("--exefs")) ?? FindExefs(picked);
            var up = DataFolder == null ? null : Directory.GetParent(DataFolder);       // <dump>/romfs/Data -> <dump>/romfs -> <dump>
            for (int level = 0; exefs == null && up != null && level < 3; level++, up = up.Parent)
                exefs = FindExefs(up.FullName);
            if (exefs == null)
            {
                Now = Phase.Checking;                                          // (the dump, not the generator: exit code 2)
                Wrong("The game's ExeFS is missing. Lustre needs your game as two decrypted folders, ExeFS (its code) and RomFS (its data), " +
                     "with the v1.3.0 update applied. Pick the folder that holds both exefs and romfs.");
                return false;
            }
            metadata = PcGenerate.FindMetadata(DataFolder);
            profiles = PcGenerate.LoadProfiles(PcGenerate.Dir);
            if (profiles.Count == 0) { Fail("This player is incomplete: StreamingAssets/Lustre/generator/profiles.tsv is missing."); return false; }
            Status = "Checking the game's code...";
            profile = PcGenerate.Match(exefs, metadata, profiles, out string problem);
            if (profile == null && !profiles.Exists(p => PcGenerate.IsPearl(p) == Pearl))
                problem = PcGenerate.NotInThisBuild(Pearl);                    // (a release without that edition: not "a wrong version")
            if (profile == null) { Now = Phase.Checking; Wrong(problem); return false; }
            // (the generator opens its files by their paths: out of a copy that is no folder they are put among the working files)
            if (MountedCopy.Find(metadata, out _, out _))
            {
                Directory.CreateDirectory(KeptPlace);
                byte[] program = PackFiles.ReadAllBytes(Path.Combine(exefs, "main")), names = PackFiles.ReadAllBytes(metadata);
                exefs = KeptPlace;
                metadata = Path.Combine(KeptPlace, Path.GetFileName(KeptMetadata));
                File.WriteAllBytes(Path.Combine(exefs, "main"), program);
                File.WriteAllBytes(metadata, names);
            }
            return true;
        }

        // the folder itself or its exefs, when the game's program is there
        static string FindExefs(string folder)
        {
            if (!MountedCopy.Find(folder, out _, out _)) return PcGenerate.FindExefs(folder);
            return PackFolders.Exists(folder) ? PackFolders.GetDirectories(folder).Where(d => string.Equals(Path.GetFileName(d), "exefs", StringComparison.OrdinalIgnoreCase)).Append(folder)
                .FirstOrDefault(d => PackFiles.Exists(Path.Combine(d, "main")) && PackFiles.Exists(Path.Combine(d, "main.npdm"))) : null;
        }

        // ---- the two files of the player's copy that the game's code is made from (50 MB). They stay in the prepared game, so that a new version of
        // Lustre can make the code again when the copy is gone. Not in a file for another device, which makes no code.
        const string KeptMain = "source/main", KeptMetadata = "source/global-metadata.dat";
        static string KeptPlace => Path.Combine(PcPaths.Cache, "kept code");

        void Keep(string exefs, string metadata)
        {
            foreach (var (rel, from) in new[] { (KeptMain, Path.Combine(exefs, "main")), (KeptMetadata, metadata) })
            {
                byte[] data = File.ReadAllBytes(from);
                if (Out.TryGet(rel, out var e) && e.Length == data.Length && Out.Bytes(e).AsSpan().SequenceEqual(data)) continue;
                Put(rel, data);
            }
        }

        /// <summary>The prepared game can be brought up to date without the player's copy: only its code is of another version, and what that is
        /// made from was kept.</summary>
        public bool CanRenew
        {
            get
            {
                string lacks = !PcData.Ready ? "it is not finished for this version" : PcTarget.Other || platform == 9 || platform == 13 ? "it is for another device" :
                               PackUpdate.Of(PcData.Root) != null ? "it came from another computer" :
                               !Out.TryGet(KeptMain, out _) || !Out.TryGet(KeptMetadata, out _) ? "it was made before the files for this were kept" :
                               !ResourcesUsable ? "its start-up assets are of another version (" + Out.Fact(PcResources.Stamp) + "; now " + ResourcesWant + ")" : null;
                if (lacks != null) Log("the prepared game cannot be brought up to date by itself: " + lacks);
                return lacks == null;
            }
        }

        /// <summary>What this version would make better in the prepared game, but only from the player's copy; null: nothing.</summary>
        public string Improves
        {
            get
            {
                var what = new List<string>();
                if (Out.Fact(HomeFact) != HomeVersion) what.Add("the colours of Pokemon");
                if (!ResourcesCurrent) what.Add("the Bag's icons in messages");
                return what.Count == 0 ? null : string.Join(" and ", what);
            }
        }

        void Renew()
        {
            if (!CanRenew) { Fail("The prepared game does not hold what this update needs."); return; }
            Pearl = Out.Fact("title") == PcData.ShiningPearl;
            Log("the game's code is made again from the files kept in the prepared game");
            step = "generating the game's code";
            if (!Generate(null, false)) return;
            StampRelease();
            StampTime();
            UpgradeMoveBundles();
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return; }
            Out.Commit();
            Status = "Done.";
            bar.Done();
            Now = Phase.Done;
        }

        // The cached output must still match its marker and this player's edit-layer bundle. Only the legacy splice route
        // depends on a base game assembly; after a game-free install the live DLL is the output, not a base to hash.
        PcGenerate.Profile GraftedFor(List<PcGenerate.Profile> profiles)
        {
            try
            {
                string code = PcGameAssembly.CodeDirOf(outRoot);
                var marker = Path.Combine(code, "graft.txt");
                var output = Path.Combine(code, "Assembly-CSharp.dll");
                if (!PackFiles.Exists(marker) || !PackFiles.Exists(output)) return null;
                var f = PackFiles.ReadAllText(marker).Trim().Split('\t');
                if (f.Length != (PcTarget.Interpreted ? 5 : 4) || f[3] != PcGenerate.Sha256(output))
                    return null;
                // made by the edit layer this player carries (a new player version brings a new bundle), or by the splice route when it has none
                if (PcGenerate.EditLayerBundle() != null) return profiles.Find(p => p.Id == PcGenerate.FittingEdition(code));
                if (f[1].StartsWith("editlayer") || f[2] != PcGenerate.Sha256(PcGenerate.ShippedAssembly(managedDir))) return null;
                return profiles.Find(p => p.Id == f[0]);
            }
            catch (Exception) { return null; }
        }

        // (never a smaller number than the one there)
        void StampRelease()
        {
            if (!PcData.MadeByNewer(outRoot)) Out.SetFact(PcData.ReleaseFact, PcFolder.Release.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>About how much a prepared game of this system takes.</summary>
        internal static long Needs => PcTarget.Mac || PcTarget.Ios || PcTarget.Android || PcTarget.Phone ? DataDisk.GameAstc : DataDisk.Game;

        /// <summary>The room to prepare it, without what an earlier run finished.</summary>
        internal static long StillNeeds => RoomFor(File.Exists(PcData.Root) ? PcData.Root : new[] { PcData.GameFile(false), PcData.GameFile(true) }.FirstOrDefault(File.Exists));

        static long RoomFor(string file)
        {
            long there = file == null ? 0 : new FileInfo(file).Length;
            if (!PcTarget.Phone) return Math.Max(0, Needs - there);
            string textures = Path.Combine(DataPlaces.Cache, Textures);
            if (Directory.Exists(textures)) foreach (string f in Directory.GetFiles(textures, "*", SearchOption.AllDirectories)) there += new FileInfo(f).Length;
            return Math.Max(0, Needs + DataDisk.PhoneWork - there);
        }

        const string Textures = "textures";      // (among the working files: TextureCache)

        void StampTime() => Out.SetFact(PackUpdate.Made, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture));

        string Source => DataSource.Of(PcData.Format, platform, gpuHasAstc, gpuHasBc);

        // An unfinished file made for another system or graphics card is of no use here.
        /// <summary>The fact of a damaged game that is being made again, until it is whole: a run that failed or was ended leaves it for the next start's page.</summary>
        internal const string Mending = "being mended";

        void StartOver()
        {
            if (Out.Fact("source") == null || Out.Fact("source") == Source && PcData.OurTweens(outRoot)) return;
            Log("the data was made for " + Out.Fact("source") + ", this player needs " + Source + (PcData.OurTweens(outRoot) ? "" : ", with the other DOTween") + ": from the start");
            PackFiles.Delete(outRoot);
            PackFiles.MountForWriting(outRoot);
        }

        void Convert(string conv)
        {
            string srcAa = Path.Combine(DataFolder, "StreamingAssets", "AssetAssistant");
            const string Aa = "AssetAssistant/";
            // the bundles this player uses (its own build's list); without one those the game's catalog names
            var rels = new List<string>();
            string listFile = Path.Combine(conv, "bundles.txt");
            if (File.Exists(listFile))
                foreach (var l in File.ReadAllLines(listFile)) { if (l.Length > 0) rels.Add(l); }
            else
            {
                rels.AddRange(copy.Bundles);                                    // the product: the bundles the game's catalog names
                Log($"the game's catalog names {rels.Count} bundles");
            }
            if (PcEnvironment.Get("PREPARE_PATHPROBE") == "1") PathProbe(srcAa, listFile, rels);
            var missing = rels.FindAll(r => !PackFiles.Exists(Path.Combine(srcAa, r)));
            if (missing.Count > 0) { Fail($"The game data is incomplete: {missing.Count} bundles are missing, e.g. {missing[0]}."); return; }

            // A stopped conversion of the same source continues, and data that differs from what this player makes in one point only is
            // brought up to date there: another shader writer changes the bundles with shaders. Anything else starts over.
            // (StartOver: before the game's code was put into it)
            Out.SetFact("source", Source);
            if (PcGenerate.Tweens == Lustre.Graft.EditLayer.Free) Out.SetFact(PcData.TweensFact, Lustre.Graft.EditLayer.Free);
            StampRelease();
            Out.SetFact(DataPlaces.Kind, DataPlaces.KindGame);
            Out.SetFact("title", Pearl ? PcData.ShiningPearl : PcData.BrilliantDiamond);
            var shaderBundles = new HashSet<string>((Out.Fact("shader bundles") ?? "").Split('\n'));
            shaderBundles.Remove("");
            bool shadersCurrent = MadeAsHere(Out.Fact("shaders")) || MadeAsHere(Out.Fact("shaders being made"));
            if (!shadersCurrent)
            {
                if (shaderBundles.Count > 0) Log(shaderBundles.Count + " bundles with shaders are made again (another shader converter)");
                foreach (var r in shaderBundles) Out.Remove(Aa + r);
                Out.SetFact("shaders being made", ShaderIdentity);
            }
            Out.Commit();
            // (a common model with its HOME copy: that one is put first, and without it the model would count as done and stay without)
            bool Finished(string rel) => Out.TryGet(Aa + rel, out _) &&
                (!TrinityHomeGrade.CommonModel(rel).HasValue || ungraded.ContainsKey(rel) || Out.TryGet(HomeCopy(rel), out _));
            string clipWork = Path.Combine(DataPlaces.Cache, "clips");
            if (Directory.Exists(clipWork)) Directory.Delete(clipWork, true);
            // (what waited there for the clip pass when the last run was stopped is taken over below)
            string build = PcShipped.Build;
            var kept = new KeptBundles(string.IsNullOrEmpty(build) ? null : ShaderIdentity + "|" + build + "|" + Source + "|" + Pearl);

            // the files used as they are, the sounds first of all: Wwise reads them in place, and only in the first 4 GB of a file
            step = "copying the sound";
            PcStageLog.Next("sounds", 1);
            bar.Enter(PcProgress.Step.Lists);
            Status = "Copying the sound...";
            string banks = Path.Combine(DataFolder, "StreamingAssets", "Audio", "GeneratedSoundBanks", "Switch");
            if (PackFolders.Exists(banks)) PutTree(GameFiles.Bank, "Audio/GeneratedSoundBanks/" + wwisePlatform);
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return; }

            PcPrepareGc.Live("before the packs");
            step = "reading converter/shaders.pack";
            PcStageLog.Next("reading the bundles' lists", workers);
            var shaders = shaderRewriter == null ? new ShaderPack(File.ReadAllBytes(Path.Combine(conv, "shaders.pack"))) : null;
            step = "reading converter/scripts.pack";
            var scripts = PcGenerate.Scripts(conv);
            // (on a phone, which ends an app that is not in front: the shader bundles are the longest jobs)
            var keptShaders = PcTarget.Phone && PcShipped.Build != null ? KeptShaders.Open(shaderRewriter, ShaderIdentity + "|" + PcShipped.Build + "|" + Source) as KeptShaders : null;
            var ctx = new ConvertContext { Platform = platform, GpuHasAstc = gpuHasAstc, GpuHasBc = gpuHasBc, Shaders = shaders, ShaderRewriter = keptShaders ?? shaderRewriter, Scripts = scripts };
            if (Product) ctx.ClassTrees = ClassTrees.Load(ClassTreesPath);     // (the Resources bundle needs them)
            // BC -> ETC2: each texture encoded once, its copies in other bundles read back (TextureCache; LUSTRE_TEXCACHE=0: off)
            if (!gpuHasBc && PcEnvironment.Get("TEXCACHE") != "0") ctx.TextureCache = new TextureCache(DataPlaces.Work(Textures));

            PcPrepareGc.Live("the packs read");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int gcAtStart = System.GC.CollectionCount(0);               // (the converter's garbage: IL2CPP stops every worker for it)
            // 1. index: the Switch names of the shaders in the shader containers, every bundle's MonoScripts
            Now = Phase.Indexing;
            Total = 0; Done = 0;                                               // (seconds: its count would only be taken for the conversion's)
            Status = "Reading the game data...";
            var counted = new ShaderCount();
            foreach (var c in ShaderBundles)
            {
                string p = Path.Combine(srcAa, c);
                if (!PackFiles.Exists(p)) continue;
                step = "reading the shader names of " + c;
                var shaderSizes = new List<long>();
                foreach (var e in UnityFs.Read(PackFiles.ReadAllBytes(p)).Entries)
                {
                    if (e.IsStream) continue;
                    step = "reading the shader names of " + c + " (" + e.Name + ")";
                    var sf = SerializedFile.Read(e.Data, e.Name);
                    var names = new Dictionary<long, string>();
                    foreach (var o in sf.TableOrder) if (o.ClassId == 48) { names[o.PathId] = ShaderPack.ShaderName(o); shaderSizes.Add(o.Data.Length); }
                    ctx.ShaderNames[e.Name] = names;
                }
                counted.Add(c, shaderSizes);
            }
            // which bundle holds which CAB (directories only, no data): scripts a bundle keeps in another bundle are read on demand
            var cabs = new Dictionary<string, string>();
            step = "reading the bundles' directories";
            ForEach(rels, rel =>
            {
                var names = UnityFs.ReadDirectory(Path.Combine(srcAa, rel));
                lock (cabs) foreach (var n in names) cabs[n] = rel;
            });
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return; }
            var scriptCache = new Dictionary<string, Dictionary<(string, long), (string, string)>>();
            ctx.ScriptsOfFile = cab =>
            {
                lock (scriptCache)
                {
                    if (scriptCache.TryGetValue(cab, out var known)) return known;
                    Dictionary<(string, long), (string, string)> found = null;
                    if (cabs.TryGetValue(cab, out var rel))
                    {
                        found = new Dictionary<(string, long), (string, string)>();
                        foreach (var e in UnityFs.Read(PackFiles.ReadAllBytes(Path.Combine(srcAa, rel))).Entries)
                            if (!e.IsStream) foreach (var kv in ScriptPack.MonoScripts(SerializedFile.Read(e.Data, e.Name))) found[kv.Key] = kv.Value;
                    }
                    scriptCache[cab] = found;
                    return found;
                }
            };
            Log($"index {clock.Elapsed.TotalSeconds:F1} s ({cabs.Count} files, {workers} workers; {AvailableMb} MB of memory left when they were counted)");
            PcPrepareGc.Live("indexed");

            // 2. convert (big bundles first, so the last minutes are not one long file)
            Total = 0; Done = 0;                                               // (first: the step before left its full count)
            Now = Phase.Converting;
            bar.Enter(PcProgress.Step.Files);
            step = "converting the bundles";
            // The native colour bundles: the game's own, with their textures' formats, and beside them (PcMods.HomeColorsDir) a copy
            // graded to HOME's colours, which the "HOME colours" option (off by default) uses. An older preparation (the grade in the
            // game's own data, or no copies) redoes only these.
            var homeCtx = ctx.WithHomeColors();
            bool homeCurrent = Out.Fact(HomeFact) == HomeVersion || Out.Fact(HomeFact) == null;
            var waiting = kept.Left();
            var planned = new HashSet<string>(rels);
            var taken = new System.Collections.Concurrent.ConcurrentDictionary<string, Clips>();
            step = "taking over what the last run had converted";
            ForEach(new List<string>(waiting.Keys), rel =>
            {
                var b = waiting[rel];
                bool model = TrinityHomeGrade.CommonModel(rel).HasValue;
                if (!planned.Contains(rel) || Finished(rel) || !ClipsPossible(ctx.Scripts) || model && !(homeCurrent && Out.TryGet(HomeCopy(rel), out _))) { KeptBundles.Remove(b.At); return; }
                if (!kept.Take(b, PackFiles.Length(Path.Combine(srcAa, rel)), out byte[] data)) return;
                if (b.Shaders) Out.Note("shader bundles", rel);
                taken[rel] = Staged(rel, b.Clips, b.At, data, false);
            });
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped - the next start continues where it stopped."; return; }
            step = "converting the bundles";
            int there = rels.Count(r => Finished(r));
            if (there + taken.Count > 0) Log($"{there} of {rels.Count} bundles are there already, {taken.Count} more only wait for their animations");
            Done = 0;
            var todo = rels.FindAll(r => !taken.ContainsKey(r)).FindAll(r => !Finished(r) || (!homeCurrent && TrinityHomeGrade.CommonModel(r).HasValue));
            todo.Sort((a, b) => PackFiles.Length(Path.Combine(srcAa, b)).CompareTo(PackFiles.Length(Path.Combine(srcAa, a))));
            // the shader bundles before all: each is one long job (its shaders translate and compile one after another), small
            // on disk, and started near the end it kept the whole conversion waiting on it for a minute (2026-12-12, 7 workers:
            // 98% after 69 s, done after 131 s)
            for (int i = ShaderBundles.Length - 1; i >= 0; i--)
                if (todo.Remove(ShaderBundles[i])) todo.Insert(0, ShaderBundles[i]);
            // how much of the work a file is: its size, and what every file takes besides (measured: about as long as 200 KB). The shader bundles are
            // counted by their shaders, so that the files can be all done while they go on
            bool OfShaders(string r) => Array.IndexOf(ShaderBundles, r) >= 0;
            long Work(string r) => OfShaders(r) ? 0 : PackFiles.Length(Path.Combine(srcAa, r)) + 200_000;
            var bySize = todo.ToDictionary(r => r, Work);
            sizeTotal = rels.Sum(r => bySize.TryGetValue(r, out long n) ? n : Work(r));
            sizeDone = sizeTotal - bySize.Values.Sum();
            shadersLeft = todo.Count(OfShaders);
            foreach (var r in ShaderBundles) if (!bySize.ContainsKey(r)) counted.Finished(r);
            Done = rels.Count - todo.Count - (counted.Bundles - shadersLeft);  // (of a conversion taken up again: with what it had)
            Total = rels.Count - counted.Bundles;
            sizes = bySize;
            shaderCount = ctx.ShaderCount = counted;
            // (what an earlier run had finished is no part of what is left; measured with the steps' seconds in PcProgress: all workers together)
            double fileSeconds = PcTarget.Phone ? 210 : 205, shaderSeconds = PcTarget.Phone ? 100 : 36;
            double hadPart = FilesPart(0, fileSeconds, shaderSeconds);
            bar.Had(PcProgress.Step.Files, hadPart);
            bar.Count(PcProgress.Step.Files, t => (FilesPart(t, fileSeconds, shaderSeconds) - hadPart) / Math.Max(0.001, 1 - hadPart));
            clipsLeft.Clear();
            StartClipFeed(ctx.Scripts);
            foreach (var c in taken.Values) FeedClips(c);
            PcStageLog.Next("bundles and clips", workers);
            shaderStage = shadersLeft > 0 ? PcStageLog.Beside("shaders", workers) : null;
            try
            {
                ForEach(todo, rel =>
                {
                    Status = "Converting " + rel;
                    PcPrepareGc.Note(rel);
                    // (its HOME copy first: with the bundle itself in the data file, the bundle counts as done)
                    if (TrinityHomeGrade.CommonModel(rel).HasValue)
                        try { WriteHomeColors(Path.Combine(srcAa, rel), rel, homeCtx); }
                        catch (Exception x) when (!SourceFiles.Stops(x) && MissingParts.WasMissing(Out, Aa + rel))
                        {
                            Log("no HOME colours for " + rel + ": " + x);      // (the second try: the model itself is worth more)
                            ungraded[rel] = true;
                        }
                    if (Finished(rel)) return;
                    var stats = new Dictionary<string, int>();
                    byte[] outb = BundleConverter.ConvertBundle(PackFiles.ReadAllBytes(Path.Combine(srcAa, rel)), rel, ctx, stats);
                    bool hasShaders = stats.TryGetValue("shaders_converted", out int withShaders) && withShaders > 0;
                    if (hasShaders)
                        Out.Note("shader bundles", rel);                                // (before the bundle itself is put)
                    // one with animation clips is not final yet: it waits among the working files for the clip pass
                    if (stats.TryGetValue("clips", out int nc) && nc > 0 && ClipsPossible(ctx.Scripts))
                    {
                        FeedClips(Staged(rel, nc, kept.Put(rel, PackFiles.Length(Path.Combine(srcAa, rel)), nc, hasShaders, outb), outb, false));
                    }
                    else Put(Aa + rel, outb);
                });
            }
            finally
            {
                shaderStage?.Dispose();                                        // (stopped before they were done)
                PcStageLog.Next("the last clips", 2);
                FinishClipFeed(); ctx.ClassTrees?.Save(ClassTreesPath); sizes = null;
            }
            Log($"convert {clock.Elapsed.TotalSeconds:F1} s ({System.GC.CollectionCount(0) - gcAtStart} garbage collections)");
            Log("convert time (summed over " + workers + " workers): " + BundleConverter.TimeSummary());
            if (keptShaders != null)
            {
                Log($"shaders: {keptShaders.Taken} from a run that was stopped, {keptShaders.Made} converted");
                if (!cancel) KeptShaders.Clear();                              // (the bundles they are in are in the data file)
            }
            if (ctx.TextureCache != null)
                Log($"texture cache: {ctx.TextureCache.Hits} copies read back ({ctx.TextureCache.HitBytes / 1048576} MB), {ctx.TextureCache.Misses} encoded");
            PcPrepareGc.Live("converted");
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped - the next start continues where it stopped."; return; }
            if (Errors.Count > 0)
            {
                lock (Errors) foreach (var e in Errors) Log("not converted: " + e);
                if (stopped || !MissingParts.GoOn(Out, failed.Keys.Select(r => Aa + r)))
                {
                    Status = (failed.Count == 1 ? "One file" : failed.Count + " files") + " of the game could not be converted. Start Lustre again to try once more.";
                    lock (Errors) Errors.Insert(0, Status);                    // (the page shows the first few)
                    FailedIn = Now; Now = Phase.Failed;
                    return;
                }
                lock (Errors) Errors.Clear();                                  // (the end of this run says what is missing)
            }
            ctx.TextureCache?.Remove();                                        // (kept above for a resumed conversion)

            // 2b. the animation clips in Unity 7's layout, with Unity's own blobs (PcClipBlobs, ClipUpgrade)
            step = "rewriting the animation clips";
            if (!UpgradeClips(ctx.Scripts))
            {
                // data.json is not written, so the next start continues here (the bundles are done) and retries the clips left
                Fail("The animation clips could not be converted: the game window stopped answering. Start Lustre again to finish.");
                return;
            }
            Log($"clips {clock.Elapsed.TotalSeconds:F1} s");
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped - the next start continues where it stopped."; return; }

            // 2c. the game's Resources (players that ship none: PcResources)
            if (!ConvertResources(conv, ctx)) return;

            // 3. the rest as it is
            Now = Phase.Copying;
            bar.Enter(PcProgress.Step.Finishing);
            step = "copying the movies";
            PcStageLog.Next("movies", 1);
            Status = "Copying the movies...";
            Put(Aa + "Dpr.bin", PackFiles.ReadAllBytes(Path.Combine(srcAa, "Dpr.bin")));
            string movies = Path.Combine(DataFolder, "StreamingAssets", "Movie");
            if (PackFolders.Exists(movies)) PutTree(GameFiles.Movie, "Movie");
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return; }
            Log($"copy {clock.Elapsed.TotalSeconds:F1} s");

            // everything that was planned has to be there: a file that lacks something is not called finished, the next start goes on with it
            step = "checking that everything is there";
            PcStageLog.Next("finishing the file", 1);
            var lost = rels.FindAll(r => !Finished(r)).Select(r => Aa + r).ToList();
            if (PackFolders.Exists(movies))
                lost.AddRange(copy.Below(GameFiles.Movie)
                    .Select(f => "Movie/" + f.Substring(movies.Length + 1).Replace('\\', '/')).Where(m => !Out.TryGet(m, out _)));
            if (!Out.TryGet(Aa + "Dpr.bin", out _)) lost.Add(Aa + "Dpr.bin");
            if (Product && !Out.TryGet(ResourcesRel, out _)) lost.Add(ResourcesRel);
            foreach (var m in lost) Log("not in the data file: " + m);
            if (lost.Count > 0 && !MissingParts.GoOn(Out, lost))
            {
                Fail((lost.Count == 1 ? "One file of the game is" : lost.Count + " files of the game are") + $" missing in the prepared data, e.g. {lost[0]}. Start Lustre again: it makes only what is missing.");
                return;
            }
            if (lost.Count > 0)
            {
                Log(MissingParts.Text(lost));
                Notice = PcCopyWords.Lost(language, lost);
            }
            else Out.SetFact(MissingParts.Fact, null);
            if (lost.Count == 0) Log($"complete: {rels.Count} bundles, {rels.Count(r => TrinityHomeGrade.CommonModel(r).HasValue) - ungraded.Count} HOME copies");

            Out.SetFact(HomeFact, HomeVersion);                                // (not before: a Commit on the way would make copies of older fits count)
            Out.SetFact("format", PcData.Format.ToString());
            if (!MadeAsHere(Out.Fact("shaders"))) Out.SetFact("shaders", ShaderIdentity);      // (what an earlier converter made keeps its name)
            Out.SetFact("shaders being made", null);
            Out.SetFact("clip blobs", PcClipBlobs.BlobVersion.ToString());
            StampTime();
            Out.SetFact(Mending, null);
            Out.SetFact(DataPlaces.Ready, "1");
            step = "finishing the data file";
            Out.Commit();
            Log($"{Out.FilePath}: {Out.Count} entries, {new FileInfo(Out.FilePath).Length / 1048576} MB, {clock.Elapsed.TotalSeconds:F1} s");
            PcData.Invalidate();
            // the installed mods' move, Mega scene and weather bundles: a reconversion leaves the mods as they are, so the
            // stale ones are compiled again here too and this prepare ends current (the next start would otherwise do it)
            UpgradeMoveBundles();
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return; }
            Status = "Done.";
            bar.Done();
            Now = Phase.Done;
        }

        // ------------------------------------------------------------------ the game's Resources (ResourcesBundle, PcResources)

        string ClassTreesPath => Path.Combine(outRoot, "Lustre", "class_trees.bin");
        // 2 (1.2.0): the game's sheet of signs (TMP_SpriteAsset) keeps the places of its pictures. A bundle of format 1 works without them.
        const int ResourcesFormat = 2, ResourcesOldest = 1;
        const string ResourcesRel = "Lustre/" + PcResources.FileName;

        /// <summary>This player ships no game content (StreamingAssets/Lustre/bootstrap.txt): it converts the game's Resources too.</summary>
        static bool Product => File.Exists(Path.Combine(PcShipped.Dir, "bootstrap.txt"));

        // what the Resources bundle is made with: the data file's fact PcResources.Stamp says it once the bundle is whole
        string ResourcesWant => ResourcesBy(ShaderIdentity);
        string ResourcesBy(string shaders, int format = ResourcesFormat) => "resources " + format + ", platform " + platform + ", " + (gpuHasAstc ? "astc" : "rgba") + (gpuHasBc ? "" : ", etc2") +
                                (shaders == null ? "" : ", shaders " + shaders);
        bool ResourcesMadeAsHere(string stamp, int format = ResourcesFormat) => stamp == ResourcesBy(ShaderIdentity, format) ||
            ShaderRewriters.IsDefault(shaderRewriter) && ShaderRewriters.SameOutput != null && ShaderRewriters.SameOutput.Any(i => stamp == ResourcesBy(i, format));

        bool ResourcesOf(int format) => ResourcesMadeAsHere(Out.Fact(PcResources.Stamp), format) && PcResources.Whole(PcResources.PathIn(outRoot), out _);
        bool ResourcesCurrent => !Product || ResourcesOf(ResourcesFormat);

        /// <summary>Good enough to play with when the player's copy is gone: this format's, or an earlier one's that lacks only what Improves names.</summary>
        bool ResourcesUsable => !Product || Enumerable.Range(ResourcesOldest, ResourcesFormat - ResourcesOldest + 1).Any(ResourcesOf);

        /// <summary>The dump's romfs/Data/resources.assets -> Lustre/resources.bundle in the data file, for a player that ships none (a
        /// development player has the game's Resources built in). Kept when made by this format for this platform already.
        /// ctx: the conversion's (its class trees); null: a context of its own, the trees from class_trees.bin or the bundles.
        /// False: failed or stopped (Fail / Now say which).</summary>
        bool ConvertResources(string conv, ConvertContext ctx)
        {
            if (ResourcesCurrent) return true;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Now = Phase.Converting;
            step = "converting the game's Resources";
            PcStageLog.Next("start-up assets", 1);
            Status = "Converting the game's start-up assets...";
            Out.SetFact(PcResources.Stamp, null);
            if (ctx == null)
            {
                string missing = Missing(shaderRewriter, conv);
                if (missing != null) { Fail(missing); return false; }
                ctx = new ConvertContext
                {
                    Platform = platform, GpuHasAstc = gpuHasAstc, GpuHasBc = gpuHasBc, ShaderRewriter = shaderRewriter,
                    Shaders = shaderRewriter == null ? new ShaderPack(File.ReadAllBytes(Path.Combine(conv, "shaders.pack"))) : null,
                    Scripts = PcGenerate.Scripts(conv),
                };
            }
            var classes = ctx.ClassTrees ?? ClassTrees.Load(ClassTreesPath);
            var need = ResourcesBundle.NeededClasses(DataFolder, out string unityVersion);
            if (classes.Missing(unityVersion, need).Count > 0)
            {
                // a conversion that kept no trees (resumed from an older player): the bundles, largest first, find them in seconds
                step = "reading the type trees of the game's bundles";
                string srcAa = Path.Combine(DataFolder, "StreamingAssets", "AssetAssistant");
                var files = new List<string>(PackFolders.GetFiles(srcAa, "*", SearchOption.AllDirectories));
                files.RemoveAll(f => Path.GetFileName(f) == "Dpr.bin");
                files.Sort((a, b) => PackFiles.Length(b).CompareTo(PackFiles.Length(a)));
                var still = classes.Scan(files, unityVersion, need, () => cancel);
                if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return false; }
                if (still.Count > 0) { Fail("The game's bundles hold no type tree of class " + string.Join(", ", still) + " (needed for its Resources)."); return false; }
            }
            classes.Save(ClassTreesPath);
            string gen = PcGenerate.GeneratedDir;
            if (!File.Exists(Path.Combine(gen, "UnityEngine.CoreModule.dll"))) { Fail("The game's generated code is missing (" + gen + "); its Resources need it."); return false; }
            step = "building the game's Resources bundle";
            var shaders = ctx.Shaders;
            bool Known(string name)
            {
                if (ctx.ShaderRewriter != null) return true;              // (a shader writer converts every Shader from its own programs)
                if (shaders == null) return false;
                try { shaders.Find(ResourcesBundle.Container, name, out _); return true; } catch (ConvertException) { return false; }
            }
            var built = ResourcesBundle.Build(DataFolder, classes, new ScriptTrees(gen), ResourcesAssembly, Known);
            foreach (var n in built.Notes) Log("resources: " + n);
            if (built.DroppedShaders.Count > 0)
                Log("resources: no build of " + string.Join(", ", built.DroppedShaders) + " in the shader pack: their materials keep no shader");
            step = "converting the game's Resources bundle";
            var stats = new Dictionary<string, int>();
            byte[] outb = BundleConverter.ConvertBundle(built.Archive, ResourcesBundle.Container, ctx, stats);
            built.Archive = null;
            if (stats.TryGetValue("clips", out int nc) && nc > 0 && ClipsPossible(ctx.Scripts))
            {
                step = "rewriting the Resources' animation clips";
                var item = Staged("../" + ResourcesRel, nc, Path.Combine(DataPlaces.Work("clips"), "resources"), outb);
                clipsLeft.Clear();
                if (!ClipPass(ctx.Scripts, new[] { new List<Clips> { item } }, 1, false, "resources clips") || clipsLeft.Count > 0)
                {
                    if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return false; }
                    Put(ResourcesRel, outb);                                    // (its clips are converted at load)
                    Drop(item);
                    clipsLeft.Clear();
                }
            }
            else Put(ResourcesRel, outb);
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return false; }
            Out.SetFact(PcResources.Stamp, ResourcesWant);
            Log($"resources: {built.Paths} Resources paths, {built.Objects} objects, {built.Scripts} scripts ({outb.Length / 1024} KB), {clock.Elapsed.TotalSeconds:F1} s");
            return true;
        }

        /// <summary>The assembly file that holds a script class in this player, for a MonoScript the Switch build wrote: the named
        /// assembly when it is loaded and defines the class, else a loaded assembly other than the game's that does (the Wwise
        /// integration: AkWwise), else the game assembly (the game's own libraries - AssetAssistant, nn, DebugLog, DOTween Pro's
        /// scripts - are flattened into it, EditLayer). A loaded named assembly without the class keeps its name.</summary>
        static string ResourcesAssembly(string asm, string ns, string cls)
        {
            string full = (string.IsNullOrEmpty(ns) ? "" : ns + ".") + cls.Replace('/', '+');
            string bare = asm.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? asm.Substring(0, asm.Length - 4) : asm;
            var loaded = AppDomain.CurrentDomain.GetAssemblies();
            System.Reflection.Assembly named = null;
            foreach (var a in loaded) if (a.GetName().Name == bare) { named = a; break; }
            if (named != null && named.GetType(full, false) != null) return asm;
            foreach (var a in loaded)
            {
                if (a.IsDynamic || a.GetName().Name == PcGameAssembly.Name) continue;
                try { if (a.GetType(full, false) != null) return a.GetName().Name + ".dll"; } catch (Exception) { }
            }
            return named != null ? asm : PcGameAssembly.Name + ".dll";
        }

        /// <summary>Installed move, Mega scene and weather shader bundles made by an older converter (their converter.stamp below
        /// MoveBundleUpgrade.ConverterVersion) are compiled again from the sources their import left. A bundle that fails stays
        /// as it is, as at import.</summary>
        void UpgradeMoveBundles()
        {
            step = "updating the move and weather shader bundles";
            PcStageLog.Next("move shaders of the mods", workers);
            try
            {
                string template = Path.Combine(outRoot, "AssetAssistant", "Dpr", "shaders");
                var mods = DataPlaces.ModRoots();
                MoveBundleUpgrade.Rebuild(mods, template,
                    (move, i, n) => { Now = Phase.Converting; Status = "Updating move shaders " + (i + 1) + "/" + n + "..."; },
                    Log, () => cancel);
                foreach (string notice in ZaPostChain.ImportNotices(mods)) Log(notice);
            }
            catch (OperationCanceledException) { }               // (the next prepare finds the rest)
        }

        /// <summary>The data file's fact that says which grade its HOME copies have. BUMP the version when the grade of BDSP's own
        /// Pokémon changes: the next preparation makes the HOME copies again, on converted data too (UpgradeHomeColors).</summary>
        const string HomeFact = "home colours", HomeVersion = "3";
        const double HomeShare = 0.1;                                          // (of the files' time)

        void WriteHomeColors(string src, string rel, ConvertContext homeCtx)
        {
            var hs = new Dictionary<string, int>();
            byte[] graded = BundleConverter.ConvertBundle(PackFiles.ReadAllBytes(src), rel, homeCtx, hs);
            if (hs.ContainsKey("home_colors")) { Put(HomeCopy(rel), graded); return; }
            Out.Remove(HomeCopy(rel));                            // (nothing to grade: the game's own file serves)
            ungraded[rel] = true;
        }
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> ungraded = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        static string HomeCopy(string rel) => PcMods.HomeColorsDir + "/AssetAssistant/" + rel;

        /// <summary>Converted data whose HOME copies were graded with older fits: only these are made again, from the dump. A copy
        /// that fails stays as it is.</summary>
        void UpgradeHomeColors()
        {
            step = "updating the HOME colours";
            PcStageLog.Next("HOME colours", workers);
            string srcAa = Path.Combine(DataFolder, "StreamingAssets", "AssetAssistant"), folder = Path.Combine(srcAa, "Pokemon Database", "pokemons", "common");
            if (cancel || Out.Fact(HomeFact) == HomeVersion || !PackFolders.Exists(folder)) return;
            var todo = new List<string>();
            foreach (var f in PackFolders.GetFiles(folder))
            {
                string rel = f.Substring(srcAa.Length + 1).Replace('\\', '/');
                if (TrinityHomeGrade.CommonModel(rel).HasValue) todo.Add(rel);
            }
            if (todo.Count == 0) return;
            Now = Phase.Converting; Total = todo.Count; Done = 0;
            bar.Enter(PcProgress.Step.Files);
            bar.Count(PcProgress.Step.Files, _ => Done / (double)Total);
            Status = "Updating the HOME colours...";
            var homeCtx = new ConvertContext { Platform = platform, GpuHasAstc = gpuHasAstc, GpuHasBc = gpuHasBc }.WithHomeColors();
            int made = 0;
            ForEach(todo, rel =>
            {
                try { WriteHomeColors(Path.Combine(srcAa, rel), rel, homeCtx); }
                catch (Exception x) { Log("HOME colours of " + rel + " kept as they were: " + x.Message); return; }
                Interlocked.Increment(ref made);
            });
            if (!cancel) Out.SetFact(HomeFact, HomeVersion);
            Log($"HOME colours: {made} of {todo.Count} copies made again");
        }

        /// <summary>The game is converted already: this RomFS's edition is added, a data file with its movies (the rest is the same,
        /// PcEdition).</summary>
        void AddEdition()
        {
            string name = Pearl ? PcData.ShiningPearl : PcData.BrilliantDiamond, movies = Path.Combine(DataFolder, "StreamingAssets", "Movie");
            Now = Phase.Copying;
            if (!(Pearl ? PcEdition.HasPearl : PcEdition.HasDiamondMovies) && PackFolders.Exists(movies))
            {
                step = "copying " + name + "'s movies";
                Status = "Adding " + name + ": copying its movies...";
                string game = outRoot, file = PcData.GameFile(Pearl);
                PackFiles.Mount(game).Commit();
                try
                {
                    outRoot = file;
                    PackFiles.MountForWriting(file);
                    PutTree(GameFiles.Movie, "Movie");
                    if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return; }
                    Out.SetFact(DataPlaces.Kind, DataPlaces.KindEdition);
                    Out.SetFact("title", name);
                    Out.SetFact(DataPlaces.Ready, "1");
                    Out.Commit();
                    Log("added " + name + ": " + Out.Count + " movies");
                }
                finally { PackFiles.Close(file); outRoot = game; }
            }
            Out.Commit();                                    // (Done lets the first start restart the player: nothing may be left to write)
            Status = name + " added.";
            bar.Done();
            Now = Phase.Done;
        }

        /// <summary>A converted bundle whose animation clips are still in the 2019 layout, waiting among the working files.</summary>
        sealed class Clips { public string Rel, At, Here; public int Count; }

        /// <summary>Puts such a bundle among the working files. Unity loads it to hand over its clips, and refuses one of another system: for a
        /// phone prepared on a PC it gets a copy with this system's number (Here). Desktops take each other's.</summary>
        Clips Staged(string rel, int count, string at, byte[] bundle, bool write = true)
        {
            if (write) File.WriteAllBytes(at, bundle);
            var c = new Clips { Rel = rel, Count = count, At = at, Here = at };
            if (clipsAs == 0) return c;
            var a = UnityFs.Read(bundle);
            foreach (var e in a.Entries) if (!e.IsStream) SerializedFile.SetPlatform(e.Data, clipsAs);
            c.Here = at + ".here";
            File.WriteAllBytes(c.Here, a.Write());
            return c;
        }

        // (the copy for this system stays until the bundle is through: a second try needs it as well)
        static void Drop(Clips c) { if (c.Here != c.At) { File.Delete(c.Here); c.Here = c.At; } }

        // what a clip pass could not finish (its files are still there)
        readonly List<Clips> clipsLeft = new List<Clips>();

        /// <summary>The bundles the clip pass during the conversion left: their clips in Unity 7's layout, with the blobs Unity builds for
        /// them (ClipPass), and then into the data file.</summary>
        bool UpgradeClips(ScriptPack pack)
        {
            var todo = new List<Clips>(clipsLeft);
            clipsLeft.Clear();
            if (todo.Count == 0) return true;
            Status = "Converting the animation clips...";
            Total = todo.Count; Done = 0;
            IEnumerable<List<Clips>> Chunks()
            {
                for (int i = 0; i < todo.Count; i += ClipBatch) yield return todo.GetRange(i, Math.Min(ClipBatch, todo.Count - i));
            }
            if (!ClipPass(pack, Chunks(), workers, true, "clip pass")) return false;
            // (one that failed twice goes in as it is: its clips are converted at load)
            foreach (var c in clipsLeft) { Put("AssetAssistant/" + c.Rel, File.ReadAllBytes(c.At)); KeptBundles.Remove(c.At); Drop(c); }
            clipsLeft.Clear();
            return true;
        }

        const int ClipBatch = 16;
        static bool ClipsPossible(ScriptPack pack) => pack != null && pack.ClassTree(ClipUpgrade.AnimationClip, out _) != null;

        // the clip pass during the convert step (2026-11-29, Pixel 9: the pass after it took 69 s, 65 of them Unity loading the
        // bundles on the main thread - idle the whole convert step): each converted bundle with clips is fed here as it is written;
        // a thread hands them to the main thread in batches and two more rewrite them. FinishClipFeed waits for it.
        System.Collections.Concurrent.BlockingCollection<Clips> clipFeed;
        Thread clipFeedThread;

        void StartClipFeed(ScriptPack pack)
        {
            if (!ClipsPossible(pack) || PcEnvironment.Get("CLIPS_AFTER") == "1") return;
            var feed = new System.Collections.Concurrent.BlockingCollection<Clips>();
            IEnumerable<List<Clips>> Batches()
            {
                // one bundle as soon as there is one, then whatever else is waiting (up to a batch)
                while (feed.TryTake(out var first, Timeout.Infinite))
                {
                    var b = new List<Clips> { first };
                    while (b.Count < ClipBatch && feed.TryTake(out var more)) b.Add(more);
                    yield return b;
                }
            }
            clipFeed = feed;
            clipFeedThread = new Thread(() =>
            {
                try { ClipPass(pack, Batches(), 2, false, "clips during the conversion"); }
                catch (Exception x) { Log("clips during the conversion stopped: " + x.GetType().Name + ": " + x.Message); }
                foreach (var c in feed.GetConsumingEnumerable()) lock (clipsLeft) clipsLeft.Add(c);      // (what it did not take)
            }) { IsBackground = true, Name = "Lustre clip feed" };
            clipFeedThread.Start();
        }

        void FeedClips(Clips c)
        {
            if (clipFeed != null) clipFeed.Add(c);
            else lock (clipsLeft) clipsLeft.Add(c);
        }

        void FinishClipFeed()
        {
            if (clipFeed == null) return;
            clipFeed.CompleteAdding();
            clipFeedThread.Join();
            clipFeed = null; clipFeedThread = null;
        }

        /// <summary>The bundles of `batches`: this thread hands each batch to the main thread (loading them is Unity's work), `rewriters`
        /// threads rewrite them meanwhile; each one done goes into the data file. A bundle Unity hands nothing for keeps its clips as they
        /// are (converted at load); why is logged. One that fails goes to clipsLeft. progress: counts into Done.
        /// False when the main thread did not answer: the bundles left stay to do (the caller must not finish the data).</summary>
        bool ClipPass(ScriptPack pack, IEnumerable<List<Clips>> batches, int rewriters, bool progress, string label)
        {
            bool answered = true;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int gc0 = System.GC.CollectionCount(0);
            long fileTicks = 0, rd0 = ClipUpgrade.ReadTicks, rw0 = ClipUpgrade.RewriteTicks, wr0 = ClipUpgrade.WriteTicks;
            var stats = new Dictionary<string, int>();
            var reasons = new Dictionary<string, int>();
            int rewritten = 0, handed = 0;
            var queue = new System.Collections.Concurrent.BlockingCollection<(Clips c, Dictionary<string, byte[]> blobs)>(64);
            void Finished(Clips c, byte[] data)
            {
                Put(PackFile.Clean(c.Rel.StartsWith("../", StringComparison.Ordinal) ? c.Rel.Substring(3) : "AssetAssistant/" + c.Rel), data);
                KeptBundles.Remove(c.At);
                Drop(c);
                if (progress) Interlocked.Increment(ref Done);
            }
            void Left(Clips c) { lock (clipsLeft) clipsLeft.Add(c); }
            void Reason(string r) { lock (reasons) { reasons.TryGetValue(r, out int n); reasons[r] = n + 1; } }
            var threads = new List<Thread>();
            for (int w = 0; w < rewriters; w++)
            {
                var th = new Thread(() =>
                {
                    foreach (var item in queue.GetConsumingEnumerable())
                    {
                        try
                        {
                            var mine = new Dictionary<string, int>();
                            PcPrepareGc.Note("clips " + item.c.Rel);
                            long f0 = System.Diagnostics.Stopwatch.GetTimestamp();
                            byte[] src = File.ReadAllBytes(item.c.At);
                            Interlocked.Add(ref fileTicks, System.Diagnostics.Stopwatch.GetTimestamp() - f0);
                            byte[] up = ClipUpgrade.Upgrade(src, item.blobs, pack, mine, item.c.Rel);
                            long f1 = System.Diagnostics.Stopwatch.GetTimestamp();
                            Finished(item.c, up ?? src);
                            Interlocked.Add(ref fileTicks, System.Diagnostics.Stopwatch.GetTimestamp() - f1);
                            if (up != null) Interlocked.Increment(ref rewritten);
                            else Reason("no file with a blob for each of its clips");
                            lock (stats) foreach (var kv in mine) Stats.Add(stats, kv.Key, kv.Value);
                        }
                        catch (Exception x)
                        {
                            Reason("rewrite failed: " + x.GetType().Name);
                            Left(item.c);
                        }
                    }
                }) { IsBackground = true, Name = "Lustre clips " + w };
                threads.Add(th);
                th.Start();
            }
            try
            {
                foreach (var part in batches)
                {
                    if (cancel) break;
                    handed += part.Count;
                    var res = PcClipBlobs.CaptureManyFromWorker(part.ConvertAll(c => (c.Here, c.Count)));
                    if (res == null) { Reason("the main thread did not answer (the rest stays for the next start)"); answered = false; part.ForEach(Left); break; }
                    for (int j = 0; j < part.Count; j++)
                    {
                        if (res[j].failed) { Reason(res[j].problem); Left(part[j]); }        // (the next pass tries it again)
                        else if (res[j].blobs == null || res[j].blobs.Count == 0) { Reason(res[j].problem ?? "nothing handed over"); Finished(part[j], File.ReadAllBytes(part[j].At)); }
                        else queue.Add((part[j], res[j].blobs));
                    }
                }
            }
            finally
            {
                queue.CompleteAdding();
                foreach (var th in threads) th.Join();
            }
            if (handed == 0) return answered;
            stats.TryGetValue("clips upgraded", out int ok);
            stats.TryGetValue("clips kept (no blob or a repeated name)", out int left);
            stats.TryGetValue("clips by the slow path", out int slow);
            stats.TryGetValue("clips where the fast and slow paths differ", out int differ);
            if (slow > 0 || ClipUpgrade.Verify) Log($"{label}: clips by the slow path {slow}" + (ClipUpgrade.Verify ? $", fast and slow paths differ in {differ}" : ""));
            var why = new List<string>();
            foreach (var kv in reasons) why.Add(kv.Value + " " + kv.Key);
            double F = System.Diagnostics.Stopwatch.Frequency;
            Log($"{label} time (summed over {rewriters} rewriters): read+unpack {(ClipUpgrade.ReadTicks - rd0) / F:F1} s, rewrite {(ClipUpgrade.RewriteTicks - rw0) / F:F1} s, " +
                $"pack {(ClipUpgrade.WriteTicks - wr0) / F:F1} s, file I/O {fileTicks / F:F1} s; {System.GC.CollectionCount(0) - gc0} garbage collections; " +
                $"incremental GC {incrementalGc}");
            Log($"{label}: {ok} clips in Unity 7's layout, {left} kept in rewritten files; {rewritten} of {handed} bundles rewritten in " +
                $"{clock.Elapsed.TotalSeconds:F1} s (blob version {PcClipBlobs.BlobVersion}; so far: {PcClipBlobs.StageSummary()})" +
                (why.Count > 0 ? "; not rewritten: " + string.Join(", ", why) : ""));
            return answered;
        }

        void ForEach(List<string> items, Action<string> work)
        {
            int next = -1;
            BadCopyException broken = null;                         // (the player's copy is damaged: no file more, and its own words)
            var threads = new List<Thread>();
            for (int t = 0; t < workers; t++)
            {
                var th = new Thread(() =>
                {
                    while (!cancel && broken == null)
                    {
                        int i = Interlocked.Increment(ref next);
                        if (i >= items.Count) break;
                        try { work(items[i]); }
                        catch (BadCopyException x) { broken = x; }
                        catch (Exception x)
                        {
                            if (SourceFiles.Stops(x) || x is OutOfMemoryException) stopped = true;
                            failed[items[i]] = true;
                            lock (Errors) { if (Errors.Count < 50) Errors.Add(items[i] + ": " + x.GetType().Name + ": " + x.Message); }
                        }
                        if (sizes == null || Array.IndexOf(ShaderBundles, items[i]) < 0) Interlocked.Increment(ref Done);
                        if (sizes is { } s && s.TryGetValue(items[i], out long size))
                        {
                            Interlocked.Add(ref sizeDone, size);
                            if (Array.IndexOf(ShaderBundles, items[i]) >= 0 && Interlocked.Decrement(ref shadersLeft) == 0) shaderStage?.Dispose();
                        }
                    }
                }) { IsBackground = true, Name = "Lustre convert " + t };
                threads.Add(th);
                th.Start();
            }
            foreach (var th in threads) th.Join();
            if (broken != null) throw new BadCopyException(broken.Message);
        }

        /// <summary>A folder's files into the data file, those with the same size there already left as they are.</summary>
        // (folder: one of GameFiles' names)
        void PutTree(string folder, string to)
        {
            string from = copy.At(folder);
            foreach (var f in copy.Below(folder))
            {
                if (cancel) return;
                string rel = to + "/" + f.Substring(from.Length + 1).Replace('\\', '/');
                if (Out.TryGet(rel, out var had) && had.Length == PackFiles.Length(f)) continue;
                Put(rel, PackFiles.ReadAllBytes(f));
            }
        }
    }
}
#endif
