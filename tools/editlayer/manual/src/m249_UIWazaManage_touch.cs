// MANUAL (edit layer, ours): UIWazaManage.OnUpdate - the pointer (a tap, the mouse) selects the move it is over, right before the
// D-pad's selection. Without it a tap on a move did nothing, and a new move could only take the place of the one selected first
// unless the player swiped. The other page (battle, contest) keeps the same move selected, as with the D-pad.
namespace Dpr.UI {
internal partial class patch_UIWazaManage : global::Dpr.UI.UIWazaManage
{
	public void OnUpdate__m249(float deltaTime)
	{
		if (!global::PcPlatform.PcMouseHover.HoverDue || selectTabIndex < 0 || selectTabIndex >= wazaStatusPanels.Length)
			return;
		var shown = wazaStatusPanels[selectTabIndex].wazaScrollView;
		int before = shown.indexSelector.CurrentIndex;
		if (!shown.PcHoverSelect())
			return;
		int moved = shown.indexSelector.CurrentIndex - before;
		foreach (var panel in wazaStatusPanels)
			if (panel.wazaScrollView != shown)
				panel.wazaScrollView.MoveSelect(moved);
		global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_SELECT, null);
	}
}
}
