// Clean-room implementation of Dpr.UI.BoxTextSelector.OnRequiredItemData(IUIButton), written only from
// the clean-room batch 7 spec and its interface.

namespace Dpr.UI
{
    public partial class BoxTextSelector
    {
        /// <summary>Fills a pooled BoxWallPaperItem from the _selectItems entry at the button's index.</summary>
        private void OnRequiredItemData(global::Dpr.UI.IUIButton button)
        {
            global::Dpr.UI.BoxWallPaperItem item = button as global::Dpr.UI.BoxWallPaperItem;
            if (item == null) // Unity equality (destroyed counts as null)
            {
                return;
            }

            int index = button.GetIndex();
            global::Dpr.UI.BoxWindow.SearchItemData entry = _selectItems[index];

            if (_searchType == global::Dpr.UI.BoxWindow.SearchType.Mark)
            {
                // Failed parse -> 0; the success flag is ignored.
                int color;
                int.TryParse(entry.Label, out color);
                item.Initialize(index, entry.MarkSprite, (global::Pml.PokePara.BoxMarkColor)color);
                return;
            }

            item.Initialize(index, entry.Label, entry.IsEnable);
            if (_searchType == global::Dpr.UI.BoxWindow.SearchType.Pokemon && _currentDepth == 0)
            {
                item.SetPokemonIcon(entry.MarkSprite);
            }
        }
    }
}
