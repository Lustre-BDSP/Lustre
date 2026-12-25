// Dpr.UI.SoftwareKeyboard::Open(Param,Func`3,UnityAction`2) (entry_skip, ours): entry_skip.
namespace Dpr.UI {
internal static partial class patch_SoftwareKeyboard
{
	// Refuses a second text while the in-game keyboard is open for another one. Everything else is left to the game: it opens the
	// keyboard without its second thread, because m243 tells it that nobody is connected.
	public static bool Open__h0_280(global::Dpr.UI.SoftwareKeyboard.Param param, global::System.Func<string, global::Dpr.UI.SoftwareKeyboard.ErrorState, global::System.ValueTuple<bool, string>> onInputCheck, global::UnityEngine.Events.UnityAction<bool, string> onComplete, out bool __result)
	{
		__result = false;
		if (PcPlatform.PcSwkbd.NativeDialog || !PcPlatform.PcTextInput.IsOpen || PcPlatform.PcTextInput.IsInline)
			return false;
		onComplete?.Invoke(false, param?.text ?? string.Empty);
		return true;
	}
}
}
