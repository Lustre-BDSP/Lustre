// MANUAL (edit layer, ours): the contest's pages (which Pokemon, move, Ball Capsule, outfit) - the pointer (a tap, the mouse) selects
// the entry it is over, before the page looks at its buttons. Without it a tap on an entry did nothing. These pages show the selected
// entry and take it without a question, so with touch the first tap on another entry selects it and the next one takes it
// (PcMouseHover.TapSelects).
namespace Dpr.UI {
// UIWindow.IsActiveMessageWindow (protected): the window's own message has the input
internal static class MessageOpen_m251
{
	internal static bool In(global::Dpr.UI.UIWindow window)
	{
		var message = window._messageWindow;
		return message != null && message.MsgState != 0 && message.IsEnabledCloseSelf;
	}
}
internal static class patch_ContestPages_m251
{
	static void Select(global::Dpr.UI.UIScrollView list)
	{
		if (!list.PcHoverSelect())
			return;
		global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_SELECT, null);
		global::PcPlatform.PcMouseHover.TapSelects();
	}
	public static void Pokemon__m251(global::Dpr.UI.UIContPokeSelect self, float deltaTime)
	{
		if (!global::PcPlatform.PcMouseHover.HoverDue || global::PcPlatform.PcMouseUi.CurrentWindow != self || self._bInputed || self.msgWindowPtr != null && self.msgWindowPtr.IsOpen)
			return;
		int over = global::PcPlatform.PcMouseHover.Index(self._uiPokeParty._activeItems);
		if (over < 0 || !self._uiPokeParty.SetSelectIndex(over, false))
			return;
		global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_SELECT, null);
		global::PcPlatform.PcMouseHover.TapSelects();
	}
	public static void Move__m251(global::Dpr.UI.UIContWazaSelect self, float deltaTime)
	{
		if (global::PcPlatform.PcMouseUi.CurrentWindow == self && !self._bInputed)
			Select(self._wazaPanel.wazaScrollView);
	}
	public static void Capsule__m251(global::Dpr.UI.UIContCapsuleSelect self, float deltaTime)
	{
		if (global::PcPlatform.PcMouseUi.CurrentWindow == self)
			Select(self._capsuleScrollView);
	}
	public static void Outfit__m251(global::Dpr.UI.UIContBoutique self, float deltaTime)
	{
		if (global::PcPlatform.PcMouseUi.CurrentWindow == self && !self._bIsSelected && !MessageOpen_m251.In(self))
			Select(self._itemListScrollView);
	}
}
}
