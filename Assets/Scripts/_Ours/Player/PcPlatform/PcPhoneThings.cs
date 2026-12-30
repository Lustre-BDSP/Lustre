#if !SWITCH
// PC platform layer: what "Prepare for a phone" can make: the game, the other edition, every mod, the National Dex and the music of other games, as they are
// installed on this computer. A thing is made from what it was imported from; that is known since then (settings.ini), and only asked for when it is gone.
// What was made for a phone is noted beside its files (.locks/for a phone.tsv), so that the list can say what is new since.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PcConvert;

namespace PcPlatform
{
    public sealed class PcPhoneThing
    {
        public enum Sort { Game, Edition, Mod, Dex, Music }
        public enum State { New, Changed, Made }

        public Sort What;
        public string Id = "", Title, Base = "", Needs = "", Stamp, Place;       // Place: its file for the phone (whether it is there or not)
        public string[] Sources = Array.Empty<string>();
        public long Order, Size;
        public bool Measured;                               // Size is the file's own; else about what it will be
        public bool On = true;                              // (a mod that is off here)
        public State Now;
        public bool Ticked, Forced;                         // chosen; needed by one that is
        public bool Asks;                                   // what it is made from is not known, or not there any more

        public string Key => What switch { Sort.Game => "game", Sort.Edition => "edition", Sort.Mod => "mod " + Id, Sort.Dex => "dex", _ => "music " + Id };
        public bool Wanted => Ticked || Forced;
    }

    public static class PcPhoneThings
    {
        static string PhonePart(string name) => name + PackFile.Extension;

        /// <summary>A file of this name in a folder of prepared files, under the name it has just now, or null.</summary>
        internal static string There(string place)
        {
            string folder = Path.GetDirectoryName(place);
            if (!Directory.Exists(folder)) return null;
            return InPlace.Installed(Directory.GetFiles(folder, "*" + PackFile.Extension).Where(f => InPlace.Same(f, place))).FirstOrDefault();
        }

        // what a version of Lustre does differently for a game's file and a mod's
        static string MakerFor(string phone) => phone + "|" + UnityEngine.Application.version + "|" + PcData.Format + "|" + ShaderRewriters.Identity;

        /// <summary>Everything that is installed here. dex: the National Dex's source games as chosen on its page (empty slots null), or null for the saved ones.</summary>
        public static List<PcPhoneThing> Read(string phone, string folder, string[] dex)
        {
            string Maker = MakerFor(phone);
            var all = new List<PcPhoneThing>();
            var made = Made(folder);
            string At(string name) => Path.Combine(folder, PhonePart(DataPlaces.FileName(name)));
            bool pearl = string.Equals(Path.GetFileNameWithoutExtension(PcData.Root), PcData.ShiningPearl, StringComparison.OrdinalIgnoreCase);
            void Game(PcPhoneThing.Sort sort, bool sp)
            {
                string title = sp ? PcData.ShiningPearl : PcData.BrilliantDiamond, dump = PcForPhone.DumpOf(sp);
                string here = sort == PcPhoneThing.Sort.Edition ? PcEdition.MovieHome(sp ? "pea" : "dia") : null;
                all.Add(new PcPhoneThing
                {
                    What = sort, Title = title, Id = sp ? "pearl" : "diamond", Place = At(title), Stamp = sort == PcPhoneThing.Sort.Game ? Maker : phone + "|1",
                    Size = sort == PcPhoneThing.Sort.Game ? 5_600_000_000 : LengthOf(here), Sources = dump == null ? Array.Empty<string>() : new[] { dump }, Asks = dump == null,
                });
            }
            Game(PcPhoneThing.Sort.Game, pearl);
            if (pearl ? PcEdition.HasDiamondMovies : PcEdition.HasPearl) Game(PcPhoneThing.Sort.Edition, !pearl);

            // a mod after the one it goes on: game mods, the ones that are games of their own on them, the others in their order
            var mods = PcMods.Installed.OrderBy(m => m.Code != null ? 0 : m.Overhaul ? 1 : 2).ThenBy(m => m.Order);
            foreach (var m in mods)
            {
                if (m.Id is DataPlaces.NationalId or "lustre-mega") continue;
                string source = PcMods.SourceOf(m.Id);
                if (source != null && !File.Exists(source) && !Directory.Exists(source)) source = null;
                all.Add(new PcPhoneThing
                {
                    What = PcPhoneThing.Sort.Mod, Id = m.Id, Title = m.Label, Base = m.Code != null ? "" : m.Base, Needs = m.Needs ?? "", Order = m.Order, On = PcMods.IsOn(m),
                    Place = Path.Combine(folder, Path.GetFileName(DataPlaces.ModFile(m.Id, m.Title))), Stamp = m.Imported.ToString(CultureInfo.InvariantCulture) + "|" + m.Order.ToString(CultureInfo.InvariantCulture) + "|" + m.Base + "|" + Maker,
                    Size = LengthOf(m.Dir) / 100 * 92, Sources = source == null ? Array.Empty<string>() : new[] { source }, Asks = source == null,
                });
            }
            if (PcMods.Installed.Find(m => m.Id == DataPlaces.NationalId) is PcMods.Mod nat)
            {
                var from = dex != null && dex.Skip(1).Any(p => !string.IsNullOrEmpty(p)) ? dex : PcNatDexJob.SavedMatching();
                bool any = from.Skip(1).Any(p => !string.IsNullOrEmpty(p));
                all.Add(new PcPhoneThing
                {
                    What = PcPhoneThing.Sort.Dex, Id = nat.Id, Title = DataPlaces.National, Base = LumiOriginals.Id, Order = nat.Order, On = PcMods.IsOn(nat), Place = At(DataPlaces.National),
                    Stamp = nat.Imported.ToString(CultureInfo.InvariantCulture) + "|" + nat.Order.ToString(CultureInfo.InvariantCulture) + "|" + NatDexImport.OutputVersion + "|" + Maker, Size = LengthOf(nat.Dir),
                    Sources = any ? from.Select(p => p ?? "").ToArray() : Array.Empty<string>(), Asks = !any,
                });
            }
            foreach (string id in PcMusicFile.Installed(PcMusicFile.Games))
                all.Add(new PcPhoneThing
                {
                    What = PcPhoneThing.Sort.Music, Id = id, Title = PcMusicFile.Title(id), Place = At(PcMusicFile.Title(id)), Stamp = PcMusicFile.Stamp(PcMusicFile.Games, id),
                    Size = PcMusicFile.Size(PcMusicFile.Games, id), Sources = new[] { PcMusicFile.Games },
                });
            foreach (var t in all)
            {
                t.Now = !made.TryGetValue(t.Key, out string stamp) ? PcPhoneThing.State.New : stamp == t.Stamp ? PcPhoneThing.State.Made : PcPhoneThing.State.Changed;
                if (t.Now == PcPhoneThing.State.Made && There(t.Place) is string file) { t.Size = new FileInfo(file).Length; t.Measured = true; }
                t.Ticked = t.Now != PcPhoneThing.State.Made && t.On && !t.Asks;
            }
            Settle(all);
            return all;
        }

        static long LengthOf(string place)
        {
            if (place == null) return 0;
            if (File.Exists(place)) return new FileInfo(place).Length;
            return Directory.Exists(place) ? new DirectoryInfo(place).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
        }

        /// <summary>What has to be made along with the ticked ones: a mod is converted over its game's files for the phone, so those have to be in the folder.</summary>
        public static void Settle(List<PcPhoneThing> all)
        {
            foreach (var t in all) t.Forced = false;
            for (bool more = true; more;)
            {
                more = false;
                void Need(PcPhoneThing t)
                {
                    if (t == null || t.Wanted || t.Now != PcPhoneThing.State.New && There(t.Place) != null && (t.What != PcPhoneThing.Sort.Game || t.Now == PcPhoneThing.State.Made)) return;
                    t.Forced = more = true;
                }
                foreach (var t in all.ToArray())
                {
                    if (!t.Wanted || t.What is PcPhoneThing.Sort.Game or PcPhoneThing.Sort.Music) continue;
                    Need(all.Find(x => x.What == PcPhoneThing.Sort.Game));
                    foreach (string on in new[] { t.Base, t.Needs })
                        if (on.Length > 0) Need(all.Find(x => x.What == PcPhoneThing.Sort.Mod && x.Id == on));
                }
            }
        }

        // ---- the run's list: a line for each thing

        internal static string Line(PcPhoneThing t) =>
            string.Join("\t", new[] { t.What.ToString(), t.Id, t.Title, t.Base, t.Order.ToString(CultureInfo.InvariantCulture), t.Stamp, t.Size.ToString(CultureInfo.InvariantCulture), t.Place }.Concat(t.Sources).Select(Plain));

        static string Plain(string s) => s.IndexOfAny(new[] { '\t', '\n', '\r' }) < 0 ? s : throw new IOException("A folder's name cannot be used: " + s);

        internal static List<PcPhoneThing> Parse(string file)
        {
            var all = new List<PcPhoneThing>();
            foreach (string line in File.ReadAllLines(file))
            {
                var c = line.Split('\t');
                if (c.Length < 8 || !Enum.TryParse(c[0], out PcPhoneThing.Sort sort)) continue;
                all.Add(new PcPhoneThing
                {
                    What = sort, Id = c[1], Title = c[2], Base = c[3], Order = long.Parse(c[4], CultureInfo.InvariantCulture), Stamp = c[5], Size = long.Parse(c[6], CultureInfo.InvariantCulture),
                    Place = c[7], Sources = c.Skip(8).ToArray(), Ticked = true,
                });
            }
            return all;
        }

        // ---- what was made

        static string Record(string folder) => Path.Combine(folder, ".locks", "for a phone.tsv");

        static Dictionary<string, string> Made(string folder)
        {
            var made = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                if (File.Exists(Record(folder)))
                    foreach (string line in File.ReadAllLines(Record(folder)))
                        if (line.Split('\t') is { Length: 2 } c) made[c[0]] = c[1];
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { UnityEngine.Debug.LogWarning("[PcForPhone] " + e.Message); }
            return made;
        }

        internal static void Note(string folder, PcPhoneThing t)
        {
            var made = Made(folder);
            made[t.Key] = t.Stamp;
            string file = Record(folder);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file + ".new", made.Select(m => m.Key + "\t" + m.Value));
            File.Move(file + ".new", file, true);
        }
    }
}
#endif
