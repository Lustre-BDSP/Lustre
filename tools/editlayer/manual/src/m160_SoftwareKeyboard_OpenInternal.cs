// MANUAL (edit layer, ours): SoftwareKeyboard.OpenInternal - on PC (unless settings.ini swkbd=dialog) the fully built keyboard
// argument goes to PcSwkbd.ShowKeyboardAsync instead of the blocking Swkbd.ShowKeyboard, and the method returns; the result comes
// back on the main thread through _onComplete (OK: the text, clipped to one character less than TextMaxLength; cancel: the
// param's text). Two hooks: the ShowKeyboard call (wrap_call) and the statement after it (before_call_skip at IsSuccess: return
// when the PC keyboard took the call). The dialog path runs our nn layer's PC keyboard (PcSwkbd.ShowKeyboard, blocking), because
// the generated nn wrapper is only a marker.
namespace Dpr.UI {
internal static partial class patch_SoftwareKeyboard
{
	static bool s_pcKeyboardOpened__m160;

	public static global::nn.Result ShowKeyboard__m160(global::System.Text.StringBuilder resultString, global::nn.swkbd.ShowKeyboardArg arg, bool suspendUnityThreads)
	{
		if (global::PcPlatform.PcSwkbd.NativeDialog)
		{
			// swkbd=dialog: what the PC version of ShowKeyboard does (uDPR's nn/swkbd/Swkbd.cs). The generated
			// nn.swkbd.Swkbd.ShowKeyboard is a marker without a body, so calling it threw on every dialog open.
			global::nn.Result r = global::PcPlatform.PcSwkbd.ShowKeyboard(out string text, arg);
			if (r.IsSuccess())
			{
				int max = resultString.Capacity - 1;   // the applet writes UTF-16 + NUL into Capacity * 2 bytes
				resultString.Length = 0;
				resultString.Append(text.Length > max ? text.Substring(0, max) : text);
			}
			return r;
		}
		s_pcKeyboardOpened__m160 = true;
		global::PcPlatform.PcSwkbd.ShowKeyboardAsync(arg, PcKeyboardDone__m160);
		return default(global::nn.Result);
	}

	public static bool PcKeyboardOpened__m160()
	{
		if (!s_pcKeyboardOpened__m160)
			return false;
		s_pcKeyboardOpened__m160 = false;
		return true;
	}

	static void PcKeyboardDone__m160(bool ok, string text)
	{
		if (ok)
			global::Dpr.UI.SoftwareKeyboard._resultText = text != null && text.Length > global::Dpr.UI.SoftwareKeyboard.TextMaxLength - 1
				? text.Substring(0, global::Dpr.UI.SoftwareKeyboard.TextMaxLength - 1) : text;
		else
			global::Dpr.UI.SoftwareKeyboard._resultText = global::Dpr.UI.SoftwareKeyboard._param.text;
		var complete = global::Dpr.UI.SoftwareKeyboard._onComplete;
		global::Dpr.UI.SoftwareKeyboard._onComplete = null;
		global::Dpr.UI.SoftwareKeyboard._onInputCheck = null;
		global::Dpr.UI.SoftwareKeyboard._isMainThreadBlocked = false;
		complete?.Invoke(ok, global::Dpr.UI.SoftwareKeyboard._resultText);
	}
}
}
