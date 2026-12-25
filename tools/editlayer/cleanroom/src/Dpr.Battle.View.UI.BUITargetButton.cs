// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 2, batch 2). Written from specs/Dpr.Battle.View.UI.BUITargetButton.SetPokemon.spec.md and
// interface/Dpr.Battle.View.UI.BUITargetButton.interface.md only.
using Dpr.Battle.Logic;

namespace Dpr.Battle.View.UI
{
    public partial class BUITargetButton
    {
        private void SetPokemon(BTL_POKEPARAM btlParam, bool isPlayerSide)
        {
            _text.gameObject.SetActive(true);
            _pokeIcon.gameObject.SetActive(true);
            _sexIcon.gameObject.SetActive(true);
            _canvasGroup.alpha = 1f;

            // Label (shows an Illusion disguise).
            Text = BattleStr.Instance.GetFormatUIPokeName(global::PcPlatform.PcGameText.Lit(3071), btlParam.GetID());

            if (_pokeIcon.itemIcon != null)
                _pokeIcon.itemIcon.SetActive(false);

            // Item decided from the real Pokemon.
            global::Pml.ItemNo item = isPlayerSide ? (global::Pml.ItemNo)btlParam.GetItem() : global::Pml.ItemNo.DUMMY_DATA;

            // Ours: icon and sex mark show the Pokemon an Illusion user appears as.
            BTL_POKEPARAM shown = btlParam;
            if (btlParam.IsFakeEnable())
            {
                var viewCore = BattleViewCore.Instance;
                if (viewCore != null)
                {
                    var viewSystem = viewCore.ViewSystem;
                    if (viewSystem != null)
                    {
                        var container = viewSystem.GetBattleContainer();
                        if (container != null)
                        {
                            var appearance = container.GetViewSrcPokeParam(btlParam.GetID());
                            if (appearance != null)
                                shown = appearance;
                        }
                    }
                }
            }

            _pokeIcon.Load(shown.GetSrcData(), item);
            BattleViewCore.Instance.UISystem.SetSexIcon((global::Pml.Sex)shown.GetValue(BTL_POKEPARAM.ValueID.BPP_SEX), _sexIcon);
        }
    }
}
