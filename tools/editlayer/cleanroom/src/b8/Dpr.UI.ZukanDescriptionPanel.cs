// Clean-room implementation of Dpr.UI.ZukanDescriptionPanel.MoveZukanInfoSelect(int) and .UpdateLanguageButtons(), written only
// from the clean-room batch 8 spec,
// the clean-room batch 8 spec and its interface.

namespace Dpr.UI
{
    public partial class ZukanDescriptionPanel
    {
        /// <summary>Fewer than 2 entries: false. Else moves the shown entry through IndexSelector; on a move: arrow tween, Set, model view; reports the move.</summary>
        public bool MoveZukanInfoSelect(int addValue)
        {
            // Shipped gate, before everything else: fewer than 2 entries -> false, the selector is not asked to move
            // (a null zukanInfos throws here, before the selector is touched).
            if (zukanInfos.Length < 2)
            {
                return false;
            }

            if (!zukanInfoIndexSelector.Move(addValue))
            {
                return false;
            }

            if (addValue < 0)
            {
                global::Dpr.UI.UITweener.PlayArrowTween(arrowUpRectTransform, global::Dpr.UI.UITweener.ArrowDirection.Up);
            }
            else
            {
                global::Dpr.UI.UITweener.PlayArrowTween(arrowDownRectTransform, global::Dpr.UI.UITweener.ArrowDirection.Down);
            }

            Set(zukanInfos[zukanInfoIndexSelector.CurrentIndex], true);
            SetModelView(CurrentZukanInfo.GetCurrentPokemonParam(), true);
            return true;
        }

        /// <summary>Shows only the language buttons with entry text for the current species; selector on the global language.</summary>
        private void UpdateLanguageButtons()
        {
            global::Pml.MonsNo monsNo = CurrentZukanInfo.MonsNo;
            for (int i = 0; i < languageButtonSelector.GetButtonCount(); i++)
            {
                global::Dpr.UI.ZukanLanguageButton button = languageButtonSelector.GetButton(i) as global::Dpr.UI.ZukanLanguageButton;
                button.SetIndex(i);
                button.SetActive(global::ZukanWork.IsLangFlag((uint)monsNo, button.LangId));
            }

            languageButtonSelector.Setup(global::ZukanWork.SelectLanguageIndex);
        }
    }
}
