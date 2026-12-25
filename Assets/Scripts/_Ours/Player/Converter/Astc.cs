// ASTC (LDR, 2D) decoder: Switch textures -> RGBA32 for GPUs without ASTC (desktop). Written from the Khronos ASTC
// specification (block modes, integer sequence encoding, partitioning, colour endpoint modes, weight infill).
// Output per texel: the 16-bit interpolated value per channel, reduced to 8 bits as texture2ddecoder does
// ((c * 255 + 32768) >> 16), so a decode matches the Python converter's byte for byte (checked over the dump).
// HDR endpoint modes and illegal blocks decode to opaque magenta (the specification's error colour).
using System;

namespace PcConvert
{
    public static class Astc
    {
        // the 21 integer-sequence ranges (number of levels) and their encodings
        static readonly int[] Levels = { 2, 3, 4, 5, 6, 8, 10, 12, 16, 20, 24, 32, 40, 48, 64, 80, 96, 128, 160, 192, 256 };
        static readonly int[] Trits = { 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0 };
        static readonly int[] Quints = { 0, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0 };
        static readonly int[] BitsOf = { 1, 0, 2, 0, 1, 3, 1, 2, 4, 2, 3, 5, 3, 4, 6, 4, 5, 7, 5, 6, 8 };
        static readonly byte[][] ColorUnquant = new byte[21][];
        static readonly byte[][] WeightUnquant = new byte[12][];

        static Astc()
        {
            for (int q = 0; q < 21; q++)
            {
                var t = new byte[Levels[q]];
                for (int v = 0; v < t.Length; v++) t[v] = (byte)UnquantColor(q, v);
                ColorUnquant[q] = t;
            }
            for (int q = 0; q < 12; q++)
            {
                var t = new byte[Levels[q]];
                for (int v = 0; v < t.Length; v++) t[v] = (byte)UnquantWeight(q, v);
                WeightUnquant[q] = t;
            }
        }

        static int Bit(int v, int i) => (v >> i) & 1;

        static int Replicate(int v, int from, int to)
        {
            if (from == 0) return 0;
            int r = 0, have = 0;
            while (have < to) { r = (r << from) | v; have += from; }
            return r >> (have - to);
        }

        static int UnquantColor(int q, int v)
        {
            int b = BitsOf[q];
            if (Trits[q] == 0 && Quints[q] == 0) return Replicate(v, b, 8);
            if (b == 0)
                return Trits[q] != 0 ? new[] { 0, 128, 255 }[v] : new[] { 0, 64, 128, 191, 255 }[v];
            int d = v >> b, m = v & ((1 << b) - 1);
            int a = Bit(m, 0) != 0 ? 0x1FF : 0;
            int B = 0, C = 0;
            int bb = Bit(m, 1), c = Bit(m, 2), dd = Bit(m, 3), e = Bit(m, 4), f = Bit(m, 5);
            if (Trits[q] != 0)
                switch (b)
                {
                    case 1: C = 204; break;
                    case 2: C = 93; B = (bb << 8) | (bb << 4) | (bb << 2) | (bb << 1); break;                      // b000b0bb0
                    case 3: C = 44; B = (c << 8) | (bb << 7) | (c << 3) | (bb << 2) | (c << 1) | bb; break;       // cb000cbcb
                    case 4: C = 22; B = (dd << 8) | (c << 7) | (bb << 6) | (dd << 2) | (c << 1) | bb; break;      // dcb000dcb
                    case 5: C = 11; B = (e << 8) | (dd << 7) | (c << 6) | (bb << 5) | (e << 1) | dd; break;       // edcb000ed
                    case 6: C = 5; B = (f << 8) | (e << 7) | (dd << 6) | (c << 5) | (bb << 4) | f; break;         // fedcb000f
                }
            else
                switch (b)
                {
                    case 1: C = 113; break;
                    case 2: C = 54; B = (bb << 8) | (bb << 3) | (bb << 2); break;                                 // b0000bb00
                    case 3: C = 26; B = (c << 8) | (bb << 7) | (c << 2) | (bb << 1) | c; break;                   // cb0000cbc
                    case 4: C = 13; B = (dd << 8) | (c << 7) | (bb << 6) | (dd << 1) | c; break;                  // dcb0000dc
                    case 5: C = 6; B = (e << 8) | (dd << 7) | (c << 6) | (bb << 5) | e; break;                    // edcb0000e
                }
            int t = d * C + B;
            t ^= a;
            return (a & 0x80) | (t >> 2);
        }

        static int UnquantWeight(int q, int v)
        {
            int b = BitsOf[q], r;
            if (Trits[q] == 0 && Quints[q] == 0) r = Replicate(v, b, 6);
            else if (b == 0) r = Trits[q] != 0 ? new[] { 0, 32, 63 }[v] : new[] { 0, 16, 32, 47, 63 }[v];
            else
            {
                int d = v >> b, m = v & ((1 << b) - 1);
                int a = Bit(m, 0) != 0 ? 0x7F : 0;
                int B = 0, C = 0, bb = Bit(m, 1), c = Bit(m, 2);
                if (Trits[q] != 0)
                    switch (b)
                    {
                        case 1: C = 50; break;
                        case 2: C = 23; B = (bb << 6) | (bb << 2) | bb; break;                                   // b000b0b
                        case 3: C = 11; B = (c << 6) | (bb << 5) | (c << 1) | bb; break;                         // cb000cb
                    }
                else
                    switch (b)
                    {
                        case 1: C = 28; break;
                        case 2: C = 13; B = (bb << 6) | (bb << 1); break;                                        // b0000b0
                    }
                int t = d * C + B;
                t ^= a;
                r = (a & 0x20) | (t >> 2);
            }
            return r > 32 ? r + 1 : r;
        }

        static int IseBits(int count, int q) =>
            Trits[q] != 0 ? (8 * count + 4) / 5 + count * BitsOf[q] :
            Quints[q] != 0 ? (7 * count + 2) / 3 + count * BitsOf[q] : count * BitsOf[q];

        /// <summary>Reads `count` bits at `pos` of a 128-bit block (little-endian bit order); bits past `limit` read as 0.</summary>
        static int Read(ulong lo, ulong hi, int pos, int count, int limit = 128)
        {
            int v = 0;
            for (int i = 0; i < count; i++)
            {
                int p = pos + i;
                if (p >= limit) break;
                ulong w = p < 64 ? lo : hi;
                v |= (int)((w >> (p & 63)) & 1) << i;
            }
            return v;
        }

        static void Put(int[] outv, int at, int count, int high, int low, int b, int mask)
        {
            if (at < count) outv[at] = (high << b) | (low & mask);
        }

        static void DecodeIse(ulong lo, ulong hi, int start, int count, int q, int[] outv)
        {
            int b = BitsOf[q], limit = start + IseBits(count, q), p = start, mask = (1 << b) - 1;
            if (Trits[q] != 0)
            {
                for (int i = 0; i < count; i += 5)
                {
                    int m0 = Read(lo, hi, p, b, limit); p += b; int t = Read(lo, hi, p, 2, limit); p += 2;
                    int m1 = Read(lo, hi, p, b, limit); p += b; t |= Read(lo, hi, p, 2, limit) << 2; p += 2;
                    int m2 = Read(lo, hi, p, b, limit); p += b; t |= Read(lo, hi, p, 1, limit) << 4; p += 1;
                    int m3 = Read(lo, hi, p, b, limit); p += b; t |= Read(lo, hi, p, 2, limit) << 5; p += 2;
                    int m4 = Read(lo, hi, p, b, limit); p += b; t |= Read(lo, hi, p, 1, limit) << 7; p += 1;
                    int c, t0, t1, t2, t3, t4;
                    if (((t >> 2) & 7) == 7) { c = ((t >> 5) << 2) | (t & 3); t4 = 2; t3 = 2; }
                    else
                    {
                        c = t & 0x1F;
                        if (((t >> 5) & 3) == 3) { t4 = 2; t3 = Bit(t, 7); }
                        else { t4 = Bit(t, 7); t3 = (t >> 5) & 3; }
                    }
                    if ((c & 3) == 3) { t2 = 2; t1 = Bit(c, 4); t0 = (Bit(c, 3) << 1) | (Bit(c, 2) & ~Bit(c, 3) & 1); }
                    else if (((c >> 2) & 3) == 3) { t2 = 2; t1 = 2; t0 = c & 3; }
                    else { t2 = Bit(c, 4); t1 = (c >> 2) & 3; t0 = (Bit(c, 1) << 1) | (Bit(c, 0) & ~Bit(c, 1) & 1); }
                    // (no small arrays per group: each was an allocation, and IL2CPP's allocator is one lock for all workers)
                    Put(outv, i, count, t0, m0, b, mask); Put(outv, i + 1, count, t1, m1, b, mask); Put(outv, i + 2, count, t2, m2, b, mask);
                    Put(outv, i + 3, count, t3, m3, b, mask); Put(outv, i + 4, count, t4, m4, b, mask);
                }
            }
            else if (Quints[q] != 0)
            {
                for (int i = 0; i < count; i += 3)
                {
                    int m0 = Read(lo, hi, p, b, limit); p += b; int t = Read(lo, hi, p, 3, limit); p += 3;
                    int m1 = Read(lo, hi, p, b, limit); p += b; t |= Read(lo, hi, p, 2, limit) << 3; p += 2;
                    int m2 = Read(lo, hi, p, b, limit); p += b; t |= Read(lo, hi, p, 2, limit) << 5; p += 2;
                    int q0, q1, q2;
                    if (((t >> 1) & 3) == 3 && ((t >> 5) & 3) == 0)
                    {
                        q2 = (Bit(t, 0) << 2) | ((Bit(t, 4) & ~Bit(t, 0) & 1) << 1) | (Bit(t, 3) & ~Bit(t, 0) & 1);
                        q1 = 4; q0 = 4;
                    }
                    else
                    {
                        int c;
                        if (((t >> 1) & 3) == 3) { q2 = 4; c = (((t >> 3) & 3) << 3) | ((~(t >> 5) & 3) << 1) | (t & 1); }
                        else { q2 = (t >> 5) & 3; c = t & 0x1F; }
                        if ((c & 7) == 5) { q1 = 4; q0 = (c >> 3) & 3; }
                        else { q1 = (c >> 3) & 3; q0 = c & 7; }
                    }
                    Put(outv, i, count, q0, m0, b, mask); Put(outv, i + 1, count, q1, m1, b, mask); Put(outv, i + 2, count, q2, m2, b, mask);
                }
            }
            else
                for (int i = 0; i < count; i++) { outv[i] = Read(lo, hi, p, b, limit); p += b; }
        }

        /// <summary>
        /// One line of the standard's table of 2D block modes. Bits spells the 11 mode bits, bit 10 first:
        /// 0 and 1 are fixed, D = two planes, H = high precision, RR = R2 R1, r = R0, A and B = the size fields.
        /// </summary>
        readonly struct ModeRow
        {
            public readonly string Bits;
            public readonly int Width, WidthA, WidthB, Height, HeightA, HeightB;

            /// <summary>Width = w + wa * A + wb * B, height = h + ha * A + hb * B.</summary>
            public ModeRow(string bits, int w, int wa, int wb, int h, int ha, int hb)
            {
                Bits = bits;
                Width = w; WidthA = wa; WidthB = wb;
                Height = h; HeightA = ha; HeightB = hb;
            }
        }

        /// <summary>
        /// All 2048 block modes, expanded once from the rows of the standard's table. A class of its own, so that it
        /// is filled on first use, when the static data IseBits may need is there.
        /// Entry: 0 = not usable, else 0x8000 | dual &lt;&lt; 12 | range &lt;&lt; 8 | height &lt;&lt; 4 | width.
        /// </summary>
        static class ModeTable
        {
            public static readonly ushort[] Entries = Expand();

            static ushort[] Expand()
            {
                var rows = new[]
                {
                    new ModeRow("DHBBAAr00RR",  4, 0, 1,  2, 1, 0),
                    new ModeRow("DHBBAAr01RR",  8, 0, 1,  2, 1, 0),
                    new ModeRow("DHBBAAr10RR",  2, 1, 0,  8, 0, 1),
                    new ModeRow("DH0BAAr11RR",  2, 1, 0,  6, 0, 1),
                    new ModeRow("DH1BAAr11RR",  2, 0, 1,  2, 1, 0),
                    new ModeRow("DH00AArRR00", 12, 0, 0,  2, 1, 0),
                    new ModeRow("DH01AArRR00",  2, 1, 0, 12, 0, 0),
                    new ModeRow("DH1100rRR00",  6, 0, 0, 10, 0, 0),
                    new ModeRow("DH1101rRR00", 10, 0, 0,  6, 0, 0),
                    new ModeRow("BB10AArRR00",  6, 1, 0,  6, 0, 1), // no D and H here: both are 0
                };
                var entries = new ushort[2048];
                for (int mode = 0; mode < entries.Length; mode++)
                    for (int i = 0; i < rows.Length && entries[mode] == 0; i++)
                        entries[mode] = Match(rows[i], mode);
                return entries;
            }

            /// <summary>The entry of a mode if it has the form of this row and is within the limits, else 0.</summary>
            static ushort Match(in ModeRow row, int mode)
            {
                int a = 0, b = 0, d = 0, h = 0, r0 = 0, r21 = 0;
                for (int i = 0; i < 11; i++)
                {
                    int bit = mode >> (10 - i) & 1;
                    switch (row.Bits[i])
                    {
                        case 'A': a = a * 2 + bit; break;
                        case 'B': b = b * 2 + bit; break;
                        case 'D': d = bit; break;
                        case 'H': h = bit; break;
                        case 'r': r0 = bit; break;
                        case 'R': r21 = r21 * 2 + bit; break;
                        default:
                            if (row.Bits[i] - '0' != bit) return 0;
                            break;
                    }
                }
                // R2 R1 = 00 has no weight range. In the first five rows those two bits are the lowest ones, where 00
                // announces the other five rows; there it is the reserved pattern xxxxxxx0000.
                if (r21 == 0) return 0;

                // R = 2..7 are the ranges 2, 3, 4, 5, 6, 8 levels, with H the ranges 10, 12, 16, 20, 24, 32.
                int range = r21 * 2 + r0 - 2 + 6 * h;
                int width = row.Width + row.WidthA * a + row.WidthB * b;
                int height = row.Height + row.HeightA * a + row.HeightB * b;
                int weights = width * height << d;
                if (weights > 64) return 0;
                int bits = IseBits(weights, range);
                if (bits < 24 || bits > 96) return 0;
                return (ushort)(0x8000 | d << 12 | range << 8 | height << 4 | width);
            }
        }

        /// <summary>
        /// Weight grid, planes and weight range of the 11 block mode bits (Khronos Data Format Specification, ASTC,
        /// "Block mode"). False for reserved modes, void-extent blocks, more than 64 weights and a weight bit count
        /// outside 24..96.
        /// </summary>
        static bool BlockMode(int mode, out int xw, out int yw, out bool dual, out int quant)
        {
            int entry = ModeTable.Entries[mode & 0x7FF];
            xw = entry & 15;
            yw = entry >> 4 & 15;
            quant = entry >> 8 & 15;
            dual = (entry & 0x1000) != 0;
            return entry != 0;
        }

        /// <summary>What the header of a block says about the rest of it.</summary>
        readonly struct Layout
        {
            /// <summary>The weight grid.</summary>
            public readonly int GridWidth, GridHeight;
            /// <summary>Index of the weight range, and the bits all weights take at the top of the block.</summary>
            public readonly int WeightRange, WeightBits;
            /// <summary>Partition count (1..4) and the 10-bit seed of the partition pattern (0 for one partition).</summary>
            public readonly int Partitions, Seed;
            /// <summary>The colour component (0..3) that uses the second weight plane, -1 without one.</summary>
            public readonly int PlaneComponent;
            /// <summary>Number of colour endpoint integers, their first bit, and the index of their range (0..20).</summary>
            public readonly int EndpointCount, EndpointStart, EndpointRange;

            public bool Dual => PlaneComponent >= 0;

            public Layout(int gridWidth, int gridHeight, int weightRange, int weightBits, int partitions, int seed,
                int planeComponent, int endpointCount, int endpointStart, int endpointRange)
            {
                GridWidth = gridWidth;
                GridHeight = gridHeight;
                WeightRange = weightRange;
                WeightBits = weightBits;
                Partitions = partitions;
                Seed = seed;
                PlaneComponent = planeComponent;
                EndpointCount = endpointCount;
                EndpointStart = endpointStart;
                EndpointRange = endpointRange;
            }
        }

        /// <summary>
        /// Reads the header of a block of bw x bh texels (Khronos Data Format Specification, ASTC, "Block layout",
        /// "Partitioning", "Color endpoint mode", "Color endpoint data size determination" and "Illegal encodings").
        /// cem[0..3] receives the colour endpoint mode of each partition, 0 for partitions the block does not have.
        /// False for an error block and for void extent; layout and cem mean nothing then. The HDR endpoint modes
        /// (2, 3, 7, 11, 14, 15) are no layout error: they are returned like the others.
        /// </summary>
        static bool ReadLayout(ulong lo, ulong hi, int bw, int bh, int[] cem, out Layout layout)
        {
            layout = default;
            if (!BlockMode((int)(lo & 0x7FF), out int xw, out int yw, out bool dual, out int range)) return false;
            if (xw > bw || yw > bh) return false;
            int partitions = Read(lo, hi, 11, 2) + 1;
            if (dual && partitions == 4) return false;

            // The weights fill the block from the top down; "top" is the lowest bit in use above the endpoints.
            int weightBits = IseBits(dual ? xw * yw * 2 : xw * yw, range);
            int top = 128 - weightBits;

            for (int i = 0; i < 4; i++) cem[i] = 0;
            int seed = 0, start;
            if (partitions == 1)
            {
                cem[0] = Read(lo, hi, 13, 4);
                start = 17;
            }
            else
            {
                seed = Read(lo, hi, 13, 10);
                int form = Read(lo, hi, 23, 2);
                int info = Read(lo, hi, 25, 4);
                start = 29;
                if (form == 0)
                {
                    for (int i = 0; i < partitions; i++) cem[i] = info;
                }
                else
                {
                    // One bit per partition chooses between class form - 1 and the next one, then come two bits per
                    // partition for the mode within its class. Of these 3 * partitions bits four are in the header,
                    // the others lie right below the weights.
                    int extra = 3 * partitions - 4;
                    top -= extra;
                    info |= Read(lo, hi, top, extra) << 4;
                    for (int i = 0; i < partitions; i++)
                    {
                        int cls = form - 1 + (info >> i & 1);
                        cem[i] = cls * 4 + (info >> (partitions + 2 * i) & 3);
                    }
                }
            }

            int component = -1;
            if (dual)
            {
                top -= 2;
                component = Read(lo, hi, top, 2);
            }

            // A mode of class c has c + 1 pairs of integers.
            int count = 0;
            for (int i = 0; i < partitions; i++) count += (cem[i] / 4 + 1) * 2;
            if (count > 18) return false;
            int room = top - start;
            if (room < (13 * count + 4) / 5) return false;

            // The check above is the size in the range of 6 levels (index 4), so the search ends there at the latest.
            int endpointRange = 20;
            while (IseBits(count, endpointRange) > room) endpointRange--;

            layout = new Layout(xw, yw, range, weightBits, partitions, seed, component, count, start, endpointRange);
            return true;
        }

        static uint Hash52(uint p)
        {
            p ^= p >> 15; p -= p << 17; p += p << 7; p += p << 4; p ^= p >> 5;
            p += p << 16; p ^= p >> 7; p ^= p >> 3; p ^= p << 6; p ^= p >> 17;
            return p;
        }

        static int SelectPartition(int seed, int x, int y, int partitions, bool small)
        {
            if (small) { x <<= 1; y <<= 1; }
            seed += (partitions - 1) * 1024;
            uint rnum = Hash52((uint)seed);
            int s1 = (int)(rnum & 0xF), s2 = (int)((rnum >> 4) & 0xF), s3 = (int)((rnum >> 8) & 0xF), s4 = (int)((rnum >> 12) & 0xF);
            int s5 = (int)((rnum >> 16) & 0xF), s6 = (int)((rnum >> 20) & 0xF), s7 = (int)((rnum >> 24) & 0xF), s8 = (int)((rnum >> 28) & 0xF);
            s1 *= s1; s2 *= s2; s3 *= s3; s4 *= s4; s5 *= s5; s6 *= s6; s7 *= s7; s8 *= s8;
            int sh1, sh2;
            if ((seed & 1) != 0) { sh1 = (seed & 2) != 0 ? 4 : 5; sh2 = partitions == 3 ? 6 : 5; }
            else { sh1 = partitions == 3 ? 6 : 5; sh2 = (seed & 2) != 0 ? 4 : 5; }
            s1 >>= sh1; s2 >>= sh2; s3 >>= sh1; s4 >>= sh2; s5 >>= sh1; s6 >>= sh2; s7 >>= sh1; s8 >>= sh2;
            int a = (s1 * x + s2 * y + (int)(rnum >> 14)) & 0x3F;
            int b = (s3 * x + s4 * y + (int)(rnum >> 10)) & 0x3F;
            int c = (s5 * x + s6 * y + (int)(rnum >> 6)) & 0x3F;
            int d = (s7 * x + s8 * y + (int)(rnum >> 2)) & 0x3F;
            if (partitions < 4) d = 0;
            if (partitions < 3) c = 0;
            if (a >= b && a >= c && a >= d) return 0;
            if (b >= c && b >= d) return 1;
            if (c >= d) return 2;
            return 3;
        }

        static int Clamp(int v) => v < 0 ? 0 : v > 255 ? 255 : v;

        static void BitTransferSigned(ref int a, ref int b)
        {
            b >>= 1; b |= a & 0x80; a >>= 1; a &= 0x3F;
            if ((a & 0x20) != 0) a -= 0x40;
        }

        /// <summary>LDR endpoints of one partition into e0/e1 (RGBA); false for HDR modes.</summary>
        static bool Endpoints(int cem, int[] v, int o, int[] e0, int[] e1)
        {
            void Set(int[] e, int r, int g, int b, int a) { e[0] = Clamp(r); e[1] = Clamp(g); e[2] = Clamp(b); e[3] = Clamp(a); }
            int v0 = v[o], v1 = v[o + 1], v2 = cem >= 4 ? v[o + 2] : 0, v3 = cem >= 4 ? v[o + 3] : 0;
            int v4 = cem >= 8 ? v[o + 4] : 0, v5 = cem >= 8 ? v[o + 5] : 0, v6 = cem >= 12 ? v[o + 6] : 0, v7 = cem >= 12 ? v[o + 7] : 0;
            switch (cem)
            {
                case 0: Set(e0, v0, v0, v0, 255); Set(e1, v1, v1, v1, 255); return true;
                case 1:
                    {
                        int l0 = (v0 >> 2) | (v1 & 0xC0), l1 = l0 + (v1 & 0x3F);
                        if (l1 > 255) l1 = 255;
                        Set(e0, l0, l0, l0, 255); Set(e1, l1, l1, l1, 255); return true;
                    }
                case 4: Set(e0, v0, v0, v0, v2); Set(e1, v1, v1, v1, v3); return true;
                case 5:
                    BitTransferSigned(ref v1, ref v0); BitTransferSigned(ref v3, ref v2);
                    Set(e0, v0, v0, v0, v2); Set(e1, v0 + v1, v0 + v1, v0 + v1, v2 + v3); return true;
                case 6: Set(e0, (v0 * v3) >> 8, (v1 * v3) >> 8, (v2 * v3) >> 8, 255); Set(e1, v0, v1, v2, 255); return true;
                case 8:
                    if (v1 + v3 + v5 >= v0 + v2 + v4) { Set(e0, v0, v2, v4, 255); Set(e1, v1, v3, v5, 255); }
                    else { Set(e0, (v1 + v5) >> 1, (v3 + v5) >> 1, v5, 255); Set(e1, (v0 + v4) >> 1, (v2 + v4) >> 1, v4, 255); }
                    return true;
                case 9:
                    BitTransferSigned(ref v1, ref v0); BitTransferSigned(ref v3, ref v2); BitTransferSigned(ref v5, ref v4);
                    if (v1 + v3 + v5 >= 0) { Set(e0, v0, v2, v4, 255); Set(e1, v0 + v1, v2 + v3, v4 + v5, 255); }
                    else
                    {
                        int r = v0 + v1, g = v2 + v3, b = v4 + v5;
                        Set(e0, (r + b) >> 1, (g + b) >> 1, b, 255); Set(e1, (v0 + v4) >> 1, (v2 + v4) >> 1, v4, 255);
                    }
                    return true;
                case 10: Set(e0, (v0 * v3) >> 8, (v1 * v3) >> 8, (v2 * v3) >> 8, v4); Set(e1, v0, v1, v2, v5); return true;
                case 12:
                    if (v1 + v3 + v5 >= v0 + v2 + v4) { Set(e0, v0, v2, v4, v6); Set(e1, v1, v3, v5, v7); }
                    else { Set(e0, (v1 + v5) >> 1, (v3 + v5) >> 1, v5, v7); Set(e1, (v0 + v4) >> 1, (v2 + v4) >> 1, v4, v6); }
                    return true;
                case 13:
                    BitTransferSigned(ref v1, ref v0); BitTransferSigned(ref v3, ref v2);
                    BitTransferSigned(ref v5, ref v4); BitTransferSigned(ref v7, ref v6);
                    if (v1 + v3 + v5 >= 0) { Set(e0, v0, v2, v4, v6); Set(e1, v0 + v1, v2 + v3, v4 + v5, v6 + v7); }
                    else
                    {
                        int r = v0 + v1, g = v2 + v3, b = v4 + v5;
                        Set(e0, (r + b) >> 1, (g + b) >> 1, b, v6 + v7); Set(e1, (v0 + v4) >> 1, (v2 + v4) >> 1, v4, v6);
                    }
                    return true;
                default: return false;                       // HDR modes 2, 3, 7, 11, 14, 15
            }
        }

        static void Fill(byte[] dst, int stride, int bx, int by, int bw, int bh, int w, int h, byte r, byte g, byte b, byte a)
        {
            for (int y = 0; y < bh; y++)
            {
                int py = by + y;
                if (py >= h) break;
                for (int x = 0; x < bw; x++)
                {
                    int px = bx + x;
                    if (px >= w) break;
                    int i = py * stride + px * 4;
                    dst[i] = r; dst[i + 1] = g; dst[i + 2] = b; dst[i + 3] = a;
                }
            }
        }

        sealed class Scratch
        {
            public readonly int[] Values = new int[64], Weights = new int[128], Grid = new int[128], Plane0 = new int[144], Plane1 = new int[144];
            public readonly int[] E0 = new int[4], E1 = new int[4];
            public readonly int[][] P0 = { new int[4], new int[4], new int[4], new int[4] }, P1 = { new int[4], new int[4], new int[4], new int[4] };
            public readonly int[] Cem = new int[4];
        }

        static void DecodeBlock(byte[] src, int off, byte[] dst, int stride, int bx, int by, int bw, int bh, int w, int h, Scratch s)
        {
            ulong lo = BitConverter.ToUInt64(src, off), hi = BitConverter.ToUInt64(src, off + 8);
            if (!BitConverter.IsLittleEndian) throw new ConvertException("big-endian CPU");
            // void extent (constant colour)
            if ((lo & 0x1FF) == 0x1FC)
            {
                if ((lo & 0x200) != 0) { Fill(dst, stride, bx, by, bw, bh, w, h, 255, 0, 255, 255); return; }   // HDR
                // (16-bit UNORM channels, to 8 bits the way every other texel is: (v * 255 + 32768) >> 16)
                Fill(dst, stride, bx, by, bw, bh, w, h, Unorm8(src, off + 8), Unorm8(src, off + 10), Unorm8(src, off + 12), Unorm8(src, off + 14));
                return;
            }
            var cem = s.Cem;
            if (!ReadLayout(lo, hi, bw, bh, cem, out Layout layout)) { Fill(dst, stride, bx, by, bw, bh, w, h, 255, 0, 255, 255); return; }
            int nValues = layout.EndpointCount, cq = layout.EndpointRange, wq = layout.WeightRange, partitions = layout.Partitions;
            int nWeights = layout.GridWidth * layout.GridHeight * (layout.Dual ? 2 : 1);

            DecodeIse(lo, hi, layout.EndpointStart, nValues, cq, s.Values);
            for (int i = 0; i < nValues; i++) s.Values[i] = ColorUnquant[cq][s.Values[i]];

            // weights: the ISE stream runs from bit 127 downwards
            ulong rlo = Reverse64(hi), rhi = Reverse64(lo);
            DecodeIse(rlo, rhi, 0, nWeights, wq, s.Weights);
            for (int i = 0; i < nWeights; i++) s.Weights[i] = WeightUnquant[wq][s.Weights[i]];

            int vo = 0;
            for (int p = 0; p < partitions; p++)
            {
                if (!Endpoints(cem[p], s.Values, vo, s.P0[p], s.P1[p])) { Fill(dst, stride, bx, by, bw, bh, w, h, 255, 0, 255, 255); return; }
                vo += ((cem[p] >> 2) + 1) * 2;
            }

            Infill(s.Weights, layout.Dual, layout.GridWidth, layout.GridHeight, bw, bh, s.Plane0, s.Plane1);
            bool small = bw * bh < 31;
            for (int y = 0; y < bh; y++)
            {
                int py = by + y;
                if (py >= h) break;
                for (int x = 0; x < bw; x++)
                {
                    int px = bx + x;
                    if (px >= w) break;
                    int part = partitions == 1 ? 0 : SelectPartition(layout.Seed, x, y, partitions, small);
                    var e0 = s.P0[part]; var e1 = s.P1[part];
                    int t = y * bw + x, w0 = s.Plane0[t], w1 = layout.Dual ? s.Plane1[t] : 0;
                    int di = py * stride + px * 4;
                    for (int c = 0; c < 4; c++)
                    {
                        int wt = c == layout.PlaneComponent ? w1 : w0;
                        int c0 = e0[c] * 257, c1 = e1[c] * 257;
                        int v = (c0 * (64 - wt) + c1 * wt + 32) >> 6;
                        dst[di + c] = (byte)((v * 255 + 32768) >> 16);
                    }
                }
            }
        }

        static byte Unorm8(byte[] b, int at) => (byte)(((b[at] | b[at + 1] << 8) * 255 + 32768) >> 16);

        static ulong Reverse64(ulong v)
        {
            v = ((v >> 1) & 0x5555555555555555UL) | ((v & 0x5555555555555555UL) << 1);
            v = ((v >> 2) & 0x3333333333333333UL) | ((v & 0x3333333333333333UL) << 2);
            v = ((v >> 4) & 0x0F0F0F0F0F0F0F0FUL) | ((v & 0x0F0F0F0F0F0F0F0FUL) << 4);
            v = ((v >> 8) & 0x00FF00FF00FF00FFUL) | ((v & 0x00FF00FF00FF00FFUL) << 8);
            v = ((v >> 16) & 0x0000FFFF0000FFFFUL) | ((v & 0x0000FFFF0000FFFFUL) << 16);
            return (v >> 32) | (v << 32);
        }

        /// <summary>Weight grid (xw by yw, interleaved planes when dual) -> per-texel weights (bilinear infill).</summary>
        static void Infill(int[] weights, bool dual, int xw, int yw, int bw, int bh, int[] plane0, int[] plane1)
        {
            int ds = (1024 + bw / 2) / (bw - 1), dt = (1024 + bh / 2) / (bh - 1);
            int stride = dual ? 2 : 1;
            for (int t = 0; t < bh; t++)
                for (int s = 0; s < bw; s++)
                {
                    int gs = (ds * s * (xw - 1) + 32) >> 6, gt = (dt * t * (yw - 1) + 32) >> 6;
                    int js = gs >> 4, fs = gs & 0xF, jt = gt >> 4, ft = gt & 0xF;
                    int w11 = (fs * ft + 8) >> 4, w10 = ft - w11, w01 = fs - w11, w00 = 16 - fs - ft + w11;
                    int v0 = js + jt * xw;
                    for (int pl = 0; pl < stride; pl++)
                    {
                        int G(int i) => i < xw * yw ? weights[i * stride + pl] : 0;
                        int p00 = G(v0), p01 = js + 1 < xw ? G(v0 + 1) : 0, p10 = jt + 1 < yw ? G(v0 + xw) : 0;
                        int p11 = js + 1 < xw && jt + 1 < yw ? G(v0 + xw + 1) : 0;
                        int r = (p00 * w00 + p01 * w01 + p10 * w10 + p11 * w11 + 8) >> 4;
                        (pl == 0 ? plane0 : plane1)[t * bw + s] = r;
                    }
                }
        }

        /// <summary>One image (mip level) of w by h texels in bw by bh blocks -> RGBA32, rows top to bottom as stored.</summary>
        public static byte[] Decode(byte[] src, int off, int w, int h, int bw, int bh)
        {
            if (w < 1 || h < 1 || off < 0 || (long)w * h * 4 > int.MaxValue) throw new ConvertException($"ASTC {bw}x{bh} {w}x{h}: bad size");
            int bxCount = (w + bw - 1) / bw, byCount = (h + bh - 1) / bh;
            if (off + (long)bxCount * byCount * 16 > src.Length) throw new ConvertException($"ASTC {bw}x{bh} {w}x{h}: data too short");
            var dst = new byte[w * h * 4];
            var s = new Scratch();
            int stride = w * 4;
            for (int by = 0; by < byCount; by++)
                for (int bx = 0; bx < bxCount; bx++)
                    DecodeBlock(src, off + (by * bxCount + bx) * 16, dst, stride, bx * bw, by * bh, bw, bh, w, h, s);
            return dst;
        }
    }
}
