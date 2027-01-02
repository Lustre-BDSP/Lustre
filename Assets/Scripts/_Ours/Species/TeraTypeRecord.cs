#if !SWITCH
// National Dex: the Tera type a Pokemon has of its own, in four bytes of its record that nothing else uses (docs/DEVELOPMENT.md, "Space in the save
// file"), and the type of one that has nothing stored. Only rules: no game code, no Unity (tools/tests/TeraTypeChecks.cs).
using System;

namespace NatDex
{
    public static class TeraTypeRecord
    {
        /// <summary>Of the record: its coded 328 bytes (a header of 8, four blocks of 80 whose order the personal value gives), and the place in block A.</summary>
        public const int Size = 328, Header = 8, Block = 80, Offset = 0x44;
        public const byte Version = 1;

        // (TeraBattle.Stellar; 18 is the engine's "no type")
        const int Stellar = 19;
        public static bool Valid(int type) => (uint)type < 18 || type == Stellar;

        /// <summary>Empty: four zero bytes. Newer: of a later version of Lustre. Foreign: not ours. Neither of the last two is ever written over.</summary>
        public enum State { Empty, Stored, Newer, Foreign }

        /// <summary>type: what it is now. first: what it was before anybody changed it.</summary>
        public readonly struct Entry
        {
            public readonly State State; public readonly int Type, First;
            public Entry(State state, int type = -1, int first = -1) { State = state; Type = type; First = first; }
            public bool MayWrite => State is State.Empty or State.Stored;
        }

        static byte Coded(int type) => (byte)(type == Stellar ? Stellar : type + 1);
        static int Decoded(byte value) => value is > 0 and < 19 ? value - 1 : value == Stellar ? Stellar : -1;

        // (CRC-8: a single wrong byte never passes)
        static byte Check(byte a, byte b, byte c)
        {
            int crc = 0xA5;
            foreach (byte x in stackalloc byte[] { a, b, c })
            {
                crc ^= x;
                for (int i = 0; i < 8; i++) crc = (crc & 0x80) != 0 ? crc << 1 ^ 0x07 : crc << 1;
                crc &= 0xff;
            }
            return (byte)crc;
        }

        public static Entry Read(byte type, byte first, byte version, byte check)
        {
            if ((type | first | version | check) == 0) return new Entry(State.Empty);
            if (check != Check(type, first, version) || version == 0) return new Entry(State.Foreign);
            if (version > Version) return new Entry(State.Newer);
            int t = Decoded(type), f = Decoded(first);
            return t < 0 || f < 0 ? new Entry(State.Foreign) : new Entry(State.Stored, t, f);
        }

        public static void Write(Span<byte> four, int type, int first)
        {
            if (!Valid(type) || !Valid(first)) throw new ArgumentOutOfRangeException(nameof(type));
            four[0] = Coded(type);
            four[1] = Coded(first);
            four[2] = Version;
            four[3] = Check(four[0], four[1], four[2]);
        }

        // ---- the record

        static uint Key(ReadOnlySpan<byte> record) => (uint)(record[0] | record[1] << 8 | record[2] << 16 | record[3] << 24);

        // Where block A stands, for each of the 24 orders.
        static ReadOnlySpan<byte> PlaceOfA => new byte[] { 0, 0, 0, 0, 0, 0, 1, 1, 2, 3, 2, 3, 1, 1, 2, 3, 2, 3, 1, 1, 2, 3, 2, 3 };
        /// <summary>The place of the four bytes in this record.</summary>
        public static int At(ReadOnlySpan<byte> record) => Header + PlaceOfA[(int)(Key(record) >> 13 & 31) % 24] * Block + Offset;

        /// <summary>Codes or decodes: the same step both ways.</summary>
        public static void Crypt(Span<byte> record)
        {
            uint key = Key(record);
            for (int i = Header; i < Size; i += 2)
            {
                key = key * 0x41C64E6Du + 0x6073u;
                record[i] ^= (byte)(key >> 16);
                record[i + 1] ^= (byte)(key >> 24);
            }
        }

        /// <summary>What a coded record holds.</summary>
        public static Entry Read(ReadOnlySpan<byte> record)
        {
            if (record.Length < Size) return new Entry(State.Foreign);
            int at = At(record);
            uint key = Key(record);
            Span<byte> four = stackalloc byte[4];
            for (int i = Header; i < at + 4; i += 2)
            {
                key = key * 0x41C64E6Du + 0x6073u;
                if (i < at) continue;
                four[i - at] = (byte)(record[i] ^ (byte)(key >> 16));
                four[i - at + 1] = (byte)(record[i + 1] ^ (byte)(key >> 24));
            }
            return Read(four[0], four[1], four[2], four[3]);
        }

        /// <summary>The coded record with these four bytes and its checksum made anew; nothing else differs. The other bytes behind the record stay.</summary>
        public static byte[] With(ReadOnlySpan<byte> record, ReadOnlySpan<byte> four)
        {
            if (record.Length < Size) throw new ArgumentException("a record has " + Size + " bytes");
            byte[] made = record.ToArray();
            Crypt(made);
            four.Slice(0, 4).CopyTo(made.AsSpan(At(made), 4));
            int sum = 0;
            for (int i = Header; i < Size; i += 2) sum += made[i] | made[i + 1] << 8;
            made[6] = (byte)sum;
            made[7] = (byte)(sum >> 8);
            Crypt(made);
            return made;
        }

        // ---- nothing stored

        /// <summary>One of the two types a species has: which one, the personal value decides, the same on every machine. (Its low digits decide other
        /// things, as Wurmple's Evolution: so all of them are mixed first.)</summary>
        public static int Default(uint personal, int first, int second)
        {
            bool one = (uint)first < 18, two = (uint)second < 18;
            if (!one || !two) return one ? first : two ? second : 0;
            return unchecked(personal * 0x9E3779B1u) >> 31 == 0 ? first : second;
        }
    }
}
#endif
