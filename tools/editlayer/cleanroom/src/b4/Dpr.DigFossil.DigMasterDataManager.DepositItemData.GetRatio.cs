// Clean-room implementation of Dpr.DigFossil.DigMasterDataManager.DepositItemData.GetRatio(RatioId), written only from
// the clean-room batch 4 spec and
// its interface.

namespace Dpr.DigFossil
{
    public partial class DigMasterDataManager
    {
        public partial class DepositItemData
        {
            /// <summary>The raw row's ratio column for the id, divided by (turn + 1); 0 for an unknown id.</summary>
            public int GetRatio(DigMasterDataManager.RatioId id)
            {
                int ratio;
                switch (id)
                {
                    case DigMasterDataManager.RatioId.Diamond:
                        ratio = rawData.ratio1;
                        break;
                    case DigMasterDataManager.RatioId.Diamond_Dialga:
                        ratio = rawData.ratio2;
                        break;
                    case DigMasterDataManager.RatioId.Diamond_Zenkoku:
                        ratio = rawData.ratio3;
                        break;
                    case DigMasterDataManager.RatioId.Pearl:
                        ratio = rawData.ratio4;
                        break;
                    case DigMasterDataManager.RatioId.Pearl_Palkia:
                        ratio = rawData.ratio5;
                        break;
                    case DigMasterDataManager.RatioId.Pearl_Zenkoku:
                        ratio = rawData.ratio6;
                        break;
                    default:
                        // rawData is not read for other ids.
                        return 0;
                }

                int divisor = rawData.turn + 1;

                // Shipped native division has no zero check and yields 0 (turn == -1); do the same instead of throwing.
                if (divisor == 0)
                {
                    return 0;
                }

                return ratio / divisor;
            }
        }
    }
}
