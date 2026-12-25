// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 3791043373b5ad034f0a91a6dade0c1f3fcddeb4b8c9da82311180090a4ae6e5
// MANUAL (edit layer, ours - uDPRE Luminescent pack, option LumiMode or the vanilla "partymenu" toggle (off: as shipped)):
// PokemonWindow.OpenContextMenu.
// 1. With the toggle on, Lumi.PartyUI.patchContextMenu2 adds the "recovery" entry and Luminescent's own. The game's add of that
//    entry (Add #6 of the body's 7 along the flow) is wrapped, and an entry hook keeps the slot's Pokemon, which nothing changes
//    on the way.
// 2. The click lambda (the second of the method's two along the flow) hands the ids the game has no case for to patchFieldWaza.
//    Such an id falls through to the lambda's tail, whose first call (its only SetActive) runs for every id but "swap" and
//    "items": a before_call hook there runs ours for the unhandled ids, in the order of Luminescent's own code.
namespace Dpr.UI {
internal static class patch_PokemonWindow_m110
{
	[global::System.ThreadStatic] static global::Pml.PokePara.PokemonParam s_param;

	public static void Keep__m110(global::Dpr.UI.PokemonWindow self, global::Dpr.UI.PokemonPartyItem partyItem, int selectIndex)
	{
		s_param = partyItem.param.pokemonParam;
	}

	public static void Recovery__m110(global::System.Collections.Generic.List<global::Dpr.UI.ContextMenuItem.Param> __recv, global::Dpr.UI.ContextMenuItem.Param item, global::Dpr.UI.PokemonWindow self)
	{
		var p = s_param; s_param = null;
		if (global::Lumi.Toggles.Hook("partymenu")) global::Lumi.PartyUI.patchContextMenu2(__recv, item, p);
		else __recv.Add(item);
	}

	public static void Default__m110(global::Dpr.UI.PokemonWindow self, global::Dpr.UI.ContextMenuItem contextMenuItem, ref int selectIndex, ref global::Dpr.UI.PokemonPartyItem partyItem, ref global::Pml.PokePara.PokemonParam pokemonParam)
	{
		var picked = contextMenuItem.param.menuId;   // the menu entries the game handles itself
		switch (picked)
		{
			case global::ContextMenuID.PAIR:
			case global::ContextMenuID.STATUS:
			case global::ContextMenuID.SWAP:
			case global::ContextMenuID.RECOVERY:
			case global::ContextMenuID.ITEMS:
			case global::ContextMenuID.RETURN_BALL:
			case global::ContextMenuID.WAZA0:
			case global::ContextMenuID.WAZA1:
			case global::ContextMenuID.WAZA2:
			case global::ContextMenuID.WAZA3:
				return;
		}
		if (global::Lumi.Toggles.Hook("partymenu"))
			global::Lumi.PartyUI.patchFieldWaza(self, selectIndex, partyItem, pokemonParam, contextMenuItem.param);
	}
}
}
