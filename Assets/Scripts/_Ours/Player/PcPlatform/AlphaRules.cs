// PC platform layer: the numbers behind Alpha Pokemon (PcAlphas, game side). Pure C#: no Unity, no game types, so the rules are checked
// outside the game (tools/tests/AlphaChecks.cs).
//
// The idea is Legends: Arceus' and Legends: Z-A's; the rules here are Lustre's own, chosen for BDSP's routes:
// - rare, a little higher in level (less early on, never over a level cap in force), three perfect IVs, one move it could have from an
//   egg or a tutor. Nothing outside the game's own limits, so one that is traded or battled is an ordinary Pokemon to the other side.
// - its size grows by a factor of its own size: small ones clearly, large ones only a little (a battle and a route have to hold them).
using System;
using System.Collections.Generic;

namespace PcPlatform
{
    public static class AlphaRules
    {
        /// <summary>The mark in the Pokemon's own data: a ribbon bit. The 328 bytes hold 128 (four fields of 32); BDSP names and
        /// shows 0 to 99 and keeps the others as they are. 107 is the number Scarlet and Violet gave the Alpha Mark, so the bit means
        /// the same thing everywhere it is known and nothing where it is not.</summary>
        public const uint MarkRibbon = 107;

        /// <summary>One in this many: of the visible wild Pokemon, or (Visible wild Pokemon off, and on the hook) of the encounters. 0: none. rarity: the
        /// value of a rarity option (PcGameOptions.Rarity), how often against "Normal"; the wild Terastallized ones have the same steps.</summary>
        public static int OneIn(string rarity, bool visible)
        {
            int normal = visible ? 60 : 100;
            return rarity switch { "1/4" => normal * 4, "1/2" => normal * 2, "1" => normal, "2" => normal / 2, "4" => normal / 4, _ => 0 };
        }

        public const int PerfectIVs = 3, MaxIV = 31;
        public const int MinBonus = 5, MaxBonus = 10;

        /// <summary>Its level: 5 to 10 above the encounter's (roll 0..5), but at most two fifths of that level more (at least 2), so
        /// the first routes stay beatable. cap: a level cap in force (0: none) - never above it, and never below the encounter's own.</summary>
        public static int Level(int level, int roll, int cap = 0)
        {
            level = Math.Max(1, Math.Min(100, level));
            int bonus = MinBonus + Math.Max(0, Math.Min(MaxBonus - MinBonus, roll));
            bonus = Math.Min(bonus, Math.Max(2, (level * 2 + 4) / 5));
            int result = Math.Min(100, level + bonus);
            if (cap > 0) result = Math.Min(result, Math.Max(level, cap));
            return result;
        }

        /// <summary>The stats to raise to 31 so that at least three are: which ones is chance; those already perfect count.
        /// pick(n): 0..n-1.</summary>
        public static List<int> Raise(IReadOnlyList<int> ivs, Func<int, int> pick)
        {
            var open = new List<int>();
            for (int i = 0; i < ivs.Count; i++) if (ivs[i] < MaxIV) open.Add(i);
            var raise = new List<int>();
            for (int missing = PerfectIVs - (ivs.Count - open.Count); missing > 0 && open.Count > 0; missing--)
            {
                int k = pick(open.Count);
                raise.Add(open[k]);
                open.RemoveAt(k);
            }
            return raise;
        }

        /// <summary>A move the species can have from an egg or a tutor.</summary>
        public struct Move { public int Id, Power; public bool Damages, OwnType; }

        /// <summary>The special move: a strong attack of its own type if there is one, else a strong attack, else any attack, else any
        /// move; the ones it knows are out. 0: none. pick(n): 0..n-1.</summary>
        public static int Special(IEnumerable<Move> moves, ICollection<int> known, Func<int, int> pick)
        {
            var best = new List<int>();
            int tier = -1;
            foreach (var m in moves)
            {
                if (m.Id <= 0 || known.Contains(m.Id) || best.Contains(m.Id)) continue;
                bool strong = m.Damages && m.Power >= 60;
                int t = strong && m.OwnType ? 3 : strong ? 2 : m.Damages ? 1 : 0;
                if (t > tier) { tier = t; best.Clear(); }
                if (t == tier) best.Add(m.Id);
            }
            return best.Count == 0 ? 0 : best[pick(best.Count)];
        }

        /// <summary>The largest an Alpha gets, in metres as drawn; one already near or above it grows by 15 %.</summary>
        public const float Tallest = 6f;

        /// <summary>... and in a battle of the unmodded game, whose sizes and cameras are made for 2 to 3 metres.</summary>
        public const float TallestStaged = 2.7f;

        /// <summary>From this growth on an Alpha counts as one size class larger for the battle's cameras and effects.</summary>
        public const float NextClass = 1.4f;

        public const float MostGrowth = 2.2f, LeastGrowth = 1.15f;

        /// <summary>How much bigger: height = the ordinary Pokemon's height as drawn there (metres, its size in the running game mode
        /// included). 0.3 m 2.2x, 1 m 2x, 2 m 1.6x, 4 m 1.3x, 5 m and more 1.2x to 1.15x.</summary>
        public static float Growth(float height, float tallest = Tallest)
        {
            if (!(height > 0f) || float.IsInfinity(height)) height = 1f;
            float k = Math.Min(MostGrowth, 2f * (float)Math.Pow(height, -.3));
            if (height * k > tallest) k = tallest / height;
            return Math.Max(LeastGrowth, k);
        }

        /// <summary>The body radius for touching and for keeping distance: grows with the size, a wide one by at most a metre.</summary>
        public static float Body(float radius, float growth) => Math.Min(radius * growth, radius + 1f);
    }
}
