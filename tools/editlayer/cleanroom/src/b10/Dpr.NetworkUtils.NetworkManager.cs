// Clean-room implementation (batch 10, c2) from specs/Dpr.NetworkUtils.NetworkManager.OpenErrorDialog.spec.md and
// specs/Dpr.NetworkUtils.NetworkManager.<>c__DisplayClass39_0.<DoStartSession>b__0.spec.md only.
namespace Dpr.NetworkUtils
{
    public partial class NetworkManager
    {
        private void OpenErrorDialog(uint errorCode, global::System.Action<global::Dpr.NetworkUtils.ErrorAppletResult> onCloseWindow)
        {
            if (!networkErrorDialogTable.TryGetValue((int)errorCode, out global::XLSXContent.NetworkData.SheetErrorDialogInfo dialogData))
            {
                EmitSessionErrorLog(global::Dpr.NetworkUtils.SessionErrorType.Error_NotFoundErrorCode);
                appletResult.errorLevel = global::Dpr.NetworkUtils.ErrorLevelID.None;
                if (onCloseWindow != null)
                {
                    onCloseWindow(appletResult);
                }
                return;
            }

#if !SWITCH
            // Ours: the error level this call's window was opened with, handed back when it closes
            // (another OpenErrorDialog may have overwritten the shared appletResult meanwhile).
            global::Dpr.NetworkUtils.ErrorLevelID windowErrorLevel = (global::Dpr.NetworkUtils.ErrorLevelID)dialogData.errorLevel;
#endif

            // Close handler (window onClosed): shared by both window kinds (shipped compiled one copy per kind).
            void OnDialogClosed(global::Dpr.UI.UIWindow closedWindow)
            {
#if !SWITCH
                appletResult.errorLevel = windowErrorLevel;
#endif
                // Shipped: the callback runs before the open count is decreased.
                if (onCloseWindow != null)
                {
                    onCloseWindow(appletResult);
                }
                systemErrorDialogOpenCount = global::UnityEngine.Mathf.Max(systemErrorDialogOpenCount - 1, 0);
                if (systemErrorDialogOpenCount == 0)
                {
                    systemErrorDialogCode = global::Dpr.NetworkUtils.ErrorCodeID.NUM;
                }
            }

            // Title setter: shipped in-game dialogs show only the TITLE message.
            void SetDialogTitle(global::Dpr.UI.UIText uiText)
            {
                uiText.text = GetErrorMessage(dialogData.useTitleMsbtName, dialogData.useTitleLabelName);
            }

            switch ((global::Dpr.NetworkUtils.ErrorViewType)dialogData.viewType)
            {
                case global::Dpr.NetworkUtils.ErrorViewType.Applet:
                {
                    appletResult.errorLevel = (global::Dpr.NetworkUtils.ErrorLevelID)dialogData.errorLevel;
                    string langCode = global::Dpr.NetworkUtils.NetworkConstants.LANG_CODE_TABLE[(int)global::Dpr.Message.MessageManager.Instance.UserLanguageID];
                    string title = GetErrorMessage(dialogData.useTitleMsbtName, dialogData.useTitleLabelName);
                    string detail = GetErrorMessage(dialogData.useDetailMsbtName, dialogData.useDetailLabelName);
                    global::INL1.IlcaNetBase.ErrorViewerOriginal(errorCode, title, detail, langCode);
                    if (onCloseWindow != null)
                    {
                        onCloseWindow(appletResult);
                    }
                    return;
                }
                case global::Dpr.NetworkUtils.ErrorViewType.SystemWindow:
                {
                    appletResult.errorLevel = (global::Dpr.NetworkUtils.ErrorLevelID)dialogData.errorLevel;
                    global::Dpr.UI.DialogWindow window = global::Dpr.UI.UIManager.Instance.CreateUIWindow<global::Dpr.UI.DialogWindow>(global::UIWindowID.DIALOG);
                    if (window != null)
                    {
                        systemErrorDialogOpenCount++;
                        systemErrorDialogCode = (global::Dpr.NetworkUtils.ErrorCodeID)errorCode;
                        window.onClosed = OnDialogClosed;
                        window.Open(SetDialogTitle, global::Dpr.NetworkUtils.NetworkConstants.ADD_ERROR_DIALOG_SORT, global::Dpr.UI.UIWindow.WINDOWID_FIELD, true);
                        return;
                    }
                    break;
                }
                case global::Dpr.NetworkUtils.ErrorViewType.FatalError:
                {
                    appletResult.errorLevel = (global::Dpr.NetworkUtils.ErrorLevelID)dialogData.errorLevel;
                    global::Dpr.UI.FatalErrorDialogWindow window = global::Dpr.UI.UIManager.Instance.CreateUIWindow<global::Dpr.UI.FatalErrorDialogWindow>(global::UIWindowID.FATAL_ERROR_DIALOG);
                    if (window != null)
                    {
                        systemErrorDialogOpenCount++;
                        systemErrorDialogCode = (global::Dpr.NetworkUtils.ErrorCodeID)errorCode;
                        window.onClosed = OnDialogClosed;
                        window.Open(SetDialogTitle);
                        return;
                    }
                    break;
                }
            }

            // Other viewType, or the window could not be created (error level already written, open count untouched).
            if (onCloseWindow != null)
            {
                onCloseWindow(appletResult);
            }
        }

        // Named body of the DoStartSession lambda <>c__DisplayClass39_0.<DoStartSession>b__0 (host stays generated).
        // `this` plays the captured <>4__this; the captured onCompleteStartSession is passed in.
        // Host-side call: CallInternetGo(..., (success, result) => DoStartSession_b__0(success, result, onCompleteStartSession), ...)
        private void DoStartSession_b__0(bool success, global::Dpr.NetworkUtils.SessionErrorType result, global::System.Action<global::Dpr.NetworkUtils.StartSessionResult> onCompleteStartSession)
        {
            // Shipped: the message window is reached through the singleton, the session through the captured instance.
            global::Dpr.NetworkUtils.NetworkManager.Instance.showMsgWindow.SetNetworkMode(false);
            if (success)
            {
                sessionConnector.StartSession(networkParam, onCompleteStartSession);
                return;
            }
            if (onCompleteStartSession != null)
            {
                global::Dpr.NetworkUtils.StartSessionResult startSessionResult = default;
                startSessionResult.errorType = result;
                onCompleteStartSession(startSessionResult);
            }
        }
    }
}
