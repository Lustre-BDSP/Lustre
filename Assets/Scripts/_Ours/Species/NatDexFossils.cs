#if !SWITCH
// National Dex mod (2026-11-28): the Gen 5-8 fossils revive at the Oreburgh Mining Museum. The museum's
// script commands read EvDataManager's KasekiFukugenTable (item -> Pokemon; the seven Sinnoh-era fossils); with the mod
// loaded (NatDex/natdex.json) the eight Gen 5-8 fossils join it. The fossils themselves are dug in the Grand Underground after
// the National Pokedex. Each Galar half revives one Pokemon on its own (one fossil each, a
// departure: Sword / Shield revives a top half with a bottom half), the one carrying its name part.
using System.Collections.Generic;

public static class NatDexFossils
{
	static readonly int[,] Table =
	{
		{ 572, 564 },   // Cover Fossil -> Tirtouga
		{ 573, 566 },   // Plume Fossil -> Archen
		{ 710, 696 },   // Jaw Fossil -> Tyrunt
		{ 711, 698 },   // Sail Fossil -> Amaura
		{ 1105, 880 },  // Fossilized Bird -> Dracozolt
		{ 1107, 882 },  // Fossilized Drake -> Dracovish
		{ 1108, 881 },  // Fossilized Dino -> Arctozolt
		{ 1106, 883 },  // Fossilized Fish -> Arctovish
	};

	static bool s_checked, s_on;

	public static bool On
	{
		get
		{
			if (!s_checked)
			{
				s_checked = true;
				s_on = global::PcPlatform.PcMods.ModFilePath("NatDex/natdex.json") != null;
			}
			return s_on;
		}
	}

	/// <summary>Adds the Gen 5-8 fossils to the museum's table (once; only with the mod loaded).</summary>
	public static void Extend(Dictionary<int, global::Pml.MonsNo> table)
	{
		if (table == null || !On || table.ContainsKey(Table[0, 0]))
			return;
		for (int i = 0; i < Table.GetLength(0); i++)
			table[Table[i, 0]] = (global::Pml.MonsNo)Table[i, 1];
	}
}
#endif
