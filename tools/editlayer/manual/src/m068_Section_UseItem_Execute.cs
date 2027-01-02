// MANUAL (edit layer, ours - the trainer-capture cheat (CheatService.TrainerCaptureEnabled; a ball only captures a trainer's
// Pokemon with it on - m041)): Section_UseItem.Execute, the "captured" case - a successful throw at a trainer's Pokemon does not
// end the battle: the copy is stored for after the battle (TrainerCaptureCheat.Store), the capture command and the Pokedex run,
// and the target faints as captured (Section_CheckPokeDead with isCaptured: normal records for EXP and replacement, m065). The
// hook sits where the case's first statement begins (the second PokeIDtoClientID call along the flow) and returns; the case is
// the method's last step. A multiplayer team battle takes the same way for a wild Pokemon: the battle goes on, and the thrower's
// own game keeps the copy (MpTeamBattle.BallThrown). capContext is the method's one POKE_CAPTURED_CONTEXT creation.
namespace Dpr.Battle.Logic {
internal static class patch_Section_UseItem_m068
{
	public static bool Execute__m068(global::Dpr.Battle.Logic.Section_UseItem self, global::Dpr.Battle.Logic.Section_UseItem.Result pResult, in global::Dpr.Battle.Logic.Section_UseItem.Description description, global::Dpr.Battle.Logic.POKE_CAPTURED_CONTEXT capContext)
	{
		if (self.GetCompetitor() != global::Dpr.Battle.Logic.BtlCompetitor.BTL_COMPETITOR_TRAINER && !global::Udpr.Multiplayer.MpTeamBattle.InBattle) return false;
		var target = self.GetPokeParam(capContext.targetPos);
		if (!global::Udpr.Multiplayer.MpTeamBattle.InBattle) global::Udpr.Cheats.TrainerCaptureCheat.Store(self.GetMainModule().GetBattleSetupParam(), target);
		self.putCapturedCommand(in capContext);
		self.updateZukanData(in capContext);
		target.ClearDeadCause();
		self.GetServerCommandPutter().HpZero(target);
		var dead = new global::Dpr.Battle.Logic.Section_CheckPokeDead.Description();
		dead.poke = target;
		dead.isCaptured = true;
		self.GetSectionContainer().GetSection_CheckPokeDead().Execute(new global::Dpr.Battle.Logic.Section_CheckPokeDead.Result(), in dead);
		global::Udpr.Multiplayer.MpTeamBattle.StepEnds(self);      // (this return is ours: m261's exit hook of the method does not see it)
		return true;
	}
}
}
