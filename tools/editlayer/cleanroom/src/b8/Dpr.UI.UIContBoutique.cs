// Clean-room implementation of Dpr.UI.UIContBoutique.ChangeSelectDressIcon(), written only from
// the clean-room batch 8 spec and its interface.

namespace Dpr.UI
{
    public partial class UIContBoutique
    {
        /// <summary>Moves the "worn" marks onto the selected outfit by borrowing PlayerWork.playerFashion, then restores it.</summary>
        private void ChangeSelectDressIcon()
        {
            int savedFashion = global::PlayerWork.playerFashion;
            global::PlayerWork.playerFashion = _selectShopItem.characterDressData.Index;

            foreach (global::Dpr.UI.IUIButton entry in _itemListScrollView.ScrollItems)
            {
                global::Dpr.UI.ShopBoutiqueItemItem item = (global::Dpr.UI.ShopBoutiqueItemItem)entry; // plain cast (shipped)
                if (item.GetActive())
                {
                    item.SetupWared();
                }
            }

            global::PlayerWork.playerFashion = savedFashion; // no try/finally (shipped)
        }
    }
}
