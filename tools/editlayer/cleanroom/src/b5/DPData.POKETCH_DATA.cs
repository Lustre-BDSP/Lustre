// Clean-room implementation of DPData.POKETCH_DATA.PoketoreSetCount(ushort, int), written only from
// the clean-room batch 5 spec and its interface.

namespace DPData
{
    public partial struct POKETCH_DATA
    {
        /// <summary>Records one species' Poketore count into the saved ranking table, then sends the play report.</summary>
        public void PoketoreSetCount(ushort monsNo, int count)
        {
            ushort clamped = (ushort)UnityEngine.Mathf.Clamp(count, 0, 9999);
            tempPoketore_count.monsno = monsNo;
            tempPoketore_count.count = clamped;

            // No slot yet: first empty slot (monsno == 0).
            if (tempPoketoreSaveDataIndex == -1)
            {
                POKETCH_POKETORE_COUNT[] table = global::PlayerWork.poketoreCountArray.data;
                int length = table.Length;
                for (int i = 0; i < length; i++)
                {
                    if (table[i].monsno == 0)
                    {
                        tempPoketoreSaveDataIndex = i;
                        break;
                    }
                }
            }

            if (tempPoketoreSaveDataIndex != -1)
            {
                POKETCH_POKETORE_COUNT_ARRAY wrapper = global::PlayerWork.poketoreCountArray;
                POKETCH_POKETORE_COUNT[] data = wrapper.data;
                int slot = tempPoketoreSaveDataIndex;

                if (slot == 0)
                {
                    // No re-sort, no setter call.
                    data[0] = tempPoketore_count;
                }
                else
                {
                    // Bubble toward the front only (never backward - shipped, kept).
                    data[slot] = tempPoketore_count;
                    for (int i = slot - 1; i >= 0; i--)
                    {
                        if (data[i].count >= tempPoketore_count.count)
                        {
                            break;
                        }

                        POKETCH_POKETORE_COUNT previous = data[i];
                        data[i] = tempPoketore_count;
                        data[slot] = previous;
                        tempPoketoreSaveDataIndex = i;
                        slot = i;
                    }

                    global::PlayerWork.poketoreCountArray = wrapper;
                }
            }
            else
            {
                // Table full: insert before the lowest index with a smaller count; the last entry is lost.
                POKETCH_POKETORE_COUNT_ARRAY wrapper = global::PlayerWork.poketoreCountArray;
                POKETCH_POKETORE_COUNT[] data = wrapper.data;

                int index = -1;
                for (int i = 0; i < data.Length; i++)
                {
                    if (data[i].count < clamped)
                    {
                        index = i;
                        break;
                    }
                }

                if (index >= 0)
                {
                    for (int j = data.Length - 1; j > index; j--)
                    {
                        data[j] = data[j - 1];
                    }

                    data[index] = tempPoketore_count;
                    tempPoketoreSaveDataIndex = index;
                }

                global::PlayerWork.poketoreCountArray = wrapper;
            }

            global::PlayReportManager.PoketoreCount();
        }
    }
}
