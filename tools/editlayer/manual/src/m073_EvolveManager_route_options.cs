// MANUAL (edit layer, ours - National Dex mod's evolution options (NatDexEvolveOptions: no route is skipped unless an option
// turns it off)): EvolveManager.GetEvolvedMonsNo_byLevelUp / _byItem / _byTrade - a route the options turn off is skipped. The
// route's IsSatisfyEvolveCondition* test is the first step of the loop and a "no" goes on to the next route, so the wrapped test
// answers no for a skipped route without asking the condition. Species and form are read again from the evolving Pokemon.
namespace Pml.PokePara {
internal static class patch_EvolveManager_m073
{
	static bool Skip(global::Pml.PokePara.CoreParam poke, int route, global::NatDexEvolveOptions.Kind kind)
	{
		return global::NatDexEvolveOptions.Skip(poke.GetMonsNo(), poke.GetFormNo(), route, kind);
	}
	public static bool ByLevelUp__m073(global::Pml.PokePara.EvolveManager __recv, global::Pml.PokePara.CoreParam poke, global::Pml.PokeParty party, global::Pml.PokePara.EvolveSituation situation, global::XLSXContent.EvolveTable.SheetEvolve evolveData, int route)
	{
		return !Skip(poke, route, global::NatDexEvolveOptions.Kind.LevelUp) && __recv.IsSatisfyEvolveConditionLevelUp(poke, party, situation, evolveData, route);
	}
	public static bool ByItem__m073(global::Pml.PokePara.EvolveManager __recv, global::Pml.PokePara.CoreParam poke, global::Pml.PokePara.EvolveSituation situation, uint useItem, global::XLSXContent.EvolveTable.SheetEvolve evolveData, int route)
	{
		return !Skip(poke, route, global::NatDexEvolveOptions.Kind.Item) && __recv.IsSatisfyEvolveConditionItem(poke, situation, useItem, evolveData, route);
	}
	public static bool ByTrade__m073(global::Pml.PokePara.EvolveManager __recv, global::Pml.PokePara.CoreParam poke, global::Pml.PokePara.CoreParam pairPoke, global::XLSXContent.EvolveTable.SheetEvolve evolveData, int route)
	{
		return !Skip(poke, route, global::NatDexEvolveOptions.Kind.Trade) && __recv.IsSatisfyEvolveConditionTrade(poke, pairPoke, evolveData, route);
	}
	// The answer of the four searches: a Pokemon the import lacks does not evolve, and none evolves into one it lacks (its own species = no).
	static global::Pml.MonsNo Known(global::Pml.PokePara.CoreParam poke, global::Pml.MonsNo next) =>
		next != poke.GetMonsNo() && (global::NatDex.Missing.Keeps(poke) || global::NatDex.Missing.Is((int)next, 0)) ? poke.GetMonsNo() : next;
	public static global::Pml.MonsNo Party__m073(global::Pml.PokePara.EvolveManager self, global::Pml.PokePara.CoreParam poke, global::Pml.PokeParty party,
		global::Pml.PokePara.EvolveSituation situation, ref uint root_num, global::Pml.MonsNo value) => Known(poke, value);
	public static global::Pml.MonsNo Item__m073(global::Pml.PokePara.EvolveManager self, global::Pml.PokePara.CoreParam poke, global::Pml.PokePara.EvolveSituation situation, uint use_item,
		ref uint root_num, global::Pml.MonsNo value) => Known(poke, value);
	public static global::Pml.MonsNo Trade__m073(global::Pml.PokePara.EvolveManager self, global::Pml.PokePara.CoreParam poke, global::Pml.PokePara.CoreParam pair_poke, ref uint root_num,
		global::Pml.MonsNo value) => Known(poke, value);
}
}
