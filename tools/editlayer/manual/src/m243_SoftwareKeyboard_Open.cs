// MANUAL (edit layer, ours): the name keyboard while connected to other players. SoftwareKeyboard.Open then opens it from a second
// thread and holds the main thread until the text is there. Lustre's keyboard is drawn by the game itself, so waiting would stop it for
// ever: Open's one question for the connection is wrapped, and the answer is that nobody is connected.
internal static class patch_SoftwareKeyboard_Open_m243
{
	public static bool IsConnect__m243()
	{
		// The console-like dialog is a program of its own and can be waited for.
		return global::PcPlatform.PcSwkbd.NativeDialog && global::Dpr.NetworkUtils.NetworkManager.IsConnect;
	}
}
