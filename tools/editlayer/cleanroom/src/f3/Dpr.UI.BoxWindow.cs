// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.UI.BoxWindow.SetRawMessage(string, Action, Action) and
// Dpr.UI.BoxWindow.NzWithdrawRefused(NaviParam.ItemType, NaviParam.ItemType), written only from
// the clean-room fast 3 spec,NzWithdrawRefused}.spec.md and its interface.
// OUR members (Nuzlocke mode); compiled only outside the Switch build.

namespace Dpr.UI
{
    public partial class BoxWindow
    {
#if !SWITCH
        /// <summary>Shows an already-composed text in the box message window, styled like the box's standard message.</summary>
        private void SetRawMessage(string text, global::System.Action onClose, global::System.Action onShow)
        {
            // Always a fresh parameter set; the shared _messageParam is neither read nor changed.
            global::Dpr.MsgWindow.MsgWindowParam param = new global::Dpr.MsgWindow.MsgWindowParam();
            param.useMsgFile = global::Dpr.Message.MessageManager.Instance.GetMsgFile(BoxMsgFileName);
            // labelName / labelIndex keep their defaults (empty, -1) so the window shows the model.
            param.textDataModel = global::Nuzlocke.NzText.Model(param.useMsgFile, global::PcPlatform.PcGameText.Lit(3421), text);
            // Closable by input only when no onShow was given.
            param.inputCloseEnabled = onShow == null;
            param.onFinishedCloseWindow = () =>
            {
                _messageWindow = null;
                onClose?.Invoke();
            };
            param.onFinishedShowAllMessage = () =>
            {
                onShow?.Invoke();
            };
            // isNetwork / showLoadingIcon left at their defaults.

            _messageWindow = global::Dpr.MsgWindow.MsgWindowManager.OpenMsg(param);
            _currentMsgID = string.Empty;
        }

        /// <summary>
        /// Nuzlocke check for a single carried Pokemon being dropped: true = handled here (revive offer or refusal),
        /// the move must not happen; false = carry on with the game's normal move.
        /// </summary>
        private bool NzWithdrawRefused(global::Dpr.UI.BoxWindow.NaviParam.ItemType fromType, global::Dpr.UI.BoxWindow.NaviParam.ItemType toType)
        {
            int tray;
            int pos;
            int replacing;

            if (fromType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
            {
                if (toType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
                {
                    return false; // party to party: not a withdrawal
                }

                global::Dpr.UI.BoxItem targetItem = GetNaviItem(_navigator);
                if (targetItem == null || targetItem.pokemonParam == null)
                {
                    return false; // nothing comes back into the party
                }

                tray = _boxTray.Param.paramIndex;
                pos = ((global::Dpr.UI.BoxWindow.NaviParam)_navigator.userParam).index;
                replacing = ((global::Dpr.UI.BoxWindow.NaviParam)_fromNavigator.userParam).index;
            }
            else
            {
                if (toType != global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
                {
                    return false;
                }

                tray = _fromTrayIndex;
                pos = ((global::Dpr.UI.BoxWindow.NaviParam)_fromNavigator.userParam).index;
                global::Dpr.UI.BoxItem targetItem = GetNaviItem(_navigator);
                replacing = (targetItem != null && targetItem.pokemonParam != null)
                    ? ((global::Dpr.UI.BoxWindow.NaviParam)_navigator.userParam).index
                    : -1;
            }

            global::Pml.PokePara.PokemonParam boxMon = global::Dpr.Box.BoxPokemonWork.GetPokemon(tray, pos);
            if (boxMon == null || boxMon.IsNull())
            {
                return false;
            }

            if (global::Nuzlocke.NzUi.CanReviveFromBox(boxMon))
            {
                // Work on a copy; the name is taken before anything else (also used in the "is back" note).
                global::Pml.PokePara.PokemonParam copy = new global::Pml.PokePara.PokemonParam(boxMon);
                string name = global::Nuzlocke.NzRules.SpeciesNick(copy);

                RestoreSelect(false, true, true, null, null);

                SetRawMessage(name + " is dead. Use a revive to bring it back? (" + global::Nuzlocke.NzRun.RevivesLeft + " left)", null, () =>
                {
                    OpenYesNoContextMenu((global::Dpr.UI.ContextMenuItem menuItem) =>
                    {
                        if (_messageWindow != null)
                        {
                            _messageWindow.CloseWindow();
                        }
                        _messageWindow = null;

                        if (menuItem.param.menuId != global::ContextMenuID.BOX_YES)
                        {
                            return true;
                        }

                        global::Nuzlocke.NzField.Revive(copy);
                        global::Dpr.Box.BoxPokemonWork.UpdatePokemon(copy, tray, pos);
                        ApplyTray(true);
                        SetRawMessage(name + " is back! You can move it now.", null, null);
                        return true;
                    }, null, 1); // cursor on the second entry (No)
                });
                return true;
            }

            string refusal = global::Nuzlocke.NzUi.WithdrawRefusal(boxMon, replacing);
            if (refusal == null)
            {
                return false; // allowed
            }

            global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_BEEP, null);
            SetRawMessage(refusal, null, null);
            RestoreSelect(false, true, true, null, null);
            return true;
        }
#endif
    }
}
