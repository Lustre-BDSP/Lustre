// MANUAL (edit layer, ours - uDPRE 0.5.15 Nuzlocke, off by default): UIBag.OnPokemonPartyClickedToEquipItem - after the egg test,
// the Nuzlocke rules may refuse the item (NzUi.GiveRefusal) with a message of their own. The close callback the message needs is
// a local stored twice, so a hook cannot get it; but every message of the generated method goes through ONE OpenMsgWindow call
// that takes it as an argument.
// - a condition hook on the egg test (anchored on GetItem, the first call of its other side) also takes the refusal as a yes; the
//   refusal is asked only when the Pokemon is not an egg, and its text is kept for the call below;
// - a wrap of that one OpenMsgWindow call shows the kept text with the same close callback; without one it is the original call.
//   The kept text is cleared at every test and that path goes straight to the call, so no other message can pick it up.
namespace Dpr.UI {
internal static class patch_UIBag_m125
{
	static string pending;

	public static bool Refuse__m125(global::Dpr.UI.UIBag self, global::Dpr.UI.PokemonPartyItem pokemonPartyItem, int index, bool __cond)
	{
		pending = null;
		if (__cond) return true;
		pending = global::Nuzlocke.NzUi.GiveRefusal();
		return pending != null;
	}
	public static void Open__m125(global::Dpr.UI.UIMsgWindowController ctrl, global::Dpr.UI.UIMsgWindowController.MessageFileType type, string label, bool isWait, bool isBatchDisplay, global::System.Action onFinishedMessage, global::System.Action onCloseWindow)
	{
		string text = pending;
		pending = null;
		if (text != null) { ctrl.OpenRawMsgWindow(text, true, null, onCloseWindow); return; }
		ctrl.OpenMsgWindow(type, label, isWait, isBatchDisplay, onFinishedMessage, onCloseWindow);
	}
}
}
