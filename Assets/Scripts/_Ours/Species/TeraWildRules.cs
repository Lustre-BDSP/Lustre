// Wild Tera Pokemon: the rules. Pure C#: no Unity, no game types (tools/tests/TeraTypeChecks.cs). How often one comes is AlphaRules.OneIn, its level AlphaRules.Level.
// Scarlet and Violet set theirs at fixed places, each with a type of its own; here they come up anywhere, and the place and the day give the type.
using System;

namespace NatDex
{
    public static class TeraWildRules
    {
        /// <summary>One in this many of them is Stellar, for a Champion.</summary>
        public const int StellarOneIn = 10;

        /// <summary>The Tera Shards for one that is caught or beaten: of its type, or Stellar ones.</summary>
        public static int Shards(int type) => type == TeraBattle.Stellar ? 10 : 5;

        /// <summary>The crystal breaks at a quarter of its HP; no attack takes it below that before.</summary>
        public static int Line(int maxHp) => Math.Max(1, maxHp / 4);

        /// <summary>What an attack may take from one whose crystal holds: down to the line, or, if something else has taken it below that, all but its last HP.</summary>
        public static int Held(int hp, int maxHp, int damage)
        {
            int line = Line(maxHp);
            return Math.Max(0, Math.Min(damage, hp >= line ? hp - line : hp - 1));
        }

        /// <summary>The type of a place's wild Tera Pokemon on a day: any of the 18, the same for everybody and all day long, nothing saved.</summary>
        public static int TypeOf(string place, DateTime day)
        {
            ulong h = 14695981039346656037ul;
            void Add(int b) => h = (h ^ (byte)b) * 1099511628211ul;
            foreach (char c in place ?? "") { Add(c); Add(c >> 8); }
            for (int n = (int)(day.Date.Ticks / TimeSpan.TicksPerDay), i = 0; i < 4; i++) Add(n >> (8 * i));
            h = (h ^ (h >> 33)) * 0xff51afd7ed558ccdul;     // (the last day's byte reaches every bit)
            h = (h ^ (h >> 33)) * 0xc4ceb9fe1a85ec53ul;
            return (int)((h ^ (h >> 33)) % 18);
        }
    }
}
