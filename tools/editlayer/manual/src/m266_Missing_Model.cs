// MANUAL (edit layer, OURS - National Dex): the model of a Pokemon of the save the installed import lacks (NatDex.Missing) is the egg's, with the
// egg's place and size, as its icon is already: the pages threw for want of a row and kept the model of the Pokemon before. So
// do the scenes: the Hall of Fame stayed black. With m175
// (GetUniqueID of a Pokemon) and m063 (it does not walk with the player).
namespace Dpr.UI {
internal static class patch_MissingModel_m266
{
	public static bool Egg__m266(global::Pml.PokePara.CoreParam __recv, global::Pml.PokePara.EggCheckType type) =>
		__recv.IsEgg(type) || global::NatDex.Missing.Keeps(__recv);
}
}
namespace Dpr.SubContents {
internal static class patch_Utils_m266
{
	// (the Hall of Fame: the row the scene looks its model up by. Luminescent's own row may still be there)
	public static global::XLSXContent.PokemonInfo.SheetCatalog Row__m266(global::Pml.PokePara.PokemonParam p, global::XLSXContent.PokemonInfo.SheetCatalog value) =>
		global::NatDex.Missing.Keeps(p) ? global::GameData.DataManager.GetPokemonCatalog(global::GameData.DataManager.GetUniqueID(p)) : value;
}
}
