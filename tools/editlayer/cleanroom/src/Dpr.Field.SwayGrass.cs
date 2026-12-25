// Clean-room implementation (pilot 2, batch 2). Written from specs/Dpr.Field.SwayGrass.GetChainFlg.spec.md and
// interface/Dpr.Field.SwayGrass.interface.md only.
using Dpr.Battle.Logic;

namespace Dpr.Field
{
    public static partial class SwayGrass
    {
        private static bool GetChainFlg(int inRound, BtlResult inBattleResult)
        {
            int roll = RandomGroupWork.RandomValue(100);

            int chance = 0;
            if (inBattleResult == BtlResult.BTL_RESULT_WIN)
            {
                switch (inRound)
                {
                    case 1: chance = 53; break;
                    case 2: chance = 63; break;
                    case 3: chance = 73; break;
                    case 4: chance = global::Lumi.LumiMode.On ? 97 : 83; break;
                    default: chance = 0; break;
                }
            }
            else if (inBattleResult == BtlResult.BTL_RESULT_CAPTURE)
            {
                switch (inRound)
                {
                    case 1: chance = 63; break;
                    case 2: chance = 73; break;
                    case 3: chance = 83; break;
                    case 4: chance = global::Lumi.LumiMode.On ? 100 : 93; break;
                    default: chance = 0; break;
                }
            }

            return roll < chance;
        }
    }
}
