// Clean-room implementation of Dpr.UI.PokemonStatusPanelRibbon.OnSelectItemScrollViewItem(IUIButton), written only from
// the clean-room batch 7 spec and
// its interface.

namespace Dpr.UI
{
    public partial class PokemonStatusPanelRibbon
    {
        /// <summary>Ribbon icon selected: name / description of the ribbon, cursor re-parented onto the icon.</summary>
        private void OnSelectItemScrollViewItem(global::Dpr.UI.IUIButton button)
        {
            if (!button.GetActive())
            {
                return;
            }

            button.Select();

            // Type test; a non-ribbon item gives null and throws on `param` (shipped).
            global::Dpr.UI.PokemonStatusRibbonItem item = button as global::Dpr.UI.PokemonStatusRibbonItem;
            if (item.param == null)
            {
                _name.text = string.Empty;
                _description.text = string.Empty;
                return;
            }

            _selectIndex = item.index;
            _cursor.transform.SetParent(item.transform, false);
            _name.SetupMessage((string)null, item.param.ribbonNo);
            _description.SetupMessage((string)null, item.param.ribbonNo + 100);
        }
    }
}
