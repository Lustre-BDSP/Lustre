// MANUAL (edit layer, ours - the capture rules: a Pokemon caught at 0 HP or by the trainer-capture cheat is not a faint;
// isCaptured is our added field, false unless such a capture set it): Section_CheckPokeDead.Execute - with isCaptured the faint
// action (Act_Dead) and the Pokedex update (updateZukanData) do not run. Both calls are wrapped. The wraps get no ref parameter:
// the entry hook pushes isCaptured and the exit hook (every return) pops it, so a nested Execute (a faint that triggers another)
// keeps its own value.
namespace Dpr.Battle.Logic {
internal static class patch_Section_CheckPokeDead_m065
{
	[System.ThreadStatic] static System.Collections.Generic.List<bool> s_captured;
	static bool Captured => s_captured != null && s_captured.Count > 0 && s_captured[s_captured.Count - 1];
	public static void Enter__m065(global::Dpr.Battle.Logic.Section_CheckPokeDead self, global::Dpr.Battle.Logic.Section_CheckPokeDead.Result pResult, in global::Dpr.Battle.Logic.Section_CheckPokeDead.Description description)
	{
		(s_captured ??= new System.Collections.Generic.List<bool>()).Add(description.isCaptured);
	}
	public static void Leave__m065(global::Dpr.Battle.Logic.Section_CheckPokeDead self, global::Dpr.Battle.Logic.Section_CheckPokeDead.Result pResult, in global::Dpr.Battle.Logic.Section_CheckPokeDead.Description description)
	{
		if (s_captured != null && s_captured.Count > 0) s_captured.RemoveAt(s_captured.Count - 1);
		global::NatDex.RaidRules.AfterFaint(self);		// raids: faints cost turns (ours), the engine's fourth faint is no defeat
	}
	public static void ActDead__m065(global::Dpr.Battle.Logic.ServerCommandPutter __recv, byte pokeID, bool isKillCountEffectEnable)
	{
		if (!Captured) __recv.Act_Dead(pokeID, isKillCountEffectEnable);
	}
	public static void UpdateZukan__m065(global::Dpr.Battle.Logic.Section_CheckPokeDead __recv, global::Dpr.Battle.Logic.BTL_POKEPARAM poke)
	{
		if (!Captured) __recv.updateZukanData(poke);
	}
}
}
