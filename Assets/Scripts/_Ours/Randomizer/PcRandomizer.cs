#if !SWITCH
// PC: the wild Pokemon randomizer (which Pokemon appear where is
// randomized; set up in the start menu). The
// mechanic is Pokemon Infinite Fusion's (studied, not its code): a replacement is any Pokemon whose base stat total is within
// +-degree of the original's (the range widens by 5 every 10 tries so it never gets stuck), a legendary always becomes a
// legendary and a regular one only becomes one when allowed; two modes:
//   Global - one table for the whole game: a species becomes the same other species everywhere. Ours is near one-to-one (each
//            replacement used once while any is left), so far fewer species vanish than with Infinite Fusion's free draw.
//   Area   - every place on its own: a species in a place becomes another one there (the same in that place every time).
// Ours adds "keep evolution stage" (a first stage becomes a first stage ...). Options: static encounters, gift Pokemon,
// starters (first stage / any). Both modes, Global the default; static / gifts / starters as
// options; re-rollable from the start menu; degree as presets and a custom range.
//
// Kept per game beside its save: <the game's save folder>/randomizer.txt (key=value lines: the settings and the seed). The
// start menu's Randomizer page (PcStartMenu) writes it before the game loads; deleting the save gives the next new game a new
// seed; a save export carries it. Nothing else is stored: the tables are rebuilt from the seed at the first encounter, from
// the loaded game's own personal / evolution tables (vanilla 493, Luminescent's, the National Dex mod's), so they follow the
// data in use.
using System;
using System.Collections.Generic;
using System.IO;

public static class PcRandomizer
{
	public enum RMode { Off = 0, Global = 1, Area = 2 }
	public enum RStarters { Off = 0, FirstStage = 1, Any = 2 }

	/// <summary>The degree that means "any base stat total".</summary>
	public const int Anything = 1000;
	public static readonly (string label, int degree)[] Presets = { ("Close", 50), ("Loose", 100), ("Wild", 250), ("Anything", Anything) };
	public const int CustomMin = 25, CustomMax = 500;
	public const int PctMin = -50, PctMax = 100, FullyMin = 20;
	public static readonly int[] LevelPcts = { -50, -25, -10, 0, 10, 25, 50, 100 };
	public static readonly int[] FullyLevels = { 0, 30, 35, 40, 45, 50, 55, 60 };
	static int ClampPct(int n) => Math.Max(PctMin, Math.Min(PctMax, n));

	/// <summary>A level with a +-percent applied (1..100).</summary>
	public static int ScaleLevel(int level, int pct) => pct == 0 ? level : Math.Max(1, Math.Min(100, (int)Math.Round(level * (100 + pct) / 100.0, MidpointRounding.AwayFromZero)));

	public sealed class Settings
	{
		public RMode Mode = RMode.Off;
		public int Degree = 50;
		public bool KeepStage = true;
		public bool Legendaries;
		public RStarters Starters = RStarters.Off;
		public bool Statics;
		public bool Gifts;
		public bool FieldItems;
		public bool TrainerSpecies;
		public ulong Seed;
		// the level options (as in the usual ROM randomizers): wild and
		// trainer Pokemon levels +-percent, and Pokemon at or above a level come fully evolved (0 = off). They work with the
		// species left as they are too.
		public int WildLevelPct;
		public int TrainerLevelPct;
		public int FullyEvolvedLevel;
		string others = "";              // lines a newer Lustre wrote, kept as they are
		public bool LevelsOn => WildLevelPct != 0 || TrainerLevelPct != 0 || FullyEvolvedLevel > 0;

		public Settings Clone() => (Settings)MemberwiseClone();

		/// <summary>The same Pokemon appear with these settings as with the others (what is set but has no effect may differ).</summary>
		public bool PlaysAs(Settings o)
		{
			if (FieldItems != o.FieldItems || TrainerSpecies != o.TrainerSpecies || Mode != o.Mode || WildLevelPct != o.WildLevelPct || TrainerLevelPct != o.TrainerLevelPct || FullyEvolvedLevel != o.FullyEvolvedLevel) return false;
			// (the seed also picks the branch a line evolves into: FinalOf)
			if ((FieldItems || TrainerSpecies || Mode != RMode.Off || FullyEvolvedLevel > 0) && Seed != o.Seed) return false;
			if ((Mode != RMode.Off || TrainerSpecies) && (Degree != o.Degree || KeepStage != o.KeepStage || Legendaries != o.Legendaries)) return false;
			return Mode == RMode.Off || Starters == o.Starters && Statics == o.Statics && Gifts == o.Gifts;
		}

		/// <summary>The settings for the player, in the game's language (Describe is the log's).</summary>
		public string InWords()
		{
			string W(string english, params object[] args) => PcPlatform.PcStartMenuWords.W(english, args);
			string Percent(int by) => (by > 0 ? "+" : "") + by + "%";
			var l = new List<string>();
			if (Mode != RMode.Off)
			{
				l.Add(W(Mode == RMode.Global ? "Global" : "Per area"));
				l.Add(Degree >= Anything ? W("any stats") : W("±{0} stats", Degree));
			}
			if (FieldItems) l.Add(W("Randomize items"));
			if (TrainerSpecies) l.Add(W("Randomize trainer Pokémon"));
			if (WildLevelPct != 0) l.Add(W("wild levels {0}", Percent(WildLevelPct)));
			if (TrainerLevelPct != 0) l.Add(W("trainer levels {0}", Percent(TrainerLevelPct)));
			if (FullyEvolvedLevel > 0) l.Add(W("fully evolved from Lv. {0}", FullyEvolvedLevel));
			return l.Count > 0 ? string.Join(", ", l) : W("Off");
		}

		public string Describe()
		{
			string lv = (WildLevelPct != 0 ? ", wild levels " + (WildLevelPct > 0 ? "+" : "") + WildLevelPct + "%" : "")
				+ (TrainerLevelPct != 0 ? ", trainer levels " + (TrainerLevelPct > 0 ? "+" : "") + TrainerLevelPct + "%" : "")
				+ (FullyEvolvedLevel > 0 ? ", fully evolved from Lv. " + FullyEvolvedLevel : "");
			if (FieldItems) lv += ", field_items";
			if (TrainerSpecies) lv += ", trainer_species";
			if (Mode == RMode.Off) return LevelsOn || FieldItems || TrainerSpecies ? "Wild off" + lv : "Off";
			string d = Degree >= Anything ? "any stats" : "±" + Degree + " stats";
			return (Mode == RMode.Global ? "Global" : "Per area") + ", " + d + lv;
		}

		internal string ToText()
		{
			return "# the wild Pokemon randomizer for this game's save (the start menu's Randomizer page)\n"
				+ "mode=" + (int)Mode + "\ndegree=" + Degree + "\nkeep_stage=" + (KeepStage ? 1 : 0) + "\nlegendaries=" + (Legendaries ? 1 : 0)
				+ "\nstarters=" + (int)Starters + "\nstatics=" + (Statics ? 1 : 0) + "\ngifts=" + (Gifts ? 1 : 0)
				+ "\nfield_items=" + (FieldItems ? 1 : 0) + "\ntrainer_species=" + (TrainerSpecies ? 1 : 0) + "\nseed=" + Seed.ToString("X16")
				+ "\nwild_level=" + WildLevelPct + "\ntrainer_level=" + TrainerLevelPct + "\nfully_evolved=" + FullyEvolvedLevel + "\n" + others;
		}

		internal static Settings FromText(string text)
		{
			var s = new Settings();
			foreach (var raw in text.Split('\n'))
			{
				string line = raw.Trim();
				int eq = line.IndexOf('=');
				if (line.StartsWith("#") || eq <= 0) continue;
				string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
				int.TryParse(v, out int n);
				switch (k)
				{
					case "mode": s.Mode = (RMode)Math.Max(0, Math.Min(2, n)); break;
					case "degree": s.Degree = n >= Anything ? Anything : Math.Max(CustomMin, Math.Min(CustomMax, n)); break;
					case "keep_stage": s.KeepStage = n != 0; break;
					case "legendaries": s.Legendaries = n != 0; break;
					case "starters": s.Starters = (RStarters)Math.Max(0, Math.Min(2, n)); break;
					case "statics": s.Statics = n != 0; break;
					case "gifts": s.Gifts = n != 0; break;
					case "field_items": s.FieldItems = n != 0; break;
					case "trainer_species": s.TrainerSpecies = n != 0; break;
					case "seed": ulong.TryParse(v, System.Globalization.NumberStyles.HexNumber, null, out s.Seed); break;
					case "wild_level": s.WildLevelPct = ClampPct(n); break;
					case "trainer_level": s.TrainerLevelPct = ClampPct(n); break;
					case "fully_evolved": s.FullyEvolvedLevel = n <= 0 ? 0 : Math.Max(FullyMin, Math.Min(100, n)); break;
					default: s.others += line + "\n"; break;
				}
			}
			return s;
		}
	}

	// ---- the file ------------------------------------------------------------------------------------------------------------
	const string FileName = "randomizer.txt";

	public static string FileOf(string gameId) => Path.Combine(global::PcPlatform.PcSaveFiles.Folder(gameId), FileName);

	/// <summary>A game's randomizer settings (Off when it has none).</summary>
	public static Settings Read(string gameId)
	{
		try
		{
			string p = FileOf(gameId);
			if (File.Exists(p)) return Settings.FromText(File.ReadAllText(p));
		}
		catch (Exception e) { UnityEngine.Debug.LogWarning("PcRandomizer: " + e.Message); }
		return new Settings();
	}

	public static void Write(string gameId, Settings s)
	{
		try
		{
			if ((s.Mode != RMode.Off || s.FieldItems || s.TrainerSpecies) && s.Seed == 0) s.Seed = NewSeed();
			string p = FileOf(gameId);
			using var _ = global::PcPlatform.PcClosing.Writing();
			Directory.CreateDirectory(Path.GetDirectoryName(p));
			File.WriteAllText(p, s.ToText());
			if (gameId == global::PcPlatform.PcMods.Game) Invalidate();
		}
		catch (Exception e) { UnityEngine.Debug.LogWarning("PcRandomizer: " + e.Message); }
	}

	/// <summary>A new seed for this game's randomizer (the start menu's "Reshuffle", a deleted save's next new game).</summary>
	public static void Reshuffle(string gameId)
	{
		var s = Read(gameId);
		s.Seed = NewSeed();
		Write(gameId, s);
	}

	static ulong NewSeed()
	{
		var b = new byte[8];
		using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(b);
		ulong v = BitConverter.ToUInt64(b, 0);
		return v == 0 ? 1UL : v;
	}

	// ---- the game in play ----------------------------------------------------------------------------------------------------
	static Settings s_current;
	static Table s_table;

	/// <summary>The settings in use: in a multiplayer session the host's (MpRandomizer - players travelling together meet the
	/// same Pokemon), else the game's own (read once; the
	/// start menu's writes refresh it). The save's own file is never changed by a session.</summary>
	public static Settings Current => s_session ?? s_current ?? (s_current = Read(global::PcPlatform.PcMods.Game));
	static Settings s_session;

	/// <summary>The game's save is loaded: its settings are read now, not at their first use (another window may import another save).</summary>
	public static void Remember() => s_current ??= Read(global::PcPlatform.PcMods.Game);

	/// <summary>The settings of the save in play beside it again (PcSaveWriter: another window had put another save there).</summary>
	public static void WriteOwn()
	{
		var own = s_current;
		string p = FileOf(global::PcPlatform.PcMods.Game);
		if (own == null || !File.Exists(p) && own.Mode == RMode.Off && !own.LevelsOn && !own.FieldItems && !own.TrainerSpecies) return;
		try { File.WriteAllText(p, own.ToText()); }
		catch (Exception e) { UnityEngine.Debug.LogWarning("PcRandomizer: " + e.Message); }
	}

	/// <summary>A multiplayer session's randomizer (the host's), or null when the session ends: this player's own again.</summary>
	public static void SetSession(Settings s)
	{
		s_session = s?.Clone();
		s_table = null;
	}
	public static bool InSession => s_session != null;

	public const int RecordSize = 17;

	/// <summary>The settings as a fixed 17-byte record (MpRandomizer's wire): u8 format 2, u8 mode, u16 degree, u8 flags
	/// (1 keep stage, 2 legendaries, 4 statics, 8 gifts, 16 trainer_species, 32 field_items), u8 starters, u64 seed, s8 wild level %, s8 trainer level %, u8 fully
	/// evolved level.</summary>
	public static byte[] Pack(Settings s)
	{
		var b = new byte[RecordSize];
		b[0] = 2; b[1] = (byte)s.Mode;
		b[2] = (byte)(s.Degree & 0xFF); b[3] = (byte)(s.Degree >> 8);
		b[4] = (byte)((s.KeepStage ? 1 : 0) | (s.Legendaries ? 2 : 0) | (s.Statics ? 4 : 0) | (s.Gifts ? 8 : 0) | (s.TrainerSpecies ? 16 : 0) | (s.FieldItems ? 32 : 0));
		b[5] = (byte)s.Starters;
		for (int i = 0; i < 8; i++) b[6 + i] = (byte)(s.Seed >> (8 * i));
		b[14] = (byte)(sbyte)s.WildLevelPct; b[15] = (byte)(sbyte)s.TrainerLevelPct; b[16] = (byte)s.FullyEvolvedLevel;
		return b;
	}

	/// <summary>A received record, or null: every value in its range (anything else is refused, not clamped).</summary>
	public static Settings Unpack(byte[] b)
	{
		if (b == null || b.Length != RecordSize || b[0] != 2) return null;
		int wl = (sbyte)b[14], tl = (sbyte)b[15], fe = b[16];
		if (wl < PctMin || wl > PctMax || tl < PctMin || tl > PctMax || (fe != 0 && (fe < FullyMin || fe > 100))) return null;
		if (b[1] > 2 || b[5] > 2 || (b[4] & ~0x3F) != 0) return null;
		int deg = b[2] | (b[3] << 8);
		if (deg != Anything && (deg < CustomMin || deg > CustomMax)) return null;
		ulong seed = 0;
		for (int i = 0; i < 8; i++) seed |= (ulong)b[6 + i] << (8 * i);
		if ((b[1] != 0 || (b[4] & (16 | 32)) != 0) && seed == 0) return null;
		return new Settings
		{
			Mode = (RMode)b[1], Degree = deg, KeepStage = (b[4] & 1) != 0, Legendaries = (b[4] & 2) != 0, Statics = (b[4] & 4) != 0,
			FieldItems = (b[4] & 32) != 0, TrainerSpecies = (b[4] & 16) != 0, Gifts = (b[4] & 8) != 0, Starters = (RStarters)b[5], Seed = seed,
			WildLevelPct = wl, TrainerLevelPct = tl, FullyEvolvedLevel = fe,
		};
	}
	public static bool On => Current.Mode != RMode.Off;

	public static void Invalidate() { s_current = null; if (s_session == null) s_table = null; }

	// ---- what the game asks ----------------------------------------------------------------------------------------------------
	/// <summary>A wild Pokemon of the field (grass, caves, water, fishing, honey, the Great Marsh, the visible wild): its
	/// replacement in place `zone`. The form of the original is dropped (a replacement comes as its base form).</summary>
	public static int Wild(int monsNo, int zone) => Map(monsNo, zone, null);

	/// <summary>A field encounter's Pokemon (FieldEncount.LastProc / Luminescent's LastProc - every field encounter ends there:
	/// walking, surfing, fishing, Sweet Scent / Honey, the Poke Radar - its chain still compares the original species, before -,
	/// the Great Marsh, the visible wild - PcRollSymbol: its model is made from this result). Roamers keep theirs (their HP and
	/// place are kept by species). Luminescent's packed slot form (species | form << 16) goes with the original.</summary>
	public static void ApplyField(global::Dpr.Field.EncountResult result)
	{
		var st = Current;
		if (result == null || result.Enemy == null || (st.Mode == RMode.Off && !st.LevelsOn) || result.Type == global::Dpr.Field.EncountResult.BtlType.MovePoke) return;
		int zone = (int)global::PlayerWork.zoneID;
		for (int i = 0; i < result.Enemy.Length; i++)
		{
			int v = (int)result.Enemy[i], sp = v & 0xFFFF;
			if (sp <= 0) continue;
			int to = Wild(sp, zone);
			int lv = result.Level != null && i < result.Level.Length ? result.Level[i] : 0;
			if (lv > 0 && st.WildLevelPct != 0) { lv = ScaleLevel(lv, st.WildLevelPct); result.Level[i] = lv; }
			to = FullyEvolved(to, lv);
			if (to != sp) result.Enemy[i] = (global::Pml.MonsNo)to;
		}
	}

	/// <summary>A wild Pokemon's level with the wild level option (honey trees and the like - the field's own are in ApplyField).</summary>
	public static int WildLevel(int level) => ScaleLevel(level, Current.WildLevelPct);

	/// <summary>The species a Pokemon of this level comes as with "fully evolved from level" (its own when off, below the level,
	/// or already fully evolved); a branching line picks one branch by the seed.</summary>
	public static int FullyEvolved(int monsNo, int level)
	{
		var s = Current;
		if (s.FullyEvolvedLevel <= 0 || level < s.FullyEvolvedLevel || monsNo <= 0) return monsNo;
		var t = TableOrBuild();
		return t != null ? t.FinalOf(monsNo) : monsNo;
	}

	/// <summary>A trainer's Pokemon (TrainerSystem.createPokemon): its level with the trainer level option, then fully evolved
	/// from that level. True: it is another species, not only a later stage of its own, so the moves chosen for the original do not
	/// suit it.</summary>
	public static bool Trainer(ref ushort monsNo, ref ushort formNo, ref byte level)
	{
		var s = Current;
		bool other = false;
		if (s.TrainerSpecies && monsNo != 0)
		{
			// Both setup calls must draw the same species without advancing the battle RNG.
			int place = unchecked(((int)PlayerWork.zoneID * 257 + level) ^ 0x40000000);
			int pick = TableOrBuild()?.Pick(monsNo, place, null, false) ?? 0;
			if (pick > 0 && pick != monsNo) { monsNo = (ushort)pick; formNo = 0; other = true; }
		}
		if (!s.LevelsOn) return other;
		int lv = ScaleLevel(level, s.TrainerLevelPct);
		level = (byte)lv;
		int to = FullyEvolved(monsNo, lv);
		if (to != monsNo) { monsNo = (ushort)to; formNo = 0; }
		return other;
	}

	/// <summary>The Pokedex's habitat map for `monsNo` (ZukanHabitatTownmap): Global - the places of every species that becomes
	/// it (merged); Per area - nothing (the map's regions are not zones, so where a replacement lives is not known there: "not
	/// found" rather than the original's places); off - the game's own.</summary>
	public static global::XLSXContent.SheetDistributionTable Habitat(global::XLSXContent.SheetDistributionTable[] tables, int monsNo)
	{
		var own = tables != null && monsNo >= 0 && monsNo < tables.Length ? tables[monsNo] : null;
		if (!On) return own;
		var t = TableOrBuild();
		if (t == null) return own;
		var m = new global::XLSXContent.SheetDistributionTable();
		var parts = new List<global::XLSXContent.SheetDistributionTable>();
		if (Current.Mode == RMode.Global && tables != null)
			for (int o = 1; o < tables.Length; o++)
				if (tables[o] != null && t.Has(o) && t.Global(o) == monsNo) parts.Add(tables[o]);
		int[] Merge(Func<global::XLSXContent.SheetDistributionTable, int[]> f)
		{
			var set = new SortedSet<int>();
			foreach (var p in parts)
			{
				var a = f(p);
				if (a == null) continue;
				foreach (int v in a) { if (v == -1) break; set.Add(v); }
			}
			var r = new int[set.Count + 1];
			set.CopyTo(r);
			r[set.Count] = -1;
			return r;
		}
		m.BeforeMorning = Merge(p => p.BeforeMorning); m.BeforeDaytime = Merge(p => p.BeforeDaytime); m.BeforeNight = Merge(p => p.BeforeNight);
		m.AfterMorning = Merge(p => p.AfterMorning); m.AfterDaytime = Merge(p => p.AfterDaytime); m.AfterNight = Merge(p => p.AfterNight);
		m.Fishing = Merge(p => p.Fishing); m.PokemonTraser = Merge(p => p.PokemonTraser); m.HoneyTree = Merge(p => p.HoneyTree);
		return m;
	}

	/// <summary>A Grand Underground hideaway Pokemon: only species the Underground has data for.</summary>
	public static int Underground(int monsNo, int zone, Func<int, bool> allowed) => Map(monsNo, zone, allowed);

	public static int Static(int monsNo, int zone) => Current.Statics ? Map(monsNo, zone, null) : monsNo;
	public static int Gift(int monsNo, int zone) => Current.Gifts ? Map(monsNo, zone, null) : monsNo;

	/// <summary>A gift egg: only a first stage (or a Pokemon without evolutions) hatches.</summary>
	public static int Egg(int monsNo, int zone)
	{
		var s = Current;
		if (s.Mode == RMode.Off || !s.Gifts || monsNo <= 0) return monsNo;
		var t = TableOrBuild();
		if (t == null || !t.Has(monsNo)) return monsNo;
		int to = t.Pick(monsNo, zone ^ 0x4567, Table.FirstStageOnly, false);
		return to > 0 ? to : monsNo;
	}

	public static int Starter(int monsNo)
	{
		var s = Current;
		if (s.Mode == RMode.Off || s.Starters == RStarters.Off) return monsNo;
		var t = TableOrBuild();
		if (t == null) return monsNo;
		int to = t.Pick(monsNo, 0x5354, s.Starters == RStarters.FirstStage ? Table.FirstStageOnly : (Func<int, bool>)null, true);
		return to > 0 ? to : monsNo;
	}

	static int Map(int monsNo, int zone, Func<int, bool> allowed)
	{
		var s = Current;
		if (s.Mode == RMode.Off || monsNo <= 0) return monsNo;
		var t = TableOrBuild();
		if (t == null || !t.Has(monsNo)) return monsNo;
		int to = s.Mode == RMode.Global && allowed == null ? t.Global(monsNo) : t.Pick(monsNo, s.Mode == RMode.Global ? 0 : zone, allowed, false);
		return to > 0 ? to : monsNo;
	}

	/// <summary>Tests (PcTest "rnd check"): every species' replacement against the rules - the legendary rule, the evolution
	/// stage (when kept), the stat range (widened ones counted) - and how many different replacements Global uses.</summary>
	public static string Audit(int zone, out bool ok)
	{
		ok = false;
		var s = Current;
		var t = TableOrBuild();
		if (s.Mode == RMode.Off || t == null) return "randomizer off or no data";
		return t.Audit(s, zone, out ok);
	}

	static Table TableOrBuild()
	{
		if (s_table != null) return s_table;
		var all = global::Pml.Personal.PersonalSystem.Pc_AllPersonal;
		if (all == null || all.Personal == null) return null;
		try
		{
			s_table = new Table(Current, all, global::Pml.Personal.PersonalSystem.Pc_AllEvolve);
			UnityEngine.Debug.Log("[PcRandomizer] " + Current.Describe() + ": " + s_table.Count + " species to draw from, seed " + Current.Seed.ToString("X16"));
		}
		catch (Exception e) { UnityEngine.Debug.LogWarning("PcRandomizer: " + e); s_table = null; }
		return s_table;
	}

	// ---- the tables ------------------------------------------------------------------------------------------------------------
	// Legendary and mythical Pokemon, Ultra Beasts and the paradox legendaries (as Infinite Fusion's LEGENDARIES_LIST, for the
	// whole National Dex)
	static readonly HashSet<int> Legendary = MakeLegendary();

	/// <summary>A legendary or mythical species, an Ultra Beast or a paradox legendary.</summary>
	public static bool IsLegendary(int species) => Legendary.Contains(species);

	static HashSet<int> MakeLegendary()
	{
		var h = new HashSet<int> { 144, 145, 146, 150, 151, 243, 244, 245, 249, 250, 251, 494, 772, 773, 905 };
		void R(int a, int b) { for (int i = a; i <= b; i++) h.Add(i); }
		R(377, 386); R(480, 493); R(638, 649); R(716, 721); R(785, 809); R(888, 898); R(1001, 1004); R(1007, 1010); R(1014, 1017); R(1020, 1025);
		return h;
	}

	sealed class Table
	{
		readonly Settings s;
		readonly List<int> species = new List<int>();
		readonly Dictionary<int, int> bst = new Dictionary<int, int>();
		readonly Dictionary<int, int> stage = new Dictionary<int, int>();   // 0 alone, 1 first of a line, 3 middle, 2 last
		readonly Dictionary<int, int> globalMap = new Dictionary<int, int>();
		readonly Dictionary<long, int> picks = new Dictionary<long, int>();
		readonly Dictionary<int, List<int>> evoTo = new Dictionary<int, List<int>>();
		static Dictionary<int, int> s_stage;

		public int Count => species.Count;
		public bool Has(int sp) => bst.ContainsKey(sp);
		public static bool FirstStageOnly(int sp) => s_stage != null && s_stage.TryGetValue(sp, out int st) && (st == 1 || st == 0);

		public Table(Settings settings, global::XLSXContent.PersonalTable all, global::XLSXContent.EvolveTable evolve)
		{
			s = settings;
			var P = all.Personal;
			int end = Math.Min(P.Length - 1, global::Pml.MonsLimit.End);
			var hasPre = new HashSet<int>();
			var hasEvo = new HashSet<int>();
			if (evolve != null && evolve.Evolve != null)
				for (int i = 0; i < P.Length && i < evolve.Evolve.Length; i++)
				{
					var ar = evolve.Evolve[i].ar;
					if (ar == null || !P[i].valid_flag) continue;
					for (int j = 0; j + 4 < ar.Length; j += 5)
						if (ar[j] != 0 && ar[j + 2] != 0 && ar[j + 2] != P[i].monsno)
						{
							hasEvo.Add(P[i].monsno);
							hasPre.Add(ar[j + 2]);
							if (P[i].monsno == i)          // (the species' own row: its evolutions)
							{
								if (!evoTo.TryGetValue(i, out var l)) evoTo[i] = l = new List<int>();
								if (!l.Contains(ar[j + 2])) l.Add(ar[j + 2]);
							}
						}
				}
			for (int sp = 1; sp <= end; sp++)
			{
				var r = P[sp];
				if (r == null || !r.valid_flag || r.monsno != sp) continue;
				if (sp == (int)global::Pml.MonsLimit.TamagoNo || sp == (int)global::Pml.MonsLimit.DameTamagoNo) continue;
				species.Add(sp);
				bst[sp] = r.basic_hp + r.basic_atk + r.basic_def + r.basic_agi + r.basic_spatk + r.basic_spdef;
				stage[sp] = (hasPre.Contains(sp) ? 2 : 0) | (hasEvo.Contains(sp) ? 1 : 0);
			}
			s_stage = stage;
			BuildGlobal();
		}

		// one table: each species in a random order takes a replacement not yet used when one fits (else any that fits)
		void BuildGlobal()
		{
			var rng = new Rng(s.Seed ^ 0x9E3779B97F4A7C15UL);
			var order = new List<int>(species);
			for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
			var unused = new HashSet<int>(species);
			foreach (int sp in order)
			{
				// the rules first, one-to-one second: an unused replacement that keeps every rule, else a used one that does,
				// then the evolution stage may give way (unused, used), last the legendary rule (2026-11-28: with "Anything" and
				// legendaries allowed, ordinary species used up the legendaries and the last legendaries became ordinary)
				int to = Choose(sp, rng, x => unused.Contains(x), 0);
				if (to <= 0) to = Choose(sp, rng, null, 0);
				if (to <= 0) to = Choose(sp, rng, x => unused.Contains(x), 1);
				if (to <= 0) to = Choose(sp, rng, null, 2);
				if (to <= 0) to = sp;
				globalMap[sp] = to;
				unused.Remove(to);
			}
		}

		public int Global(int sp) => globalMap.TryGetValue(sp, out int to) ? to : sp;

		/// <summary>The end of sp's evolution line (a branch picked by the seed and the species; at most 4 steps).</summary>
		public int FinalOf(int sp)
		{
			int cur = sp;
			for (int step = 0; step < 4; step++)
			{
				if (!evoTo.TryGetValue(cur, out var next) || next.Count == 0) break;
				var valid = next.FindAll(x => bst.ContainsKey(x));
				if (valid.Count == 0) break;
				var rng = new Rng(s.Seed ^ ((ulong)(uint)cur * 0x9FB21C651E98DF25UL) ^ 0xF00DUL);
				cur = valid[rng.Next(valid.Count)];
			}
			return cur;
		}

		public string Audit(Settings st, int zone, out bool ok)
		{
			int legendBad = 0, stageBad = 0, wide = 0, self = 0, n = 0;
			long diff = 0;
			var distinct = new HashSet<int>();
			foreach (int sp in species)
			{
				int to = st.Mode == RMode.Global ? Global(sp) : Pick(sp, zone, null, false);
				if (to <= 0) continue;
				n++;
				distinct.Add(to);
				if (to == sp) self++;
				bool l0 = Legendary.Contains(sp), l1 = Legendary.Contains(to);
				if ((l0 && !l1) || (!l0 && l1 && !st.Legendaries)) legendBad++;
				if (st.KeepStage && stage[sp] != stage[to]) stageBad++;
				int d = Math.Abs(bst[to] - bst[sp]);
				diff += d;
				if (st.Degree < Anything && d > st.Degree) wide++;
			}
			// (a rule may only give way when nothing at all fits - rare: count it, fail when it is more than a handful)
			ok = n > 0 && legendBad <= 3 && stageBad <= 10;
			return st.Describe() + ": " + n + " species, " + distinct.Count + " different replacements, " + self + " kept their own, legendary rule broken "
				+ legendBad + ", stage changed " + stageBad + ", beyond the range " + wide + " (widened), mean stat difference " + (n > 0 ? diff / n : 0);
		}

		/// <summary>A replacement for `sp` drawn for `place` (the same every time for the same place and species).</summary>
		public int Pick(int sp, int place, Func<int, bool> allowed, bool starter)
		{
			long key = ((long)place << 32) ^ ((long)sp << 1) ^ (starter ? 1L : 0L) ^ (allowed != null ? 0x40000000L : 0L);
			bool cached = picks.TryGetValue(key, out int to);
			// the cache key cannot tell two predicates apart: a hit is used only when it satisfies this call's predicate (every
			// real caller passes the same predicate, so their picks are unchanged); otherwise the pick is drawn again, not cached
			if (cached && (allowed == null || to <= 0 || allowed(to))) return to;
			var rng = new Rng(s.Seed ^ ((ulong)(uint)place * 0xD6E8FEB86659FD93UL) ^ ((ulong)(uint)sp * 0xA0761D6478BD642FUL) ^ (starter ? 0x5DEECE66DUL : 0UL));
			to = Choose(sp, rng, allowed);
			if (to <= 0 && allowed != null) to = allowed(sp) ? sp : 0;
			if (!cached) picks[key] = to;
			return to;
		}

		// Infinite Fusion's draw: a random species until one fits - stats within +-degree (widened by 5 every 10 tries), the
		// legendary rule, ours: the same evolution stage; candidates limited by `allowed`. The rules relax in that order when
		// nothing is left (stage first, then legendary), never the allowed list.
		int Choose(int sp, Rng rng, Func<int, bool> allowed, int maxRelax = 2)
		{
			if (!bst.TryGetValue(sp, out int b)) return 0;
			bool legend = Legendary.Contains(sp);
			int st = stage[sp];
			for (int relax = 0; relax <= maxRelax; relax++)
			{
				var cands = new List<int>();
				foreach (int c in species)
				{
					if (allowed != null && !allowed(c)) continue;
					if (relax < 2)
					{
						bool cl = Legendary.Contains(c);
						if (legend ? !cl : (cl && !s.Legendaries)) continue;
					}
					if (relax < 1 && s.KeepStage && stage[c] != st) continue;
					cands.Add(c);
				}
				if (cands.Count == 0) continue;
				if (s.Degree >= Anything) return cands[rng.Next(cands.Count)];
				int deg = s.Degree;
				for (int tries = 0; tries < 2000; tries++)
				{
					int c = cands[rng.Next(cands.Count)];
					if (Math.Abs(bst[c] - b) <= deg) return c;
					if (tries % 10 == 9) deg += 5;
				}
				return cands[rng.Next(cands.Count)];
			}
			return 0;
		}
	}

	// Only common BDSP items are eligible. Keep key items, fossils, special balls,
	// mod IDs and unknown IDs out of both sides of the draw.
	static bool CommonItem(int id) =>
		id is >= 1 and <= 4 or >= 6 and <= 15 or >= 17 and <= 41 or >= 45 and <= 63
			or >= 72 and <= 94 or >= 106 and <= 110 or >= 149 and <= 215
			or >= 217 and <= 224 or >= 226 and <= 259 or >= 265 and <= 327;

	internal static int RollItem(int id, ulong seed, int zone)
	{
		// Keep TM01-TM92 in their own pool so the script can still name the move.
		bool tm = id >= 328 && id <= 419;
		if (!tm && !CommonItem(id)) return id;
		var rng = new Rng(seed ^ ((ulong)(uint)zone << 32) ^ (uint)id);
		if (tm) return 328 + (id - 328 + 1 + rng.Next(91)) % 92;
		int pick;
		do { pick = 1 + rng.Next(327); } while (pick == id || !CommonItem(pick));
		return pick;
	}

	// The bag check, award and following message must refer to the same item.
	// Limit substitutions in dialogue to the last reward in this event.
	static int rewardFrom, rewardTo;
	public static int ScriptReward(int id)
	{
		var s = Current;
		rewardFrom = id;
		return rewardTo = s.FieldItems ? RollItem(id, s.Seed, (int)PlayerWork.zoneID) : id;
	}
	public static int RewardName(int id) => id != 0 && id == rewardFrom ? rewardTo : id;
	public static void EndReward() => rewardFrom = 0;

	// a small seeded generator (splitmix64): the same seed gives the same tables on every PC and version
	sealed class Rng
	{
		ulong x;
		public Rng(ulong seed) { x = seed; }
		public ulong NextU()
		{
			ulong z = (x += 0x9E3779B97F4A7C15UL);
			z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
			z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
			return z ^ (z >> 31);
		}
		public int Next(int n) => n <= 1 ? 0 : (int)(NextU() % (ulong)n);
	}
}
#endif
