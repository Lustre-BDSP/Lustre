// The in-player converter: importing a Switch mod. NOT shipped code (PcPlatform/PcMods.cs uses what this makes).
//
// Input: a mod as it is downloaded for the Switch - a .zip, or the folder it was extracted to - holding romfs/Data/StreamingAssets
// (any folders above it: "Mod name/romfs/...", atmosphere/contents/<title id>/romfs/...) and maybe exefs/. Nothing is decrypted
// and no game file is read from the mod but its own.
// Output: <data>/mods/<id>/ - the same layout as the converted base game (AssetAssistant/ with the mod's bundles converted like
// the game's and its Dpr.bin, Audio/GeneratedSoundBanks/<Wwise platform>/, Movie/, any other StreamingAssets file as it is),
// player/ (the mod's files outside StreamingAssets, e.g. globalgamemanagers, resources.assets: kept for reference), docs/ (its
// readme / licence / changelog), and last Lustre/mod.json. The mod's code (exefs) never runs: a known code mod (Luminescent
// Platinum 2.2F, by its subsdk1) names the module compiled into the player instead; any other exefs is reported and left out.
// A mod's bundles refer to the game's (and, for a mod made for another mod, that mod's): those are read from the converted
// layers below it, which keep the Switch path IDs, so the references hold.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    /// <summary>A mod as downloaded: a folder, a .zip read in place, or any other archive SharpCompress reads (.7z, .rar, .tar,
    /// .tar.gz / .bz2 / .xz / .zst, ...: recognised by its contents, not its name) unpacked once into a folder of its own that goes
    /// with the source (solid 7z / RAR archives are only fast read front to back).</summary>
    public sealed class ModSource : IDisposable
    {
        readonly string folder;
        string unpacked;                                    // the folder an archive was unpacked into (deleted on Dispose)
        readonly ZipArchive zip;
        readonly Dictionary<string, ZipArchiveEntry> entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        /// <summary>Every file, '/'-separated, relative to the zip or folder.</summary>
        public readonly List<string> Files = new List<string>();
        /// <summary>Zip members left out because their names lead outside the mod ("../x", "/x", "C:x").</summary>
        public readonly List<string> Refused = new List<string>();
        public readonly string Name;

        ModSource(string path, bool isZip)
        {
            if (isZip)
            {
                zip = ZipFile.OpenRead(path);
                foreach (var e in zip.Entries)
                {
                    if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) continue;
                    string rel = e.FullName.Replace('\\', '/');
                    if (!SafeRelative(rel)) { Refused.Add(rel); continue; }
                    if (!entries.ContainsKey(rel)) { entries[rel] = e; Files.Add(rel); }
                }
                Name = Path.GetFileNameWithoutExtension(path);
            }
            else
            {
                folder = Path.GetFullPath(path).TrimEnd('/', '\\');
                foreach (var f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                    Files.Add(f.Substring(folder.Length + 1).Replace('\\', '/'));
                Name = DataFile != null ? Path.GetFileNameWithoutExtension(folder) : Path.GetFileName(folder);
            }
            Files.Sort(StringComparer.Ordinal);
        }

        /// <summary>A member name that stays inside the folder it is unpacked into: relative, no "..", no drive or stream colon.</summary>
        public static bool SafeRelative(string rel)
        {
            if (string.IsNullOrEmpty(rel) || rel[0] == '/' || rel.IndexOf(':') >= 0 || rel.IndexOf('\0') >= 0) return false;
            foreach (var part in rel.Split('/')) if (part == "..") return false;
            return true;
        }

        static readonly string[] ArchiveExt = { ".7z", ".rar", ".tar", ".gz", ".tgz", ".bz2", ".tbz", ".tbz2", ".xz", ".txz", ".zst", ".tzst", ".lz", ".zipx" };

        /// <summary>The mod at `path`, or null and a problem the player can act on. An archive other than .zip is unpacked into a new
        /// folder under `unpackInto` (null: refused), reporting (entries done, entries) and stopping when `cancelled` says so.</summary>
        public static ModSource Open(string path, out string problem, string unpackInto = null, Action<int, int> progress = null,
                                     Func<bool> cancelled = null, Func<long, string> room = null)
        {
            problem = null;
            if (string.IsNullOrWhiteSpace(path)) { problem = "Pick the mod's .zip file or the folder you extracted it to."; return null; }
            path = path.Trim().Trim('"');
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (File.Exists(path))
            {
                if (ext == ".zip")
                {
                    try { return new ModSource(path, true); }
                    catch (Exception e) { problem = "This .zip cannot be read (" + e.Message + ")."; return null; }
                }
                if (ext == ".nsp" || ext == ".xci" || ext == ".nsz" || ext == ".xcz")
                {
                    problem = "That is a game file, not a mod. Mods come as an archive (.zip, .7z, .rar, ...) or a folder holding romfs.";
                    return null;
                }
                if (unpackInto == null)
                {
                    problem = "This archive has to be unpacked first.";
                    return null;
                }
                try
                {
                    problem = room?.Invoke(Unpacked(path, cancelled));
                    return problem != null ? null : Unpack(path, unpackInto, progress, cancelled, out problem);
                }
                catch (OperationCanceledException) { problem = "Stopped."; return null; }
                catch (Exception e) { problem = "This file cannot be read as an archive (" + e.Message + ")."; return null; }
            }
            if (Directory.Exists(path)) return new ModSource(path, false);
            problem = "Not found: " + path;
            return null;
        }

        public bool Has(string rel) => zip != null ? entries.ContainsKey(rel) : File.Exists(Path.Combine(folder, rel));

        public byte[] Read(string rel)
        {
            if (zip == null) return File.ReadAllBytes(Path.Combine(folder, rel));
            lock (zip)
            {
                var e = entries[rel];
                using (var s = e.Open())
                {
                    var ms = new MemoryStream((int)Math.Min(int.MaxValue, Math.Max(0, e.Length)));
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        /// <summary>The file's bytes when it holds at most `max` bytes (declared and as read), else null.</summary>
        public byte[] ReadAtMost(string rel, int max)
        {
            if (zip == null)
            {
                using (var f = File.OpenRead(Path.Combine(folder, rel)))
                {
                    if (f.Length > max) return null;
                    var ms = new MemoryStream((int)f.Length);
                    var buf = new byte[81920];
                    int n;
                    while ((n = f.Read(buf, 0, buf.Length)) > 0)              // (as read: a file that grew since is refused too)
                    {
                        if (ms.Length + n > max) return null;
                        ms.Write(buf, 0, n);
                    }
                    return ms.ToArray();
                }
            }
            lock (zip)
            {
                var e = entries[rel];
                if (e.Length > max) return null;
                using (var s = e.Open())
                {
                    var ms = new MemoryStream((int)Math.Max(0, e.Length));
                    var buf = new byte[81920];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (ms.Length + n > max) return null;
                        ms.Write(buf, 0, n);
                    }
                    return ms.ToArray();
                }
            }
        }

        /// <summary>The CAB names in the bundle (its directory).</summary>
        public List<string> Cabs(string rel)
        {
            if (zip == null) return UnityFs.ReadDirectory(Path.Combine(folder, rel));
            using (var ms = new MemoryStream(Read(rel)))
                return UnityFs.ReadDirectory(ms);
        }

        /// <summary>A mod that is a data file already (the National Dex import builds one): it becomes the installed one, its files get
        /// their place in it by name only.</summary>
        public string DataFile => folder != null && File.Split(folder, out _, out _) ? folder : null;

        public long Length(string rel) => zip != null ? entries[rel].Length : File.Length(Path.Combine(folder, rel));

        public void CopyTo(string rel, string dst)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            if (DataFile != null) { File.Move(Path.Combine(folder, rel), dst, true); return; }
            if (zip == null) { File.Copy(Path.Combine(folder, rel), dst, true); return; }
            File.WriteAllBytes(dst, Read(rel));
        }

        public string Sha1(string rel)
        {
            using (var h = SHA1.Create())
                return BitConverter.ToString(h.ComputeHash(Read(rel))).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>The bytes an archive's files have unpacked, as it says itself; 0: it does not tell.</summary>
        static long Unpacked(string path, Func<bool> cancelled)
        {
            try
            {
                if (SevenZip.Is7z(path)) return SevenZip.Unpacked(path, cancelled);
                long all = 0;
                using (var archive = SharpCompress.Archives.ArchiveFactory.Open(path))
                    foreach (var e in archive.Entries) if (!e.IsDirectory && e.Size > 0) all += e.Size;
                return all;
            }
            catch (Exception e) when (!(e is OperationCanceledException)) { return 0; }      // (unpacking it says what is wrong with it)
        }

        static ModSource Unpack(string path, string into, Action<int, int> progress, Func<bool> cancelled, out string problem)
        {
            problem = null;
            string dir = Path.Combine(into, ".unpack-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            bool ok = false;
            try
            {
                bool done7z = false;
                if (SevenZip.Is7z(path))
                {
                    try { SevenZip.Extract(path, dir, progress, cancelled); done7z = true; }
                    catch (OperationCanceledException) { problem = "Stopped."; return null; }
                    catch (NotSupportedException)
                    {
                        // (a 7z method our reader does not decode: SharpCompress, slower on solid archives)
                        foreach (var d in Directory.GetDirectories(dir)) Directory.Delete(d, true);
                        foreach (var fl in Directory.GetFiles(dir)) File.Delete(fl);
                    }
                }
                if (!done7z && !UnpackWith(path, dir, progress, cancelled, out problem))
                    return null;
                // a .tar.gz / .tar.xz ...: the compressed file held one .tar - unpack that too
                var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
                if (files.Length == 1 && files[0].EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
                {
                    var inner = Unpack(files[0], into, progress, cancelled, out problem);
                    if (inner == null) return null;
                    inner.SetName(StripArchiveExt(Path.GetFileName(path)));
                    return inner;
                }
                var src = new ModSource(dir, false) { unpacked = dir };
                src.SetName(StripArchiveExt(Path.GetFileName(path)));
                ok = true;
                return src;
            }
            finally
            {
                if (!ok)
                    try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        // every format SharpCompress reads: front to back with its reader (zip, rar - solid or not -, tar, gz, bz2, xz, zst, lz), else
        // through its archive (7z with a method our reader lacks): entry by entry
        static bool UnpackWith(string path, string dir, Action<int, int> progress, Func<bool> cancelled, out string problem)
        {
            problem = null;
            string root = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
            string Target(string key)
            {
                // (an entry naming a place outside the folder - "../x", an absolute path - is refused)
                string dst = Path.GetFullPath(Path.Combine(dir, key.Replace('\\', '/').TrimStart('/')));
                if (!dst.StartsWith(root, StringComparison.Ordinal)) throw new IOException("the archive names a file outside itself: " + key);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                return dst;
            }
            int total = 0, done = 0;
            try
            {
                using (var archive = SharpCompress.Archives.ArchiveFactory.Open(path))
                    foreach (var e in archive.Entries) if (!e.IsDirectory) total++;
            }
            catch (Exception) { total = 0; }
            bool readerWorked = false;
            try
            {
                using (var fs = File.OpenRead(path))
                using (var reader = SharpCompress.Readers.ReaderFactory.Open(fs))
                {
                    readerWorked = true;
                    while (reader.MoveToNextEntry())
                    {
                        if (cancelled != null && cancelled()) { problem = "Stopped."; return false; }
                        if (reader.Entry.IsDirectory || string.IsNullOrEmpty(reader.Entry.Key)) continue;
                        using (var o = File.Create(Target(reader.Entry.Key)))
                            reader.WriteEntryTo(o);
                        progress?.Invoke(++done, Math.Max(total, done));
                    }
                }
                return true;
            }
            catch (InvalidOperationException) when (!readerWorked) { }      // (no reader for this format: 7z)
            using (var archive = SharpCompress.Archives.ArchiveFactory.Open(path))
                foreach (var e in archive.Entries)
                {
                    if (cancelled != null && cancelled()) { problem = "Stopped."; return false; }
                    if (e.IsDirectory || string.IsNullOrEmpty(e.Key)) continue;
                    using (var i = e.OpenEntryStream())
                    using (var o = File.Create(Target(e.Key)))
                        i.CopyTo(o);
                    progress?.Invoke(++done, Math.Max(total, done));
                }
            return true;
        }

        string name;
        void SetName(string n) { name = n; }
        /// <summary>The name the player gave the mod's download (an archive's file name without its extensions).</summary>
        public string Title => name ?? Name;

        internal static string StripArchiveExt(string n)
        {
            for (int guard = 0; guard < 3; guard++)
            {
                string e = Path.GetExtension(n).ToLowerInvariant();
                if (e != ".tar" && e != ".zip" && Array.IndexOf(ArchiveExt, e) < 0) break;
                n = Path.GetFileNameWithoutExtension(n);
            }
            return n;
        }

        public void Dispose()
        {
            zip?.Dispose();
            if (unpacked != null)
                try { Directory.Delete(unpacked, true); } catch (Exception) { }
        }
    }

    /// <summary>A mod whose code (exefs) is compiled into the player: recognised by its code file.</summary>
    public sealed class KnownCode
    {
        public string File, Sha1, Module, Id, Title, Version;
        /// <summary>The game edition the code was built for: "bd" Brilliant Diamond, "sp" Shining Pearl (the same mod's data).</summary>
        public string Edition = "bd";
        /// <summary>What it changes in the player's own UI (resources.assets): frames under the GameObject UiRoot, pictures
        /// (PlayerUi; the values are read from the mod's file).</summary>
        public string UiRoot;
        public string[] UiRects = Array.Empty<string>(), UiSprites = Array.Empty<string>();
    }

    public sealed class ModImport
    {
        internal const string HomeColorsDir = "HomeColors";

        public const int Format = 1;

        public static readonly KnownCode[] Known =
        {
            // Luminescent Platinum 2.2F for Brilliant Diamond (exefs/subsdk1 of the release zip); the port: Assets/Scripts/_Ours/Lumi
            new KnownCode { File = "subsdk1", Sha1 = "0e5dcc309c881532afbb9ef09132c973a3647dcc", Module = "Luminescent",
                            Id = "luminescent", Title = "Luminescent Platinum", Version = "2.2F",
                            // its "Now loading" screen: the starters' pictures and their frames, the background full screen
                            UiRoot = "Nowloading", UiRects = new[] { "Background", "PiplupImage", "ChimcharImage", "TurtwigImage" },
                            UiSprites = new[] { "Start_cmn_load_icon_01", "Start_cmn_load_icon_02", "Start_cmn_load_icon_03" } },
            // its Shining Pearl release: the same romfs (all 3,459 files), the code built for Shining Pearl's main
            new KnownCode { File = "subsdk1", Sha1 = "2eaa8fe68d19376115805cf296f5aaa74e06b1ee", Module = "Luminescent", Edition = "sp",
                            Id = "luminescent", Title = "Luminescent Platinum", Version = "2.2F",
                            UiRoot = "Nowloading", UiRects = new[] { "Background", "PiplupImage", "ChimcharImage", "TurtwigImage" },
                            UiSprites = new[] { "Start_cmn_load_icon_01", "Start_cmn_load_icon_02", "Start_cmn_load_icon_03" } },
        };

        // Mods with a story of their own, which are played as a game with a save of its own (PcMods.Overhaul). Their id and title stay the same
        // from one version of the mod to the next, whatever the download is called: the save hangs on them.
        static readonly (string id, string title, string word)[] Overhauls =
            { ("coronet-platinum", "Coronet Platinum", "coronet"), ("reformed-platinum", "Reformed Platinum", "reformed") };

        /// <summary>The overhaul a download is, by the id its name gives and whether it has a story script; else null.</summary>
        internal static (string id, string title)? OverhaulOf(string id, bool story)
        {
            foreach (var o in Overhauls)
                if (id == o.id || id.StartsWith(o.id + "-", StringComparison.Ordinal) || story && Array.IndexOf(id.Split('-'), o.word) >= 0) return (o.id, o.title);
            return null;
        }

        /// <summary>The edition a known code file was built for ("bd" for anything else).</summary>
        public static string EditionOf(string exefsSha1)
        {
            foreach (var k in Known) if (k.Sha1 == exefsSha1) return k.Edition;
            return "bd";
        }

        // Brilliant Diamond's and Shining Pearl's v1.3.0 Dpr.bin: a "mod" with one and thousands of bundles is the game itself
        static readonly string[] GameDprBins = { "9c8159aa1aed650b9187d74b4e4d93d3174e7102", "a78779e22470edf03bbcd4e56a840a544a648406" };

        public enum Phase { Idle, Checking, Indexing, Converting, Copying, Done, Failed, Cancelled }

        public volatile Phase Now = Phase.Idle;
        public Phase FailedIn = Phase.Idle;
        public volatile string Status = "";
        public int Done, Total;
        public readonly List<string> Errors = new List<string>(), Warnings = new List<string>();
        /// <summary>Known once Checking passed.</summary>
        public string Id, Title, Version, Code, Base;
        /// <summary>Warnings the start menu shows in the game's language (PcStartMenuWords has their translations).</summary>
        public const string CodeWarning = "Its own code (exefs) cannot run in Lustre, so only its data is used. A mod made for another " +
                                          "Luminescent Platinum version (such as 2.0F) or one that needs its code may not work fully.";
        public const string RefusedWarning = "Some of its files name places outside the mod and were left out.";
        public const string BaseWarning = "Its list of the game's files matches no installed game well: it may need another mod first.";
        /// <summary>It has code (exefs) that is not compiled into the player: left out. / Its file list matches no base well.</summary>
        public volatile bool CodeLeftOut, NoGoodBase;

        // ---- set by the caller
        /// <summary>The converted base game (PcData.Root). A game mod becomes a data file beside it, another mod a folder in mods/.</summary>
        public string DataRoot;
        /// <summary>A mod made for another mod: that mod's folders, top first (searched before DataRoot).</summary>
        public string[] BaseLayers = new string[0];
        /// <summary>The game a mod without code belongs to ("vanilla", or a code mod's id).</summary>
        public string ForBase = "vanilla";
        /// <summary>ForBase was chosen (--mod-for): the game the mod's own Dpr.bin matches best does not replace it.</summary>
        public bool ForBaseExplicit;
        /// <summary>The mod becomes one data file whatever it is: a phone gets every mod that way. Order: its place among the mods, when that is known already.</summary>
        public bool AsFile;
        public long? Order;
        public int Platform = 24, Workers = 2;
        public bool GpuHasAstc;
        public bool GpuHasBc = true;
        public string WwisePlatform = "Linux";
        public ShaderPack Shaders;
        /// <summary>Optional owned shader writer, shared with the base conversion boundary. Null keeps the pack route.</summary>
        public IShaderRewriter ShaderRewriter;
        /// <summary>The shader writer's identity recorded in mod.json "shaders" (PcPrepare's: the registered default's
        /// ShaderRewriters.Identity, "injected" for another writer, null for the shader pack).</summary>
        public string ShaderIdentity => ShaderRewriter == null ? null : ShaderRewriters.IsDefault(ShaderRewriter) ? ShaderRewriters.Identity : "injected";
        int shaderObjects;
        /// <summary>The mod's shaders the shader writer could convert only in part (mod mode, IShaderRewriterFallback: the
        /// bundles' "shader_failures" stats), and its lines on what it left out.</summary>
        public int ShaderFailures;
        /// <summary>The import is whole and installed, and the files of the one before it go when nothing has them open any more.</summary>
        public const string AfterRestart = "It is ready and will be used from the next start of Lustre.";
        readonly List<string> shaderFailureLines = new List<string>();
        /// <summary>The import's warning when ShaderFailures > 0 ({0}: the count; PcStartMenuWords has its translations).</summary>
        public const string ShaderFailuresWarning = "Shaders in this mod that could not be fully converted: {0}. Objects that use them may not look right.";
        public ScriptPack Scripts;
        /// <summary>The player's own Unity 7 blobs of a converted bundle's clips (PcPlatform.PcClipBlobs; null: none - the clips
        /// stay in the 2019.4 layout, converted at load). Called from the import thread.</summary>
        public Func<string, int, Dictionary<string, byte[]>> ClipBlobs;     // (bundle path, the 2019-layout clips in it)
        public Action<string> Log = _ => { };
        /// <summary>Ask which game a mod without code is for (AnswerBase) instead of using ForBase.</summary>
        public bool AskBase;
        /// <summary>The folders of the game mod a mod is for, top first (the layers below it besides the converted game).</summary>
        public Func<string, string[]> LayersFor;
        /// <summary>The games a mod without code may be for: (id, its Dpr.bin) - the converted game's, each game mod's.</summary>
        public Func<List<(string id, string dprBin)>> Bases;
        /// <summary>An installed mod's folder by its id, or null (a build of a mod made for another mod needs that one).</summary>
        public Func<string, string> InstalledDir;

        // Mods published once per base, named "<mod> - <build>" on Nexus (Dechibified Platinum 2.0.0: Lumi 2.2F, Coronet 1.2,
        // Reformed 1.1, Base BDSP): the build says the game it is for and the mod it goes on. The wrong build on the wrong game
        // plays chibi models in its place (Dechibified's Nexus bugs: a Base BDSP build on Luminescent), so the import refuses it.
        sealed class Build { public string Suffix, Base, Needs, NeedsTitle; }
        static readonly Build[] Builds =
        {
            new Build { Suffix = "Lumi 2.2F", Base = "luminescent" },
            new Build { Suffix = "Coronet 1.2", Base = "luminescent", Needs = "coronet-platinum", NeedsTitle = "Coronet Platinum" },
            new Build { Suffix = "Reformed 1.1", Base = "luminescent", Needs = "reformed-platinum", NeedsTitle = "Reformed Platinum" },
            new Build { Suffix = "Base BDSP", Base = "vanilla" },
        };

        /// <summary>The mod came with replaceable characters (Dechibified Platinum's "Character Replacement App" folder): the start
        /// menu's Characters page is offered while it is on (PcCharacters).</summary>
        /// <summary>The base of a character pack (mod.json "base"): not a game - no game layers it.</summary>
        public const string CharacterPacks = "characters";

        /// <summary>The folder of a Playable Characters pack in the archive ("Playable Characters G01/", "" at its top), null when
        /// it is not one: characters as <c>/field/<c> with <c>/battle/<c> beside.</summary>
        static string PackTop(List<string> files)
        {
            var set = new HashSet<string>(files, StringComparer.Ordinal);
            var tops = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var f in files)
            {
                int i = f.LastIndexOf("/field/", StringComparison.Ordinal);
                if (i < 0) continue;
                string c = f.Substring(i + 7);
                int s0 = f.LastIndexOf('/', i - 1);
                string dir = f.Substring(s0 + 1, i - s0 - 1), top = f.Substring(0, s0 + 1);
                if (c.Length == 0 || c != dir || !set.Contains(top + c + "/battle/" + c)) continue;
                tops[top] = tops.TryGetValue(top, out int n) ? n + 1 : 1;
            }
            string best = null;
            foreach (var kv in tops) if (best == null || kv.Value > tops[best]) best = kv.Key;
            return best;
        }

        static bool HasCharacterApp(ModSource src)
        {
            foreach (var f in src.Files)
                if (f.IndexOf("Character Replacement App/", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>A per-base build by its title ("Dechibified Platinum - Coronet 1.2"): the mod it is a build of ("Dechibified
        /// Platinum"), the game it is for and the mod it goes on (null: none). False for any other title. The player uses one build
        /// of a mod at a time (PcMods.DataModsOf).</summary>
        public static bool BuildOf(string title, out string family, out string forBase, out string needs)
        {
            family = forBase = needs = null;
            if (string.IsNullOrEmpty(title)) return false;
            foreach (var b in Builds)
                if (title.EndsWith(" - " + b.Suffix, StringComparison.OrdinalIgnoreCase))
                {
                    family = title.Substring(0, title.Length - b.Suffix.Length - 3).Trim();
                    forBase = b.Base; needs = b.Needs;
                    return family.Length > 0;
                }
            return false;
        }
        /// <summary>The game a mod's own Dpr.bin (its list of the game's files) matches best, null when it has none.</summary>
        public string SuggestedBase;

        // ---- the question of AskBase: WaitingForBase turns true with the mod's title known; AnswerBase(game id) goes on
        public volatile bool WaitingForBase;
        readonly System.Threading.ManualResetEvent baseAnswered = new System.Threading.ManualResetEvent(false);
        string baseAnswer;
        public void AnswerBase(string game) { baseAnswer = game; baseAnswered.Set(); }

        volatile bool cancel;
        public void Cancel() { cancel = true; }
        /// <summary>The download's name, known when Begin is called.</summary>
        public string Download = "";
        /// <summary>Why a folder's disk cannot take so many bytes more, or null (PcPlatform.PcPhoneWays: in words the menu has in every language).</summary>
        public Func<string, long, string> Room;
        string NoRoom(string folder, long needed) => Room != null ? Room(folder, needed) : DataDisk.Problem(folder, needed, Title ?? Download);
        /// <summary>Around the import, on its thread (PcPlatform.PcPrepareGc: the garbage collector while converting); Finished
        /// waits for End.</summary>
        public Action Begin, End;
        /// <summary>Told the name of each stage as it begins (PcPlatform.PcStageLog: the memory it takes).</summary>
        public Action<string> Stage;
        /// <summary>The exception that ended the import, for the memory log.</summary>
        public Action<Exception> Broke;
        volatile bool running;
        public bool Finished => !running && (Now == Phase.Done || Now == Phase.Failed || Now == Phase.Cancelled);


        void Fail(string msg) { lock (Errors) Errors.Add(msg); Status = msg; FailedIn = Now; Now = Phase.Failed; }

        /// <summary>Imports the mod at `sourcePath` (synchronous: run it on a thread of its own). ours: the source is a data file made for this import
        /// (the National Dex build's). It becomes the installed one, and is deleted when the import does not finish. Nobody else's data file is
        /// taken: it could be an installed one, and a stopped import would delete it.</summary>
        public void Run(string sourcePath, bool ours = false)
        {
            string work = null;
            staging = null;
            running = true;
            IDisposable held = null, registry = null, working = null;
            Download = NexusName(ModSource.StripArchiveExt(Path.GetFileName(sourcePath.TrimEnd('/', '\\'))), out _);
            try
            {
                Begin?.Invoke();                                            // (before the lock: End below always pairs with it)
                held = SetupLock.TryTake(DataRoot, out string busy);
                if (held == null) { Fail(busy); return; }
                registry = GpuProgramIds.Hold();
                // what an import left that was ended from outside: gone, unless another Lustre with the same working folder imports now
                working = SetupLock.TryTake(DataPlaces.Work(Unpacked), out _);
                if (working != null)
                    foreach (string left in new[] { Unpacked, Importing })
                        foreach (string f in Directory.GetDirectories(DataPlaces.Work(left)).Concat(Directory.GetFiles(DataPlaces.Work(left))))
                            if (f != sourcePath) try { Remove(f); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { Log(x.Message); }
                Now = Phase.Checking;
                Status = "Reading the mod...";
                Stage?.Invoke("reading");
                if (ours && Made(sourcePath, out string id, out string title))
                {
                    (work, Id, Title, Base) = (sourcePath, id, title, ForBase);
                    PutInPlace(work, DataPlaces.ModFile(Id, Title), InstalledAs(Id, out _));
                    return;
                }
                using (var src = ModSource.Open(sourcePath, out string problem, DataPlaces.Work(Unpacked),
                    (d, t) => { Status = "Unpacking the archive"; Done = d; Total = t; }, () => cancel,
                    size => size == 0 ? null : NoRoom(DataPlaces.Work(Unpacked), size + DataDisk.Mod(size))))
                {
                    if (src == null) { Fail(problem); return; }
                    if (src.DataFile != null && !ours) { Fail(NoDownload); return; }
                    work = Import(src);
                    if (Now == Phase.Done && src.DataFile == null) CameFrom?.Invoke(Id, sourcePath);
                }
            }
            catch (Exception x)
            {
                Fail("The import stopped: " + x.GetType().Name + ": " + x.Message);
                Broke?.Invoke(x);
            }
            finally
            {
                work = work ?? staging;                                     // (an import that threw: the folder it made)
                if (Now != Phase.Done && work != null) try { if (ours) File.Close(work); else Remove(work); } catch (Exception) { }     // (ours: it can be installed later)
                try { End?.Invoke(); } finally { registry?.Dispose(); working?.Dispose(); held?.Dispose(); running = false; }
            }
        }

        /// <summary>An import that was ended between its last write and the moment its file took its place: there is nothing left to do but that.</summary>
        internal static bool Made(string file, out string id, out string title)
        {
            (id, title) = (null, null);
            if (!new FileInfo(file).Exists) return false;
            try
            {
                using var p = PackFile.Read(file);
                (id, title) = (p.Fact(DataPlaces.ModId), p.Fact("title"));
                return p.Fact(DataPlaces.Ready) != null && p.Fact(DataPlaces.Kind) == DataPlaces.KindMod && id != null && title != null;
            }
            catch (Exception x) when (x is IOException || x is InvalidDataException || x is UnauthorizedAccessException) { return false; }
        }

        /// <summary>What a data file given as a mod is answered with.</summary>
        public const string NoDownload = "That is one of Lustre's own data files, not a mod's download. Put it into the folder \"data\" while Lustre is closed; it is used from the next start on.";

        /// <summary>Told where an installed mod came from (its id, the archive or folder): a later version of Lustre can import it again from there.</summary>
        public static Action<string, string> CameFrom;

        /// <summary>The staging folder or data file this import made (Run deletes it when the import does not finish).</summary>
        string staging;

        const string Unpacked = "unpacked mod", Importing = "importing", Clips = "clips";

        static void Remove(string place)
        {
            if (File.Split(place, out _, out _)) File.Delete(place);
            else if (Directory.Exists(place)) Directory.Delete(place, true);
        }

        /// <summary>An installed mod's folder or data file: InstalledDir, else (the .NET import tool) the one whose manifest has the id.</summary>
        string Installed(string id) => InstalledDir != null ? InstalledDir(id) : InstalledAs(id, out _);

        /// <summary>The place of the installed mod with this id, and its title.</summary>
        static string InstalledAs(string id, out string title)
        {
            title = null;
            var places = DataPlaces.Files(DataPlaces.KindMod);
            places.AddRange(DataPlaces.ModFolders());
            foreach (var p in places)
                try
                {
                    string m = Path.Combine(p, "Lustre", "mod.json");
                    if (!File.Exists(m) || !(Json.Parse(File.ReadAllText(m)) is Dictionary<string, object> j) || !j.TryGetValue("id", out var i) || Convert.ToString(i) != id) continue;
                    title = j.TryGetValue("title", out var t) ? Convert.ToString(t) : null;
                    return p;
                }
                catch (Exception) { }
            return null;
        }

        /// <summary>The path, refused when it leads outside root (a mod's file names decide it).</summary>
        static string Under(string root, string path)
        {
            string r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(path);
            if (!full.StartsWith(r, StringComparison.Ordinal)) throw new IOException("the mod names a file outside its folder: " + path);
            return full;
        }

        string Import(ModSource src)
        {
            if (src.Refused.Count > 0)
            {
                Log($"{src.Title}: {src.Refused.Count} files left out, their names lead outside the mod (e.g. {src.Refused[0]})");
                lock (Errors) Warnings.Add(RefusedWarning);
            }
            // ---- 1. what the mod is
            // (a Playable Characters pack - Dechibified Platinum's Character Replacement App's input: <pack>/<character>/field/
            // <character>, battle/<character>, icons/*.png, name.txt - is converted like a mod's bundles and kept as a character
            // pack: PcCharacters puts its characters into the protagonists' outfit slots. Any pack can be imported,
            // and the Characters page is grouped by pack. Dechibified Platinum itself is no pack: it has such a folder too, the
            // app's input, beside its files for the game, and those are the mod)
            string sa = Prefix(src.Files, "StreamingAssets/", true);       // ".../romfs/Data/StreamingAssets/"
            string packTop = sa == null ? PackTop(src.Files) : null;
            bool pack = packTop != null;
            if (pack) sa = packTop;
            if (sa == null) sa = Prefix(src.Files, "AssetAssistant/", false);
            if (sa == null) { Fail("No mod files found: a Switch mod holds romfs/Data/StreamingAssets (in the .zip, or in the folder)."); return null; }
            string data = !pack && sa.EndsWith("Data/StreamingAssets/") ? sa.Substring(0, sa.Length - "StreamingAssets/".Length) : null;
            string aa = pack ? packTop : sa + "AssetAssistant/";
            var bundles = new List<string>();
            if (pack)
            {
                foreach (var f in src.Files)
                {
                    if (!f.StartsWith(aa, StringComparison.Ordinal)) continue;
                    var parts = f.Substring(aa.Length).Split('/');
                    if (parts.Length == 3 && (parts[1] == "field" || parts[1] == "battle") && parts[2] == parts[0]) bundles.Add(f.Substring(aa.Length));
                }
            }
            else
            foreach (var f in src.Files)
                if (f.StartsWith(aa, StringComparison.Ordinal) && f != aa + "Dpr.bin") bundles.Add(f.Substring(aa.Length));
            if (bundles.Count > 5000 && src.Has(aa + "Dpr.bin") && Array.IndexOf(GameDprBins, src.Sha1(aa + "Dpr.bin")) >= 0)
            {
                Fail("That is the game's own RomFS, not a mod. The game is converted on the first start (the other edition, Brilliant " +
                     "Diamond or Shining Pearl, is added with --prepare --dump <its folder>); mods are added after it.");
                return null;
            }

            // the code: a known code mod, else a warning (its code cannot run)
            KnownCode known = null;
            string codeSha1 = null;
            bool anyCode = false;
            foreach (var f in src.Files)
            {
                if (!f.StartsWith("exefs/", StringComparison.Ordinal) && f.IndexOf("/exefs/", StringComparison.Ordinal) < 0) continue;
                string name = f.Substring(f.LastIndexOf('/') + 1);
                if (name.StartsWith("subsdk") || name == "main" || name == "main.npdm" || name.EndsWith(".ips", StringComparison.OrdinalIgnoreCase))
                    anyCode = true;
                if (!name.StartsWith("subsdk") && name != "main") continue;
                string h = src.Sha1(f);
                foreach (var k in Known)
                    if (k.File == name && k.Sha1 == h) { known = k; codeSha1 = h; }
                if (codeSha1 == null) codeSha1 = h;
            }
            if (anyCode && known == null)
            {
                CodeLeftOut = true;
                lock (Errors) Warnings.Add(CodeWarning);
            }
            if (known != null)
            {
                Id = known.Id; Title = known.Title; Version = known.Version; Code = known.Module; Base = "vanilla";
            }
            else if (pack)
            {
                Title = NexusName(src.Title, out string ver);
                Id = Slug(Title); Version = ver; Code = null; Base = CharacterPacks;      // (no game's layer: PcCharacters reads it)
            }
            else
            {
                Title = NexusName(src.Title, out string ver);
                Id = Slug(Title);
                if (OverhaulOf(Id, src.Has(aa + "Dpr/ev_script")) is { } overhaul) (Id, Title) = overhaul;
                Version = ver; Code = null; Base = string.IsNullOrEmpty(ForBase) ? "vanilla" : ForBase;
                if (Id == "vanilla") Id = "vanilla-mod";
                Build built = null;
                foreach (var b in Builds)
                    if (Title.EndsWith(" - " + b.Suffix, StringComparison.OrdinalIgnoreCase)) built = b;
                if (built != null)
                {
                    if (built.Base != "vanilla" && Installed(built.Base) == null)
                    {
                        Fail($"This is the build of {Title} for {built.Suffix}, which is not installed. Install it first, or use this mod's " +
                             "build for your game (Base BDSP for Brilliant Diamond itself).");
                        return null;
                    }
                    if (built.Needs != null && Installed(built.Needs) == null)
                    {
                        Fail($"This is the build of {Title} for {built.NeedsTitle}, which is not installed. Install {built.NeedsTitle} " +
                             "first, or use this mod's build for your game.");
                        return null;
                    }
                    Base = built.Base;
                    Log($"{Title}: the build for {built.Suffix} - for {Base}" + (built.Needs != null ? ", on " + built.Needs : ""));
                }
                if (built == null && src.Has(aa + "Dpr.bin") && Bases != null)
                {
                    // the game whose file list the mod's own one matches best (Coronet Platinum's lists Luminescent's files)
                    var mine = Names(src.Read(aa + "Dpr.bin"));
                    double best = -1;
                    foreach (var (id, dpr) in Bases())
                    {
                        if (!File.Exists(dpr)) continue;
                        var theirs = Names(File.ReadAllBytes(dpr));
                        int common = 0;
                        foreach (var n in mine) if (theirs.Contains(n)) common++;
                        double score = mine.Count == 0 ? 0 : (double)common / mine.Count;
                        Log($"{Title}: its file list matches {id} {score:P0}");
                        if (score > best) { best = score; SuggestedBase = id; }
                    }
                    if (best >= 0 && best < 0.8)
                    {
                        NoGoodBase = true;
                        lock (Errors) Warnings.Add(BaseWarning);
                    }
                    if (!AskBase && !ForBaseExplicit && SuggestedBase != null) Base = SuggestedBase;
                }
                if (AskBase && built == null)
                {
                    Status = "Which game is it for?";
                    WaitingForBase = true;
                    while (!baseAnswered.WaitOne(200))
                        if (cancel) { WaitingForBase = false; Now = Phase.Cancelled; Status = "Stopped."; return null; }
                    WaitingForBase = false;
                    if (!string.IsNullOrEmpty(baseAnswer)) Base = baseAnswer;
                }
                if (LayersFor != null) BaseLayers = LayersFor(Base) ?? new string[0];
                else if (Base != ForBase)                                         // (the .NET import tool: no callback; its layers
                    BaseLayers = Base != "vanilla" && Installed(Base) is string baseDir ? new[] { baseDir } : new string[0];  // were ForBase's)
                if (built?.Needs != null)
                {
                    var l = new List<string> { Installed(built.Needs) };      // (top first: the mod it goes on, then its game)
                    l.AddRange(BaseLayers);
                    BaseLayers = l.ToArray();
                }
            }
            Log($"{Title} ({Id}): {bundles.Count} bundles, code {(Code ?? (anyCode ? "unsupported" : "none"))}, for {Base}");

            if (known == null)
            {
                // another mod whose title gives the same id ("Maps HD", "Maps-HD"): an id of its own, the installed one kept
                string baseId = Id;
                for (int i = 2; InstalledAs(Id, out string other) != null && !string.Equals(other, Title, StringComparison.OrdinalIgnoreCase); i++) Id = baseId + "-" + i;
                if (Id != baseId) Log($"{Title}: another mod has the id {baseId} - this one is {Id}");
            }
            string earlierPlace = InstalledAs(Id, out _);
            // (a whole game over the game, or an import that comes as a data file: one data file, as the game's)
            bool single = known != null || src.DataFile != null || AsFile;
            string final = single ? DataPlaces.ModFile(Id, Title) : Path.Combine(DataPlaces.Mods, DataPlaces.PlaceName(Title));
            string work = src.DataFile ?? Path.Combine(DataPlaces.Work(Importing), Path.GetFileName(final));
            if (src.DataFile == null) Remove(work);
            // (an earlier import stays until this one is whole, so its room does not count)
            string room = src.DataFile != null ? null : NoRoom(DataPlaces.Work(Importing), DataDisk.Mod(src.Files.Sum(f => src.Length(f))));
            if (room == null && src.DataFile == null) { Directory.CreateDirectory(Path.GetDirectoryName(final)); room = NoRoom(Path.GetDirectoryName(final), DataDisk.Mod(src.Files.Sum(f => src.Length(f)))); }
            if (room != null) { Fail(room); return null; }
            staging = work;
            if (single)
            {
                File.MountForWriting(work);
                if (src.DataFile == null)                                   // (each with its label and a little for its place)
                    File.Mount(work).KeepRoomForSounds(src.Files.Where(f => f.StartsWith(sa + "Audio/", StringComparison.Ordinal)).Sum(f => src.Length(f) + 512));
            }
            else
            {
                ShaderRewriteOutputGuard.RequireFresh(work, ShaderRewriter);
                Directory.CreateDirectory(Path.Combine(work, "Lustre"));
            }
            // a mod's odd shader must not stop its import (shaders-6): the writer leaves out what it cannot convert and lists it,
            // and a shader that fails as a whole takes the converted game's shader of the same name (BaseData)
            var fallback = ShaderRewriter as IShaderRewriterFallback;
            if (fallback != null)
            {
                fallback.LeaveOutFailures = true;
                fallback.BaseData = Path.Combine(DataRoot, "AssetAssistant");
            }

            // ---- 2. index: shader names and CAB names of the layers below and of the mod
            Now = Phase.Indexing;
            Status = "Reading the game data...";
            Stage?.Invoke("reading the bundles' lists");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int gcAtStart = System.GC.CollectionCount(0);               // (the converter's garbage: IL2CPP stops every worker for it)
            var below = new List<string>();                                 // bottom first
            below.Add(Path.Combine(DataRoot, "AssetAssistant"));
            for (int i = BaseLayers.Length - 1; i >= 0; i--) below.Add(Path.Combine(BaseLayers[i], "AssetAssistant"));
            var ctx = new ConvertContext { Platform = Platform, GpuHasAstc = GpuHasAstc, GpuHasBc = GpuHasBc, Shaders = Shaders, ShaderRewriter = fallback == null ? ShaderRewriter : new ForeignShaders(ShaderRewriter), Scripts = Scripts };
            foreach (var c in new[] { "Dpr/shaders", "Effects/fxparticle" })
            {
                foreach (var dir in below)
                {
                    string p = Path.Combine(dir, c);
                    if (File.Exists(p)) IndexShaders(ctx, File.ReadAllBytes(p));
                }
                if (src.Has(aa + c)) IndexShaders(ctx, src.Read(aa + c));
            }
            var cabsBelow = new Dictionary<string, string>();               // CAB name -> converted file
            foreach (var dir in below)
            {
                if (!Directory.Exists(dir)) continue;
                var files = new List<string>(Directory.GetFiles(dir, "*", SearchOption.AllDirectories));
                files.RemoveAll(f => f.EndsWith(".bin"));
                var found = new Dictionary<string, string>();
                ForEach(files, f => { var names = UnityFs.ReadDirectory(f); lock (found) foreach (var n in names) found[n] = f; });
                foreach (var kv in found) cabsBelow[kv.Key] = kv.Value;     // an upper layer wins
            }
            var cabsMod = new Dictionary<string, string>();                 // CAB name -> the mod's bundle
            Total = bundles.Count; Done = 0;
            ForEach(bundles, rel => { var names = src.Cabs(aa + rel); lock (cabsMod) foreach (var n in names) cabsMod[n] = rel; });
            Done = 0;
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return work; }
            var scriptCache = new Dictionary<string, Dictionary<(string, long), (string, string)>>();
            var componentCache = new Dictionary<string, Dictionary<(string, long), (string file, long id)>>();
            ctx.ScriptsOfFile = cab =>
            {
                lock (scriptCache)
                {
                    if (scriptCache.TryGetValue(cab, out var known2)) return known2;
                    byte[] bytes = null;
                    if (cabsMod.TryGetValue(cab, out var rel)) bytes = src.Read(aa + rel);
                    else if (cabsBelow.TryGetValue(cab, out var path)) bytes = File.ReadAllBytes(path);
                    Dictionary<(string, long), (string, string)> found = null;
                    if (bytes != null)
                    {
                        found = new Dictionary<(string, long), (string, string)>();
                        var components = new Dictionary<(string, long), (string file, long id)>();
                        foreach (var e in UnityFs.Read(bytes).Entries)
                        {
                            if (e.IsStream) continue;
                            var sf = SerializedFile.Read(e.Data, e.Name);
                            foreach (var kv in ScriptPack.MonoScripts(sf)) found[kv.Key] = kv.Value;
                            if (Scripts?.MigratesAnimation == true) ScriptPack.IndexComponents(sf, components);
                        }
                        componentCache[cab] = components;
                    }
                    scriptCache[cab] = found;
                    return found;
                }
            };
            ctx.ComponentScript = (cab, id) =>
            {
                ctx.ScriptsOfFile(cab);
                (string file, long id) pointer;
                lock (scriptCache)
                    if (!componentCache.TryGetValue(cab, out var components) || !components.TryGetValue((cab, id), out pointer))
                        return null;
                return ScriptPack.FindScript(pointer, null, null, ctx.ScriptsOfFile).key;
            };
            Log($"index {clock.Elapsed.TotalSeconds:F1} s ({cabsBelow.Count} files below, {cabsMod.Count} in the mod, {Workers} workers)");

            // ---- 3. convert
            Now = Phase.Converting;
            Stage?.Invoke("bundles and shaders");
            int repaired = 0;
            var withClips = new List<(string rel, int count, string at)>();
            bool clipsPossible = ClipBlobs != null && Scripts?.ClassTree(ClipUpgrade.AnimationClip, out _) != null;
            Remove(Path.Combine(DataPlaces.Cache, Clips));
            string clipDir = DataPlaces.Work(Clips);
            int clipFile = 0;
            string withClipsNext() => Interlocked.Increment(ref clipFile).ToString();
            var infos = new Dictionary<string, BundleConverter.BundleInfo>();  // a data mod's bundles (Lustre/bundles.json)
            var homeCtx = ctx.WithHomeColors();
            ForEach(bundles, rel =>
            {
                Status = "Converting " + rel;
                var stats = new Dictionary<string, int>();
                byte[] outb = BundleConverter.ConvertBundle(src.Read(aa + rel), rel, ctx, stats, strictStreams: false);   // (mod tools leave replaced data behind)
                if (known?.Id == LumiOriginals.Id) outb = BarryWatch.Hide(rel, outb, Log);
                if (Code == null)
                {
                    BundleConverter.BundleInfo bi = null;
                    try { bi = BundleConverter.ReadBundleInfo(outb); } catch (Exception) { }
                    if (bi != null) lock (infos) infos[rel] = bi;
                }
                if (stats.TryGetValue("repaired_block_table", out int r) && r > 0) Interlocked.Increment(ref repaired);
                if (stats.TryGetValue("shader_objects", out int ns) && ns > 0) Interlocked.Add(ref shaderObjects, ns);
                if (stats.TryGetValue("shader_failures", out int nf) && nf > 0) Interlocked.Add(ref ShaderFailures, nf);
                string dst = Under(work, Path.Combine(work, "AssetAssistant", rel.Replace('/', Path.DirectorySeparatorChar)));
                // (one with animation clips waits among the working files for step 3b, which writes it: Unity opens it there)
                if (stats.TryGetValue("clips", out int nc) && nc > 0 && clipsPossible)
                {
                    dst = Path.Combine(clipDir, withClipsNext());
                    lock (withClips) withClips.Add((rel, nc, dst));
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.WriteAllBytes(dst, outb);
                outb = null;
                // a native Pokémon's colours: also the copy graded to HOME's colours, for the option (as PcPrepare does for the game)
                if (TrinityHomeGrade.MayGrade(rel))
                {
                    var hs = new Dictionary<string, int>();
                    byte[] graded = BundleConverter.ConvertBundle(src.Read(aa + rel), rel, homeCtx, hs, strictStreams: false);
                    if (hs.ContainsKey("home_colors"))
                    {
                        string gdst = Under(work, Path.Combine(work, HomeColorsDir, "AssetAssistant", rel.Replace('/', Path.DirectorySeparatorChar)));
                        Directory.CreateDirectory(Path.GetDirectoryName(gdst));
                        File.WriteAllBytes(gdst, graded);
                    }
                }
            });
            Log($"convert {clock.Elapsed.TotalSeconds:F1} s ({System.GC.CollectionCount(0) - gcAtStart} garbage collections)");
            if (fallback?.Failures != null) shaderFailureLines.AddRange(fallback.Failures);     // (every bundle is done)
            foreach (var line in shaderFailureLines) Log($"warning: {Title}: shader left out: {line}");
            if (ShaderFailures == 0 && shaderFailureLines.Count > 0) ShaderFailures = shaderFailureLines.Count;   // (no stat: the lines)
            if (ShaderFailures > 0)
                lock (Errors) Warnings.Add(string.Format(ShaderFailuresWarning, ShaderFailures));
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return work; }
            if (Code == null && infos.Count > 0)
            {
                // the game finds a bundle only through its manifest (Dpr.bin): what each bundle of a data mod is, for the player to
                // add the ones the manifest of the game below lacks (a new species' models; PcModsBundles.AddBundleRecords). Project = the
                // file's path less its bundle name ("Pokemon Database" + "pokemons/battle/pm0704_00_00").
                var bj = new StringBuilder("{\n  \"format\": 1,\n  \"bundles\": [");
                int nb = 0;
                var rels = new List<string>(infos.Keys);
                rels.Sort(StringComparer.Ordinal);
                foreach (var rel in rels)
                {
                    var bi = infos[rel];
                    string name = bi.Name;
                    if (!rel.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase)) continue;
                    string project = rel.Substring(0, rel.Length - name.Length - 1);
                    bj.Append(nb++ > 0 ? ",\n    " : "\n    ").Append("{\"project\": ").Append(Q(project)).Append(", \"name\": ").Append(Q(name))
                      .Append(", \"file\": ").Append(Q(rel))
                      .Append(", \"dependencies\": [").Append(string.Join(", ", bi.Dependencies.ConvertAll(Q))).Append("]")
                      .Append(", \"assets\": [").Append(string.Join(", ", bi.AssetPaths.ConvertAll(Q))).Append("]}");
                }
                bj.Append("\n  ]\n}\n");
                File.WriteAllText(Path.Combine(work, "Lustre", "bundles.json"), bj.ToString());
                Log($"bundles.json: {nb} bundles");
            }
            lock (Errors) if (Errors.Count > 0) { FailedIn = Phase.Converting; Now = Phase.Failed; Status = $"{Errors.Count} files of the mod could not be converted."; return work; }

            // ---- 3b. the animation clips in Unity 7's layout, with the player's own blobs (ClipUpgrade)
            if (withClips.Count > 0)
            {
                Status = "Converting the animation clips...";
                Stage?.Invoke("clips");
                var cstats = new Dictionary<string, int>();
                foreach (var (rel, count, at) in withClips)
                {
                    if (cancel) break;
                    var blobs = ClipBlobs(at, count);
                    byte[] now = File.ReadAllBytes(at), up = blobs != null ? ClipUpgrade.Upgrade(now, blobs, Scripts, cstats, rel) : null;
                    string dst = Under(work, Path.Combine(work, "AssetAssistant", rel.Replace('/', Path.DirectorySeparatorChar)));
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.WriteAllBytes(dst, up ?? now);
                    File.Delete(at);
                }
                cstats.TryGetValue("clips upgraded", out int ok);
                cstats.TryGetValue("clips kept (no blob or a repeated name)", out int left);
                Log($"clips {clock.Elapsed.TotalSeconds:F1} s: {ok} in Unity 7's layout, {left} kept as they were ({withClips.Count} bundles)");
                if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return work; }
            }

            // ---- 4. the files used as they are
            Now = Phase.Copying;
            Status = "Copying the sound and the movies...";
            Stage?.Invoke("sounds and movies");
            string banks = sa + "Audio/GeneratedSoundBanks/Switch/";
            int copied = 0;
            foreach (var f in src.Files)
            {
                if (cancel) break;
                string dst = null;
                byte[] doc = null;
                if (pack && f.StartsWith(aa, StringComparison.Ordinal) && !bundles.Contains(f.Substring(aa.Length)) && !f.EndsWith("/"))
                    dst = Path.Combine(work, "AssetAssistant", Local(f.Substring(aa.Length)));     // (a character's pictures and name)
                else if (f == aa + "Dpr.bin") dst = Path.Combine(work, "AssetAssistant", "Dpr.bin");
                // (what the National Dex import reads of Luminescent as it was, so that it asks for no folder)
                else if (known?.Id == LumiOriginals.Id && f.StartsWith(aa, StringComparison.Ordinal) && LumiOriginals.Place(f.Substring(aa.Length)) is string original)
                    dst = Path.Combine(work, Local(original));
                else if (f.StartsWith(aa, StringComparison.Ordinal)) continue;
                else if (f.StartsWith(banks, StringComparison.Ordinal))
                    dst = Path.Combine(work, "Audio", "GeneratedSoundBanks", WwisePlatform, Local(f.Substring(banks.Length)));
                else if (f.StartsWith(sa, StringComparison.Ordinal)) dst = Path.Combine(work, Local(f.Substring(sa.Length)));
                else if (data != null && f.StartsWith(data, StringComparison.Ordinal)) dst = Path.Combine(work, "player", Local(f.Substring(data.Length)));
                else if (IsDoc(f) && (doc = src.ReadAtMost(f, (1 << 20) - 1)) != null)
                {
                    string n = Path.GetFileName(f);
                    dst = Path.Combine(work, "docs", n);
                    for (int i = 2; File.Exists(dst); i++) dst = Path.Combine(work, "docs", Path.GetFileNameWithoutExtension(n) + "_" + i + Path.GetExtension(n));
                }
                if (dst == null) continue;
                dst = Under(work, dst);
                if (doc != null) { Directory.CreateDirectory(Path.GetDirectoryName(dst)); File.WriteAllBytes(dst, doc); }
                else src.CopyTo(f, dst);
                copied++;
            }
            if (cancel) { Now = Phase.Cancelled; Status = "Stopped."; return work; }
            Log($"copy {clock.Elapsed.TotalSeconds:F1} s ({copied} files)");

            // its changes to the player's own UI (a known mod's resources.assets)
            if (known != null && known.UiRoot != null && data != null && src.Has(data + "resources.assets"))
            {
                var sources = new List<Func<byte[]>>();
                foreach (var rel in bundles) if (rel.StartsWith("UIs/")) { string r = rel; sources.Add(() => src.Read(aa + r)); }
                string baseUi = Path.Combine(DataRoot, "AssetAssistant", "UIs");
                if (Directory.Exists(baseUi))
                    foreach (var f in Directory.GetFiles(baseUi, "*", SearchOption.AllDirectories)) { string ff = f; sources.Add(() => File.ReadAllBytes(ff)); }
                byte[] resourcesAssets = src.Read(data + "resources.assets");
                var trees = PlayerUi.Trees(sources, PlayerUi.Needed(resourcesAssets));
                if (PlayerUi.Extract(resourcesAssets, trees, known.UiRoot, known.UiRects, known.UiSprites,
                                     Path.Combine(work, "player"), out string why))
                    Log("player UI: " + known.UiRoot + " changes read");
                else
                    lock (Errors) Warnings.Add("Its changes to the " + known.UiRoot + " screen could not be read (" + why + ").");
            }

            // ---- 5. the manifest last, then the finished folder takes the place of an earlier import
            var sb = new StringBuilder("{\n");
            sb.Append("  \"format\": ").Append(Format).Append(",\n");
            if (Scripts?.MigratesAnimation == true) sb.Append("  \"dotween\": \"free\",\n");        // (PcFits; no word for DOTween Pro)
            sb.Append("  \"id\": ").Append(Q(Id)).Append(",\n");
            sb.Append("  \"title\": ").Append(Q(Title)).Append(",\n");
            sb.Append("  \"version\": ").Append(Q(Version)).Append(",\n");
            sb.Append("  \"code\": ").Append(Code == null ? "null" : Q(Code)).Append(",\n");
            sb.Append("  \"base\": ").Append(Q(Base)).Append(",\n");
            sb.Append("  \"source\": ").Append(Q(src.Title)).Append(",\n");
            sb.Append("  \"exefs_sha1\": ").Append(codeSha1 == null ? "null" : Q(codeSha1)).Append(",\n");
            if (known != null)
            {
                // the editions imported (a game mod released per edition with the same data: Lumi BD and SP) - this one and an
                // earlier import's of the same mod
                var eds = new List<string> { known.Edition };
                try
                {
                    string earlier = earlierPlace == null ? null : Path.Combine(earlierPlace, "Lustre", "mod.json");
                    if (earlier != null && File.Exists(earlier) && Json.Parse(File.ReadAllText(earlier)) is Dictionary<string, object> ej)
                    {
                        if (ej.TryGetValue("editions", out var ev) && ev is List<object> el)
                            foreach (var e in el) { string s = Convert.ToString(e); if (!eds.Contains(s)) eds.Add(s); }
                        else if (ej.TryGetValue("exefs_sha1", out var es) && es != null && !eds.Contains(EditionOf(Convert.ToString(es))))
                            eds.Add(EditionOf(Convert.ToString(es)));
                    }
                }
                catch (Exception) { }
                eds.Sort();
                sb.Append("  \"editions\": [").Append(string.Join(", ", eds.ConvertAll(Q))).Append("],\n");
            }
            sb.Append("  \"platform\": ").Append(Platform).Append(",\n");
            sb.Append("  \"astc\": ").Append(GpuHasAstc ? "true" : "false").Append(",\n");
            sb.Append("  \"bc\": ").Append(GpuHasBc ? "true" : "false").Append(",\n");
            sb.Append("  \"bundles\": ").Append(bundles.Count).Append(",\n");
            // the shader writer that converted the mod's Shader objects: a converter change converts the game again, and a mod
            // with shaders shows that it needs importing again (PcMods)
            sb.Append("  \"shaders\": ").Append(ShaderIdentity == null ? "null" : Q(ShaderIdentity)).Append(",\n");
            sb.Append("  \"shader_objects\": ").Append(shaderObjects).Append(",\n");
            // what the writer left out (mod mode): a later converter may convert it (PcMods.ShadersStale -> import again)
            sb.Append("  \"shader_failures\": [").Append(string.Join(", ", shaderFailureLines.ConvertAll(Q))).Append("],\n");
            sb.Append("  \"repaired\": ").Append(repaired).Append(",\n");
            sb.Append("  \"characters\": ").Append(HasCharacterApp(src) ? "true" : "false").Append(",\n");
            sb.Append("  \"order\": ").Append(Order ?? DateTime.UtcNow.Ticks).Append(",\n");
            sb.Append("  \"imported\": ").Append(Q(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"))).Append(",\n");
            sb.Append("  \"warnings\": [");
            lock (Errors) for (int i = 0; i < Warnings.Count; i++) sb.Append(i > 0 ? ", " : "").Append(Q(Warnings[i]));
            sb.Append("]\n}\n");
            File.WriteAllText(Path.Combine(work, "Lustre", "mod.json"), sb.ToString());
            Status = "Putting it in place...";
            Stage?.Invoke("finishing");
            if (single)
            {
                var file = File.Mount(work);
                if (src.DataFile != null)                                   // (what the import above made something else of)
                    foreach (var f in src.Files) if (f.StartsWith(sa, StringComparison.Ordinal)) file.Remove(f);
                file.SetFact(ImportSteps.From, null);                       // (from here on it is no import that could go on)
                file.SetFact(ImportSteps.Whole, null);
                file.SetFact(DataPlaces.Kind, DataPlaces.KindMod);
                file.SetFact("title", Title);
                file.SetFact(DataPlaces.ModId, Id);
                file.SetFact(PackUpdate.Made, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture));
                file.SetFact(DataPlaces.Ready, "1");
                file.Commit();
                File.Close(work);
            }
            PutInPlace(work, final, earlierPlace);
            return null;
        }

        // over an earlier import, which the game that runs may have open (InPlace)
        void PutInPlace(string work, string final, string earlierPlace)
        {
            bool inPlace = InPlace.Put(work, final);
            if (earlierPlace != null && !InPlace.Same(earlierPlace, final))
                try { inPlace &= InPlace.Delete(earlierPlace); } catch (Exception x) { Log($"{Title}: its earlier import {earlierPlace} could not be deleted: {x.Message}"); }
            if (!inPlace)
            {
                Log($"{Title}: an earlier import is in use, or another window of Lustre is open: the new import takes its place at the next start");
                lock (Errors) Warnings.Add(AfterRestart);
            }
            Status = "Done.";
            Now = Phase.Done;
        }

        // the path-like strings of a Dpr.bin (bundle and asset names): enough to tell which game's file list it is
        static HashSet<string> Names(byte[] b)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            int start = -1;
            bool slash = false;
            for (int i = 0; i <= b.Length; i++)
            {
                bool printable = i < b.Length && b[i] >= 0x20 && b[i] < 0x7F;
                if (printable)
                {
                    if (start < 0) { start = i; slash = false; }
                    if (b[i] == (byte)'/') slash = true;
                    continue;
                }
                if (start >= 0 && slash && i - start >= 8) set.Add(Encoding.ASCII.GetString(b, start, i - start));
                start = -1;
            }
            return set;
        }

        static void IndexShaders(ConvertContext ctx, byte[] bundle)
        {
            foreach (var e in UnityFs.Read(bundle).Entries)
            {
                if (e.IsStream) continue;
                var sf = SerializedFile.Read(e.Data, e.Name);
                if (!ctx.ShaderNames.TryGetValue(e.Name, out var names)) ctx.ShaderNames[e.Name] = names = new Dictionary<long, string>();
                foreach (var o in sf.TableOrder) if (o.ClassId == 48) names[o.PathId] = ShaderPack.ShaderName(o);
            }
        }

        /// <summary>The path part before `marker` shared by the most files (marker at a folder start), or null.</summary>
        static string Prefix(List<string> files, string marker, bool includeMarker)
        {
            var count = new Dictionary<string, int>();
            foreach (var f in files)
            {
                int i;
                if (f.StartsWith(marker, StringComparison.Ordinal)) i = 0;
                else if ((i = f.IndexOf("/" + marker, StringComparison.Ordinal)) >= 0) i++;
                else continue;
                string p = f.Substring(0, i) + (includeMarker ? marker : "");
                count[p] = count.TryGetValue(p, out int n) ? n + 1 : 1;
            }
            string best = null;
            foreach (var kv in count)
                if (best == null || kv.Value > count[best] || (kv.Value == count[best] && kv.Key.Length < best.Length)) best = kv.Key;
            return best;
        }

        static bool IsDoc(string f)
        {
            string n = Path.GetFileName(f).ToLowerInvariant();
            return n.StartsWith("readme") || n.StartsWith("license") || n.StartsWith("licence") || n.StartsWith("notice")
                   || n.Contains("changelog") || (n.EndsWith(".txt") && n.Contains("readme"));
        }

        static string Local(string rel) => rel.Replace('/', Path.DirectorySeparatorChar);

        /// <summary>A Nexus Mods download's name, "<title>-<mod id>-<version, dots as dashes>-<upload time>" (e.g. "Lumi
        /// Resaturated 2.2F-39-2-2F-1751751770"): the title and the version; any other name as it is.</summary>
        public static string NexusName(string name, out string version)
        {
            version = "";
            var m = System.Text.RegularExpressions.Regex.Match(name ?? "", @"^(.+?)-\d+-([0-9A-Za-z]+(?:-[0-9A-Za-z]+)*)-\d{9,11}$");
            if (!m.Success) return name;
            version = m.Groups[2].Value.Replace('-', '.');
            string title = m.Groups[1].Value.Trim();
            // the version written inside the title as well ("Dechibified Platinum v2.0.0 - Base BDSP"): once is enough
            string inner = System.Text.RegularExpressions.Regex.Replace(title,
                @"\s+v?" + System.Text.RegularExpressions.Regex.Escape(version) + @"(?=\s|$)", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
            if (inner.Length > 0 && inner != title) return inner;
            return title.EndsWith(version, StringComparison.OrdinalIgnoreCase) || title.EndsWith("v" + version, StringComparison.OrdinalIgnoreCase)
                ? title.Substring(0, title.Length - version.Length).TrimEnd(' ', 'v', 'V').Trim() : title;
        }

        public static string Slug(string name)
        {
            var sb = new StringBuilder();
            foreach (char ch in (name ?? "").ToLowerInvariant())
            {
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')) sb.Append(ch);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
                if (sb.Length >= 48) break;
            }
            string s = sb.ToString().Trim('-');
            return s.Length > 0 ? s : "mod";
        }

        static string Q(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        void ForEach(List<string> items, Action<string> work)
        {
            int next = -1;
            var threads = new List<Thread>();
            for (int t = 0; t < Math.Max(1, Workers); t++)
            {
                var th = new Thread(() =>
                {
                    while (!cancel)
                    {
                        int i = Interlocked.Increment(ref next);
                        if (i >= items.Count) break;
                        try { work(items[i]); }
                        catch (Exception x)
                        {
                            lock (Errors) { if (Errors.Count < 50) Errors.Add(items[i] + ": " + x.GetType().Name + ": " + x.Message); }
                        }
                        Interlocked.Increment(ref Done);
                    }
                }) { IsBackground = true, Name = "Lustre mod import " + t };
                threads.Add(th);
                th.Start();
            }
            foreach (var th in threads) th.Join();
        }
    }
}
