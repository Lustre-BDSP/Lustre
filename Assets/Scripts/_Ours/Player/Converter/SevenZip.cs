// The in-player converter: unpacking .7z mod archives.
//
// Our own reader for the common 7z case - blocks ("folders") of one coder: LZMA, LZMA2 or stored, headers plain or LZMA
// compressed - decoding each block once, front to back, into its files. (SharpCompress, used for every other archive format,
// decodes a solid 7z block again for each file: Coronet Platinum's single 557 MB block took minutes per hundred files.) Written
// from the 7z format description (7-Zip's DOC/7zFormat.txt) and the LZMA / LZMA2 specification (both public domain, Igor
// Pavlov). Anything else (encryption, filters such as BCJ, PPMd, BZip2, several coders in a block) throws NotSupportedException
// and the caller falls back to SharpCompress.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PcConvert
{
    public static class SevenZip
    {
        static readonly byte[] Signature = { (byte)'7', (byte)'z', 0xBC, 0xAF, 0x27, 0x1C };

        public static bool Is7z(string path)
        {
            try
            {
                using (var f = File.OpenRead(path))
                {
                    var b = new byte[6];
                    if (f.Read(b, 0, 6) != 6) return false;
                    for (int i = 0; i < 6; i++) if (b[i] != Signature[i]) return false;
                    return true;
                }
            }
            catch (Exception) { return false; }
        }

        sealed class Coder { public byte[] Id; public byte[] Props; public int NumIn = 1, NumOut = 1; }

        sealed class Folder
        {
            public List<Coder> Coders = new List<Coder>();
            public List<long> UnpackSizes = new List<long>();
            public int NumUnpackStreams = 1;
            public long UnpackSize => UnpackSizes.Count > 0 ? UnpackSizes[UnpackSizes.Count - 1] : 0;
        }

        sealed class Streams
        {
            public long PackPos;
            public List<long> PackSizes = new List<long>();
            public List<Folder> Folders = new List<Folder>();
            public List<long> SubSizes = new List<long>();     // every file stream's size, folder by folder
            public List<uint?> SubCrcs = new List<uint?>();    // and its CRC32 when the archive declares one
            public bool[] FolderCrcDefined;
            public uint[] FolderCrc;
            public bool HasFolderCrc(int i) => FolderCrcDefined != null && i < FolderCrcDefined.Length && FolderCrcDefined[i];
        }

        sealed class Entry { public string Name; public bool HasStream = true, IsDir; }

        // ------------------------------------------------------------------ reading the headers

        sealed class Reader
        {
            readonly byte[] b;
            public int P;
            public Reader(byte[] b) { this.b = b; }
            public byte Byte() => b[P++];
            public ulong Number()
            {
                byte first = Byte();
                ulong mask = 0x80, value = 0;
                for (int i = 0; i < 8; i++)
                {
                    if ((first & mask) == 0)
                    {
                        ulong high = first & (mask - 1);
                        return value | (high << (8 * i));
                    }
                    value |= (ulong)Byte() << (8 * i);
                    mask >>= 1;
                }
                return value;
            }
            public int Int() => checked((int)Number());
            public long Long() => checked((long)Number());
            public uint U32() { uint v = BitConverter.ToUInt32(b, P); P += 4; return v; }
            public void Skip(long n) { P = checked((int)(P + n)); }
            public bool[] Bits(int n)
            {
                var r = new bool[n];
                byte mask = 0, cur = 0;
                for (int i = 0; i < n; i++)
                {
                    if (mask == 0) { cur = Byte(); mask = 0x80; }
                    r[i] = (cur & mask) != 0;
                    mask >>= 1;
                }
                return r;
            }
            public bool[] OptionalBits(int n)
            {
                if (Byte() != 0) { var all = new bool[n]; for (int i = 0; i < n; i++) all[i] = true; return all; }
                return Bits(n);
            }
            public byte[] Bytes(int n) { var r = new byte[n]; Mem.Copy(b, P, r, 0, n); P += n; return r; }
        }

        const int kEnd = 0, kHeader = 1, kArchiveProperties = 2, kAdditionalStreamsInfo = 3, kMainStreamsInfo = 4, kFilesInfo = 5,
                  kPackInfo = 6, kUnPackInfo = 7, kSubStreamsInfo = 8, kSize = 9, kCRC = 10, kFolder = 11, kCodersUnPackSize = 12,
                  kNumUnPackStream = 13, kEmptyStream = 14, kEmptyFile = 15, kName = 17, kWinAttributes = 21, kEncodedHeader = 0x17,
                  kDummy = 25;

        static (bool[] def, uint[] crc) Digests(Reader r, int n)
        {
            var def = r.OptionalBits(n);
            var crc = new uint[n];
            for (int i = 0; i < n; i++) if (def[i]) crc[i] = r.U32();
            return (def, crc);
        }

        // CRC-32 (the zip / 7z polynomial), to check each file against the digest the archive declares
        static readonly uint[] CrcTable = MakeCrcTable();
        static uint[] MakeCrcTable()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                t[i] = c;
            }
            return t;
        }
        static uint CrcUpdate(uint crc, byte[] b, int o, int n)
        {
            var t = CrcTable;
            for (int i = o, e = o + n; i < e; i++) crc = t[(crc ^ b[i]) & 0xFF] ^ (crc >> 8);
            return crc;
        }

        static Streams ReadStreams(Reader r)
        {
            var s = new Streams();
            int id = r.Byte();
            if (id == kPackInfo)
            {
                s.PackPos = r.Long();
                int n = r.Int();
                for (id = r.Byte(); id != kEnd; id = r.Byte())
                {
                    if (id == kSize) for (int i = 0; i < n; i++) s.PackSizes.Add(r.Long());
                    else if (id == kCRC) Digests(r, n);
                    else throw new NotSupportedException("7z pack info " + id);
                }
                id = r.Byte();
            }
            if (id == kUnPackInfo)
            {
                if (r.Byte() != kFolder) throw new InvalidDataException("7z: folders expected");
                int nf = r.Int();
                if (r.Byte() != 0) throw new NotSupportedException("7z: external folders");
                for (int f = 0; f < nf; f++)
                {
                    var folder = new Folder();
                    int nc = r.Int();
                    for (int c = 0; c < nc; c++)
                    {
                        byte flag = r.Byte();
                        var coder = new Coder { Id = r.Bytes(flag & 0x0F) };
                        if ((flag & 0x10) != 0) { coder.NumIn = r.Int(); coder.NumOut = r.Int(); }
                        if ((flag & 0x20) != 0) coder.Props = r.Bytes(r.Int());
                        if ((flag & 0x80) != 0) throw new NotSupportedException("7z: alternative coders");
                        folder.Coders.Add(coder);
                    }
                    int outs = 0, ins = 0;
                    foreach (var c in folder.Coders) { outs += c.NumOut; ins += c.NumIn; }
                    for (int i = 0; i < outs - 1; i++) { r.Number(); r.Number(); }        // bind pairs
                    int packed = ins - (outs - 1);
                    if (packed > 1) for (int i = 0; i < packed; i++) r.Number();
                    s.Folders.Add(folder);
                }
                if (r.Byte() != kCodersUnPackSize) throw new InvalidDataException("7z: unpack sizes expected");
                foreach (var folder in s.Folders)
                {
                    int outs = 0;
                    foreach (var c in folder.Coders) outs += c.NumOut;
                    for (int i = 0; i < outs; i++) folder.UnpackSizes.Add(r.Long());
                }
                for (id = r.Byte(); id != kEnd; id = r.Byte())
                {
                    if (id == kCRC) (s.FolderCrcDefined, s.FolderCrc) = Digests(r, s.Folders.Count);
                    else throw new NotSupportedException("7z unpack info " + id);
                }
                id = r.Byte();
            }
            bool sub = false;
            if (id == kSubStreamsInfo)
            {
                sub = true;
                id = r.Byte();
                if (id == kNumUnPackStream)
                {
                    foreach (var folder in s.Folders) folder.NumUnpackStreams = r.Int();
                    id = r.Byte();
                }
                bool sizes = id == kSize;
                foreach (var folder in s.Folders)
                {
                    if (folder.NumUnpackStreams == 0) continue;
                    long sum = 0;
                    for (int i = 0; i < folder.NumUnpackStreams - 1; i++)
                    {
                        long v = sizes ? r.Long() : 0;
                        s.SubSizes.Add(v);
                        sum += v;
                        if (sum > folder.UnpackSize) throw new InvalidDataException("7z: file sizes exceed their block");
                    }
                    s.SubSizes.Add(folder.UnpackSize - sum);
                }
                if (sizes) id = r.Byte();
                // one digest per file stream, except a single-stream folder whose folder CRC is defined (7-Zip's 7zIn.cpp)
                int digests = 0;
                for (int i = 0; i < s.Folders.Count; i++)
                    if (s.Folders[i].NumUnpackStreams != 1 || !s.HasFolderCrc(i)) digests += s.Folders[i].NumUnpackStreams;
                bool[] subDef = null; uint[] subCrc = null;
                for (; id != kEnd; id = r.Byte())
                {
                    if (id == kCRC) (subDef, subCrc) = Digests(r, digests);
                    else throw new NotSupportedException("7z substreams " + id);
                }
                for (int i = 0, k = 0; i < s.Folders.Count; i++)
                {
                    int nsub = s.Folders[i].NumUnpackStreams;
                    if (nsub == 1 && s.HasFolderCrc(i)) { s.SubCrcs.Add(s.FolderCrc[i]); continue; }
                    for (int j = 0; j < nsub; j++, k++) s.SubCrcs.Add(subDef != null && subDef[k] ? subCrc[k] : (uint?)null);
                }
                id = r.Byte();
            }
            if (!sub)
                for (int i = 0; i < s.Folders.Count; i++)
                {
                    s.SubSizes.Add(s.Folders[i].UnpackSize);
                    s.SubCrcs.Add(s.HasFolderCrc(i) ? s.FolderCrc[i] : (uint?)null);
                }
            if (id != kEnd) throw new InvalidDataException("7z: streams info end expected");
            return s;
        }

        // ------------------------------------------------------------------ decoding a block

        static void DecodeFolder(Stream file, long packStart, Streams s, int folderIndex, Action<byte[], int, int> sink, Func<bool> cancelled)
        {
            var folder = s.Folders[folderIndex];
            if (folder.Coders.Count != 1 || folder.Coders[0].NumIn != 1 || folder.Coders[0].NumOut != 1)
                throw new NotSupportedException("7z: a block of " + folder.Coders.Count + " coders (a filter)");
            long offset = packStart;
            for (int i = 0; i < folderIndex; i++) offset += s.PackSizes[i];       // (one packed stream per folder here)
            file.Position = offset;
            var src = new Source(file, s.PackSizes[folderIndex]);
            var coder = folder.Coders[0];
            string id = BitConverter.ToString(coder.Id);
            long size = folder.UnpackSize;
            if (id == "00")
            {
                var buf = new byte[1 << 16];
                for (long left = size; left > 0;)
                {
                    if (cancelled != null && cancelled()) throw new OperationCanceledException();
                    int n = src.Read(buf, (int)Math.Min(buf.Length, left));
                    if (n <= 0) throw new EndOfStreamException("7z: stored block ends early");
                    sink(buf, 0, n);
                    left -= n;
                }
            }
            else if (id == "03-01-01")
            {
                byte pb = coder.Props[0];
                uint dict = BitConverter.ToUInt32(coder.Props, 1);
                var w = new LzmaWindow(Window(dict, size), sink);
                w.Props(pb);
                w.ResetState();
                w.Decode(new RangeIn(src), size, cancelled);
                w.Flush();
            }
            else if (id == "21")
            {
                int p = coder.Props[0];
                uint dict = p >= 40 ? 0xFFFFFFFF : (uint)((2 | (p & 1)) << (p / 2 + 11));
                var w = new LzmaWindow(Window(dict, size), sink);
                Lzma2(src, w, cancelled);
                w.Flush();
            }
            else
                throw new NotSupportedException("7z: method " + id);
        }

        static int Window(uint dict, long size) => (int)Math.Max(4096, Math.Min(Math.Min((long)dict, size), 1L << 30));

        static void Lzma2(Source src, LzmaWindow w, Func<bool> cancelled)
        {
            bool needProps = true;
            while (true)
            {
                if (cancelled != null && cancelled()) throw new OperationCanceledException();
                int control = src.Byte();
                if (control == 0) return;
                if (control < 0x80)
                {
                    if (control > 2) throw new InvalidDataException("7z: LZMA2 control " + control);
                    if (control == 1) w.ResetDict();
                    int n = ((src.Byte() << 8) | src.Byte()) + 1;
                    var buf = new byte[n];
                    if (src.Read(buf, n) != n) throw new EndOfStreamException("7z: LZMA2 chunk ends early");
                    w.Stored(buf, n);
                    continue;
                }
                long unpacked = ((long)(control & 0x1F) << 16) + ((src.Byte() << 8) | src.Byte()) + 1;
                int packed = ((src.Byte() << 8) | src.Byte()) + 1;
                int mode = (control >> 5) & 3;
                if (mode == 3) w.ResetDict();
                if (mode >= 2) { w.Props((byte)src.Byte()); needProps = false; }
                else if (needProps) throw new InvalidDataException("7z: LZMA2 chunk without properties");
                if (mode >= 1) w.ResetState();
                var chunk = new Source(src, packed);
                w.Decode(new RangeIn(chunk), unpacked, null);
                chunk.SkipRest();
            }
        }

        // a byte source over a stream with a length (the packed stream, an LZMA2 chunk), buffered
        sealed class Source
        {
            readonly Stream stream;
            readonly Source parent;
            long left;
            readonly byte[] buf;
            int p, n;
            public Source(Stream s, long length) { stream = s; left = length; buf = new byte[1 << 16]; }
            public Source(Source parent, long length) { this.parent = parent; left = length; }
            public int Byte()
            {
                if (left <= 0) return 0;                               // (the range coder may look past the end: zeros)
                left--;
                if (parent != null) return parent.Byte();
                if (p == n)
                {
                    n = stream.Read(buf, 0, buf.Length); p = 0;
                    if (n <= 0) { n = 0; throw new EndOfStreamException("7z: the archive ends inside a packed stream"); }
                }
                return buf[p++];
            }
            public int Read(byte[] dst, int count)
            {
                int i = 0;
                for (; i < count && left > 0; i++) dst[i] = (byte)Byte();
                return i;
            }
            public void SkipRest() { while (left > 0) Byte(); }
        }

        sealed class RangeIn
        {
            readonly Source s;
            public uint Range = 0xFFFFFFFF, Code;
            public RangeIn(Source s)
            {
                this.s = s;
                s.Byte();
                for (int i = 0; i < 4; i++) Code = (Code << 8) | (uint)s.Byte();
            }
            public int Bit(ushort[] probs, int i)
            {
                uint prob = probs[i], bound = (Range >> 11) * prob;
                int bit;
                if (Code < bound) { Range = bound; probs[i] = (ushort)(prob + ((2048 - prob) >> 5)); bit = 0; }
                else { Range -= bound; Code -= bound; probs[i] = (ushort)(prob - (prob >> 5)); bit = 1; }
                if (Range < (1u << 24)) { Range <<= 8; Code = (Code << 8) | (uint)s.Byte(); }
                return bit;
            }
            public uint Direct(int count)
            {
                uint res = 0;
                while (count-- > 0)
                {
                    Range >>= 1;
                    Code -= Range;
                    uint t = 0u - (Code >> 31);
                    Code += Range & t;
                    res = (res << 1) + (t + 1);
                    if (Range < (1u << 24)) { Range <<= 8; Code = (Code << 8) | (uint)s.Byte(); }
                }
                return res;
            }
            public int Tree(ushort[] probs, int baseIndex, int bits)
            {
                int m = 1;
                for (int i = 0; i < bits; i++) m = (m << 1) + Bit(probs, baseIndex + m);
                return m - (1 << bits);
            }
            public int ReverseTree(ushort[] probs, int baseIndex, int bits)
            {
                int m = 1, sym = 0;
                for (int i = 0; i < bits; i++) { int bit = Bit(probs, baseIndex + m); m = (m << 1) + bit; sym |= bit << i; }
                return sym;
            }
        }

        // LZMA with a sliding window (the dictionary), its output handed on as it fills; state and window outlive a call
        // (LZMA2 continues them chunk after chunk)
        sealed class LzmaWindow
        {
            readonly byte[] win;
            int winPos, flushFrom;
            long pos;                                           // bytes since the dictionary was reset
            readonly Action<byte[], int, int> sink;
            int lc, lp, pb;
            ushort[] literal;
            readonly ushort[] isMatch = new ushort[12 << 4], isRep = new ushort[12], isRepG0 = new ushort[12], isRepG1 = new ushort[12],
                              isRepG2 = new ushort[12], isRep0Long = new ushort[12 << 4], posSlot = new ushort[4 << 6],
                              posDecoders = new ushort[1 + 128 - 14], align = new ushort[16];
            readonly ushort[] lenChoice = new ushort[2], lenLow = new ushort[16 << 3], lenMid = new ushort[16 << 3], lenHigh = new ushort[256];
            readonly ushort[] repChoice = new ushort[2], repLow = new ushort[16 << 3], repMid = new ushort[16 << 3], repHigh = new ushort[256];
            int state;
            uint rep0, rep1, rep2, rep3;

            public LzmaWindow(int size, Action<byte[], int, int> sink) { win = new byte[size]; this.sink = sink; }

            public void Props(byte d)
            {
                if (d >= 9 * 5 * 5) throw new InvalidDataException("LZMA: bad properties");
                lc = d % 9; d /= 9;
                lp = d % 5; pb = d / 5;
                if (literal == null || literal.Length != (0x300 << (lc + lp))) literal = new ushort[0x300 << (lc + lp)];
            }

            public void ResetState()
            {
                foreach (var a in new[] { literal, isMatch, isRep, isRepG0, isRepG1, isRepG2, isRep0Long, posSlot, posDecoders, align,
                                          lenChoice, lenLow, lenMid, lenHigh, repChoice, repLow, repMid, repHigh })
                    for (int i = 0; i < a.Length; i++) a[i] = 1024;
                state = 0;
                rep0 = rep1 = rep2 = rep3 = 0;
            }

            public void ResetDict() { Flush(); winPos = flushFrom = 0; pos = 0; }

            void Put(byte b)
            {
                win[winPos++] = b;
                pos++;
                if (winPos == win.Length) { Flush(); winPos = flushFrom = 0; }
            }

            byte Get(uint dist)
            {
                int i = winPos - (int)dist - 1;
                if (i < 0) i += win.Length;
                return win[i];
            }

            public void Flush()
            {
                if (winPos > flushFrom) sink(win, flushFrom, winPos - flushFrom);
                flushFrom = winPos;
            }

            public void Stored(byte[] b, int n) { for (int i = 0; i < n; i++) Put(b[i]); }

            int Len(RangeIn rc, ushort[] choice, ushort[] low, ushort[] mid, ushort[] high, int posState)
            {
                if (rc.Bit(choice, 0) == 0) return rc.Tree(low, posState << 3, 3);
                if (rc.Bit(choice, 1) == 0) return 8 + rc.Tree(mid, posState << 3, 3);
                return 16 + rc.Tree(high, 0, 8);
            }

            public void Decode(RangeIn rc, long size, Func<bool> cancelled)
            {
                int pbMask = (1 << pb) - 1, lpMask = (1 << lp) - 1;
                long end = pos + size;
                int check = 0;
                while (pos < end)
                {
                    if (cancelled != null && ++check == 1 << 20) { check = 0; if (cancelled()) throw new OperationCanceledException(); }
                    int posState = (int)pos & pbMask;
                    if (rc.Bit(isMatch, (state << 4) + posState) == 0)
                    {
                        int prev = pos > 0 ? Get(0) : 0;
                        int baseIndex = 0x300 * ((((int)pos & lpMask) << lc) + (prev >> (8 - lc)));
                        int symbol = 1;
                        if (state >= 7)
                        {
                            int matchByte = Get(rep0);
                            do
                            {
                                int matchBit = (matchByte >> 7) & 1;
                                matchByte <<= 1;
                                int bit = rc.Bit(literal, baseIndex + ((1 + matchBit) << 8) + symbol);
                                symbol = (symbol << 1) | bit;
                                if (matchBit != bit) break;
                            }
                            while (symbol < 0x100);
                        }
                        while (symbol < 0x100) symbol = (symbol << 1) | rc.Bit(literal, baseIndex + symbol);
                        Put((byte)symbol);
                        state = state < 4 ? 0 : state < 10 ? state - 3 : state - 6;
                        continue;
                    }
                    int length;
                    if (rc.Bit(isRep, state) != 0)
                    {
                        if (pos == 0) throw new InvalidDataException("LZMA: repeat at the start");
                        if (rc.Bit(isRepG0, state) == 0)
                        {
                            if (rc.Bit(isRep0Long, (state << 4) + posState) == 0)
                            {
                                state = state < 7 ? 9 : 11;
                                Put(Get(rep0));
                                continue;
                            }
                        }
                        else
                        {
                            uint dist;
                            if (rc.Bit(isRepG1, state) == 0) dist = rep1;
                            else
                            {
                                if (rc.Bit(isRepG2, state) == 0) dist = rep2;
                                else { dist = rep3; rep3 = rep2; }
                                rep2 = rep1;
                            }
                            rep1 = rep0;
                            rep0 = dist;
                        }
                        length = Len(rc, repChoice, repLow, repMid, repHigh, posState);
                        state = state < 7 ? 8 : 11;
                    }
                    else
                    {
                        rep3 = rep2; rep2 = rep1; rep1 = rep0;
                        length = Len(rc, lenChoice, lenLow, lenMid, lenHigh, posState);
                        state = state < 7 ? 7 : 10;
                        int slot = rc.Tree(posSlot, Math.Min(length, 3) << 6, 6);
                        if (slot < 4) rep0 = (uint)slot;
                        else
                        {
                            int direct = (slot >> 1) - 1;
                            uint dist = (uint)((2 | (slot & 1)) << direct);
                            if (slot < 14) dist += (uint)rc.ReverseTree(posDecoders, (int)dist - slot, direct);
                            else
                            {
                                dist += rc.Direct(direct - 4) << 4;
                                dist += (uint)rc.ReverseTree(align, 0, 4);
                            }
                            rep0 = dist;
                        }
                        if (rep0 == 0xFFFFFFFF) return;                 // the end marker
                        if (rep0 >= pos || rep0 >= win.Length) throw new InvalidDataException("LZMA: distance past the dictionary");
                    }
                    length += 2;
                    for (int i = 0; i < length && pos < end; i++) Put(Get(rep0));
                }
            }
        }

        // ------------------------------------------------------------------ the archive

        /// <summary>What the archive holds: its files, and the blocks they are compressed in (null: none).</summary>
        static Streams Header(FileStream f, List<Entry> entries, Func<bool> cancelled)
        {
            var head = new byte[32];
            if (f.Read(head, 0, 32) != 32) throw new InvalidDataException("7z: too short");
            long nextOffset = BitConverter.ToInt64(head, 12), nextSize = BitConverter.ToInt64(head, 20);
            f.Position = 32 + nextOffset;
            var hb = new byte[checked((int)nextSize)];
            if (f.Read(hb, 0, hb.Length) != hb.Length) throw new InvalidDataException("7z: header past the end");
            var r = new Reader(hb);
            int id = r.Byte();
            if (id == kEncodedHeader)
            {
                // the header itself compressed: its streams info, then the real header (one level only, as 7-Zip reads it)
                var hs = ReadStreams(r);
                if (hs.Folders.Count == 0) throw new InvalidDataException("7z: encoded header without a block");
                var ms = new MemoryStream();
                DecodeFolder(f, 32 + hs.PackPos, hs, 0, (b, o, n) => ms.Write(b, o, n), cancelled);
                var hb2 = ms.ToArray();
                if (hb2.LongLength != hs.Folders[0].UnpackSize) throw new InvalidDataException("7z: encoded header size");
                if (hs.HasFolderCrc(0) && ~CrcUpdate(0xFFFFFFFF, hb2, 0, hb2.Length) != hs.FolderCrc[0])
                    throw new InvalidDataException("7z: encoded header CRC mismatch");
                r = new Reader(hb2);
                id = r.Byte();
                if (id == kEncodedHeader) throw new InvalidDataException("7z: nested encoded header");
            }
            if (id != kHeader) throw new InvalidDataException("7z: header expected");
            Streams s = null;
            for (id = r.Byte(); id != kEnd; id = r.Byte())
            {
                if (id == kArchiveProperties) { for (int p = r.Byte(); p != 0; p = r.Byte()) r.Skip(r.Long()); }
                else if (id == kAdditionalStreamsInfo) throw new NotSupportedException("7z: additional streams");
                else if (id == kMainStreamsInfo) s = ReadStreams(r);
                else if (id == kFilesInfo)
                {
                    int n = r.Int();
                    for (int i = 0; i < n; i++) entries.Add(new Entry());
                    bool[] empty = null, emptyFile = null;
                    for (int p = r.Byte(); p != kEnd; p = r.Byte())
                    {
                        long size = r.Long();
                        int start = r.P;
                        switch (p)
                        {
                            case kEmptyStream:
                                empty = r.Bits(n);
                                for (int i = 0; i < n; i++) entries[i].HasStream = !empty[i];
                                break;
                            case kEmptyFile:
                            {
                                int ne = 0; foreach (var e in empty) if (e) ne++;
                                emptyFile = r.Bits(ne);
                                break;
                            }
                            case kName:
                            {
                                if (r.Byte() != 0) throw new NotSupportedException("7z: external names");
                                var bytes = r.Bytes((int)size - 1);
                                int at = 0;
                                for (int i = 0; i < n; i++)
                                {
                                    int e = at;
                                    while (bytes[e] != 0 || bytes[e + 1] != 0) e += 2;
                                    entries[i].Name = Encoding.Unicode.GetString(bytes, at, e - at);
                                    at = e + 2;
                                }
                                break;
                            }
                            case kWinAttributes:
                            {
                                var def = r.OptionalBits(n);
                                if (r.Byte() != 0) throw new NotSupportedException("7z: external attributes");
                                for (int i = 0; i < n; i++) if (def[i]) { uint a = r.U32(); if ((a & 0x10) != 0) entries[i].IsDir = true; }
                                break;
                            }
                        }
                        r.P = start;
                        r.Skip(size);
                    }
                    if (empty != null)
                    {
                        int k = 0;
                        for (int i = 0; i < n; i++)
                            if (empty[i]) { if (emptyFile == null || !emptyFile[k]) entries[i].IsDir = true; k++; }
                    }
                }
                else throw new NotSupportedException("7z header " + id);
            }
            return s;
        }

        /// <summary>The bytes its files have unpacked. (Its table of contents can be packed too: that takes a while when it is large.)</summary>
        public static long Unpacked(string path, Func<bool> cancelled)
        {
            using (var f = File.OpenRead(path))
            {
                var s = Header(f, new List<Entry>(), cancelled);
                long all = 0;
                if (s != null) foreach (var folder in s.Folders) all += folder.UnpackSize;
                return all;
            }
        }

        /// <summary>Unpacks the 7z archive at `path` into `dir` (made beforehand), reporting (files done, files). NotSupportedException:
        /// a method this reader does not decode (the caller uses SharpCompress then).</summary>
        public static void Extract(string path, string dir, Action<int, int> progress, Func<bool> cancelled)
        {
            using (var f = File.OpenRead(path))
            {
                var entries = new List<Entry>();
                var s = Header(f, entries, cancelled);
                int total = 0;
                foreach (var e in entries) if (!e.IsDir) total++;
                int done = 0;
                string root = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
                string Target(Entry e)
                {
                    string dst = Path.GetFullPath(Path.Combine(dir, e.Name.Replace('\\', '/').TrimStart('/')));
                    if (!dst.StartsWith(root, StringComparison.Ordinal)) throw new IOException("the archive names a file outside itself: " + e.Name);
                    return dst;
                }
                // empty files and folders
                foreach (var e in entries)
                {
                    if (e.HasStream) continue;
                    string dst = Target(e);
                    if (e.IsDir) Directory.CreateDirectory(dst);
                    else { Directory.CreateDirectory(Path.GetDirectoryName(dst)); File.WriteAllBytes(dst, new byte[0]); progress?.Invoke(++done, total); }
                }
                var withStream = entries.FindAll(e => e.HasStream);
                if (s == null)
                {
                    if (withStream.Count > 0) throw new InvalidDataException("7z: files without streams");
                    return;
                }
                // the streams, block by block, split into the files in order
                int fileIndex = 0, sub = 0;
                for (int fo = 0; fo < s.Folders.Count; fo++)
                {
                    if (cancelled != null && cancelled()) throw new OperationCanceledException();
                    int nsub = s.Folders[fo].NumUnpackStreams;
                    if (nsub == 0) continue;
                    FileStream outFile = null;
                    long outLeft = 0;
                    int localDone = 0;
                    uint crc = 0;
                    uint? expect = null;
                    string current = null;
                    // a block of several files whose own CRCs the archive leaves out: the block's CRC covers them all
                    bool wholeCrc = nsub != 1 && s.HasFolderCrc(fo);
                    uint blockCrc = 0xFFFFFFFF;
                    void Finish()                                   // the current file is complete: close and check it
                    {
                        outFile?.Dispose();
                        outFile = null;
                        if (expect.HasValue && ~crc != expect.Value) throw new InvalidDataException("7z: CRC mismatch in " + current);
                        progress?.Invoke(++done, total);
                    }
                    void Next()
                    {
                        while (localDone < nsub)
                        {
                            if (fileIndex >= withStream.Count || sub >= s.SubSizes.Count) throw new InvalidDataException("7z: more streams than files");
                            var e = withStream[fileIndex++];
                            outLeft = s.SubSizes[sub];
                            expect = sub < s.SubCrcs.Count ? s.SubCrcs[sub] : null;
                            sub++;
                            localDone++;
                            current = e.Name;
                            crc = 0xFFFFFFFF;
                            string dst = Target(e);
                            Directory.CreateDirectory(Path.GetDirectoryName(dst));
                            outFile = File.Create(dst);
                            if (outLeft > 0) return;
                            Finish();
                        }
                    }
                    try
                    {
                        Next();
                        DecodeFolder(f, 32 + s.PackPos, s, fo, (b, o, n) =>
                        {
                            while (n > 0)
                            {
                                if (outFile == null) throw new InvalidDataException("7z: a block holds more data than its files");
                                int k = (int)Math.Min(n, outLeft);
                                outFile.Write(b, o, k);
                                crc = CrcUpdate(crc, b, o, k);
                                if (wholeCrc) blockCrc = CrcUpdate(blockCrc, b, o, k);
                                o += k; n -= k; outLeft -= k;
                                if (outLeft == 0) { Finish(); Next(); }
                            }
                        }, cancelled);
                        if (outFile != null || localDone < nsub) throw new InvalidDataException("7z: a block ends before its files");
                        if (wholeCrc && ~blockCrc != s.FolderCrc[fo]) throw new InvalidDataException("7z: CRC mismatch in a block ending with " + current);
                    }
                    finally { outFile?.Dispose(); }
                }
                if (fileIndex < withStream.Count) throw new InvalidDataException("7z: " + (withStream.Count - fileIndex) + " files have no stream");
            }
        }
    }
}
