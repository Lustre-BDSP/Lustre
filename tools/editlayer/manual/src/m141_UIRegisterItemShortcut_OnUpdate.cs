// MANUAL (edit layer, ours - PC mouse in menus): UIRegisterItemShortcut.OnUpdate - after the message window's early return and
// before the stick tests, the slot under the mouse pointer becomes the selection without being used (a click = A uses / registers
// it). Anchored before the first stick test (IsPushButton #0 of 6). PcMouseHover.Index is -1 without a mouse over a slot, so pad
// play is the original's.
namespace Dpr.UI {
internal static class patch_UIRegisterItemShortcut_m141
{
	public static void Hover__m141(global::Dpr.UI.UIRegisterItemShortcut self, float deltaTime)
	{
		int pcHover = global::PcPlatform.PcMouseHover.Index(self.registerItemButtons);
		if (pcHover >= 0 && pcHover != self.selectIndex)
			self.SetSelectIndex(pcHover);
	}
}
}
