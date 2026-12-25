// The in-player converter: Unity-crunched DXT1 / DXT5 (Texture2D formats DXT1Crunched 28 / DXT5Crunched 29) -> their plain DXT1 / DXT5
// blocks, every mip level concatenated (2026-11-29). Desktop players keep crunched textures (Unity unpacks crunch at load, then
// uploads DXT); a phone has no DXT, so Unity would unpack crunch AND decompress the DXT on the CPU at every load - here the crunch
// is unpacked once at conversion and the DXT transcoded to ETC2 (Textures.BcToEtc2) like every other BC texture.
//
// A C# port of the decoding half of Unity's fork of crunch (Unity-Technologies/crunch, branch "unity", inc/crn_decomp.h - the
// copy setup builds crn_levels from, setup/bin/crunch_src; zlib licence: Copyright (c) 2010-2016 Richard Geldreich, Jr. and
// Binomial LLC), DXT1 and DXT5 only: the .crn header, the static Huffman symbol codec and its code-length models, the colour /
// alpha endpoint and selector palettes, and the block stream (endpoint references shared in 2 x 2 groups, palette deltas).
// Byte for byte the same as crn_levels on the game's crunched textures. Array bounds checks stay ON here: the
// input is a mod's as much as the game's, and a broken stream ends in an exception, which Textures turns into "copy".
using System;

namespace PcConvert
{
    public static class Crunch
    {
        const int MaxExpectedCodeSize = 16, MaxSupportedSyms = 8192, MaxTableBits = 11, HeaderMinSize = 74;
        const int FmtDxt1 = 0, FmtDxt5 = 2;

        /// <summary>The .crn data of a crunched texture -> (DXT1 or DXT5 as the Texture2D format, width, height, levels, the DXT
        /// blocks of every level, level 0 first). expectW / expectH / expectLevels (the Texture2D's, 0 = any): checked against the
        /// header before anything is allocated. Throws ConvertException on anything it does not take.</summary>
        public static (int fmt, int w, int h, int levels, byte[] dxt) Unpack(byte[] crn, int expectW = 0, int expectH = 0, int expectLevels = 0)
        {
            var u = new Unpacker(crn);
            if (expectW > 0 && u.Width != expectW || expectH > 0 && u.Height != expectH || expectLevels > 0 && u.Levels != expectLevels)
                throw new ConvertException($"crunch: {u.Width}x{u.Height} x{u.Levels}, the texture says {expectW}x{expectH} x{expectLevels}");
            int bb = u.Format == FmtDxt1 ? 8 : 16, total = 0;
            for (int l = 0; l < u.Levels; l++) total += Blocks(u.Width, l) * Blocks(u.Height, l) * bb;
            var outp = new byte[total];
            for (int l = 0, o = 0; l < u.Levels; l++)
            {
                int bx = Blocks(u.Width, l), by = Blocks(u.Height, l);
                u.UnpackLevel(l, outp, o, bx, by);
                o += bx * by * bb;
            }
            return (u.Format == FmtDxt1 ? Bc.DXT1 : Bc.DXT5, u.Width, u.Height, u.Levels, outp);
        }

        static int Blocks(int size, int level) => (Math.Max(1, size >> level) + 3) / 4;

        // ------------------------------------------------------------------ the .crn file
        sealed class Unpacker
        {
            readonly byte[] d;
            readonly int dataEnd;                                   // the header's data size: every section ends inside it
            public readonly int Width, Height, Levels, Format;
            readonly int[] levelOfs;
            readonly (int ofs, int size, int num) colorEndpoints, colorSelectors, alphaEndpoints, alphaSelectors;
            readonly Codec codec = new Codec();
            readonly Model referenceEncoding = new Model();
            readonly Model[] endpointDelta = { new Model(), new Model() }, selectorDelta = { new Model(), new Model() };
            uint[] colorEndpointPal = Array.Empty<uint>(), colorSelectorPal = Array.Empty<uint>();
            ushort[] alphaEndpointPal = Array.Empty<ushort>(), alphaSelectorPal = Array.Empty<ushort>();
            // the block buffer: per block column, the endpoint reference of the block below and the endpoints last used there
            int[] bufRef = Array.Empty<int>(), bufColor = Array.Empty<int>(), bufAlpha0 = Array.Empty<int>();

            int U(int at, int n) { int v = 0; for (int i = 0; i < n; i++) v = v << 8 | d[at + i]; return v; }   // big-endian packed

            public Unpacker(byte[] data)
            {
                d = data ?? throw new ConvertException("crunch: no data");
                if (d.Length < HeaderMinSize || U(0, 2) != ('H' << 8 | 'x')) throw new ConvertException("crunch: not a .crn file");
                int headerSize = U(2, 2);
                long dataSize = (uint)U(6, 4);
                if (headerSize < HeaderMinSize || dataSize < headerSize || d.Length < dataSize) throw new ConvertException("crunch: bad header");
                dataEnd = (int)dataSize;
                Width = U(12, 2); Height = U(14, 2); Levels = U(16, 1); int faces = U(17, 1); Format = U(18, 1);
                if (faces != 1) throw new ConvertException($"crunch: {faces} faces");
                if (Format != FmtDxt1 && Format != FmtDxt5) throw new ConvertException($"crunch: format {Format} (DXT1 / DXT5 only)");
                if (Width < 1 || Height < 1 || Width > 16384 || Height > 16384 || Levels < 1 || Levels > 15) throw new ConvertException("crunch: bad size");
                if (headerSize < 70 + 4 * Levels) throw new ConvertException("crunch: header too short for its levels");
                (int, int, int) Pal(int at) => (U(at, 3), U(at + 3, 3), U(at + 6, 2));
                colorEndpoints = Pal(33); colorSelectors = Pal(41); alphaEndpoints = Pal(49); alphaSelectors = Pal(57);
                int tablesSize = U(65, 2), tablesOfs = U(67, 3);
                levelOfs = new int[Levels];
                for (int i = 0; i < Levels; i++) levelOfs[i] = U(70 + 4 * i, 4);
                // the tables
                codec.Start(d, dataEnd, tablesOfs, tablesSize);
                codec.ReceiveModel(referenceEncoding);
                if (colorEndpoints.num == 0 && alphaEndpoints.num == 0) throw new ConvertException("crunch: no palettes");
                if (colorEndpoints.num != 0) { codec.ReceiveModel(endpointDelta[0]); codec.ReceiveModel(selectorDelta[0]); }
                if (alphaEndpoints.num != 0) { codec.ReceiveModel(endpointDelta[1]); codec.ReceiveModel(selectorDelta[1]); }
                // the palettes
                if (colorEndpoints.num != 0) { DecodeColorEndpoints(); DecodeColorSelectors(); }
                if (alphaEndpoints.num != 0) { DecodeAlphaEndpoints(); DecodeAlphaSelectors(); }
                if (Format == FmtDxt5 && alphaEndpoints.num == 0 || colorEndpoints.num == 0) throw new ConvertException("crunch: palettes missing for the format");
            }

            void DecodeColorEndpoints()
            {
                int n = colorEndpoints.num;
                colorEndpointPal = new uint[n];
                codec.Start(d, dataEnd, colorEndpoints.ofs, colorEndpoints.size);
                var dm0 = new Model(); var dm1 = new Model();
                codec.ReceiveModel(dm0); codec.ReceiveModel(dm1);
                uint a = 0, b = 0, c = 0, e = 0, f = 0, g = 0;
                for (int i = 0; i < n; i++)
                {
                    a = (a + codec.Decode(dm0)) & 31; b = (b + codec.Decode(dm1)) & 63; c = (c + codec.Decode(dm0)) & 31;
                    e = (e + codec.Decode(dm0)) & 31; f = (f + codec.Decode(dm1)) & 63; g = (g + codec.Decode(dm0)) & 31;
                    colorEndpointPal[i] = c | b << 5 | a << 11 | g << 16 | f << 21 | e << 27;
                }
            }

            void DecodeColorSelectors()
            {
                int n = colorSelectors.num;
                colorSelectorPal = new uint[n];
                codec.Start(d, dataEnd, colorSelectors.ofs, colorSelectors.size);
                var dm = new Model();
                codec.ReceiveModel(dm);
                uint s = 0;
                for (int i = 0; i < n; i++)
                {
                    for (int j = 0; j < 32; j += 4) s ^= codec.Decode(dm) << j;
                    colorSelectorPal[i] = ((s ^ s << 1) & 0xAAAAAAAA) | (s >> 1 & 0x55555555);
                }
            }

            void DecodeAlphaEndpoints()
            {
                int n = alphaEndpoints.num;
                alphaEndpointPal = new ushort[n];
                codec.Start(d, dataEnd, alphaEndpoints.ofs, alphaEndpoints.size);
                var dm = new Model();
                codec.ReceiveModel(dm);
                uint a = 0, b = 0;
                for (int i = 0; i < n; i++)
                {
                    a = (a + codec.Decode(dm)) & 255; b = (b + codec.Decode(dm)) & 255;
                    alphaEndpointPal[i] = (ushort)(a | b << 8);
                }
            }

            static readonly byte[] Dxt5FromLinear = { 0, 2, 3, 4, 5, 6, 7, 1 };

            void DecodeAlphaSelectors()
            {
                int n = alphaSelectors.num;
                alphaSelectorPal = new ushort[n * 3];
                codec.Start(d, dataEnd, alphaSelectors.ofs, alphaSelectors.size);
                var dm = new Model();
                codec.ReceiveModel(dm);
                var fromLinear = new byte[64];
                for (int i = 0; i < 64; i++) fromLinear[i] = (byte)(Dxt5FromLinear[i & 7] | Dxt5FromLinear[i >> 3] << 3);
                uint s0Linear = 0, s1Linear = 0;
                for (int i = 0; i < alphaSelectorPal.Length;)
                {
                    uint s0 = 0, s1 = 0;
                    for (int j = 0; j < 24; j += 6) { s0Linear ^= codec.Decode(dm) << j; s0 |= (uint)fromLinear[s0Linear >> j & 0x3F] << j; }
                    for (int j = 0; j < 24; j += 6) { s1Linear ^= codec.Decode(dm) << j; s1 |= (uint)fromLinear[s1Linear >> j & 0x3F] << j; }
                    alphaSelectorPal[i++] = (ushort)s0;
                    alphaSelectorPal[i++] = (ushort)(s0 >> 16 | s1 << 8);
                    alphaSelectorPal[i++] = (ushort)(s1 >> 8);
                }
            }

            static void Put32(byte[] o, int at, uint v) { o[at] = (byte)v; o[at + 1] = (byte)(v >> 8); o[at + 2] = (byte)(v >> 16); o[at + 3] = (byte)(v >> 24); }

            /// <summary>Level `level` (bx x by blocks) -> its DXT blocks at outp[o..], row by row.</summary>
            public void UnpackLevel(int level, byte[] outp, int o, int bx, int by)
            {
                int cur = levelOfs[level], next = level + 1 < Levels ? levelOfs[level + 1] : dataEnd;
                if (cur < 0 || next <= cur || next > dataEnd) throw new ConvertException($"crunch: bad level {level} offsets");
                codec.Start(d, dataEnd, cur, next - cur);
                bool dxt5 = Format == FmtDxt5;
                int bb = dxt5 ? 16 : 8;
                int width = (bx + 1) & ~1, height = (by + 1) & ~1;     // whole 2 x 2 groups
                if (bufRef.Length < width) { bufRef = new int[width]; bufColor = new int[width]; bufAlpha0 = new int[width]; }
                int numColor = colorEndpointPal.Length, numAlpha = alphaEndpointPal.Length;
                int colorIndex = 0, alpha0Index = 0;
                uint group = 0;
                for (int y = 0; y < height; y++)
                {
                    bool rowVisible = y < by;
                    for (int x = 0; x < width; x++)
                    {
                        bool visible = rowVisible && x < bx;
                        if ((y & 1) == 0 && (x & 1) == 0) group = codec.Decode(referenceEncoding);
                        int reference;
                        if ((y & 1) != 0) reference = bufRef[x];
                        else
                        {
                            reference = (int)(group & 3); group >>= 2;
                            bufRef[x] = (int)(group & 3); group >>= 2;
                        }
                        if (reference == 0)
                        {
                            colorIndex += (int)codec.Decode(endpointDelta[0]);
                            if (colorIndex >= numColor) colorIndex -= numColor;
                            bufColor[x] = colorIndex;
                            if (dxt5)
                            {
                                alpha0Index += (int)codec.Decode(endpointDelta[1]);
                                if (alpha0Index >= numAlpha) alpha0Index -= numAlpha;
                                bufAlpha0[x] = alpha0Index;
                            }
                        }
                        else if (reference == 1)
                        {
                            bufColor[x] = colorIndex;
                            if (dxt5) bufAlpha0[x] = alpha0Index;
                        }
                        else
                        {
                            colorIndex = bufColor[x];
                            if (dxt5) alpha0Index = bufAlpha0[x];
                        }
                        int colorSelector = (int)codec.Decode(selectorDelta[0]);
                        int alphaSelector = dxt5 ? (int)codec.Decode(selectorDelta[1]) : 0;
                        if (!visible) continue;
                        int p = o + (y * bx + x) * bb;
                        if (dxt5)
                        {
                            int a = alphaSelector * 3;
                            Put32(outp, p, alphaEndpointPal[alpha0Index] | (uint)alphaSelectorPal[a] << 16);
                            Put32(outp, p + 4, alphaSelectorPal[a + 1] | (uint)alphaSelectorPal[a + 2] << 16);
                            p += 8;
                        }
                        Put32(outp, p, colorEndpointPal[colorIndex]);
                        Put32(outp, p + 4, colorSelectorPal[colorSelector]);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ static Huffman coding
        sealed class Model
        {
            public int TotalSyms;
            public byte[] CodeSizes = Array.Empty<byte>();
            // the decoder tables
            public int TableBits, TableShift, DecodeStartCodeSize;
            public uint TableMaxCode;
            public readonly uint[] MaxCodes = new uint[MaxExpectedCodeSize + 1];
            public readonly int[] ValPtrs = new int[MaxExpectedCodeSize + 1];
            public uint[] Lookup = Array.Empty<uint>();
            public ushort[] Sorted = Array.Empty<ushort>();

            public void Prepare()
            {
                TotalSyms = CodeSizes.Length;
                if (TotalSyms < 1 || TotalSyms > MaxSupportedSyms) throw new ConvertException("crunch: bad model");
                int tableBits = TotalSyms > 16 ? Math.Min(1 + CeilLog2(TotalSyms), MaxTableBits) : 0;
                var numCodes = new int[MaxExpectedCodeSize + 1];
                foreach (var c in CodeSizes) { if (c > MaxExpectedCodeSize) throw new ConvertException("crunch: code too long"); if (c != 0) numCodes[c]++; }
                var minCodes = new uint[MaxExpectedCodeSize];
                var sortedPos = new int[MaxExpectedCodeSize + 1];
                uint curCode = 0; int used = 0, minSize = int.MaxValue, maxSize = 0;
                for (int i = 1; i <= MaxExpectedCodeSize; i++)
                {
                    int n = numCodes[i];
                    if (n == 0) MaxCodes[i - 1] = 0;
                    else
                    {
                        minSize = Math.Min(minSize, i); maxSize = Math.Max(maxSize, i);
                        minCodes[i - 1] = curCode;
                        uint m = curCode + (uint)n - 1;
                        MaxCodes[i - 1] = 1 + ((m << (16 - i)) | (uint)((1 << (16 - i)) - 1));
                        ValPtrs[i - 1] = used;
                        sortedPos[i] = used;
                        curCode += (uint)n; used += n;
                    }
                    curCode <<= 1;
                }
                if (used == 0) throw new ConvertException("crunch: empty model");
                Sorted = new ushort[used];
                for (int i = 0; i < TotalSyms; i++) { int c = CodeSizes[i]; if (c != 0) Sorted[sortedPos[c]++] = (ushort)i; }
                if (tableBits <= minSize) tableBits = 0;
                TableBits = tableBits;
                if (tableBits != 0)
                {
                    Lookup = new uint[1 << tableBits];
                    Array.Fill(Lookup, uint.MaxValue);
                    for (int size = 1; size <= tableBits; size++)
                    {
                        if (numCodes[size] == 0) continue;
                        int fill = tableBits - size;
                        uint minCode = minCodes[size - 1], maxCode = UnshiftedMaxCode(size);
                        int valPtr = ValPtrs[size - 1];
                        for (uint code = minCode; code <= maxCode; code++)
                        {
                            uint sym = Sorted[valPtr + (int)(code - minCode)];
                            for (int j = 0; j < 1 << fill; j++) Lookup[j + (int)(code << fill)] = sym | (uint)size << 16;
                        }
                    }
                }
                for (int i = 0; i < MaxExpectedCodeSize; i++) ValPtrs[i] -= (int)minCodes[i];
                TableMaxCode = 0;
                DecodeStartCodeSize = minSize;
                if (tableBits != 0)
                {
                    int i;
                    for (i = tableBits; i >= 1; i--)
                        if (numCodes[i] != 0) { TableMaxCode = MaxCodes[i - 1]; break; }
                    if (i >= 1)
                    {
                        DecodeStartCodeSize = tableBits + 1;
                        for (int j = tableBits + 1; j <= maxSize; j++)
                            if (numCodes[j] != 0) { DecodeStartCodeSize = j; break; }
                    }
                }
                MaxCodes[MaxExpectedCodeSize] = uint.MaxValue;
                ValPtrs[MaxExpectedCodeSize] = 0xFFFFF;
                TableShift = 32 - TableBits;
            }

            uint UnshiftedMaxCode(int len)
            {
                uint k = MaxCodes[len - 1];
                return k == 0 ? uint.MaxValue : (k - 1) >> (16 - len);
            }

            static int CeilLog2(int v)
            {
                int l = 0;
                while ((1 << (l + 1)) <= v) l++;          // floor
                if (v > 1 << l) l++;
                return l;
            }
        }

        sealed class Codec
        {
            byte[] buf; int next, end;
            uint bitBuf; int bitCount;
            int padBits;                                        // zero bits fed in past the end: lookahead only, never consumed

            public void Start(byte[] d, int limit, int ofs, int size)
            {
                if (size <= 0 || ofs < 0 || (long)ofs + size > limit) throw new ConvertException("crunch: bad stream bounds");
                buf = d; next = ofs; end = ofs + size; bitBuf = 0; bitCount = 0; padBits = 0;
            }

            uint NextByte()
            {
                if (next < end) return buf[next++];
                padBits += 8;
                return 0u;
            }

            void Consume(int n)
            {
                bitBuf <<= n;
                bitCount -= n;
                if (bitCount < padBits) throw new ConvertException("crunch: stream ends early");
            }

            uint GetBits(int n)
            {
                while (bitCount < n)
                {
                    uint c = NextByte();
                    bitCount += 8;
                    bitBuf |= c << (32 - bitCount);
                }
                uint r = bitBuf >> (32 - n);
                Consume(n);
                return r;
            }

            public uint DecodeBits(int n) => n == 0 ? 0 : n > 16 ? GetBits(n - 16) << 16 | GetBits(16) : GetBits(n);

            const int MaxCodelengthCodes = 21;
            static readonly byte[] MostProbableCodelengthCodes = { 17, 18, 19, 20, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15, 16 };

            public void ReceiveModel(Model model)
            {
                int total = (int)DecodeBits(14);                       // total_bits(8192)
                if (total == 0) { model.CodeSizes = Array.Empty<byte>(); model.TotalSyms = 0; return; }
                if (total > MaxSupportedSyms) throw new ConvertException("crunch: too many symbols");
                model.CodeSizes = new byte[total];
                int sends = (int)DecodeBits(5);
                if (sends < 1 || sends > MaxCodelengthCodes) throw new ConvertException("crunch: bad code length codes");
                var dm = new Model { CodeSizes = new byte[MaxCodelengthCodes] };
                for (int i = 0; i < sends; i++) dm.CodeSizes[MostProbableCodelengthCodes[i]] = (byte)DecodeBits(3);
                dm.Prepare();
                int ofs = 0;
                while (ofs < total)
                {
                    int remaining = total - ofs;
                    uint code = Decode(dm);
                    if (code <= 16) model.CodeSizes[ofs++] = (byte)code;
                    else if (code == 17 || code == 18)
                    {
                        int len = code == 17 ? (int)DecodeBits(3) + 3 : (int)DecodeBits(7) + 11;
                        if (len > remaining) throw new ConvertException("crunch: bad zero run");
                        ofs += len;
                    }
                    else if (code == 19 || code == 20)
                    {
                        int len = code == 19 ? (int)DecodeBits(2) + 3 : (int)DecodeBits(6) + 7;
                        if (ofs == 0 || len > remaining) throw new ConvertException("crunch: bad repeat");
                        byte prev = model.CodeSizes[ofs - 1];
                        if (prev == 0) throw new ConvertException("crunch: repeat of nothing");
                        for (int e = ofs + len; ofs < e;) model.CodeSizes[ofs++] = prev;
                    }
                    else throw new ConvertException("crunch: bad code length code");
                }
                model.Prepare();
            }

            public uint Decode(Model m)
            {
                if (m.TotalSyms == 0) throw new ConvertException("crunch: decode with an empty model");
                if (bitCount < 24)
                {
                    if (bitCount < 16)
                    {
                        uint c0 = NextByte();
                        uint c1 = NextByte();
                        bitCount += 16;
                        bitBuf |= (c0 << 8 | c1) << (32 - bitCount);
                    }
                    else
                    {
                        uint c = NextByte();
                        bitCount += 8;
                        bitBuf |= c << (32 - bitCount);
                    }
                }
                uint k = (bitBuf >> 16) + 1;
                uint sym; int len;
                if (k <= m.TableMaxCode)
                {
                    uint t = m.Lookup[bitBuf >> (32 - m.TableBits)];
                    if (t == uint.MaxValue) throw new ConvertException("crunch: corrupt stream");
                    sym = t & 0xFFFF; len = (int)(t >> 16);
                }
                else
                {
                    len = m.DecodeStartCodeSize;
                    while (k > m.MaxCodes[len - 1]) len++;
                    int valPtr = m.ValPtrs[len - 1] + (int)(bitBuf >> (32 - len));
                    if ((uint)valPtr >= (uint)m.TotalSyms || valPtr >= m.Sorted.Length) throw new ConvertException("crunch: corrupt stream");
                    sym = m.Sorted[valPtr];
                }
                Consume(len);
                return sym;
            }
        }
    }
}
