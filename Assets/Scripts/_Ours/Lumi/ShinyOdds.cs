#if !SWITCH
// The option "Shiny odds" (PcGameOptions "shiny"), for the unmodded games and for Luminescent.
//
// The games roll a Pokemon's colour value up to InitialSpec.rareTryCount times and stop at a shiny one: one roll is 1 in 4096.
// Luminescent sets 8 rolls for every new Pokemon (1 in 512), 10 with the Shiny Charm.
// - More often than the game's own: more rolls.
// - Rarer than the game's own: the rolls stay, and a shiny one found by them is kept with a chance only; else it becomes an ordinary one
//   the game's own way (CalcTool.CorrectColorRndForNormal). What decides is the Pokemon's colour value itself, so nothing more is drawn
//   from the random numbers and the same value always ends the same way.
// The option left alone changes nothing. Never touched: a Pokemon with a set colour (shiny or never shiny), one made from a saved
// seed (the roaming ones, trades), and for the rarer steps gifts and events.
//
// Sources with odds of their own - the Underground (one roll, two in the bonus time, in Luminescent too), the Poke Radar's chain, eggs
// of parents from two languages or with the Shiny Charm - are built on 1 in 4096 in both games and are measured against that.
using System.Globalization;
using Pml.PokePara;

namespace Lumi
{
    public static class ShinyOdds
    {
        public const string Key = "shiny";
        public const int OneRoll = 4096, Luminescent = 512;
        const int LuminescentRolls = 8, LuminescentCharmRolls = 10;

        /// <summary>The number in "1 in ..." for an option value: rolls ("8" = 1 in 512), or a part of one roll ("1/8" = 1 in 32768).</summary>
        public static int OneInOf(string value)
        {
            bool part = value != null && value.StartsWith("1/", System.StringComparison.Ordinal);
            if (!int.TryParse(part ? value.Substring(2) : value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < 1 || n > 128) return OneRoll;
            return part ? OneRoll * n : OneRoll / n;
        }

        /// <summary>The odds of an ordinary wild Pokemon as set now: 1 in this many.</summary>
        public static int OneIn => OneInOf(PcPlatform.PcGameOptions.Get(Key));

        /// <summary>The rolls of a new Pokemon (InitialSpec's constructor).</summary>
        public static byte Rolls()
        {
            int n = OneIn;
            if (!LumiMode.On) return (byte)(n < OneRoll ? OneRoll / n : 1);
            return n == Luminescent ? SaveDex.ShinyRolls() : (byte)(SaveDex.HasShinyCharm ? LuminescentCharmRolls : LuminescentRolls);
        }

        /// <summary>The Underground's rolls: the unmodded game's follow the option; Luminescent's stay (it leaves them at 1 in 4096).</summary>
        public static byte Underground(byte rolls) => LumiMode.On ? rolls : (byte)System.Math.Min(255, rolls * Rolls());

        /// <summary>The Poke Radar's "1 in ..." of a patch of grass.</summary>
        public static int Radar(int oneIn) => oneIn * RarerThanOneRoll;

        static int RarerThanOneRoll => System.Math.Max(1, OneIn / OneRoll);

        // of how many shiny ones found with that many rolls one is kept
        static int KeptOneIn(byte rolls) => LumiMode.On && rolls >= LuminescentRolls ? System.Math.Max(1, OneIn / Luminescent) : RarerThanOneRoll;

        /// <summary>Of the shiny colour values 1 in `of` stays (a power of two). A shiny value's low half is any number, its high half follows from
        /// it: the low half, stirred, decides.</summary>
        public static bool Kept(uint rnd, int of) => (ushort)((rnd & 0xffff) * 40503u) < 65536 / of;

        static ulong Checked(uint id, ulong rnd, int of) =>
            of > 1 && CalcTool.IsRareColor(id, (uint)rnd) && !Kept((uint)rnd, of) ? CalcTool.CorrectColorRndForNormal(id, (uint)rnd) : rnd;

        /// <summary>Factory.FixInitSpec, after its rolls: `made` has the values of the new Pokemon, `asked` what was asked for.</summary>
        public static void Rolled(InitialSpec made, InitialSpec asked)
        {
            if (asked.rareRnd != InitialSpec.INIT_SPEC_RARE_RANDOM || asked.isRandomSeedEnable || made.rareRnd > uint.MaxValue || Giving) return;
            made.rareRnd = Checked((uint)made.id, made.rareRnd, KeptOneIn(asked.rareTryCount));
        }

        /// <summary>EggGenerator.DecideEggParam_RareRnd, after its own rolls (6 for parents of two languages, 2 for the Shiny Charm). Without any it leaves the
        /// colour open and the egg is rolled like every new Pokemon. More often: the option's additional rolls come on top.</summary>
        public static void Egg(InitialSpec egg, EggGenerator.SavedRandomFunc random)
        {
            if (egg.rareRnd > uint.MaxValue) return;
            if (!LumiMode.On)
                for (int more = Rolls() - 1; more > 0 && !CalcTool.IsRareColor((uint)egg.id, (uint)egg.rareRnd); more--)
                    egg.rareRnd = random(uint.MaxValue);
            egg.rareRnd = Checked((uint)egg.id, egg.rareRnd, RarerThanOneRoll);
        }

        // ---- gifts: the script commands that hand over a Pokemon or an egg, and Mystery Gift. The rarer steps leave them at the game's own odds.
        static int givingFrame = -1;
        static bool Giving => givingFrame == UnityEngine.Time.frameCount;
        public static void Give() => givingFrame = UnityEngine.Time.frameCount;
        public static void Given() => givingFrame = -1;
    }
}
#endif
