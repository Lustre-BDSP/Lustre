// Lustre: the small file beside a prepared game ("Brilliant Diamond update.lustre"). Owned code. docs/DATA_FILES.md, "The small file".
//
// What changes from version to version (the game's code, the shaders, bundles the converter makes differently) is a hundredth of a prepared
// game. Where the game is prepared on another computer (Macs and phones), a new version of Lustre comes with a small file that holds just that;
// the big one stays as it is and is never written to. PackFiles lays the small one over the big one when it opens it: its entries and facts win.
// The two have to belong together: "base" is a checksum over everything the big file has besides what the small one brings or leaves out.
// Make writes it from a whole file that was just prepared for such a device (--prepare --for); tools/data_files.py (split) does the same.
// Mods made for a phone (the National Dex above all) get one too, when most of what the phone has stays as it is; it has nothing that is always in it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace PcConvert
{
    public static class PackUpdate
    {
        /// <summary>The kind of a small file, and its own facts: the checksum, and the paths the game no longer has (one per line).</summary>
        public const string Kind = "update", Base = "base", Without = "without";
        /// <summary>The kind of the big file it belongs to (none: a game).</summary>
        public const string For = "for";

        /// <summary>A fact that is about the small file itself, not about the game.</summary>
        internal static bool Own(string fact) => fact is DataPlaces.Kind or Base or Without or For or Made;
        const string Ending = " update";

        /// <summary>What the small file of a game file is called (whether it is there or not).</summary>
        public static string Place(string game)
        {
            string place = InPlace.Place(game, out _);
            return place.Substring(0, place.Length - PackFile.Extension.Length) + Ending + PackFile.Extension;
        }

        /// <summary>The small file beside a game file, or null.</summary>
        public static string Of(string game)
        {
            string place = Place(game), folder = Path.GetDirectoryName(place);
            if (!Directory.Exists(folder)) return null;
            return InPlace.Installed(Directory.GetFiles(folder, "*" + PackFile.Extension).Where(f => InPlace.Same(f, place))).FirstOrDefault();
        }

        /// <summary>The small file's checksum over what the big one has to have.</summary>
        internal static string BaseOf(PackFile game, PackFile update)
        {
            var without = Gone(update);
            var b = new StringBuilder();
            foreach (var e in game.Entries.Where(e => !update.TryGet(e.Path, out _) && !without.Contains(e.Path)).OrderBy(e => e.Path, StringComparer.Ordinal))
                b.Append(e.Path).Append('\t').Append(e.Length).Append('\t').Append(Convert.ToHexString(e.Hash)).Append('\n');
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(b.ToString())));
        }

        internal static HashSet<string> Gone(PackFile update) =>
            new HashSet<string>((update.Fact(Without) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);

        /// <summary>How a small file and a big one stand to each other.</summary>
        public enum Match { Fits, Older, Strange }

        /// <summary>Strange: they do not belong together. Older: the big one was made later and has everything itself.</summary>
        internal static Match Matches(PackFile game, PackFile update)
        {
            if (update.Fact(DataPlaces.Kind) != Kind || update.Fact(DataPlaces.Ready) == null || !HasOne(game) || (update.Fact(For) ?? DataPlaces.KindGame) != game.Fact(DataPlaces.Kind) ||
                game.Fact(DataPlaces.ModId) != update.Fact(DataPlaces.ModId)) return Match.Strange;
            if (update.Entries.Any(e => WwiseTable.IsSound(e.Path))) return Match.Strange;             // (Wwise reads the big file itself)
            if (string.CompareOrdinal(update.Fact(Made) ?? "", game.Fact(Made) ?? "") < 0) return Match.Older;
            return update.Fact(Base) == BaseOf(game, update) ? Match.Fits : Match.Strange;
        }

        static bool HasOne(PackFile big) => big.Fact(DataPlaces.Kind) is DataPlaces.KindGame or DataPlaces.KindMod;

        /// <summary>The fact with the time a file was finished.</summary>
        public const string Made = "converted";

        /// <summary>The same for two files on the disk.</summary>
        public static Match Matches(string game, string update)
        {
            using var a = PackFile.Read(game);
            using var b = PackFile.Read(update);
            return Matches(a, b);
        }

        /// <summary>A preparation runs: it goes by the big file alone, which it brings up to date (the small one is the older of the two then).</summary>
        public static bool Off;

        // lays the small file beside a game file just opened over it, when there is one that fits
        internal static void Lay(PackFile game)
        {
            if (Off || !HasOne(game)) return;
            string file = Of(game.FilePath);
            if (file == null) return;
            PackFile update = null;
            try
            {
                update = PackFile.Read(file);
                var match = Matches(game, update);
                if (match == Match.Fits) { game.Lay(update); update = null; }
                else DataPlaces.Problem?.Invoke(file, Path.GetFileName(file) + (match == Match.Older ? " is older than " + Path.GetFileName(game.FilePath) + " and not used" : " does not belong to " + Path.GetFileName(game.FilePath) + " and is not used"));
            }
            catch (Exception x) when (x is IOException || x is InvalidDataException || x is UnauthorizedAccessException) { DataPlaces.Problem?.Invoke(file, x.Message); }
            finally { update?.Dispose(); }
        }

        // ------------------------------------------------------------------ making

        /// <summary>Writes down what a finished game file holds, before it is brought up to date for a device that has it as it is now. Nothing
        /// when that is known already (the device got a small file since and still has the big one from then), or when there is no such file.</summary>
        public static void Remember(string game, string record)
        {
            if (File.Exists(record) || !File.Exists(game) || PackFile.Damage(game) != null) return;
            using var whole = PackFile.Read(game);
            if (HasOne(whole) && whole.Fact(DataPlaces.Ready) != null) Write(whole, record);
        }

        static void Write(PackFile whole, string record)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(record));
            File.WriteAllLines(record + ".new", whole.Entries.Select(e => Convert.ToHexString(e.Hash) + "\t" + e.Length + "\t" + e.Path));
            File.Move(record + ".new", record, true);
        }

        /// <summary>The small file beside a finished game file. True: it is all that a device needs which has the big file written down in
        /// `record`, with or without an earlier small one. False: that device needs the new big file too (there was none before, or too much is
        /// different, or a sound is, which Wwise reads from the big file), and from now on `record` is this one. A mod gets no small file then.</summary>
        public static bool Make(string game, string record)
        {
            using var whole = PackFile.Read(game);
            if (!HasOne(whole) || whole.Fact(DataPlaces.Ready) == null) throw new InvalidDataException(Path.GetFileName(game) + " is not finished.");
            var here = whole.Entries.ToDictionary(e => e.Path, StringComparer.OrdinalIgnoreCase);
            var bundles = new HashSet<string>((whole.Fact("shader bundles") ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).SelectMany(b => new[] { b, "AssetAssistant/" + b }),
                                              StringComparer.OrdinalIgnoreCase);
            // what changes with every version, so that it is always in there
            bool mod = whole.Fact(DataPlaces.Kind) == DataPlaces.KindMod;
            var always = here.Keys.Where(p => !mod).Where(p => p.StartsWith("code/", StringComparison.OrdinalIgnoreCase) || p.Equals("Lustre/resources.bundle", StringComparison.OrdinalIgnoreCase) || bundles.Contains(p)).ToList();
            var take = new HashSet<string>(always, StringComparer.OrdinalIgnoreCase);
            var without = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Differs(string path) { if (here.ContainsKey(path)) take.Add(path); else without.Add(path); }
            bool enough = File.Exists(record);
            if (enough)
            {
                var had = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in File.ReadLines(record).Select(l => l.Split('\t', 3)).Where(l => l.Length == 3))
                {
                    had.Add(line[2]);
                    if (!here.TryGetValue(line[2], out var e) || Convert.ToHexString(e.Hash) != line[0] || e.Length.ToString() != line[1]) Differs(line[2]);
                }
                foreach (var path in here.Keys.Where(p => !had.Contains(p))) take.Add(path);
                if (Of(game) is string before && PackFile.Damage(before) == null)                         // (what has changed once stays in it)
                    using (var last = PackFile.Read(before))
                        if (last.Fact(DataPlaces.Kind) == Kind) foreach (var path in last.Entries.Select(e => e.Path).Concat(Gone(last))) Differs(path);
                enough = !take.Any(WwiseTable.IsSound) && !without.Any(WwiseTable.IsSound) && take.Sum(p => here[p].Length) < Math.Max(64L << 20, here.Values.Sum(e => e.Length) / 4);
                if (!enough) { take = new HashSet<string>(always, StringComparer.OrdinalIgnoreCase); without.Clear(); }
            }
            if (mod && !enough)
            {
                if (Of(game) is string old) InPlace.Delete(old);
                Write(whole, record);
                return false;
            }
            string place = Place(game), coming = place + ".coming";
            if (File.Exists(coming)) File.Delete(coming);                                               // (a stopped run's)
            using (var small = PackFile.Write(coming))
            {
                foreach (var path in take.OrderBy(p => p, StringComparer.Ordinal))
                {
                    var e = here[path];
                    small.Put(e.Path, whole.Bytes(e));
                    if (small.TryGet(e.Path, out var put)) put.Time = e.Time;
                }
                foreach (var fact in whole.Facts.Where(f => f.Key != "sound room")) small.SetFact(fact.Key, fact.Value);
                small.SetFact(DataPlaces.Kind, Kind);
                if (mod) small.SetFact(For, DataPlaces.KindMod);
                small.SetFact(Without, string.Join("\n", without.OrderBy(p => p, StringComparer.Ordinal)));
                small.SetFact(Base, BaseOf(whole, small));
                small.Commit();
            }
            InPlace.Put(coming, place);
            if (!enough) Write(whole, record);
            return enough;
        }
    }
}
