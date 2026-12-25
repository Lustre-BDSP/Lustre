// MANUAL (edit layer, ours - the no-escape rule, Luminescent's "Battle Escape Flag" / the unmodded game's "noescape" option;
// after TeamLumi Luminescent_ExLaunch, BSD-3, Copyright (c) 2021, Martmists and the Sigma Platinum Development Team):
// - MainModule.CanUseEscapeItem: with the rule on, escape items (Poke Doll, Fluffy Tail, Smoke Ball) are refused. An entry skip:
//   the game refuses them in raids before it looks at anything else, so answering first gives the same result.
// - Section_PushOut.Execute: with the rule on, Roar / Whirlwind / Dragon Tail do not end a wild battle; the hook returns
//   (unsuccessful) right before the pushOutEffect_Escape call.
// - Section_PushOut.Execute also keeps a Commander pair on the field (both in one file: two files may not hook the same place).
namespace Dpr.Battle.Logic {
internal static class patch_Battle_m040
{
	public static bool CanUseEscapeItem__m040(global::Dpr.Battle.Logic.MainModule self, out bool __result)
	{
		__result = false;
		return global::Lumi.Toggles.NoEscape;
	}
	public static bool PushOutPair__m040(global::Dpr.Battle.Logic.Section_PushOut self, global::Dpr.Battle.Logic.Section_PushOut.Result pResult, ref global::Dpr.Battle.Logic.Section_PushOut.Description description)
	{
		if (!global::NatDex.CommanderPair.Stays(self.m_pBattleEnv.GetPokeCon().GetPokeParam(description.targetID))) return false;
		pResult.isSuccessed = pResult.isFailMessageDisplayed = false;
		return true;
	}
	public static bool PushOutExecute__m040(global::Dpr.Battle.Logic.Section_PushOut self, global::Dpr.Battle.Logic.Section_PushOut.Result pResult, ref global::Dpr.Battle.Logic.Section_PushOut.Description description)
	{
		if (!global::Lumi.Toggles.NoEscape) return false;
		PcPlatform.PcTest.Probe("noescape_pushout");
		return true;
	}
}
}
