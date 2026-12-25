// MANUAL (edit layer, OURS - National Dex fusions): BoxWindow.SetSendPokemon, the box's choice of a Pokemon to trade
// (Union Room, link and world trades, the Global Trade Station, Wonder Trades). A fused Pokemon cannot be traded, as in the source
// games: its partner is stored in this save (NatDex.Fusion). The game's own refusal steps and its line "That Pokemon can't be
// traded." are used.
namespace Dpr.UI {
internal static class patch_BoxWindow_m222
{
	public static bool Fused__m222(global::Dpr.UI.BoxWindow self, global::Dpr.UI.BoxWindow.SelectedPokemon target, bool isTrade, bool isGMS, out bool __result)
	{
		__result = false;
		if (!isTrade && !isGMS) return false;
		var item = self.GetNaviItem(self._navigator);
		if (item == null || item.pokemonParam == null || !global::NatDex.Fusion.IsFused(item.pokemonParam)) return false;
		item.Select(false, false);
		global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_BEEP, null);
		self.SetMessage("SS_box_193", true, null, null, false);
		self.SetTrayNamePlate(self._navigator);
		self._cursorBody.SetActive(true);
		return true;
	}
}
}
