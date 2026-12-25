// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.UI.ShopBoutique.ChangeDress(), written only from
// the clean-room batch 8 spec and its interface.

namespace Dpr.UI
{
    public partial class ShopBoutique
    {
        /// <summary>Wears the selected outfit: event, fashion, outfit-change count, TV record, worn marks, pose.</summary>
        protected void ChangeDress()
        {
            if (global::Dpr.UI.UIManager.onDressChanged != null)
            {
                global::Dpr.UI.UIManager.onDressChanged.Invoke(_selectShopItem.characterDressData.Index);
            }

            global::PlayerWork.playerFashion = _selectShopItem.characterDressData.Index;
            global::PlayerWork.playReportDataRef.dress_up++; // in place in the save data (shipped: every confirmation counts)
            global::TvWork.FashionChange(global::PlayerWork.playerFashion, (int)global::PlayerWork.zoneID);

            foreach (global::Dpr.UI.IUIButton entry in _itemListScrollView.ScrollItems)
            {
                global::Dpr.UI.ShopBoutiqueItemItem item = (global::Dpr.UI.ShopBoutiqueItemItem)entry; // plain cast (shipped)
                if (item.GetActive())
                {
                    item.SetupWared();
                }
            }

            _modelView.PlayAnimation(global::PcPlatform.PcGameText.Lit(5255), false);
        }
    }
}
