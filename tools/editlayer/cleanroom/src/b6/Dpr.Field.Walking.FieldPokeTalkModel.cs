// Clean-room implementation of Dpr.Field.Walking.FieldPokeTalkModel.LotteryItem(int), written only from
// the clean-room batch 6 spec and
// its interface.
// The six selector lambdas (<>c.<LotteryItem>b__43_0..5) are ordinary lambdas here.

using System.Collections.Generic;
using System.Linq;

namespace Dpr.Field.Walking
{
    public sealed partial class FieldPokeTalkModel
    {
        /// <summary>Draws one berry master ID from berry table A, B or C, weighted by Rate.</summary>
        private int LotteryItem(int tableID)
        {
            List<int> ids = new List<int>(16);
            List<int> rates = new List<int>(16);
            List<MonohiroiLottery> lotteryList = new List<MonohiroiLottery>();

            // IDs first, then rates; other tableID -> both empty.
            switch (tableID)
            {
                case 0:
                    ids.AddRange(kinomiTableA.Select(x => x.MstID));
                    rates.AddRange(kinomiTableA.Select(x => x.Rate));
                    break;
                case 1:
                    ids.AddRange(kinomiTableB.Select(x => x.MstID));
                    rates.AddRange(kinomiTableB.Select(x => x.Rate));
                    break;
                case 2:
                    ids.AddRange(kinomiTableC.Select(x => x.MstID));
                    rates.AddRange(kinomiTableC.Select(x => x.Rate));
                    break;
            }

            // Count re-read each step; rate fetched before the ID.
            for (int i = 0; i < ids.Count; i++)
            {
                int rate = rates[i];
                int mstId = ids[i];
                lotteryList.Add(new MonohiroiLottery(rate, mstId));
            }

            // Empty list is still passed (shipped: no guard).
            return global::Dpr.SubContents.RandomWithWeight.Lotto<MonohiroiLottery>(lotteryList).MstID;
        }
    }
}
