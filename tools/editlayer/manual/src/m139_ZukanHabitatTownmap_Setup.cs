// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 25134b3d23523dbf78417a2cf361ea7d8fe19405dc9f0a62e28bc0f1e2bffd7c
// MANUAL (edit layer, ours - the randomizer (PcRandomizer, an option, off by default)): ZukanHabitatTownmap.Setup - the species'
// habitats (field and dungeon tables) come from PcRandomizer.Habitat. The game's lookup in the table is not a call, so the two
// GetDistributionDatas calls are wrapped. Randomizer off: the game's own array, untouched. On: a shallow copy whose entry for
// this species is Habitat's table, which the generated lookup then reads. A species outside the table leaves the copy as it is.
internal static class patch_ZukanHabitatTownmap_m139
{
	// one hook per call (field / dungeon)
	public static global::XLSXContent.SheetDistributionTable[] Field__m139(global::Dpr.UI.UIManager ui, bool field,
		global::Dpr.UI.ZukanHabitatTownmap self, global::Pml.PokePara.PokemonParam pokemonParam,
		global::XLSXContent.SheetDistributionTable.TimeZoneType timeZone,
		global::UnityEngine.Events.UnityAction<global::Dpr.UI.Townmap.Cell, bool> onCellChanged)
		=> Datas(ui, field, pokemonParam);
	public static global::XLSXContent.SheetDistributionTable[] Dungeon__m139(global::Dpr.UI.UIManager ui, bool field,
		global::Dpr.UI.ZukanHabitatTownmap self, global::Pml.PokePara.PokemonParam pokemonParam,
		global::XLSXContent.SheetDistributionTable.TimeZoneType timeZone,
		global::UnityEngine.Events.UnityAction<global::Dpr.UI.Townmap.Cell, bool> onCellChanged)
		=> Datas(ui, field, pokemonParam);
	static global::XLSXContent.SheetDistributionTable[] Datas(global::Dpr.UI.UIManager ui, bool field, global::Pml.PokePara.PokemonParam pokemonParam)
	{
		var tables = ui.GetDistributionDatas(field);
		if (!global::PcRandomizer.On || tables == null) return tables;
		int row = (int)pokemonParam.GetMonsNo();
		if (row < 0 || row >= tables.Length) return tables;
		var copy = (global::XLSXContent.SheetDistributionTable[])tables.Clone();
		copy[row] = global::PcRandomizer.Habitat(tables, row);
		return copy;
	}
}
