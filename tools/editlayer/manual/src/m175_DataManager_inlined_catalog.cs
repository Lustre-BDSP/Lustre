// MANUAL (edit layer, ours): these methods have GetUniqueID's vanilla packing inlined and lose its Luminescent hook. Only the
// lookup key (or the returned ID) is corrected, by calling the patched overload. Normal mode keeps the generated value; missing
// catalog data and null Pokemon keep their generated exits.
// COVERS-INLINED-LOCAL: GameData.DataManager::GetUniqueID(MonsNo,Int32,Sex,Boolean,Boolean)
// COVERS-INLINED-LOCAL: GameData.DataManager::GetUniqueID(MonsNo,Int32,Sex,RareType,Boolean)
namespace GameData {
internal static class patch_DataManager_m175
{
    public static global::XLSXContent.PokemonInfo.SheetCatalog Catalog__m175(int id, global::Pml.MonsNo monsNo,
        int formNo, global::Pml.Sex sex, bool isRare, bool isEgg)
    {
        if (global::Lumi.LumiMode.On) id = global::GameData.DataManager.GetUniqueID(monsNo, formNo, sex, isRare, isEgg);
        return global::GameData.DataManager.GetPokemonCatalog(id);
    }
    public static int WalkingCatalog__m175(global::System.Array array, object key, global::System.Collections.IComparer comparer,
        global::Pml.MonsNo monsNo, int formNo, global::Pml.Sex sex, bool isRare, bool isEgg)
    {
        if (global::Lumi.LumiMode.On) key = global::GameData.DataManager.GetUniqueID(monsNo, formNo, sex, isRare, isEgg);
        return global::System.Array.BinarySearch(array, key, comparer);
    }
    public static int PokemonId__m175(global::Pml.PokePara.PokemonParam pokemonParam, int value)
    {
        if (pokemonParam == null) return value;
        // (a Pokemon the National Dex import lacks stands there as an egg: NatDex.Missing, m266)
        bool missing = global::NatDex.Missing.Keeps(pokemonParam);
        if (!missing && !global::Lumi.LumiMode.On) return value;
        return global::GameData.DataManager.GetUniqueID(pokemonParam.GetMonsNo(), pokemonParam.GetFormNo(), pokemonParam.GetSex(),
            pokemonParam.GetRareType(), missing || pokemonParam.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG));
    }
}
}
