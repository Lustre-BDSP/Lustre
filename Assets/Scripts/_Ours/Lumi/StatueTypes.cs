#if !SWITCH
// Lustre extension for Luminescent (option "statues", off by default): the types of a Secret Base's statues count in the
// hideaways again. Luminescent draws every Pokemon of a hideaway's list with the same chance, so statues only raise
// their number there, and the type the crystal names makes no difference.
//
// Brilliant Diamond draws a type first: each has a rate (UgRandMark.typerate, 50 to 100), and every statue adds its own numbers for its
// types (StatueEffectRawData.pokeTypeEffect, summed in StatueBuff.AddTypeKakurituDic - the effective base's, so a friend's borrowed
// effect too). Here the statues' numbers are the same, against the same sum of rates; that sum is what Luminescent's even draw shares out.
// A type's chance is so (rates x its share of the list + its statues) / (rates + all statues).
//   - A Pokemon of two types gets its part of both.
//   - A type nobody in the hideaway has adds nothing, as in the game; without any that counts the draw is Luminescent's own.
//   - The list (story, version, whatever a mod put in), the number of Pokemon, their levels, the rare Pokemon that comes on top and the
//     wild randomizer stay as they are. One random number per Pokemon, as before.
using System.Collections.Generic;
using Dpr.UnderGround;
using Pml;
using Pml.Personal;

namespace Lumi
{
    public static class StatueTypes
    {
        public const string Option = "statues";
        const int Types = 18;

        /// <summary>The upper ends of the entries' parts of the draw; null: Luminescent's own draw.</summary>
        internal static double[] Weights(UgPokeLottery lottery, XLSXContent.UgEncount.Sheettable[] list)
        {
            if (!PcPlatform.PcGameOptions.On(Option) || list == null || list.Length == 0) return null;
            var added = UgFieldManager.Instance?.statueBuff?.AddTypeKakurituDic;
            if (added == null || added.Count == 0) return null;
            return Weights(list.Length, i => TypesOf((uint)list[i].monsno), lottery.randMarkData?.typerate, added);
        }

        /// <summary>(tests) The same without the game's objects.</summary>
        internal static double[] Weights(int count, System.Func<int, (int, int)> typesOf, IReadOnlyList<int> rates, IReadOnlyDictionary<int, int> added)
        {
            var of = new (int a, int b)[count];
            var have = new int[Types];
            for (int i = 0; i < count; i++)
            {
                of[i] = typesOf(i);
                if (of[i].a >= 0 && of[i].a < Types) have[of[i].a]++;
                if (of[i].b != of[i].a && of[i].b >= 0 && of[i].b < Types) have[of[i].b]++;
            }
            double sum = 0, statues = 0;
            for (int t = 0; t < Types; t++)
                if (have[t] > 0)
                {
                    if (rates != null && t < rates.Count) sum += rates[t];
                    statues += Of(added, t);
                }
            if (sum <= 0 || statues <= 0) return null;
            var ends = new double[count];
            double end = 0;
            for (int i = 0; i < count; i++)
            {
                end += sum / count;
                if (of[i].a >= 0 && of[i].a < Types) end += (double)Of(added, of[i].a) / have[of[i].a];
                if (of[i].b != of[i].a && of[i].b >= 0 && of[i].b < Types) end += (double)Of(added, of[i].b) / have[of[i].b];
                ends[i] = end;
            }
            return ends;
        }

        static int Of(IReadOnlyDictionary<int, int> added, int type) => added.TryGetValue(type, out int n) && n > 0 ? n : 0;

        internal static int Pick(double[] ends, uint rnd)
        {
            double at = rnd / 4294967296.0 * ends[ends.Length - 1];
            int i = 0;
            while (i < ends.Length - 1 && at >= ends[i]) i++;
            return i;
        }

        // (an entry's form is in its upper 16 bits: a form can have other types)
        internal static (int, int) TypesOf(uint entry)
        {
            var species = (MonsNo)(entry & 0xffff);
            ushort form = (ushort)(entry >> 16);
            if (!PersonalSystem.CheckPokeExist(species, form)) form = 0;
            var d = PersonalSystem.GetPersonalData(species, form);
            return d == null ? (-1, -1) : (d.type1, d.type2);
        }
    }
}
#endif
