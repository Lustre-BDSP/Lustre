#if !SWITCH
// National Dex mod: two evolution options. One of them restores the trade
// evolutions, which otherwise need Luminescent's items.
//  "natdex.trade"  0 (default): Luminescent's routes - its level-up / item replacements of the trade evolutions;
//                  1: by trading, as in the original games - the original trade routes (the mod's EvolveTable carries both,
//                     the import adds the originals) and Luminescent's replacements are skipped.
//                     The port's multiplayer trade (MpTrade) runs the game's trade evolution on the received Pokemon.
//  "natdex.palafin" 0 (default): Finizen -> Palafin at level 38; 1: only while another player is in this player's
//                  multiplayer session (Violet: level 38 in a Union Circle).
// Which route index is which comes from the mod's NatDex/evolve_options.json ({"trade": {"sp/form": {"trade": [i], "subst":
// [i]}}, "player": {"sp/form": [i]}, "partner": {"588": 616}}). Also: Karrablast <-> Shelmet (method 7, TUUSHIN_YUUGOU),
// which the shipped game always answers "no" to (EvolveManager.IsSatisfyEvolveConditionTrade) - here: the other one, not
// an Egg, without an Everstone. Dormant unless ZukanFormEx.Active (Luminescent mode + the mod's marker).
using System.Collections.Generic;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

public static class NatDexEvolveOptions
{
	public enum Kind { LevelUp, Item, Trade }

	static bool s_loaded;
	static readonly Dictionary<string, HashSet<int>> s_trade = new Dictionary<string, HashSet<int>>();
	static readonly Dictionary<string, HashSet<int>> s_subst = new Dictionary<string, HashSet<int>>();
	static readonly Dictionary<string, HashSet<int>> s_player = new Dictionary<string, HashSet<int>>();
	static readonly Dictionary<int, int> s_partner = new Dictionary<int, int>();

	public static void Reset() { s_loaded = false; }

	static void Load()
	{
		if (s_loaded)
			return;
		s_loaded = true;
		s_trade.Clear(); s_subst.Clear(); s_player.Clear(); s_partner.Clear();
		string p = PcPlatform.PcMods.ModFilePath("NatDex/evolve_options.json");
		if (p == null || !File.Exists(p))
			return;
		try
		{
			if (!(PcConvert.Json.Parse(File.ReadAllText(p)) is Dictionary<string, object> j))
				return;
			if (j.TryGetValue("trade", out var to) && to is Dictionary<string, object> td)
				foreach (var kv in td)
					if (kv.Value is Dictionary<string, object> e)
					{
						s_trade[kv.Key] = Ints(e, "trade");
						s_subst[kv.Key] = Ints(e, "subst");
					}
			if (j.TryGetValue("player", out var po) && po is Dictionary<string, object> pd)
				foreach (var kv in pd)
					s_player[kv.Key] = Ints(kv.Value);
			if (j.TryGetValue("partner", out var pa) && pa is Dictionary<string, object> pp)
				foreach (var kv in pp)
					if (int.TryParse(kv.Key, out int a) && kv.Value is long b)
						s_partner[a] = (int)b;
		}
		catch (System.Exception e)
		{
			UnityEngine.Debug.LogWarning("[NatDex] evolve_options.json: " + e.Message);
		}
	}

	static HashSet<int> Ints(Dictionary<string, object> e, string key) => e.TryGetValue(key, out var v) ? Ints(v) : new HashSet<int>();

	static HashSet<int> Ints(object v)
	{
		var s = new HashSet<int>();
		if (v is List<object> l)
			foreach (var x in l)
				if (x is long n)
					s.Add((int)n);
		return s;
	}

	public static bool TradeOn => PcPlatform.PcGameOptions.On("natdex.trade");

	/// <summary>EvolveManager's route loops: true = this route is not used under the current options.</summary>
	public static bool Skip(global::Pml.MonsNo monsno, ushort formno, int route, Kind kind)
	{
		if (!ZukanFormEx.Active)
			return false;
		Load();
		string key = (int)monsno + "/" + formno;
		if (s_trade.TryGetValue(key, out var trade))
		{
			if (TradeOn)
			{
				if (kind != Kind.Trade && s_subst[key].Contains(route))
					return true;              // Luminescent's replacement, off while trading is the way
			}
			else if (kind == Kind.Trade && trade.Contains(route))
				return true;                  // the original trade route, off in Luminescent's way
		}
		if (kind == Kind.LevelUp && s_player.TryGetValue(key, out var pl) && pl.Contains(route)
			&& PcPlatform.PcGameOptions.On("natdex.palafin") && !OtherPlayerHere())
			return true;
		return false;
	}

	/// <summary>Another player is in this player's multiplayer session.</summary>
	public static bool OtherPlayerHere()
	{
		var s = Udpr.Multiplayer.MpSession.Current;
		return s != null && s.Members.Count >= 2;
	}

	/// <summary>TUUSHIN_YUUGOU (Karrablast <-> Shelmet): traded for its partner species; null = not the mod's route (the
	/// shipped answer stands).</summary>
	public static bool? TradedForPartner(global::Pml.PokePara.CoreParam poke, global::Pml.PokePara.CoreParam pair)
	{
		if (!ZukanFormEx.Active)
			return null;
		Load();
		if (!s_partner.TryGetValue((int)poke.GetMonsNo(), out int want))
			return null;
		if (pair == null || pair.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG))
			return false;
		return (int)pair.GetMonsNo() == want && pair.GetItem() != 229;    // 229 = Everstone
	}
}
#endif
