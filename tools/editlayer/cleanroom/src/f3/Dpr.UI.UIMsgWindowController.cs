// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.UI.UIMsgWindowController.OpenRawMsgWindow(string, bool, Action, Action), written only from
// the clean-room fast 3 spec and its interface.
// OUR member (Nuzlocke mode); compiled only outside the Switch build.

namespace Dpr.UI
{
    public partial class UIMsgWindowController
    {
#if !SWITCH
        /// <summary>Raw-text twin of OpenMsgWindow: shows an already-composed text in the bag window, styled like the bag's standard message.</summary>
        public void OpenRawMsgWindow(string text, bool isWait, global::System.Action onFinishedMessage, global::System.Action onCloseWindow)
        {
            // Closes any open window first (runs the previous close callback).
            CloseMsgWindow();

            msgWindowParam.useMsgFile = global::Dpr.Message.MessageManager.Instance.GetMsgFile(global::PcPlatform.PcGameText.Lit(14561));
            msgWindowParam.labelName = string.Empty;
            msgWindowParam.labelIndex = -1;
            // The model stays in the reused param after this window closes; a later label name wins over it (kept, no reset).
            msgWindowParam.textDataModel = global::Nuzlocke.NzText.Model(msgWindowParam.useMsgFile, global::PcPlatform.PcGameText.Lit(17643), text);
            msgWindowParam.bBatchDisplay = false;
            msgWindowParam.wndAnchorPos = windowAnchorPosition;
            msgWindowParam.onFinishedShowAllMessage = onFinishedMessage;

            onCloseMsgWindow = onCloseWindow;
            msgWindow = global::Dpr.MsgWindow.MsgWindowManager.OpenMsg(msgWindowParam);
            isWaitMsgWindow = isWait;
        }
#endif
    }
}
