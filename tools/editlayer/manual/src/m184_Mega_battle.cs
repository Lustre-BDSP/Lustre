// MANUAL (edit layer, ours - Mega Evolution in Luminescent mode; the logic is Mega.MegaBattle, these hooks only hand it the
// game's values; every hook returns the game's own result with the option off):
// - Section_StoreActions.createPokeAction_FromClientInstruction (exit): the host adds a GStart action for the client's first
//   valid Mega request. (Not Execute: the generated code inlines it into its four callers, so a hook on it never ran.)
// - Section_ProcessActionCore.Execute (entry skip): a GStart action is our Mega Evolution, run before any of the method's own
//   steps and marked as done; without the events and turn flags of an ordinary action, so Destiny Bond, Grudge and Sucker Punch
//   see none.
// - BTL_CLIENT.buildActionParamFromAiResult_Fight (exit): trainer AI Mega Evolves whenever it can (never wild Pokémon).
// - BattleAiCommand.CMDFUNC_IF_MEGAEVOLVED / CMDFUNC_IF_CAN_MEGAEVOLVE (exit): the AI script checks, always "no" in the game.
// - Common.CheckUnbreakablePokeItem (exit): a Mega Stone held by its own species cannot be taken, swapped, flung or knocked off.
// - BattleStr.MakeStringSet (entry skip): the Mega / Ultra Burst success lines (two Pokémon tags: the Pokémon and its species)
//   are made like a one-Pokémon line (mkstr_set_default), because the game's path for two tags reads the second as another
//   battler and throws. First, the National Dex's SET lines past BDSP's label table (NatDex.BattleText, Sword/Shield's Corrosive
//   Gas lines) are made by label name.
namespace Dpr.Battle.Logic {
internal static class patch_Battle_m184
{
	public static void StoreActions__m184(global::Dpr.Battle.Logic.Section_StoreActions self, global::Dpr.Battle.Logic.PokeActionContainer actionContainer, global::Dpr.Battle.Logic.SVCL_ACTION instructions, byte clientID)
	{
		global::Mega.MegaBattle.OnStoreActions(self, actionContainer, instructions, clientID);
	}
	public static bool ProcessActionCore__m184(global::Dpr.Battle.Logic.Section_ProcessActionCore self, global::Dpr.Battle.Logic.Section_ProcessActionCore.Result pResult, ref global::Dpr.Battle.Logic.Section_ProcessActionCore.Description description)
	{
		return global::Mega.MegaBattle.OnProcessAction(self, description.pokeAction);
	}
	public static void AiFight__m184(global::Dpr.Battle.Logic.BTL_CLIENT self, ref global::Dpr.Battle.Logic.BTL_ACTION_PARAM actionParam, global::Dpr.Battle.Logic.BTL_POKEPARAM actPoke, ref global::Dpr.Battle.Logic.BattleAi.Result aiResult)
	{
		global::Mega.MegaBattle.OnAiFight(self, ref actionParam, actPoke);
	}
	public static long AiIfMegaEvolved__m184(global::Dpr.Battle.Logic.AiScriptCommandHandler handle, long[] args, long value)
	{
		return global::Mega.MegaBattle.AiIfMegaEvolved(handle, args, value);
	}
	public static long AiIfCanMegaEvolve__m184(global::Dpr.Battle.Logic.AiScriptCommandHandler handle, long[] args, long value)
	{
		return global::Mega.MegaBattle.AiIfCanMegaEvolve(handle, args, value);
	}
	public static bool MakeStringSet__m184(global::Dpr.Battle.Logic.BattleStr self, int strID, int[] args, out global::Dpr.Message.MessageTextParseDataModel __result)
	{
		return global::NatDex.BattleText.MakeStringSet(self, strID, args, out __result)
			|| global::Mega.MegaBattle.MakeStringSet(self, strID, args, out __result);
	}
	public static bool CheckUnbreakablePokeItem__m184(ushort monsno, ushort itemID, bool value)
	{
		return global::Mega.MegaBattle.Unbreakable(monsno, itemID, value) || global::NatDex.FormAbilities.BoundItem(monsno, itemID);
	}
}
}
