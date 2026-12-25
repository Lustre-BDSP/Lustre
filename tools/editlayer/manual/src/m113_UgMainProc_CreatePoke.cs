// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 c99d56f95a38f2ec3f675bb1c7387b50ae49304c731a07fdfa73eb0db9c5d429
// MANUAL (edit layer, ours - uDPRE 0.5.15 species limit / Luminescent pack (LumiMode) and the "ugshiny" option (off: as
// shipped)): UgMainProc.CreatePoke.
// 1. The game creates nothing for the egg number. With Luminescent mode on ours refuses "no species" instead, else the egg number
//    of the current species limit (MonsLimit.TamagoNo). A condition hook, anchored on the side that goes on (GetUgPokeData
//    follows there); the species is read again from the Pokemon.
// 2. The AppendAsset lambda (the only one): the catalog lookup takes the shiny row when the "ugshiny" option is on and the
//    Pokemon is rare. The call is wrapped; the Pokemon is the lambda's captured field.
namespace Ug {
internal static class patch_UgMainProc_m113
{
	public static bool Egg__m113(global::UgMainProc self, global::Pml.PokePara.PokemonParam param, global::UnityEngine.Vector3 pos, bool __cond)
	{
		global::Pml.MonsNo species = param.GetMonsNo();
		return global::Lumi.LumiMode.On ? species == global::Pml.MonsNo.NULL : species == global::Pml.MonsLimit.TamagoNo;
	}
	public static global::XLSXContent.PokemonInfo.SheetCatalog Catalog__m113(global::Pml.MonsNo monsNo, int formNo, global::Pml.Sex sex, bool isRare, bool isEgg, ref global::Pml.PokePara.PokemonParam param)
	{
		return global::GameData.DataManager.GetPokemonCatalog(monsNo, formNo, sex, global::PcPlatform.PcGameOptions.On("ugshiny") && param.IsRare(), isEgg);
	}
}
}
