// MANUAL (edit layer, ours): the lists of a Secret Base (statues, pedestals, the statues' filter) - the pointer (a tap, the mouse)
// selects the entry it is over; a tap beside every entry does nothing (PcMouseHover.Choice). The statues themselves:
// cleanroom/src/b7/Dpr.SecretBase.StateStatueWindow.cs.
namespace Dpr.SecretBase {
internal static class patch_SecretBaseLists_m256
{
	static bool Busy => global::Dpr.NetworkUtils.NetworkManager.IsShowApplicationErrorDialog();
	public static void Pedestals__m256(global::Dpr.SecretBase.StatePedestalWindow self, global::Dpr.SecretBase.StatuePlacementEditController owner)
	{
		var list = owner.PedestalWindow;
		int over = Busy ? -1 : global::PcPlatform.PcMouseHover.Choice(list.itemList);
		if (over < 0 || over == list.GetIndex())
			return;
		list.SetIndex(over);
		list.ScrollCalc(0);
		self.UpdateModelView(owner);
		owner.AudioManager.PlaySe(global::Dpr.SecretBase.SecretBaseAudioManager.SeId.Select);
	}
	public static void Filter__m256(global::Dpr.SecretBase.StatuePlacementFilterWindow self)
	{
		if (!self.isDisplay || Busy)
			return;
		if (self.currentState == global::Dpr.SecretBase.StatuePlacementFilterWindow.State.TopSelect)
		{
			int over = global::PcPlatform.PcMouseHover.Choice(self.topItems), at = self.topItemSelector.CurrentIndex;
			if (over < 0 || over == at)
				return;
			self.topItemSelector.ResumeMoveState();
			self.UpdateTopIndex(over - at);
			self.topItemSelector.ResumeMoveState();
		}
		else
		{
			int kind = self.topItemSelector.CurrentIndex, over = global::PcPlatform.PcMouseHover.Choice(self.detailItems[kind]), at = self.detailItemSelector.CurrentIndex;
			if (over < 0 || over == at)
				return;
			self.detailItemSelector.ResumeMoveState();
			self.UpdateDetailIndex(kind, over - at);
			self.detailItemSelector.ResumeMoveState();
		}
	}
}
}
