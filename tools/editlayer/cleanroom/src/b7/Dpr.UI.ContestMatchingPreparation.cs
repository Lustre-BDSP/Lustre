// Clean-room implementation of Dpr.UI.ContestMatchingPreparation.ForceCloseUIWindow(), written only from
// the clean-room batch 7 spec and
// its interface.

namespace Dpr.UI
{
    public partial class ContestMatchingPreparation
    {
        /// <summary>Closes the open contest window without its close callback, then forgets it.</summary>
        private void ForceCloseUIWindow()
        {
            // Plain reference test (interface-typed field).
            if (nowOpenWindow == null)
            {
                return;
            }

            // Callback cleared BEFORE CloseWindow.
            global::Dpr.UI.UIWindow window = nowOpenWindow as global::Dpr.UI.UIWindow;
            if (!ReferenceEquals(window, null))
            {
                window.onClosed = null;
            }

            if (nowOpenWindow.IsOpen)
            {
                nowOpenWindow.CloseWindow();
            }

            nowOpenWindow = null;
        }
    }
}
