// MANUAL (edit layer, ours): TvRankingWindow - the pointer (a tap, the mouse) selects in the list that is in use, the rankings or the
// places of the shown one; a click in the other list goes there, as + does.
namespace Dpr.UI {
internal static class patch_TvRankingWindow_m253
{
	public static void OnUpdate__m253(global::Dpr.UI.TvRankingWindow self, float deltaTime)
	{
		if (global::PcPlatform.PcMouseUi.CurrentWindow != self || MessageOpen_m251.In(self) || !self._input.inputEnabled)
			return;
		if (!global::PcPlatform.PcMouseHover.ClicksOf(self))
			global::PcPlatform.PcMouseHover.SetClickHandler(self, point => Other(self, point));
		if (!global::PcPlatform.PcMouseHover.HoverDue)
			return;
		bool moved;
		if (self._isActiveMenu)
		{
			int over = global::PcPlatform.PcMouseHover.Index(self._menuItems);
			moved = over >= 0 && self.SetSelectMenuIndex(over, false);
		}
		else
		{
			int over = global::PcPlatform.PcMouseHover.Index(self._rankItems);
			moved = over >= 0 && over < self._menuItems[self._selectMenuIndex].rankParams.Count && self.SetSelectRankingIndex(over, false);
		}
		if (moved)
			global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_SELECT, null);
	}
	static bool Other(global::Dpr.UI.TvRankingWindow self, global::UnityEngine.Vector2 point)
	{
		if (MessageOpen_m251.In(self) || !self._input.inputEnabled)
			return false;
		int ranking = global::PcPlatform.PcMouseHover.IndexAt(self._menuItems, point), place = global::PcPlatform.PcMouseHover.IndexAt(self._rankItems, point);
		bool empty = place >= self._menuItems[self._selectMenuIndex].rankParams.Count;
		if (self._isActiveMenu ? place < 0 || empty : ranking < 0)
			return !self._isActiveMenu && empty;    // (an empty place: no A for the selected one)
		self.SetActiveList(!self._isActiveMenu);
		if (self._isActiveMenu)
			self.SetSelectMenuIndex(ranking, false);
		else
			self.SetSelectRankingIndex(place, true);
		global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
		return true;
	}
}
}
