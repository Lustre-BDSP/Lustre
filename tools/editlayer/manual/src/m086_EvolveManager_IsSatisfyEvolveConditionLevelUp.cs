// MANUAL (edit layer, ours - National Dex mod (Gen9Evolve: null for every shipped condition)):
// EvolveManager.IsSatisfyEvolveConditionLevelUp - Scarlet / Violet's methods with a counterpart here are answered by
// Gen9Evolve.Satisfied once the route's level is reached. What the game does up to that point only reads (the evolution table,
// the Pokemon's level and friendship), so an entry skip does the same: below the route's level the original goes on (and refuses,
// as before); otherwise a Gen9Evolve answer is returned, else the original runs.
using Pml.Personal;
namespace Pml.PokePara {
internal static class patch_EvolveManager_m086
{
	public static bool IsSatisfyLevelUp__m086(global::Pml.PokePara.EvolveManager self, global::Pml.PokePara.CoreParam poke, global::Pml.PokeParty party, global::Pml.PokePara.EvolveSituation situation, global::XLSXContent.EvolveTable.SheetEvolve evolveData, int evolveRouteIndex, out bool __result)
	{
		__result = false;
		if (poke.GetLevel() < evolveData.GetEvolveEnableLevel(evolveRouteIndex)) return false;
		bool? g9 = global::Gen9Evolve.Satisfied((int)evolveData.GetEvolutionCondition(evolveRouteIndex), evolveData.GetEvolutionParam(evolveRouteIndex), poke);
		if (!g9.HasValue) return false;
		__result = g9.Value;
		return true;
	}
}
}
