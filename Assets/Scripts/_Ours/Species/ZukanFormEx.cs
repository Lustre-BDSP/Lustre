#if !SWITCH
// National Dex mod: per-form Pokedex flags for every species with forms (the base game's rules - a form,
// sex and shiny look unlock when seen). The base game keeps per-form flags (normal / shiny per form) for 13 Sinnoh
// species only, in fixed save arrays (ZukanWork.GetFormFlags); Alolan Rattata and every other form had nowhere to go.
// Here: one bool[] per species and colour, sized by the species' form count, handed out by ZukanWork.GetFormFlags for the
// species it has no array for - SetPoke / IsGet then work on it as on the built-in ones.
// Dormant unless Luminescent mode and the National Dex mod (its marker NatDex/natdex.json, beside AssetAssistant/) are on.
// Stored in the save's "<save>.dexex" side file, free in Luminescent mode (ZukanWorkEx is off there - Luminescent packs
// its Pokedex into the save): magic "DXFM", u16 format 1, u16 0, i32 record count, the save's 16 pairing bytes (as
// ZukanWorkEx), records (u16 monsno, u8 form count, u8 0, then form count bytes: bit 0 seen normal, bit 1 seen shiny, bits 2-5
// (2026-12-23) as a normal male, normal female, shiny male and shiny female),
// format 2 (2026-11-27): then Gen9Evolve's step section and parts of the form u32 mark, u16 version, u16 length, content: (2026-12-23) the
// distortion rifts' (RiftSet); a CRC32.
// Later versions: something new goes into a part of its own; a Lustre that does not know a part writes it back as it was. A change to the records,
// the steps or the header raises Format: an older Lustre then neither uses the file nor writes over it (PcSaveVersions tells the player first).
// Old saves: a species' array is created the first time the dex asks for it, with form 0 set when the save's own sex
// flags already show the species in that colour - so a species seen before the mod stays seen.
using System.Collections.Generic;

public static class ZukanFormEx
{
	const uint Magic = 0x4D465844;            // "DXFM"
	const ushort Format = 2;             // (2: + the Gen9Evolve step section after the form records)
	static readonly List<byte[]> s_others = new List<byte[]>();       // parts a newer Lustre added, as read
	static bool s_newer;                 // the loaded save's file is a newer Lustre's: it stays as it is
	static readonly Dictionary<uint, bool[]> s_normal = new Dictionary<uint, bool[]>();
	static readonly Dictionary<uint, bool[]> s_shiny = new Dictionary<uint, bool[]>();
	// Which sexes of a form were seen, in the bits of the file; 0: not known (seen before these were kept).
	static readonly Dictionary<uint, byte[]> s_sexes = new Dictionary<uint, byte[]>();
	/// <summary>Luminescent mode with the National Dex mod loaded (asked each time: the start menu can switch games).</summary>
	public static bool Active => global::Lumi.LumiMode.On && PcPlatform.PcMods.HasModFile("NatDex/natdex.json");

	public static void Reset()
	{
		s_normal.Clear();
		s_shiny.Clear();
		s_sexes.Clear();
		s_others.Clear();
		s_newer = false;
		global::Gen9Evolve.Reset();
		global::Mega.BondEncounter.Load(0);
		global::NatDex.Rifts.Reset();
	}

	static int FormCount(uint monsno)
	{
		try
		{
			var p = global::Pml.Personal.PersonalSystem.GetPersonalData((global::Pml.MonsNo)monsno, 0);
			return p != null ? p.form_max : 0;
		}
		catch (System.Exception)
		{
			return 0;
		}
	}

	// A save can predate an import that added forms (e.g. Ogerpon 4 -> 8).
	// Resolve capacity at use, when Personal is available. Never discard a
	// sighting just because this install currently supplies fewer forms.
	static bool[] Existing(Dictionary<uint, bool[]> map, uint monsno, int capacity)
	{
		if (!map.TryGetValue(monsno, out var flags))
			return null;
		if (flags.Length < capacity)
		{
			System.Array.Resize(ref flags, capacity);
			map[monsno] = flags;
		}
		return flags;
	}

	/// <summary>ZukanWork.GetFormFlags for a species without a built-in array: this species' flags in that colour, or null
	/// (not active, or the species has one form).</summary>
	public static bool[] Flags(uint monsno, bool color)
	{
		if (!Active)
			return null;
		var map = color ? s_shiny : s_normal;
		int n = FormCount(monsno);
		var a = Existing(map, monsno, n);
		if (a != null)
			return a;
		if (n <= 1)
			return null;
		// both colours at once, each with its own baseline: the side file stores them together, and a colour that was never
		// created would be written (and read back) as an all-false array that hides the save's own sighting
		if (!s_normal.ContainsKey(monsno)) { var x = new bool[n]; x[0] = SeenBefore(monsno, false); s_normal[monsno] = x; }
		if (!s_shiny.ContainsKey(monsno)) { var y = new bool[n]; y[0] = SeenBefore(monsno, true); s_shiny[monsno] = y; }
		return map[monsno];
	}

	/// <summary>ZukanWork.FormFlagsFor: a species WITH a built-in array (13 Sinnoh species) whose form count grew past it
	/// (Arceus: 18 -> 19 forms) - its flags for every form here, only the forms past <paramref name="builtin"/> used.</summary>
	public static bool[] Overflow(uint monsno, bool color, int builtin)
	{
		if (!Active)
			return null;
		var map = color ? s_shiny : s_normal;
		int n = FormCount(monsno);
		var a = Existing(map, monsno, n);
		if (a != null)
			return a;
		if (n <= builtin)
			return null;
		a = new bool[n];
		map[monsno] = a;
		return a;
	}

	static int SexBit(byte sex, bool color) { return 4 << (sex + (color ? 2 : 0)); }

	/// <summary>A Pokemon of that sex (0 male, 1 female) and form is recorded as seen (before the save's own flags take it).
	/// known: the form was in the record already.</summary>
	public static void SeeSex(uint monsno, byte sex, int form, bool color, bool known)
	{
		if (sex > 1 || form < 0 || !Active || !s_normal.ContainsKey(monsno) && !s_shiny.ContainsKey(monsno))
			return;
		if (!s_sexes.TryGetValue(monsno, out var seen) || seen.Length <= form)
		{
			System.Array.Resize(ref seen, form + 1);
			s_sexes[monsno] = seen;
		}
		// (seen in an older save: the sexes the species was seen in stay)
		if (known)
		{
			// (both asked before either is written: the first bit makes the record speak for itself)
			bool male = SexSeen(monsno, 0, form, color), female = SexSeen(monsno, 1, form, color);
			if (male) seen[form] |= (byte)SexBit(0, color);
			if (female) seen[form] |= (byte)SexBit(1, color);
		}
		seen[form] |= (byte)SexBit(sex, color);
	}

	/// <summary>Whether a form that is in the record was seen in that sex. A record from before the sexes were kept has them for the
	/// species only.</summary>
	public static bool SexSeen(uint monsno, byte sex, int form, bool color)
	{
		if (sex > 1 || !Active)
			return true;
		int seen = s_sexes.TryGetValue(monsno, out var all) && form < all.Length ? all[form] : 0;
		if ((seen & (SexBit(0, color) | SexBit(1, color))) != 0)
			return (seen & SexBit(sex, color)) != 0;
		return global::Lumi.SaveDex.ZukanWork_IsGetSexFlag(monsno, sex, color) || !global::Lumi.SaveDex.ZukanWork_IsGetSexFlag(monsno, (byte)(1 - sex), color);
	}

	/// <summary>A species' record as kept, for the tests: per form the flags and sexes, then the save's own four flags.</summary>
	internal static string Describe(uint monsno)
	{
		string Bits(bool[] flags) { return flags == null ? "-" : string.Concat(System.Array.ConvertAll(flags, f => f ? "1" : "0")); }
		s_normal.TryGetValue(monsno, out var a);
		s_shiny.TryGetValue(monsno, out var b);
		s_sexes.TryGetValue(monsno, out var c);
		string own = "";
		for (byte s = 0; s < 4; s++) own += global::Lumi.SaveDex.ZukanWork_IsGetSexFlag(monsno, (byte)(s & 1), s > 1) ? "1" : "0";
		return "normal " + Bits(a) + " shiny " + Bits(b) + " sexes " + (c == null ? "-" : System.BitConverter.ToString(c)) + " save " + own;
	}

	// the save's own sex flags for the species in that colour (Luminescent's packed arrays)
	static bool SeenBefore(uint monsno, bool color)
	{
		try
		{
			return global::Lumi.SaveDex.ZukanWork_IsGetSexFlags(monsno, color);
		}
		catch (System.Exception)
		{
			return false;
		}
	}

	/// <summary>A side file of a newer Lustre, which this one cannot read.</summary>
	public static bool Newer(byte[] file) { return file != null && file.Length >= 8 && Get32(file, 0) == (int)Magic && (file[4] | file[5] << 8) > Format; }

	/// <summary>The side file for a save. Also with the National Dex off: what was loaded goes along, so it is there when the mod is back.</summary>
	public static byte[] BuildSaveFile(byte[] saveBuffer)
	{
		if (s_newer || (s_normal.Count == 0 && s_shiny.Count == 0 && !global::Gen9Evolve.HasData && global::Mega.BondEncounter.LastDay == 0 && !global::NatDex.Rifts.HasData && s_others.Count == 0))
			return null;
		var keys = new SortedSet<uint>(s_normal.Keys);
		keys.UnionWith(s_shiny.Keys);
		var body = new List<byte>();
		foreach (uint m in keys)
		{
			s_normal.TryGetValue(m, out var a);
			s_shiny.TryGetValue(m, out var b);
			s_sexes.TryGetValue(m, out var sexes);
			int n = System.Math.Max(a?.Length ?? 0, b?.Length ?? 0);
			body.Add((byte)m); body.Add((byte)(m >> 8)); body.Add((byte)n); body.Add(0);
			for (int f = 0; f < n; f++)
				body.Add((byte)((a != null && f < a.Length && a[f] ? 1 : 0) | (b != null && f < b.Length && b[f] ? 2 : 0)
					| (sexes != null && f < sexes.Length ? sexes[f] : 0)));
		}
		global::Gen9Evolve.Write(body);
		if (!s_others.Exists(p => Get32(p, 0) == PcPlatform.RiftSet.Mark)) global::NatDex.Rifts.Write(body);
		foreach (var part in s_others) body.AddRange(part);
		byte[] file = new byte[32 + body.Count + 4];
		Put32(file, 0, (int)Magic);
		file[4] = (byte)Format; file[5] = 0;
		Put32(file, 8, keys.Count);
		// Reserved header word, covered by the CRC and zero in earlier versions.
		Put32(file, 12, global::Mega.BondEncounter.LastDay);
		byte[] hash = ZukanWorkEx.SaveHashOf(saveBuffer);
		System.Array.Copy(hash, 0, file, 16, 16);
		body.CopyTo(file, 32);
		Put32(file, file.Length - 4, (int)ZukanWorkEx.Crc32Of(file, 0, file.Length - 4));
		return file;
	}

	/// <summary>Reads the side file of the loaded save; false (and nothing read) for another format, another save or a bad CRC.</summary>
	public static bool ApplyLoaded(byte[] file, byte[] saveHash)
	{
		Reset();
		if (file == null || file.Length < 36 || Get32(file, 0) != (int)Magic)
			return false;
		if (Newer(file))
		{
			global::UnityEngine.Debug.LogWarning("ZukanFormEx: the form side file has format " + (file[4] | (file[5] << 8)) + ", a newer Lustre's - not read, left as it is");
			s_newer = true;
			return false;
		}
		if (file[4] < 1 || Get32(file, file.Length - 4) != (int)ZukanWorkEx.Crc32Of(file, 0, file.Length - 4))
			return false;
		if (saveHash == null || saveHash.Length != 16)
			return false;
		for (int i = 0; i < 16; i++)
			if (file[16 + i] != saveHash[i])
			{
				global::UnityEngine.Debug.LogWarning("ZukanFormEx: the form side file belongs to another save - ignored");
				return false;
			}
		global::Mega.BondEncounter.Load(Get32(file, 12));
		int count = Get32(file, 8), o = 32;
		for (int r = 0; r < count && o + 4 <= file.Length - 4; r++)
		{
			uint m = (uint)(file[o] | (file[o + 1] << 8));
			int n = file[o + 2];
			o += 4;
			if (o + n > file.Length - 4)
				break;
			var a = new bool[n];
			var b = new bool[n];
			var sexes = new byte[n];
			for (int f = 0; f < n; f++)
			{
				a[f] = (file[o + f] & 1) != 0;
				b[f] = (file[o + f] & 2) != 0;
				sexes[f] = (byte)(file[o + f] & 0x3c);
			}
			// a colour stored all-false (an older file written while only the other colour had been asked for) gets the
			// baseline back: form 0 seen when the save's own sex flags show the species in that colour
			if (n > 0 && !System.Array.Exists(a, v => v) && SeenBefore(m, false)) a[0] = true;
			if (n > 0 && !System.Array.Exists(b, v => v) && SeenBefore(m, true)) b[0] = true;
			s_normal[m] = a;
			s_shiny[m] = b;
			s_sexes[m] = sexes;
			o += n;
		}
		if (file[4] >= 2)
		{
			int end = file.Length - 4;
			o = global::Gen9Evolve.Read(file, o, end);
			for (int next; o + 8 <= end && (next = o + 8 + (file[o + 6] | file[o + 7] << 8)) <= end; o = next)
			{
				if (Get32(file, o) == PcPlatform.RiftSet.Mark && (file[o + 4] | file[o + 5] << 8) == PcPlatform.RiftSet.Version)
				{
					global::NatDex.Rifts.Read(file, o, next);
					continue;
				}
				var part = new byte[next - o];
				System.Array.Copy(file, o, part, 0, part.Length);
				s_others.Add(part);
			}
		}
		return true;
	}

	static void Put32(byte[] b, int o, int v)
	{
		b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24);
	}

	static int Get32(byte[] b, int o)
	{
		return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);
	}
}
#endif
