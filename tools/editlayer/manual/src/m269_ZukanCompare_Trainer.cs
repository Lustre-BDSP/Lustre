// MANUAL (edit layer, ours - bug fix): the trainer stands beside the Pokemon each time the size comparison opens. The page marks the trainer's model to
// stay when the Pokemon's is loaded after it, but only where the model is new; leaving the page takes the mark away. From the second time on
// the model came from the page's cache without its mark, and the Pokemon took its place (National Dex tests: "Lugia without a trainer").
namespace Dpr.UI
{
    internal static class patch_ZukanCompare_m269
    {
        public static void Load__m269(ZukanCompareHeightController self, Pml.PokePara.PokemonParam pokemonParam)
        {
            if (self.playerModelParam != null) self.playerModelParam.isDontClear = true;
        }
    }
}
