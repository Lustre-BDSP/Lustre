// MANUAL (edit layer, ours): the Poffin Case and the choice of Berries for a Poffin - the pointer (a tap, the mouse) selects the entry
// it is over; a click on one of the case's six kinds shows that kind (X goes through them one by one).
namespace Dpr.UI {
internal static class patch_Poffins_m252
{
	public static void Case__m252(global::Dpr.UI.UIPofinCase self, float deltaTime)
	{
		if (global::PcPlatform.PcMouseUi.CurrentWindow != self || MessageOpen_m251.In(self))
			return;
		if (!global::PcPlatform.PcMouseHover.ClicksOf(self))
			global::PcPlatform.PcMouseHover.SetClickHandler(self, point => Kind(self, point));
		if (self._input.inputEnabled && self.scrollView.PcHoverSelect())
			global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_SELECT, null);
	}
	static bool Kind(global::Dpr.UI.UIPofinCase self, global::UnityEngine.Vector2 point)
	{
		var kinds = self.categorySelector.categoryBtns;
		int at = global::PcPlatform.PcMouseHover.IndexAt(kinds, point);
		if (at < 0)
			return false;
		if (!self._input.inputEnabled || MessageOpen_m251.In(self) || kinds[at].category == self.categorySelector.nowCategory)
			return true;
		self.categorySelector.nowCategory = kinds[at].category;
		self.categorySelector.ChangeCategory(kinds[at].category);
		self.ReloadScrollView(0, 0f);
		global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
		return true;
	}
	public static void Berries__m252(global::Dpr.UI.UIPofinKinomiSelect self)
	{
		if (self.msgWindow == null && !self.msgWindowController.isOpen && global::Dpr.UI.UIManager.Instance.GetCurrentUIWindow<global::Dpr.UI.UIKinomi>() == null)
			self.bagItemPanel.PcHover();
	}
}
}
