// Music of the Switch games: Wwise Vorbis, packet by packet. Owned code, written from the Vorbis I specification; nothing of UnityEngine.
//
// The converter decodes the games' short sounds whole (PcConvert.WwiseVorbis, which describes the packing); music needs to begin anywhere, keep little in memory and cost little time, so
// the packet decoder is a new one: codewords by table, no memory taken while it plays. The codebook library and the transform are the converter's.
using System;
using System.Collections.Generic;
using System.IO;

namespace PcMusic
{
    internal sealed class VorbisSound : SoundDecoder
    {
        const int LargestPacket = 65535;

        /// <summary>The start of a sound's data: a seek table (not used), the setup packet, then the packets, each behind its size. All packets are gone through once for the index.</summary>
        internal static void Read(Stream s, SoundInfo i, byte[] fmt)
        {
            long samples = BitConverter.ToUInt32(fmt, 0x18), seek = BitConverter.ToUInt32(fmt, 0x28), audio = BitConverter.ToUInt32(fmt, 0x2c);
            i.Codec = SoundCodec.Vorbis;
            i.Small = fmt[0x40]; i.Large = fmt[0x41];
            if (BitConverter.ToUInt16(fmt, 0x10) != 0x30 || i.Small < 6 || i.Large > 13 || i.Large < i.Small || seek + 2 > audio || audio > i.Size)
                throw new InvalidDataException("A sound is packed in an unknown way.");
            var all = new byte[2];
            s.Position = i.At + seek;
            s.ReadExactly(all);
            int size = BitConverter.ToUInt16(all, 0);
            if (size == 0 || seek + 2 + size > audio) throw new InvalidDataException("A sound is damaged.");
            i.Setup = new byte[size];
            s.ReadExactly(i.Setup);
            i.At += audio;
            i.Size -= audio;
            var modes = new Tables(i).Modes;
            int modeBits = ModeBits(modes.Length);

            var index = new List<(long, long)>();
            var bytes = new SoundBytes(s, i.At, i.Size);
            long p = 0, frames = 0;
            int before = 0;
            for (long k = 0; ; k++)
            {
                if (bytes.Read(p, all, 2) < 2) break;
                int n = all[0] | all[1] << 8;
                if (n == 0 || n > i.Size - p - 2) break;
                bytes.Read(p + 2, all, 1);
                int mode = all[0] & (1 << modeBits) - 1;
                if (mode >= modes.Length) throw new InvalidDataException("A sound is damaged.");
                int block = 1 << (modes[mode].large ? i.Large : i.Small);
                if (before > 0) frames += before / 4 + block / 4;
                if (k % SoundInfo.IndexStep == 0) index.Add((p, frames));
                before = block;
                p += 2 + n;
            }
            i.Size = p;
            i.Index = index.ToArray();
            i.Frames = Math.Min(samples, frames);
        }

        // (at least one bit: a sound with one kind of block has it too)
        static int ModeBits(int modes) => Math.Max(1, Log(modes - 1));

        static int Log(int v) { int n = 0; while (v > 0) { n++; v >>= 1; } return n; }

        /// <summary>Least significant bit first. Past the end: zeros, and Ended.</summary>
        sealed class Bits
        {
            internal byte[] Data;                           // 8 bytes longer than what is in it
            internal int At, End;                           // in bits
            internal bool Ended => At > End;
            internal void Set(byte[] data, int from, int size) { Data = data; At = 8 * from; End = 8 * (from + size); }
            /// <summary>The next 24 bits at least.</summary>
            internal uint Peek() => At < End ? BitConverter.ToUInt32(Data, At >> 3) >> (At & 7) : 0;
            internal int Bit() { int v = (int)(Peek() & 1); At++; return v; }
            internal int Read(int n)
            {
                if (n > 24) { int low = Read(16); return low | Read(n - 16) << 16; }
                int v = (int)(Peek() & (1u << n) - 1);
                At += n;
                return v;
            }
        }

        static byte[] Padded(byte[] from, int at, int size) { var b = new byte[size + 8]; Buffer.BlockCopy(from, at, b, 0, size); return b; }
        static InvalidDataException Bad() => new InvalidDataException("The music file is damaged (Vorbis).");

        // ------------------------------------------------ the setup

        sealed class Codebook
        {
            const int Quick = 9;
            internal readonly int Dimensions;
            internal readonly float[] Vectors;
            readonly int[] quick = new int[1 << Quick];     // entry << 5 | length; a longer word: ~node; 0 none
            readonly int[] tree;                            // pairs of children: >0 a node, <0 ~entry, 0 none

            internal Codebook(Bits b)
            {
                Dimensions = b.Read(4);
                int entries = b.Read(14);
                if (Dimensions == 0 || entries == 0) throw Bad();
                var lengths = new byte[entries];
                if (b.Bit() == 1)
                    for (int i = 0, length = b.Read(5) + 1; i < entries; length++)
                    {
                        int run = b.Read(Log(entries - i));
                        if (run > entries - i || length > 32 || b.Ended) throw Bad();
                        while (run-- > 0) lengths[i++] = (byte)length;
                    }
                else
                {
                    int size = b.Read(3);
                    bool sparse = b.Bit() == 1;
                    if (size is 0 or > 5) throw Bad();
                    for (int i = 0; i < entries; i++) if (!sparse || b.Bit() == 1) lengths[i] = (byte)(b.Read(size) + 1);
                }
                if (b.Bit() == 1)
                {
                    float min = Float(b.Read(32)), step = Float(b.Read(32));
                    int size = b.Read(4) + 1;
                    bool sum = b.Bit() == 1;
                    int values = 1;
                    while (Power(values + 1, Dimensions) <= entries) values++;
                    var table = new float[values];
                    for (int i = 0; i < values; i++) table[i] = b.Read(size) * step + min;
                    Vectors = new float[entries * Dimensions];
                    for (int e = 0; e < entries; e++)
                    {
                        float last = 0;
                        for (int d = 0, rest = e; d < Dimensions; d++, rest /= values)
                        {
                            float v = table[rest % values] + last;
                            if (sum) last = v;
                            Vectors[e * Dimensions + d] = v;
                        }
                    }
                }
                if (b.Ended) throw Bad();

                // Each entry in turn gets the lowest codeword of its length that is still free: it goes down the tree, always to the first side with room.
                var nodes = new List<int> { 0, 0 };
                int used = 0, only = 0;
                for (int e = 0; e < entries; e++)
                {
                    if (lengths[e] == 0) continue;
                    used++; only = e;
                    if (!Place(nodes, 0, lengths[e], e)) throw Bad();
                }
                if (used == 1) nodes = new List<int> { ~only, ~only };                      // (one entry: any bit is it)
                tree = nodes.ToArray();
                Fill(0, 0, 0);
            }

            static bool Place(List<int> nodes, int node, int length, int entry)
            {
                for (int side = 0; side < 2; side++)
                {
                    int child = nodes[node + side];
                    if (child < 0) continue;
                    if (length == 1)
                    {
                        if (child != 0) continue;
                        nodes[node + side] = ~entry;
                        return true;
                    }
                    if (child == 0)
                    {
                        nodes[node + side] = child = nodes.Count;
                        nodes.Add(0); nodes.Add(0);
                    }
                    if (Room(nodes, child, length - 1) && Place(nodes, child, length - 1, entry)) return true;
                }
                return false;
            }

            // A subtree has room for a word when some way down it is free at that depth. The full ones are few and shallow: words come in the order of the entries.
            static bool Room(List<int> nodes, int node, int length)
            {
                for (int side = 0; side < 2; side++)
                {
                    int child = nodes[node + side];
                    if (child == 0 || child > 0 && length > 1 && Room(nodes, child, length - 1)) return true;
                }
                return false;
            }

            void Fill(int node, int word, int length)
            {
                for (int side = 0; side < 2; side++)
                {
                    int child = tree[node + side], w = word | side << length, n = length + 1;
                    if (child < 0) { for (int i = w; i < 1 << Quick; i += 1 << n) quick[i] = ~child << 5 | n; }
                    else if (child > 0) { if (n == Quick) quick[w] = ~child; else Fill(child, w, n); }
                }
            }

            static long Power(int v, int n) { long r = 1; while (n-- > 0 && r <= 1 << 20) r *= v; return r; }

            static float Float(int packed)
            {
                double v = (packed & 0x1fffff) * Math.Pow(2, (packed >> 21 & 0x3ff) - 788);
                return (float)(packed < 0 ? -v : v);
            }

            /// <summary>The next entry, or -1 at the end of the packet.</summary>
            internal int Next(Bits b)
            {
                uint word = b.Peek();
                int q = quick[word & (1 << Quick) - 1];
                if (q > 0) { b.At += q & 31; return b.At > b.End ? -1 : q >> 5; }
                if (q == 0) { if (b.At + Quick > b.End) { b.At = b.End + 1; return -1; } throw Bad(); }
                b.At += Quick;
                for (int node = ~q; ;)
                {
                    int child = tree[node + b.Bit()];
                    if (b.At > b.End) return -1;
                    if (child < 0) return ~child;
                    if (child == 0) throw Bad();
                    node = child;
                }
            }
        }

        sealed class Floor
        {
            internal int[] Classes, ClassSize, ClassBits, ClassBook, Places, Sorted, Low, High;
            internal int[][] Books;
            internal int Factor, Range;
        }

        sealed class Residue
        {
            internal int Type, Begin, End, Size, Classes, ClassBook;
            internal int[][] Books;                         // [class][pass], -1 none
        }

        sealed class Mapping
        {
            internal (int magnitude, int angle)[] Couples = Array.Empty<(int, int)>();
            internal int[] Of, Floors, Residues;
        }

        sealed class Tables
        {
            internal readonly Codebook[] Books;
            internal readonly Floor[] Floors;
            internal readonly Residue[] Residues;
            internal readonly Mapping[] Mappings;
            internal readonly (bool large, int mapping)[] Modes;

            internal Tables(SoundInfo info)
            {
                var b = new Bits();
                b.Set(Padded(info.Setup, 0, info.Setup.Length), 0, info.Setup.Length);
                int channels = info.Channels;
                Books = new Codebook[b.Read(8) + 1];
                var lib = new Bits();
                for (int i = 0; i < Books.Length; i++)
                {
                    var (library, at, size) = PcConvert.WwiseCodebooks.Get(b.Read(10));
                    lib.Set(Padded(library, at, size), 0, size);
                    Books[i] = new Codebook(lib);
                }
                Floors = new Floor[b.Read(6) + 1];
                for (int i = 0; i < Floors.Length; i++) Floors[i] = ReadFloor(b);
                Residues = new Residue[b.Read(6) + 1];
                for (int i = 0; i < Residues.Length; i++) Residues[i] = ReadResidue(b);
                Mappings = new Mapping[b.Read(6) + 1];
                for (int i = 0; i < Mappings.Length; i++)
                {
                    var m = Mappings[i] = new Mapping();
                    int parts = b.Bit() == 1 ? b.Read(4) + 1 : 1;
                    if (b.Bit() == 1)
                    {
                        m.Couples = new (int, int)[b.Read(8) + 1];
                        int bits = Log(channels - 1);
                        for (int j = 0; j < m.Couples.Length; j++)
                        {
                            var (x, y) = m.Couples[j] = (b.Read(bits), b.Read(bits));
                            if (x == y || x >= channels || y >= channels) throw Bad();
                        }
                    }
                    if (b.Read(2) != 0) throw Bad();
                    m.Of = new int[channels];
                    if (parts > 1) for (int c = 0; c < channels; c++) if ((m.Of[c] = b.Read(4)) >= parts) throw Bad();
                    m.Floors = new int[parts]; m.Residues = new int[parts];
                    for (int j = 0; j < parts; j++)
                    {
                        b.Read(8);
                        if ((m.Floors[j] = b.Read(8)) >= Floors.Length | (m.Residues[j] = b.Read(8)) >= Residues.Length) throw Bad();
                    }
                }
                Modes = new (bool, int)[b.Read(6) + 1];
                for (int i = 0; i < Modes.Length; i++)
                {
                    Modes[i] = (b.Bit() == 1, b.Read(8));
                    if (Modes[i].mapping >= Mappings.Length) throw Bad();
                }
                if (b.Ended) throw Bad();
            }

            Floor ReadFloor(Bits b)
            {
                var f = new Floor { Classes = new int[b.Read(5)] };
                int count = 0;
                for (int i = 0; i < f.Classes.Length; i++) count = Math.Max(count, (f.Classes[i] = b.Read(4)) + 1);
                f.ClassSize = new int[count]; f.ClassBits = new int[count]; f.ClassBook = new int[count]; f.Books = new int[count][];
                for (int i = 0; i < count; i++)
                {
                    f.ClassSize[i] = b.Read(3) + 1;
                    f.ClassBits[i] = b.Read(2);
                    if (f.ClassBits[i] > 0 && (f.ClassBook[i] = b.Read(8)) >= Books.Length) throw Bad();
                    f.Books[i] = new int[1 << f.ClassBits[i]];
                    for (int j = 0; j < f.Books[i].Length; j++) if ((f.Books[i][j] = b.Read(8) - 1) >= Books.Length) throw Bad();
                }
                f.Factor = b.Read(2) + 1;
                f.Range = f.Factor switch { 1 => 256, 2 => 128, 3 => 86, _ => 64 };
                int bits = b.Read(4);
                var x = new List<int> { 0, 1 << bits };
                foreach (int c in f.Classes) for (int j = 0; j < f.ClassSize[c]; j++) x.Add(b.Read(bits));
                int n = x.Count;
                f.Places = x.ToArray();
                f.Sorted = new int[n]; f.Low = new int[n]; f.High = new int[n];
                for (int i = 0; i < n; i++) f.Sorted[i] = i;
                Array.Sort(f.Sorted, (i, j) => x[i].CompareTo(x[j]));
                for (int i = 1; i < n; i++) if (x[f.Sorted[i]] == x[f.Sorted[i - 1]]) throw Bad();
                for (int i = 2; i < n; i++)
                {
                    f.High[i] = 1;
                    for (int j = 0; j < i; j++)
                    {
                        if (x[j] < x[i] && x[j] > x[f.Low[i]]) f.Low[i] = j;
                        if (x[j] > x[i] && x[j] < x[f.High[i]]) f.High[i] = j;
                    }
                }
                return f;
            }

            Residue ReadResidue(Bits b)
            {
                var r = new Residue { Type = b.Read(2), Begin = b.Read(24), End = b.Read(24), Size = b.Read(24) + 1, Classes = b.Read(6) + 1, ClassBook = b.Read(8) };
                if (r.Type > 2 || r.ClassBook >= Books.Length) throw Bad();
                var passes = new int[r.Classes];
                for (int i = 0; i < r.Classes; i++) { passes[i] = b.Read(3); if (b.Bit() == 1) passes[i] |= b.Read(5) << 3; }
                r.Books = new int[r.Classes][];
                for (int i = 0; i < r.Classes; i++)
                {
                    r.Books[i] = new int[8];
                    for (int j = 0; j < 8; j++)
                    {
                        r.Books[i][j] = (passes[i] >> j & 1) != 0 ? b.Read(8) : -1;
                        if (r.Books[i][j] >= Books.Length || r.Books[i][j] >= 0 && Books[r.Books[i][j]].Vectors == null) throw Bad();
                    }
                }
                return r;
            }
        }

        // ------------------------------------------------ playing

        // -139.45 dB to 0 dB in steps of 35/64 dB
        static readonly float[] Amplitude = MakeAmplitude();
        static float[] MakeAmplitude() { var t = new float[256]; for (int i = 0; i < 256; i++) t[i] = (float)Math.Pow(10, (i - 255) * 0.546875 / 20); return t; }

        readonly SoundInfo info;
        readonly SoundBytes bytes;
        readonly Tables tables;
        readonly int channels, modeBits;
        readonly int[] sizes;
        readonly PcConvert.WwiseVorbis.Transform[] transforms = new PcConvert.WwiseVorbis.Transform[2];
        readonly float[][] slopes = new float[2][];         // the rising half of each size's window
        readonly float[][] spectra, made, tails;
        readonly int[][] points;
        readonly bool[] sounds, wanted;
        readonly bool[] used;
        readonly int[] level;
        readonly int[][] kinds;
        readonly byte[] raw = new byte[LargestPacket + 8], two = new byte[3];
        readonly Bits bits = new Bits();
        long at;
        int before;                                         // the size of the block before, 0 at a start
        bool beforeLarge;

        internal VorbisSound(SoundInfo info, SoundBytes bytes)
        {
            this.info = info; this.bytes = bytes;
            tables = new Tables(info);
            channels = info.Channels;
            modeBits = ModeBits(tables.Modes.Length);
            sizes = new[] { 1 << info.Small, 1 << info.Large };
            for (int s = 0; s < 2; s++)
            {
                transforms[s] = new PcConvert.WwiseVorbis.Transform(sizes[s]);
                slopes[s] = new float[sizes[s] / 2];
                for (int i = 0; i < slopes[s].Length; i++)
                {
                    double v = Math.Sin((i + 0.5) / sizes[s] * Math.PI);
                    slopes[s][i] = (float)Math.Sin(Math.PI / 2 * v * v);
                }
            }
            int most = 2, parts = 1;
            foreach (var f in tables.Floors) most = Math.Max(most, f.Places.Length);
            foreach (var r in tables.Residues) parts = Math.Max(parts, (sizes[1] / 2 * channels) / r.Size + tables.Books[r.ClassBook].Dimensions + 1);
            spectra = new float[channels][]; made = new float[channels][]; tails = new float[channels][]; points = new int[channels][]; kinds = new int[channels][];
            for (int c = 0; c < channels; c++)
            {
                spectra[c] = new float[sizes[1] / 2]; made[c] = new float[sizes[1]]; tails[c] = new float[sizes[1] / 2]; points[c] = new int[most]; kinds[c] = new int[parts];
            }
            sounds = new bool[channels]; wanted = new bool[channels]; used = new bool[most]; level = new int[most];
        }

        internal override int Largest => sizes[1] / 2;

        internal override long Seek(long frame)
        {
            int a = 0, b = info.Index.Length - 1;
            while (a < b) { int m = (a + b + 1) / 2; if (info.Index[m].frame <= frame) a = m; else b = m - 1; }
            at = info.Index[a].at;
            before = 0;
            return info.Index[a].frame;
        }

        internal override int Next(float[] block)
        {
            if (bytes.Read(at, two, 2) < 2) return -1;
            int size = two[0] | two[1] << 8;
            if (size == 0) return -1;
            if (bytes.Read(at + 2, raw, size) < size) throw Bad();
            Array.Clear(raw, size, 8);
            at += 2 + size;
            bool nextLarge = bytes.Read(at, two, 3) == 3 && (two[0] | two[1]) != 0 && Mode(two[2] & (1 << modeBits) - 1).large;
            bits.Set(raw, 0, size);
            var mode = Mode(bits.Read(modeBits));
            int s = mode.large ? 1 : 0, whole = sizes[s], half = whole / 2;
            var map = tables.Mappings[mode.mapping];
            for (int c = 0; c < channels; c++)
            {
                wanted[c] = sounds[c] = ReadFloor(tables.Floors[map.Floors[map.Of[c]]], points[c]);
                Array.Clear(spectra[c], 0, half);
            }
            foreach (var (m, a) in map.Couples) if (wanted[m] || wanted[a]) wanted[m] = wanted[a] = true;
            for (int part = 0; part < map.Residues.Length; part++) ReadResidue(tables.Residues[map.Residues[part]], map.Of, part, half);
            for (int i = map.Couples.Length - 1; i >= 0; i--)
            {
                float[] magnitude = spectra[map.Couples[i].magnitude], angle = spectra[map.Couples[i].angle];
                for (int k = 0; k < half; k++)
                {
                    float m = magnitude[k], a = angle[k];
                    if (m > 0) { if (a > 0) angle[k] = m - a; else { angle[k] = m; magnitude[k] = m + a; } }
                    else if (a > 0) angle[k] = m + a; else { angle[k] = m; magnitude[k] = m - a; }
                }
            }
            int count = before == 0 ? 0 : before / 4 + whole / 4;
            float[] left = slopes[mode.large && beforeLarge ? 1 : 0], right = slopes[mode.large && nextLarge ? 1 : 0];
            for (int c = 0; c < channels; c++)
            {
                float[] y = made[c], tail = tails[c];
                if (sounds[c])
                {
                    Curve(tables.Floors[map.Floors[map.Of[c]]], points[c], spectra[c], half);
                    transforms[s].Inverse(spectra[c], y);
                    int start = whole / 4 - left.Length / 2;
                    Array.Clear(y, 0, start);
                    for (int i = 0; i < left.Length; i++) y[start + i] *= left[i];
                    start = whole * 3 / 4 - right.Length / 2;
                    for (int i = 0; i < right.Length; i++) y[start + i] *= right[right.Length - 1 - i];
                    Array.Clear(y, start + right.Length, whole - start - right.Length);
                }
                else Array.Clear(y, 0, whole);
                int shift = before / 4 - whole / 4, old = before / 2;
                for (int i = 0, o = c; i < count; i++, o += channels)
                {
                    float v = i < old ? tail[i] : 0;
                    int k = i - shift;
                    if (k >= 0 && k < half) v += y[k];
                    block[o] = v;
                }
                Array.Copy(y, half, tail, 0, half);
            }
            before = whole;
            beforeLarge = mode.large;
            return count;
        }

        (bool large, int mapping) Mode(int i) => i < tables.Modes.Length ? tables.Modes[i] : throw Bad();

        // The curve's points; false: this channel is silent in the block.
        bool ReadFloor(Floor f, int[] y)
        {
            var b = bits;
            if (b.Bit() == 0 || b.Ended) return false;
            int n = Log(f.Range - 1), at = 2;
            y[0] = b.Read(n); y[1] = b.Read(n);
            foreach (int c in f.Classes)
            {
                int value = 0, cb = f.ClassBits[c];
                if (cb > 0 && (value = tables.Books[f.ClassBook[c]].Next(b)) < 0) return false;
                for (int j = f.ClassSize[c]; j > 0; j--, value >>= cb)
                {
                    int book = f.Books[c][value & (1 << cb) - 1], v = 0;
                    if (book >= 0 && (v = tables.Books[book].Next(b)) < 0) return false;
                    y[at++] = v;
                }
            }
            return !b.Ended;
        }

        static int Point(int x0, int y0, int x1, int y1, int x)
        {
            int dy = y1 - y0, off = Math.Abs(dy) * (x - x0) / (x1 - x0);
            return dy < 0 ? y0 - off : y0 + off;
        }

        // Multiplies the spectrum by the curve.
        void Curve(Floor f, int[] y, float[] spectrum, int n)
        {
            var x = f.Places;
            Array.Clear(used, 0, x.Length);
            used[0] = used[1] = true; level[0] = y[0]; level[1] = y[1];
            for (int i = 2; i < x.Length; i++)
            {
                int l = f.Low[i], h = f.High[i], predicted = Point(x[l], level[l], x[h], level[h], x[i]);
                int above = f.Range - predicted, room = 2 * Math.Min(above, predicted), v = y[i];
                if (v == 0) { level[i] = predicted; continue; }
                used[l] = used[h] = used[i] = true;
                level[i] = v >= room ? above > predicted ? v : f.Range - 1 - v : (v & 1) != 0 ? predicted - (v + 1) / 2 : predicted + v / 2;
            }
            int lx = 0, ly = level[f.Sorted[0]] * f.Factor;
            for (int i = 1; i < x.Length; i++)
            {
                int k = f.Sorted[i];
                if (!used[k]) continue;
                int hx = x[k], hy = level[k] * f.Factor;
                int dy = hy - ly, width = hx - lx, step = dy / width, sign = dy < 0 ? step - 1 : step + 1, part = Math.Abs(dy) - Math.Abs(step * width);
                for (int px = lx, py = ly, error = 0, to = Math.Min(hx, n); px < to; px++)
                {
                    spectrum[px] *= Amplitude[py & 255];
                    error += part;
                    if (error >= width) { error -= width; py += sign; } else py += step;
                }
                lx = hx; ly = hy;
            }
            for (int px = lx; px < n; px++) spectrum[px] *= Amplitude[ly & 255];
        }

        // Adds to the spectra of a part's channels. Stops where the packet ends.
        void ReadResidue(Residue r, int[] of, int part, int n)
        {
            bool any = false;
            int first = -1, streams = 0;
            for (int c = 0; c < channels; c++) if (of[c] == part) { any |= wanted[c]; if (first < 0) first = c; streams++; }
            if (!any) return;
            var b = bits;
            bool joint = r.Type == 2;                       // the channels interleaved as one, also the silent ones
            int length = joint ? n * streams : n, from = Math.Min(r.Begin, length), parts = (Math.Min(r.End, length) - from) / r.Size;
            if (parts <= 0) return;
            var word = tables.Books[r.ClassBook];
            int per = word.Dimensions;
            for (int pass = 0; pass < 8; pass++)
                for (int p = 0; p < parts;)
                {
                    if (pass == 0)
                        for (int c = first; c < channels; c++)
                        {
                            if (of[c] != part || !joint && !wanted[c]) continue;
                            int value = word.Next(b);
                            if (value < 0) return;
                            for (int i = per - 1; i >= 0; i--, value /= r.Classes) kinds[c][p + i] = value % r.Classes;
                            if (joint) break;
                        }
                    for (int i = 0; i < per && p < parts; i++, p++)
                        for (int c = first; c < channels; c++)
                        {
                            if (of[c] != part || !joint && !wanted[c]) continue;
                            int number = r.Books[kinds[c][p]][pass];
                            if (number >= 0 && !(joint ? Joint(tables.Books[number], from + p * r.Size, r.Size, of, part, streams) : Alone(tables.Books[number], spectra[c], from + p * r.Size, r.Size, r.Type))) return;
                            if (joint) break;
                        }
                }
        }

        bool Alone(Codebook book, float[] to, int at, int size, int type)
        {
            int d = book.Dimensions;
            var v = book.Vectors;
            if (type == 0)
            {
                int step = size / d;
                for (int j = 0; j < step; j++)
                {
                    int e = book.Next(bits);
                    if (e < 0) return false;
                    for (int k = 0; k < d; k++) to[at + j + k * step] += v[e * d + k];
                }
                return true;
            }
            for (int end = at + size; at < end;)
            {
                int e = book.Next(bits);
                if (e < 0) return false;
                for (int k = e * d, stop = k + d; k < stop && at < end; k++) to[at++] += v[k];
            }
            return true;
        }

        bool Joint(Codebook book, int at, int size, int[] of, int part, int streams)
        {
            int d = book.Dimensions;
            var v = book.Vectors;
            if (streams == channels && channels == 2)
            {
                float[] a = spectra[0], b = spectra[1];
                for (int end = at + size; at < end;)
                {
                    int e = book.Next(bits);
                    if (e < 0) return false;
                    for (int k = e * d, stop = k + d; k < stop && at < end; k++, at++) if ((at & 1) == 0) a[at >> 1] += v[k]; else b[at >> 1] += v[k];
                }
                return true;
            }
            for (int end = at + size; at < end;)
            {
                int e = book.Next(bits);
                if (e < 0) return false;
                for (int k = e * d, stop = k + d; k < stop && at < end; k++, at++)
                {
                    int c = 0;
                    for (int skip = at % streams; ; c++) if (of[c] == part && skip-- == 0) break;
                    spectra[c][at / streams] += v[k];
                }
            }
            return true;
        }
    }
}
