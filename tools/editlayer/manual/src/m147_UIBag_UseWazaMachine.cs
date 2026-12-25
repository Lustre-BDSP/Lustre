// MANUAL (edit layer, ours - the Luminescent pack's reusable TMs, an option off by default): UIBag.UseWazaMachine - for a Pokemon
// that does not know the move yet, Lumi_UseWazaMachineNoBreak takes over with the "reusetm" toggle on. All messages of the
// generated method share one OpenMsgWindow call, so the hook is anchored on the first statement of that branch, which makes its
// message's callback (.ctor:Action #0 of 3 along the flow): a before_call_skip that returns when ours took over. The move is read
// again from the item (ItemData.GetWazaNo, a table read).
namespace Dpr.UI {
internal static class patch_UIBag_m147
{
	public static bool Reuse__m147(global::Dpr.UI.UIBag self, global::Pml.PokePara.PokemonParam pokeParam, global::Dpr.Item.ItemInfo itemInfo)
	{
		if (!global::Lumi.Toggles.Hook("reusetm")) return false;
		self.Lumi_UseWazaMachineNoBreak(pokeParam, global::Pml.Item.ItemData.GetWazaNo((ushort)itemInfo.Id));
		return true;
	}
}
}
