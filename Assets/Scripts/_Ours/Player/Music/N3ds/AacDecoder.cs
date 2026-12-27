// A decoder for AAC-LC (ISO/IEC 14496-3), one packet at a time. Owned code.
//
// For the music of X and Y and for .aac / .m4a files of the player's own. It knows everything the Low Complexity profile has, up to 7.1 channels, and mixes
// more than two down to stereo. Of HE-AAC (SBR, parametric stereo) it plays the LC part: right in pitch and time, without the highest treble.
// Main, LTP and scalable AAC are refused.
//
// A packet gives 1024 frames. What a packet decodes to depends on nothing but itself and the one before it, so a player may start anywhere by decoding the
// packet before first and throwing its samples away.
using System;
using System.IO;

namespace PcMusic
{
    /// <summary>Bits of a packet, the highest first. Behind the end come zeros, so that reading needs no check at each step.</summary>
    internal struct AacBits
    {
        public byte[] Data;
        public int Place, End;

        public int Peek(int count)
        {
            int i = Place >> 3;
            var d = Data;
            uint v = (uint)(d[i] << 24 | d[i + 1] << 16 | d[i + 2] << 8 | d[i + 3]);
            int bit = Place & 7;
            if (bit != 0) v = v << bit | (uint)(d[i + 4] >> (8 - bit));
            return (int)(v >> (32 - count));
        }
        public void Skip(int count) => Place += count;
        public int Read(int count) { int v = Peek(count); Place += count; return v; }
        public bool Flag() { bool v = (Data[Place >> 3] & 0x80 >> (Place & 7)) != 0; Place++; return v; }
        public bool Over => Place > End;
        public void Align() => Place = (Place + 7) & ~7;
    }

    public sealed class AacDecoder
    {
        public const int Frame = 1024;
        const int MaxChannels = 8, LongestPacket = 8192, Margin = 1024;
        const int NoiseBook = 13, IntensityMinus = 14, IntensityPlus = 15;
        const int Start = 1, Short = 2, Stop = 3;

        /// <summary>Samples a second of what comes out (for HE-AAC that of its LC part, half of the file's).</summary>
        public int Rate { get; }
        /// <summary>1 or 2: more are mixed down.</summary>
        public int Channels { get; }

        readonly int rateIndex, coded;
        readonly float[] toLeft = new float[MaxChannels], toRight = new float[MaxChannels];
        readonly Channel[] channels;
        readonly byte[] packet = new byte[LongestPacket + Margin];
        readonly int[] longBands, shortBands;
        AacBits bits;
        uint random = 1;
        /// <summary>Where the made-up noise starts (for tests; anything but 0).</summary>
        internal uint NoiseStart { set => random = value; }

        /// <param name="rate">Number of the sample rate, 0 (96000) to 12.</param>
        /// <param name="layout">Channel configuration, 1 to 7, 11, 12 or 14.</param>
        public AacDecoder(int rate, int layout) : this(rate, Layout(layout)) { }

        AacDecoder(int rate, string speakers)
        {
            if (rate < 0 || rate >= AacBands.Rates.Length) throw new InvalidDataException("This AAC file has a sample rate that does not exist.");
            rateIndex = rate;
            Rate = AacBands.Rates[rate];
            longBands = AacBands.Long[rate];
            shortBands = AacBands.Short[rate];
            coded = speakers.Length;
            Channels = coded == 1 ? 1 : 2;
            channels = new Channel[coded];
            float left = 0;
            for (int i = 0; i < coded; i++)
            {
                channels[i] = new Channel();
                // the usual shares: middle and surround 3 dB lower, the bass channel left out
                switch (speakers[i])
                {
                    case 'L': toLeft[i] = 1; break;
                    case 'R': toRight[i] = 1; break;
                    case 'l': toLeft[i] = 0.7071f; break;
                    case 'r': toRight[i] = 0.7071f; break;
                    case 'C': toLeft[i] = toRight[i] = 0.7071f; break;
                }
                left += toLeft[i];
            }
            if (coded == 1) toLeft[0] = 1;
            else if (left > 1) for (int i = 0; i < coded; i++) { toLeft[i] /= left; toRight[i] /= left; }
        }

        // which speaker each channel of a packet belongs to
        static string Layout(int configuration)
        {
            switch (configuration)
            {
                case 1: return "C";
                case 2: return "LR";
                case 3: return "CLR";
                case 4: return "CLRC";
                case 5: return "CLRlr";
                case 6: return "CLRlr-";
                case 7: return "CLRLRlr-";
                case 11: return "CLRlrC-";
                case 12: return "CLRlrlr-";
                case 14: return "CLRlr-LR";
                default: throw new InvalidDataException("This AAC file has a channel layout that Lustre does not know.");
            }
        }

        /// <summary>A decoder for the description that .m4a files carry (AudioSpecificConfig). Refuses what is not AAC-LC.</summary>
        public static AacDecoder FromConfig(byte[] config, int start, int length)
        {
            if (length < 2 || start < 0 || start > config.Length - length) throw new InvalidDataException("The description of the AAC sound is missing.");
            length = Math.Min(length, 256);
            var b = new AacBits { Data = new byte[length + 64], End = length * 8 };
            Buffer.BlockCopy(config, start, b.Data, 0, length);
            int type = ObjectType(ref b), rate = RateIndex(ref b), layout = b.Read(4);
            if (type == 5 || type == 29) { RateIndex(ref b); type = ObjectType(ref b); }   // HE-AAC: the LC part is described first
            if (type != 2) throw new InvalidDataException("This file has a kind of AAC that Lustre does not know (only AAC-LC and HE-AAC).");
            if (b.Flag()) throw new InvalidDataException("This file has AAC in short packets of 960 samples, which Lustre does not know.");
            if (b.Flag()) b.Skip(14);
            b.Skip(1);
            string speakers = layout == 0 ? OwnLayout(ref b) : Layout(layout);
            if (b.Over) throw new InvalidDataException("The description of the AAC sound is cut off.");
            return new AacDecoder(rate, speakers);
        }

        static int ObjectType(ref AacBits b) { int t = b.Read(5); return t == 31 ? 32 + b.Read(6) : t; }

        static int RateIndex(ref AacBits b)
        {
            int i = b.Read(4);
            if (i != 15) return i;
            int rate = b.Read(24), best = 0;
            for (int k = 1; k < AacBands.Rates.Length; k++) if (Math.Abs(AacBands.Rates[k] - rate) < Math.Abs(AacBands.Rates[best] - rate)) best = k;
            return best;
        }

        // the layout written out (program config element)
        static string OwnLayout(ref AacBits b)
        {
            b.Skip(4 + 2 + 4);
            int front = b.Read(4), side = b.Read(4), back = b.Read(4), bass = b.Read(2);
            b.Skip(3 + 4);   // extra data and coupling: only counts, what they name comes last
            if (b.Flag()) b.Skip(4);
            if (b.Flag()) b.Skip(4);
            if (b.Flag()) b.Skip(3);
            string s = "";
            for (int i = 0; i < front; i++) { s += b.Flag() ? "LR" : "C"; b.Skip(4); }
            for (int i = 0; i < side + back; i++) { s += b.Flag() ? "lr" : "C"; b.Skip(4); }
            for (int i = 0; i < bass; i++) { s += "-"; b.Skip(4); }
            if (s.Length == 0 || s.Length > MaxChannels || b.Over) throw new InvalidDataException("This AAC file has a channel layout that Lustre does not know.");
            return s;
        }

        /// <summary>Forgets the packets before.</summary>
        public void Reset()
        {
            foreach (var c in channels) { Array.Clear(c.Tail, 0, Frame); c.LastShape = 0; }
        }

        /// <summary>Decodes one packet into 1024 frames of `output`. False: the packet is damaged; the rest of the sound before it fades out and the next packet can follow.</summary>
        public bool Decode(byte[] data, int start, int length, float[] output)
        {
            bool good = length > 0 && length <= LongestPacket;
            foreach (var c in channels) c.Present = false;
            if (good)
            {
                Buffer.BlockCopy(data, start, packet, 0, length);
                Array.Clear(packet, length, Math.Min(Margin, packet.Length - length));
                bits = new AacBits { Data = packet, End = length * 8 };
                good = Parse();
            }
            Array.Clear(output, 0, Frame * Channels);
            for (int i = 0; i < coded; i++)
            {
                var c = channels[i];
                if (!good || !c.Present) { Array.Clear(c.Spectrum, 0, Frame); c.Windows = 0; c.Shape = c.LastShape; }
                c.Synthesise();
                Mix(c.Out, output, toLeft[i], 0);
                if (Channels == 2) Mix(c.Out, output, toRight[i], 1);
            }
            return good;
        }

        void Mix(float[] from, float[] to, float share, int side)
        {
            if (share == 0) return;
            int step = Channels;
            for (int i = 0, k = side; i < Frame; i++, k += step) to[k] += from[i] * share;
        }

        bool Parse()
        {
            int next = 0;
            while (!bits.Over)
            {
                int element = bits.Read(3);
                switch (element)
                {
                    case 0:   // one channel
                    case 3:   // the bass channel
                        if (next + 1 > coded) return false;
                        bits.Skip(4);
                        var one = channels[next++];
                        if (!Read(one, false)) return false;
                        Shape(one);
                        one.Present = true;
                        break;
                    case 1:
                        if (next + 2 > coded) return false;
                        bits.Skip(4);
                        if (!Pair(channels[next], channels[next + 1])) return false;
                        next += 2;
                        break;
                    case 4:   // other data
                        bits.Skip(4);
                        bool align = bits.Flag();
                        int bytes = bits.Read(8);
                        if (bytes == 255) bytes += bits.Read(8);
                        if (align) bits.Align();
                        bits.Skip(bytes * 8);
                        break;
                    case 5: OwnLayoutAgain(); break;
                    case 6:   // filling, or the treble of HE-AAC
                        int fill = bits.Read(4);
                        if (fill == 15) fill += bits.Read(8) - 1;
                        bits.Skip(fill * 8);
                        break;
                    case 7: return !bits.Over && next > 0;
                    default: return false;   // (2: coupled channels; no encoder in use writes them)
                }
            }
            return false;
        }

        // a layout repeated inside a packet: skipped
        void OwnLayoutAgain()
        {
            bits.Skip(4 + 2 + 4);
            int front = bits.Read(4), side = bits.Read(4), back = bits.Read(4), bass = bits.Read(2), extra = bits.Read(3), coupled = bits.Read(4);
            if (bits.Flag()) bits.Skip(4);
            if (bits.Flag()) bits.Skip(4);
            if (bits.Flag()) bits.Skip(3);
            bits.Skip((front + side + back + coupled) * 5 + (bass + extra) * 4);
            bits.Align();
            bits.Skip(bits.Read(8) * 8);
        }

        bool Pair(Channel l, Channel r)
        {
            bool common = bits.Flag();
            int middle = 0;
            if (common)
            {
                if (!ReadWindows(l)) return false;
                r.TakeWindows(l);
                middle = bits.Read(2);
                if (middle == 3) return false;
                for (int i = 0; i < l.Groups * l.Bands; i++) l.Middle[i] = middle == 2 || middle == 1 && bits.Flag();
            }
            if (!Read(l, common) || !Read(r, common)) return false;
            if (common) Stereo(l, r, middle);
            Shape(l);
            Shape(r);
            l.Present = r.Present = true;
            return true;
        }

        bool ReadWindows(Channel c)
        {
            bits.Skip(1);
            c.Windows = bits.Read(2);
            c.Shape = bits.Read(1);
            c.Groups = 1;
            c.InGroup[0] = 1;
            if (c.Windows == Short)
            {
                c.Bands = bits.Read(4);
                for (int i = 0; i < 7; i++)
                    if (bits.Flag()) c.InGroup[c.Groups - 1]++;
                    else c.InGroup[c.Groups++] = 1;
                c.Starts = shortBands;
            }
            else
            {
                c.Bands = bits.Read(6);
                if (bits.Flag()) return false;   // prediction: not in this profile
                c.Starts = longBands;
            }
            return c.Bands < c.Starts.Length;
        }

        bool Read(Channel c, bool common)
        {
            int gain = bits.Read(8);
            if (!common && !ReadWindows(c)) return false;
            if (!ReadBooks(c) || !ReadScales(c, gain)) return false;
            c.Pulses = 0;
            if (bits.Flag())
            {
                if (c.Windows == Short) return false;
                c.Pulses = bits.Read(2) + 1;
                int band = bits.Read(6);
                if (band >= c.Starts.Length) return false;
                int at = c.Starts[band];
                for (int i = 0; i < c.Pulses; i++)
                {
                    at += bits.Read(5);
                    if (at >= Frame) return false;
                    c.PulseAt[i] = at;
                    c.PulseHeight[i] = bits.Read(4);
                }
            }
            c.Filtered = bits.Flag();
            if (c.Filtered && !ReadFilters(c)) return false;
            if (bits.Flag()) return false;   // gain control: not in this profile
            return ReadSpectrum(c);
        }

        bool ReadBooks(Channel c)
        {
            int size = c.Windows == Short ? 3 : 5, escape = (1 << size) - 1, at = 0;
            for (int g = 0; g < c.Groups; g++)
                for (int band = 0; band < c.Bands;)
                {
                    int book = bits.Read(4), length = 0, part;
                    if (book == 12) return false;
                    do
                    {
                        part = bits.Read(size);
                        length += part;
                        if (bits.Over) return false;
                    } while (part == escape);
                    if (length == 0 || band + length > c.Bands) return false;
                    for (int end = band + length; band < end; band++) c.Book[at++] = (byte)book;
                }
            return true;
        }

        bool ReadScales(Channel c, int gain)
        {
            int scale = gain, place = 0, noise = gain - 90;
            bool firstNoise = true;
            for (int i = 0; i < c.Groups * c.Bands; i++)
            {
                int book = c.Book[i];
                if (book == 0) { c.Scale[i] = 0; continue; }
                if (book == IntensityMinus || book == IntensityPlus)
                {
                    place += AacBook.Scale.Read(ref bits) - 60;
                    if (place < -255 || place > 255) return false;
                    c.Scale[i] = (book == IntensityPlus ? 1 : -1) * (float)Math.Pow(2, -0.25 * place);
                }
                else if (book == NoiseBook)
                {
                    noise += firstNoise ? bits.Read(9) - 256 : AacBook.Scale.Read(ref bits) - 60;
                    firstNoise = false;
                    if (noise < -400 || noise > 400) return false;
                    c.Scale[i] = (float)Math.Pow(2, 0.25 * noise);
                }
                else
                {
                    scale += AacBook.Scale.Read(ref bits) - 60;
                    if (scale < 0 || scale > 255) return false;
                    c.Scale[i] = Gains[scale];
                }
            }
            return !bits.Over;
        }

        bool ReadFilters(Channel c)
        {
            bool isShort = c.Windows == Short;
            int windows = isShort ? 8 : 1;
            for (int w = 0; w < windows; w++)
            {
                int count = bits.Read(isShort ? 1 : 2);
                c.Filters[w] = count;
                if (count == 0) continue;
                int resolution = bits.Read(1) + 3;
                for (int f = 0; f < count; f++)
                {
                    var filter = c.Filter[w * 3 + f];
                    filter.Length = bits.Read(isShort ? 4 : 6);
                    filter.Order = bits.Read(isShort ? 3 : 5);
                    if (filter.Order > Noise.MaxOrder) return false;
                    if (filter.Order == 0) continue;
                    filter.Down = bits.Flag();
                    int size = resolution - bits.Read(1);
                    filter.Set(ref bits, size, resolution);
                }
            }
            return !bits.Over;
        }

        bool ReadSpectrum(Channel c)
        {
            var quantised = c.Quantised;
            var spectrum = c.Spectrum;
            Array.Clear(spectrum, 0, Frame);
            int at = 0, window = 0, last = c.Starts[c.Bands];
            for (int g = 0; g < c.Groups; g++)
            {
                for (int band = 0; band < c.Bands; band++, at++)
                {
                    int book = c.Book[at], from = c.Starts[band], width = c.Starts[band + 1] - from;
                    c.Seed[at] = random;
                    if (book == 0 || book > NoiseBook) continue;
                    for (int w = 0; w < c.InGroup[g]; w++)
                    {
                        int start = (window + w) * 128 + from;
                        if (book == NoiseBook) { MakeNoise(spectrum, start, width, c.Scale[at]); continue; }
                        if (bits.Over) return false;
                        ReadBand(book, quantised, start, width);
                        if (c.Pulses > 0) AddPulses(c, start, width);
                        float scale = c.Scale[at];
                        for (int i = start; i < start + width; i++)
                        {
                            int q = quantised[i];
                            if (q > 0) spectrum[i] = Powers[q] * scale;
                            else if (q < 0) spectrum[i] = -Powers[-q] * scale;
                        }
                    }
                }
                window += c.InGroup[g];
            }
            return !bits.Over;
        }

        void ReadBand(int book, int[] to, int start, int width)
        {
            var codes = AacBook.Spectrum[book];
            int end = start + width;
            if (book <= 4)
            {
                var four = book <= 2 ? SignedFour : Four;
                for (int i = start; i < end; i += 4)
                {
                    int v = four[codes.Read(ref bits)];
                    int a = (v & 15) - 1, b = (v >> 4 & 15) - 1, c = (v >> 8 & 15) - 1, d = (v >> 12) - 1;
                    if (book > 2)
                    {
                        if (a != 0 && bits.Flag()) a = -a;
                        if (b != 0 && bits.Flag()) b = -b;
                        if (c != 0 && bits.Flag()) c = -c;
                        if (d != 0 && bits.Flag()) d = -d;
                    }
                    to[i] = a; to[i + 1] = b; to[i + 2] = c; to[i + 3] = d;
                }
                return;
            }
            if (book <= 6)
            {
                for (int i = start; i < end; i += 2)
                {
                    int s = codes.Read(ref bits), a = s / 9;
                    to[i] = a - 4;
                    to[i + 1] = s - a * 9 - 4;
                }
                return;
            }
            int values = book <= 8 ? 8 : book <= 10 ? 13 : 17;
            for (int i = start; i < end; i += 2)
            {
                int s = codes.Read(ref bits), a = s / values, b = s - a * values;
                if (s != 0)
                {
                    bool minusA = a != 0 && bits.Flag(), minusB = b != 0 && bits.Flag();
                    if (a == 16) a = Large();
                    if (b == 16) b = Large();
                    if (minusA) a = -a;
                    if (minusB) b = -b;
                }
                to[i] = a;
                to[i + 1] = b;
            }
        }

        // a value of 16 and more in book 11: ones, a zero, and as many bits as there were ones and four more
        int Large()
        {
            int size = 4;
            while (size < 12 && bits.Flag()) size++;
            if (size == 12) bits.Skip(1);
            return (1 << size) + bits.Read(size);
        }

        static void AddPulses(Channel c, int start, int width)
        {
            for (int i = 0; i < c.Pulses; i++)
            {
                int at = c.PulseAt[i];
                if (at < start || at >= start + width) continue;
                int q = c.Quantised[at];
                q += q > 0 ? c.PulseHeight[i] : -c.PulseHeight[i];
                c.Quantised[at] = Math.Max(-8191, Math.Min(8191, q));
            }
        }

        // noise of a given strength in place of the sound's own
        void MakeNoise(float[] to, int start, int width, float strength)
        {
            float sum = 0;
            uint x = random;
            for (int i = start; i < start + width; i++)
            {
                x ^= x << 13; x ^= x >> 17; x ^= x << 5;
                float v = (int)x * (1f / 2147483648f);
                to[i] = v;
                sum += v * v;
            }
            random = x;
            if (sum <= 0) return;
            float scale = strength / (float)Math.Sqrt(sum);
            for (int i = start; i < start + width; i++) to[i] *= scale;
        }

        // middle / side bands become left / right, intensity bands of the right channel are made from the left one
        void Stereo(Channel l, Channel r, int middle)
        {
            int at = 0, window = 0;
            for (int g = 0; g < l.Groups; g++)
            {
                for (int band = 0; band < l.Bands; band++, at++)
                {
                    int from = l.Starts[band], width = l.Starts[band + 1] - from, book = r.Book[at];
                    bool both = l.Middle[at];
                    if (book >= IntensityMinus)
                    {
                        float share = r.Scale[at] * (middle == 1 && both ? -1 : 1);
                        for (int w = 0; w < l.InGroup[g]; w++)
                            for (int i = (window + w) * 128 + from, end = i + width; i < end; i++) r.Spectrum[i] = l.Spectrum[i] * share;
                    }
                    else if (both && book == NoiseBook && l.Book[at] == NoiseBook)
                    {
                        // the same noise on both sides
                        uint keep = random;
                        random = l.Seed[at];
                        for (int w = 0; w < l.InGroup[g]; w++) MakeNoise(r.Spectrum, (window + w) * 128 + from, width, r.Scale[at]);
                        random = keep;
                    }
                    else if (both && book < NoiseBook && l.Book[at] < NoiseBook)
                        for (int w = 0; w < l.InGroup[g]; w++)
                            for (int i = (window + w) * 128 + from, end = i + width; i < end; i++)
                            {
                                float m = l.Spectrum[i], s = r.Spectrum[i];
                                l.Spectrum[i] = m + s;
                                r.Spectrum[i] = m - s;
                            }
                }
                window += l.InGroup[g];
            }
        }

        // temporal noise shaping: a filter over the frequencies
        void Shape(Channel c)
        {
            if (!c.Filtered) return;
            bool isShort = c.Windows == Short;
            int windows = isShort ? 8 : 1, all = c.Starts.Length - 1, reach = Math.Min(c.Bands, (isShort ? AacBands.TnsShort : AacBands.TnsLong)[rateIndex]);
            for (int w = 0; w < windows; w++)
            {
                int bottom = all;
                for (int f = 0; f < c.Filters[w]; f++)
                {
                    var filter = c.Filter[w * 3 + f];
                    int top = bottom;
                    bottom = Math.Max(0, top - filter.Length);
                    if (filter.Order > 0) filter.Run(c.Spectrum, w * 128 + c.Starts[Math.Min(bottom, reach)], w * 128 + c.Starts[Math.Min(top, reach)]);
                }
            }
        }

        sealed class Noise
        {
            public const int MaxOrder = 20;   // (12 in this profile)
            public int Length, Order;
            public bool Down;
            readonly float[] a = new float[MaxOrder + 1], next = new float[MaxOrder + 1], past = new float[MaxOrder];

            public void Set(ref AacBits bits, int size, int resolution)
            {
                double plus = ((1 << (resolution - 1)) - 0.5) / (Math.PI / 2), minus = ((1 << (resolution - 1)) + 0.5) / (Math.PI / 2);
                a[0] = 1;
                for (int m = 1; m <= Order; m++)
                {
                    int q = bits.Read(size);
                    if (q >= 1 << (size - 1)) q -= 1 << size;
                    float k = (float)Math.Sin(q / (q >= 0 ? plus : minus));
                    for (int i = 1; i < m; i++) next[i] = a[i] + k * a[m - i];
                    for (int i = 1; i < m; i++) a[i] = next[i];
                    a[m] = k;
                }
            }

            public void Run(float[] x, int from, int to)
            {
                int step = Down ? -1 : 1, at = Down ? to - 1 : from, order = Order, count = to - from;
                Array.Clear(past, 0, order);
                int head = 0;
                for (int n = 0; n < count; n++, at += step)
                {
                    float y = x[at];
                    for (int i = 1, k = head; i <= order; i++)
                    {
                        if (--k < 0) k = order - 1;
                        y -= a[i] * past[k];
                    }
                    x[at] = y;
                    past[head] = y;
                    if (++head == order) head = 0;
                }
            }
        }

        sealed class Channel
        {
            public int Windows, Shape, LastShape, Bands, Groups, Pulses;
            public bool Present, Filtered;
            public int[] Starts;
            public readonly int[] InGroup = new int[8], PulseAt = new int[4], PulseHeight = new int[4], Filters = new int[8], Quantised = new int[Frame];
            public readonly byte[] Book = new byte[8 * 64];
            public readonly float[] Scale = new float[8 * 64];
            public readonly uint[] Seed = new uint[8 * 64];
            public readonly bool[] Middle = new bool[8 * 64];
            public readonly Noise[] Filter = new Noise[24];
            public readonly float[] Spectrum = new float[Frame], Tail = new float[Frame], Out = new float[Frame];
            readonly float[] half = new float[Frame];

            public Channel() { for (int i = 0; i < Filter.Length; i++) Filter[i] = new Noise(); }

            public void TakeWindows(Channel other)
            {
                Windows = other.Windows; Shape = other.Shape; Bands = other.Bands; Groups = other.Groups; Starts = other.Starts;
                for (int i = 0; i < 8; i++) InGroup[i] = other.InGroup[i];
            }

            // The transform gives 2048 values of which half are mirror images: with y the 1024 different ones, the first half is y[512..1023] and then the same
            // backwards and negative, the second half y[511..0] and y[0..511], both negative.
            public void Synthesise()
            {
                const int M = Frame, H = Frame / 2;
                float[] y = half, tail = Tail, o = Out;
                float[] rise = LongWindow[LastShape], fall = LongWindow[Shape];
                if (Windows != Short)
                {
                    AacTransform.Long.Run(Spectrum, 0, y);
                    if (Windows == Stop)
                    {
                        float[] steep = ShortWindow[LastShape];
                        for (int i = 0; i < 448; i++) o[i] = tail[i];
                        for (int i = 448; i < H; i++) o[i] = tail[i] + y[H + i] * steep[i - 448];
                        for (int i = H; i < 576; i++) o[i] = tail[i] - y[M + H - 1 - i] * steep[i - 448];
                        for (int i = 576; i < M; i++) o[i] = tail[i] - y[M + H - 1 - i];
                    }
                    else
                    {
                        for (int i = 0; i < H; i++) o[i] = tail[i] + y[H + i] * rise[i];
                        for (int i = H; i < M; i++) o[i] = tail[i] - y[M + H - 1 - i] * rise[i];
                    }
                    if (Windows == Start)
                    {
                        float[] steep = ShortWindow[Shape];
                        for (int i = 0; i < 448; i++) tail[i] = -y[H - 1 - i];
                        for (int i = 448; i < H; i++) tail[i] = -y[H - 1 - i] * steep[127 - (i - 448)];
                        for (int i = H; i < 576; i++) tail[i] = -y[i - H] * steep[127 - (i - 448)];
                        Array.Clear(tail, 576, M - 576);
                    }
                    else
                    {
                        for (int i = 0; i < H; i++) tail[i] = -y[H - 1 - i] * fall[M - 1 - i];
                        for (int i = H; i < M; i++) tail[i] = -y[i - H] * fall[M - 1 - i];
                    }
                }
                else
                {
                    Array.Copy(tail, 0, o, 0, M);
                    Array.Clear(tail, 0, M);
                    for (int w = 0; w < 8; w++)
                    {
                        float[] up = ShortWindow[w == 0 ? LastShape : Shape], down = ShortWindow[Shape];
                        AacTransform.Short.Run(Spectrum, w * 128, y);
                        int at = 448 + w * 128;
                        for (int i = 0; i < 64; i++) Add(o, tail, at + i, y[64 + i] * up[i]);
                        for (int i = 64; i < 128; i++) Add(o, tail, at + i, -y[191 - i] * up[i]);
                        for (int i = 0; i < 64; i++) Add(o, tail, at + 128 + i, -y[63 - i] * down[127 - i]);
                        for (int i = 64; i < 128; i++) Add(o, tail, at + 128 + i, -y[i - 64] * down[127 - i]);
                    }
                }
                LastShape = Shape;
            }

            static void Add(float[] now, float[] later, int at, float v)
            {
                if (at < Frame) now[at] += v;
                else later[at - Frame] += v;
            }
        }

        static readonly float[] Powers = MakePowers(), Gains = MakeGains();
        static readonly int[] SignedFour = MakeFour(0), Four = MakeFour(1);
        static readonly float[][] LongWindow = { Sine(1024), Kaiser(1024, 4) }, ShortWindow = { Sine(128), Kaiser(128, 6) };

        static float[] MakePowers()
        {
            var p = new float[8192];
            for (int i = 0; i < p.Length; i++) p[i] = (float)Math.Pow(i, 4.0 / 3);
            return p;
        }

        static float[] MakeGains()
        {
            var g = new float[256];
            for (int i = 0; i < g.Length; i++) g[i] = (float)Math.Pow(2, 0.25 * (i - 100));
            return g;
        }

        // the four values of a symbol of books 1 to 4, each one higher and in four bits
        static int[] MakeFour(int more)
        {
            var v = new int[81];
            for (int s = 0; s < 81; s++) v[s] = s / 27 + more | (s / 9 % 3 + more) << 4 | (s / 3 % 3 + more) << 8 | (s % 3 + more) << 12;
            return v;
        }

        static float[] Sine(int n)
        {
            var w = new float[n];
            for (int i = 0; i < n; i++) w[i] = (float)Math.Sin(Math.PI / (2 * n) * (i + 0.5));
            return w;
        }

        // Kaiser-Bessel derived window
        static float[] Kaiser(int n, double alpha)
        {
            var sums = new double[n + 1];
            double sum = 0;
            for (int i = 0; i <= n; i++)
            {
                double x = 2.0 * i / n - 1, arg = Math.PI * alpha * Math.Sqrt(Math.Max(0, 1 - x * x)) / 2, term = 1, bessel = 1;
                for (int k = 1; k < 60; k++) { term *= arg / k * (arg / k); bessel += term; }
                sums[i] = sum += bessel;
            }
            var w = new float[n];
            for (int i = 0; i < n; i++) w[i] = (float)Math.Sqrt(sums[i] / sums[n]);
            return w;
        }
    }

    /// <summary>The inverse transform: y[m] = scale * sum of X[k] cos(pi / M * (m + 1/2) * (k + 1/2)), through a complex Fourier transform of M / 2 points.
    /// Keeps working memory per thread.</summary>
    internal sealed class AacTransform
    {
        public static AacTransform Long => longOne ??= new AacTransform(1024);
        public static AacTransform Short => shortOne ??= new AacTransform(128);
        [ThreadStatic] static AacTransform longOne, shortOne;

        readonly int m, points;
        readonly float[] re, im, turnRe, turnIm, stepRe, stepIm;
        readonly int[] swap;

        AacTransform(int size)
        {
            m = size;
            points = size / 2;
            re = new float[points]; im = new float[points];
            turnRe = new float[points]; turnIm = new float[points];
            stepRe = new float[points]; stepIm = new float[points];
            swap = new int[points];
            double scale = Math.Sqrt(1.0 / size / 32768);   // (full scale is 32768 in AAC and 1 here); applied before and after
            for (int i = 0; i < points; i++)
            {
                double a = -Math.PI * (8 * i + 1) / (8 * size), b = -2 * Math.PI * i / points;
                turnRe[i] = (float)(Math.Cos(a) * scale); turnIm[i] = (float)(Math.Sin(a) * scale);
                stepRe[i] = (float)Math.Cos(b); stepIm[i] = (float)Math.Sin(b);
            }
            for (int i = 1; i < points; i++) swap[i] = swap[i >> 1] >> 1 | ((i & 1) != 0 ? points >> 1 : 0);
        }

        public void Run(float[] x, int start, float[] y)
        {
            float[] re = this.re, im = this.im, tr = turnRe, ti = turnIm;
            int n = points, last = start + m - 1;
            for (int i = 0; i < n; i++)
            {
                float a = x[start + 2 * i], b = x[last - 2 * i], c = tr[i], s = ti[i];
                int k = swap[i];
                re[k] = a * c - b * s;
                im[k] = a * s + b * c;
            }
            Fourier(re, im, n);
            for (int i = 0; i < n; i++)
            {
                float a = re[i], b = im[i], c = tr[i], s = ti[i];
                y[2 * i] = a * c - b * s;
                y[m - 1 - 2 * i] = -(a * s + b * c);
            }
        }

        // two steps of two at once (radix 4), after a single one when the number of steps is odd; the input is in swapped order
        void Fourier(float[] re, float[] im, int n)
        {
            float[] cr = stepRe, ci = stepIm;
            int size = 1, steps = 0;
            for (int k = n; k > 1; k >>= 1) steps++;
            if ((steps & 1) != 0)
            {
                for (int i = 0; i < n; i += 2)
                {
                    float a = re[i], b = im[i], c = re[i + 1], d = im[i + 1];
                    re[i] = a + c; im[i] = b + d; re[i + 1] = a - c; im[i + 1] = b - d;
                }
                size = 2;
            }
            for (; size < n; size *= 4)
            {
                int stride = n / (size * 4);
                for (int j = 0; j < size; j++)
                {
                    int t = j * stride;
                    float w1r = cr[t], w1i = ci[t], w2r = cr[2 * t], w2i = ci[2 * t], w3r = w1r * w2r - w1i * w2i, w3i = w1r * w2i + w1i * w2r;
                    for (int i0 = j; i0 < n; i0 += size * 4)
                    {
                        int i1 = i0 + size, i2 = i1 + size, i3 = i2 + size;
                        float ar = re[i0], ai = im[i0];
                        // in swapped order the second quarter holds the points two apart
                        float br = re[i1] * w2r - im[i1] * w2i, bi = re[i1] * w2i + im[i1] * w2r;
                        float dr = re[i2] * w1r - im[i2] * w1i, di = re[i2] * w1i + im[i2] * w1r;
                        float er = re[i3] * w3r - im[i3] * w3i, ei = re[i3] * w3i + im[i3] * w3r;
                        float pr = ar + br, pi = ai + bi, qr = ar - br, qi = ai - bi;
                        float sr = dr + er, si = di + ei, ur = dr - er, ui = di - ei;
                        re[i0] = pr + sr; im[i0] = pi + si;
                        re[i2] = pr - sr; im[i2] = pi - si;
                        re[i1] = qr + ui; im[i1] = qi - ur;
                        re[i3] = qr - ui; im[i3] = qi + ur;
                    }
                }
            }
        }
    }
}
