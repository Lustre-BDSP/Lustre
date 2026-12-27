#if !SWITCH
// PC platform layer, music from other games: which song the game means. NOT shipped code.
//
// The game switches its music with Wwise states: one group for the place, one for a battle, one for an event, one for contests. The states' numbers are the hashes of short codes (a letter for the
// kind of place and its number, day or night), so the code of the song and its moment are found from the number.
using System.Collections.Generic;
using PcMusic;

namespace PcPlatform
{
    public static class PcMusicSongs
    {
        /// <summary>A song of the game: its code, day and night the same ("C01", "BA004"), and its moment.</summary>
        public readonly struct Song
        {
            public readonly string Code;
            public readonly MusicMoment Moment;
            public Song(string code, MusicMoment moment) { Code = code; Moment = moment; }
        }

        static Dictionary<uint, Song> places, battles;

        static uint Id(string name)
        {
            uint h = 2166136261;
            foreach (char c in name) h = unchecked(h * 16777619) ^ (byte)char.ToLowerInvariant(c);
            return h;
        }

        static void Place(string code, MusicMoment moment, params string[] rest)
        {
            var song = new Song(code, moment);
            places[Id(code)] = song;
            places[Id(code + "_DAY")] = song;
            places[Id(code + "_NIGHT")] = song;
            foreach (string r in rest)
            {
                var room = new Song(code + r, moment);
                places[Id(code + r)] = room;
                places[Id(code + r + "_DAY")] = room;
                places[Id(code + r + "_NIGHT")] = room;
            }
        }

        static void Make()
        {
            places = new Dictionary<uint, Song>();
            for (int i = 1; i <= 7; i++) Place("T0" + i, MusicMoment.Town);
            for (int i = 1; i <= 11; i++) Place("C" + i.ToString("00"), MusicMoment.Town);
            for (int i = 201; i <= 230; i++) Place("R" + i, MusicMoment.Route);
            for (int i = 219; i <= 231; i++) Place("W" + i, MusicMoment.Route);
            for (int i = 1; i <= 4; i++) Place("L0" + i, MusicMoment.Route);
            for (int i = 1; i <= 31; i++) Place("D" + i.ToString("00"), MusicMoment.Cave, "_OUTSIDE", "R0101", "R0103", "R0107");
            Place("D05", MusicMoment.Cave, "R0114_D05R0115", "R0116_D05R0117", "_OUTSIDE");
            Place("D10", MusicMoment.Cave, "R");
            Place("T05", MusicMoment.Town, "_CAVE");
            Place("UG", MusicMoment.Cave);
            foreach (var (code, room) in new[] { ("C01", "R0201"), ("C04", "R0201"), ("C05", "R1101"), ("C05", "R1201"), ("C10", "R0101"), ("T02", "R0101"), ("R209", "R0101"), ("R212A", "R0101"), ("R221", "R0101") })
                Place(code + room, MusicMoment.Building);
            Place("GYM", MusicMoment.Building);
            Place("PC", MusicMoment.PokemonCenter);
            Place("BICYCLE", MusicMoment.Bicycle);

            battles = new Dictionary<uint, Song>();
            void Battle(int n, MusicMoment m) { string code = "BA" + n.ToString("000"); battles[Id(code)] = new Song(code, m); }
            Battle(1, MusicMoment.Wild);
            Battle(2, MusicMoment.Trainer);
            Battle(3, MusicMoment.Gym);
            Battle(4, MusicMoment.Rival);
            Battle(5, MusicMoment.Team);
            Battle(6, MusicMoment.Team);
            Battle(7, MusicMoment.TeamBoss);
            Battle(8, MusicMoment.Champion);
            for (int n = 9; n <= 18; n++) Battle(n, MusicMoment.Legend);
            Battle(14, MusicMoment.Elite);
            for (int n = 101; n <= 106; n++) Battle(n, MusicMoment.Victory);
        }

        /// <summary>The song of a place's state, or one without a code: the game's own is kept.</summary>
        public static Song OfPlace(uint state)
        {
            if (places == null) Make();
            return places.TryGetValue(state, out var s) ? s : new Song(null, MusicMoment.None);
        }

        public static Song OfBattle(uint state)
        {
            if (battles == null) Make();
            return battles.TryGetValue(state, out var s) ? s : new Song(null, MusicMoment.None);
        }
    }
}
#endif
