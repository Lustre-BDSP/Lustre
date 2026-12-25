#if !SWITCH
// PC platform layer: a game file prepared elsewhere (Brilliant Diamond.lustre from another computer or another Lustre folder), chosen on
// the first-start screen. It is moved into data/, or used where it lies: then its folder is remembered in settings.ini
// (data_folder) and is where Lustre looks for all data files. The same for the small file a new version brings (PcConvert.PackUpdate).
using System;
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
            if (!PackFile.Is(path)) return Path.GetFileName(path) + " is not a prepared Lustre file. The right one is called " + PcData.BrilliantDiamond +
                PackFile.Extension + " or " + PcData.ShiningPearl + PackFile.Extension + ".";
            try
            {
                using var file = PackFile.Read(path);
                title = file.Fact("title") ?? Path.GetFileNameWithoutExtension(path);
                bool small = file.Fact(DataPlaces.Kind) == PackUpdate.Kind;
                if (!small && file.Fact(DataPlaces.Kind) != DataPlaces.KindGame) return "This is " + title + ". Choose the file of the game itself first.";
                if (file.Fact(DataPlaces.Ready) == null) return "This file is not finished: preparing the game stopped before its end.";
                PcPrepare.Target(out int platform, out bool astc, out _, out _, out bool bc);
                string source = file.Fact("source") ?? "";
                string system = DataSource.OtherSystem(source, platform);
                if (system != null) return "This file was prepared for " + system + ". The game has to be prepared for the system it is played on.";
                if (DataSource.ForAnotherCard(source, astc, bc))
                    return "This file was prepared on a computer with another kind of graphics card, and this one cannot show its textures. Prepare the game on this computer.";
                string own = DataPlaces.DataFile(title);
                if (small)
                {
                    string other = OtherVersion(path);
                    if (other != null) return other;
                    if (file.Verify().Count > 0) return Path.GetFileName(path) + " is damaged. Please copy it again.";
                    return System.IO.File.Exists(own) && PackFile.Damage(own) == null && PackUpdate.Matches(own, path) == PackUpdate.Match.Strange ? Strange(own, path) : null;
                }
                // (by itself, or with a small file that lies beside it: that one comes along)
                string problem = OtherVersion(path);
                if (problem == null || PcData.MadeByNewer(path) || !Brought && PackUpdate.Of(own) == null) return problem;
                string there = PackUpdate.Of(own);
                if (there == null || PackFile.Damage(there) != null || OtherVersion(there) != null) return null;         // (Wanted asks for the small one)
                return PackUpdate.Matches(path, there) == PackUpdate.Match.Fits ? null : Strange(path, there);
            }
            catch (Exception e) { return Path.GetFileName(path) + " cannot be read: " + e.Message; }
            finally { PackFiles.Close(path); }
        }

        // a file whose format, shaders or code are not this player's, or null
        static string OtherVersion(string path)
        {
            const string Update = "This file was prepared by a newer version of Lustre. Please update Lustre to use it.";
            bool newer = PcData.MadeByNewer(path), small = DataPlaces.Fact(path, DataPlaces.Kind) == PackUpdate.Kind;
            if (DataPlaces.Fact(path, "format") == PcData.Format.ToString() && DataPlaces.Fact(path, "shaders") == ShaderRewriters.Identity && PcGenerate.Fits(PcGameAssembly.CodeDirOf(path))) return null;
            return newer ? Update : small ? Path.GetFileName(path) + " belongs to another version of Lustre. Choose the one that came with this version."
                : "This file was prepared by another version of Lustre. Prepare the game again with this one.";
        }

        static string Strange(string game, string small) => "The two files do not belong together: " + Path.GetFileName(small) + " needs a newer " + Path.GetFileName(game) +
            ". Choose the big file that came with the small one. Your saves stay as they are.";

        /// <summary>The game is there with this player's data and code (a big file from before may lack only the code: the small one brings it).</summary>
        public static bool Complete => PcData.Ready && PcGenerate.Fits(PcGameAssembly.CodeDirOf(PcData.Root));

        /// <summary>Which of the two files is still missing or does not fit, for the page that asks for them; null: neither is there.</summary>
        public static string Wanted()
        {
            foreach (string name in new[] { PcData.BrilliantDiamond, PcData.ShiningPearl })
            {
                string game = DataPlaces.DataFile(name), small = PackUpdate.Of(game), called = Path.GetFileName(PackUpdate.Place(game));
                bool big = System.IO.File.Exists(game);
                if (!big && small == null) continue;
                if (big && PackFile.Damage(game) != null) return null;                                     // (the page's own words for it)
                string wrong = small == null ? null : Unfit(small);
                if (!big) return wrong ?? called + " is in place. The big file, " + name + PackFile.Extension + ", is still missing. Choose it now.";
                if (small == null) return "This version of Lustre needs a small new file for your game, " + called + ". It came with the app. Your big file, " + name +
                    PackFile.Extension + ", stays as it is, and so do your saves and settings.";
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
        public static PcPreparedFile Move(string path)
        {
            var job = new PcPreparedFile { Source = Path.GetFullPath(path), Title = Path.GetFileNameWithoutExtension(path) };
            job.Title = TitleOf(path);
            job.target = DataPlaces.DataFile(job.Title);
            if (Small(path)) job.target = PackUpdate.Place(job.target);
            else if (PackUpdate.Of(path) is string beside && Check(beside, out _) == null) job.small = beside;
            new Thread(job.Run) { IsBackground = true, Name = "Lustre data file" }.Start();
            return job;
        }

        string small;                                   // a small file that lay beside the chosen one and comes along

        /// <summary>The file is a game's small one.</summary>
        public static bool Small(string path) { using var file = PackFile.Read(path); return file.Fact(DataPlaces.Kind) == PackUpdate.Kind; }

        static string TitleOf(string path) { using var file = PackFile.Read(path); return file.Fact("title") ?? Path.GetFileNameWithoutExtension(path); }

        string Coming => target + ".coming";

        /// <summary>How far a copy is, 0 to 1.</summary>
        public float Progress
        {
            get
            {
                try { return Done ? 1 : (float)((double)new FileInfo(Coming).Length / Math.Max(1, new FileInfo(Source).Length)); }
                catch (Exception) { return 0; }
            }
        }

        void Run()
        {
            try
            {
                if (small != null) Bring(small, PackUpdate.Place(target));           // (first: the big one counts only with it)
                if (Source != target) Bring(Source, target);
            }
            catch (Exception e)
            {
                try { if (System.IO.File.Exists(Source) && System.IO.File.Exists(Coming)) System.IO.File.Delete(Coming); } catch (Exception) { }
                Problem = Problem ?? "The file could not be put into " + Path.GetDirectoryName(target) + ": " + e.Message;
            }
            Done = true;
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
            InPlace.Put(coming, to);
            foreach (string name in new[] { PcData.BrilliantDiamond, PcData.ShiningPearl }) PackFiles.Close(DataPlaces.DataFile(name));      // (opened again, with the small file as it is now)
        }
    }
}
#endif
