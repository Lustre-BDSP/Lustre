// Clean-room implementation of Dpr.UI.HallOfFameWindow.SetupItems(), written only from
// the clean-room batch 4 spec and its interface.

namespace Dpr.UI
{
    public partial class HallOfFameWindow
    {
        /// <summary>Fills the item slots with the shown record's team and hides the unused slots.</summary>
        private void SetupItems()
        {
            // Shared by both phases.
            int index = 0;

            if (_params.Count >= 1)
            {
                HallOfFameWindow.HallOfFameParam param = _params[_paramIndex];
                param.items.Clear();

                while (index < contentRoot.childCount)
                {
                    // All three reads happen before the stop test.
                    var pokemonData = param.record.pokemon[index];
                    var renameData = param.rename_record.pokemon[index];
                    var addPokemon = param.add_record.member[index];

                    if (pokemonData.monsno == 0)
                    {
                        break;
                    }

                    HallOfFameItem item = contentRoot.GetChild(index).GetComponent<HallOfFameItem>();
                    item.gameObject.SetActive(true);
                    item.Setup(pokemonData, renameData, addPokemon);
                    param.items.Add(item);
                    index++;
                }

                SetSelectIndex(0, true);
                _infoType = 0;
            }

            while (index < contentRoot.childCount)
            {
                contentRoot.GetChild(index).gameObject.SetActive(false);
                index++;
            }
        }
    }
}
