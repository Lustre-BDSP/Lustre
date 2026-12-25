// MANUAL (edit layer, ours - uDPRE 0.5.15 Nuzlocke + the Luminescent pack, both options off by default): UIBag.EndUseItemAction -
// an item the Nuzlocke rules keep (NzUi.KeepItem) is not taken from the bag, and with Luminescent's "candy" toggle
// Lumi.ItemsUI.ItemWork_SubItem takes it. A wrap of the method's only SubItem call, with the caller's self and parameters for the
// item; the method never reads the call's result, so the kept item's 0 changes nothing. Both options off: the original call.
namespace Dpr.UI {
internal static class patch_UIBag_m145
{
	public static int Sub__m145(int itemNo, int num, global::Dpr.UI.UIBag self, global::Pml.PokePara.PokemonParam pokemonParam,
		global::Dpr.Item.ItemInfo itemInfo, int useCount, bool isForceEnd)
	{
		if (global::Nuzlocke.NzUi.KeepItem(itemInfo)) return 0;
		return global::Lumi.Toggles.Hook("candy") ? global::Lumi.ItemsUI.ItemWork_SubItem(itemNo, num) : global::ItemWork.SubItem(itemNo, num);
	}
}
}
