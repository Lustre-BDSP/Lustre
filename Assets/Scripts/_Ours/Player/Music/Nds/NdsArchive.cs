// Music of the Nintendo DS games: the game copy (.nds) and the sound archive in it (SDAT with sequences, instruments, waves and streams). Owned code, from
// what is publicly known of the formats. Read-only; every count and offset is checked before it is used.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PcMusic
{
    /// <summary>A piece of an open file, read in small parts.</summary>
    internal sealed class NdsPart
    {
        readonly Stream file;
        public readonly long Start, Length;
        public NdsPart(Stream file, long start, long length)
        {
            if (start < 0 || length < 0 || start + length > file.Length) throw Broken("a part lies outside the file");
            this.file = file; Start = start; Length = length;
        }
        public static InvalidDataException Broken(string what) => new InvalidDataException("This DS game copy is damaged or incomplete: " + what + ".");
        public NdsPart Sub(long at, long length)
        {
            if (at < 0 || length < 0 || at + length > Length) throw Broken("a part lies outside its archive");
            return new NdsPart(file, Start + at, length);
        }
        public byte[] Bytes(long at, long length)
        {
            if (at < 0 || length < 0 || at + length > Length || length > 64 << 20) throw Broken("a table lies outside its archive");
            var b = new byte[length];
            Into(b, at, b.Length);
            return b;
        }
        public void Into(byte[] b, long at, int length)
        {
            if (at < 0 || length < 0 || at + length > Length) throw Broken("a part lies outside its archive");
            file.Position = Start + at;
            int n = 0;
            while (n < length) { int r = file.Read(b, n, length - n); if (r <= 0) throw Broken("the file ends too early"); n += r; }
        }
        public byte[] All() => Bytes(0, Length);
    }

    /// <summary>The files of a DS game copy, by name.</summary>
    internal sealed class NdsRom
    {
        public readonly string Code;
        /// <summary>The game's main program.</summary>
        public readonly NdsPart Program;
        public readonly Dictionary<string, NdsPart> Files = new Dictionary<string, NdsPart>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The game code (4 letters) of a DS game copy, or null when it is none.</summary>
        public static string ReadCode(Stream s)
        {
            if (s.Length < 0x8000) return null;
            var h = new NdsPart(s, 0, 0x200).All();
            uint names = BitConverter.ToUInt32(h, 0x40), namesLength = BitConverter.ToUInt32(h, 0x44), table = BitConverter.ToUInt32(h, 0x48), tableLength = BitConverter.ToUInt32(h, 0x4C);
            if (names < 0x200 || table < 0x200 || (long)names + namesLength > s.Length || (long)table + tableLength > s.Length || namesLength < 8 || tableLength < 8) return null;
            // checksum of the header, as the console itself checks it
            int crc = 0xFFFF;
            for (int i = 0; i < 0x15E; i++) { crc ^= h[i]; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xA001 : crc >> 1; }
            if (crc != BitConverter.ToUInt16(h, 0x15E)) return null;
            for (int i = 0; i < 4; i++) if (!(h[12 + i] >= '0' && h[12 + i] <= '9' || h[12 + i] >= 'A' && h[12 + i] <= 'Z')) return null;
            return Encoding.ASCII.GetString(h, 12, 4);
        }

        public NdsRom(Stream s)
        {
            Code = ReadCode(s) ?? throw new InvalidDataException("This is not a Nintendo DS game copy (.nds), or it is damaged.");
            var h = new NdsPart(s, 0, 0x200).All();
            Program = new NdsPart(s, BitConverter.ToUInt32(h, 0x20), BitConverter.ToUInt32(h, 0x2C));
            var names = new NdsPart(s, BitConverter.ToUInt32(h, 0x40), BitConverter.ToUInt32(h, 0x44)).All();
            var table = new NdsPart(s, BitConverter.ToUInt32(h, 0x48), BitConverter.ToUInt32(h, 0x4C)).All();
            int folders = BitConverter.ToUInt16(names, 6), seen = 0;
            if (folders < 1 || folders > 4096 || folders * 8 > names.Length) throw NdsPart.Broken("its list of folders cannot be read");
            var open = new Stack<(int, string)>();
            open.Push((0, ""));
            while (open.Count > 0)
            {
                var (folder, path) = open.Pop();
                if (++seen > folders) throw NdsPart.Broken("its folders contain each other");
                long at = BitConverter.ToUInt32(names, folder * 8);
                int file = BitConverter.ToUInt16(names, folder * 8 + 4);
                while (true)
                {
                    if (at >= names.Length) throw NdsPart.Broken("its list of names ends too early");
                    int n = names[at++], length = n & 127;
                    if (n == 0) break;
                    if (at + length + (n >= 128 ? 2 : 0) > names.Length) throw NdsPart.Broken("its list of names ends too early");
                    string name = path + Encoding.ASCII.GetString(names, (int)at, length);
                    at += length;
                    if (n >= 128)
                    {
                        int to = BitConverter.ToUInt16(names, (int)at) & 0xFFF;
                        at += 2;
                        if (to >= folders) throw NdsPart.Broken("a folder is missing");
                        open.Push((to, name + "/"));
                        continue;
                    }
                    if (file * 8 + 8 <= table.Length)
                    {
                        long a = BitConverter.ToUInt32(table, file * 8), b = BitConverter.ToUInt32(table, file * 8 + 4);
                        if (b > a && b <= s.Length) Files[name] = new NdsPart(s, a, b - a);
                    }
                    file++;
                }
            }
        }
    }

    /// <summary>A wave as the game has it.</summary>
    internal struct NdsRawWave
    {
        public const int Pcm8 = 0, Pcm16 = 1, Adpcm = 2;
        public int Kind, Timer, LoopStart, Length;   // the last two in samples
        public bool Loops;
        public byte[] Data;
    }

    /// <summary>A sound archive.</summary>
    internal sealed class NdsArchive
    {
        const int Sequences = 0, Banks = 2, WaveArchives = 3, Players = 4, Streams = 7;
        readonly NdsPart all;
        readonly byte[] info, files, symbols;
        readonly uint[][] records = new uint[8][];
        readonly Dictionary<int, WaveArchive> waves = new Dictionary<int, WaveArchive>();

        sealed class WaveArchive { public NdsPart Data; public uint[] At; }

        static uint U32(byte[] b, long at) => at >= 0 && at + 4 <= b.Length ? BitConverter.ToUInt32(b, (int)at) : throw NdsPart.Broken("a table of the sound archive ends too early");
        static int U16(byte[] b, long at) => at >= 0 && at + 2 <= b.Length ? BitConverter.ToUInt16(b, (int)at) : throw NdsPart.Broken("a table of the sound archive ends too early");
        static int U8(byte[] b, long at) => at >= 0 && at < b.Length ? b[at] : throw NdsPart.Broken("a table of the sound archive ends too early");

        public NdsArchive(NdsPart all)
        {
            this.all = all;
            var h = all.Bytes(0, 0x40);
            if (Encoding.ASCII.GetString(h, 0, 4) != "SDAT") throw NdsPart.Broken("its sound archive cannot be read");
            if (U32(h, 0x10) != 0) symbols = all.Bytes(U32(h, 0x10), U32(h, 0x14));
            info = all.Bytes(U32(h, 0x18), U32(h, 0x1C));
            files = all.Bytes(U32(h, 0x20), U32(h, 0x24));
            for (int k = 0; k < 8; k++) records[k] = Table(info, U32(info, 8 + 4 * k), 4);
        }

        static uint[] Table(byte[] b, uint at, int size)
        {
            uint n = U32(b, at);
            if (n > 65536 || at + 4 + (long)n * size > b.Length) throw NdsPart.Broken("a list in the sound archive is too long");
            var t = new uint[n];
            for (int i = 0; i < t.Length; i++) t[i] = U32(b, at + 4 + (long)i * size);
            return t;
        }

        NdsPart File(uint id)
        {
            if (id >= U32(files, 8)) throw NdsPart.Broken("a sound file is missing");
            return all.Sub(U32(files, 12 + 16L * id), U32(files, 16 + 16L * id));
        }

        /// <summary>Names of the sequences (null where there is none).</summary>
        public string[] SequenceNames() => Names(Sequences);
        public string[] StreamNames() => Names(Streams);

        string[] Names(int kind)
        {
            var names = new string[records[kind].Length];
            if (symbols == null || U32(symbols, 8 + 4 * kind) == 0) return names;
            var t = Table(symbols, U32(symbols, 8 + 4 * kind), 4);
            for (int i = 0; i < names.Length && i < t.Length; i++)
            {
                if (t[i] == 0 || t[i] >= symbols.Length) continue;
                int e = (int)t[i];
                while (e < symbols.Length && symbols[e] != 0 && e - t[i] < 100) e++;
                names[i] = Encoding.ASCII.GetString(symbols, (int)t[i], e - (int)t[i]);
            }
            return names;
        }

        public bool Has(int sequence) => (uint)sequence < (uint)records[Sequences].Length && records[Sequences][sequence] != 0;

        /// <summary>A sequence with all entries of its instruments. Their waves stay in the archive: <paramref name="source"/> numbers them (see Wave), the song's
        /// Waves have only the timing's side.</summary>
        public NdsSong Song(int sequence, out List<(int archive, int wave)> source)
        {
            if (!Has(sequence)) throw NdsPart.Broken("a piece of music is missing");
            long r = records[Sequences][sequence];
            var song = new NdsSong { Volume = Math.Min(127, U8(info, r + 6)), Priority = U8(info, r + 7) };
            int player = U8(info, r + 9), bank = U16(info, r + 4);
            if (player < records[Players].Length && records[Players][player] != 0)
            {
                int mask = U16(info, records[Players][player] + 2);
                if (mask != 0) song.Channels = mask;
            }
            var f = File(U32(info, r) & 0xFFFF).All();
            if (f.Length < 0x1C || Encoding.ASCII.GetString(f, 0, 4) != "SSEQ") throw NdsPart.Broken("a piece of music cannot be read");
            uint from = U32(f, 0x18);
            if (from < 0x1C || from > f.Length) throw NdsPart.Broken("a piece of music cannot be read");
            song.Sequence = new byte[f.Length - from];
            Array.Copy(f, from, song.Sequence, 0, song.Sequence.Length);

            source = new List<(int, int)>();
            var regions = new List<NdsRegion>();
            if (bank < records[Banks].Length && records[Banks][bank] != 0)
            {
                long b = records[Banks][bank];
                var arcs = new int[4];
                for (int i = 0; i < 4; i++) arcs[i] = U16(info, b + 4 + 2 * i);
                Bank(File(U32(info, b) & 0xFFFF).All(), arcs, regions, source);
            }
            song.Regions = regions.ToArray();
            song.Waves = new NdsVoiceWave[source.Count];
            for (int i = 0; i < source.Count; i++)
            {
                var w = Head(source[i].archive, source[i].wave, out _, out _);
                song.Waves[i] = new NdsVoiceWave { Length = w.Length, LoopStart = w.LoopStart, Loops = w.Loops, Timer = w.Timer };
            }
            return song;
        }

        void Bank(byte[] b, int[] arcs, List<NdsRegion> regions, List<(int, int)> source)
        {
            if (b.Length < 0x3C || Encoding.ASCII.GetString(b, 0, 4) != "SBNK") throw NdsPart.Broken("the instruments of a piece cannot be read");
            uint count = U32(b, 0x38);
            if (count > 32768 || 0x3C + count * 4L > b.Length) throw NdsPart.Broken("the instruments of a piece cannot be read");
            var known = new Dictionary<(int, int), int>();
            void Add(int program, int low, int high, int type, long at)
            {
                if (low > high) return;
                var g = new NdsRegion { Program = (ushort)program, Low = (byte)low, High = (byte)Math.Min(high, 127) };
                if (type >= 1 && type <= 3)
                {
                    int wave = U16(b, at), arc = U16(b, at + 2);
                    g.Root = (byte)U8(b, at + 4); g.Attack = (byte)U8(b, at + 5); g.Decay = (byte)U8(b, at + 6); g.Sustain = (byte)U8(b, at + 7);
                    g.Release = (byte)U8(b, at + 8); g.Pan = (byte)U8(b, at + 9);
                    g.Type = (byte)type; g.Source = wave & 7;
                    if (type == NdsRegion.Wave)
                    {
                        g.Source = 0;
                        if (arc > 3 || !HasWave(arcs[arc], wave)) g.Type = NdsRegion.None;
                        else
                        {
                            var key = (arcs[arc], wave);
                            if (!known.TryGetValue(key, out int n)) { known[key] = n = source.Count; source.Add(key); }
                            g.Source = n;
                        }
                    }
                }
                regions.Add(g);
            }
            for (int p = 0; p < count; p++)
            {
                int type = U8(b, 0x3C + p * 4);
                long at = U32(b, 0x3C + p * 4) >> 8 & 0xFFFF;
                if (type == 0 || at == 0) continue;
                if (type < 16) Add(p, 0, 127, type, at);
                else if (type == 16)
                {
                    int low = U8(b, at), high = U8(b, at + 1);
                    for (int k = low; k <= high && k < 128; k++) Add(p, k, k, U16(b, at + 2 + 12 * (k - low)), at + 4 + 12 * (k - low));
                }
                else if (type == 17)
                {
                    int low = 0;
                    for (int k = 0; k < 8; k++)
                    {
                        int high = U8(b, at + k);
                        if (high == 0) break;
                        Add(p, low, high, U16(b, at + 8 + 12 * k), at + 10 + 12 * k);
                        low = high + 1;
                    }
                }
            }
        }

        WaveArchive Waves(int archive)
        {
            if (waves.TryGetValue(archive, out var a)) return a;
            a = null;
            if (archive < records[WaveArchives].Length && records[WaveArchives][archive] != 0)
            {
                var f = File(U32(info, records[WaveArchives][archive]) & 0xFFFFFF);
                var h = f.Bytes(0, 0x3C);
                uint n = U32(h, 0x38);
                if (Encoding.ASCII.GetString(h, 0, 4) == "SWAR" && n <= 65536)
                {
                    var t = f.Bytes(0x38, 4 + 4L * n);
                    a = new WaveArchive { Data = f, At = Table(t, 0, 4) };
                }
            }
            if (waves.Count > 64) waves.Clear();
            return waves[archive] = a;
        }

        bool HasWave(int archive, int wave)
        {
            var a = Waves(archive);
            if (a == null || wave >= a.At.Length || a.At[wave] < 0x3C || a.At[wave] + 12L > a.Data.Length) return false;
            return Head(archive, wave, out _, out _).Length > 0;
        }

        NdsRawWave Head(int archive, int wave, out NdsPart data, out long at)
        {
            var a = Waves(archive);
            data = a.Data; at = a.At[wave] + 12L;
            var h = a.Data.Bytes(a.At[wave], 12);
            var w = new NdsRawWave { Kind = h[0], Loops = h[1] != 0, Timer = U16(h, 4) };
            int rate = U16(h, 2);
            if (w.Timer == 0 && rate > 0) w.Timer = 16756991 / rate;
            // lengths are in words of 4 bytes
            long loop = U16(h, 6), words = Math.Min(loop + U32(h, 8), (a.Data.Length - at) / 4);
            if (w.Kind > 2 || w.Timer < 16 || words <= 0) return w;
            int each = w.Kind == NdsRawWave.Pcm8 ? 4 : w.Kind == NdsRawWave.Pcm16 ? 2 : 8, skip = w.Kind == NdsRawWave.Adpcm ? 1 : 0;
            w.Length = (int)Math.Max(0, (words - skip) * each);
            w.LoopStart = (int)Math.Max(0, (loop - skip) * each);
            if (w.LoopStart >= w.Length) { w.Loops = false; w.LoopStart = 0; }
            if (!w.Loops) w.LoopStart = 0;
            return w;
        }

        public NdsRawWave Wave(int archive, int wave)
        {
            var w = Head(archive, wave, out var data, out long at);
            w.Data = data.Bytes(at, w.Kind == NdsRawWave.Pcm8 ? w.Length : w.Kind == NdsRawWave.Pcm16 ? w.Length * 2L : 4 + w.Length / 2);
            return w;
        }

        public int StreamCount => records[Streams].Length;
        /// <summary>A streamed piece (STRM) as it lies in the archive.</summary>
        public NdsPart Stream(int n) => records[Streams][n] == 0 ? null : File(U32(info, records[Streams][n]) & 0xFFFFFF);
    }

    /// <summary>IMA ADPCM as the DS decodes it, and the two plain kinds of waves.</summary>
    internal static class NdsWaves
    {
        static readonly short[] Steps =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253,
            279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660,
            4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767,
        };

        /// <summary>Decodes `count` samples of data at `at` (with its 4 byte head: first value, first step) to -1..1.</summary>
        public static void Adpcm(byte[] data, int at, float[] to, int first, int count)
        {
            int value = BitConverter.ToInt16(data, at), index = Math.Min((int)data[at + 2], 88);
            at += 4;
            for (int i = 0; i < count; i++)
            {
                int n = (i & 1) == 0 ? data[at] & 15 : data[at++] >> 4, step = Steps[index], d = step >> 3;
                if ((n & 1) != 0) d += step >> 2;
                if ((n & 2) != 0) d += step >> 1;
                if ((n & 4) != 0) d += step;
                value = (n & 8) == 0 ? Math.Min(value + d, 32767) : Math.Max(value - d, -32767);
                index += (n & 7) < 4 ? -1 : ((n & 7) - 3) * 2;
                index = index < 0 ? 0 : index > 88 ? 88 : index;
                to[first + i] = value * (1f / 32768);
            }
        }

        /// <summary>Puts a wave at `first` of `to`, and behind it 2 x Pad samples that go on with its loop (or stay silent).</summary>
        public static void Decode(in NdsRawWave w, float[] to, int first)
        {
            if (w.Kind == NdsRawWave.Adpcm) Adpcm(w.Data, 0, to, first, w.Length);
            else if (w.Kind == NdsRawWave.Pcm16) for (int i = 0; i < w.Length; i++) to[first + i] = BitConverter.ToInt16(w.Data, 2 * i) * (1f / 32768);
            else for (int i = 0; i < w.Length; i++) to[first + i] = (sbyte)w.Data[i] * (1f / 128);
            if (w.Loops) for (int i = 0; i < 2 * NdsSong.Pad; i++) to[first + w.Length + i] = to[first + w.LoopStart + i % (w.Length - w.LoopStart)];
        }
    }
}
