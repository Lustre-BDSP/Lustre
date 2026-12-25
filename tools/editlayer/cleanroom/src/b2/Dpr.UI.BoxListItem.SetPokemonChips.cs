// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.UI.BoxListItem.SetPokemonChips(int, BoxWindow.SEARCH_DATA), written only from
// the clean-room batch 2 spec and its interface.

namespace Dpr.UI
{
    public partial class BoxListItem
    {
        /// <summary>Colours box <paramref name=index/>'s 30 slot chips (body colour, search dimming, empty = transparent).</summary>
        public void SetPokemonChips(int index, global::Dpr.UI.BoxWindow.SEARCH_DATA searchData = null)
        {
            _isSearchActive = searchData is not null && searchData.is_active;

            for (int i = 0; i < global::Dpr.Box.BoxWork.TRAY_POKE_MAX; i++)
            {
                global::Pml.PokePara.PokemonParam pokemon = global::Dpr.Box.BoxPokemonWork.GetPokemon(index, i);
                UnityEngine.Color32 chipColor;

                if (pokemon.IsNull())
                {
                    _isHitSearch[i] = false;
                    chipColor = new UnityEngine.Color32(0, 0, 0, 0);
                }
                else
                {
                    // The personal row is looked up for eggs too; only the parameter read is skipped.
                    global::XLSXContent.PersonalTable.SheetPersonal personal =
                        global::Pml.Personal.PersonalSystem.GetPersonalData(pokemon.GetMonsNo(), pokemon.GetFormNo());
                    int colorType = pokemon.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG)
                        ? 8
                        : (int)global::Pml.Personal.PersonalTableExtensions.GetParam(personal, global::Pml.Personal.ParamID.COLOR);

                    bool isHit = global::Dpr.UI.BoxWindow.IsHitSearchType(pokemon, searchData, index, i);
                    _isHitSearch[i] = isHit;
                    chipColor = isHit
                        ? global::Dpr.UI.UIManager.Instance.GetPokeColor(colorType)
                        : global::Dpr.UI.BoxWindow.DisableIconColor;
                }

                // Color32 -> Color (implicit conversion).
                _pokemonChips[i].color = chipColor;
            }
        }
    }
}
