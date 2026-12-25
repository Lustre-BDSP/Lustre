// MANUAL (edit layer, ours - uDPRE 0.5.15 Nuzlocke (rules option; nothing without an active run)): UIZukanRegister.OpOpen (state
// machine)
// - the run starts a registration (NzUi.BeginRegister) before the music is turned down (the first SetBgmEvent along the flow);
// - the quick exit (no nickname asked, not added to the party) is not taken when the rules require a nickname: a condition hook
//   on the branch that leads to the quick exit;
// - when the quick exit is taken, the same hook has the run record the Pokemon first (NzUi.OnRegister), before the completion
//   callback.
namespace Dpr.UI {
internal static class patch_UIZukanRegister_m079
{
	public static void OpOpen__m079_begin(global::Dpr.UI.UIZukanRegister self)
	{
		global::Nuzlocke.NzUi.BeginRegister();
	}
	public static bool OpOpen__m079_skip(global::Dpr.UI.UIZukanRegister self, bool __cond)
	{
		bool take = __cond && !global::Nuzlocke.NzUi.ForceNickname(self.pokemonParam);
		if (take) global::Nuzlocke.NzUi.OnRegister(self.pokemonParam, true, false);
		return take;
	}
}
}
