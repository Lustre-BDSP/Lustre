// MANUAL (edit layer, OURS - National Dex): PokemonPartyItem.FormChange, a party row whose Pokemon changes form. The game
// plays its effect for Rotom, Shaymin and Giratina only and leaves the row's icon as it was for every other species (Arceus given a
// Plate from the Bag): NatDex.FormItems does the later games' held-item forms and the icon. Nothing changes without the National Dex.
namespace Dpr.UI {
internal static class patch_PokemonPartyItem_m230
{
	public static bool Held__m230(global::Dpr.UI.PokemonPartyItem self, ushort formNo, global::UnityEngine.RectTransform effectRoot,
		global::System.Action<global::Pml.PokePara.PokemonParam> onChangeIcon, global::System.Action<global::Pml.PokePara.PokemonParam> onComplete, out bool __result)
	{
		return global::NatDex.FormItems.HeldChange(self, formNo, effectRoot, onChangeIcon, onComplete, out __result);
	}
}
}
