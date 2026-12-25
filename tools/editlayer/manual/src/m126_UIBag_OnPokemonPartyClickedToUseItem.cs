// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 4abddf9e73483dcc33ae6b1ee06304f99756318fa1e112a04b716d95d50895f8
// MANUAL (edit layer, ours - uDPRE 0.5.15 Nuzlocke + Luminescent level cap, all off by default):
// UIBag.OnPokemonPartyClickedToUseItem.
// 1. Before the game looks at the item's kind (its one GetFieldFunctionType call), the Nuzlocke rules may refuse the item
//    (NzUi.FieldItemRefusal) with a message, and the method returns: a before_call_skip. The Pokemon and the item are read again
//    by the hook, from fields and getters nothing writes in between.
// 2. Rare Candy: Luminescent's level cap (isValidRareCandy) and the Nuzlocke rules (NzUi.RareCandyRemain) limit how many levels
//    are left. The generated body keeps only the level (its one GetLevel call) and works out the levels left up to 100 from it at
//    each use, so a wrap of GetLevel returns the level that leaves ours; with both options off it is the real one.
// 3. A fault of the generated code, not of the game: this method's local function DecideAction, for a Rare Candy (or
//    Luminescent's Everlasting Candy) used from the Bag. The generated code loses the struct it builds for the level-up window
//    (UILevelUp.Param) and passes the address of an empty object in its place, which the runtime refuses to compile
//    (InvalidProgramException): nothing happened. The hook takes the call over and makes the struct again. It holds the party
//    slot, which the enclosing method is called with (kept by the entry hook; the Bag handles one Pokemon at a time), and the
//    number of candies. The unused argument is what the generated code leaves on the stack.
// 4. (National Dex) The same place hands the items that fuse and separate Pokemon to NatDex.FormItems.
namespace Dpr.UI {
internal static class patch_UIBag_m126
{
	public static bool Refuse__m126(global::Dpr.UI.UIBag self, global::Dpr.UI.PokemonPartyItem pokemonPartyItem, int index)
	{
		var pokeParam = pokemonPartyItem.param.pokemonParam;
		var itemInfo = self.bagItemPanel.SelectedItemButton.GetInfo();
		string refusal = global::Nuzlocke.NzUi.FieldItemRefusal(pokeParam, itemInfo);
		if (refusal == null) return global::NatDex.FormItems.Use(self, pokemonPartyItem, index);
		self.msgWindowController.OpenRawMsgWindow(refusal, true, null, self.GetUseItemToNothingAction());
		return true;
	}
	public static uint Level__m126(global::Pml.PokePara.CoreParam pp, global::Dpr.UI.UIBag self)
	{
		uint lv = pp.GetLevel();
		int remain = 100 - (int)lv;
		if (global::Lumi.Toggles.Hook("levelcap")) remain = global::Lumi.ItemsUI.isValidRareCandy(lv, self);
		remain = global::Nuzlocke.NzUi.RareCandyRemain(pp as global::Pml.PokePara.PokemonParam, remain);
		return (uint)(100 - remain);
	}

	static int s_slot;

	public static void Chosen__m126(global::Dpr.UI.UIBag self, global::Dpr.UI.PokemonPartyItem pokemonPartyItem, int index)
	{
		s_slot = index;
	}
	public static void Open__m126(global::Dpr.UI.UILevelUp window, ref object lost, global::UIWindowID previous, int amount)
	{
		window.Open(new global::Dpr.UI.UILevelUp.Param { TargetIndex = s_slot, LevelUpCount = amount }, previous);
	}
}
}
