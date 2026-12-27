// Music of the Switch games: Opus as Let's Go and Legends: Arceus have it. Owned code, written from RFC 6716; nothing of UnityEngine.
//
// Every music packet of both games is the same kind: CELT only, all of the sound's width, one frame of 20 ms (first byte 0xF8 mono, 0xFC stereo). So only the CELT layer is here, and
// only for that frame size; any other packet is an error. The small tables are the format's constants (RFC 6716, section 4.3); what can be worked out is worked out.
//
// A frame: energies of 21 bands (coarse, fine), how many bits each band has, then each band's shape as a number of unit pulses, all in one range-coded number; the spectrum goes through
// one long or eight short transforms, a pitch filter and a one-pole filter.
using System;
using System.IO;

namespace PcMusic
{
    internal sealed class CeltSound : SoundDecoder
    {
        /// <summary>A frame builds on the ones before it; after so many frames nothing is left of what came earlier.</summary>
        internal const int Before = 16;
        const int Head = 8;                                 // of a packet: its size (big end first), the coder's last range

        internal static void Read(Stream s, SoundInfo i, byte[] fmt)
        {
            int frame = BitConverter.ToUInt16(fmt, 0x12);
            long samples = BitConverter.ToUInt32(fmt, 0x18), skip = BitConverter.ToUInt32(fmt, 0x1c), table = BitConverter.ToUInt32(fmt, 0x24);
            i.Codec = SoundCodec.Celt;
            if (frame != Size || i.Rate != 48000 || skip != 0) throw new InvalidDataException("A sound is packed in an unknown way.");
            if (table + Head + 1 > i.Size) throw new InvalidDataException("A sound is damaged.");
            i.At += table;
            i.Size -= table;
            var head = new byte[Head + 1];
            s.Position = i.At;
            s.ReadExactly(head);
            long size = (long)head[0] << 24 | (uint)(head[1] << 16 | head[2] << 8 | head[3]);
            if (size < 2 || size > 1276 || head[Head] != (i.Channels == 2 ? 0xfc : 0xf8)) throw new InvalidDataException("A sound is packed in an unknown way.");
            i.Block = Head + (int)size;
            i.Size -= i.Size % i.Block;
            i.First = -Overlap;                             // (the transform is one slope late)
            i.Frames = Math.Min(samples + Overlap, i.Size / i.Block * Size);
        }

        // ------------------------------------------------ the format's constants

        const int Size = SoundInfo.CeltFrames, Bands = 21, Overlap = 120, Shorts = 8, Log = 3, History = 1024 + 2;
        const int Eighth = 3;                               // bits are counted in eighths
        static readonly int[] Edge = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 12, 14, 16, 20, 24, 28, 34, 40, 48, 60, 78, 100 };        // of the bands, in steps of 200 Hz
        static readonly byte[][] Shares =
        {
            new byte[21],
            new byte[] { 90, 80, 75, 69, 63, 56, 49, 40, 34, 29, 20, 18, 10, 0, 0, 0, 0, 0, 0, 0, 0 },
            new byte[] { 110, 100, 90, 84, 78, 71, 65, 58, 51, 45, 39, 32, 26, 20, 12, 0, 0, 0, 0, 0, 0 },
            new byte[] { 118, 110, 103, 93, 86, 80, 75, 70, 65, 59, 53, 47, 40, 31, 23, 15, 4, 0, 0, 0, 0 },
            new byte[] { 126, 119, 112, 104, 95, 89, 83, 78, 72, 66, 60, 54, 47, 39, 32, 25, 17, 12, 1, 0, 0 },
            new byte[] { 134, 127, 120, 114, 103, 97, 91, 85, 78, 72, 66, 60, 54, 47, 41, 35, 29, 23, 16, 10, 1 },
            new byte[] { 144, 137, 130, 124, 113, 107, 101, 95, 88, 82, 76, 70, 64, 57, 51, 45, 39, 33, 26, 15, 1 },
            new byte[] { 152, 145, 138, 132, 123, 117, 111, 105, 98, 92, 86, 80, 74, 67, 61, 55, 49, 43, 36, 20, 1 },
            new byte[] { 162, 155, 148, 142, 133, 127, 121, 115, 108, 102, 96, 90, 84, 77, 71, 65, 59, 53, 46, 30, 1 },
            new byte[] { 172, 165, 158, 152, 143, 137, 131, 125, 118, 112, 106, 100, 94, 87, 81, 75, 69, 63, 56, 45, 20 },
            new byte[] { 200, 200, 200, 200, 200, 200, 200, 200, 198, 193, 188, 183, 178, 173, 168, 163, 158, 153, 148, 129, 104 },
        };
        static readonly byte[][] Most =                     // the most a band can use: mono, stereo
        {
            new byte[] { 193, 193, 193, 193, 193, 193, 193, 193, 193, 193, 193, 193, 194, 194, 194, 184, 184, 173, 139, 65, 39 },
            new byte[] { 204, 204, 204, 204, 204, 204, 204, 204, 201, 201, 201, 201, 198, 198, 198, 187, 187, 175, 140, 66, 40 },
        };
        static readonly byte[][] Steps =                    // how likely energy steps are, per band (chance of 0, decay): predicted from the last frame; alone
        {
            new byte[] { 42, 121, 96, 66, 108, 43, 111, 40, 117, 44, 123, 32, 120, 36, 119, 33, 127, 33, 134, 34, 139, 21, 147, 23, 152, 20, 158, 25, 154, 26, 166, 21, 173, 16, 184, 13, 184, 10, 150, 13, 139, 15 },
            new byte[] { 22, 178, 63, 114, 74, 82, 84, 83, 92, 82, 103, 62, 96, 72, 96, 67, 101, 73, 107, 72, 113, 55, 118, 52, 125, 52, 118, 52, 117, 55, 135, 49, 137, 39, 157, 32, 145, 29, 97, 33, 77, 40 },
        };
        static readonly float[] Mean = { 6.4375f, 6.25f, 5.75f, 5.3125f, 5.0625f, 4.8125f, 4.5f, 4.375f, 4.875f, 4.6875f, 4.5625f, 4.4375f, 4.875f, 4.625f, 4.3125f, 4.5f, 4.375f, 4.625f, 4.75f, 4.4375f, 3.75f };
        static readonly byte[] SmallStep = { 2, 1, 0 }, TrimOdds = { 126, 124, 119, 109, 87, 41, 19, 9, 4, 2, 0 }, SpreadOdds = { 25, 23, 2, 0 }, TapOdds = { 2, 1, 0 };
        static readonly int[] Resolution = { 0, -2, 0, -3, 3, 0, 1, -1 };                                                       // [short blocks][choice][changed]
        static readonly byte[] LogEighths = { 0, 8, 13, 16, 19, 21, 23, 24, 26, 27, 28, 29, 30, 31, 32, 32, 33, 34, 34, 35, 36, 36, 37, 37 };
        static readonly int[] PowerEighths = { 16384, 17866, 19483, 21247, 23170, 25267, 27554, 30048 };                        // 2^(i/8)
        static readonly float[][] Taps = { new[] { 0.306640625f, 0.2170410156f, 0.1296386719f }, new[] { 0.4638671875f, 0.2680664062f, 0f }, new[] { 0.7998046875f, 0.1000976562f, 0f } };
        static readonly int[][] Natural = { null, null, new[] { 1, 0 }, null, new[] { 3, 0, 2, 1 }, null, null, null, new[] { 7, 0, 4, 3, 6, 1, 5, 2 }, null, null, null, null, null, null, null, new[] { 15, 0, 8, 7, 12, 3, 11, 4, 14, 1, 9, 6, 13, 2, 10, 5 } };
        const float Pole = 0.8500061035f, Half = 0.70710678118f;

        // Worked out once: the window, each band's width as a logarithm, how many ways there are to put pulses, what a number of pulses costs.
        static readonly float[] Window = new float[Overlap];
        static readonly int[] WidthLog = new int[Bands];
        const int WidestBand = 176, MostPulses = 128;
        static readonly uint[] Ways = new uint[(WidestBand + 1) * (MostPulses + 2)];                                          // [n][k]: with k pulses on n places, the first of them not in front...
        static readonly byte[][] Costs = new byte[(Log + 2) * Bands][];                                                         // [halvings][band]: [0] the number of steps, then eighths of a bit less one

        static CeltSound()
        {
            for (int i = 0; i < Overlap; i++) { double v = Math.Sin(Math.PI / 2 * (i + 0.5) / Overlap); Window[i] = (float)Math.Sin(Math.PI / 2 * v * v); }
            for (int b = 0; b < Bands; b++) WidthLog[b] = Eighths((uint)(Edge[b + 1] - Edge[b]));
            var exact = new double[Ways.Length];
            for (int n = 1; n <= WidestBand; n++)
                for (int k = 1; k <= MostPulses + 1; k++)
                {
                    int at = Way(n, k);
                    exact[at] = n == 1 ? 1 : exact[Way(n - 1, k)] + exact[Way(n, k - 1)] + exact[Way(n - 1, k - 1)];
                    Ways[at] = exact[at] < 4294967296.0 ? (uint)exact[at] : uint.MaxValue;
                }
            for (int l = 0; l < Log + 2; l++)
                for (int b = 0; b < Bands; b++)
                {
                    int n = (Edge[b + 1] - Edge[b] << l) >> 1, steps = 0;
                    var c = new byte[41];
                    if (n > 0)
                        for (int q = 1; q <= 40; q++)
                        {
                            double v = exact[Way(n, Pulses(q))] + exact[Way(n, Pulses(q) + 1)];
                            if (v >= 4294967296.0) break;
                            c[q] = (byte)(Eighths((uint)v) - 1);
                            steps = q;
                        }
                    c[0] = (byte)steps;
                    Costs[l * Bands + b] = c;
                }
        }

        // Eighths of a bit for one of v choices, rounded up. All coders round the same way: 16 digits, up at each of the steps, so now and then it is one more than the exact number.
        static int Eighths(uint v)
        {
            int digits = BitLength(v);
            if ((v & v - 1) == 0) return digits - 1 << 3;
            uint x = digits > 16 ? (v - 1 >> digits - 16) + 1 : v << 16 - digits;               // 1 to 2, 15 digits after the point
            int sum = digits - 1 << 3;
            for (int worth = 8; worth > 0; worth >>= 1)
            {
                if (x >= 1u << 16) { sum += worth; x = x + 1 >> 1; }
                x = x * x + 0x7fff >> 15;
            }
            return sum + (x > 0x8000 ? 1 : 0);
        }

        static int Way(int n, int k) => n * (MostPulses + 2) + k;
        static int Pulses(int step) => step < 8 ? step : 8 + (step & 7) << (step >> 3) - 1;
        static int BitLength(uint v) { int n = 0; while (v != 0) { n++; v >>= 1; } return n; }
        static InvalidDataException Bad() => new InvalidDataException("The music file is damaged (Opus).");

        // ------------------------------------------------ the range coder (4.1)

        byte[] data;
        int from, length, front, back, held, total;
        uint range, value, ext, window;
        int rest;

        void Begin(byte[] bytes, int at, int size)
        {
            data = bytes; from = at; length = size;
            front = back = 0; window = 0; held = 0; total = 9;
            range = 128;
            rest = Front();
            value = range - 1 - (uint)(rest >> 1);
            Fill();
        }

        int Front() => front < length ? data[from + front++] : 0;

        void Fill()
        {
            while (range <= 1u << 23)
            {
                total += 8;
                range <<= 8;
                int s = rest;
                rest = Front();
                s = (s << 8 | rest) >> 1;
                value = (value << 8) + (uint)(255 & ~s) & 0x7fffffff;
            }
        }

        int Tell => total - BitLength(range);

        int TellEighths
        {
            get
            {
                int l = BitLength(range);
                uint r = range >> l - 16;
                for (int i = 0; i < 3; i++) { r = r * r >> 15; uint b = r >> 16; l = l << 1 | (int)b; r >>= (int)b; }
                return (total << 3) - l;
            }
        }

        uint Where(uint of) { ext = range / of; uint s = value / ext; return of - Math.Min(s + 1, of); }

        void Took(uint low, uint high, uint of)
        {
            uint s = ext * (of - high);
            value -= s;
            range = low > 0 ? ext * (high - low) : range - s;
            Fill();
        }

        bool Flag(int log)
        {
            uint s = range >> log;
            bool yes = value < s;
            if (yes) range = s; else { value -= s; range -= s; }
            Fill();
            return yes;
        }

        int Pick(byte[] odds, int log)
        {
            uint r = range >> log, s = range, t;
            int i = -1;
            do { t = s; s = r * odds[++i]; } while (value < s);
            value -= s;
            range = t - s;
            Fill();
            return i;
        }

        uint Raw(int n)
        {
            while (held < n) { window |= (uint)(back < length ? data[from + length - ++back] : 0) << held; held += 8; }
            uint v = window & (1u << n) - 1;
            window >>= n; held -= n; total += n;
            return v;
        }

        uint Number(uint of)
        {
            of--;
            int n = BitLength(of);
            if (n <= 8) { uint s = Where(of + 1); Took(s, s + 1, of + 1); return s; }
            n -= 8;
            uint parts = (of >> n) + 1, high = Where(parts);
            Took(high, high + 1, parts);
            uint low = 0;
            // (up to 24 bits: the window has 32)
            if (n > 16) { low = Raw(16); low |= Raw(n - 16) << 16; } else low = Raw(n);
            return Math.Min(high << n | low, of);
        }

        int Step(uint chance, int decay)
        {
            uint at = Where(32768), low = 0;
            int v = 0;
            if (at >= chance)
            {
                v = 1;
                low = chance;
                chance = (32768 - 32 - chance) * (uint)(16384 - decay) >> 15;
                chance++;
                while (chance > 1 && at >= low + 2 * chance)
                {
                    chance *= 2;
                    low += chance;
                    chance = ((chance - 2) * (uint)decay >> 15) + 1;
                    v++;
                }
                if (chance <= 1) { uint more = at - low >> 1; v += (int)more; low += 2 * more; }
                if (at < low + chance) v = -v; else low += chance;
            }
            Took(low, Math.Min(low + chance, 32768), 32768);
            return v;
        }

        // ------------------------------------------------ a sound

        readonly SoundBytes bytes;
        readonly SoundInfo info;
        readonly int channels;
        readonly byte[] raw;
        long at;
        // what lasts from frame to frame
        readonly float[] energy, last, older;               // [channel * Bands + band], as logarithms
        readonly float[][] wave;                            // history, frame, overlap
        readonly float[] pole;
        uint seed;
        int period, oldPeriod, tap, oldTap;
        float strength, oldStrength;
        // one frame
        readonly float[][] shape, folded;                   // the bands' shapes; the same louder, for bands without bits
        readonly float[] scratch = new float[WidestBand], order = new float[WidestBand], spectrum = new float[Size], time = new float[Size];
        readonly int[] pulses = new int[WidestBand], change = new int[Bands], cap = new int[Bands], boost = new int[Bands], bits = new int[Bands], more = new int[Bands], least = new int[Bands], fine = new int[Bands];
        readonly bool[] later = new bool[Bands];
        readonly int[] filled;
        readonly Cosines whole = new Cosines(Size), part = new Cosines(Size / Shorts);
        int band, spread, remaining, intensity;
        /// <summary>For tests: the coder's range after the last frame, which the packet also says.</summary>
        internal uint LastRange => seed;

        internal CeltSound(SoundInfo info, SoundBytes bytes)
        {
            this.info = info; this.bytes = bytes; channels = info.Channels;
            if (info.Block <= Head + 1 || info.Block > Head + 1276) throw Bad();
            raw = new byte[info.Block];
            energy = new float[2 * Bands]; last = new float[2 * Bands]; older = new float[2 * Bands];
            pole = new float[channels];
            filled = new int[Bands * channels];
            wave = new float[channels][]; shape = new float[channels][]; folded = new float[channels][];
            for (int c = 0; c < channels; c++) { wave[c] = new float[History + Size + Overlap]; shape[c] = new float[Size]; folded[c] = new float[Size]; }
            Reset();
        }

        internal override int Largest => Size;

        internal override long Seek(long frame)
        {
            long n = Math.Max(0, (frame - info.First) / Size - Before);
            at = n * info.Block;
            Reset();
            return info.First + n * Size;
        }

        void Reset()
        {
            Array.Clear(energy, 0, energy.Length);
            for (int i = 0; i < last.Length; i++) last[i] = older[i] = -28;
            for (int c = 0; c < channels; c++) { Array.Clear(wave[c], 0, wave[c].Length); pole[c] = 0; }
            seed = 0;
            period = oldPeriod = tap = oldTap = 0;
            strength = oldStrength = 0;
        }

        internal override int Next(float[] block)
        {
            if (at + raw.Length > info.Size) return -1;
            if (bytes.Read(at, raw, raw.Length) < raw.Length) return -1;
            at += raw.Length;
            if ((raw[0] << 24 | raw[1] << 16 | raw[2] << 8 | raw[3]) != raw.Length - Head || raw[Head] != (channels == 2 ? 0xfc : 0xf8)) throw Bad();
            Frame(block);
            return Size;
        }

        void Frame(float[] block)
        {
            Begin(raw, Head + 1, raw.Length - Head - 1);
            int all = 8 * length;
            bool silent = Tell >= all || Tell == 1 && Flag(15);
            if (silent) total += all - Tell;
            int newPeriod = 0, newTap = 0;
            float newStrength = 0;
            if (Tell + 16 <= all && Flag(1))
            {
                int octave = (int)Number(6);
                newPeriod = (16 << octave) + (int)Raw(4 + octave) - 1;
                newStrength = 0.09375f * (Raw(3) + 1);
                if (Tell + 2 <= all) newTap = Pick(TapOdds, 2);
            }
            bool brief = Tell + 3 <= all && Flag(3), alone = Tell + 3 <= all && Flag(3);
            Coarse(alone, all);
            Resolutions(brief, all);
            spread = Tell + 4 <= all ? Pick(SpreadOdds, 5) : 2;

            for (int b = 0; b < Bands; b++) cap[b] = (Most[channels - 1][b] + 64) * channels * (Edge[b + 1] - Edge[b] << Log) >> 2;
            int room = all << Eighth, log = 6;
            for (int b = 0; b < Bands; b++)
            {
                int width = channels * (Edge[b + 1] - Edge[b]) << Log, one = Math.Min(width << Eighth, Math.Max(6 << Eighth, width)), l = log, sum = 0;
                while (TellEighths + (l << Eighth) < room && sum < cap[b] && Flag(l)) { sum += one; room -= one; l = 1; }
                boost[b] = sum;
                if (sum > 0) log = Math.Max(2, log - 1);
            }
            int trim = TellEighths + (6 << Eighth) <= room ? Pick(TrimOdds, 7) : 5;
            int free = (all << Eighth) - TellEighths - 1, reserved = brief && free >= Log + 2 << Eighth ? 1 << Eighth : 0;
            bool dual = false;
            int coded = Share(free - reserved, trim, ref dual, out int balance);
            for (int b = 0; b < Bands; b++)
                if (fine[b] > 0)
                    for (int c = 0; c < channels; c++) energy[c * Bands + b] += (Raw(fine[b]) + 0.5f) / (1 << fine[b]) - 0.5f;
            Shapes((all << Eighth) - reserved, brief, coded, balance, dual);
            bool fill = reserved > 0 && Raw(1) != 0;
            int left = all - Tell;
            for (int turn = 0; turn < 2; turn++)
                for (int b = 0; b < Bands && left >= channels; b++)
                {
                    if (fine[b] >= 8 || later[b] != (turn == 1)) continue;
                    for (int c = 0; c < channels; c++, left--) energy[c * Bands + b] += (Raw(1) - 0.5f) / (1 << fine[b] + 1);
                }
            if (fill) FillGaps();
            if (silent) for (int i = 0; i < energy.Length; i++) energy[i] = -28;

            for (int c = 0; c < channels; c++)
            {
                float[] w = wave[c], x = shape[c];
                Buffer.BlockCopy(w, Size * 4, w, 0, (History + Overlap) * 4);
                Array.Clear(w, History + Overlap, Size);
                for (int b = 0; b < Bands; b++)
                {
                    float g = silent ? 0 : (float)Math.Pow(2, Math.Min(32, energy[c * Bands + b] + Mean[b]));
                    for (int i = Edge[b] << Log, end = Edge[b + 1] << Log; i < end; i++) x[i] *= g;
                }
                Array.Clear(x, Edge[Bands] << Log, Size - (Edge[Bands] << Log));
                if (brief)
                    for (int s = 0; s < Shorts; s++)
                    {
                        for (int i = 0; i < Size / Shorts; i++) spectrum[i] = x[i * Shorts + s];
                        Add(part, spectrum, w, History + s * (Size / Shorts), Size / Shorts);
                    }
                else Add(whole, x, w, History, Size);
                Comb(w, History, Overlap, oldPeriod, period, oldStrength, strength, oldTap, tap);
                Comb(w, History + Overlap, Size - Overlap, period, newPeriod, strength, newStrength, tap, newTap);
                float p = pole[c];
                for (int i = 0, o = c; i < Size; i++, o += channels) { float v = w[History + i] + p; p = Pole * v; block[o] = v * (1f / 32768); }
                pole[c] = Math.Abs(p) < 1e-15f ? 0 : p;
            }
            period = oldPeriod = newPeriod; strength = oldStrength = newStrength; tap = oldTap = newTap;

            if (channels == 1) Array.Copy(energy, 0, energy, Bands, Bands);
            if (!brief) { Array.Copy(last, older, last.Length); Array.Copy(energy, last, last.Length); }
            else for (int i = 0; i < last.Length; i++) last[i] = Math.Min(last[i], energy[i]);
            seed = range;
        }

        // The transform's result, with the short slopes of the window, over what is there.
        void Add(Cosines of, float[] x, float[] w, int at, int n)
        {
            of.Turn(x, time);
            // the four quarters of the full transform out of the cosine sums: t[n/2..n), then -t[n)..0], then -t[0..n/2)
            int half = n / 2, side = (n - Overlap) / 2;
            for (int i = 0; i < Overlap; i++)
            {
                int k = side + i;
                w[at + i] += Window[i] * (k < half ? time[k + half] : -time[n + half - 1 - k]);
            }
            for (int i = Overlap; i < n; i++) { int k = side + i; w[at + i] = k < half ? time[k + half] : -time[n + half - 1 - k]; }
            for (int i = 0; i < Overlap; i++)
            {
                int k = side + n + i;
                w[at + n + i] = Window[Overlap - 1 - i] * (k < n + half ? -time[n + half - 1 - k] : -time[k - n - half]);
            }
        }

        static void Comb(float[] w, int at, int n, int t0, int t1, float g0, float g1, int tap0, int tap1)
        {
            if (g0 == 0 && g1 == 0) return;
            t0 = Math.Max(t0, 15); t1 = Math.Max(t1, 15);
            float a0 = g0 * Taps[tap0][0], a1 = g0 * Taps[tap0][1], a2 = g0 * Taps[tap0][2], b0 = g1 * Taps[tap1][0], b1 = g1 * Taps[tap1][1], b2 = g1 * Taps[tap1][2];
            int i = at, end = at + n;
            if (g0 != g1 || t0 != t1 || tap0 != tap1)
                for (int k = 0; k < Overlap; k++, i++)
                {
                    float f = Window[k] * Window[k], e = 1 - f;
                    int p = i - t0, q = i - t1;
                    w[i] += e * (a0 * w[p] + a1 * (w[p + 1] + w[p - 1]) + a2 * (w[p + 2] + w[p - 2])) + f * (b0 * w[q] + b1 * (w[q + 1] + w[q - 1]) + b2 * (w[q + 2] + w[q - 2]));
                }
            if (g1 == 0) return;
            for (int q = i - t1; i < end; i++, q++) w[i] += b0 * w[q] + b1 * (w[q + 1] + w[q - 1]) + b2 * (w[q + 2] + w[q - 2]);
        }

        // ------------------------------------------------ energies and bits (4.3.2, 4.3.3)

        void Coarse(bool alone, int all)
        {
            var odds = Steps[alone ? 1 : 0];
            float keep = alone ? 0 : 0.5f, pass = 1 - (alone ? 4915f : 6554f) / 32768;
            float before0 = 0, before1 = 0;
            for (int b = 0; b < Bands; b++)
                for (int c = 0; c < channels; c++)
                {
                    int left = all - Tell, v;
                    if (left >= 15) v = Step((uint)odds[2 * b] << 7, odds[2 * b + 1] << 6);
                    else if (left >= 2) { v = Pick(SmallStep, 2); v = v >> 1 ^ -(v & 1); }
                    else v = left >= 1 && !Flag(1) ? 0 : -1;
                    int i = c * Bands + b;
                    float before = c == 0 ? before0 : before1;
                    energy[i] = keep * Math.Max(-9, energy[i]) + before + v;
                    before += v * pass;
                    if (c == 0) before0 = before; else before1 = before;
                }
        }

        void Resolutions(bool brief, int all)
        {
            int log = brief ? 2 : 4, set = brief ? 4 : 0;
            bool ask = Tell + log + 1 <= all;
            if (ask) all--;
            int now = 0, any = 0;
            for (int b = 0; b < Bands; b++)
            {
                if (Tell + log <= all) { if (Flag(log)) now ^= 1; any |= now; }
                change[b] = now;
                log = brief ? 4 : 5;
            }
            if (ask && Resolution[set + any] != Resolution[set + 2 + any] && Flag(1)) set += 2;
            for (int b = 0; b < Bands; b++) change[b] = Resolution[set + change[b]];
        }

        // How many bits each band's shape and fine energy have. Returns the number of bands with bits.
        int Share(int free, int trim, ref bool dual, out int balance)
        {
            int c = channels, floor = c << Eighth, stereo = c - 1;
            free = Math.Max(free, 0);
            int forSkip = free >= 8 ? 8 : 0, forIntensity = 0, forDual = 0;
            free -= forSkip;
            if (c == 2)
            {
                forIntensity = LogEighths[Bands];
                if (forIntensity > free) forIntensity = 0;
                else { free -= forIntensity; forDual = free >= 8 ? 8 : 0; free -= forDual; }
            }
            int Width(int b) => Edge[b + 1] - Edge[b];
            int Tilt(int b) => c * Width(b) * (trim - 5 - Log) * (Bands - b - 1) * (1 << Log + Eighth) >> 6;
            int Row(int row, int b)
            {
                int v = c * Width(b) * Shares[row][b] << Log >> 2;
                return v > 0 ? Math.Max(0, v + Tilt(b)) : 0;
            }
            for (int b = 0; b < Bands; b++) least[b] = Math.Max(floor, 3 * Width(b) << Log << Eighth >> 4);
            int low = 1, high = Shares.Length - 1;
            while (low <= high)
            {
                int row = low + high >> 1, sum = 0;
                bool enough = false;
                for (int b = Bands - 1; b >= 0; b--)
                {
                    int v = Row(row, b) + boost[b];
                    if (enough |= v >= least[b]) sum += Math.Min(v, cap[b]); else if (v >= floor) sum += floor;
                }
                if (sum > free) high = row - 1; else low = row + 1;
            }
            int upper = low, first = 0;
            low--;
            for (int b = 0; b < Bands; b++)
            {
                int a = Row(low, b), z = upper >= Shares.Length ? cap[b] : c * Width(b) * Shares[upper][b] << Log >> 2;
                if (z > 0) z = Math.Max(0, z + Tilt(b));
                if (low > 0) a += boost[b];
                z += boost[b];
                if (boost[b] > 0) first = b;
                bits[b] = a;
                more[b] = Math.Max(0, z - a);
            }
            int from64 = 0, to64 = 64, used = 0;
            for (int i = 0; i < 6; i++)
            {
                int mid = from64 + to64 >> 1, sum = 0;
                bool enough = false;
                for (int b = Bands - 1; b >= 0; b--)
                {
                    int v = bits[b] + (mid * more[b] >> 6);
                    if (enough |= v >= least[b]) sum += Math.Min(v, cap[b]); else if (v >= floor) sum += floor;
                }
                if (sum > free) to64 = mid; else from64 = mid;
            }
            bool full = false;
            for (int b = Bands - 1; b >= 0; b--)
            {
                int v = bits[b] + (from64 * more[b] >> 6);
                full |= v >= least[b];
                if (!full) v = v >= floor ? floor : 0;
                bits[b] = Math.Min(v, cap[b]);
                used += bits[b];
            }
            // bands at the top are given up while the stream says so
            int coded = Bands;
            for (; ; coded--)
            {
                int b = coded - 1;
                if (b <= first) { free += forSkip; break; }
                int left = free - used, each = left / Edge[coded];
                left -= each * Edge[coded];
                int own = bits[b] + each * Width(b) + Math.Max(left - Edge[b], 0);
                if (own >= Math.Max(least[b], floor + 8))
                {
                    if (Flag(1)) break;
                    used += 8;
                    own -= 8;
                }
                used -= bits[b] + forIntensity;
                if (forIntensity > 0) forIntensity = LogEighths[b];
                used += forIntensity;
                bits[b] = own >= floor ? floor : 0;
                used += bits[b];
            }
            intensity = forIntensity > 0 ? (int)Number((uint)coded + 1) : 0;
            if (intensity <= 0) { free += forDual; forDual = 0; }
            dual = forDual > 0 && Flag(1);
            {
                int left = free - used, each = left / Edge[coded];
                left -= each * Edge[coded];
                for (int b = 0; b < coded; b++) bits[b] += each * Width(b);
                for (int b = 0; b < coded; b++) { int v = Math.Min(left, Width(b)); bits[b] += v; left -= v; }
            }
            // a part of each band's bits makes its energy finer
            balance = 0;
            for (int b = 0; b < coded; b++)
            {
                int n = Width(b) << Log, bit = bits[b] + balance;                              // (n is never 1: the narrowest band has 8)
                int over = Math.Max(bit - cap[b], 0);
                bits[b] = bit - over;
                int parts = c * n + (c == 2 && !dual && b < intensity ? 1 : 0), logs = parts * (WidthLog[b] + (Log << Eighth)), offset = (logs >> 1) - parts * 21;
                if (bits[b] + offset < parts * 2 << Eighth) offset += logs >> 2; else if (bits[b] + offset < parts * 3 << Eighth) offset += logs >> 3;
                int e = Math.Max(0, bits[b] + offset + (parts << Eighth - 1)) / parts >> Eighth;
                if (c * e > bits[b] >> Eighth) e = bits[b] >> stereo >> Eighth;
                e = Math.Min(e, 8);
                later[b] = e * (parts << Eighth) >= bits[b] + offset;
                bits[b] -= c * e << Eighth;
                if (over > 0)
                {
                    int extra = Math.Min(over >> stereo + Eighth, 8 - e);
                    e += extra;
                    extra = extra * c << Eighth;
                    later[b] = extra >= over - balance;
                    over -= extra;
                }
                balance = over;
                fine[b] = e;
            }
            for (int b = coded; b < Bands; b++) { fine[b] = bits[b] >> stereo >> Eighth; bits[b] = 0; later[b] = fine[b] < 1; }
            return coded;
        }

        // ------------------------------------------------ shapes (4.3.4)

        void Shapes(int all, bool brief, int coded, int balance, bool dual)
        {
            int blocks = brief ? Shorts : 1, source = 0, everywhere = (1 << blocks) - 1;
            bool move = true;
            for (int b = 0; b < Bands; b++)
            {
                band = b;
                int at = Edge[b] << Log, n = (Edge[b + 1] << Log) - at, tell = TellEighths, mine = 0;
                if (b > 0) balance -= tell;
                remaining = all - tell - 1;
                if (b < coded) mine = Math.Max(0, Math.Min(16383, Math.Min(remaining + 1, bits[b] + balance / Math.Min(3, coded - b))));
                if (at - n >= 0 && b > 0 && (move || source == 0)) source = b;
                // a band without pulses takes the shape of a lower one
                int lower = -1, mx = everywhere, my = everywhere;
                if (source != 0 && (spread != 3 || blocks > 1 || change[b] < 0))
                {
                    lower = Math.Max(0, (Edge[source] << Log) - n);
                    int f = source, e = source - 1;
                    do f--; while (Edge[f] << Log > lower);
                    do e++; while (e < b && Edge[e] << Log < lower + n);
                    mx = my = 0;
                    do { mx |= filled[f * channels]; my |= filled[f * channels + channels - 1]; } while (++f < e);
                }
                if (dual && b == intensity)
                {
                    dual = false;
                    for (int i = 0; i < at; i++) folded[0][i] = 0.5f * (folded[0][i] + folded[1][i]);
                }
                bool top = b == Bands - 1;
                if (dual)
                {
                    mx = Band(shape[0], at, n, mine / 2, blocks, folded[0], lower, Log, top ? null : folded[0], 1, !top, mx);
                    my = Band(shape[1], at, n, mine / 2, blocks, folded[1], lower, Log, top ? null : folded[1], 1, !top, my);
                }
                else if (channels == 2) mx = my = Pair(at, n, mine, blocks, lower, top ? null : folded[0], !top, mx | my);
                else mx = my = Band(shape[0], at, n, mine, blocks, folded[0], lower, Log, top ? null : folded[0], 1, !top, mx);
                filled[b * channels] = mx;
                filled[b * channels + channels - 1] = my;
                balance += bits[b] + tell;
                move = mine > n << Eighth;
            }
        }

        static readonly byte[] Together = { 0, 1, 1, 1, 2, 3, 3, 3, 2, 3, 3, 3, 2, 3, 3, 3 }, Apart = { 0x00, 0x03, 0x0c, 0x0f, 0x30, 0x33, 0x3c, 0x3f, 0xc0, 0xc3, 0xcc, 0xcf, 0xf0, 0xf3, 0xfc, 0xff };

        // One band of one channel: changes between time and frequency resolution around its pulses. Returns which of its short blocks have something.
        // (the source is read at an offset; the last band may not use the scratch in the original's memory plan and changes its source in place, which nobody reads after it)
        int Band(float[] x, int at, int n, int b, int blocks, float[] low, int lower, int log, float[] into, float gain, bool copy, int fill)
        {
            int split = change[band], join = Math.Max(0, split), divided = 0, each = n / blocks, first = blocks;
            float[] src = lower < 0 ? null : low;
            int s = lower;
            if (src != null && copy && (join > 0 || (each & 1) == 0 && split < 0 || blocks > 1))
            {
                Array.Copy(src, s, scratch, 0, n);
                src = scratch; s = 0;
            }
            for (int k = 0; k < join; k++)
            {
                if (src != null) Haar(src, s, n >> k, 1 << k);
                fill = Together[fill & 15] | Together[fill >> 4 & 15] << 2;
            }
            blocks >>= join; each <<= join;
            for (; (each & 1) == 0 && split < 0; split++, divided++)
            {
                if (src != null) Haar(src, s, each, blocks);
                fill |= fill << blocks;
                blocks <<= 1; each >>= 1;
            }
            int columns = blocks << join, rows = each >> join;
            bool natural = first == 1;
            if (blocks > 1 && src != null) Reorder(src, s, rows, columns, natural, false);
            int held = blocks, heldEach = each, mask = Part(x, at, n, b, blocks, src, s, log, gain, fill);
            if (held > 1) Reorder(x, at, rows, columns, natural, true);
            for (int k = 0; k < divided; k++)
            {
                held >>= 1; heldEach <<= 1;
                mask |= mask >> held;
                Haar(x, at, heldEach, held);
            }
            for (int k = 0; k < join; k++) { mask = Apart[mask & 15]; Haar(x, at, n >> k, 1 << k); }
            held <<= join;
            if (into != null) { float g = (float)Math.Sqrt(n); for (int i = 0; i < n; i++) into[at + i] = g * x[at + i]; }
            return mask & (1 << held) - 1;
        }

        static void Haar(float[] x, int at, int n, int step)
        {
            n >>= 1;
            for (int i = 0; i < step; i++)
                for (int j = 0, p = at + i; j < n; j++, p += 2 * step)
                {
                    float a = Half * x[p], b = Half * x[p + step];
                    x[p] = a + b; x[p + step] = a - b;
                }
        }

        void Reorder(float[] x, int at, int rows, int columns, bool natural, bool back)
        {
            var names = natural ? Natural[columns] : null;
            int n = rows * columns;
            for (int i = 0; i < columns; i++)
            {
                int to = (names != null ? names[i] : i) * rows;
                if (back) for (int j = 0; j < rows; j++) order[j * columns + i] = x[at + to + j];
                else for (int j = 0; j < rows; j++) order[to + j] = x[at + j * columns + i];
            }
            Array.Copy(order, 0, x, at, n);
        }

        struct Angle { internal int Theta, Delta, Cost; internal float Mid, Side; internal bool Turned; }

        static int Mul(int a, int b) => 16384 + (short)a * (short)b >> 15;
        static int Cosine(int x)
        {
            int q = 4096 + x * x >> 13;
            return 1 + 32767 - q + Mul(q, -7651 + Mul(q, 8277 + Mul(-626, q)));
        }
        static int LogTan(int sine, int cosine)
        {
            int c = BitLength((uint)cosine), s = BitLength((uint)sine);
            cosine <<= 15 - c; sine <<= 15 - s;
            return (s - c) * 2048 + Mul(sine, Mul(sine, -2597) + 7932) - Mul(cosine, Mul(cosine, -2597) + 7932);
        }

        // How the energy is divided between two halves, or between the middle and the side of two channels.
        Angle Divide(int n, ref int b, int blocks, int all, int log, bool stereo, ref int fill)
        {
            var a = new Angle();
            int most = WidthLog[band] + (log << Eighth), offset = (most >> 1) - (stereo && n == 2 ? 16 : 4), tell = TellEighths, steps = 1;
            {
                int places = 2 * n - 1 - (stereo && n == 2 ? 1 : 0);
                int q = Math.Min(8 << Eighth, Math.Min(b - most - (4 << Eighth), (b + places * offset) / places));
                if (q >= 4) steps = (PowerEighths[q & 7] >> 14 - (q >> 3)) + 1 >> 1 << 1;
            }
            if (stereo && band >= intensity) steps = 1;
            int theta = 0;
            if (steps != 1)
            {
                if (stereo && n > 2)
                {
                    int half = steps / 2, low = 3 * (half + 1), of = low + half, v = (int)Where((uint)of);
                    theta = v < low ? v / 3 : half + 1 + (v - low);
                    if (theta <= half) Took((uint)(3 * theta), (uint)(3 * theta + 3), (uint)of); else Took((uint)(theta - 1 - half + low), (uint)(theta - half + low), (uint)of);
                }
                else if (all > 1 || stereo) theta = (int)Number((uint)steps + 1);
                else
                {
                    int half = steps >> 1, of = (half + 1) * (half + 1), v = (int)Where((uint)of), low, wide;
                    if (v < half * (half + 1) >> 1)
                    {
                        theta = Root(8 * v + 1) - 1 >> 1;
                        wide = theta + 1; low = theta * (theta + 1) >> 1;
                    }
                    else
                    {
                        theta = 2 * (steps + 1) - Root(8 * (of - v - 1) + 1) >> 1;
                        wide = steps + 1 - theta; low = of - (wide * (wide + 1) >> 1);
                    }
                    Took((uint)low, (uint)(low + wide), (uint)of);
                }
                theta = theta * 16384 / steps;
            }
            else if (stereo && b > 2 << Eighth && remaining > 2 << Eighth) a.Turned = Flag(2);
            a.Cost = TellEighths - tell;
            b -= a.Cost;
            a.Theta = theta;
            if (theta == 0) { a.Mid = 32767f / 32768; fill &= (1 << blocks) - 1; a.Delta = -16384; }
            else if (theta == 16384) { a.Side = 32767f / 32768; fill &= (1 << blocks) - 1 << blocks; a.Delta = 16384; }
            else
            {
                int mid = Cosine(theta), side = Cosine(16384 - theta);
                a.Mid = mid / 32768f; a.Side = side / 32768f;
                a.Delta = Mul(n - 1 << 7, LogTan(side, mid));
            }
            return a;
        }

        static int Root(int v) { int r = (int)Math.Sqrt(v); while (r * r > v) r--; while ((r + 1) * (r + 1) <= v) r++; return r; }

        int Part(float[] x, int at, int n, int b, int blocks, float[] src, int s, int log, float gain, int fill)
        {
            var costs = Costs[(log + 1) * Bands + band];
            if (log != -1 && b > costs[costs[0]] + 12 && n > 2)
            {
                int all = blocks;
                n >>= 1;
                log--;
                if (blocks == 1) fill = fill & 1 | fill << 1;
                blocks = blocks + 1 >> 1;
                var a = Divide(n, ref b, blocks, all, log, false, ref fill);
                int delta = a.Delta, mask;
                if (all > 1 && (a.Theta & 0x3fff) != 0)
                {
                    if (a.Theta > 8192) delta -= delta >> 4 - log; else delta = Math.Min(0, delta + (n << Eighth >> 5 - log));
                }
                int first = Math.Max(0, Math.Min(b, (b - delta) / 2)), second = b - first;
                remaining -= a.Cost;
                int had = remaining, s2 = s + n;
                if (first >= second)
                {
                    mask = Part(x, at, n, first, blocks, src, s, log, gain * a.Mid, fill);
                    had = first - (had - remaining);
                    if (had > 3 << Eighth && a.Theta != 0) second += had - (3 << Eighth);
                    return mask | Part(x, at + n, n, second, blocks, src, s2, log, gain * a.Side, fill >> blocks) << (all >> 1);
                }
                mask = Part(x, at + n, n, second, blocks, src, s2, log, gain * a.Side, fill >> blocks) << (all >> 1);
                had = second - (had - remaining);
                if (had > 3 << Eighth && a.Theta != 16384) first += had - (3 << Eighth);
                return mask | Part(x, at, n, first, blocks, src, s, log, gain * a.Mid, fill);
            }
            int step = Steps40(costs, b), cost = step == 0 ? 0 : costs[step] + 1;
            remaining -= cost;
            while (remaining < 0 && step > 0)
            {
                remaining += cost;
                step--;
                cost = step == 0 ? 0 : costs[step] + 1;
                remaining -= cost;
            }
            if (step != 0) return Unit(x, at, n, Pulses(step), blocks, gain);
            int each = (1 << blocks) - 1;
            fill &= each;
            if (fill == 0) { Array.Clear(x, at, n); return 0; }
            if (src == null) { for (int i = 0; i < n; i++) x[at + i] = (int)Random() >> 20; fill = each; }
            else for (int i = 0; i < n; i++) x[at + i] = src[s + i] + ((Random() & 0x8000) != 0 ? 1f / 256 : -1f / 256);
            Normal(x, at, n, gain);
            return fill;
        }

        static int Steps40(byte[] costs, int b)
        {
            int low = 0, high = costs[0];
            b--;
            for (int i = 0; i < 6; i++) { int mid = low + high + 1 >> 1; if (costs[mid] >= b) high = mid; else low = mid; }
            return b - (low == 0 ? -1 : costs[low]) <= costs[high] - b ? low : high;
        }

        uint Random() => seed = unchecked(1664525u * seed + 1013904223u);

        static void Normal(float[] x, int at, int n, float gain)
        {
            float e = 1e-15f;
            for (int i = at; i < at + n; i++) e += x[i] * x[i];
            float g = gain / (float)Math.Sqrt(e);
            for (int i = at; i < at + n; i++) x[i] *= g;
        }

        // A vector of whole numbers whose sizes add up to k, as one number.
        int Unit(float[] x, int at, int n, int k, int blocks, float gain)
        {
            uint i = Number(Ways[Way(n, k)] + Ways[Way(n, k + 1)]);
            int whole = k, sum = 0;
            for (int p = 0, places = n; p < n; p++, places--)
            {
                uint positive = Ways[Way(places, k + 1)];
                bool minus = i >= positive;
                if (minus) i -= positive;
                int left = k;
                while (Ways[Way(places, left)] > i) left--;
                i -= Ways[Way(places, left)];
                int v = k - left;
                k = left;
                pulses[p] = minus ? -v : v;
                sum += v * v;
            }
            float g = gain / (float)Math.Sqrt(sum);
            for (int p = 0; p < n; p++) x[at + p] = g * pulses[p];
            Rotate(x, at, n, blocks, whole);
            if (blocks <= 1) return 1;
            int each = n / blocks, mask = 0;
            for (int b = 0; b < blocks; b++) for (int p = 0; p < each; p++) if (pulses[b * each + p] != 0) { mask |= 1 << b; break; }
            return mask;
        }

        void Rotate(float[] x, int at, int n, int blocks, int k)
        {
            if (2 * k >= n || spread == 0) return;
            float g = (float)n / (n + (20 - 5 * spread) * k), theta = 0.5f * g * g;
            float c = (float)Math.Cos(Math.PI / 2 * theta), s = (float)Math.Cos(Math.PI / 2 * (1 - theta));
            int far = 0;
            if (n >= 8 * blocks) { far = 1; while ((far * far + far) * blocks + (blocks >> 2) < n) far++; }
            n /= blocks;
            for (int b = 0; b < blocks; b++)
            {
                if (far != 0) Turn(x, at + b * n, n, far, s, c);
                Turn(x, at + b * n, n, 1, c, s);
            }
        }

        static void Turn(float[] x, int at, int n, int step, float c, float s)
        {
            for (int i = at; i < at + n - step; i++) { float a = x[i], b = x[i + step]; x[i + step] = c * b + s * a; x[i] = c * a - s * b; }
            for (int i = at + n - 2 * step - 1; i >= at; i--) { float a = x[i], b = x[i + step]; x[i + step] = c * b + s * a; x[i] = c * a - s * b; }
        }

        // One band of two channels as their middle and side.
        int Pair(int at, int n, int b, int blocks, int lower, float[] into, bool copy, int fill)
        {
            float[] x = shape[0], y = shape[1], low = folded[0];
            int whole = fill, mask;
            var a = Divide(n, ref b, blocks, blocks, Log, true, ref fill);
            // (n is never 1 or 2 here: the narrowest band has 8)
            int first = Math.Max(0, Math.Min(b, (b - a.Delta) / 2)), second = b - first;
            remaining -= a.Cost;
            int had = remaining;
            if (first >= second)
            {
                mask = Band(x, at, n, first, blocks, low, lower, Log, into, 1, copy, fill);
                had = first - (had - remaining);
                if (had > 3 << Eighth && a.Theta != 0) second += had - (3 << Eighth);
                mask |= Band(y, at, n, second, blocks, null, -1, Log, null, a.Side, false, fill >> blocks);
            }
            else
            {
                mask = Band(y, at, n, second, blocks, null, -1, Log, null, a.Side, false, fill >> blocks);
                had = second - (had - remaining);
                if (had > 3 << Eighth && a.Theta != 16384) first += had - (3 << Eighth);
                mask |= Band(x, at, n, first, blocks, low, lower, Log, into, 1, copy, fill);
            }
            float across = 0, side = 0;
            for (int i = at; i < at + n; i++) { across += x[i] * y[i]; side += y[i] * y[i]; }
            across *= a.Mid;
            float el = a.Mid * a.Mid + side - 2 * across, er = a.Mid * a.Mid + side + 2 * across;
            if (el < 6e-4f || er < 6e-4f) Array.Copy(x, at, y, at, n);
            else
            {
                float gl = 1 / (float)Math.Sqrt(el), gr = 1 / (float)Math.Sqrt(er);
                for (int i = at; i < at + n; i++) { float m = a.Mid * x[i], d = y[i]; x[i] = gl * (m - d); y[i] = gr * (m + d); }
            }
            if (a.Turned) for (int i = at; i < at + n; i++) y[i] = -y[i];
            return mask;
        }

        // Short blocks that got nothing get a little noise.
        void FillGaps()
        {
            for (int b = 0; b < Bands; b++)
            {
                int width = Edge[b + 1] - Edge[b], depth = (1 + bits[b]) / width >> Log;
                float most = 0.5f * (float)Math.Pow(2, -0.125 * depth);
                for (int c = 0; c < channels; c++)
                {
                    int i = c * Bands + b, at = Edge[b] << Log;
                    float r = 2 * (float)Math.Pow(2, -Math.Max(0, energy[i] - Math.Min(last[i], older[i]))) * 1.41421356f;
                    r = Math.Min(most, r) / (float)Math.Sqrt(width << Log);
                    bool any = false;
                    var x = shape[c];
                    for (int k = 0; k < Shorts; k++)
                    {
                        if ((filled[b * channels + c] >> k & 1) != 0) continue;
                        for (int j = 0; j < width; j++) x[at + (j << Log) + k] = (Random() & 0x8000) != 0 ? r : -r;
                        any = true;
                    }
                    if (any) Normal(x, at, width << Log, 1);
                }
            }
        }

        // ------------------------------------------------ the transform

        /// <summary>t[m] = sum over k of x[k] cos(pi / n (m + 1/2)(k + 1/2)), by a complex transform of half the size (factors 2 to 5).</summary>
        internal sealed class Cosines
        {
            readonly int n;
            readonly float[] turn, circle;
            readonly int[] factors;
            float[] a, b;

            internal Cosines(int n)
            {
                this.n = n;
                int h = n / 2;
                turn = new float[n]; circle = new float[n]; a = new float[n]; b = new float[n];
                for (int k = 0; k < h; k++)
                {
                    turn[2 * k] = (float)Math.Cos(Math.PI * (k + 0.125) / n); turn[2 * k + 1] = (float)-Math.Sin(Math.PI * (k + 0.125) / n);
                    circle[2 * k] = (float)Math.Cos(2 * Math.PI * k / h); circle[2 * k + 1] = (float)-Math.Sin(2 * Math.PI * k / h);
                }
                var f = new System.Collections.Generic.List<int>();
                foreach (int r in new[] { 5, 3, 4, 2 }) while (h % r == 0) { f.Add(r); h /= r; }
                if (h != 1) throw new ArgumentException("size");
                factors = f.ToArray();
            }

            internal void Turn(float[] x, float[] t)
            {
                int h = n / 2;
                for (int k = 0; k < h; k++)
                {
                    float re = x[2 * k], im = x[n - 1 - 2 * k], c = turn[2 * k], s = turn[2 * k + 1];
                    a[2 * k] = re * c - im * s; a[2 * k + 1] = re * s + im * c;
                }
                int done = 1;
                foreach (int r in factors) { Pass(r, done, h / (done * r)); done *= r; (a, b) = (b, a); }
                for (int k = 0; k < h; k++)
                {
                    float re = a[2 * k], im = a[2 * k + 1], c = turn[2 * k], s = turn[2 * k + 1];
                    t[2 * k] = re * c - im * s;
                    t[n - 1 - 2 * k] = -(re * s + im * c);
                }
            }

            // One step from a to b: r parts, each `left` numbers apart in groups of `done`.
            void Pass(int r, int done, int left)
            {
                int h = n / 2, apart = 2 * done * left;
                for (int g = 0; g < done; g++)
                {
                    int w = 2 * g * left;                   // the turn of this column, times its row
                    float c1 = circle[w], s1 = circle[w + 1], c2 = 1, s2 = 0, c3 = 1, s3 = 0, c4 = 1, s4 = 0;
                    if (r > 2) { c2 = circle[2 * w]; s2 = circle[2 * w + 1]; }
                    if (r > 3) { c3 = circle[3 * w]; s3 = circle[3 * w + 1]; }
                    if (r > 4) { c4 = circle[4 * w]; s4 = circle[4 * w + 1]; }
                    for (int j = 0; j < left; j++)
                    {
                        int p = 2 * (j * done + g), o = 2 * (j * done * r + g), d = 2 * done;
                        float r0 = a[p], i0 = a[p + 1], u = a[p + apart], v = a[p + apart + 1], r1 = u * c1 - v * s1, i1 = u * s1 + v * c1;
                        if (r == 2) { b[o] = r0 + r1; b[o + 1] = i0 + i1; b[o + d] = r0 - r1; b[o + d + 1] = i0 - i1; continue; }
                        u = a[p + 2 * apart]; v = a[p + 2 * apart + 1];
                        float r2 = u * c2 - v * s2, i2 = u * s2 + v * c2;
                        if (r == 3)
                        {
                            const float S = 0.86602540378f;
                            float rs = r1 + r2, si = i1 + i2, rd = S * (r1 - r2), id = S * (i1 - i2), rm = r0 - 0.5f * rs, im = i0 - 0.5f * si;
                            b[o] = r0 + rs; b[o + 1] = i0 + si;
                            b[o + d] = rm + id; b[o + d + 1] = im - rd;
                            b[o + 2 * d] = rm - id; b[o + 2 * d + 1] = im + rd;
                            continue;
                        }
                        u = a[p + 3 * apart]; v = a[p + 3 * apart + 1];
                        float r3 = u * c3 - v * s3, i3 = u * s3 + v * c3;
                        if (r == 4)
                        {
                            float ra = r0 + r2, ia = i0 + i2, rb = r0 - r2, ib = i0 - i2, rc = r1 + r3, ic = i1 + i3, rd = r1 - r3, id = i1 - i3;
                            b[o] = ra + rc; b[o + 1] = ia + ic;
                            b[o + d] = rb + id; b[o + d + 1] = ib - rd;
                            b[o + 2 * d] = ra - rc; b[o + 2 * d + 1] = ia - ic;
                            b[o + 3 * d] = rb - id; b[o + 3 * d + 1] = ib + rd;
                            continue;
                        }
                        u = a[p + 4 * apart]; v = a[p + 4 * apart + 1];
                        float r4 = u * c4 - v * s4, i4 = u * s4 + v * c4;
                        {
                            const float C1 = 0.30901699437f, C2 = -0.80901699437f, S1 = 0.95105651630f, S2 = 0.58778525229f;
                            float ra = r1 + r4, ia = i1 + i4, rb = r2 + r3, ib = i2 + i3, rc = r1 - r4, ic = i1 - i4, rd = r2 - r3, id = i2 - i3;
                            b[o] = r0 + ra + rb; b[o + 1] = i0 + ia + ib;
                            float x1 = r0 + C1 * ra + C2 * rb, y1 = i0 + C1 * ia + C2 * ib, x2 = r0 + C2 * ra + C1 * rb, y2 = i0 + C2 * ia + C1 * ib;
                            float e1 = S1 * rc + S2 * rd, f1 = S1 * ic + S2 * id, e2 = S2 * rc - S1 * rd, f2 = S2 * ic - S1 * id;
                            b[o + d] = x1 + f1; b[o + d + 1] = y1 - e1;
                            b[o + 4 * d] = x1 - f1; b[o + 4 * d + 1] = y1 + e1;
                            b[o + 2 * d] = x2 + f2; b[o + 2 * d + 1] = y2 - e2;
                            b[o + 3 * d] = x2 - f2; b[o + 3 * d + 1] = y2 + e2;
                        }
                    }
                }
            }
        }
    }
}
