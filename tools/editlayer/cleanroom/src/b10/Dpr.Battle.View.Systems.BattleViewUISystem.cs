// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of two iterators of Dpr.Battle.View.Systems.BattleViewUISystem (MessageWindowCoroutine,
// CloseMenuUICoroutine<T>), written only from the clean-room batch 10 spec and
// its interface.
// Ours: auto-advance text (PcPlatform.PcQolOptions, compiled when not SWITCH) and, under PC_UNLOCKED_FPS, the afterglow count
// in 30 Hz logic ticks (PcPlatform.PcFrameClock.Ticks).

namespace Dpr.Battle.View.Systems
{
    public sealed partial class BattleViewUISystem
    {
        /// <summary>Battle message pump: shows queued messages, moves key-wait pages on, closes finished messages, ends when idle.</summary>
        private global::System.Collections.IEnumerator MessageWindowCoroutine()
        {
            // Shipped quirk: hides the MOVE list but tests the ACTION list's animation state.
            if (_wazaList.IsShow)
            {
                _wazaList.Hide(false, null);
            }
            if (_actionList.animationState == global::Dpr.Battle.View.UI.BattleViewUICanvasBase.BattleUIAnimationState.Opened)
            {
                ShowActionListOnly(false);
            }
            if (IsOpenedStatus())
            {
                SwitchShowStatusWindows(false);
            }
            yield return null;

            while (IsOpenMessage() || _messagePramQueue.Count > 0)
            {
                if (IsOpenMessage())
                {
                    global::Dpr.MsgWindow.MsgWindowDataModel.MsgWindowState state =
                        global::Dpr.MsgWindow.MsgWindowManager.Instance.MsgWindow.MsgState;

                    if (state == global::Dpr.MsgWindow.MsgWindowDataModel.MsgWindowState.Keywait)
                    {
                        if (!_showParam.IsKeyWait)
                        {
                            yield return new global::UnityEngine.WaitForSeconds(0.4f);
                            global::Dpr.MsgWindow.MsgWindowManager.Instance.MsgWindow.MoveNextPage();
                        }
                        yield return new global::UnityEngine.WaitUntil(
                            () => global::Dpr.MsgWindow.MsgWindowManager.Instance.MsgWindow.MsgState
                                  != global::Dpr.MsgWindow.MsgWindowDataModel.MsgWindowState.Keywait);
                    }
                    else if (state == global::Dpr.MsgWindow.MsgWindowDataModel.MsgWindowState.FinishedShowMessage)
                    {
                        if (!_isMsgEnd)
                        {
                            _isMsgEnd = true;
                            _msgTimer = _msgTimeOut;
                        }
                        else
                        {
                            _msgTimer -= global::UnityEngine.Time.deltaTime;
                        }

                        if (_endMsgAction != null)
                        {
                            _endMsgAction();
                            _endMsgAction = null; // cleared only after the call
                        }

                        if (_isMessageSleep)
                        {
                            // Shipped quirk: the timeout only logs and clears the flag; the message is not closed here.
                            if (_msgTimer <= 0f)
                            {
                                global::UnityEngine.Debug.LogWarning(global::PcPlatform.PcGameText.Lit(17436));
                                _isMessageSleep = false;
                            }
                        }
                        else if (_showParam.IsKeyWait)
                        {
                            if (!global::Dpr.NetworkUtils.NetworkManager.IsShowApplicationErrorDialog())
                            {
                                if (global::Dpr.Battle.View.BtlvInput.GetPush(global::Dpr.UI.UIManager.ButtonA, true)
                                    || global::Dpr.Battle.View.BtlvInput.GetPush(global::Dpr.UI.UIManager.ButtonB, true)
#if !SWITCH
                                    // Ours: auto-advance text option (always false when the option is off).
                                    || global::PcPlatform.PcQolOptions.AutoAdvanceAfter(_msgTimeOut - _msgTimer)
#endif
                                    )
                                {
                                    CloseMessageWindow();
                                }
                            }
                        }
                        else if (_showParam.MsgAfterglow != 255)
                        {
                            if (_showParam.MsgAfterglow > 0)
                            {
#if PC_UNLOCKED_FPS
                                // Ours: lower by the 30 Hz logic ticks of this rendered frame, clamped at 0.
                                _showParam.MsgAfterglow = global::UnityEngine.Mathf.Max(
                                    _showParam.MsgAfterglow - global::PcPlatform.PcFrameClock.Ticks, 0);
#else
                                _showParam.MsgAfterglow--;
#endif
                            }
#if PC_UNLOCKED_FPS
                            else if (global::PcPlatform.PcFrameClock.Ticks > 0) // Ours: close only in a frame with a tick
#else
                            else
#endif
                            {
                                if (global::Dpr.UI.UIManager.Instance.GetCurrentUIWindow<global::Dpr.UI.ContextMenuWindow>() == null)
                                {
                                    CloseMessageWindow();
                                }
                            }
                        }
                    }
                }
                else
                {
                    bool isStatusBusy = false;
                    for (int i = 0; i < _statusWindows.Length; i++)
                    {
                        global::Dpr.Battle.View.UI.BUIStatusWindow statusWindow = _statusWindows[i];
                        if (statusWindow != null && (statusWindow.IsTransition || statusWindow.IsHpBarPlaying))
                        {
                            isStatusBusy = true;
                            break;
                        }
                    }

                    if (!isStatusBusy && _messagePramQueue.Count > 0)
                    {
                        global::System.ValueTuple<global::Dpr.Message.MessageTextParseDataModel, global::Dpr.Battle.View.Systems.MsgShowParam> entry =
                            _messagePramQueue.Dequeue();
                        OpenMessageWindow(entry.Item1, entry.Item2);
                        _isMsgEnd = false;
                    }
                }

                yield return null;
            }

            _coMsgQueue = null;
        }

        /// <summary>Waits until the T menu window is current and in the window stack, then closes it via closeProc (closing status windows / context menus on the way).</summary>
        private global::System.Collections.IEnumerator CloseMenuUICoroutine<T>(global::System.Action<T> closeProc, bool isMenuShow = true)
            where T : global::Dpr.UI.UIWindow
        {
            global::Dpr.UI.UIWindow foundWindow = null;

            // Unity null test: a found window that has since been destroyed counts as none.
            while (foundWindow == null)
            {
                if (_uiWindow is T)
                {
                    for (int i = global::Dpr.UI.UIManager.Instance.GetUIWindowCount() - 1; i >= 0; i--)
                    {
                        global::Dpr.UI.UIWindow window = global::Dpr.UI.UIManager.Instance.GetUIWindowByIndex(i);
                        if (window == null)
                        {
                            continue;
                        }
                        if (window.IsClosing)
                        {
                            break;
                        }

                        // Shipped quirk: the walk does not stop at the T window.
                        if (window is T menuWindow)
                        {
                            window.onClosed += (global::Dpr.UI.UIWindow _) =>
                            {
                                global::Dpr.UI.UIManager.Instance.FadeoutBlurBg(0.5f, null);
                                if (isMenuShow)
                                {
                                    Show(false);
                                }
                            };
                            if (closeProc != null)
                            {
                                closeProc(menuWindow);
                            }
                            foundWindow = window;
                        }
                        else if (window is global::Dpr.UI.PokemonStatusWindow statusWindow)
                        {
                            // Forwards the close to whoever listens on the status window.
                            statusWindow.Close(closedWindow => statusWindow.onClosed.Invoke(closedWindow), global::UIWindowID.POKEMON_BATTLE);
                        }
                        else if (window is global::Dpr.UI.ContextMenuWindow contextMenuWindow)
                        {
                            contextMenuWindow.Close(null);
                        }
                    }
                }

                yield return null;
            }

            _coCloseMenuUI = null;
        }
    }
}
