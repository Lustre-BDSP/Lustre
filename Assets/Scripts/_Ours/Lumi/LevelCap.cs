#if !SWITCH
// Luminescent Platinum support: the level cap (by badges and story progress).
// Source: Luminescent Platinum 2.2F (github.com/SaltContainer/Luminescent a8b0bf44, MIT, = the 2.2F release; checked function by function 2026-11-17):
//   src/util.cpp (badge count, level cap tables), src/patches/level_cap.cpp + patches/level_cap.slpatch.
// Where this file departs from that source, the comment at the spot says so.
// Backported from uDPRE's Luminescent pack 1.3.13 (Lumi.LevelCap of its player: GetBadgeCount,
// GetLevelCapIndex, GetMaxLevelOfCapIndex, GetMaxLevel,
// GetLevelCapIndexOfLevel, .cctor), a port of Luminescent Platinum 2.2F's Switch code by Team Luminescent
// (source: MIT, see above); first reproduced as read from that build.
// Flags / works read (Luminescent's save): system flags 124..131 (the eight badges) and 5, flag 2770 (0xad2), works 71 (0x47)
// and 54 (0x36). The cap itself is applied by Lumi.BattleSetup.Dpr_Battle_Logic_Exp_getexp_calc_adjust_level (no EXP at or
// above it while flag 2197 is set and flag 2538 is not); uDPRE's Nuzlocke cap (Nuzlocke.NzBattle.ClampExp, after the EXP formula) is separate and
// still applies on top.
using Dpr.EvScript;

namespace Lumi
{
    public static class LevelCap
    {
        public static int[] MaxLevelOfCap = new int[] { 16, 19, 26, 33, 39, 44, 49, 53, 56, 60, 62, 78, 85 };

        public static int GetBadgeCount()
        {
            int count = 0;
            for (int flag = 0x7c; flag < 0x84; flag++)
            {
                if (PlayerWork.GetSytemFlag((EvWork.SYSFLAG_INDEX)flag))
                    count++;
            }
            return count;
        }

        public static int GetLevelCapIndex()
        {
            int index = GetBadgeCount();
            if (PlayerWork.GetBool((EvWork.FLAG_INDEX)0xad2))
                index++;
            if (PlayerWork.GetSytemFlag((EvWork.SYSFLAG_INDEX)5))
                index++;
            if ((uint)PlayerWork.GetInt((EvWork.WORK_INDEX)0x47) >= 2)
                index++;
            if (PlayerWork.GetInt((EvWork.WORK_INDEX)0x36) != 0)
                index++;
            return index;
        }

        public static int GetMaxLevelOfCapIndex(uint index)
        {
            if (index >= (uint)MaxLevelOfCap.Length)
                return 100;
            return MaxLevelOfCap[index];
        }

        public static int GetMaxLevel()
        {
            return GetMaxLevelOfCapIndex((uint)GetLevelCapIndex());
        }

        public static int GetLevelCapIndexOfLevel(uint level)
        {
            uint index = 0;
            while (true)
            {
                uint max = index < (uint)MaxLevelOfCap.Length ? (uint)MaxLevelOfCap[index] : 100;
                if (level <= max)
                    return (int)index;
                if (max > 99)
                    return 0;
                index++;
            }
        }
    }
}
#endif
