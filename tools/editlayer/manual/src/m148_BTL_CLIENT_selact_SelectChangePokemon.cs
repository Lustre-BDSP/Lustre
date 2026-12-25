// MANUAL (edit layer, ours - uDPRE 0.5.15 Nuzlocke, an option off by default): BTL_CLIENT.selact_SelectChangePokemon, the
// item-use step. When the Nuzlocke rules refuse the item (NzBattle.ItemRefused) their message is shown, selact_NzWaitMsg waits
// for it, and the method leaves the step. A before_call_skip at the statement that looks up the target in the party (the method's
// only GetPartyDataConst), returning false, the value after the step. The item number is a local of the method; it comes in
// through its later use as selItemWork_Reserve's argument (stack slot 2), not stored in between. Nuzlocke off: ItemRefused is
// false, the original.
namespace Dpr.Battle.Logic {
internal static class patch_BTL_CLIENT_m148
{
	public static bool Nz__m148(global::Dpr.Battle.Logic.BTL_CLIENT self, ref int seq, ushort itemNo, out bool result)
	{
		result = false;
		if (!global::Nuzlocke.NzBattle.ItemRefused(self.m_strParam, self.m_mainModule, itemNo, null)) return false;
		self.selact_startMsg(self.m_strParam);
		self.selActSubProc_Set(self.selact_NzWaitMsg);
		return true;
	}
}
}

// isForbidPokeChange's Luminescent common-check override is lost where the method is inlined into selact_SelectChangePokemon.
// Wrap that caller's one common-check call, keeping its held-item and later rule checks. Luminescent off calls the original check
// with the original arguments.
// COVERS-INLINED-LOCAL: Dpr.Battle.Logic.BTL_CLIENT::isForbidPokeChange(BTL_POKEPARAM,Byte&,UInt16&)
namespace Dpr.Battle.Logic {
internal static class patch_BTL_CLIENT_m164
{
	public static global::Dpr.Battle.Logic.BTL_CLIENT.CantEscapeCode Common__m164(
		global::Dpr.Battle.Logic.BTL_CLIENT self, global::Dpr.Battle.Logic.BTL_POKEPARAM poke,
		ref byte pokeID, ref ushort abilityID)
	{
		return global::Lumi.LumiMode.On
			? global::Lumi.Moves.checkForbidChangeEscapeCommon(self, poke, ref pokeID, ref abilityID)
			: self.checkForbidChangeEscapeCommon(poke, ref pokeID, ref abilityID);
	}
}
}
