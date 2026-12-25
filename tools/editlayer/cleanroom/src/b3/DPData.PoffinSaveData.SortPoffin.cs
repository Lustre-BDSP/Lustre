// Clean-room implementation of DPData.PoffinSaveData.SortPoffin(), written only from
// the clean-room batch 3 spec and its interface.

namespace DPData
{
    public partial struct PoffinSaveData
    {
        /// <summary>Packs the owned Poffins to the end of Poffins, keeping their order.</summary>
        public void SortPoffin()
        {
            // Owned Poffins, taken before clearing.
            global::DPData.PoffinData[] have = GetHavePoffins();

            // Empty every slot in place (on the array element, not a copy).
            for (int i = 0; i < Poffins.Length; i++)
            {
                Poffins[i].ToNull();
            }

            // Copy the owned ones into the last have.Length slots, same order.
            int start = Poffins.Length - have.Length;
            for (int i = 0; i < have.Length; i++)
            {
                Poffins[start + i] = have[i];
            }
        }
    }
}
