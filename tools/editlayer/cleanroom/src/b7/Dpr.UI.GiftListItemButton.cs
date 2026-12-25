// Clean-room implementation of Dpr.UI.GiftListItemButton.Set(RecvData), written only from
// the clean-room batch 7 spec and its interface.

namespace Dpr.UI
{
    public partial class GiftListItemButton
    {
        /// <summary>Both name labels get the gift title (GiftMessageUtility.SetTitleText with a fresh two-element array).</summary>
        public void Set(global::DPData.MysteryGift.RecvData data)
        {
            global::Dpr.UI.GiftMessageUtility.SetTitleText(data, new global::Dpr.UI.UIText[] { activeNameText, disableNameText });
        }
    }
}
