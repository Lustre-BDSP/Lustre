// Plays the streams (.bcstm) and waves (.bcwav) of 3DS games: 4-bit DSP and IMA ADPCM and plain samples, with their loop. Owned code.
//
// A stream lies in blocks: one block of each channel after the other. A block is read at once and decoded in small pieces as the samples are asked for, so
// that no call takes much longer than another. What the decoder needs to go on at the loop's start is noted when it passes there for the first time.
using System;
using System.Collections.Generic;
using System.IO;

namespace PcMusic
{
    public sealed class CtrStream : ITrackReader
    {
        const int Pcm8 = 0, Pcm16 = 1, Dsp = 2, Ima = 3;
        const int Piece = 14 * 64, MaxChannels = 16;

        readonly Stream stream;
        int codec, coded, blocks, blockFrames;
        long blockBytes, stride, frames, loopStart = -1;
        long[] origin, lastPlace;

        // per channel
        short[][] coefficients;
        int[] older, newer;              // DSP: the two samples before; IMA: step index and last value
        int[] firstOlder, firstNewer, loopOlder, loopNewer;
        float[] toLeft, toRight;

        byte[][] raw;
        float[] piece;
        int block = -1, nextPiece, pieceAt, pieceCount;
        long at;
        bool loopNoted;

        public int Rate { get; private set; }
        public int Channels { get; private set; }
        public long Frames => frames;
        public bool Loops => loopStart >= 0;
        internal long LoopStart => loopStart;

        public static CtrStream Open(string file)
        {
            var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1);
            try { return new CtrStream(s); }
            catch { s.Dispose(); throw; }
        }

        /// <summary>Plays from an open stream and closes it at the end.</summary>
        public CtrStream(Stream stream)
        {
            this.stream = stream;
            var h = new byte[0x40];
            stream.Position = 0;
            if (AacTrack.ReadSome(stream, h, 0, h.Length) < h.Length || h[4] != 0xFF || h[5] != 0xFE) throw new InvalidDataException("This is not a sound of a 3DS game.");
            bool wave = h[0] == 'C' && h[1] == 'W' && h[2] == 'A' && h[3] == 'V';
            if (!wave && !(h[0] == 'C' && h[1] == 'S' && h[2] == 'T' && h[3] == 'M')) throw new InvalidDataException("This is not a sound of a 3DS game.");
            long info = -1, data = -1;
            int infoSize = 0, parts = h[0x10] | h[0x11] << 8;
            for (int i = 0; i < parts && i < 3; i++)
            {
                int type = h[0x14 + i * 12] | h[0x15 + i * 12] << 8;
                long place = U32(h, 0x18 + i * 12), size = U32(h, 0x1C + i * 12);
                if (type == (wave ? 0x7000 : 0x4000)) { info = place; infoSize = (int)Math.Min(size, 1 << 20); }
                else if (type == (wave ? 0x7001 : 0x4002)) data = place;
            }
            if (info < 0 || data < 0 || infoSize < 0x40 || info > stream.Length - infoSize || data > stream.Length - 8) throw Broken();
            var b = new byte[infoSize - 8];   // the block's name and size left out: all places in it count from there
            stream.Position = info + 8;
            if (AacTrack.ReadSome(stream, b, 0, b.Length) < b.Length) throw Broken();
            if (wave) ReadWave(b, data + 8); else ReadStream(b, data + 8);
            if (Channels == 0) Speakers(null);
            Check();
            older = new int[coded]; newer = new int[coded]; loopOlder = new int[coded]; loopNewer = new int[coded];
            raw = new byte[coded][];
            for (int c = 0; c < coded; c++) raw[c] = new byte[blockBytes];
            piece = new float[Piece * Channels];
            Restart();
        }

        void ReadStream(byte[] b, long data)
        {
            int info = Ref(b, 0), tracks = Ref(b, 8), channels = Ref(b, 16);
            if (info < 0 || channels < 0) throw Broken();
            Need(b, info, 0x38);
            codec = b[info];
            bool loops = b[info + 1] != 0;
            coded = b[info + 2];
            Rate = (int)Math.Min(U32(b, info + 4), int.MaxValue);
            long loop = U32(b, info + 8);
            frames = U32(b, info + 12);
            blocks = (int)Math.Min(U32(b, info + 16), int.MaxValue);
            blockBytes = U32(b, info + 20);
            blockFrames = (int)Math.Min(U32(b, info + 24), int.MaxValue);
            long lastPadded = U32(b, info + 36);
            long first = Place(b, info + 48);
            if (loops) loopStart = loop;
            if (coded < 1 || coded > MaxChannels) throw Broken();
            stride = blockBytes * coded;
            origin = new long[coded]; lastPlace = new long[coded];
            // (places in the stream's description count from the data block's own start)
            for (int c = 0; c < coded; c++)
            {
                origin[c] = data + first + c * blockBytes;
                lastPlace[c] = data + first + (blocks - 1L) * stride + c * lastPadded;
            }
            ReadStates(b, channels, true);
            if (tracks >= 0) Speakers(ReadTracks(b, tracks));
        }

        void ReadWave(byte[] b, long data)
        {
            Need(b, 0, 0x18);
            codec = b[0];
            bool loops = b[1] != 0;
            Rate = (int)Math.Min(U32(b, 4), int.MaxValue);
            if (loops) loopStart = U32(b, 8);
            frames = U32(b, 12);
            Need(b, 20, 4);
            long count = U32(b, 20);
            if (count < 1 || count > MaxChannels) throw Broken();
            coded = (int)count;
            blockFrames = 14336;
            blockBytes = stride = codec == Pcm8 ? blockFrames : codec == Pcm16 ? blockFrames * 2 : codec == Dsp ? blockFrames / 14 * 8 : blockFrames / 2;
            blocks = (int)Math.Min((frames + blockFrames - 1) / blockFrames, int.MaxValue);
            origin = new long[coded]; lastPlace = new long[coded];
            for (int c = 0; c < coded; c++)
            {
                int info = Ref(b, 24 + c * 8, 20);
                if (info < 0) throw Broken();
                origin[c] = data + Place(b, info);
                lastPlace[c] = origin[c] + (blocks - 1L) * stride;
            }
            ReadStates(b, 20, false);
        }

        // where each channel's decoder starts
        void ReadStates(byte[] b, int table, bool nested)
        {
            Need(b, table, 4);
            if (U32(b, table) < coded) throw Broken();
            firstOlder = new int[coded]; firstNewer = new int[coded];
            coefficients = new short[coded][];
            for (int c = 0; c < coded; c++)
            {
                if (codec != Dsp && codec != Ima) continue;
                int info = Ref(b, table + 4 + c * 8, table), state = info < 0 ? -1 : Ref(b, info + (nested ? 0 : 8), info);
                if (state < 0) throw Broken();
                if (codec == Dsp)
                {
                    Need(b, state, 38);
                    var k = coefficients[c] = new short[16];
                    for (int i = 0; i < 16; i++) k[i] = S16(b, state + i * 2);
                    firstNewer[c] = S16(b, state + 34);
                    firstOlder[c] = S16(b, state + 36);
                }
                else
                {
                    Need(b, state, 4);
                    firstNewer[c] = S16(b, state);
                    firstOlder[c] = Math.Min(88, (int)b[state + 2]);
                }
            }
        }

        // tracks: which channels, how loud, where
        static List<(int volume, int pan, int[] channels)> ReadTracks(byte[] b, int table)
        {
            Need(b, table, 4);
            long count = U32(b, table);
            if (count > 8) throw Broken();
            var list = new List<(int, int, int[])>();
            for (int i = 0; i < count; i++)
            {
                int info = Ref(b, table + 4 + i * 8, table), channels = info < 0 ? -1 : Ref(b, info + 4, info);
                if (channels < 0) throw Broken();
                Need(b, channels, 4);
                long n = U32(b, channels);
                if (n > MaxChannels) throw Broken();
                Need(b, channels, 4 + (int)n);
                var which = new int[n];
                for (int k = 0; k < n; k++) which[k] = b[channels + 4 + k];
                list.Add((b[info], b[info + 1], which));
            }
            return list;
        }

        void Speakers(List<(int volume, int pan, int[] channels)> tracks)
        {
            toLeft = new float[coded];
            toRight = new float[coded];
            Channels = coded == 1 ? 1 : 2;
            if (tracks == null || tracks.Count == 0)
            {
                tracks = new List<(int, int, int[])>();
                for (int c = 0; c < coded; c += 2) tracks.Add((127, 64, c + 1 < coded ? new[] { c, c + 1 } : new[] { c }));
            }
            foreach (var (volume, pan, channels) in tracks)
            {
                float loud = Math.Min(volume, 127) / 127f, right = Math.Min(pan, 127) <= 64 ? pan / 64f : 1, left = pan >= 64 ? (127 - Math.Min(pan, 127)) / 63f : 1;
                for (int k = 0; k < channels.Length; k++)
                {
                    int c = channels[k];
                    if (c >= coded) throw Broken();
                    if (channels.Length == 1 || k % 2 == 0) toLeft[c] += loud * left;
                    if (channels.Length == 1 || k % 2 == 1) toRight[c] += loud * right;
                }
            }
        }

        void Check()
        {
            if (codec > Ima) throw new InvalidDataException("This sound has a coding that Lustre does not know.");
            if (Rate < 1000 || Rate > 192000 || frames < 1 || blocks < 1 || blockFrames < 1 || blockFrames > 1 << 20 || blockBytes < 1 || blockBytes > 1 << 21) throw Broken();
            long needed = codec == Pcm8 ? blockFrames : codec == Pcm16 ? blockFrames * 2L : codec == Dsp ? (blockFrames + 13L) / 14 * 8 : (blockFrames + 1L) / 2;
            if (needed > blockBytes || codec == Dsp && blockFrames % 14 != 0 || codec == Ima && blockFrames % 2 != 0) throw Broken();
            if (frames > (long)blocks * blockFrames || frames <= (blocks - 1L) * blockFrames || loopStart >= frames) throw Broken();
            // (the last block lies behind all others; a sound of one block has only that one)
            for (int c = 0; c < coded; c++)
                if (lastPlace[c] + Bytes((int)(frames - (blocks - 1L) * blockFrames)) > stream.Length) throw new InvalidDataException("This sound is cut off.");
        }

        int Bytes(int count) => codec == Pcm8 ? count : codec == Pcm16 ? count * 2 : codec == Dsp ? count / 14 * 8 + (count % 14 == 0 ? 0 : 1 + (count % 14 + 1) / 2) : (count + 1) / 2;

        public void Restart()
        {
            Array.Copy(firstOlder, older, coded);
            Array.Copy(firstNewer, newer, coded);
            block = -1;
            at = 0;
            pieceAt = pieceCount = nextPiece = 0;
        }

        public int Read(float[] buffer, int count)
        {
            int done = 0, channels = Channels;
            while (done < count)
            {
                if (at >= frames)
                {
                    if (loopStart < 0) break;
                    Array.Copy(loopOlder, older, coded);
                    Array.Copy(loopNewer, newer, coded);
                    at = loopStart;
                    int inside = (int)(loopStart % blockFrames);
                    Load((int)(loopStart / blockFrames));
                    nextPiece = inside / Piece;
                    Decode();
                    pieceAt = inside % Piece;
                }
                if (pieceAt >= pieceCount) Decode();
                int n = (int)Math.Min(Math.Min(count - done, pieceCount - pieceAt), frames - at);
                Array.Copy(piece, pieceAt * channels, buffer, done * channels, n * channels);
                pieceAt += n;
                at += n;
                done += n;
            }
            return done;
        }

        void Load(int number)
        {
            if (number == block) return;
            block = number;
            int bytes = Bytes(number == blocks - 1 ? (int)(frames - (blocks - 1L) * blockFrames) : blockFrames);
            for (int c = 0; c < coded; c++)
            {
                int got = 0;
                try
                {
                    stream.Position = number == blocks - 1 ? lastPlace[c] : origin[c] + number * stride;
                    got = AacTrack.ReadSome(stream, raw[c], 0, bytes);
                }
                catch (IOException) { }
                if (got < bytes) Array.Clear(raw[c], got, bytes - got);
            }
        }

        // the next piece of the block, or the first of the next block
        void Decode()
        {
            if (block < 0 || nextPiece * Piece >= blockFrames) { Load(block + 1); nextPiece = 0; }
            long first = (long)block * blockFrames + nextPiece * Piece;
            int count = (int)Math.Min(Math.Min(Piece, blockFrames - nextPiece * Piece), frames - first);
            if (!loopNoted && loopStart >= first && loopStart < first + count)
            {
                Array.Copy(older, loopOlder, coded);
                Array.Copy(newer, loopNewer, coded);
                loopNoted = true;
            }
            Array.Clear(piece, 0, count * Channels);
            for (int c = 0; c < coded; c++)
                switch (codec)
                {
                    case Dsp: DecodeDsp(c, nextPiece * (Piece / 14 * 8), count); break;
                    case Ima: DecodeIma(c, nextPiece * (Piece / 2), count); break;
                    case Pcm16:
                        for (int i = 0, p = nextPiece * Piece * 2; i < count; i++, p += 2) Put(c, i, S16(raw[c], p));
                        break;
                    default:
                        for (int i = 0, p = nextPiece * Piece; i < count; i++, p++) Put(c, i, (sbyte)raw[c][p] << 8);
                        break;
                }
            nextPiece++;
            pieceAt = 0;
            pieceCount = count;
        }

        void Put(int c, int i, int value)
        {
            if (Channels == 1) piece[i] += value * (1 / 32768f);
            else
            {
                piece[2 * i] += value * toLeft[c] * (1 / 32768f);
                piece[2 * i + 1] += value * toRight[c] * (1 / 32768f);
            }
        }

        void DecodeDsp(int c, int from, int count)
        {
            var data = raw[c];
            var k = coefficients[c];
            var to = piece;
            int one = newer[c], two = older[c], channels = Channels;
            float left = channels == 1 ? 1 / 32768f : toLeft[c] / 32768f, right = toRight[c] / 32768f;
            for (int i = 0; i < count;)
            {
                int head = data[from++], shift = (head & 15) + 11, pair = (head >> 4 & 7) * 2, a = k[pair], b = k[pair + 1];
                int end = Math.Min(count, i + 14);
                for (int n = 0; i < end; i++, n++)
                {
                    int bits = (n & 1) == 0 ? data[from] >> 4 : data[from++] & 15;
                    int v = (((bits ^ 8) - 8 << shift) + 1024 + a * one + b * two) >> 11;
                    if (v > 32767) v = 32767; else if (v < -32768) v = -32768;
                    two = one;
                    one = v;
                    if (channels == 1) to[i] += v * left;
                    else { to[2 * i] += v * left; to[2 * i + 1] += v * right; }
                }
            }
            newer[c] = one;
            older[c] = two;
        }

        void DecodeIma(int c, int from, int count)
        {
            var data = raw[c];
            int value = newer[c], index = older[c];
            for (int i = 0; i < count; i++)
            {
                int bits = (i & 1) == 0 ? data[from] & 15 : data[from++] >> 4, step = Steps[index];
                int change = step >> 3;
                if ((bits & 1) != 0) change += step >> 2;
                if ((bits & 2) != 0) change += step >> 1;
                if ((bits & 4) != 0) change += step;
                value = Math.Max(-32768, Math.Min(32767, (bits & 8) != 0 ? value - change : value + change));
                index = Math.Max(0, Math.Min(88, index + ((bits & 4) != 0 ? ((bits & 3) + 1) * 2 : -1)));
                Put(c, i, value);
            }
            newer[c] = value;
            older[c] = index;
        }

        // the 89 steps of IMA ADPCM, each a tenth more than the one before
        static readonly int[] Steps =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449,
            494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493,
            10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767,
        };

        // a reference: type and place, counted from `origin`; -1 when there is none
        static int Ref(byte[] b, int at, int origin = 0)
        {
            Need(b, at, 8);
            long to = (int)U32(b, at + 4);
            if (to == -1) return -1;
            to += origin;
            if (to < 0 || to >= b.Length) throw Broken();
            return (int)to;
        }
        // a reference to samples: they lie in the data block, not in this one
        static long Place(byte[] b, int at)
        {
            Need(b, at, 8);
            uint to = U32(b, at + 4);
            return to != uint.MaxValue ? to : throw Broken();
        }
        static void Need(byte[] b, int at, int count) { if (at < 0 || at > b.Length - count) throw Broken(); }
        static uint U32(byte[] b, int at) => (uint)(b[at] | b[at + 1] << 8 | b[at + 2] << 16 | b[at + 3] << 24);
        static short S16(byte[] b, int at) => (short)(b[at] | b[at + 1] << 8);
        static InvalidDataException Broken() => new InvalidDataException("This sound of a 3DS game is damaged.");

        public void Dispose() => stream.Dispose();
    }
}
