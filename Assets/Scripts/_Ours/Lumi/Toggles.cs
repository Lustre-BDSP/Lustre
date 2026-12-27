#if !SWITCH
// Luminescent Platinum's switches, and the same extras for the unmodded game.
//
// Under Luminescent they are its save flags, set at its PCs and by its scripts (BattleSetup's header lists them); double battles
// and no escape its scripts set for single story battles only, so Lustre's options count there as well. In the
// unmodded game they are the game's options (PcPlatform.PcGameOptions: Luminescent's additions are available there
// too), and a hook in the game's classes that asks LumiMode.On also asks Vanilla(<option>) for the extras that need no
// Luminescent data. The level cap there follows the unmodded game's own bosses (LevelCapVanilla).
using Dpr.EvScript;

namespace Lumi
{
    public static class Toggles
    {
        static bool Flag(int index) => PlayerWork.GetBool((EvWork.FLAG_INDEX)index);

        /// <summary>The unmodded game has this extra switched on (never while Luminescent runs: it has its own switch).</summary>
        public static bool Vanilla(string key) => !LumiMode.On && PcPlatform.PcGameOptions.On(key);

        /// <summary>Lumi or the unmodded game's option: the hook runs Luminescent's code for it.</summary>
        public static bool Hook(string key) => LumiMode.On || Vanilla(key);

        public static bool LevelCap => LumiMode.On ? !Flag(0x9ea) && Flag(0x895) : Vanilla("levelcap");
        public static bool Doubles => (LumiMode.On && Flag(0x894)) || PcPlatform.PcGameOptions.On("doubles");
        public static bool NoEscape => (LumiMode.On && Flag(0xa1f)) || PcPlatform.PcGameOptions.On("noescape");
        public static bool ExpShare => LumiMode.On ? Flag(0x896) : PcPlatform.PcGameOptions.Get("expshare") != "0";
        public static bool InfiniteRepel => LumiMode.On ? Flag(0x893) : Vanilla("infrepel");

        /// <summary>The level a Pokemon stops gaining EXP at (and a Rare Candy stops at).</summary>
        public static int MaxLevel => LumiMode.On ? global::Lumi.LevelCap.GetMaxLevel() : LevelCapVanilla();

        // The unmodded game's bosses, first battles (Dpr/masterdatas TrainerTable, the top level of each party, checked
        // 2026-11-22): the Gym Leaders in badge order Roark 14, Gardenia 22, Maylene 30, Crasher Wake 30, Fantina 36, Byron 39,
        // Candice 42, Volkner 49; then the Elite Four 57 / 59 / 61 / 63 and Cynthia 66 (one run: the Champion's).
        static readonly int[] VanillaCaps = { 14, 22, 30, 30, 36, 39, 42, 49, 66 };

        /// <summary>The unmodded game's cap: the next Gym Leader's top level by badges, the Champion's with eight, none (100) after
        /// the Hall of Fame (SYS_FLAG_GAME_CLEAR).</summary>
        public static int LevelCapVanilla()
        {
            if (PlayerWork.GetSytemFlag(EvWork.SYSFLAG_INDEX.SYS_FLAG_GAME_CLEAR))
                return 100;
            int badges = global::Lumi.LevelCap.GetBadgeCount();
            return VanillaCaps[System.Math.Min(badges, VanillaCaps.Length - 1)];
        }

        /// <summary>The shiny rolls of the unmodded game's option (1 = the game's 1 in 4096). The unmodded game's InitialSpec rolls
        /// once (rareTryCount 1; its Shiny Charm only works on eggs, EggGenerator), so the option alone sets them.</summary>
        public static byte ShinyRollsVanilla()
        {
            return (byte)(int.TryParse(PcPlatform.PcGameOptions.Get("shiny"), out int r) && r > 0 ? r : 1);
        }
    }
}
#endif
