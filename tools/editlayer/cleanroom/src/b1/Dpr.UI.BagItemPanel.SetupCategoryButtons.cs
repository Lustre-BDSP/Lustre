// Clean-room implementation of Dpr.UI.BagItemPanel.SetupCategoryButtons(int, CategoryType[]), written only from
// the clean-room batch 1 spec and its interface.

namespace Dpr.UI
{
    public partial class BagItemPanel
    {
        /// <summary>
        /// Wires, numbers, enables and marks the bag's category tab buttons, then selects <paramref name="selectIndex"/>.
        /// <paramref name="activeCategoryTypes"/> = the usable categories; null = all.
        /// </summary>
        private void SetupCategoryButtons(int selectIndex, global::Dpr.Item.ItemInfo.CategoryType[] activeCategoryTypes = null)
        {
            // Two fresh delegates per call.
            categoryButtonSelector.Initialize(
                new System.Action<global::Dpr.UI.IUIButton>(OnSelectCategoryButton),
                new System.Action<global::Dpr.UI.IUIButton>(OnUnSelectCategoryButton));

            // The count is asked again before every iteration.
            for (int i = 0; i < categoryButtonSelector.GetButtonCount(); i++)
            {
                global::Dpr.UI.BagCategoryButton button = categoryButtonSelector.GetButton(i) as global::Dpr.UI.BagCategoryButton;
                button.SetIndex(i);
                button.SetActive(activeCategoryTypes == null
                                 || System.Array.IndexOf(activeCategoryTypes, (global::Dpr.Item.ItemInfo.CategoryType)button.Id) != -1);
                button.SetNewIconEnable(global::ItemWork.IsIncludeNewItem((global::Dpr.Item.ItemInfo.CategoryType)button.Id));
            }

            categoryButtonSelector.Setup(selectIndex);
        }
    }
}
