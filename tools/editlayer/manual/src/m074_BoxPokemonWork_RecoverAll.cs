// MANUAL (edit layer, ours - uDPRE 0.5.15 Nuzlocke (rules option; KeepFainted is false without an active run)):
// BoxPokemonWork.RecoverAll - a boxed Pokemon the Nuzlocke run keeps fainted is not healed. The heal call is wrapped and skipped
// for it; the game then writes the unchanged Pokemon back to its place.
namespace Dpr.Box {
internal static class patch_BoxPokemonWork_m074
{
	public static void RecoverAll__m074(global::Pml.PokePara.CoreParam __recv)
	{
		if (!global::Nuzlocke.NzMark.KeepFainted(__recv)) __recv.RecoverAll();
	}
}
}
