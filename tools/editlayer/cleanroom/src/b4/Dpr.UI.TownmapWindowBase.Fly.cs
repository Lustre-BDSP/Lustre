// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.UI.TownmapWindowBase.Fly(Townmap), written only from
// the clean-room batch 4 spec and its interface.
// Own lambdas replace the shipped closure <>c__DisplayClass4_0 (captures: this window and cell).

namespace Dpr.UI
{
    public partial class TownmapWindowBase
    {
        /// <summary>"Fly here": asks "Fly to place?" and flies on Yes, or explains why flying is not possible.</summary>
        protected void Fly(Townmap townmap)
        {
            // 1.-4.
            Audio.AudioManager.Instance.PlaySe(AK.EVENTS.UI_COMMON_DONE, null);
            Townmap.Cell cell = townmap.GetCurrentCell();
            bool isPair = FlagWork.GetSysFlag(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_FLAG_PAIR);
            bool isFly = IsFly(cell);

            // Fly confirmation.
            if (!isPair && isFly)
            {
                _input.inputEnabled = false;
                global::Dpr.Message.MessageWordSetHelper.SetPlaceNameWord(0, GameManager.mapInfo[(int)cell.data.zoneID].FlyingPlaceName);

                // Callback B (created once): menu item clicked; always true.
                System.Func<ContextMenuItem, bool> onMenuClicked = contextMenuItem =>
                {
                    CloseMessageWindow();
                    if (contextMenuItem.param.menuId == ContextMenuID.MAP_FLY_YES)
                    {
                        UIManager.onWazaFly?.Invoke(cell.data.zoneID, cell.data.MapInfoLocatorIndex);
                        UIManager.Instance.CloseXMenu(onClosed_ => Close(onClosed_, (UIWindowID)(-2)));
                    }
                    else
                    {
                        _input.inputEnabled = true;
                    }

                    return true;
                };

                global::Dpr.MsgWindow.MsgWindowParam flyParam = new global::Dpr.MsgWindow.MsgWindowParam();
                flyParam.useMsgFile = global::Dpr.Message.MessageManager.Instance.GetMsgFile(global::PcPlatform.PcGameText.Lit(17198));
                flyParam.labelName = global::PcPlatform.PcGameText.Lit(17199);
                flyParam.inputEnabled = true;
                flyParam.inputCloseEnabled = false;
                flyParam.onFinishedShowAllMessage = () => CreateContextMenuYesNo(onMenuClicked, (ContextMenuWindow.Param)null);
                OpenMessageWindow(flyParam);
                return;
            }

            // Explanatory message. IsLeanFly is evaluated whenever the Fureai limit is off (side-effect free).
            string fileName = null;
            string labelName = null;
            if (!UIManager.Instance.IsFureaiLimit() && UIManager.IsLeanFly() && isPair)
            {
                FieldManager.fwMng.SetPartnerNameToLabel(0);
                fileName = global::PcPlatform.PcGameText.Lit(3427);
                labelName = global::PcPlatform.PcGameText.Lit(17200);
            }
            else if (Townmap.Cell.UseData(cell) && cell.IsFly(false) && cell.IsView())
            {
                fileName = global::PcPlatform.PcGameText.Lit(17201);
                labelName = IsPlayerFly() ? global::PcPlatform.PcGameText.Lit(17202) : global::PcPlatform.PcGameText.Lit(17203);
            }

            if (string.IsNullOrEmpty(fileName))
            {
                return;
            }

            global::Dpr.MsgWindow.MsgWindowParam messageParam = new global::Dpr.MsgWindow.MsgWindowParam();
            messageParam.useMsgFile = global::Dpr.Message.MessageManager.Instance.GetMsgFile(fileName);
            messageParam.labelName = labelName;
            messageParam.inputEnabled = true;
            messageParam.inputCloseEnabled = true;
            messageParam.onFinishedCloseWindow = () => _messageWindow = null;
            OpenMessageWindow(messageParam);
        }
    }
}
