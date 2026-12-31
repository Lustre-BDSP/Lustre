// MANUAL (edit layer, ours): TrainingWindow (Hyper Training) - the pointer (a tap, the mouse) selects the row it is over. With a Gold
// Bottle Cap only the last row can be selected, as with the D-pad.
namespace Dpr.UI {
internal static class patch_TrainingWindow_m254
{
	public static void OnUpdate__m254(global::Dpr.UI.TrainingWindow self, float deltaTime)
	{
		if (!global::PcPlatform.PcMouseHover.HoverDue || global::PcPlatform.PcMouseUi.CurrentWindow != self || self._items.Count == 0)
			return;
		if (self._param.itemNo != global::Pml.ItemNo.GINNOOUKAN)
		{
			global::PcPlatform.PcMouseHover.Over(self._items[self._selectIndex]);
			return;
		}
		int over = global::PcPlatform.PcMouseHover.Index(self._items);
		if (over >= 0 && self.SetSelectIndex(over, false))
			global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_SELECT, null);
	}
}
}
