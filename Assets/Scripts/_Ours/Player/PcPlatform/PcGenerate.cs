#if !SWITCH
// PC platform layer: the game's code, generated inside the player from the user's own ExeFS + metadata (docs/PLAYER_PACKAGING.md
// 1a).
//
// Generation: our Cpp2IL fork in-process (Cpp2IL.Core.Api.InProcessGeneration; plain C#, no native libraries, no platform crypto;
// its assemblies come from the setup stage generator into Assets/Plugins/Cpp2IL). The game assembly, two routes:
//   - edit layer (when the player carries StreamingAssets/Lustre/editlayer, setup stage `editlayer`): the generated assemblies + our
//     patch assembly made into the player's game assembly (Lustre.Graft.EditLayer) - no uDPR game-code body runs after the first start;
//   - splice (older): the profile's validated splice list put into the player's own game assembly (Lustre.Graft.GraftApi).
// Install: on the desktops (CoreCLR) the result replaces Managed/Assembly-CSharp.dll, which Unity loads at the next start.
// PcPrepare runs all three at the first start.
//
// Profiles (StreamingAssets/Lustre/generator, committed; <id>/keys.txt is not - setup stage generator): profiles.tsv, one line per
// supported game:
//   id <tab> name <tab> sha256(exefs/main) <tab> sha256(global-metadata.dat) <tab> key functions file <tab> imports file <tab> EH helpers
// <id>/outputs.sha256 (sha256sum format): every DLL the generator must write for that game - a mismatch fails the run (its
// `#` lines name the generation inputs the hashes are for: the edit layer's inline-lift lists, which the bundle carries);
// <id>/keys.txt: the validated splice list (method keys as Lustre.Graft names them).
//
// Test hook: Lustre.x86_64 -batchmode -nographics --generate-only --dump <folder with exefs/ + romfs/> --out <dir> [--graft]
// generates at start-up and exits (0 ok, 1 failed, 2 bad arguments), writing <out>/generate_result.txt; --graft then also grafts
// into <out>/code/Assembly-CSharp.dll from this player's own Managed/ (no install).
// (Moved here from the project's Cpp2IL harness. The generation itself is Cpp2IL.Core's; this class drives it.)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lustre.Graft;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public static class PcGenerate
    {
        public sealed class Profile
        {
            public string Id, Name, MainSha256, MetadataSha256, KeyFunctions, Imports, EhHelpers;
            public Dictionary<string, string> Outputs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public sealed class Result
        {
            public bool Ok;
            public bool BadInput;      // the dump, not the generator: missing files, an unsupported or mixed version (exit code 2)
            public bool NoThread;      // this device refuses a thread with the stack the generator needs
            public string Problem;
            public Profile Profile;
            public double Seconds;
            public int Spliced;
        }

        /// <summary>The profiles folder (on Android extracted from the APK with the player's other StreamingAssets/Lustre files).</summary>
        public static string Dir => Path.Combine(PcShipped.Dir, "generator");

        /// <summary>The edit layer bundle (setup stage editlayer), or null when this player has none.</summary>
        public static EditLayer.Bundle EditLayerBundle()
        {
            var dir = Path.Combine(PcShipped.Dir, "editlayer");
            return EditLayer.Load(Directory.Exists(dir) ? dir : null);
        }

        static string tweens;

        /// <summary>Which DOTween this player was built with (EditLayer.Bundle.Tweens): what it converts with one does not fit a player with the
        /// other. Pro also without an edit layer, as every released Lustre is.</summary>
        public static string Tweens
        {
            get
            {
                if (tweens != null) return tweens;
                try { return tweens = EditLayerBundle()?.Tweens ?? EditLayer.Pro; }
                catch (Exception) { return EditLayer.Pro; }              // (a broken edit layer: the step that needs it says so)
            }
        }

        /// <summary>The converter's script layouts (converter/scripts.pack). They decide what becomes of the game's animation components, and
        /// have to do it for the DOTween this player has. (A player with the game's bundles in it converts only mods, and its pack is its own.)</summary>
        public static PcConvert.ScriptPack Scripts(string converterDir)
        {
            var pack = new PcConvert.ScriptPack(File.ReadAllBytes(Path.Combine(converterDir, "scripts.pack")));
            if (!PcData.BuiltIn && pack.MigratesAnimation != (Tweens == EditLayer.Free))
                throw new InvalidDataException("converter/scripts.pack and the edit layer of this player were built with different DOTweens");
            return pack;
        }

        /// <summary>The debug view table's texts (PcDebugViewText) from the user's metadata into <paramref name="outFile"/>, when the
        /// edit layer bundle lists them (dvt_literals.txt).</summary>
        public static void WriteDebugViewTexts(string metadata, string outFile, Action<string> log)
        {
            var bundle = EditLayerBundle();
            if (bundle == null || metadata == null || !File.Exists(bundle.Path("dvt_literals.txt"))) return;
            PcDebugViewText.Write(metadata, bundle.Path("dvt_literals.txt"), outFile, log);
            if (File.Exists(bundle.Path("game_literals.txt")))
                PcDebugViewText.WriteLiterals(metadata, bundle.Path("game_literals.txt"),
                    Path.Combine(Path.GetDirectoryName(outFile), PcDebugViewText.LiteralsFileName), log);
        }

        /// <summary>The assemblies the game's code is built against: the player's own Managed/ on the desktops, and on a phone, whose player has none, their
        /// signatures only, shipped with it (setup/stages/product.py). Null in a player without them. Main thread (Unity's paths).</summary>
        public static string References()
        {
            if (PcGameAssembly.ManagedDir() is string managed) return managed;
            var shipped = Path.Combine(PcShipped.Dir, "references");
            return File.Exists(Path.Combine(shipped, "Lustre.Player.dll")) ? shipped : null;
        }

        /// <summary>Working folder of the first start's build; the finished game assembly goes into the data file (PcGameAssembly.CodeDir).</summary>
        public static string BuildDir => PcConvert.DataPlaces.Work("code");

        /// <summary>Where the generator writes the game's assemblies.</summary>
        public static string GeneratedDir => Path.Combine(BuildDir, "gen");

        /// <summary>A Shining Pearl profile (its name; a release can leave an edition out: release.py --without-edition).</summary>
        public static bool IsPearl(Profile p) => p.Name.StartsWith("Shining Pearl", StringComparison.OrdinalIgnoreCase);

        /// <summary>The editions this player generates the game's code for, for the texts that ask for a dump: "Brilliant Diamond",
        /// "Brilliant Diamond or Shining Pearl" (both while the profiles cannot be read).</summary>
        public static string Editions
        {
            get
            {
                List<Profile> profiles;
                try { profiles = LoadProfiles(Dir); } catch (Exception) { profiles = new List<Profile>(); }
                bool pearl = profiles.Any(IsPearl), diamond = profiles.Any(p => !IsPearl(p));
                return pearl && !diamond ? "Shining Pearl" : diamond && !pearl ? "Brilliant Diamond" : "Brilliant Diamond or Shining Pearl";
            }
        }

        /// <summary>Refusal of a dump whose edition this release leaves out (the RomFS check said which edition it is).</summary>
        public static string NotInThisBuild(bool pearl) =>
            "This build of Lustre doesn't support " + (pearl ? "Shining Pearl" : "Brilliant Diamond") + " yet: it plays " + Editions +
            " only. Your dump is fine (it is " + (pearl ? "Shining Pearl" : "Brilliant Diamond") + " v1.3.0); a later Lustre release " +
            "adds it.";

        public static List<Profile> LoadProfiles(string dir)
        {
            var list = new List<Profile>();
            var file = Path.Combine(dir, "profiles.tsv");
            if (!File.Exists(file)) return list;
            foreach (var line in File.ReadAllLines(file))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var f = line.Split('\t');
                if (f.Length < 7) continue;
                var p = new Profile { Id = f[0], Name = f[1], MainSha256 = f[2], MetadataSha256 = f[3],
                    KeyFunctions = Path.Combine(dir, f[4]), Imports = Path.Combine(dir, f[5]), EhHelpers = f[6] };
                var outputs = Path.Combine(dir, p.Id, "outputs.sha256");
                if (File.Exists(outputs))
                    foreach (var o in File.ReadAllLines(outputs))
                    {
                        if (o.StartsWith("#")) continue;
                        var parts = o.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length == 2) p.Outputs[parts[1].TrimStart('*').Trim()] = parts[0].ToLowerInvariant();
                    }
                list.Add(p);
            }
            return list;
        }

        /// <summary>The ExeFS folder: picked/exefs, or picked itself when it holds main + main.npdm (any case of the folder name).</summary>
        public static string FindExefs(string picked)
        {
            if (string.IsNullOrEmpty(picked) || !Directory.Exists(picked)) return null;
            bool IsExefs(string d) => File.Exists(Path.Combine(d, "main")) && File.Exists(Path.Combine(d, "main.npdm"));
            if (IsExefs(picked)) return picked;
            foreach (var d in Directory.GetDirectories(picked))
                if (string.Equals(Path.GetFileName(d), "exefs", StringComparison.OrdinalIgnoreCase) && IsExefs(d)) return d;
            return null;
        }

        public static string FindMetadata(string romfsData)
        {
            if (romfsData == null) return null;
            var p = Path.Combine(romfsData, "Managed", "Metadata", "global-metadata.dat");
            return File.Exists(p) ? p : null;
        }

        public static string Sha256(string path)
        {
#if ENABLE_IL2CPP && !UNITY_EDITOR
            using var sha = System.Security.Cryptography.SHA256.Create();
            using var s = File.OpenRead(path);                  // (never the whole file in a phone's memory)
            var hash = sha.ComputeHash(s);
#else
            var hash = Cpp2IL.Core.Utils.ManagedSha256.HashData(File.ReadAllBytes(path));
#endif
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>The profile of this ExeFS + metadata, or null (with why in <paramref name="problem"/>).</summary>
        public static Profile Match(string exefs, string metadata, List<Profile> profiles, out string problem)
        {
            problem = null;
            var main = exefs == null ? null : Path.Combine(exefs, "main");
            if (main == null || !File.Exists(main)) { problem = "No game code: the ExeFS folder has no main file (" + exefs + ")."; return null; }
            if (metadata == null || !File.Exists(metadata)) { problem = "No global-metadata.dat in the RomFS (Data/Managed/Metadata)."; return null; }
            string mainHash = Sha256(main), metaHash = Sha256(metadata);
            var match = profiles.FirstOrDefault(p => p.MainSha256 == mainHash && p.MetadataSha256 == metaHash);
            if (match != null) return match;
            var half = profiles.FirstOrDefault(p => p.MainSha256 == mainHash || p.MetadataSha256 == metaHash);
            problem = half != null
                ? "The ExeFS and RomFS are from different versions or games (one matches " + half.Name + "). Dump both from the same game, with the v1.3.0 update applied."
                : "This ExeFS / RomFS is not a supported version (" + string.Join(", ", profiles.Select(p => p.Name)) + "). Usually the v1.3.0 update was not applied when dumping.";
            return null;
        }

        /// <summary>Every DLL the profile lists is in <paramref name="dir"/> with its expected hash: a list of what is not.</summary>
        public static List<string> CheckOutputs(Profile profile, string dir)
        {
            var bad = new List<string>();
            foreach (var kv in profile.Outputs)
            {
                var f = Path.Combine(dir, kv.Key);
                if (!File.Exists(f)) bad.Add(kv.Key + " missing");
                else if (Sha256(f) != kv.Value) bad.Add(kv.Key + " differs");
            }
            if (profile.Outputs.Count == 0) bad.Add("no expected hashes for this profile");
            return bad;
        }

        // The generator's messages, and the step of the bar that begins with each. The method bodies are counted by the generator's own count of the
        // methods it has begun, which it raises from every worker.
        const int Methods = 48_645;                                  // (with a body, in either edition's code; only the bar depends on it)
        static readonly (string over, PcProgress.Step next)[] Steps =
        {
            ("Stage model: concrete generic methods", PcProgress.Step.Exceptions), ("Stage before stubs", PcProgress.Step.Types), ("Stage hierarchy, members, attributes", PcProgress.Step.Preparing),
            ("Stage largest methods", PcProgress.Step.Bodies), ("Stage method bodies", PcProgress.Step.Writing),
        };
        // the largest methods, in their order, on a phone (as PcProgress' steps; only the bar depends on it)
        static readonly double[] LargestSeconds = { 2, 36, 122, 77, 60, 7, 5, 31, 13, 8, 0.1, 0.1, 0.1, 0.1, 0.1 };
        const string Prepared = "Stage prepare method bodies";
        static readonly System.Text.RegularExpressions.Regex Alone = new System.Text.RegularExpressions.Regex(@"Budget mode: (\d+) methods over");

        static readonly System.Text.RegularExpressions.Regex Stopped = new System.Text.RegularExpressions.Regex(@"Kept method bodies: (\d+) from a run");

        /// <summary>Follows the generator by its messages. (A phone does the largest methods first, one alone at a time; a computer beside the others.)</summary>
        sealed class Follower
        {
            readonly PcProgress bar;
            readonly int before = MethodsBegun();                     // (the count goes on from one generation to the next)
            int largest, kept;                                        // (kept: the methods of a stopped run, which begin like the others but take no time)
            public Follower(PcProgress bar) { this.bar = bar; bar?.Enter(PcProgress.Step.Program); }
            int Begun => MethodsBegun() - before;

            public void Said(string m)
            {
                if (bar == null) return;
                if (m.Contains(Prepared)) { if (PcTarget.Phone) bar.Enter(PcProgress.Step.Largest); else Bodies(); return; }
                var alone = Alone.Match(m);
                if (alone.Success)
                {
                    largest = int.Parse(alone.Groups[1].Value);
                    bar.Count(PcProgress.Step.Largest, Largest);
                    return;
                }
                var stopped = Stopped.Match(m);
                if (stopped.Success) { kept = int.Parse(stopped.Groups[1].Value); return; }
                foreach (var (over, next) in Steps)
                    if (m.Contains(over)) { if (next == PcProgress.Step.Bodies) Bodies(); else bar.Enter(next); return; }
            }

            double Largest(double seconds)
            {
                int had = Math.Min(kept, largest), at = Math.Clamp(Begun - 1, had, largest);
                if (at != atLargest) { atLargest = at; since = seconds; }
                double Time(int i) => LargestSeconds.Length == largest ? LargestSeconds[i] : 1;       // (another number of them: evenly)
                double all = 0, done = 0;
                for (int i = had; i < largest; i++) { all += Time(i); if (i < at) done += Time(i); }
                if (at < largest) done += Time(at) * PcProgress.ByTime(seconds - since, Time(at) * bar.Speed);
                return all > 0 ? done / all : 1;
            }
            int atLargest = -1;
            double since;

            void Bodies()
            {
                bar.Enter(PcProgress.Step.Bodies);
                // (on a computer all have begun after about half of the time: the longest go on, PcPace)
                var pace = new PcPace();
                bar.Count(PcProgress.Step.Bodies, seconds =>
                {
                    int had = Math.Max(largest, kept);
                    double counted = (Begun - had) / (double)Math.Max(1, Methods - had);
                    return PcTarget.Phone ? counted : pace.At(counted, seconds);
                });
            }
        }

        static int MethodsBegun()
        {
            try
            {
                var format = Cpp2IL.Core.Api.OutputFormatRegistry.GetFormat("dll_il_recovery");
                var count = format.GetType().GetField("TotalMethodCount", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                return count?.GetValue(format) is int n ? n : 0;
            }
            catch (ArgumentException) { return 0; }                  // (not registered before the first generation)
        }

        /// <summary>Runs a step that loads the generated code and gives its memory back before anything else starts: it is up to a gigabyte, and IL2CPP's
        /// collector also keeps what an address left on a living thread's stack points at.</summary>
        static void OnItsOwnThread(Action work, Action<string> log)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo failed = null;
            var thread = Cpp2IL.Core.Utils.DeepThread.Start(() =>
            {
                try { work(); }
                catch (Exception e) { failed = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e); }
            }, "Lustre code generator", 16 << 20, log);
            thread.Join();
            PcPrepareGc.HandBack();
            failed?.Throw();
        }

        /// <summary>Where a phone keeps the method bodies the generator has finished, until the code is whole.</summary>
        static string KeptBodies => Path.Combine(BuildDir, "bodies.kept");

        static string KeptFor(Profile profile) => PcShipped.Build + "|" + profile.MainSha256 + "|" + profile.MetadataSha256;

        // How much of the method bodies' time a stopped run's file is worth, by its size. The file begins with what it is for (behind a number and the length).
        const long KeptLargest = 2_600_000, KeptAll = 31_400_000;
        static void KeptParts(string kept, string profileKey, PcProgress bar)
        {
            try
            {
                if (!File.Exists(kept)) return;
                var begins = new byte[profileKey.Length + 16];
                long size;
                using (var f = File.OpenRead(kept)) { size = f.Length; f.Read(begins, 0, begins.Length); }
                if (!System.Text.Encoding.UTF8.GetString(begins).Contains(profileKey)) return;
                bar.Had(PcProgress.Step.Largest, size / (double)KeptLargest);
                bar.Had(PcProgress.Step.Bodies, (size - KeptLargest) / (double)(KeptAll - KeptLargest));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        static bool Helped(string kept) => kept != null && Cpp2IL.Core.Api.InProcessGeneration.KeptBodiesTaken > 0;

        static void Generate(Profile profile, string exefs, string metadata, string outDir, string kept, PcProgress bar, Action<string> log)
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            Directory.CreateDirectory(outDir);
            var follower = new Follower(bar);
            OnItsOwnThread(() => Cpp2IL.Core.Api.InProcessGeneration.Run(new Cpp2IL.Core.Api.InProcessGeneration.Options
            {
                BinaryPath = Path.Combine(exefs, "main"), MetadataPath = metadata, OutputDirectory = outDir,
                KeyFunctionsPath = profile.KeyFunctions, NativeImportsPath = profile.Imports, EhHelpers = profile.EhHelpers,
                KeptBodiesPath = kept, KeptBodiesIdentity = KeptFor(profile),
                Log = (level, m) =>
                {
                    follower.Said(m);
                    if (level != "warn") log?.Invoke(m);
                },
            }), log);
            // the generator's process-wide temporary names in marker texts, renumbered per method (Lustre.Graft.GeneratedCanonical)
            OnItsOwnThread(() =>
            {
                foreach (var a in new[] { "Assembly-CSharp.dll", "AssetAssistant.dll", "nn.dll", "DebugLog.dll" })
                    if (File.Exists(Path.Combine(outDir, a)) && GeneratedCanonical.Run(Path.Combine(outDir, a)))
                        log?.Invoke("generated " + a + ": marker names renumbered per method");
            }, log);
        }

        /// <summary>Generates the game's assemblies into <paramref name="outDir"/> (emptied first) and checks them against the profile.</summary>
        public static Result Run(string exefs, string metadata, string outDir, Action<string> log, PcProgress bar = null)
        {
            var result = new Result();
            var started = DateTime.UtcNow;
            try
            {
                var profiles = LoadProfiles(Dir);
                if (profiles.Count == 0) { result.Problem = "This player is incomplete: StreamingAssets/Lustre/generator/profiles.tsv is missing."; return result; }
                result.BadInput = true;
                result.Profile = Match(exefs, metadata, profiles, out result.Problem);
                if (result.Profile == null) return result;
                result.BadInput = false;
                log?.Invoke("generating the game's code for " + result.Profile.Name);
                // the edit layer's inline-lift lists (its hook targets IL2CPP inlined into callers: the generator turns those copies
                // back into calls, so the hooks reach them) - generation inputs the profile's hashes are for; read by the fork from
                // the environment, once per process
                // (a phone: one worker and a budget for the method bodies. The generator knows a phone's system by itself; this is for a test of one on a PC)
                if (PcTarget.Phone) Environment.SetEnvironmentVariable("CPP2IL_PHONE_MODE", "1");
                var bundle = EditLayerBundle();
                if (bundle?.InlineTargets != null) Environment.SetEnvironmentVariable("CPP2IL_INLINE_TARGETS", bundle.InlineTargets);
                if (bundle?.InlineExclude != null) Environment.SetEnvironmentVariable("CPP2IL_INLINE_LIFT_EXCLUDE", bundle.InlineExclude);
                // on a phone, which ends an app that is not in front, the finished method bodies are kept beside the code until it is whole: the next
                // start goes on with them. Code made with their help that is not this release's is made once more without them
                string kept = PcTarget.Phone && PcShipped.Build != null ? KeptBodies : null;
                if (bar != null && kept != null) KeptParts(kept, profileKey: KeptFor(result.Profile), bar);
                List<string> bad;
                try
                {
                    Generate(result.Profile, exefs, metadata, outDir, kept, bar, log);
                    bad = CheckOutputs(result.Profile, outDir);
                }
                catch (Exception e) when (Helped(kept) && !(e is OutOfMemoryException || e is IOException || e is Cpp2IL.Core.Utils.DeepThreadException)) { bad = new List<string> { e.GetType().Name + ": " + e.Message }; }
                if (kept != null) File.Delete(kept);
                if (bad.Count > 0 && Helped(kept))
                {
                    log?.Invoke("the code made with kept method bodies is not this release's (" + string.Join(", ", bad.Take(5)) + "): once more without them");
                    Generate(result.Profile, exefs, metadata, outDir, null, bar, log);
                    bad = CheckOutputs(result.Profile, outDir);
                }
                if (bad.Count > 0) { result.Problem = "The generated code does not match this release's (" + string.Join(", ", bad.Take(5)) + (bad.Count > 5 ? ", ..." : "") + ")."; return result; }
                result.Ok = true;
                return result;
            }
            catch (Exception e)
            {
                result.Problem = "Code generation failed: " + e.GetType().Name + ": " + e.Message;
                result.NoThread = e is Cpp2IL.Core.Utils.DeepThreadException;
                log?.Invoke(e.ToString());
                return result;
            }
            finally { result.Seconds = (DateTime.UtcNow - started).TotalSeconds; }
        }

        /// <summary>Builds the game assembly in-process, written to <paramref name="codeDir"/>/Assembly-CSharp.dll (+ graft.txt, last).
        /// The edit layer supplies our patches to generated code. Without it, the legacy route splices the profile's validated
        /// methods (<id>/keys.txt) into the player's base assembly, first merging generated Assembly-CSharp and AssetAssistant.
        /// The edit-layer route builds from generated code alone; the legacy splice route needs the player's base assembly.
        /// CoreCLR players only: references are resolved against the player's managed assemblies.</summary>
        public static Result Graft(Profile profile, string genDir, string codeDir, string managedDir, Action<string> log)
        {
            var result = new Result { Profile = profile };
            var started = DateTime.UtcNow;
            try
            {
                var target = ShippedAssembly(managedDir);
                if (managedDir == null || !Directory.Exists(managedDir)) { result.Problem = "This player has no managed reference folder for code generation (IL2CPP)."; return result; }
                var bundle = EditLayerBundle();
                if (bundle != null)
                {
                    Directory.CreateDirectory(codeDir);
                    var mark = Path.Combine(codeDir, "graft.txt");
                    if (File.Exists(mark)) File.Delete(mark);
                    var e = EditLayer.Apply(bundle, genDir, managedDir, codeDir, log, profile.Id, PcArgs.Has("--record") && PcArgs.Has("--generate-only"));
                    if (!e.Ok) { result.Problem = "The game's code could not be built: " + e.Problem; return result; }
                    var built = Path.Combine(codeDir, "Assembly-CSharp.dll");
                    string made = Sha256(built);                  // (as built and recorded: what a player checks, also on a phone)
                    if (PcTarget.Interpreted)
                    {
                        var p = PhoneReferences.Run(built, built + ".phone", managedDir);
                        File.Move(built + ".phone", built, true);
                        log?.Invoke($"game assembly for a phone: {p.Moved} references to the assemblies that define the types, {p.Own} to itself, {p.TakenIn} types taken in" +
                                    (p.Missing.Count != 0 ? "; not in any player: " + string.Join(", ", p.Missing) : ""));
                    }
                    // A game-free bootstrap has no base DLL. Its bundle and generated inputs determine this result.
                    var baseHash = File.Exists(target) ? Sha256(target) : "-";
                    File.WriteAllText(mark, $"{profile.Id}\teditlayer {bundle.Label}\t{baseHash}\t{Sha256(built)}{(PcTarget.Interpreted ? "\t" + made : "")}\n");   // last: complete
                    log?.Invoke($"game assembly: the generated code + the edit layer {bundle.Label} ({e.Failures} refusals, as built), {e.Seconds:F0} s -> {built}");
                    result.Ok = true;
                    return result;
                }
                if (!File.Exists(target)) { result.Problem = "This player has no managed game assembly to graft into (IL2CPP)."; return result; }
                var keys = Path.Combine(Dir, profile.Id, "keys.txt");
                if (!File.Exists(keys)) { result.Problem = "This player is incomplete: StreamingAssets/Lustre/generator/" + profile.Id + "/keys.txt is missing."; return result; }
                Directory.CreateDirectory(codeDir);
                var merged = Path.Combine(codeDir, "Assembly-CSharp.generated.dll");
                var extras = new[] { "AssetAssistant.dll" }.Select(f => Path.Combine(genDir, f)).Where(File.Exists).ToArray();
                global::Lustre.Graft.Merge.Run(Path.Combine(genDir, "Assembly-CSharp.dll"), merged, extras);
                var output = Path.Combine(codeDir, "Assembly-CSharp.dll");
                var marker = Path.Combine(codeDir, "graft.txt");
                if (File.Exists(marker)) File.Delete(marker);
                var listed = File.ReadAllLines(keys).Count(l => l.Length > 0);
                var r = GraftApi.Apply(target, managedDir, merged, File.ReadAllLines(keys), output, m => log?.Invoke("graft: " + m));
                File.Delete(merged);
                result.Spliced = r.Done;
                if (r.Failed > 0) { result.Problem = $"{r.Failed} generated methods could not be put into the game assembly."; return result; }
                File.WriteAllText(marker, $"{profile.Id}\t{r.Done}\t{Sha256(target)}\t{Sha256(output)}\n");   // last: the graft is complete
                log?.Invoke($"game assembly: {r.Done} of {listed} generated methods spliced -> {output}");
                result.Ok = true;
                return result;
            }
            catch (Exception e)
            {
                result.Problem = "Putting the generated code into the game failed: " + e.GetType().Name + ": " + e.Message;
                log?.Invoke(e.ToString());
                return result;
            }
            finally { global::Lustre.Graft.GraftStatics.Release(); result.Seconds = (DateTime.UtcNow - started).TotalSeconds; }
        }

        /// <summary>The player's own game assembly as shipped (a development player's: game-free players have none): the copy
        /// Install set aside (BaseBackup; Managed/Assembly-CSharp.shipped.dll from older players), else the one in Managed (always the
        /// graft target, so a re-graft never starts from an already grafted assembly).</summary>
        public static string ShippedAssembly(string managedDir)
        {
            if (managedDir == null) return null;
            foreach (var shipped in new[] { BaseBackup(managedDir), Path.Combine(managedDir, LegacyBackupName) })
                if (File.Exists(shipped)) return shipped;
            return Path.Combine(managedDir, "Assembly-CSharp.dll");
        }

        const string LegacyBackupName = "Assembly-CSharp.shipped.dll";

        /// <summary>Where Install keeps the base it replaced: outside Managed/, so the runtime never sees a second assembly named
        /// Assembly-CSharp (<game>/Lustre_Data/LustreBase on Linux, <game>/LustreBase on Windows).</summary>
        public static string BaseBackup(string managedDir) =>
            Path.Combine(Path.GetDirectoryName(Path.GetFullPath(managedDir).TrimEnd(Path.DirectorySeparatorChar)) ?? managedDir, "LustreBase", "Assembly-CSharp.dll");

        /// <summary>temp -> live. Linux and macOS replace a file the process has loaded; Windows refuses, but lets the loaded file be
        /// renamed: it is moved aside as <live>.old (not a .dll: never loaded again; removed by the next install) and temp put in.</summary>
        static void Replace(string temp, string live)
        {
            try { File.Move(temp, live, true); }
            catch (Exception x) when ((x is IOException || x is UnauthorizedAccessException) && File.Exists(live))
            {
                var aside = live + ".old";
                if (File.Exists(aside)) File.Delete(aside);
                File.Move(live, aside);
                try { File.Move(temp, live); }
                catch (Exception) { if (!File.Exists(live)) File.Move(aside, live); throw; }   // (the old one back: never no DLL)
            }
        }

        /// <summary>Whether a data file's (or folder's) game code was built by the edit layer this player carries: then it only needs putting in
        /// place (Install), without the player's dump.</summary>
        public static bool Fits(string codeDir) => FittingEdition(codeDir) != null;

        /// <summary>The generator profile's id of that code, or null.</summary>
        internal static string FittingEdition(string codeDir)
        {
            try
            {
                var marker = Path.Combine(codeDir, "graft.txt");
                var output = Path.Combine(codeDir, "Assembly-CSharp.dll");
                if (!File.Exists(marker) || !File.Exists(output)) return null;
                var f = File.ReadAllText(marker).Trim().Split('\t');
                var bundle = EditLayerBundle();
                // (a phone's code has a fifth field: the recorded assembly it was made from)
                if (bundle == null || f.Length != (PcTarget.Interpreted ? 5 : 4) || f[1] != "editlayer " + bundle.Label) return null;
                var expected = bundle.ExpectedGameHash(f[0]);                    // (the edition it was made for)
                return expected != null && f[f.Length - 1] == expected && f[3] == Sha256(output) ? f[0] : null;
            }
            catch (Exception) { return null; }
        }

#if ENABLE_IL2CPP && !UNITY_EDITOR
        // (a phone's player interprets the game's code where it lies in the data file: nothing to put in place)
        public static bool Installed(string codeDir, string managedDir, out string reason) { reason = null; return true; }
        public static bool Install(string codeDir, string managedDir, Action<string> log, out string problem) { problem = null; return false; }
#else
        /// <summary>Whether Managed/ holds what Install would put there now: the game assembly the first start built (graft.txt,
        /// made by this player's edit layer), DebugLog beside it, and the native startup registry and script index naming it.
        /// Read-only. False (with the reason) after a new release was unpacked over an installed one - its index, registry and
        /// edit layer are new, the old game assembly and data stay - or after an install that stopped half way.</summary>
        public static bool Installed(string codeDir, string managedDir, out string reason)
        {
            reason = null;
            try
            {
                var grafted = Path.Combine(codeDir, "Assembly-CSharp.dll");
                var marker = Path.Combine(codeDir, "graft.txt");
                var live = Path.Combine(managedDir, "Assembly-CSharp.dll");
                if (!File.Exists(marker) || !File.Exists(grafted)) { reason = "no game assembly was built"; return false; }
                var f = File.ReadAllText(marker).Trim().Split('\t');
                if (f.Length != 4) { reason = "the build record is damaged"; return false; }
                var bundle = EditLayerBundle();
                string phases = null;
                if (bundle != null)
                {
                    if (f[1] != "editlayer " + bundle.Label) { reason = "the game assembly was built by another version (" + f[1] + ")"; return false; }
                    phases = bundle.Path("runtime_initializers.tsv");
                }
                if (!File.Exists(live) || Sha256(live) != f[3]) { reason = "the installed game assembly is not the one built"; return false; }
                var debugLog = Path.Combine(codeDir, "DebugLog.dll");
                var liveDebugLog = Path.Combine(managedDir, "DebugLog.dll");
                if (File.Exists(debugLog) && (!File.Exists(liveDebugLog) || Sha256(liveDebugLog) != Sha256(debugLog)))
                { reason = "DebugLog.dll is not installed"; return false; }
                if (PcRuntimeRegistry.PrepareIndex(live, managedDir).Text != null) { reason = "the script index does not name the game assembly"; return false; }
                if (PcRuntimeRegistry.Prepare(live, managedDir, phases).Text != null) { reason = "the startup registry is not the game's"; return false; }
                return true;
            }
            catch (Exception e) { reason = e.GetType().Name + ": " + e.Message; return false; }
        }

        /// <summary>Desktop (CoreCLR): Unity loads its scripting assemblies from Managed/ only (no host setting points elsewhere; a
        /// startup hook never runs - 2026-12-01), so the generated assembly goes there. An existing base is set aside once as
        /// Assembly-CSharp.shipped.dll; a game-free bootstrap has none. DLLs and the native startup registry are replaced through
        /// temporary files. True when installation changed (restart to play it). Linux allows replacing a loaded file; a read-only
        /// install (AppImage mount, Flatpak) cannot be written - then this fails with that message.</summary>
        public static bool Install(string codeDir, string managedDir, Action<string> log, out string problem)
        {
            problem = null;
            IDisposable held = null;
            try
            {
                // one install per player folder at a time: two first starts on different data folders share Managed/ (DLLs and
                // the startup registry must come from the same run)
                var playerDir = Path.GetDirectoryName(Path.GetFullPath(managedDir).TrimEnd(Path.DirectorySeparatorChar)) ?? managedDir;
                // only another setup holding it stops the install: a lock file that cannot be made (a read-only player folder or
                // mount: EROFS, EACCES) leaves nothing to serialise - an install that needs changes fails at its first write as before
                string busy = null;
                bool elsewhere = false;
                try { held = PcConvert.SetupLock.TryTake(playerDir, out busy, out elsewhere); }
                catch (UnauthorizedAccessException) { held = null; }
                if (held == null && elsewhere) { problem = busy; return false; }
                if (held == null && busy != null) log?.Invoke("installing without the player folder's lock: " + busy);
                var grafted = Path.Combine(codeDir, "Assembly-CSharp.dll");
                var live = Path.Combine(managedDir, "Assembly-CSharp.dll");
                var shipped = BaseBackup(managedDir);
                var want = Sha256(grafted);
                // what an earlier install moved aside on Windows (still loaded then), and an older player's backup inside Managed/
                foreach (var old in Directory.GetFiles(managedDir, "*.dll.old"))
                    try { File.Delete(old); } catch (Exception) { }
                var legacyBackup = Path.Combine(managedDir, LegacyBackupName);
                if (File.Exists(legacyBackup))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(shipped));
                    if (File.Exists(shipped)) File.Delete(legacyBackup); else File.Move(legacyBackup, shipped);
                }
                // Validate metadata before changing DLLs. Even an already installed DLL can need registry repair after an
                // interrupted first start. CoreCLR discovers new DLLs itself, but only invokes callbacks in this native file and only
                // resolves type names in the assemblies its native index lists.
                var bundle = EditLayerBundle();
                string phases = null;
                if (bundle != null)
                {
                    phases = bundle.Path("runtime_initializers.tsv");
                    if (!File.Exists(phases) || bundle.Get("sha256:runtime_initializers.tsv") != Sha256(phases))
                        throw new InvalidDataException("The edit layer's startup phase record is missing or differs from its manifest.");
                }
                string onDisk = PcConvert.PackFiles.OnDisk(grafted, "code");
                var registry = PcRuntimeRegistry.Prepare(onDisk, managedDir, phases);
                var index = PcRuntimeRegistry.PrepareIndex(onDisk, managedDir);
                bool changed = false;
                // the edit layer's game assembly flattens DebugLog in, but a type named by string ("T, DebugLog") still loads that
                // assembly by name: it goes beside when the player has none
                var debugLog = Path.Combine(codeDir, "DebugLog.dll");
                var liveDebugLog = Path.Combine(managedDir, "DebugLog.dll");
                if (File.Exists(debugLog) && (!File.Exists(liveDebugLog) || Sha256(liveDebugLog) != Sha256(debugLog)))
                {
                    var tempDebugLog = liveDebugLog + ".new";
                    File.Copy(debugLog, tempDebugLog, true);
                    Replace(tempDebugLog, liveDebugLog);
                    changed = true;
                }
                if (!File.Exists(live) || Sha256(live) != want)
                {
                    if (File.Exists(live) && !File.Exists(shipped))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(shipped));
                        File.Copy(live, shipped);
                    }
                    var temp = live + ".new";
                    File.Copy(grafted, temp, true);
                    Replace(temp, live);
                    changed = true;
                    log?.Invoke("installed the game assembly with the generated code: " + live);
                }
                changed |= registry.Apply();
                changed |= index.Apply();
                return changed;
            }
            catch (Exception e)
            {
                problem = "Could not put the generated game code into the player's folder (" + e.GetType().Name + ": " + e.Message +
                          (Path.DirectorySeparatorChar == '\\'
                              ? "). The player's folder must be writable (not under Program Files) and no other Lustre may run from it."
                              : "). The player's folder must be writable and no other Lustre may run from it.");
                return false;
            }
            finally { held?.Dispose(); }
        }
#endif

        // ------------------------------------------------------------------ test hook

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void GenerateOnlyHook()
        {
            if (Application.isEditor || !PcArgs.Has("--generate-only")) return;
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            PcMacLog.Begin();
#endif
            // this early in start-up Unity's log may not be open yet: also the terminal, and a result file beside the output
            void Log(string s) { UnityEngine.Debug.Log("[PcGenerate] " + s); PcArgs.ToTerminal("[PcGenerate] " + s + "\n"); }
            string dump = PcArgs.Get("--dump"), outDir = PcArgs.Get("--out");
            string exefs = PcArgs.Get("--exefs") ?? FindExefs(dump);
            string romfsData = PcArgs.Get("--romfs") ?? (dump == null ? null
                : new[] { Path.Combine(dump, "romfs", "Data"), Path.Combine(dump, "Data") }.FirstOrDefault(Directory.Exists));
            if (exefs == null || romfsData == null || string.IsNullOrEmpty(outDir))
            {
                Log("usage: --generate-only --dump <folder with exefs/ + romfs/> --out <dir> [--generated <folder>] [--graft]  (exefs " + exefs + ", romfs " + romfsData + ")");
                PcArgs.Exit(2);
                return;
            }
            outDir = Path.GetFullPath(outDir);
            var gen = Path.Combine(outDir, "gen");
            PcStageLog.Begin("the game's code");
            PcMainThread.Init();
            PcPrepareGc.Begin(1, false);
            PcStageLog.Next("code generation: reading the program", PcTarget.Phone ? 1 : 0);          // (the generator takes one worker on a phone)
            Result r = null;
            if (PcArgs.Get("--generated") is string made)                          // (what an earlier run made, when it is whole)
            {
                gen = Path.GetFullPath(made);
                var profile = Match(exefs, FindMetadata(romfsData), LoadProfiles(Dir), out _);
                r = new Result { Profile = profile };
                r.Ok = profile != null && CheckOutputs(profile, gen).Count == 0;
                if (!r.Ok) r.Problem = "--generated: not this release's code in " + gen;
            }
            r ??= Run(exefs, FindMetadata(romfsData), gen, m => { PcStageLog.Generator(m, PcTarget.Phone ? 1 : 0); Log(m); });
            var line = r.Ok ? $"OK {r.Profile.Name}: {r.Profile.Outputs.Count} DLLs match, {r.Seconds:F0} s" : $"FAILED after {r.Seconds:F0} s: {r.Problem}";
            if (r.Ok) WriteDebugViewTexts(FindMetadata(romfsData), Path.Combine(outDir, PcDebugViewText.FileName), Log);
            if (r.Ok && PcArgs.Has("--graft"))
            {
                PcStageLog.Next("edit layer", 1);
                var g = Graft(r.Profile, gen, Path.Combine(outDir, "code"), References(), Log);
                line += g.Ok ? $"; graft OK: {g.Spliced} methods, {g.Seconds:F0} s" : $"; graft FAILED after {g.Seconds:F0} s: {g.Problem}";
                r.Ok = g.Ok;
            }
            PcPrepareGc.End();
            PcStageLog.End(r.Ok ? "done" : "FAILED");
            Log(line);
            try
            {
                Directory.CreateDirectory(outDir);                                  // (a rejected dump made no folder)
                File.WriteAllText(Path.Combine(outDir, "generate_result.txt"), line + Environment.NewLine);
            }
            catch (Exception x) { Log("could not write generate_result.txt: " + x.GetType().Name + ": " + x.Message); }
            PcArgs.Exit(r.Ok ? 0 : r.BadInput ? 2 : 1);
        }
    }
}
#endif
