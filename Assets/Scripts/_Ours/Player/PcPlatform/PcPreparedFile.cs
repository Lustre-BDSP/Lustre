#if !SWITCH
// PC platform layer: a game file prepared elsewhere (Brilliant Diamond.lustre from another computer or another Lustre folder), chosen on
// the first-start screen. It is moved into data/, or used where it lies: then its folder is remembered in settings.ini
// (data_folder) and is where Lustre looks for all data files. The same for the small file a new version brings (PcConvert.PackUpdate).
//
// A phone takes everything that way: the game, the other edition, mods, the National Dex and the music of other games, one file for each, in any order.
// They lie in the app's folder (or were picked there) and go to their place.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PcConvert;

namespace PcPlatform
{
    public sealed class PcPreparedFile
    {
        public const string FolderKey = "data_folder";

        public string Source { get; private set; }
        public string Title { get; private set; }
        public volatile string Problem;
        public volatile bool Done;
        string target;

        /// <summary>This Lustre takes game files from another computer as a rule (a Mac, a phone; PcFirstRun): a new version of it comes with a small file for the prepared game.</summary>
        public static bool Brought;

        /// <summary>What is wrong with a file for this player, or null. The small file of a game (PackUpdate) and the big one can come in any order:
        /// a big one from an earlier version is fine when the small one makes it this version's, or while the small one is still missing.</summary>
        public static string Check(string path, out string title)
        {
            title = null;
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return "There is no such file.";
            if (PackFile.Newer(path)) return "This file was made by a newer version of Lustre. Please update Lustre to use it.";
            if (!PackFile.Is(path)) return PcTarget.Phone ? PcSaid.Of("{0} was not made by Lustre, or it is damaged.", Path.GetFileName(path)) : Path.GetFileName(path) + " is not a prepared Lustre file. The right one is called " + PcData.BrilliantDiamond +
                PackFile.Extension + " or " + PcData.ShiningPearl + PackFile.Extension + ".";
            try
            {
                using var file = PackFile.Read(path);
                title = file.Fact("title") ?? Path.GetFileNameWithoutExtension(path);
                bool small = file.Fact(DataPlaces.Kind) == PackUpdate.Kind;
                if (PcTarget.Phone && Part(file)) return PartProblem(file, path, title);
                if (!small && file.Fact(DataPlaces.Kind) != DataPlaces.KindGame) return "This is " + title + ". Choose the file of the game itself first.";
                if (file.Fact(DataPlaces.Ready) == null) return "This file is not finished: preparing the game stopped before its end.";
                PcPrepare.Target(out int platform, out bool astc, out _, out _, out bool bc);
                string source = file.Fact("source") ?? "";
                string system = DataSource.OtherSystem(source, platform);
                if (system != null) return PcTarget.Phone ? PcSaid.Of(OtherSystem, Path.GetFileName(path), system) : "This file was prepared for " + system + ". The game has to be prepared for the system it is played on.";
                if (DataSource.ForAnotherCard(source, astc, bc, PcTarget.Phone))
                    return "This file was prepared on a computer with another kind of graphics card, and this one cannot show its textures. Prepare the game on this computer.";
                string own = DataPlaces.DataFile(title);
                if (small)
                {
                    string other = OtherVersion(path);
                    if (other != null) return other;
                    if (file.Verify().Count > 0) return PcSaid.Of("{0} is damaged. Please copy it again.", Path.GetFileName(path));
                    return System.IO.File.Exists(own) && PackFile.Damage(own) == null && PackUpdate.Matches(own, path) == PackUpdate.Match.Strange ? Strange(own, path) : null;
                }
                // (by itself, or with a small file that lies beside it: that one comes along)
                string problem = OtherVersion(path);
                if (problem == null || PcData.MadeByNewer(path) || !PcData.OurTweens(path) || !Brought && PackUpdate.Of(own) == null) return problem;
                string there = PackUpdate.Of(own);
                if (there == null || PackFile.Damage(there) != null || OtherVersion(there) != null) return null;         // (Wanted asks for the small one)
                return PackUpdate.Matches(path, there) == PackUpdate.Match.Fits ? null : Strange(path, there);
            }
            catch (Exception e) { return Path.GetFileName(path) + " cannot be read: " + e.Message; }
            finally { PackFiles.Close(path); }
        }

        // ---- what comes besides the game (a phone)

        static bool Part(PackFile file) => file.Fact(DataPlaces.Kind) is DataPlaces.KindMod or DataPlaces.KindEdition or DataPlaces.KindMusic || file.Fact(PackUpdate.For) != null;

        const string OtherSystem = "{0} was made for {1}. Make it for this phone on the computer: Options, Prepare for a phone.";
        const string NewerVersion = "This file was made by a newer version of Lustre. Please update Lustre to use it.";

        static string PartProblem(PackFile file, string path, string title)
        {
            string name = Path.GetFileName(path), kind = file.Fact(DataPlaces.Kind);
            if (file.Fact(DataPlaces.Ready) == null) return PcSaid.Of("{0} is not finished: making it stopped before its end. Make it again on the computer: Options, Prepare for a phone.", name);
            if (kind == DataPlaces.KindMusic) return PcMusicFile.Problem(file);
            PcPrepare.Target(out int platform, out _, out _, out _, out _);
            if (DataSource.OtherSystem(file.Fact("source"), platform) is string system) return PcSaid.Of(OtherSystem, name, system);
            if (PcData.MadeByNewer(path)) return NewerVersion;
            if (kind == DataPlaces.KindEdition)
                return DataPlaces.Fact(DataPlaces.DataFile(title), DataPlaces.Kind) == DataPlaces.KindGame ? PcSaid.Of("{0} is in Lustre already.", title) : null;
            if (kind == PackUpdate.Kind)                                   // (the small file of a mod)
            {
                string big = DataPlaces.ModFile(file.Fact(DataPlaces.ModId), title);
                if (!System.IO.File.Exists(big)) return PcSaid.Of("{0} only brings {1} up to date, and that file is not here yet. Copy it first.", name, Path.GetFileName(big));
                switch (PackUpdate.Matches(big, path))
                {
                    case PackUpdate.Match.Older: return PcSaid.Of("{0} is newer than this file and needs nothing from it.", Path.GetFileName(big));
                    case PackUpdate.Match.Strange: return PcSaid.Of("{0} does not belong to the {1} that is here. Copy the big file from the computer again.", name, Path.GetFileName(big));
                }
                return null;
            }
            // a mod
            var j = PcFits.Manifest(path);
            if (j == null) return PcSaid.Of("{0} holds no mod that Lustre can read. Make it again on the computer: Options, Prepare for a phone.", name);
            int format = j.TryGetValue("format", out var f) ? Convert.ToInt32(f) : 0;
            if (format > ModImport.Format || PcFits.Text(j, "id") == DataPlaces.NationalId && NatDexImport.LayerVersion(path) > NatDexImport.OutputVersion)
                return NewerVersion;
            if (format < ModImport.Format) return PcSaid.Of("{0} was made by an older version of Lustre. Make it again on the computer: Options, Prepare for a phone.", name);
            return PcFits.Why(j, true, name);
        }

        /// <summary>What is still missing for the mods that are here, a line for each (PcSaid); none when all is well. (One file can come before the other.)</summary>
        public static List<string> Missing()
        {
            var here = new Dictionary<string, string>(StringComparer.Ordinal);
            var lines = new List<string>();
            var mods = new List<(string title, string on, string onTitle)>();
            foreach (string place in DataPlaces.ModRoots())
            {
                var j = PcFits.Manifest(place);
                string id = PcFits.Text(j, "id"), title = ModTitle(j) ?? id, on = PcFits.Text(j, "base");
                if (id == null) continue;
                here[id] = title;
                if (PcFits.Text(j, "code") != null) continue;
                mods.Add((title, on, on == LumiOriginals.Id ? "Luminescent Platinum" : on));
                if (ModImport.BuildOf(title, out _, out _, out string needs) && needs != null) mods.Add((title, needs, NameOf(needs)));
            }
            foreach (var (title, on, onTitle) in mods)
                if (on != null && on != PcMods.Vanilla && on != ModImport.CharacterPacks && !here.ContainsKey(on)) lines.Add(PcSaid.Of("{0} is here, but it needs {1}, which is not here yet.", title, onTitle));
            return lines;
        }

        // (the National Dex is called "Lustre National Dex" in itself)
        static string ModTitle(Dictionary<string, object> j) => PcFits.Text(j, "id") == DataPlaces.NationalId ? DataPlaces.National : PcFits.Text(j, "title");

        // ("coronet-platinum": an id is a title in small letters)
        static string NameOf(string id) => System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(id.Replace('-', ' '));

        // a file whose format, shaders or code are not this player's, or null
        static string OtherVersion(string path)
        {
            const string Update = "This file was prepared by a newer version of Lustre. Please update Lustre to use it.";
            bool newer = PcData.MadeByNewer(path), small = DataPlaces.Fact(path, DataPlaces.Kind) == PackUpdate.Kind;
            if (DataPlaces.Fact(path, "format") == PcData.Format.ToString() && ShaderRewriters.Current(DataPlaces.Fact(path, "shaders")) && PcData.OurTweens(path) && PcGenerate.Fits(PcGameAssembly.CodeDirOf(path))) return null;
            if (PcTarget.Phone && !newer) return PcSaid.Of("{0} belongs to another version of Lustre. This one and the computer's have to be the same; then make it again: Options, Prepare for a phone.", Path.GetFileName(path));
            return newer ? PcTarget.Phone ? NewerVersion : Update : small ? Path.GetFileName(path) + " belongs to another version of Lustre. Choose one that was made with this version."
                : "This file was prepared by another version of Lustre. Prepare the game again with this one.";
        }

        static string Strange(string game, string small) =>
            PcSaid.Of("The two files do not belong together: {0} needs a newer {1}. Choose the big file that came with the small one. Your saves stay as they are.", Path.GetFileName(small), Path.GetFileName(game));

        /// <summary>The game is there with this player's data and code (a big file from before may lack only the code: the small one brings it).</summary>
        public static bool Complete => PcData.Ready && PcGenerate.Fits(PcGameAssembly.CodeDirOf(PcData.Root));

        /// <summary>Which of the two files is still missing or does not fit, for the page that asks for them; null: neither is there.</summary>
        public static string Wanted()
        {
            foreach (string name in new[] { PcData.BrilliantDiamond, PcData.ShiningPearl })
            {
                string game = DataPlaces.DataFile(name), small = PackUpdate.Of(game), called = Path.GetFileName(PackUpdate.Place(game));
                bool big = System.IO.File.Exists(game);
                if (big && DataPlaces.Fact(game, DataPlaces.Kind) == DataPlaces.KindEdition) continue;     // (only its movies)
                if (!big && small == null) continue;
                if (big && PackFile.Damage(game) != null) return null;                                     // (the page's own words for it)
                string wrong = small == null ? null : Unfit(small);
                if (!big) return wrong ?? called + " is in place. The big file, " + name + PackFile.Extension + ", is still missing. Choose it now.";
                if (small == null) return "This version of Lustre needs a small new file, " + called + ". Lustre makes it on the computer where you prepared the game, once it has this version there too. " + name +
                    PackFile.Extension + " stays as it is, and so do your saves and settings.";
                if (wrong != null) return wrong;
                if (PackUpdate.Matches(game, small) != PackUpdate.Match.Fits) return Strange(game, small);
            }
            return null;
        }

        static string Unfit(string small)
        {
            string damage = PackFile.Damage(small);
            return damage != null ? Path.GetFileName(small) + " cannot be read, perhaps because copying it broke off. Please copy it again and choose it here." : OtherVersion(small);
        }

        // ---- phones: where the player puts the file

        /// <summary>The folder a phone looks in: the app's own, which its owner can reach.</summary>
        public static string PhoneFolder => PcPaths.UserDir;

        /// <summary>How to get there, for the page that asks for the file.</summary>
        public static string PhoneFolderWords =>
#if UNITY_ANDROID && !UNITY_EDITOR
            "- copy it to the phone with a cable, for example into Download, then press the button and choose it\n- or, where your phone and computer allow it, straight into Android > data > " +
            UnityEngine.Application.identifier + " > files: then Lustre finds it by itself";
#else
            "- in the Files app: On My iPhone (or iPad) > Lustre\n- or on a computer, with the cable: your iPhone > Files > Lustre";
#endif

        /// <summary>The names of what is in Lustre, for the page that takes more files.</summary>
        public static List<string> Here()
        {
            var names = new List<string>();
            foreach (string f in DataPlaces.Files(DataPlaces.KindGame)) names.Add(DataPlaces.Fact(f, "title") ?? Path.GetFileNameWithoutExtension(f));
            foreach (string f in DataPlaces.Files(DataPlaces.KindEdition)) names.Add(DataPlaces.Fact(f, "title") ?? Path.GetFileNameWithoutExtension(f));
            foreach (string f in DataPlaces.ModRoots()) names.Add(ModTitle(PcFits.Manifest(f)) ?? Path.GetFileNameWithoutExtension(f));
            foreach (string id in PcMusicFile.Installed(PcMusicFile.Games)) names.Add(PcMusicFile.Title(id));
            return names;
        }

        // ---- files of the app's folder that were of no use, as they were (settings.ini): the next start does not stop for them again
        const string RefusedKey = "files_refused";
        static string Seen(FileInfo f) => f.Name + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks;

        public static bool WasRefused(FileInfo f) => Array.IndexOf((PcSettingsIni.Get(RefusedKey) ?? "").Split('/'), Seen(f)) >= 0;

        public static void Refuse(FileInfo f)
        {
            if (WasRefused(f)) return;
            string had = PcSettingsIni.Get(RefusedKey);
            PcSettingsIni.Set("# files in Lustre's folder that did not fit, as they were", RefusedKey + "=" + (string.IsNullOrEmpty(had) ? "" : had + "/") + Seen(f));
        }

        /// <summary>Something new is here: a file that did not fit before may fit now.</summary>
        public static void RefuseNone() { if (PcSettingsIni.Get(RefusedKey) != null) PcSettingsIni.Remove(RefusedKey); }

        /// <summary>The file is not whole: it may still be on its way (or is no Lustre file at all).</summary>
        public static bool Partial(string path)
        {
            try { return !PackFile.Newer(path) && (!PackFile.Is(path) || PackFile.Damage(path) != null); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return true; }
        }

        /// <summary>What a phone took is in its place: its backup must not take these gigabytes along.</summary>
        public void InPlaceOnPhone()
        {
            InPlaceOnPhone(IsMusic ? Path.Combine(PcMusicFile.Games, id) : target);
            if (small != null) InPlaceOnPhone(PackUpdate.Place(target));
        }

        /// <summary>The game file is in its place on a phone: its copy of the phone must not take these gigabytes along (iCloud).</summary>
        public static void InPlaceOnPhone(string path)
        {
#if UNITY_IOS && !UNITY_EDITOR
            UnityEngine.iOS.Device.SetNoBackupFlag(path);
#endif
        }

        /// <summary>A prepared file somebody put into a folder (a phone: the app's own), or null; the smallest first, since it is whole first.
        /// not: files that are of no use.</summary>
        public static string InFolder(string folder, Func<FileInfo, bool> not)
        {
            try
            {
                var files = new DirectoryInfo(folder).GetFiles("*" + PackFile.Extension);
                Array.Sort(files, (a, b) => a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a.Name, b.Name));
                return Array.Find(files, f => !not(f))?.FullName;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Uses a checked file where it lies.</summary>
        public static void Stay(string path)
        {
            string small = PackUpdate.Of(DataPlaces.DataFile(TitleOf(path))), place = PackUpdate.Place(path);
            if (small != null && PackUpdate.Of(path) == null)                       // (the small file belongs beside the big one)
            {
                System.IO.File.Copy(small, place + ".coming", true);
                InPlace.Put(place + ".coming", place);
            }
            PcSettingsIni.Set("# where the data files are, when not in data/ of the Lustre folder", FolderKey + "=" + Path.GetDirectoryName(Path.GetFullPath(path)));
            PcData.Elsewhere();
        }

        /// <summary>Moves a checked file into data/ (another disk: copied there first), on a thread of its own.</summary>
        public static PcPreparedFile Move(string path, Action<PcPreparedFile> before = null)
        {
            var job = new PcPreparedFile { Source = Path.GetFullPath(path), Title = Path.GetFileNameWithoutExtension(path) };
            job.Title = TitleOf(path);
            using (var file = PackFile.Read(path))
                if (Part(file))
                {
                    job.kind = file.Fact(DataPlaces.Kind);
                    job.id = file.Fact(DataPlaces.ModId);
                }
            job.target = job.kind == DataPlaces.KindMod || job.kind == PackUpdate.Kind ? DataPlaces.ModFile(job.id ?? PcFits.Text(PcFits.Manifest(path), "id"), job.Title) : DataPlaces.DataFile(job.Title);
            if (job.kind != null && Path.GetFileName(job.target) == DataPlaces.National + PackFile.Extension) job.Title = DataPlaces.National;
            PackFiles.Close(path);
            if (Small(path)) job.target = PackUpdate.Place(job.target);
            else if (job.kind != null) { }
            else if (PackUpdate.Of(path) is string beside && Check(beside, out _) == null) job.small = beside;
            job.verifies = job.kind != null || job.Replaces;
            before?.Invoke(job);
            new Thread(job.Run) { IsBackground = true, Name = "Lustre data file" }.Start();
            return job;
        }

        string kind, id;                                // of a file that is not the game's (Part)
        volatile float unpacked = -1;

        /// <summary>The file it replaces is in use: it takes its place at the next start.</summary>
        public bool Later { get; private set; }

        /// <summary>It is a game file or its small one: with it the game can become complete.</summary>
        public bool IsGame => kind == null;
        public bool IsMusic => kind == DataPlaces.KindMusic;

        string small;                                   // a small file that lay beside the chosen one and comes along

        internal string Companion => small;             // the update that came along with this game

        /// <summary>The file is a game's small one.</summary>
        public static bool Small(string path) { using var file = PackFile.Read(path); return file.Fact(DataPlaces.Kind) == PackUpdate.Kind; }

        static string TitleOf(string path) { using var file = PackFile.Read(path); return file.Fact("title") ?? Path.GetFileNameWithoutExtension(path); }

        string Coming => target + ".coming";

        /// <summary>How far a copy is, 0 to 1.</summary>
        public float Progress
        {
            get
            {
                float put;
                if (unpacked >= 0) put = unpacked;
                else
                    try { put = Done ? 1 : (float)((double)new FileInfo(Coming).Length / Math.Max(1, new FileInfo(Source).Length)); }
                    catch (Exception) { put = 0; }
                return verifies ? (looked + put) / 2 : put;
            }
        }

        volatile float looked;

        // Every byte is looked at before a file takes the place of a whole one that is here, and of a mod's, another edition's or a music file always. (A game
        // where there is none, or a damaged one, is not read twice: that is many GB, nothing is lost by it, and the game notices a damaged part: PcBrokenGame.)
        bool verifies;

        bool Replaces => Source != target && System.IO.File.Exists(target) && PackFile.Damage(target) == null && PcBrokenGame.ToRepair(target) == null;

        void Verify()
        {
            using var file = PackFile.Read(Source);
            if (file.Verify((i, n) => looked = (float)i / n).Count == 0) { looked = 1; return; }
            Problem = PcSaid.Of("{0} is damaged. Please copy it again.", Path.GetFileName(Source));
            throw new InvalidDataException(Problem);
        }

        void Run()
        {
            try
            {
                if (verifies) Verify();
                if (IsMusic)
                {
                    PcMusicFile.Unpack(Source, PcMusicFile.Games, p => unpacked = p);
                    System.IO.File.Delete(Source);                              // (its songs are in their place)
                    return;
                }
                if (small != null) Bring(small, PackUpdate.Place(target));           // (first: the big one counts only with it)
                if (kind == DataPlaces.KindMod && PackUpdate.Of(target) is string old) InPlace.Delete(old);      // (the small file of the one before: this one is whole)
                if (Source != target) Bring(Source, target);
                if (kind == DataPlaces.KindMod) OnlyOne();
            }
            catch (Exception e)
            {
                try { if (System.IO.File.Exists(Source) && System.IO.File.Exists(Coming)) System.IO.File.Delete(Coming); } catch (Exception) { }
                Problem = Problem ?? "The file could not be put into " + Path.GetDirectoryName(target) + ": " + e.Message;
            }
            finally { Done = true; }
        }

        // the same mod under another name, or as a folder from before: this one takes its place
        void OnlyOne()
        {
            foreach (string place in DataPlaces.ModRoots())
                if (!InPlace.Same(place, target) && PcFits.Text(PcFits.Manifest(place), "id") is string other && other == PcFits.Text(PcFits.Manifest(target), "id")) InPlace.Delete(place);
        }

        void Bring(string from, string to)
        {
            Problem = DataDisk.Problem(Path.GetDirectoryName(to), 0);
            if (Problem != null) throw new IOException(Problem);
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            string coming = to + ".coming";
            if (System.IO.File.Exists(coming)) System.IO.File.Delete(coming);
            long length = new FileInfo(from).Length;
            try { System.IO.File.Move(from, coming); }
            catch (Exception) when (System.IO.File.Exists(coming) && new FileInfo(coming).Length == length) { }     // (copied; a stick that cannot be written keeps its own)
            Later |= !InPlace.Put(coming, to);
            if (kind == null) PcBrokenGame.Repaired(to);                                 // (a note about the one before)
            string big = kind == PackUpdate.Kind ? DataPlaces.ModFile(id, Title) : null;
            if (big != null && HeldFiles.Holder(big) == null) PackFiles.Close(big);
            if (kind == null) foreach (string name in new[] { PcData.BrilliantDiamond, PcData.ShiningPearl })
                if (HeldFiles.Holder(DataPlaces.DataFile(name)) == null) PackFiles.Close(DataPlaces.DataFile(name));      // (opened again, with the small file as it is now)
        }
    }
}
#endif
