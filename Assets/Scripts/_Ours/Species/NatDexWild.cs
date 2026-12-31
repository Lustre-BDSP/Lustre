#if !SWITCH
// National Dex mod: its own wild Pokemon per zone, beside Luminescent's encounter slots (no
// incense items or the like are needed, as the encounter code itself can be changed; share 30 %
// of the encounters). Luminescent's FieldEncountTable stays as it ships.
//
// Data: the mod's NatDex/wild_extra.json (written by the import) - {"format": 1, "share": 30, "zones": {"<ZoneID>":
// {"g": [[monsNo | form << 16, weight, time], ...], "w": [...]}}}: "g" walking (grass, caves), "w" surfing; time 0 any,
// 1 day (morning / day / evening), 2 night.
// How: Luminescent's encounter code fills the 12 (surfing: 5) slots as always, then Apply runs: in <share> % of the
// encounters every slot is refilled with a Pokemon drawn from the zone's list by weight, keeping the slot's level (so
// Luminescent's level scaling holds). The game then picks a slot by its usual rates - each listed Pokemon comes up in
// proportion to its weight, and abilities that prefer a type (Static, Magnet Pull) choose among the drawn ones as they do
// among slots. Luminescent's own Pokemon keep their odds relative to each other. The Poke Radar's patches too
// (the Radar is how players hunt shinies) - its own Pokemon is put back into slot 1 after the refill, and a
// chain's locked patches give the chained Pokemon as always; the other patches draw from the slots, so a chain on a listed
// Pokemon breaks about as easily as one on a rarer slot. Not for fishing, swarms' two slots or the Great Marsh (Safari). Dormant unless ZukanFormEx.Active.
using System.Collections.Generic;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

public static class NatDexWild
{
	struct Entry { public int mons, weight, time; }

	static bool s_loaded;
	static int s_share;
	static readonly Dictionary<int, List<Entry>> s_ground = new Dictionary<int, List<Entry>>();
	static readonly Dictionary<int, List<Entry>> s_water = new Dictionary<int, List<Entry>>();
	static readonly List<Entry> s_pick = new List<Entry>();

	/// <summary>The last refill (tests): the zone's list was used.</summary>
	public static bool LastUsed { get; private set; }

	public static void Reset() { s_loaded = false; }

	static void Load()
	{
		if (s_loaded)
			return;
		s_loaded = true;
		s_ground.Clear(); s_water.Clear(); s_share = 0;
		string p = PcPlatform.PcMods.ModFilePath("NatDex/wild_extra.json");
		if (p == null || !File.Exists(p))
			return;
		try
		{
			if (!(PcConvert.Json.Parse(File.ReadAllText(p)) is Dictionary<string, object> j))
				return;
			if (j.TryGetValue("share", out var sh) && sh is long s)
				s_share = (int)System.Math.Max(0, System.Math.Min(100, s));
			if (!(j.TryGetValue("zones", out var zo) && zo is Dictionary<string, object> zones))
				return;
			foreach (var kv in zones)
			{
				if (!int.TryParse(kv.Key, out int zone) || !(kv.Value is Dictionary<string, object> z))
					continue;
				Read(z, "g", zone, s_ground);
				Read(z, "w", zone, s_water);
			}
		}
		catch (System.Exception e)
		{
			UnityEngine.Debug.LogWarning("[NatDex] wild_extra.json: " + e.Message);
		}
	}

	static void Read(Dictionary<string, object> z, string key, int zone, Dictionary<int, List<Entry>> into)
	{
		if (!(z.TryGetValue(key, out var lo) && lo is List<object> l))
			return;
		var list = new List<Entry>();
		foreach (var o in l)
			if (o is List<object> e && e.Count >= 2 && e[0] is long m && e[1] is long w && w > 0)
				list.Add(new Entry { mons = (int)m, weight = (int)w, time = e.Count > 2 && e[2] is long t ? (int)t : 0 });
		if (list.Count > 0)
			into[zone] = list;
	}

	static bool Night()
	{
		int period = (int)global::GameManager.currentPeriodOfDay;     // (Luminescent's day / night slots: 1..2 day, 3..4 night)
		return period == 3 || period == 4;
	}

	/// <summary>Luminescent's encounter code, after it filled <paramref name="count"/> slots: in the mod's share of the
	/// encounters, refill them from the zone's list. keepFirst: slots left as they are (a swarm's two).</summary>
	public static void Apply(MonsLv[] slots, int count, bool water, int keepFirst = 0)
	{
		LastUsed = false;
		if (!ZukanFormEx.Active)
			return;
		Load();
		if (s_share <= 0)
			return;
		var lists = water ? s_water : s_ground;
		if (!lists.TryGetValue((int)PlayerWork.zoneID, out var list))
			return;
		bool night = Night();
		s_pick.Clear();
		int total = 0;
		foreach (var e in list)
			if (e.time == 0 || (e.time == 2) == night)
			{
				s_pick.Add(e);
				total += e.weight;
			}
		if (total == 0 || UnityEngine.Random.Range(0, 100) >= s_share)
			return;
		for (int i = keepFirst; i < count && i < slots.Length; i++)
		{
			int r = UnityEngine.Random.Range(0, total);
			foreach (var e in s_pick)
			{
				if ((r -= e.weight) < 0)
				{
					slots[i].monsNo = (global::Pml.MonsNo)e.mons;
					break;
				}
			}
		}
		LastUsed = true;
	}

	/// <summary>The Pokedex's habitat page (ZukanHabitatTownmap, field layer - where Luminescent has its ordinary wild Pokemon,
	/// those of caves too): `own` with the places of the lists above added; `own` itself if this species has none. By species, as
	/// the page is. Luminescent's MapDistribution ends with one row per zone, in the order of the zones, each with the zone's cells on
	/// the map (a cave: its entrance); the base game's has no such rows - and no encounters from here.</summary>
	public static global::XLSXContent.SheetDistributionTable Habitat(global::Dpr.UI.UIManager ui, global::XLSXContent.SheetDistributionTable own, int monsNo)
	{
		if (!ZukanFormEx.Active)
			return own;
		Load();
		int zones = global::GameManager.mapInfo.ZoneData.Length, first = ui.distributionTable.MapDistribution.Length - zones;
		if (s_share <= 0 || first < 0)
			return own;
		var day = new SortedSet<int>();
		var night = new SortedSet<int>();
		foreach (var lists in new[] { s_ground, s_water })
			foreach (var kv in lists)
				foreach (var e in kv.Value)
				{
					if ((e.mons & 0xffff) != monsNo || kv.Key < 0 || kv.Key >= zones)
						continue;
					if (e.time != 2) day.Add(first + kv.Key);
					if (e.time != 1) night.Add(first + kv.Key);
				}
		if (day.Count == 0 && night.Count == 0)
			return own;
		int[] With(int[] a, SortedSet<int> more)
		{
			var set = new SortedSet<int>(more);
			foreach (int id in a ?? System.Array.Empty<int>())
			{
				if (id == -1) break;                     // (the end of the game's lists)
				set.Add(id);
			}
			var r = new int[set.Count + 1];
			set.CopyTo(r);
			r[set.Count] = -1;
			return r;
		}
		return new global::XLSXContent.SheetDistributionTable
		{
			BeforeMorning = With(own.BeforeMorning, day), BeforeDaytime = With(own.BeforeDaytime, day), BeforeNight = With(own.BeforeNight, night),
			AfterMorning = With(own.AfterMorning, day), AfterDaytime = With(own.AfterDaytime, day), AfterNight = With(own.AfterNight, night),
			Fishing = own.Fishing, PokemonTraser = own.PokemonTraser, HoneyTree = own.HoneyTree,
		};
	}

	/// <summary>Tests: the zone's list as "species/form x weight [day|night]".</summary>
	public static string Describe(int zone, bool water)
	{
		Load();
		var lists = water ? s_water : s_ground;
		if (!lists.TryGetValue(zone, out var list))
			return "(none)";
		var sb = new System.Text.StringBuilder();
		foreach (var e in list)
			sb.Append(' ').Append(e.mons & 0xffff).Append('/').Append(e.mons >> 16).Append('x').Append(e.weight)
			  .Append(e.time == 1 ? " day" : e.time == 2 ? " night" : "");
		return "share " + s_share + "%:" + sb;
	}
}
#endif
