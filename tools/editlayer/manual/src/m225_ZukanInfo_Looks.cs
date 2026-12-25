// MANUAL (edit layer, ours): the Pokedex page lists a species' two sexes as one entry when their prefabs are the same.
// An imported species has a stand-in's prefab for both, so the page of a Pyroar had the male alone, marked with both sexes. The female
// rows of a species whose female has a model of her own (SexLooks) go to the page under another prefab name: as for the game's own
// Pokemon with two looks, each sex is then an entry that is there once it was seen. The page only compares the names.
namespace Dpr.UI
{
	internal static class patch_ZukanInfo_m225
	{
		public static global::XLSXContent.PokemonInfo.SheetCatalog[] Looks__m225(global::Dpr.UI.ZukanInfo self, global::Pml.MonsNo monsNo, int formMax,
			bool isUnknownSex, global::XLSXContent.PokemonInfo.SheetCatalog[] value)
		{
			if (value == null || !global::ZukanFormEx.Active || !global::System.Array.Exists(value,
				row => global::PcPlatform.PcBattleModel.HasFemale((int)monsNo, row.FormNo))) return value;
			for (int i = 0; i < value.Length; i++)
			{
				var row = value[i];
				if (row.Sex != global::Pml.Sex.FEMALE) continue;
				value[i] = new global::XLSXContent.PokemonInfo.SheetCatalog { UniqueID = row.UniqueID, MonsNo = row.MonsNo, FormNo = row.FormNo,
					Sex = row.Sex, Rare = row.Rare, AssetBundleName = row.AssetBundleName + " female" };
			}
			return value;
		}
	}
}
