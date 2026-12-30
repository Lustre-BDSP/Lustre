// How far a National Dex import is, game by game: each part of the work with the share it has of the whole, and the row it counts to. The page draws the rows, the import
// counts the parts. What an earlier run finished counts at once.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PcConvert
{
    public sealed class NatDexProgress
    {
        /// <summary>The rows after the games (1 to 9, by slot): motions out of all of them, what Mega Evolution needs, and the rest up to the finished file.</summary>
        public const int Motions = 10, Mega = 11, Rest = 12;

        sealed class Share { public int Row; public double Whole, Made; }
        readonly Dictionary<string, Share> shares = new Dictionary<string, Share>(StringComparer.Ordinal);

        // Seconds on the computer it was measured on (2026-12-27, each game alone, all Pokémon). Only what they are to one another matters.
        static readonly double[] Model = { 0, 0.42, 0.25, 0.2, 0.42, 0.13, 0.055, 0.045, 0.035, 0.035 }, Clips = { 0, 53, 25, 16, 38, 4, 25, 17, 12, 12 }, Everyday = { 0, 8, 3, 1, 6, 1, 5, 3, 3, 3 };

        /// <summary>models: how many each game is asked for, by slot; full: all Pokémon, not a few for a test.</summary>
        internal void Plan(bool[] games, int[] models, bool full)
        {
            lock (shares)
            {
                shares.Clear();
                double part = full ? 1 : Math.Max(0.02, models.Sum() / 1200.0);
                void Add(string name, int row, double seconds) => shares[name] = new Share { Row = row, Whole = seconds };
                for (int i = 1; i < games.Length; i++) if (games[i]) Add("models " + i, i, models[i] * Model[i] + 0.01);
                if (games[1]) { Add("scenes 1", 1, 5); Add("shaders 1", 1, 55); Add("sounds 1", 1, 8); Add("Terastal", 1, 20); }
                if (games[2]) { Add("scenes 2", 2, 12); Add("shaders 2", 2, 38); }
                if (games[3]) { Add("scenes 3", 3, 6); Add("shaders 3", 3, 2); }
                if (games[4]) { Add("scenes 4", 4, 2); Add("shaders 4", 4, 2); }
                Add("motions", Motions, part * Enumerable.Range(1, 9).Sum(i => games[i] ? Clips[i] : 0));
                Add("everyday motions", Motions, part * Enumerable.Range(1, 9).Sum(i => games[i] ? Everyday[i] : 0));
                if (games[4] || games[5] || games[6]) Add("Mega", Mega, (games[4] ? 46 : 0) + (games[5] ? 3 : 0) + (games[6] ? 3 : 0));
                if (games[6]) Add("weather and Z-Moves", Mega, 13);
                Add("tables", Rest, 14);
                Add("installing", Rest, 4);
            }
        }

        /// <summary>So much of a part is done. (what never comes, because a game lacks it, is done with the last row)</summary>
        internal void Did(string part, int done = 1, int of = 1)
        {
            lock (shares) if (shares.TryGetValue(part, out var s) && of > 0) s.Made = Math.Max(s.Made, s.Whole * Math.Min(1.0, (double)done / of));
        }

        /// <summary>A finished step of the import (ImportSteps).</summary>
        internal void Step(string name)
        {
            switch (name)
            {
                case "scenes of Scarlet/Violet": Did("scenes 1"); break;
                case "sounds of Scarlet/Violet": Did("shaders 1"); Did("sounds 1"); break;
                case "scenes of Sword/Shield": Did("scenes 2"); break;
                case "scenes of Legends Arceus": Did("scenes 3"); break;
                case "scenes of Legends Z-A": Did("scenes 4"); break;
                case "shaders Galar": Did("shaders 2"); break;
                case "shaders Hisui": Did("shaders 3"); break;
                case "shaders ZA": Did("shaders 4"); break;
                case "Terastal scenes": Did("Terastal", 1, 4); break;
                case "shaders Tera": Did("Terastal", 1, 2); break;
                case "shaders TeraScene": Did("Terastal"); break;
                case "weather and Z-Moves": Did(name); break;
            }
        }

        /// <summary>All that is built, whether a game had it or not.</summary>
        internal void Built() { lock (shares) foreach (var s in shares) if (s.Key != "installing") s.Value.Made = s.Value.Whole; }

        /// <summary>The rows in their order, each with how much of it is done (0 to 1).</summary>
        public List<(int row, float done)> Rows()
        {
            lock (shares) return shares.Values.GroupBy(s => s.Row).OrderBy(g => g.Key).Select(g => (g.Key, Part(g))).ToList();
        }

        /// <summary>How much of everything is done (0 to 1); 0 while the games are opened.</summary>
        public float All { get { lock (shares) return Part(shares.Values); } }

        static float Part(IEnumerable<Share> some)
        {
            double whole = 0, made = 0;
            foreach (var s in some) { whole += s.Whole; made += s.Made; }
            return whole > 0 ? (float)(made / whole) : 0f;
        }
    }
}
