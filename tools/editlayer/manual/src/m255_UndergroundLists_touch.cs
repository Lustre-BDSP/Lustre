// MANUAL (edit layer, ours): the Underground's lists (its bag, the traders' buying and selling) - the pointer (a tap, the mouse)
// selects the item it is over while the list has the input; a click on a tab opens it.
namespace Dpr.UI {
internal static class patch_UndergroundLists_m255
{
	static void Select(global::Dpr.UI.UIScrollView list)
	{
		if (list.PcHoverSelect())
			global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_SELECT, null);
	}
	static bool Tab(global::Dpr.UI.UIButtonSelector tabs, global::UnityEngine.Vector2 point, bool free, uint sound)
	{
		int at = tabs.PcActiveButtonAt(point);
		if (at < 0)
			return false;
		int move = at - tabs.PcCurrentActiveIndex;
		if (!free || move == 0)
			return true;
		tabs.ResumeMoveSelect();
		tabs.MoveSelect(move);
		tabs.ResumeMoveSelect();
		global::Audio.AudioManager.Instance.PlaySe(sound, null);
		return true;
	}
	public static void Bag__m255(global::Dpr.UI.UIBagUG self, float deltaTime)
	{
		if (global::PcPlatform.PcMouseUi.CurrentWindow != self)
			return;
		if (!global::PcPlatform.PcMouseHover.ClicksOf(self))
			global::PcPlatform.PcMouseHover.SetClickHandler(self, point => Tab(self.categorySelector, point, true, global::AK.EVENTS.UI_COMMON_SELECT));
		Select(self.scrollView);
	}
	public static void SellItem__m255(global::Dpr.UI.UISellItemUg self, float deltaTime)
	{
		if (global::PcPlatform.PcMouseUi.CurrentWindow != self)
			return;
		if (!global::PcPlatform.PcMouseHover.ClicksOf(self))
			global::PcPlatform.PcMouseHover.SetClickHandler(self, point => Tab(self.categorySelector, point, self.state == global::Dpr.UI.UISellItemUg.MenuState.SelectItem, global::AK.EVENTS.UI_BAG_CATEGORY));
		if (self.state == global::Dpr.UI.UISellItemUg.MenuState.SelectItem)
			Select(self.scrollView);
	}
	public static void SellUgItem__m255(global::Dpr.UI.UISellUgItem self, float deltaTime)
	{
		if (global::PcPlatform.PcMouseUi.CurrentWindow == self && self.state == global::Dpr.UI.UISellUgItem.MenuState.SelectItem)
			Select(self.scrollView);
	}
	public static void Shop__m255(global::Dpr.UI.UIShopUg self, float deltaTime)
	{
		if (global::PcPlatform.PcMouseUi.CurrentWindow == self && self.state == global::Dpr.UI.UIShopUg.MenuState.SelectItem && !self.msgWindow.IsOpen)
			Select(self._itemListScrollView);
	}
}
}
