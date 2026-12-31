// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 25134b3d23523dbf78417a2cf361ea7d8fe19405dc9f0a62e28bc0f1e2bffd7c
// MANUAL (edit layer, ours): ZukanHabitatTownmap.Setup - the species' habitats (field and dungeon tables) with ours: the randomizer's
// (PcRandomizer.Habitat, an option, off by default), or without it the places of the National Dex's own wild lists
// (NatDexWild.Habitat). The game's lookup in the table is not a call, so the two GetDistributionDatas calls are wrapped. Nothing of
// ours for this species: the game's own array, untouched. Else a copy whose entry for the species is ours, which the generated
// lookup then reads.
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
		if (tables == null) return tables;
		int row = (int)pokemonParam.GetMonsNo();
		if (row < 0) return tables;
		// Luminescent's tables end before Dipplin (1011): the species from there on have no row, and the page stopped with an exception
		var own = row < tables.Length ? tables[row] : Empty();
		var shown = own;
		if (global::PcRandomizer.On) shown = global::PcRandomizer.Habitat(tables, row) ?? own;
		else if (field) shown = global::NatDexWild.Habitat(ui, own, row);
		if (row < tables.Length && shown == own) return tables;
		// (an array of our own, not Clone: the game's is one of a derived type and takes no plain table)
		var copy = new global::XLSXContent.SheetDistributionTable[global::System.Math.Max(tables.Length, row + 1)];
		global::System.Array.Copy(tables, copy, tables.Length);
		copy[row] = shown;
		return copy;
	}
	static global::XLSXContent.SheetDistributionTable Empty()
	{
		int[] none = { -1 };
		return new global::XLSXContent.SheetDistributionTable { BeforeMorning = none, BeforeDaytime = none, BeforeNight = none,
			AfterMorning = none, AfterDaytime = none, AfterNight = none, Fishing = none, PokemonTraser = none, HoneyTree = none };
	}
}
