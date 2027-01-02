// MANUAL (edit layer, OURS): the option "Shiny odds" (Lumi.ShinyOdds; left alone it changes nothing).
// - Factory.FixInitSpec (exit): a shiny one found by a chance roll is kept with a chance only on the steps rarer than the game's own.
// - EggGenerator.DecideEggParam_RareRnd (exit): the same for an egg's own rolls, and the additional rolls of the more frequent steps.
// - the script commands that give a Pokemon or an egg, and Mystery Gift: not touched by the rarer steps (EvCmdAddPokemonUI, rewritten as a whole,
//   says so itself).
namespace Pml.PokePara
{
	internal static class patch_Factory_m279
	{
		public static void Rolled__m279(global::Pml.PokePara.InitialSpec pFixSpec, global::Pml.PokePara.InitialSpec spec) => global::Lumi.ShinyOdds.Rolled(pFixSpec, spec);
	}

	internal static class patch_EggGenerator_m279
	{
		public static void Egg__m279(global::Pml.PokePara.EggParam egg, global::Pml.PokePara.Parents parents, bool have_HIKARUOMAMORI, global::Pml.PokePara.EggGenerator.SavedRandomFunc randFunc) =>
			global::Lumi.ShinyOdds.Egg(egg.spec, randFunc);
	}
}

namespace Dpr.EvScript
{
	internal static class patch_EvDataManager_m279
	{
		public static void Give__m279(EvDataManager self) => global::Lumi.ShinyOdds.Give();
		public static bool Given__m279(EvDataManager self, bool __result) { global::Lumi.ShinyOdds.Given(); return __result; }
	}
}

internal static class patch_MysteryGiftWork_m279
{
	public static void Give__m279(global::DPData.MysteryGiftPokemonData pokemonData) => global::Lumi.ShinyOdds.Give();
	public static global::Pml.PokePara.PokemonParam Given__m279(global::DPData.MysteryGiftPokemonData pokemonData, global::Pml.PokePara.PokemonParam __result) { global::Lumi.ShinyOdds.Given(); return __result; }
}
