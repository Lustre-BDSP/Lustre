// MANUAL (edit layer, ours): EvolveDemoTools.DoEvolve
// - PC fix (after Luminescent's exefs: an item evolution is never cancellable - TeamLumi Luminescent_ExLaunch, BSD-3, Copyright
//   (c) 2021, Martmists and the Sigma Platinum Development Team): the bag uses the item up whatever the demo's result, so B on an
//   item evolution the shipped stone list does not name lost the item for nothing. The value stored as the demo's "can be
//   cancelled" is replaced (vanilla's evolution items are the ten stones the list already names - no change there);
// - multiplayer (MpChat: nothing without a session): the result lambda tells the other players' feed after the Pokedex / Poketch
//   history (after AddPokemonHistory), with the captured poke.
internal static class patch_EvolveDemoTools_m093
{
	public static bool DoEvolve__m093_cancel(global::EvolveDemoTools.Param param, global::System.Action<global::Dpr.Demo.Demo_Evolve.Result> onResult, global::Pml.PokePara.PokemonParam pairPoke, global::Pml.ItemNo itemNo, bool __value)
	{
		return itemNo != (global::Pml.ItemNo)0 ? false : __value;
	}
	public static void DoEvolve__m093_tell(ref global::Pml.PokePara.PokemonParam poke)
	{
		global::Udpr.Multiplayer.MpChat.Tell(global::Udpr.Multiplayer.MpChat.EventKind.Evolved, (int)poke.GetMonsNo());
	}
}

// DoEvolve has CanEvolve inlined and so loses the clean method's Nuzlocke refusal. Each of its three evolution queries is
// wrapped, and only that rule is applied to a successful result. The generated selection, demo and callbacks stay as they are; a
// blocked result clears the two out values, as in CanEvolve. Without active rules the query's result and outputs are untouched.
// param comes from the caller, not from a generated local's number.
// COVERS-INLINED-LOCAL: EvolveDemoTools::CanEvolve(MonsNo&,UInt32&,PokeParty,PokemonParam,EvolveSituation,PokemonParam,ItemNo)
internal static class patch_EvolveDemoTools_m168
{
	static bool Allowed(bool canEvolve, global::EvolveDemoTools.Param param, ref global::Pml.MonsNo next, ref uint route)
	{
		if (!canEvolve || !global::Nuzlocke.NzRules.BlocksEvolution(param.pp, next)) return canEvolve;
		next = global::Pml.MonsNo.NULL;
		route = 0;
		return false;
	}
	public static bool Trade__m168(global::Pml.PokePara.CoreParam self, global::Pml.PokePara.CoreParam partner,
		ref global::Pml.MonsNo next, ref uint route, global::EvolveDemoTools.Param param)
	{
		return Allowed(self.CanEvolveByTrade(partner, ref next, ref route), param, ref next, ref route);
	}
	public static bool Item__m168(global::Pml.PokePara.CoreParam self, global::Pml.PokePara.EvolveSituation situation, ushort item,
		ref global::Pml.MonsNo next, ref uint route, global::EvolveDemoTools.Param param)
	{
		return Allowed(self.CanEvolveByItem(situation, item, ref next, ref route), param, ref next, ref route);
	}
	public static bool Level__m168(global::Pml.PokePara.CoreParam self, global::Pml.PokePara.EvolveSituation situation,
		global::Pml.PokeParty party, ref global::Pml.MonsNo next, ref uint route, global::EvolveDemoTools.Param param)
	{
		return Allowed(self.CanEvolve(situation, party, ref next, ref route), param, ref next, ref route);
	}
}
