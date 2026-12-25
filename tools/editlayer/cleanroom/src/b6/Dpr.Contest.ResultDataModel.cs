// Clean-room implementation of Dpr.Contest.ResultDataModel.CalcAddRankPoint(), written only from
// the clean-room batch 6 spec and its interface.

namespace Dpr.Contest
{
    public sealed partial class ResultDataModel
    {
        /// <summary>Stored rank points + this contest's points (unsigned, wrapping), capped at the last rank's needPoint.</summary>
        private uint CalcAddRankPoint()
        {
            if (rankData == null)
            {
                return 0;
            }

            // Cap read before PlayerWork.contestData is touched. Empty array -> IndexOutOfRangeException (shipped).
            uint cap = unchecked((uint)rankData[rankData.Length - 1].needPoint);

            // 3. 32-bit unsigned, wraps.
            uint sum = unchecked(global::PlayerWork.contestData.contestRankPoint + (uint)useContestData.rankPoint);

            // Unsigned min.
            return cap < sum ? cap : sum;
        }
    }
}
