namespace Dpr.UI
{
    public partial class UISellItemUg
    {
        // Shows the tabs of the pockets that hold something the trader buys.
        private void SetupCategoryData()
        {
            var pockets = dataManagerPtr.CreateSellItemCategoryArray();
            int tabCount = categorySelector.GetButtonCount();
            for (int i = 0; i < tabCount; i++)
            {
                var tab = (global::Dpr.UI.BagCategoryButton)categorySelector.GetButton(i);
                bool isBoughtFrom = global::System.Array.IndexOf(pockets, (global::Dpr.Item.ItemInfo.CategoryType)i) >= 0;
                tab.SetActive(isBoughtFrom);
                if (isBoughtFrom)
                {
                    tab.SetIndex(i);
                    tab.SetNewIconEnable(IsIncludeNewItemInCategory((global::Dpr.Item.ItemInfo.CategoryType)tab.Id));
                }
            }

            // Last: this fills the item list, which the search for new items above uses as scratch space.
            categorySelector.Setup(0);
        }
    }
}
