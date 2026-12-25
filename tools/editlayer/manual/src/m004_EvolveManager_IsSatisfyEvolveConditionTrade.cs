// MANUAL (edit layer, ours): Pml.PokePara.EvolveManager.IsSatisfyEvolveConditionTrade - for the evolution condition "traded for a
// certain partner" NatDexEvolveOptions.TradedForPartner may answer (National Dex: Karrablast <-> Shelmet). What the game reads
// before that point comes from the evolution table and has no side effect, so an entry skip that decides first and otherwise runs
// the original does the same.
using Pml.Personal;
using Pml.WazaData;
namespace Pml.PokePara {
internal partial class patch_EvolveManager : global::Pml.PokePara.EvolveManager
{
	public bool IsSatisfyEvolveConditionTrade__m004(global::Pml.PokePara.CoreParam poke, global::Pml.PokePara.CoreParam pair_poke, global::XLSXContent.EvolveTable.SheetEvolve evolveData, int evolveRouteIndex, out bool __result)
	{
		__result = default;
		if (evolveData.GetEvolutionCondition(evolveRouteIndex) == EvolveCond.TUUSHIN_YUUGOU)
		{
			bool? partner = global::NatDexEvolveOptions.TradedForPartner(poke, pair_poke);
			if (partner.HasValue)
			{
				__result = partner.Value;
				return true;
			}
		}
		return false;
	}
}
}
