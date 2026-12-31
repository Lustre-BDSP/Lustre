#if !SWITCH
// PC platform layer: which Pokemon lie in a save file, for the start menu - before the game and its tables are loaded. NOT shipped code.
// Read only, out of the bytes: the party, the 40 Boxes and the Day Care of the 1.3.0 layout, which Luminescent keeps. A Pokemon is 344 bytes: its key,
// a check sum, and four blocks of 80 bytes in an order that follows from the key, with a running number over all of them. One whose sum is wrong is passed over.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PcPlatform
{
    public static class PcSaveSpecies
    {
        public readonly struct One
        {
            public readonly int Species, Form;
            /// <summary>As its owner sees it: the nickname, which is the species' name when it has none.</summary>
            public readonly string Name;
            public One(int species, int form, string name) { Species = species; Form = form; Name = name; }
        }

        const int Size = 344, Head = 8, Block = 80, Party = 0x14098, PartyCount = Party + 6 * Size, Boxes = 0x14EF4, BoxSlots = 40 * 30, DayCare = 0x96080;

        // which block lies at which place: the 24 orders of four, by the key
        static readonly byte[][] Orders = Permutations();
        static byte[][] Permutations()
        {
            var all = new List<byte[]>();
            for (byte a = 0; a < 4; a++) for (byte b = 0; b < 4; b++) for (byte c = 0; c < 4; c++)
                if (a != b && a != c && b != c) all.Add(new[] { a, b, c, (byte)(6 - a - b - c) });
            return all.ToArray();
        }

        /// <summary>All of a save's bytes; a slot that is empty or cannot be read gives nothing.</summary>
        public static List<One> Of(byte[] save)
        {
            var found = new List<One>();
            var plain = new byte[4 * Block];
            void Look(int at) { if (Read(save, at, plain) is One p) found.Add(p); }
            int count = save.Length > PartyCount ? Math.Min((int)save[PartyCount], 6) : 0;
            for (int i = 0; i < count; i++) Look(Party + i * Size);
            for (int i = 0; i < BoxSlots; i++) Look(Boxes + i * Size);
            for (int i = 0; i < 2; i++) Look(DayCare + i * Size);
            return found;
        }

        static One? Read(byte[] save, int at, byte[] plain)
        {
            if (at + Size > save.Length) return null;
            uint key = BitConverter.ToUInt32(save, at), run = key;
            ushort sum = 0;
            var order = Orders[(key >> 13 & 31) % 24];
            for (int i = 0; i < plain.Length; i += 2)
            {
                run = run * 0x41C64E6D + 0x6073;
                ushort v = (ushort)(BitConverter.ToUInt16(save, at + Head + i) ^ run >> 16);
                sum += v;
                int to = order[i / Block] * Block + i % Block;
                plain[to] = (byte)v; plain[to + 1] = (byte)(v >> 8);
            }
            int species = plain[0] | plain[1] << 8;
            if (species == 0 || sum != BitConverter.ToUInt16(save, at + 6)) return null;
            string name = Encoding.Unicode.GetString(plain, Block, 24);
            int end = name.IndexOf('\0');
            return new One(species, plain[0x24 - Head], end < 0 ? name : name.Substring(0, end));
        }

        /// <summary>The Pokemon of a game's save (its backup when the save itself holds no game); none when there is no save.</summary>
        public static List<One> OfGame(string gameId)
        {
            string dir = PcSaveFiles.Folder(gameId);
            return PcSaveFiles.HoldsGame(Path.Combine(dir, PcSaveFiles.Main), out byte[] bytes) || PcSaveFiles.HoldsGame(Path.Combine(dir, PcSaveFiles.Backup), out bytes)
                ? Of(bytes) : new List<One>();
        }
    }
}
#endif
