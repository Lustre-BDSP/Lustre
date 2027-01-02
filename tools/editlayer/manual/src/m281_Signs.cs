// MANUAL (edit layer, OURS): small signs and numbers on the game's own screens (PcPlatform.PcSigns), each an option. With them off nothing is made.
// - BUIStatusWindow.Apply (exit): a shiny and an Alpha sign behind the name on the HP plate. In m263, which has that method's exit.
// - PokemonIcon.Copy (exit): the icons the hand carries in the Boxes keep the Alpha sign (BoxItem.Setup, a clean-room file, puts it on).
// - PokemonStatusPanelAbility.SelectRaderChartIndex (exit): IVs and EVs as numbers in the second view of the summary's stats.
namespace Dpr.UI
{
	internal static class patch_Signs_m281
	{
		public static void Icon__m281(PokemonIcon self, PokemonIcon src) => global::PcPlatform.PcSigns.Copied(self, src);
		public static void Stats__m281(PokemonStatusPanelAbility self, int selectIndex, bool isInitialized) => global::PcPlatform.PcSigns.Stats(self);
	}
}
