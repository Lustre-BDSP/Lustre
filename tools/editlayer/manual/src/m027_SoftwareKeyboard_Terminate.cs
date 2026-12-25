namespace Dpr.UI
{
    internal static partial class patch_SoftwareKeyboard
    {
        /// <summary>Shuts the keyboard service down when the game quits. May be called again.</summary>
        public static void Terminate__m027()
        {
            // Ask the helper thread to end; Thread.Abort throws in today's .NET.
            if (global::Dpr.UI.SoftwareKeyboard._threadParam != null)
            {
                // Remove reads the static field itself, so clear it only afterwards.
                global::Dpr.UI.SoftwareKeyboard._threadParam.Remove();
                global::Dpr.UI.SoftwareKeyboard._threadParam = null;
            }

            global::nn.swkbd.Swkbd.Destroy(ref global::Dpr.UI.SoftwareKeyboard._showKeyboardArg);
            global::Dpr.UI.SoftwareKeyboard._isInitialized = false;
        }
    }
}
