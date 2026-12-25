// Clean-room implementation of Dpr.GMS.GMSPointDataModel.ChangeMarkHistoryData(int) and MoveTopNewHistoryData(), written only
// from the clean-room batch 6 spec,
// the clean-room batch 6 spec and its interface.

namespace Dpr.GMS
{
    public partial class GMSPointDataModel
    {
        /// <summary>Moves the entry at newMarkIndex to slot 0 (entries in front shift back one slot); markIndex = 0.</summary>
        public void ChangeMarkHistoryData(int newMarkIndex)
        {
            // Out of range -> IndexOutOfRangeException, nothing changed.
            PointHistoryDataModel marked = historyDataArray[newMarkIndex];

            // Descending; field re-read every step.
            for (int i = newMarkIndex; i >= 1; i--)
            {
                SetHistoryData(i, historyDataArray[i - 1]);
            }

            SetHistoryData(0, marked);

            markIndex = 0;
        }

        /// <summary>Moves the last new-flagged entry (slots length-1..1, else slot 0) to slot 0; markIndex always + 1.</summary>
        public void MoveTopNewHistoryData()
        {
            // Slot 0 is never tested; length 0 -> k = -1 (throws below).
            int k = historyDataArray.Length - 1;
            while (k >= 1)
            {
                PointHistoryDataModel entry = historyDataArray[k];
                if (entry != null && entry.IsNew)
                {
                    break;
                }
                k--;
            }

            PointHistoryDataModel top = historyDataArray[k];

            // Descending; field re-read every step.
            for (int i = k; i >= 1; i--)
            {
                SetHistoryData(i, historyDataArray[i - 1]);
            }

            SetHistoryData(0, top);

            // Always (shipped quirk: also for the fallback to slot 0); no clamp.
            markIndex++;
        }
    }
}
