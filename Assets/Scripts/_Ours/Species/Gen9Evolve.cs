#if !SWITCH
// National Dex mod: Scarlet / Violet's evolution methods that have a counterpart here (2026-11-27).
//  52 / 53 (Tandemaus -> Maushold, level 25 from the route's level) and 57 / 58 (Dunsparce -> Dudunsparce, knowing move
//     <param>): Violet's pairs of routes, one per form - the rare form (Family of Three, three segments) when the Pokemon's
//     fixed random value is a multiple of 100 (Violet: its encryption constant; here its personal value, as Wurmple's
//     Silcoon / Cascoon split uses it), so each Pokemon always takes the same one.
//  54 COINS: level up with <param> Gimmighoul Coins (item 2137) in the bag, which the evolution USES UP - Gimmighoul ->
//     Gholdengo (Violet: 999 coins, kept; 100 here, consumed - the mod's data sets the 100).
//  50 WALK_STEPS (Violet's own number): level up after walking <param> steps with it OUT OF ITS BALL - Pawmo, Bramblin,
//     Rellor (1000). Violet counts steps in Let's Go mode (the Pokemon walking beside you); here: while it is the walking
//     partner (FieldWalkingManager's partner, shown on a map that allows it), as walking with Pokemon is a
//     feature of BDSP. Counted in FieldPlayerEntity.UpdateWalkCount, per Pokemon (personal value + trainer ID, as NzRun.Identity),
//     capped at 65535, dropped once it evolves.
// Saved in the National Dex side file (ZukanFormEx's "<save>.dexex", format 2 adds this section after the form records:
// u32 "STEP", i32 count, count x (u64 identity, u16 steps)). Dormant unless ZukanFormEx.Active (Luminescent mode + the
// mod's marker) - the evolution rows that use method 50 exist only in the mod's data.
using System.Collections.Generic;

public static class Gen9Evolve
{
	public const int WALK_STEPS = 50;
	public const int LEVEL_COMMON = 52, LEVEL_RARE = 53, WAZA_COMMON = 57, WAZA_RARE = 58, COINS = 54;
	public const int GIMMIGHOUL_COIN = 2137;
	public const uint StepMagic = 0x50455453;    // "STEP"
	static readonly Dictionary<ulong, ushort> s_steps = new Dictionary<ulong, ushort>();

	public static void Reset() { s_steps.Clear(); }

	public static ulong Identity(global::Pml.PokePara.CoreParam pp)
	{
		return ((ulong)pp.GetPersonalRnd() << 32) | pp.GetID();
	}

	/// <summary>FieldPlayerEntity.UpdateWalkCount: the player walked <paramref name="steps"/> steps.</summary>
	public static void OnWalk(int steps)
	{
		if (steps <= 0 || !ZukanFormEx.Active)
			return;
		var fw = global::FieldManager.fwMng;
		var pp = fw != null ? fw.PartnerPokeParam : null;
		if (pp == null || pp.IsNull() || pp.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG))
			return;
		if (fw.GetPartnerPokeController() == null || !fw.IsCanTurearuki(pp))
			return;                                   // (not out walking: a map without partners, surfing, fainted)
		if (!WantsSteps(pp))
			return;
		ulong id = Identity(pp);
		s_steps.TryGetValue(id, out ushort n);
		s_steps[id] = (ushort)System.Math.Min(65535, n + steps);
	}

	// only Pokemon with a step evolution route are counted (the side file stays small)
	static bool WantsSteps(global::Pml.PokePara.CoreParam pp)
	{
		try
		{
			global::Pml.Personal.PersonalSystem.LoadEvolutionTable(pp.GetMonsNo(), pp.GetFormNo());
			int n = global::Pml.Personal.PersonalSystem.GetEvolutionRouteNum();
			for (int i = 0; i < n; i++)
				if ((int)global::Pml.Personal.PersonalSystem.GetEvolutionCondition((byte)i) == WALK_STEPS)
					return true;
		}
		catch (System.Exception)
		{
		}
		return false;
	}

	public static int Steps(global::Pml.PokePara.CoreParam pp)
	{
		return pp != null && s_steps.TryGetValue(Identity(pp), out ushort n) ? n : 0;
	}

	/// <summary>EvolveManager: the level-up condition for Violet's methods; null = not one of them.</summary>
	public static bool? Satisfied(int cond, ushort param, global::Pml.PokePara.CoreParam poke)
	{
		switch (cond)
		{
			case WALK_STEPS:
				return ZukanFormEx.Active && Steps(poke) >= param;
			case LEVEL_COMMON:
				return ZukanFormEx.Active && !Rare(poke);
			case LEVEL_RARE:
				return ZukanFormEx.Active && Rare(poke);
			case WAZA_COMMON:
				return ZukanFormEx.Active && !Rare(poke) && poke.HaveWaza((global::Pml.WazaNo)param);
			case WAZA_RARE:
				return ZukanFormEx.Active && Rare(poke) && poke.HaveWaza((global::Pml.WazaNo)param);
			case COINS:
				return ZukanFormEx.Active && Coins() >= param;
		}
		return null;
	}

	// the 1-in-100 form of Violet's paired routes, fixed per Pokemon
	public static bool Rare(global::Pml.PokePara.CoreParam poke)
	{
		return poke.GetPersonalRnd() % 100 == 0;
	}

	public static void Evolved(global::Pml.PokePara.CoreParam poke)
	{
		if (poke != null)
			s_steps.Remove(Identity(poke));
	}

	public static int Coins()
	{
		var info = global::ItemWork.GetItemInfo(GIMMIGHOUL_COIN);
		return info != null ? info.count : 0;
	}

	// ---- where the coins come from (slowly: 999 take quite a while in Violet too) ----
	// Violet: a wild Chest Gimmighoul beaten or caught 10-777, a Roaming one 1-200 (Bulbapedia). Here the amounts are
	// Violet's divided by 10, as the requirement (999 -> 100), weighted to the low end: 1 + 76 * r^6 per Gimmighoul (about
	// 12 on average, most often 1-3); the walking partner finds one coin now and then (BDSP's own item finds, ~1 per 4
	// hours: a Gimmighoul / Gholdengo partner half of its finds, any other partner 1 in 10).
	public const int BAG_MAX = 999;
	public const int MONS_GIMMIGHOUL = 999, MONS_GHOLDENGO = 1000;
	public static int LastBattleCoins { get; private set; }

	public static int BattleCoins(System.Random rng)
	{
		double r = rng.NextDouble();
		return 1 + (int)(76 * System.Math.Pow(r, 6));
	}

	/// <summary>EncountTools.OnPostBattle: a won / caught WILD battle - coins for each Gimmighoul on the other side.</summary>
	public static void AfterWildBattle(global::Dpr.Battle.Logic.BATTLE_SETUP_PARAM bsp)
	{
		LastBattleCoins = 0;
		if (!ZukanFormEx.Active || bsp == null || bsp.competitor != global::Dpr.Battle.Logic.BtlCompetitor.BTL_COMPETITOR_WILD)
			return;
		var enemy = bsp.party != null && bsp.party.Length > 1 ? bsp.party[1] : null;
		if (enemy == null)
			return;
		var rng = new System.Random();
		int add = 0;
		for (uint i = 0; i < enemy.GetMemberCount(); i++)
		{
			var pp = enemy.GetMemberPointer(i);
			if (pp != null && (int)pp.GetMonsNo() == MONS_GIMMIGHOUL)
				add += BattleCoins(rng);
		}
		add = System.Math.Min(add, BAG_MAX - Coins());
		if (add <= 0)
			return;
		global::ItemWork.AddItem(GIMMIGHOUL_COIN, add);
		LastBattleCoins = add;
		global::UnityEngine.Debug.Log("[NatDex] Gimmighoul Coins +" + add + " (now " + Coins() + ")");
	}

	/// <summary>FieldPokeTalkModel: the item the walking partner just found -> a Gimmighoul Coin some of the time.</summary>
	public static int PartnerFind(global::Pml.PokePara.PokemonParam partner, int found)
	{
		if (!ZukanFormEx.Active || partner == null || Coins() >= BAG_MAX)
			return found;
		int m = (int)partner.GetMonsNo();
		int chance = (m == MONS_GIMMIGHOUL || m == MONS_GHOLDENGO) ? 50 : 10;
		return global::UnityEngine.Random.Range(0, 100) < chance ? GIMMIGHOUL_COIN : found;
	}

	/// <summary>CoreParam.Evolve: an evolution by Violet's methods happened - what it uses up (the coins).</summary>
	public static void OnEvolve(int cond, ushort param, global::Pml.PokePara.CoreParam poke)
	{
		if (cond == WALK_STEPS)
			Evolved(poke);
		else if (cond == COINS && ZukanFormEx.Active && param > 0)
			global::ItemWork.SubItem(GIMMIGHOUL_COIN, param);
	}

	// PcTest: set a Pokemon's count directly
	public static void SetSteps(global::Pml.PokePara.CoreParam pp, int n)
	{
		s_steps[Identity(pp)] = (ushort)System.Math.Max(0, System.Math.Min(65535, n));
	}

	public static bool HasData => s_steps.Count > 0;

	public static void Write(List<byte> body)
	{
		Put32(body, (int)StepMagic);
		Put32(body, s_steps.Count);
		foreach (var kv in s_steps)
		{
			Put32(body, (int)kv.Key);
			Put32(body, (int)(kv.Key >> 32));
			body.Add((byte)kv.Value); body.Add((byte)(kv.Value >> 8));
		}
	}

	/// <summary>Reads the section at <paramref name="o"/> (bounded by <paramref name="end"/>); returns where it ends.</summary>
	public static int Read(byte[] f, int o, int end)
	{
		s_steps.Clear();
		if (o + 8 > end || Get32(f, o) != (int)StepMagic)
			return o;
		int count = Get32(f, o + 4);
		o += 8;
		for (int i = 0; i < count && o + 10 <= end; i++, o += 10)
		{
			ulong id = (uint)Get32(f, o) | ((ulong)(uint)Get32(f, o + 4) << 32);
			s_steps[id] = (ushort)(f[o + 8] | (f[o + 9] << 8));
		}
		return o;
	}

	static void Put32(List<byte> b, int v)
	{
		b.Add((byte)v); b.Add((byte)(v >> 8)); b.Add((byte)(v >> 16)); b.Add((byte)(v >> 24));
	}

	static int Get32(byte[] b, int o)
	{
		return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);
	}
}
#endif
