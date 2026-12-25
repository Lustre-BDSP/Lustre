// Clean-room implementation of the two word-setter lambdas of Dpr.UI.GiftMessageUtility.SetTitleText
// (shipped: <>c__DisplayClass18_0.<SetTitleText>b__2 and .<SetTitleText>b__5), written only from
// the clean-room batch 7 spec, the clean-room batch 7 spec
// and its interface.
// Named forms of the lambdas (b__2 for items, b__5 for Underground items); the captured closure field recvData is passed
// explicitly and is read when the action runs, as in shipped.

namespace Dpr.UI
{
    public static partial class GiftMessageUtility
    {
        /// <summary>Items word-setter: tag 8 = first item's name with its count.</summary>
        private static void SetTitleText_b__2(global::DPData.MysteryGift.RecvData recvData)
        {
            global::DPData.MysteryGift.ItemInfo item = recvData.itemDatas[0];
            global::Dpr.Message.MessageWordSetHelper.SetItemWord(ItemTagIndex, (int)item.itemNo, (int)item.num);
        }

        /// <summary>UnderGroundItem word-setter: tag 13 = first underground item's name with its count.</summary>
        private static void SetTitleText_b__5(global::DPData.MysteryGift.RecvData recvData)
        {
            global::DPData.MysteryGift.ItemInfo item = recvData.itemDatas[0];
            global::Dpr.Message.MessageWordSetHelper.SetUgItemNameWord(UnderGroundItemTagIndex, (int)item.itemNo, (int)item.num);
        }
    }
}
