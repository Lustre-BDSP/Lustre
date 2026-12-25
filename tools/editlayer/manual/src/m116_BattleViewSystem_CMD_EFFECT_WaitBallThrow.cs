// MANUAL (edit layer, ours - the trainer-capture cheat (Udpr.Cheats; off: no trainer capture ever reaches this branch)):
// BattleViewSystem.CMD_EFFECT_WaitBallThrow is a sequence step chosen by m_subSequence as the method's first act, so both parts
// are an entry skip: step 8 in a trainer battle (Capture already hid the target) cleans up without a second animation and moves
// to the new sub-sequence 10; step 10 waits for the delete, then resets camera / quality / visibility and finishes. Every other
// step runs the generated body.
using Dpr.Battle.Logic;
namespace Dpr.Battle.View.Systems {
internal static class patch_BattleViewSystem_m116
{
	public static bool WaitBallThrow__m116(global::Dpr.Battle.View.Systems.BattleViewSystem self, out bool __result)
	{
		__result = false;
		if (self.m_subSequence == 8)
		{
			if (self.GetBattleCompetitor() != BtlCompetitor.BTL_COMPETITOR_TRAINER) return false;
			if (!self.WaitSequence()) return true;
			self.m_deadActParam.vpos = self.m_comTargetPoke[1];
			self.GetHUD().OnHUDEvent(global::Dpr.Battle.View.Systems.HUDEventID.kDeadActStart, self);
			self.m_iPtrCharacterSystem.StartDelete(self.GetPokeModel(self.m_comTargetPoke[1]));
			self.m_subSequence = 10;
			return true;
		}
		if (self.m_subSequence != 10) return false;
		if (!self.m_iPtrCharacterSystem.IsFinishDelete(self.GetPokeModel(self.m_comTargetPoke[1]))) return true;
		self.ResetDefaultCamera();
		self.ResetQualitySettings();
		self.SetVisibleBattleObject(true);
		__result = true;
		return true;
	}
}
}
