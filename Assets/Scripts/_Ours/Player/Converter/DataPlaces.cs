// Lustre: where the prepared data, the mods and the working files lie. Owned code. The player sets it at start (PcPaths); tools and tests
// set it to folders of their own. docs/DATA_FILES.md has the whole tree.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PcConvert
{
    public static class DataPlaces
    {
        /// <summary>The data files: one per game and import.</summary>
        public static string Data;
        /// <summary>One folder per mod; also where the player drops downloaded ones.</summary>
        public static string Mods;
        /// <summary>Working files. All of it may be deleted while Lustre is closed: nothing in here is missed.</summary>
        public static string Cache;

        /// <summary>The National Dex import: its data file's title, and the id its manifest has.</summary>
        public const string National = "National Dex", NationalId = "lustre-national-dex";

        /// <summary>What a data file holds (its fact "kind"): a game, the other edition's own files, a game mod, an import; the music of one game, on its way to a
        /// phone (PcMusicFile).</summary>
        public const string Kind = "kind", KindGame = "game", KindEdition = "edition", KindMod = "mod", KindMusic = "music";
        /// <summary>The fact a finished data file has; one still being made or changed has not.</summary>
        public const string Ready = "ready";

        /// <summary>The data file of a title ("Brilliant Diamond").</summary>
        public static string DataFile(string title) => Path.Combine(Data, PlaceName(title) + PackFile.Extension);

        /// <summary>Where a damaged data file lies while its game is prepared again: beside the new one, until that is whole.</summary>
        public static string Aside(string file) => file.Substring(0, file.Length - PackFile.Extension.Length) + ".damaged";

        static readonly HashSet<string> Devices = new HashSet<string>(new[] { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$" }
            .Concat("123456789¹²³".SelectMany(n => new[] { "COM" + n, "LPT" + n })), StringComparer.OrdinalIgnoreCase);

        /// <summary>A title as a file name every system takes.</summary>
        public static string FileName(string title)
        {
            var name = new string(title.Select(c => c < ' ' || "<>:\"/\\|?*".IndexOf(c) >= 0 ? '-' : c).ToArray()).Trim(' ', '.');
            if (name.Length == 0) return "Unnamed";
            // (names of devices on Windows, also with an ending: "CON", "con.lustre")
            int dot = name.IndexOf('.');
            string stem = dot < 0 ? name : name.Substring(0, dot);
            return Devices.Contains(stem.TrimEnd(' ')) ? stem + "-" + name.Substring(stem.Length) : name;
        }

        /// <summary>The name an import takes among the data files or in mods/: never one that stands for a newer file of another title (InPlace: "Brilliant
        /// Diamond.next" is installed as "Brilliant Diamond"). Not for save folders: those keep the names they have.</summary>
        public static string PlaceName(string title)
        {
            string name = FileName(title);
            int dot = InPlace.Waits(name) ? name.LastIndexOf(".next", StringComparison.OrdinalIgnoreCase) : -1;
            return dot < 0 ? name : name.Substring(0, dot) + "-" + name.Substring(dot + 1);
        }

        /// <summary>The fact with a mod's id, or that of the game a music file is from.</summary>
        public const string ModId = "id";

        /// <summary>The data file of an installed mod, by its id and title. A mod with a name that Lustre's own files have gets another one.</summary>
        public static string ModFile(string id, string title)
        {
            if (id == NationalId) return DataFile(National);
            title = PlaceName(title);
            bool ours = title.EndsWith(" update", StringComparison.OrdinalIgnoreCase);
            foreach (string own in new[] { National, "Brilliant Diamond", "Shining Pearl" }) ours |= title.Equals(own, StringComparison.OrdinalIgnoreCase);
            return DataFile(ours ? title + " (mod)" : title);
        }

        /// <summary>A working folder of this name (made when missing).</summary>
        public static string Work(string name) => Directory.CreateDirectory(Path.Combine(Cache, name)).FullName;

        /// <summary>The finished data files of one kind (null: any), by name.</summary>
        public static List<string> Files(string kind = null, bool unfinished = false)
        {
            var found = new List<string>();
            if (Data == null || !Directory.Exists(Data)) return found;
            foreach (var f in InPlace.Installed(Directory.GetFileSystemEntries(Data, "*" + PackFile.Extension).OrderBy(f => f, StringComparer.OrdinalIgnoreCase)))
            {
                if (Directory.Exists(f)) { if (kind == null || Fact(f, Kind) == kind) found.Add(f); continue; }     // (an unpacked one, for development)
                try
                {
                    var p = PackFiles.Mount(f);
                    if (p != null && (kind == null || p.Fact(Kind) == kind) && (unfinished || p.Fact(Ready) != null)) found.Add(f);
                }
                catch (Exception x) when (x is IOException || x is InvalidDataException || x is UnauthorizedAccessException) { Problem?.Invoke(f, x.Message); }
            }
            return found;
        }

        /// <summary>An imported mod's folder or data file (a downloaded one lying in mods/ is not).</summary>
        public static bool IsMod(string place) => PackFiles.Exists(Path.Combine(place, "Lustre", "mod.json"));

        /// <summary>Every installed mod: data files, then the folders in mods/.</summary>
        public static List<string> ModRoots()
        {
            var all = Files(KindMod);
            all.AddRange(ModFolders().Where(IsMod));
            return all;
        }

        /// <summary>The folders in mods/, of a mod imported again the newer one.</summary>
        public static List<string> ModFolders() => Mods == null || !Directory.Exists(Mods) ? new List<string>()
            : InPlace.Installed(Directory.GetDirectories(Mods).OrderBy(x => x, StringComparer.Ordinal));

        /// <summary>Told of a data file that cannot be opened, and why.</summary>
        public static Action<string, string> Problem;

        /// <summary>A fact of a data file, null when it has none (an unpacked one: the first line of its facts/name).</summary>
        public static string Fact(string file, string name)
        {
            if (Directory.Exists(file))
            {
                string f = Path.Combine(file, "facts", name);
                return File.Exists(f) ? File.ReadAllText(f).TrimEnd('\n') : null;
            }
            try { return PackFiles.Mount(file)?.Fact(name); }
            catch (Exception x) when (x is IOException || x is InvalidDataException || x is UnauthorizedAccessException) { return null; }
        }
    }
}
