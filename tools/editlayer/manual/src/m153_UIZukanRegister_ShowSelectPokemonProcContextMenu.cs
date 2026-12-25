// CARRIES: Dpr.UI.UIZukanRegister::ShowSelectPokemonProcContextMenu()
// MANUAL (edit layer, ours - uDPRE 0.5.15 Nuzlocke, an option off by default): UIZukanRegister.ShowSelectPokemonProcContextMenu -
// when a party Pokemon is sent to the box for the trade, NzUi.OnDeposit gets it right before the box takes it. The edit sits in a
// lambda nested four scopes deep, so the hook names it by key (b__9 of the closure that holds the Pokemon; b__4 makes the same
// call without the edit) and wraps its only PutPokemonEmptyTrayAll. OnDeposit marks the same PokemonParam object, so the box
// stores the marked one.
namespace Dpr.UI {
internal static class patch_UIZukanRegister_m153
{
	public static bool Put__m153(global::Pml.PokePara.PokemonParam memberPP, ref int tray, out int pos)
	{
		global::Nuzlocke.NzUi.OnDeposit(memberPP);
		return global::Dpr.Box.BoxPokemonWork.PutPokemonEmptyTrayAll(memberPP, ref tray, out pos);
	}
}
}
