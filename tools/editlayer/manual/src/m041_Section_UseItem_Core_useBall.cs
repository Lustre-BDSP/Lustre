// MANUAL (edit layer, ours): Section_UseItem_Core.useBall carries four of our edits:
// - the trainer-capture cheat (Udpr.Cheats.TrainerCaptureCheat): a ball may be thrown at a trainer's Pokemon; with no room for it
//   the "can't" message shows and nothing is thrown. The no-room case returns before decideBallTarget, which only picks the
//   target; the game's test for a trainer battle then reads as wild while the cheat allows the capture;
// - a wild Terastallized Pokemon whose crystal holds (NatDex.TeraWildBattle): the ball is refused at the same place;
// - the "catchlevel" option / Luminescent pack (uDPRE useBallCore): no catch penalty for a higher-level target;
// - uDPRE 0.5.15 Nuzlocke: the Nuzlocke rules can make the catch certain.
// The last two are set on the judge parameters at the one Capture.JudgeCapture call (wrapped: the parameters are its ref
// argument).
namespace Dpr.Battle.Logic {
internal static class patch_Section_UseItem_Core_m041
{
	[global::System.ThreadStatic] static bool trainerCapture;
	public static bool useBall__m041_cheat(global::Dpr.Battle.Logic.Section_UseItem_Core self, global::Dpr.Battle.Logic.BTL_POKEPARAM userPoke, ushort itemID, ref bool pIsUsed, ref bool pIsCaptured, global::Dpr.Battle.Logic.POKE_CAPTURED_CONTEXT pCaptureContext)
	{
		trainerCapture = global::Udpr.Cheats.TrainerCaptureCheat.CanCapture(self.GetMainModule(), userPoke);
		if (trainerCapture && !global::Udpr.Cheats.TrainerCaptureCheat.HasCapacity(self.GetMainModule().GetBattleSetupParam()))
		{
			self.GetServerCommandPutter().Message_Std((ushort)global::BTL_STRID_STD.Ball_NG2);
			return true;
		}
		return global::NatDex.TeraWildBattle.BallHeld(self, userPoke);
	}
	public static global::Dpr.Battle.Logic.BtlCompetitor useBall__m041_competitor(global::Dpr.Battle.Logic.Section self)
	{
		if (trainerCapture) return global::Dpr.Battle.Logic.BtlCompetitor.BTL_COMPETITOR_WILD;
		return self.GetCompetitor();
	}
	public static void useBall__m041_judge(global::Dpr.Battle.Logic.Capture.JudgeResult result, ref global::Dpr.Battle.Logic.Capture.JudgeParam judgeParam)
	{
		if (global::Lumi.Toggles.Hook("catchlevel"))
		{
			PcPlatform.PcTest.Probe("catch_coef_was_" + judgeParam.captureValueCoef);
			PcPlatform.PcTest.Probe("catch_lumi_coef_4096");
			judgeParam.captureValueCoef = 4096;
		}
		judgeParam.isMustSuccess = global::Nuzlocke.NzBattle.MustCapture(judgeParam.mainModule);
		global::Dpr.Battle.Logic.Capture.JudgeCapture(result, ref judgeParam);
	}
}
}
