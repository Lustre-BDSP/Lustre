// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 2). Written from specs/Dpr.UI.UIZukan.SetupZukan.spec.md and
// interface/Dpr.UI.UIZukan.interface.md only.
using Dpr.Message;
using Pml;

namespace Dpr.UI
{
    public partial class UIZukan
    {
        private void SetupZukan()
        {
            descriptionPanel.SetBgHead(isShowZenkokuZukan);
            zukanInfoList.Clear();

            const int manaphy = (int)MonsNo.MANAFI;
            int getCount;
            int seeCount;

            if (isShowZenkokuZukan)
            {
                getCount = ZukanWork.GetCount();
                seeCount = ZukanWork.SeeCount();

                // Ours: the national list runs to the last species in use.
                int lastSpecies = global::Pml.MonsLimit.End;
                int end = 1;
                bool manaphySeen = false;
                for (int no = 1; no <= lastSpecies; no++)
                {
                    if (ZukanWork.GetStatus((uint)no) == DPData.GET_STATUS.NONE)
                        continue;
                    if (no == manaphy)
                    {
                        manaphySeen = true;
                        zukanInfoList.Add(new ZukanInfo(MonsNo.MANAFI, false));
                    }
                    else
                    {
                        end = no;
                    }
                }

                for (int no = 1; no <= end; no++)
                {
                    if (no == manaphy && (manaphySeen || end < manaphy))
                        continue;
                    zukanInfoList.Add(new ZukanInfo((MonsNo)no, false));
                }
            }
            else
            {
                getCount = ZukanWork.GetSinouCount();
                seeCount = ZukanWork.SeeSinouCount();

                int[] order = ZukanWork.ShinouZukanNos;
                int lastPos = 0;
                bool manaphySeen = false;
                for (int pos = 0; pos < order.Length; pos++)
                {
                    int no = order[pos];
                    if (ZukanWork.GetStatus((uint)no) == DPData.GET_STATUS.NONE)
                        continue;
                    if (no == manaphy)
                    {
                        manaphySeen = true;
                        zukanInfoList.Add(new ZukanInfo(MonsNo.MANAFI, true));
                    }
                    else
                    {
                        lastPos = pos;
                    }
                }

                for (int pos = 0; pos <= lastPos; pos++)
                {
                    int no = order[pos];
                    // As the shipped game: the POSITION (not the species number) is compared with 490.
                    if (no == manaphy && (manaphySeen || lastPos < manaphy))
                        continue;
                    zukanInfoList.Add(new ZukanInfo((MonsNo)no, true));
                }
            }

            getCountText.SetFormattedText(() => MessageWordSetHelper.SetDigitWord(0, getCount), null, null);
            foundCountText.SetFormattedText(() => MessageWordSetHelper.SetDigitWord(0, seeCount), null, null);
            headerImage.sprite = headerSprites[isShowZenkokuZukan ? 1 : 0];
            titleImage.sprite = UIManager.Instance.GetAtlasSprite(SpriteAtlasID.COMMON_LANG,
                isShowZenkokuZukan ? global::PcPlatform.PcGameText.Lit(18085) : global::PcPlatform.PcGameText.Lit(18084));
        }
    }
}
