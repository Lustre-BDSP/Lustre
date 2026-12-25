// Clean-room implementation of the coroutine Dpr.Battle.View.Systems.BattleViewUISystem.CloseMenuUICoroutine<T>, written only
// from the clean-room batch 5 spec and
// its interface.
// A C# iterator method; replaces the compiler state machine <CloseMenuUICoroutine>d__218<T> and its closure classes
// <>c__DisplayClass218_0<T> / <>c__DisplayClass218_1<T> (now ordinary lambdas).

namespace Dpr.Battle.View.Systems
{
    public sealed partial class BattleViewUISystem
    {
        /// <summary>Force-closes the battle menu UI: each frame, close windows in the way until the T menu window is found and hooked.</summary>
        private System.Collections.IEnumerator CloseMenuUICoroutine<T>(System.Action<T> closeProc, bool isMenuShow = true) where T : global::Dpr.UI.UIWindow
        {
            global::Dpr.UI.UIWindow result = null;

            // One handler delegate per coroutine run, created on first use.
            UnityEngine.Events.UnityAction<global::Dpr.UI.UIWindow> onMenuClosed = null;

            // UnityEngine.Object equality: a found window destroyed meanwhile counts as null again (shipped quirk, kept).
            while (result == null)
            {
                // C# type test on the field, every pass.
                if (_uiWindow is T)
                {
                    for (int i = global::Dpr.UI.UIManager.Instance.GetUIWindowCount() - 1; i >= 0; i--)
                    {
                        global::Dpr.UI.UIWindow window = global::Dpr.UI.UIManager.Instance.GetUIWindowByIndex(i);
                        if (!(window != null))
                        {
                            continue;
                        }

                        if (window.IsClosing)
                        {
                            break;
                        }

                        if (window is T menuWindow)
                        {
                            if (onMenuClosed == null)
                            {
                                onMenuClosed = _ =>
                                {
                                    global::Dpr.UI.UIManager.Instance.FadeoutBlurBg(0.5f, null);
                                    if (isMenuShow)
                                    {
                                        Show(false);
                                    }
                                };
                            }

                            menuWindow.onClosed += onMenuClosed;

                            if (closeProc != null)
                            {
                                closeProc(menuWindow);
                            }

                            // The scan goes on; result ends as the lowest-index T.
                            result = menuWindow;
                        }
                        else if (window is global::Dpr.UI.PokemonStatusWindow statusWindow)
                        {
                            // onClosed is read at callback time and invoked without a null check (shipped).
                            statusWindow.Close(w => statusWindow.onClosed(w), global::UIWindowID.POKEMON_BATTLE);
                        }
                        else if (window is global::Dpr.UI.ContextMenuWindow contextMenuWindow)
                        {
                            contextMenuWindow.Close(null);
                        }
                    }
                }

                // Every pass waits one frame.
                yield return null;
            }

            _coCloseMenuUI = null;
        }
    }
}
