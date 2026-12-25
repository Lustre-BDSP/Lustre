// UnityFS archives (asset bundles): read formats 6-9, write the layout UnityPy's "lz4" packer writes (the layout every
// converted bundle the Unity 7000 player loaded in the probes had): the header, padding to 16, the data in LZ4 blocks of
// 128 KiB, then the LZ4-compressed block info (blocks + directory) at the end (flags 0xC2).
// Format 9 (Unity 7000) block records carry a u64 offset of the block in the data, blocks 16-byte aligned there.
using System;
using System.Collections.Generic;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    public sealed class ArchiveEntry
    {
        public string Name;
        public uint Flags;
        public byte[] Data;
        public bool IsStream => Name.EndsWith(".resS", StringComparison.Ordinal) || Name.EndsWith(".resource", StringComparison.Ordinal);
    }

    public sealed class UnityFs
    {
        public string Signature = "UnityFS", PlayerVersion = "5.x.x", EngineVersion;
        public uint Version;
        /// <summary>The block table did not read and the blocks were found by decoding them back to back.</summary>
        public bool Repaired;
        public List<ArchiveEntry> Entries = new List<ArchiveEntry>();

        const uint CompressionMask = 0x3f, Combined = 0x40, InfoAtEnd = 0x80, PadBeforeData = 0x200;
        const int BlockSize = 0x20000;
        const uint MaxInfoSize = 256u << 20;                       // the block info + directory: a few MB even for huge bundles

        /// <summary>The header's info sizes checked against the archive before anything is allocated from them.</summary>
        static void CheckInfo(long infoAt, uint csz, uint usz, long end)
        {
            if (usz > MaxInfoSize || infoAt < 0 || infoAt + csz > end) throw new ConvertException("UnityFS block info out of range");
        }

        /// <summary>A block / directory count against the bytes left for its records.</summary>
        static int Count(BinReader r, int recordBytes)
        {
            int n = r.S32();
            if (n < 0 || n > r.Remaining / recordBytes) throw new ConvertException("UnityFS block info count out of range");
            return n;
        }

        static byte[] Decompress(byte[] src, int off, int len, uint flags, int size)
        {
            switch (flags & CompressionMask)
            {
                case 0:
                    if (len != size) throw new ConvertException("stored block: size mismatch");
                    var b = new byte[size]; Mem.Copy(src, off, b, 0, size); return b;
                case 1:
                    return Lzma.Decode(src, off, len, size);          // mod tools' bundles
                case 2:
                case 3:
                    return Lz4.Decode(src, off, len, size);
                default:
                    throw new ConvertException($"UnityFS compression {flags & CompressionMask} not handled");
            }
        }

        public static bool IsUnityFs(byte[] head) =>
            head.Length >= 8 && head[0] == (byte)'U' && head[1] == (byte)'n' && head[2] == (byte)'i' && head[3] == (byte)'t' &&
            head[4] == (byte)'y' && head[5] == (byte)'F' && head[6] == (byte)'S' && head[7] == 0;

        public static UnityFs Read(byte[] d)
        {
            var r = new BinReader(d, true);
            var a = new UnityFs { Signature = r.CString() };
            if (a.Signature != "UnityFS") throw new ConvertException(
                a.Signature is "UnityWeb" or "UnityRaw" or "UnityArchive" ? a.Signature + " archive, not UnityFS" : "not a Unity bundle (the file is damaged)");
            a.Version = r.U32();
            if (a.Version < 6 || a.Version > 9) throw new ConvertException($"UnityFS format {a.Version} not handled");
            a.PlayerVersion = r.CString();
            a.EngineVersion = r.CString();
            long bundleSize = r.S64();
            uint csz = r.U32(), usz = r.U32(), flags = r.U32();
            if (a.Version >= 7) r.Align(16);
            // the archive ends where its header says, not always where the file does: Sky-Battlen't 3.0's battle/tr0002_00 is a
            // 3.6 MB bundle written over a longer file and never cut, 3.4 MB of old bytes follow it (the game reads by the header;
            // UnityPy, reading the info block at the file's end, fails on it too)
            int end = bundleSize > 0 && bundleSize <= d.Length ? (int)bundleSize : d.Length;
            byte[] info;
            long infoAt = (flags & InfoAtEnd) != 0 ? end - (long)csz : r.Pos;
            CheckInfo(infoAt, csz, usz, end);
            info = Decompress(d, (int)infoAt, (int)csz, flags, (int)usz);
            if ((flags & InfoAtEnd) == 0) r.Pos += (int)csz;
            if ((flags & PadBeforeData) != 0) r.Align(16);
            int dataStart = r.Pos;
            // the blocks lie between the header and the info at the end, else between the header and the file's end: not the
            // header's size, which some mod tools write too small (Coronet Platinum's battle_masterdatas: 43317 in a 43331-byte
            // file whose last block runs to the file's end; the game and UnityPy read it)
            int dataEnd = (flags & InfoAtEnd) != 0 ? (int)infoAt : d.Length;

            var ir = new BinReader(info, true);
            ir.Pos = 16;                                              // uncompressed data hash
            int nb = Count(ir, a.Version >= 9 ? 18 : 10);
            var blocks = new (uint usize, uint csize, ushort flags, long offset)[nb];
            long total = 0;
            for (int i = 0; i < nb; i++)
            {
                uint u = ir.U32(), c = ir.U32();
                ushort f = ir.U16();
                long o = -1;
                if (a.Version >= 9)
                {
                    ulong o64 = ir.U64();
                    if (o64 > int.MaxValue) throw new ConvertException("block past the end of the file");
                    o = (long)o64;
                }
                blocks[i] = (u, c, f, o);
                total += u;
            }
            if (total > int.MaxValue) throw new ConvertException("bundle larger than 2 GB");
            var data = new byte[total];
            try { ReadBlocks(d, dataStart, dataEnd, blocks, data); }
            catch (ConvertException) when (a.Version < 9 && (flags & InfoAtEnd) != 0)
            {
                // Luminescent Platinum 2.2F's pokemons/common/pm0487_12_00: the compressed sizes of its first blocks are too
                // large, so by the table block 1 starts inside block 0. The blocks themselves are whole: read back to back,
                // each ends exactly at its uncompressed size (LumiOS-Platinum's prepare_mod.repair_unityfs, MIT).
                int pos = dataStart, blockEnd = end - (int)csz, dp = 0;
                foreach (var bl in blocks)
                {
                    if ((bl.flags & CompressionMask) != 2 && (bl.flags & CompressionMask) != 3) throw;
                    int e = Lz4.DecodeUntil(d, pos, blockEnd, (int)bl.usize, out var outb);
                    if (e < 0) throw;
                    Mem.Copy(outb, 0, data, dp, outb.Length);
                    dp += outb.Length; pos = e;
                }
                a.Repaired = true;
            }
            int nn = Count(ir, 21);
            for (int i = 0; i < nn; i++)
            {
                long off = ir.S64(), size = ir.S64();
                uint nf = ir.U32();
                string name = ir.CString();
                if (off < 0 || size < 0 || off > data.Length || size > data.Length - off)
                    throw new ConvertException($"UnityFS entry {name} lies outside the bundle's data");
                var e = new ArchiveEntry { Name = name, Flags = nf, Data = new byte[size] };
                Mem.Copy(data, (int)off, e.Data, 0, (int)size);
                a.Entries.Add(e);
            }
            return a;
        }

        static void ReadBlocks(byte[] d, int dataStart, int dataEnd, (uint usize, uint csize, ushort flags, long offset)[] blocks, byte[] data)
        {
            int dp = 0, sp = dataStart;
            foreach (var bl in blocks)
            {
                long at = bl.offset >= 0 ? dataStart + bl.offset : sp;
                if (at < dataStart || at + (long)bl.csize > dataEnd) throw new ConvertException("block past the end of the file");
                uint kind = bl.flags & CompressionMask;
                if (kind == 2 || kind == 3) Lz4.DecodeInto(d, (int)at, (int)bl.csize, data, dp, (int)bl.usize);
                else
                {
                    var dec = Decompress(d, (int)at, (int)bl.csize, bl.flags, (int)bl.usize);
                    Mem.Copy(dec, 0, data, dp, dec.Length);
                }
                dp += (int)bl.usize;
                if (bl.offset < 0) sp += (int)bl.csize;
            }
        }

        /// <summary>The names in an archive's directory (its CAB names), reading only its header and block info.</summary>
        public static List<string> ReadDirectory(string path)
        {
            using (var f = File.OpenRead(path))
                return ReadDirectory(f);
        }

        /// <summary>The same from a seekable stream (an archive already in memory, a zip entry).</summary>
        public static List<string> ReadDirectory(System.IO.Stream f)
        {
            {
                var head = new byte[(int)Math.Min(4096L, f.Length)];
                int got = ReadFully(f, head, head.Length);
                if (got < head.Length) Array.Resize(ref head, got);
                if (!IsUnityFs(head)) return new List<string>();
                var r = new BinReader(head, true);
                r.CString();
                uint ver = r.U32();
                r.CString(); r.CString();
                long bundleSize = r.S64();
                uint csz = r.U32(), usz = r.U32(), flags = r.U32();
                if (ver >= 7) r.Align(16);
                long end = bundleSize > 0 && bundleSize <= f.Length ? bundleSize : f.Length;   // (the header's size: see Read)
                long infoAt = (flags & InfoAtEnd) != 0 ? end - (long)csz : r.Pos;
                CheckInfo(infoAt, csz, usz, end);
                var comp = new byte[csz];
                f.Seek(infoAt, System.IO.SeekOrigin.Begin);
                if (ReadFully(f, comp, (int)csz) != (int)csz) throw new ConvertException("UnityFS block info cut short");
                var info = Decompress(comp, 0, (int)csz, flags, (int)usz);
                var ir = new BinReader(info, true) { Pos = 16 };
                int nb = Count(ir, ver >= 9 ? 18 : 10);
                ir.Pos += nb * (ver >= 9 ? 18 : 10);
                int nn = Count(ir, 21);
                var names = new List<string>(nn);
                for (int i = 0; i < nn; i++) { ir.S64(); ir.S64(); ir.U32(); names.Add(ir.CString()); }
                return names;
            }
        }

        static int ReadFully(System.IO.Stream f, byte[] buf, int count)
        {
            int got = 0;
            while (got < count)
            {
                int n = f.Read(buf, got, count - got);
                if (n <= 0) break;
                got += n;
            }
            return got;
        }

        // scratch per worker thread, reused bundle after bundle: the entries laid end to end, and their compressed blocks
        // (a bundle used to cost its size several times over in short-lived arrays; see Lz4.EncodeInto). Kept only up to
        // ScratchKeep so a thread that met one huge bundle does not hold its size for the rest of its life.
        [ThreadStatic] static byte[] allCache;
        [ThreadStatic] static BinWriter bodyCache;
        public static int ScratchKeep = 64 << 20;                  // (the host may lower it: phones, PcPrepare)

        public byte[] Write()
        {
            // directory data, then cut into blocks
            long total = 0;
            foreach (var e in Entries) total += e.Data.Length;
            if (total > int.MaxValue) throw new ConvertException("bundle larger than 2 GB");
            var all = allCache != null && allCache.Length >= total ? allCache : new byte[total];
            if (all.Length <= ScratchKeep) allCache = all;
            int p = 0;
            foreach (var e in Entries) { Mem.Copy(e.Data, 0, all, p, e.Data.Length); p += e.Data.Length; }
            int allLength = (int)total;

            var body = bodyCache ?? new BinWriter(Math.Max(1024, allLength / 2 + 1024), true);
            body.Reset();
            var blocks = new List<(int usize, int csize)>();
            for (int off = 0; off < allLength; off += BlockSize)
            {
                int n = Math.Min(BlockSize, allLength - off);
                blocks.Add((n, Lz4.EncodeInto(all, off, n, body)));
            }
            if (blocks.Count == 0) blocks.Add((0, Lz4.EncodeInto(all, 0, 0, body)));
            bodyCache = body.Capacity <= ScratchKeep ? body : null;

            var info = new BinWriter(256, true);
            info.Bytes(new byte[16]);
            info.S32(blocks.Count);
            foreach (var b in blocks) { info.U32((uint)b.usize); info.U32((uint)b.csize); info.U16(2); }
            info.S32(Entries.Count);
            long eo = 0;
            foreach (var e in Entries)
            {
                info.S64(eo); info.S64(e.Data.Length); eo += e.Data.Length;
                info.U32(e.Flags);
                info.CString(e.Name);
            }
            var infoRaw = info.ToArray();
            var infoComp = Lz4.Encode(infoRaw, 0, infoRaw.Length);

            var w = new BinWriter(256, true);                       // the header; the file is made once, at its size
            w.CString(Signature);
            // the block records above are the format 6-8 ones (no per-block offset): a format 9 archive is written as format 7,
            // the layout every converted bundle has (format 9 records would need the offsets and 16-byte block alignment)
            w.U32(Version >= 9 ? 7u : Version);
            w.CString(PlayerVersion);
            w.CString(EngineVersion);
            int sizeAt = w.Length;
            w.S64(0);
            w.U32((uint)infoComp.Length);
            w.U32((uint)infoRaw.Length);
            w.U32(InfoAtEnd | Combined | 2);
            if (Version >= 7) w.Align(16);
            int fileSize = w.Length + body.Length + infoComp.Length;
            w.PatchS64BE(sizeAt, fileSize);
            var file = new byte[fileSize];
            w.Written.CopyTo(new Span<byte>(file, 0, w.Length));
            body.Written.CopyTo(new Span<byte>(file, w.Length, body.Length));
            Mem.Copy(infoComp, 0, file, w.Length + body.Length, infoComp.Length);
            return file;
        }
    }
}
