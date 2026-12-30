#if !SWITCH
// PC platform layer: a National Dex import that was stopped or ended before it was done. Its data file stays among the working files with every step that was
// finished (PcConvert.ImportSteps); an import of the same games with the same Lustre goes on from there. Any other import throws it away. The installed National Dex is
// untouched until a new one is whole. NOT shipped code.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PcConvert;

namespace PcPlatform
{
    public sealed class PcNatDexKept
    {
        /// <summary>What an import builds, straight as the data file that becomes data/National Dex.lustre (its name makes the id).</summary>
        internal const string Output = "Lustre National Dex" + PackFile.Extension;
        const string Folder = "national dex import", Games = "games.txt", MadeFrom = "from=";

        /// <summary>How large it is by now.</summary>
        public long Bytes;
        /// <summary>The games' places, by slot, where they still are; null where one has to be chosen again (or none belongs to it).</summary>
        public readonly string[] Paths = new string[PcNatDexJob.Titles.Length];
        /// <summary>The games it is made from.</summary>
        public readonly List<int> Slots = new List<int>();
        /// <summary>Every game is where it was: it can go on at once.</summary>
        public bool Ready => Slots.All(s => Paths[s] != null);

        // ---- what it is made from

        /// <summary>The games, the choice and the Lustre an import is made from, without a path. (The main thread asks: Unity's own names are in it.)</summary>
        internal static string Of(string[] paths, ISet<int> species)
        {
            PcPrepare.Target(out int platform, out bool astc, out _, out _, out bool bc);
            var s = new StringBuilder();
            s.Append(NatDexImport.OutputVersion).Append('|').Append(UnityEngine.Application.version).Append('|').Append(UnityEngine.Application.buildGUID).Append('|').Append(PcData.Format)
                .Append('|').Append(ShaderRewriters.Identity).Append('|').Append(platform).Append(astc ? "a" : "").Append(bc ? "b" : "");
            var lumi = PcMods.Installed.Find(m => m.Id == LumiOriginals.Id);
            s.Append("|0:").Append(lumi != null ? lumi.Version + " " + lumi.Imported.ToString(CultureInfo.InvariantCulture) : Game(0, paths[0]));
            for (int i = 1; i < paths.Length; i++) if (!string.IsNullOrEmpty(paths[i])) s.Append('|').Append(i).Append(':').Append(Game(i, paths[i]));
            if (species != null && species.Count > 0) s.Append("|only ").Append(string.Join(",", species.OrderBy(n => n)));
            if (PcArgs.Get("--natdex-home-blueprints") != null) s.Append("|blueprints");
            return s.ToString();
        }

        // the folders an import reads, of any of the games (the texts by one language: each has as many files)
        static readonly string[] Read = { "exefs", "romfs/arc", "romfs/bin/archive/pokemon", "romfs/bin/archive/field/resident", "romfs/bin/archive/battle", "romfs/bin/pml", "romfs/bin/pokemon/table",
            "romfs/bin/appli/icon_item", "romfs/bin/battle/waza", "romfs/bin/effect/battle", "romfs/bin/sound/NX64/wwise/bank", "romfs/audio/wwise/bin/Switch", "romfs/bin/message/English",
            "romfs/Data/StreamingAssets/AssetAssistant/Pml", "romfs/Data/StreamingAssets/AssetAssistant/Message", "a/0/0", "a/0/1", "a/0/3", "a/0/6", "a/0/8", "a/0/9" };

        // (its number, and how much of it there is: another update of the game, or a copy that lacks some)
        static string Game(int slot, string path)
        {
            string usable = PcNatDexSources.Usable(slot, path);
            if (usable == null) return "-";
            string id = PcNatDexSources.Identity(slot, usable);
            if (File.Exists(usable)) return id;
            long files = 0, bytes = 0;
            foreach (string part in Read)
            {
                var dir = new DirectoryInfo(Path.Combine(usable, part));
                if (dir.Exists) foreach (var f in dir.EnumerateFiles("*", SearchOption.AllDirectories)) { files++; bytes += f.Length; }
            }
            return id + " " + files + " " + bytes;
        }

        /// <summary>Why the last ended import that was found cannot go on (it is thrown away), in the menus' words (PcSaid); null: there was none, or other games were chosen.</summary>
        public static string Dropped { get; private set; }

        // (had, now: what an import is made from, Of)
        internal static string Why(string had, string now)
        {
            var (a, b) = (Parts(had), Parts(now));
            if (a[-1] != b[-1]) return "The import of the National Dex that was stopped cannot go on, because Lustre is another version now. It begins anew.";
            foreach (var (slot, game) in a)
                if (slot >= 0 && b.TryGetValue(slot, out string other) && other != game && other != "-")
                    return PcSaid.Of("The import of the National Dex that was stopped cannot go on, because the files of {0} are others now. It begins anew.", PcNatDexJob.Titles[slot]);
            return null;
        }

        // the games by slot; -1: the Lustre
        static SortedDictionary<int, string> Parts(string from)
        {
            var parts = new SortedDictionary<int, string> { [-1] = "" };
            foreach (string part in from.Split('|'))
                if (part.IndexOf(':') is int at && at > 0 && int.TryParse(part.Substring(0, at), NumberStyles.None, CultureInfo.InvariantCulture, out int slot)) parts[slot] = part.Substring(at + 1);
                else if (!parts.ContainsKey(0)) parts[-1] += part + "|";
            return parts;
        }

        static void Drop(string folder, string had, string now)
        {
            Dropped = Why(had, now);
            UnityEngine.Debug.Log("[National Dex] " + (Dropped != null ? Dropped : "an import of other games that was stopped is thrown away"));
            Throw(folder);
        }

        // ---- the folder of an import

        /// <summary>The working folder for an import made from this: the one of an ended import that was, or a new one. All others go, but those another window works in.</summary>
        internal static string Take(string from)
        {
            Dropped = null;
            string all = DataPlaces.Work(Folder), kept = null;
            foreach (string old in Directory.GetDirectories(all))
            {
                if (InUse(old)) continue;
                string had = From(old);
                if (kept == null && had == from) kept = old;
                else if (had != null) Drop(old, had, from);
                else Throw(old);
            }
            return kept ?? Path.Combine(all, Guid.NewGuid().ToString("N"));
        }

        // (another window's import holds its data file's lock; one that has not come so far is minutes old)
        static bool InUse(string folder)
        {
            string file = Path.Combine(folder, Output), held = file + ".lock";
            try
            {
                if (File.Exists(held)) { using (new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false; }
                return !File.Exists(file) && Directory.GetLastWriteTimeUtc(folder) > DateTime.UtcNow.AddHours(-1);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
        }

        static string From(string folder)
        {
            string file = Path.Combine(folder, Output);
            if (!File.Exists(file)) return null;
            try
            {
                // (installing takes the fact out of the file just before the file takes its place: from there on the note beside it tells)
                using (var p = PackFile.Read(file)) if (p.Fact(ImportSteps.From) is string from) return from;
                string note = Path.Combine(folder, Games);
                return ModImport.Made(file, out _, out _) && File.Exists(note) ? File.ReadLines(note).FirstOrDefault(l => l.StartsWith(MadeFrom, StringComparison.Ordinal))?.Substring(MadeFrom.Length) : null;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
        }

        internal static void Throw(string folder)
        {
            try { PackFiles.Close(Path.Combine(folder, Output)); if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { UnityEngine.Debug.LogWarning("[National Dex] " + e.Message); }
        }

        /// <summary>Notes what it is made from and the games' places beside it, so that they need not be chosen again (not when the player does not want them remembered).</summary>
        internal static void Note(string folder, string[] paths, string from)
        {
            var lines = new List<string> { MadeFrom + from };
            for (int i = 1; i < paths.Length; i++)
                if (!string.IsNullOrEmpty(paths[i])) lines.Add(i + "=" + (PcNatDexJob.RememberOn ? PcNatDexSources.Encode("-", Path.GetFullPath(paths[i])) : null));
            File.WriteAllLines(Path.Combine(folder, Games), lines);
        }

        /// <summary>What the import tells at its end, when it is whole and only has to be installed; else null.</summary>
        internal static string Whole(string output)
        {
            if (!File.Exists(output)) return null;
            try { using var p = PackFile.Read(output); return p.Fact(ImportSteps.Whole) ?? (ModImport.Made(output, out _, out _) ? "" : null); }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
        }

        /// <summary>The import ends here without being installed. True: what is finished stays, to go on from (nothing was finished: it goes).
        /// A disk that is full, or a file that cannot be opened just now, says nothing about the import: it stays.</summary>
        internal static bool Keep(string folder)
        {
            string file = Path.Combine(folder, Output);
            try
            {
                PackFiles.Close(file);
                if (ModImport.Made(file, out _, out _)) return From(folder) != null;
                if (File.Exists(file))
                    using (var p = PackFile.Write(file))                    // (takes over what was put after the last Commit)
                        if (p.Fact(ImportSteps.From) != null && ImportSteps.Any(p)) return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                UnityEngine.Debug.LogWarning("[National Dex] " + e.Message);
                if (From(folder) != null) return true;
            }
            catch (InvalidDataException e) { UnityEngine.Debug.LogWarning("[National Dex] " + e.Message); }
            Throw(folder);
            return false;
        }

        // ---- for the pages

        /// <summary>The import that can go on, or null.</summary>
        public static PcNatDexKept Here()
        {
            Dropped = null;
            if (DataPlaces.Cache == null || !Directory.Exists(Path.Combine(DataPlaces.Cache, Folder))) return null;
            foreach (string folder in Directory.GetDirectories(DataPlaces.Work(Folder)))
            {
                if (InUse(folder) || From(folder) is not string from || !Keep(folder)) continue;
                var kept = new PcNatDexKept { Bytes = new FileInfo(Path.Combine(folder, Output)).Length };
                foreach (string part in from.Split('|'))
                    if (part.IndexOf(':') is int at && at > 0 && int.TryParse(part.Substring(0, at), NumberStyles.None, CultureInfo.InvariantCulture, out int slot) && slot > 0 && slot < kept.Paths.Length) kept.Slots.Add(slot);
                try
                {
                    foreach (string line in File.ReadAllLines(Path.Combine(folder, Games)))
                        if (line.IndexOf('=') is int at && at > 0 && int.TryParse(line.Substring(0, at), out int slot) && slot > 0 && slot < kept.Paths.Length &&
                            PcNatDexSources.Decode(line.Substring(at + 1), out _, out string path)) kept.Paths[slot] = PcNatDexSources.Usable(slot, path);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                // (another Lustre, another Luminescent or another copy of a game: it could not go on. A game that has to be chosen again is looked at then.)
                var paths = (string[])kept.Paths.Clone();
                paths[0] = PcNatDexJob.Luminescent();
                string now = Of(paths, PcNatDexJob.Few);
                if (kept.Ready ? now != from : Why(from, now) != null) { Drop(folder, from, now); continue; }
                return kept;
            }
            return null;
        }

        /// <summary>Throws away what can go on.</summary>
        public static void Forget()
        {
            foreach (string folder in Directory.GetDirectories(DataPlaces.Work(Folder))) if (!InUse(folder)) Throw(folder);
        }
    }
}
#endif
