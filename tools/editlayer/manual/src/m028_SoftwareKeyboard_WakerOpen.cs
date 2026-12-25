// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 b9ab344eb88820a9e79c774baec442a269cf12ac80a6bcd236ca026b53a22a36
namespace Dpr.UI
{
    internal static partial class patch_SoftwareKeyboard
    {
        /// <summary>
        /// Body of the helper thread that opens the keyboard, so that the caller need not wait for the player.
        /// </summary>
        /// <param name="obj">The ThreadParam that belongs to this thread.</param>
        public static void WakerOpen__m028(object obj)
        {
            var param = (global::Dpr.UI.SoftwareKeyboard.ThreadParam)obj;
            global::System.Threading.AutoResetEvent callEvent = param.callEvent;

            // The event is released soon after stop is set, also while a keyboard is open. So look at stop before each wait.
            while (!param.stop)
            {
                try
                {
                    callEvent.WaitOne();
                }
                catch (global::System.ObjectDisposedException)
                {
                    return; // told to end between the look at stop and the wait
                }

                if (param.stop)
                    return;

                global::Dpr.UI.SoftwareKeyboard.OpenInternal(); // returns when the player is done
                param.isActived = false;
            }
        }
    }
}
