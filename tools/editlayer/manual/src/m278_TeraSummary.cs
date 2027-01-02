// MANUAL (edit layer, OURS): a Pokemon's own Tera type on the summary's first page (NatDex.TeraSummary). With the option off nothing is made.
// - PokemonStatusPanelBasicInfo.Setup (exit): after the game's own rows.
namespace Dpr.UI
{
	internal static class patch_PokemonStatusPanelBasicInfo_m278
	{
		public static void Types__m278(PokemonStatusPanelBasicInfo self, global::Pml.PokePara.PokemonParam pokemonParam) =>
			global::NatDex.TeraSummary.Show(self._types, pokemonParam);
	}
}
