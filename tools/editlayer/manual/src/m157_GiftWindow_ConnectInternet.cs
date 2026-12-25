// CARRIES: Dpr.UI.GiftWindow::ConnectInternet(Boolean)
// MANUAL (edit layer, ours - PC: no console network-error applet): GiftWindow.ConnectInternet - in the callback of CallInternetGo
// a failure with an error shows the game's own "problem receiving the gift" message and then the main menu; without an error (a
// "no" to connecting) the main menu comes back at once, as shipped. The generated callback (b__2 of the iterator's closure, named
// by key) has ShowMainMenuWindow inlined: a before_call_skip at that copy's first statement (Hide #0 of 7) with the callback's
// error type and the captured "done" flag (by ref). With an error: our message, the flag set, return; nothing follows in the
// callback. (The generated callback names the error type result, from the metadata.)
namespace Dpr.UI {
internal partial class patch_GiftWindow : global::Dpr.UI.GiftWindow
{
	public static bool Error__m157(global::Dpr.UI.GiftWindow self, global::Dpr.NetworkUtils.SessionErrorType errorType, ref bool isEnd)
	{
		if (errorType == global::Dpr.NetworkUtils.SessionErrorType.None) return false;
		self.ShowErrorWindow(global::PcPlatform.PcGameText.Lit(17505), window => self.ShowMainMenuWindow());
		isEnd = true;
		return true;
	}
}
}
