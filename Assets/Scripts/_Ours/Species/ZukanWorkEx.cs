#if !SWITCH
// PC platform layer: the Pokedex entries of species past the save's fixed 493-entry arrays (monsno 494..MonsLimit.End), kept in a
// side file next to the save (<save>.dexex) so the save itself keeps its vanilla layout. Per species: the get status, the
// sex/color flags (bit (female ? 2 : 1) << (color ? 2 : 0)) and the text version-up value. File: a 32-byte header
// ("DXEX", u16 format 1, u16 record size 8, i32 first monsno 494, i32 record count, the 16 save bytes at 0xe9818 that pair it
// with its save), 8-byte records (status, flags, 2 zero bytes, i32 text) and a CRC32 of everything before it.
// Backported from uDPRE 0.5.15 (ZukanWorkEx of its player: get_Last, Covers, Index,
// Ensure, Reset, GetStatus, SetStatus, FlagBit, GetFlag,
// SetFlag, GetTextVersionUp, SetTextVersionUp, Count, BuildSaveFile,
// ApplyLoaded, SaveHashOf, CopyHash, PutU16, PutI32, GetU16,
// GetI32, Crc32, .cctor), reproduced as read from that build.
using DPData;

public static class ZukanWorkEx
{
	public const string FileSuffix = ".dexex";
	public const int ArrayEnd = 493;
	public const int HeaderSize = 32;
	public const int RecordSize = 8;
	public const ushort FormatVersion = 1;

	private static byte[] _status = new byte[0];
	private static byte[] _flags = new byte[0];
	private static int[] _text = new int[0];
	private static int _count;
	private static uint[] _crcTable;
	private static bool _newer;            // the loaded save's file is a newer Lustre's: it stays as it is

	// uDPRE Luminescent pack (get_Last, Covers, BuildSaveFile): off in Luminescent mode, whose
	// save keeps the Pokedex past 493 packed in the save's own arrays (Lumi.SaveDex): Last 493, Covers false, no side file.
	public static int Last { get { return global::Lumi.LumiMode.On ? ArrayEnd : global::Pml.MonsLimit.End; } }

	public static bool Covers(uint monsno)
	{
		if (global::Lumi.LumiMode.On)
			return false;
		if (monsno < ArrayEnd + 1)
			return false;
		return monsno <= (uint)Last;
	}

	private static int Index(uint monsno)
	{
		Ensure((int)monsno - ArrayEnd);
		return (int)monsno - (ArrayEnd + 1);
	}

	private static void Ensure(int count)
	{
		if (_status.Length < count)
		{
			int size = System.Math.Max(count, _status.Length * 2);
			System.Array.Resize(ref _status, size);
			System.Array.Resize(ref _flags, size);
			System.Array.Resize(ref _text, size);
		}
		if (_count < count)
			_count = count;
	}

	public static void Reset()
	{
		ZukanFormEx.Reset();           // (National Dex mod: the per-form flags go with the Pokedex)
		_status = new byte[0];
		_flags = new byte[0];
		_text = new int[0];
		_count = 0;
		_newer = false;
	}

	public static GET_STATUS GetStatus(uint monsno)
	{
		int i = (int)monsno - (ArrayEnd + 1);
		if (i < 0 || i >= _count)
			return GET_STATUS.NONE;
		return (GET_STATUS)_status[i];
	}

	public static void SetStatus(uint monsno, GET_STATUS status)
	{
		// Departs from uDPRE: its build loads _status before Index grows it (`_status[Index(monsno)] = ...`,
		// C# left-to-right), so the first write past the current capacity (a new game, no side file yet) throws
		// IndexOutOfRangeException. Here the index is taken first; the stored value is the same.
		int i = Index(monsno);
		_status[i] = (byte)status;
	}

	private static int FlagBit(bool female, bool color)
	{
		return ((female ? 1 : 0) + 1) << ((color ? 1 : 0) * 2);
	}

	public static bool GetFlag(uint monsno, bool female, bool color)
	{
		int i = (int)monsno - (ArrayEnd + 1);
		if (i < 0 || i >= _count)
			return false;
		return (_flags[i] & FlagBit(female, color)) != 0;
	}

	public static void SetFlag(uint monsno, bool female, bool color, bool value)
	{
		int i = Index(monsno);
		int bit = FlagBit(female, color);
		if (value)
			_flags[i] = (byte)(_flags[i] | bit);
		else
			_flags[i] = (byte)(_flags[i] & ~bit);
	}

	public static int GetTextVersionUp(uint monsno)
	{
		int i = (int)monsno - (ArrayEnd + 1);
		if (i < 0 || i >= _count)
			return 0;
		return _text[i];
	}

	public static void SetTextVersionUp(uint monsno, int value)
	{
		// Departs from uDPRE like SetStatus: its build loads _text before Index grows it.
		int i = Index(monsno);
		_text[i] = value;
	}

	// Species past 493 with status GET (seen: or SEE).
	public static int Count(bool seen)
	{
		int n = 0;
		int last = System.Math.Min(Last - ArrayEnd, _count);
		for (int i = 0; i < last; i++)
		{
			byte s = _status[i];
			if (s == (byte)GET_STATUS.GET || (seen && s == (byte)GET_STATUS.SEE))
				n++;
		}
		return n;
	}

	// null when the data has no species past 493 (no side file then).
	public static byte[] BuildSaveFile(byte[] saveBuffer)
	{
		// (Luminescent mode: no ZukanWorkEx file - the free side-file slot carries the National Dex mod's per-form flags,
		// null without that mod)
		if (global::Lumi.LumiMode.On)
			return ZukanFormEx.BuildSaveFile(saveBuffer);
		if (_newer || Last < ArrayEnd + 1)
			return null;
		int count = System.Math.Max(Last - ArrayEnd, _count);
		Ensure(count);
		byte[] b = new byte[count * RecordSize + HeaderSize + 4];
		b[0] = (byte)'D';
		b[1] = (byte)'X';
		b[2] = (byte)'E';
		b[3] = (byte)'X';
		PutU16(b, 4, FormatVersion);
		PutU16(b, 6, RecordSize);
		PutI32(b, 8, ArrayEnd + 1);
		PutI32(b, 12, count);
		CopyHash(saveBuffer, b, 16);
		for (int i = 0; i < count; i++)
		{
			int o = HeaderSize + i * RecordSize;
			b[o] = _status[i];
			b[o + 1] = _flags[i];
			PutI32(b, o + 4, _text[i]);
		}
		PutI32(b, b.Length - 4, (int)Crc32(b, 0, b.Length - 4));
		return b;
	}

	/// <summary>A side file of a newer Lustre (either kind), which this one cannot read.</summary>
	public static bool Newer(byte[] file)
	{
		return ZukanFormEx.Newer(file) || file != null && file.Length >= 8 && file[0] == 'D' && file[1] == 'X' && file[2] == 'E' && file[3] == 'X' && GetU16(file, 4) > FormatVersion;
	}

	public static bool ApplyLoaded(byte[] file, byte[] saveHash)
	{
		Reset();
		if (global::Lumi.LumiMode.On)
			return ZukanFormEx.ApplyLoaded(file, saveHash);
		if (Newer(file))
		{
			global::UnityEngine.Debug.LogWarning("ZukanWorkEx: the Pokedex side file is a newer Lustre's - not read, left as it is");
			_newer = true;
			return false;
		}
		if (file == null || file.Length < HeaderSize + 4)
			return false;
		if (file[0] != 'D' || file[1] != 'X' || file[2] != 'E' || file[3] != 'X')
			return false;
		if (GetU16(file, 4) != FormatVersion || GetU16(file, 6) != RecordSize)
			return false;
		if (GetI32(file, 8) != ArrayEnd + 1)
			return false;
		int count = GetI32(file, 12);
		if (count < 0 || count > (file.Length - (HeaderSize + 4)) / RecordSize || file.Length != count * RecordSize + HeaderSize + 4)
			return false;
		if (GetI32(file, file.Length - 4) != (int)Crc32(file, 0, file.Length - 4))
			return false;
		if (saveHash == null || saveHash.Length != 16)
			return false;
		for (int i = 0; i < 16; i++)
		{
			if (file[16 + i] != saveHash[i])
			{
				global::UnityEngine.Debug.LogWarning("ZukanWorkEx: the Pokedex side file belongs to another save - ignored");
				return false;
			}
		}
		Ensure(count);
		for (int i = 0; i < count; i++)
		{
			int o = HeaderSize + i * RecordSize;
			byte s = file[o];
			if (s > (byte)GET_STATUS.GET)
				s = 0;
			_status[i] = s;
			_flags[i] = (byte)(file[o + 1] & 0xf);
			_text[i] = GetI32(file, o + 4);
		}
		return true;
	}

	public static byte[] SaveHashOf(byte[] saveBuffer)
	{
		byte[] hash = new byte[16];
		if (saveBuffer != null && saveBuffer.Length >= 0xe9828)
			System.Array.Copy(saveBuffer, 0xe9818, hash, 0, 16);
		return hash;
	}

	private static void CopyHash(byte[] saveBuffer, byte[] dst, int offset)
	{
		if (saveBuffer != null && saveBuffer.Length >= 0xe9828)
			System.Array.Copy(saveBuffer, 0xe9818, dst, offset, 16);
	}

	private static void PutU16(byte[] b, int o, int v)
	{
		b[o] = (byte)v;
		b[o + 1] = (byte)(v >> 8);
	}

	private static void PutI32(byte[] b, int o, int v)
	{
		b[o] = (byte)v;
		b[o + 1] = (byte)(v >> 8);
		b[o + 2] = (byte)(v >> 16);
		b[o + 3] = (byte)(v >> 24);
	}

	private static int GetU16(byte[] b, int o)
	{
		return b[o] | (b[o + 1] << 8);
	}

	private static int GetI32(byte[] b, int o)
	{
		return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);
	}

	public static uint Crc32Of(byte[] b, int offset, int length) => Crc32(b, offset, length);

	private static uint Crc32(byte[] b, int offset, int length)
	{
		if (_crcTable == null)
		{
			uint[] t = new uint[256];
			for (uint n = 0; n < 256; n++)
			{
				uint c = n;
				for (int k = 0; k < 8; k++)
					c = (c & 1) != 0 ? (c >> 1) ^ 0xedb88320u : c >> 1;
				t[n] = c;
			}
			_crcTable = t;
		}
		uint crc = 0xffffffffu;
		for (int i = offset; i < offset + length; i++)
			crc = (crc >> 8) ^ _crcTable[(b[i] ^ crc) & 0xff];
		return ~crc;
	}
}
#endif
