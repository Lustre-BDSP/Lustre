// MANUAL (edit layer, ours - touch controls (PcTouchControls.PointerActive: false without a touch / pointer in use)):
// PokemonPartyItem.SetState - with touch, no selection outline on the slot (a tap acts at once): the slot plays its normal state
// (animState0Normal) where a selected slot plays animState0Select, but on the pages that keep the frame (PcMouseHover.HidesCursor). That animation is the first of the two Play calls along the
// flow; the hook maps only layer 0's select state.
namespace Dpr.UI {
internal static class patch_PokemonPartyItem_m070
{
	public static void SetState__m070(global::UnityEngine.Animator __recv, int stateNameHash, int layer, global::Dpr.UI.PokemonPartyItem self)
	{
		if (layer == 0 && stateNameHash == global::Dpr.UI.PokemonPartyItem.animState0Select && PcPlatform.PcMouseHover.HidesCursor(self)) stateNameHash = global::Dpr.UI.PokemonPartyItem.animState0Normal;
		__recv.Play(stateNameHash, layer);
	}
}
}
