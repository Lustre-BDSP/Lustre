#if !SWITCH
// PC platform layer: the Lustre folder from one version to the next. docs/UPDATES.md has the whole picture.
//
// saves/Lustre.ini says which form the folder has and where each game's save is:
//   layout=1                                 the form of the folder; it goes up when a version lays something out differently
//   release=1                                the newest Lustre that used it
//   folder.luminescent=Luminescent Platinum  the save folder of a game (PcMods' id), so that a new title does not hide a save
//   not.luminescent=Luminescent Platinum 3   a folder with its title that is not its own (the player was asked)
// It lies in saves/ to go along when somebody copies their saves. Lines this version does not know stay.
//
// Open runs once, when the folder is known and before anything in it is read:
//   - a folder of a newer form is left untouched, and the player reads that Lustre has to be updated;
//   - an older one is brought up to date by Steps, one number at a time. What a step changes is copied to saves/ first. A step that fails or is cut
//     off is undone from the copy; the copy of a finished one stays as saves/before layout <n>.
// Without the file (deleted, or only the save folders were copied) the folder counts as the first form, so a step has to look at what is there
// and leave alone what already has its new form.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace PcPlatform
{
    public static class PcFolder
    {
        /// <summary>The form of the folder this version makes. A change to where things lie or how a file of the player is written, which an older
        /// Lustre would take wrongly: one more, and a step in Steps.</summary>
        public const int Layout = 1;
        /// <summary>One more with every release (setup/stages/release.py refuses a number that is out already).
        /// native/windows_launcher/VERSION has it too: Lustre.exe is built with it.</summary>
        public const int Release = 3;

        /// <summary>A way from one form to the next.</summary>
        public sealed class Step
        {
            public int From;
            /// <summary>What it does, for the log and for the player when it fails: "put the screenshots into folders by year".</summary>
            public string What;
            /// <summary>Everything it changes, moves, makes or deletes, below the Lustre folder ("settings.ini", "gifts"). Copied first, so nothing
            /// of the size of data/ (data files have numbers of their own).</summary>
            public string[] Changes;
            public Action<string> Run;                    // (the Lustre folder)
        }

        static readonly Step[] Steps = { };

        const string FileName = "Lustre.ini", LayoutKey = "layout", ReleaseKey = "release", FolderKey = "folder.", NotKey = "not.";
        const string About = "# Lustre keeps this file: the form of its folder, and which save folder belongs to which game. Please leave it here.";
        const string NewerText = "This Lustre folder was used by a newer version of Lustre. Please update Lustre. Your saves and data were not changed.";

        /// <summary>Told what happens (Unity's log).</summary>
        public static Action<string> Log = _ => { };

        // ------------------------------------------------------------------ the form of the folder

        /// <summary>Brings the folder up to this version's form. Null, or why Lustre must not go on with it.</summary>
        public static string Open(string root) => Open(root, Steps, Layout);

        internal static string Open(string root, Step[] steps, int layout)
        {
            string saves = Path.Combine(root, "saves");
            PcConvert.DataPlaces.Cache ??= Path.Combine(root, "cache");              // (where locks lie; PcPaths names the same place later)
            try
            {
                var lines = Lines(saves);
                int? number = Number(lines, LayoutKey), release = Number(lines, ReleaseKey);
                if (number > layout || number == null && release > Release) return NewerText;
                if (lines.Count > 0 && number == null)
                {
                    Log(FileName + " has no number: the folder counts as the first form. The file as it was: " + FileName + ".unread");
                    File.Copy(Path.Combine(saves, FileName), Path.Combine(saves, FileName + ".unread"), true);
                }
                int at = number ?? (Used(root) ? 1 : layout);
                if (at < layout || Copies(saves).Any())
                {
                    using var held = PcConvert.SaveLock.TryTake(saves, out string busy);
                    if (held == null) return busy;
                    if (Number(Lines(saves), LayoutKey) is int now && now >= at) at = now;           // (another window was first)
                    foreach (var (copy, to) in Copies(saves))
                        if (to <= at) Keep(saves, copy, to);
                        else { Log("the step to layout " + to + " was cut off: undone"); Undo(root, copy); }
                    for (; at < layout; at++)
                    {
                        string problem = Take(root, saves, steps.First(s => s.From == at));
                        if (problem != null) return problem;
                    }
                }
                if (number != layout || !(release >= Release))
                    Write(saves, (LayoutKey, Text(layout)), (ReleaseKey, Text(Math.Max(Release, release ?? 0))));
                return null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return "Lustre cannot read or write its files in " + saves + ": " + e.Message;
            }
        }

        // Lustre 1 unpacked Kraken blocks with a program of its own, in Resources/ooz.
        static readonly string[] OldParts = { "ooz", "ooz.exe", "lustre_ooz.cpp", "build.py", "GPL-3.0.txt", "SIMDe-MIT.txt", "TOOLCHAIN.txt", "TOOLCHAIN-windows.txt",
            "ooz-ff5aeb9e45e362e8d6bb1199aa82406285dd2a18.tar.gz", "simde-dd0b662fd8cf4b1617dbbb4d08aa053e512b08e4.tar.gz", "llvm-mingw-notices/COPYING.MinGW-w64-runtime.txt",
            "llvm-mingw-notices/COPYING.winpthreads.txt", "llvm-mingw-notices/LICENSE.llvm-mingw.txt", "llvm-mingw-notices/LICENSE.llvm.txt" };

        /// <summary>Takes away what an earlier Lustre had among the program's own files and this one has not: a new version copied over the old one (the
        /// way to update on Windows) leaves it there. Only the files by these names, and their folders when nothing else is in them.</summary>
        public static void DropOldParts(string program)
        {
            string resources = Path.Combine(program, "Resources"), folder = Path.Combine(resources, "ooz");
            if (!File.Exists(Path.Combine(folder, "lustre_ooz.cpp"))) return;
            try
            {
                // (lustre_ooz.cpp last: it says that there is still something to do)
                foreach (string file in OldParts.OrderBy(n => n == "lustre_ooz.cpp").Select(n => Path.Combine(folder, n)).Where(File.Exists)) File.Delete(file);
                foreach (string empty in new[] { Path.Combine(folder, "llvm-mingw-notices"), folder, resources })
                    if (Directory.Exists(empty) && !Directory.EnumerateFileSystemEntries(empty).Any()) Directory.Delete(empty);
                Log("the files of an earlier version in " + folder + " were taken away");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log("files of an earlier version stay in " + folder + ": " + e.Message); }
        }

        // One step, whole or not at all: copy (under its last name once it is whole), change, number, and then the copy gets the name it keeps.
        static string Take(string root, string saves, Step step)
        {
            int to = step.From + 1;
            string copy = Path.Combine(saves, CopyMark + Text(to)), part = copy + ".part";
            Log("layout " + Text(to) + ": " + step.What);
            if (Directory.Exists(part)) Directory.Delete(part, true);
            Directory.CreateDirectory(part);
            var list = new List<string>();
            foreach (string rel in step.Changes)
            {
                string from = Path.Combine(root, rel);
                if (Path.GetFullPath(from) == Path.GetFullPath(saves)) throw new ArgumentException("a step names what it changes in saves/, not saves/ itself");
                bool there = File.Exists(from) || Directory.Exists(from);
                list.Add((there ? "+" : "-") + rel);
                if (there) CopyTo(from, Path.Combine(part, "files", rel));
            }
            File.WriteAllLines(Path.Combine(part, ListName), list);
            Directory.Move(part, copy);
            try
            {
                step.Run(root);
                Write(saves, (LayoutKey, Text(to)));
            }
            catch (Exception e)
            {
                Log("layout " + Text(to) + " failed, everything is put back: " + e);
                Undo(root, copy);
                return "Lustre could not bring its folder up to date (" + step.What + "): " + e.Message + " Everything is as it was before.";
            }
            Keep(saves, copy, to);
            return null;
        }

        const string CopyMark = ".step-", ListName = "changes.txt";

        static List<(string copy, int to)> Copies(string saves) => !Directory.Exists(saves) ? new List<(string, int)>() :
            Directory.GetDirectories(saves, CopyMark + "*").Select(d => (d, int.TryParse(Path.GetFileName(d).Substring(CopyMark.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : -1))
                .Where(x => x.Item2 > 0).OrderByDescending(x => x.Item2).ToList();

        static void Keep(string saves, string copy, int to)
        {
            string name = Path.Combine(saves, "before layout " + Text(to));
            for (int i = 2; Directory.Exists(name); i++) name = Path.Combine(saves, "before layout " + Text(to) + " (" + Text(i) + ")");
            Directory.Move(copy, name);
        }

        // (copies back and deletes the copy last: cut off itself, it is done again)
        static void Undo(string root, string copy)
        {
            foreach (string line in File.ReadAllLines(Path.Combine(copy, ListName)))
            {
                if (line.Length < 2) continue;
                string rel = line.Substring(1), at = Path.Combine(root, rel);
                if (File.Exists(at)) File.Delete(at);
                if (Directory.Exists(at)) Directory.Delete(at, true);
                if (line[0] == '+') CopyTo(Path.Combine(copy, "files", rel), at);
            }
            Directory.Delete(copy, true);
        }

        static void CopyTo(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            if (File.Exists(from)) { File.Copy(from, to, true); return; }
            Directory.CreateDirectory(to);
            foreach (var d in Directory.GetDirectories(from)) CopyTo(d, Path.Combine(to, Path.GetFileName(d)));
            foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        }

        // something of a player's is here
        static bool Used(string root)
        {
            if (File.Exists(Path.Combine(root, "settings.ini"))) return true;
            foreach (string name in new[] { "saves", "data", "mods" })
                if (Directory.Exists(Path.Combine(root, name)) && Directory.EnumerateFileSystemEntries(Path.Combine(root, name)).Any()) return true;
            return false;
        }

        // ------------------------------------------------------------------ the games' save folders

        static readonly object gate = new object();
        static readonly Dictionary<string, string> found = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly Dictionary<string, List<string>> open = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        /// <summary>Tests: a new start.</summary>
        internal static void Forget() { lock (gate) { found.Clear(); open.Clear(); } }

        /// <summary>The name of a game's folder in saves/: the one it had before, else its title. The same for the whole run, once the title is
        /// known (null: its mod is not there, or not looked at yet).</summary>
        public static string SaveFolder(string saves, string id, string title)
        {
            lock (gate)
            {
                if (found.TryGetValue(id, out string name)) return name;
                string own = PcConvert.DataPlaces.FileName(title ?? id), recorded = null;
                var choices = new List<string>();
                try
                {
                    var all = Folders(saves);
                    recorded = all.TryGetValue(id, out string r) ? r : null;
                    var others = new HashSet<string>(all.Where(x => x.Key != id).Select(x => x.Value), StringComparer.OrdinalIgnoreCase);
                    if (title == null) return recorded ?? own;
                    own = OwnName(all, id, title);
                    name = recorded != null && Directory.Exists(Path.Combine(saves, recorded)) ? recorded : own;
                    // More than one folder can be this game's: the one recorded and one with its present title; or, with nothing recorded and none
                    // with its title, the ones no game is known for.
                    if (!string.Equals(name, own, StringComparison.OrdinalIgnoreCase) && HasSave(saves, name) && HasSave(saves, own) && Value(saves, NotKey + id) != own) choices.AddRange(new[] { name, own });
                    else if (recorded == null && !Directory.Exists(Path.Combine(saves, own)) && Directory.Exists(saves))
                        choices.AddRange(Directory.GetDirectories(saves).Select(Path.GetFileName).Where(d => HasSave(saves, d) && !others.Contains(d) && !Named(d))
                            .OrderByDescending(d => SavedAt(saves, d)));
                    if (choices.Count > 0) open[id] = choices;
                    else if (recorded != name) Write(saves, (FolderKey + id, name));
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { name ??= recorded ?? own; Log("the save folder of " + id + ": " + e.Message); }
                return found[id] = name;
            }
        }

        /// <summary>The name a game's own folder has: its title, and its id with it when another game has that folder.</summary>
        public static string OwnName(string saves, string id, string title) => OwnName(Folders(saves), id, title);

        static string OwnName(Dictionary<string, string> all, string id, string title)
        {
            string plain = PcConvert.DataPlaces.FileName(title), name = plain;
            for (int i = 1; all.Any(x => x.Key != id && string.Equals(x.Value, name, StringComparison.OrdinalIgnoreCase)); i++)
                name = plain + " (" + PcConvert.DataPlaces.FileName(id) + (i > 1 ? " " + Text(i) : "") + ")";
            return name;
        }

        /// <summary>Folder names in saves/ that belong to games by their title although nothing is recorded (PcMods: the installed ones).</summary>
        public static Func<IEnumerable<string>> Titles = () => Array.Empty<string>();
        static bool Named(string folder) => folder[0] == '.' || Titles().Any(t => string.Equals(PcConvert.DataPlaces.FileName(t), folder, StringComparison.OrdinalIgnoreCase));

        /// <summary>The folders of which only the player can say which one is this game's (SaveFolder was asked before), or null.</summary>
        public static List<string> Unclear(string id) { lock (gate) return open.TryGetValue(id, out var l) ? l : null; }

        /// <summary>The player's answer, for the next start: one of the folders, or null for none of them (a folder of its own).</summary>
        public static void Belongs(string saves, string id, string title, string folder)
        {
            string own = OwnName(saves, id, title);
            if (folder == null) Directory.CreateDirectory(Path.Combine(saves, folder = own));
            Write(saves, folder == own ? new[] { (FolderKey + id, folder) } : new[] { (FolderKey + id, folder), (NotKey + id, own) });
        }

        // (after a crash in the middle of a write the only good save can be in "being written": PcSaveWriter.PreviousFolder)
        static readonly string[] SaveNames = { "SaveData.bin", "Backup.bin", "being written/SaveData.bin", "being written/Backup.bin" };
        static bool HasSave(string saves, string folder) => SaveNames.Any(f => File.Exists(Path.Combine(saves, folder, f)));

        /// <summary>When the save in a folder was written last.</summary>
        public static DateTime SavedAt(string saves, string folder) =>
            SaveNames.Select(f => Path.Combine(saves, folder, f)).Where(File.Exists).Select(File.GetLastWriteTime).DefaultIfEmpty().Max();

        static Dictionary<string, string> Folders(string saves)
        {
            var all = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in Lines(saves))
            {
                int eq = line.IndexOf('=');
                if (eq < 0 || !line.StartsWith(FolderKey, StringComparison.Ordinal)) continue;
                string name = line.Substring(eq + 1).Trim();
                if (name.Length > 0 && name == PcConvert.DataPlaces.FileName(name)) all[line.Substring(FolderKey.Length, eq - FolderKey.Length)] = name;      // (never a path)
            }
            return all;
        }

        // ------------------------------------------------------------------ the file

        static string Text(int n) => n.ToString(CultureInfo.InvariantCulture);

        static List<string> Lines(string saves)
        {
            string file = Path.Combine(saves, FileName);
            return File.Exists(file) ? File.ReadAllLines(file).ToList() : new List<string>();
        }

        static string Value(string saves, string key) => Lines(saves).Where(l => l.StartsWith(key + "=", StringComparison.Ordinal)).Select(l => l.Substring(key.Length + 1).Trim()).FirstOrDefault();

        static int? Number(List<string> lines, string key)
        {
            foreach (string line in lines)
                if (line.StartsWith(key + "=", StringComparison.Ordinal) && int.TryParse(line.Substring(key.Length + 1).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0) return n;
            return null;
        }

        static void Write(string saves, params (string key, string value)[] entries)
        {
            lock (gate)
            {
                // (of a damaged file the lines that can be lines of it)
                var lines = Lines(saves).Where(l => l.StartsWith("#", StringComparison.Ordinal) || l.IndexOf('=') > 0 && !l.Any(char.IsControl)).ToList();
                if (!lines.Contains(About)) lines.Insert(0, About);
                foreach (var (key, value) in entries)
                {
                    int i = lines.FindIndex(l => l.StartsWith(key + "=", StringComparison.Ordinal));
                    if (i < 0) { i = lines.Count; lines.Add(null); }
                    lines[i] = key + "=" + value;
                }
                Directory.CreateDirectory(saves);
                string part = Path.Combine(saves, "." + FileName + "." + Guid.NewGuid().ToString("N") + ".new");
                try
                {
                    using (var f = new FileStream(part, FileMode.CreateNew, FileAccess.Write))
                    {
                        f.Write(new System.Text.UTF8Encoding(false).GetBytes(string.Join("\n", lines) + "\n"));
                        f.Flush(true);
                    }
                    PcMove.Over(part, Path.Combine(saves, FileName));
                }
                finally { try { File.Delete(part); } catch (Exception) { } }
            }
        }
    }
}
#endif
