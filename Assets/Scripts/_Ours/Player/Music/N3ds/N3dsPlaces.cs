// Finds out in the player's copy where a 3DS game plays which music: the table of its places says the music of each, its texts what the places and the kinds of
// trainers are called. Owned code.
//
// X, Y and the Hoenn games number the music of places on their own; the list from those numbers to sounds stands in the program. A copy without its program
// (a folder with only the game's files) therefore gives no places there, and the titles are the general ones.
using System;
using System.Collections.Generic;
using System.IO;

namespace PcMusic
{
    internal sealed class N3dsPlaces
    {
        /// <summary>By the file's name: the places it plays in (by day or always, and at night only), the most frequent kinds of trainers it announces.</summary>
        public readonly Dictionary<string, List<string>> Places = new Dictionary<string, List<string>>(StringComparer.Ordinal), Nights = new Dictionary<string, List<string>>(StringComparer.Ordinal),
            Trainers = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        /// <summary>Titles that the copy itself has.</summary>
        public readonly Dictionary<string, string> Titles = new Dictionary<string, string>();

        const string FirstPlace = "Mystery Zone";
        readonly N3dsRom rom;
        readonly N3dsSoundList sounds;
        readonly Func<string, string> nameOf;

        /// <param name="nameOf">A track's name by the stream's file name.</param>
        public N3dsPlaces(N3dsRom rom, string game, N3dsSoundList sounds, Func<string, string> nameOf)
        {
            this.rom = rom;
            this.sounds = sounds;
            this.nameOf = nameOf;
            switch (game)
            {
                case "xy": Older("a/0/7/4", "a/0/1/2", 1, "a/0/3/9", "a/0/3/8", 20, false); break;
                case "oras": Older("a/0/7/3", "a/0/1/3", 2, "a/0/3/7", "a/0/3/6", 21, true); break;
                case "psmd": Titles = N3dsJukebox.Titles(rom, nameOf); break;
                default: Newer("a/0/3/2", "a/0/7/7"); break;
            }
        }

        static List<string> PlaceNames(N3dsArchive texts)
        {
            for (int i = 0; i < texts.Count; i++)
            {
                var lines = texts.Lines(i);
                if (lines.Count > 100 && lines[2] == FirstPlace) return lines;
            }
            throw new InvalidDataException("the names of the places were not found");
        }

        void Older(string texts, string maps, int fromEnd, string classes, string trainers, int classNames, bool wideClass)
        {
            var words = new N3dsArchive(rom, texts);
            var names = PlaceNames(words);
            var music = MusicNumbers(rom.Program() ?? throw new InvalidDataException("the copy has no program"));
            var archive = new N3dsArchive(rom, maps);
            var zones = archive.Get(archive.Count - fromEnd);
            const int Zone = 56;
            for (int i = 0; i + Zone <= zones.Length; i += Zone)
            {
                int m = U16(zones, i + 8), place = U16(zones, i + 0x1C) & 0x1FF;
                if (m < music.Length && place < names.Count) Add(Places, music[m], names[place]);
            }

            // kinds of trainers: which tune they come with, and how many trainers are of that kind
            var kinds = new N3dsArchive(rom, classes);
            var all = new N3dsArchive(rom, trainers);
            var called = words.Lines(classNames);
            var tune = new int[kinds.Count];
            var count = new int[kinds.Count];
            for (int i = 0; i < kinds.Count; i++) { var k = kinds.Get(i, true); tune[i] = k.Length >= 14 ? U16(k, 12) : -1; }
            for (int i = 0; i < all.Count; i++)
            {
                var t = all.Get(i, true);
                int c = t.Length < 4 ? -1 : wideClass ? U16(t, 2) : t[1];
                if (c >= 0 && c < count.Length) count[c]++;
            }
            var order = new List<int>();
            for (int i = 0; i < count.Length; i++) if (count[i] > 0 && tune[i] >= 0 && tune[i] < music.Length && i < called.Count) order.Add(i);
            order.Sort((a, b) => count[a] != count[b] ? count[b] - count[a] : a - b);
            foreach (int c in order) Add(Trainers, music[tune[c]], called[c]);
        }

        // The longest run of numbers of streams in the program is the list by the places' numbers.
        int[] MusicNumbers(byte[] program)
        {
            int best = 0, bestAt = 0, run = 0;
            for (int i = 0; i + 4 <= program.Length; i += 4)
            {
                int sound = program[i + 3] == 1 && program[i + 2] == 0 ? U16(program, i) : int.MaxValue;
                if (sound < sounds.Sounds.Length && sounds.Sounds[sound].File != null) { if (++run > best) { best = run; bestAt = i + 4 - run * 4; } }
                else run = 0;
            }
            var list = new int[best];
            for (int i = 0; i < best; i++) list[i] = U16(program, bestAt + i * 4);
            // is it that list? two of its numbers are the same in all these games
            if (best < 100 || !Is(list[16], "_pokecen") || !Is(list[17], "_gym")) throw new InvalidDataException("the list of the places' music was not found");
            return list;
        }

        bool Is(int sound, string ending) => sounds.Sounds[sound].File != null && nameOf(sounds.Sounds[sound].File).EndsWith(ending, StringComparison.Ordinal);

        void Newer(string texts, string maps)
        {
            var names = PlaceNames(new N3dsArchive(rom, texts));
            var zones = new N3dsArchive(rom, maps).Get(0);
            const int Zone = 0x54;
            if (zones.Length % Zone != 0) throw new InvalidDataException("the table of the places was not found");
            for (int i = 0; i + Zone <= zones.Length; i += Zone)
            {
                int day = U16(zones, i), night = U16(zones, i + 4), place = U16(zones, i + 0x1C);
                if (place >= names.Count) continue;
                Add(Places, day, names[place]);
                if (night != day) Add(Nights, night, names[place]);
            }
        }

        void Add(Dictionary<string, List<string>> to, int sound, string what)
        {
            if (sound >= sounds.Sounds.Length || sounds.Sounds[sound].File == null || what.Length < 2 || what == FirstPlace) return;
            string track = nameOf(sounds.Sounds[sound].File);
            if (!to.TryGetValue(track, out var list)) to[track] = list = new List<string>();
            if (!list.Contains(what)) list.Add(what);
        }

        static int U16(byte[] b, int at) => b[at] | b[at + 1] << 8;
    }
}
