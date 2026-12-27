// Music of the Switch games: the sounds as the games have them, decoded piece by piece. Owned code; nothing of UnityEngine.
//
// A sound (.wem) is a RIFF file: "fmt " says how it is packed, "data" is the sound. Four packings are in the music of the five games:
//   0x8311 PTADPCM  Scarlet / Violet, Legends: Z-A: blocks of 64 samples (36 bytes) per channel in turn
//   0xFFFE PCM16    a few short ones
//   0xFFFF Vorbis   Sword / Shield (VorbisSound)
//   0x3039 Opus     Let's Go, Legends: Arceus (CeltSound)
// SoundInfo is what is kept of the first part; SoundStream gives samples from any place on.
using System;
using System.Collections.Generic;
using System.IO;

namespace PcMusic
{
    internal enum SoundCodec : byte { Ptadpcm = 1, Pcm16 = 2, Vorbis = 3, Celt = 4 }

    /// <summary>One sound: how it is packed and where. Places are bytes from the start of its data.</summary>
    internal sealed class SoundInfo
    {
        internal SoundCodec Codec;
        internal int Channels, Rate;
        /// <summary>Frames from First to the end of what is kept.</summary>
        internal long First, Frames;
        internal long At, Size;                             // the data in the file
        /// <summary>PTADPCM, PCM: bytes of a block (all channels); Opus: bytes of a packet with its head. Vorbis: 0.</summary>
        internal int Block;
        /// <summary>Vorbis: the block sizes as powers of two, and the setup packet.</summary>
        internal int Small, Large;
        internal byte[] Setup;
        /// <summary>Vorbis: every few packets the packet's place and the frame its successor's samples begin with.</summary>
        internal (long at, long frame)[] Index;

        const uint Fmt = 0x20746d66, Data = 0x61746164;
        internal const int IndexStep = 32, PtadpcmFrames = 64, CeltFrames = 960;

        /// <summary>Reads a .wem that lies at a place of a file. `at`/`Size` are in that file.</summary>
        internal static SoundInfo Read(Stream s, long at, long size)
        {
            if (size < 28 || at < 0 || at > s.Length - size) throw new InvalidDataException("A sound is cut off.");
            var head = new byte[12];
            s.Position = at;
            s.ReadExactly(head);
            if (BitConverter.ToUInt32(head, 0) != 0x46464952 || BitConverter.ToUInt32(head, 8) != 0x45564157) throw new InvalidDataException("A sound is no sound.");
            byte[] fmt = null;
            long p = 12, data = -1, length = 0;
            while (p <= size - 8 && data < 0)
            {
                s.Position = at + p;
                s.ReadExactly(head, 0, 8);
                uint tag = BitConverter.ToUInt32(head, 0);
                long n = BitConverter.ToUInt32(head, 4);
                p += 8;
                if (n > size - p) throw new InvalidDataException("A sound is cut off.");
                if (tag == Fmt)
                {
                    if (n is < 16 or > 4096) throw new InvalidDataException("A sound is damaged.");
                    s.ReadExactly(fmt = new byte[Math.Max(n, 0x42)], 0, (int)n);
                }
                else if (tag == Data) { data = p; length = n; }
                p += n + (n & 1);
            }
            if (fmt == null || data < 0) throw new InvalidDataException("A sound is damaged.");
            var i = new SoundInfo { Channels = BitConverter.ToUInt16(fmt, 2), Rate = BitConverter.ToInt32(fmt, 4), At = at + data, Size = length };
            if (i.Channels is < 1 or > 2) throw new InvalidDataException("A sound has " + i.Channels + " channels.");
            if (i.Rate is < 4000 or > 192000) throw new InvalidDataException("A sound is damaged.");
            switch (BitConverter.ToUInt16(fmt, 0))
            {
                case 0x8311:
                    i.Codec = SoundCodec.Ptadpcm;
                    i.Block = 36 * i.Channels;
                    if (BitConverter.ToUInt16(fmt, 12) != i.Block) throw new InvalidDataException("A sound is packed in an unknown way.");
                    i.Size -= i.Size % i.Block;
                    i.Frames = i.Size / i.Block * PtadpcmFrames;
                    break;
                case 0xfffe:
                    i.Codec = SoundCodec.Pcm16;
                    i.Block = 2 * i.Channels;
                    if (BitConverter.ToUInt16(fmt, 14) != 16) throw new InvalidDataException("A sound is packed in an unknown way.");
                    i.Size -= i.Size % i.Block;
                    i.Frames = i.Size / i.Block;
                    break;
                case 0xffff: VorbisSound.Read(s, i, fmt); break;
                case 0x3039: CeltSound.Read(s, i, fmt); break;
                default: throw new InvalidDataException("A sound is packed in an unknown way (" + BitConverter.ToUInt16(fmt, 0) + ").");
            }
            if (i.Frames <= 0) throw new InvalidDataException("A sound is empty.");
            return i;
        }

        /// <summary>The same sound with only the packets needed for these frames. The frame numbers stay.</summary>
        internal SoundInfo Cut(long from, long to)
        {
            var c = (SoundInfo)MemberwiseClone();
            from = Math.Clamp(from, First, First + Frames);
            to = Math.Clamp(to, from, First + Frames);
            if (Codec == SoundCodec.Vorbis)
            {
                int a = 0, b = Index.Length;
                while (a + 1 < Index.Length && Index[a + 1].frame <= from) a++;
                while (b - 1 > a && Index[b - 1].frame > to) b--;
                // (b: the first packet that is not needed; one more is kept, as a packet's window depends on the next one)
                long end = b + 1 < Index.Length ? Index[b + 1].at : Size, last = b + 1 < Index.Length ? Index[b + 1].frame : First + Frames;
                c.Index = new (long, long)[Math.Min(b + 1, Index.Length) - a];
                for (int k = 0; k < c.Index.Length; k++) c.Index[k] = (Index[a + k].at - Index[a].at, Index[a + k].frame);
                c.At = At + Index[a].at; c.Size = end - Index[a].at;
                c.First = Index[a].frame;
                c.Frames = Math.Min(last, First + Frames) - c.First;
                return c;
            }
            int unit = Codec == SoundCodec.Ptadpcm ? PtadpcmFrames : Codec == SoundCodec.Celt ? CeltFrames : 1;
            long first = (from - First) / unit, end2 = (to - First + unit - 1) / unit;
            if (Codec == SoundCodec.Celt) first = Math.Max(0, first - CeltSound.Before);
            c.At = At + first * Block; c.Size = (end2 - first) * Block;
            c.First = First + first * unit;
            c.Frames = Math.Min(end2 * unit, Frames) - first * unit;
            return c;
        }
    }

    /// <summary>A file read by several sounds, each at its own place. Not thread-safe, like the reader that owns it.</summary>
    internal sealed class SoundBytes
    {
        const int Piece = 16384;
        readonly Stream stream;
        readonly long at, size;
        readonly byte[] buffer = new byte[Piece];
        long have;                                          // place of the buffer's first byte
        int count;

        internal SoundBytes(Stream stream, long at, long size)
        {
            if (at < 0 || size < 0 || at > stream.Length - size) throw new InvalidDataException("The music file is cut off.");
            this.stream = stream; this.at = at; this.size = size;
        }

        internal long Size => size;

        /// <summary>As many of the wanted bytes as there are.</summary>
        internal int Read(long from, byte[] to, int n)
        {
            if (from < 0) return 0;
            n = (int)Math.Min(n, size - from);
            int done = 0;
            while (done < n)
            {
                long k = from + done - have;
                if (k >= 0 && k < count)
                {
                    int take = Math.Min(n - done, count - (int)k);
                    Buffer.BlockCopy(buffer, (int)k, to, done, take);
                    done += take;
                    continue;
                }
                have = from + done;
                count = 0;
                stream.Position = at + have;
                int want = (int)Math.Min(Piece, size - have);
                while (count < want)
                {
                    int got = stream.Read(buffer, count, want - count);
                    if (got <= 0) throw new InvalidDataException("The music file is cut off.");
                    count += got;
                }
            }
            return Math.Max(done, 0);
        }
    }

    /// <summary>Unpacks a sound block after block.</summary>
    internal abstract class SoundDecoder
    {
        /// <summary>The most frames one block gives.</summary>
        internal abstract int Largest { get; }
        /// <summary>The next block, interleaved; how many frames (0 is possible at a start), or -1 at the end.</summary>
        internal abstract int Next(float[] block);
        /// <summary>Goes to a place not behind this frame; the frame the next samples begin with.</summary>
        internal abstract long Seek(long frame);

        internal static SoundDecoder Open(SoundInfo info, SoundBytes bytes) => info.Codec switch
        {
            SoundCodec.Ptadpcm => new PtadpcmSound(info, bytes),
            SoundCodec.Pcm16 => new PcmSound(info, bytes),
            SoundCodec.Vorbis => new VorbisSound(info, bytes),
            SoundCodec.Celt => new CeltSound(info, bytes),
            _ => throw new InvalidDataException("The music file has an unknown kind of sound."),
        };
    }

    /// <summary>A sound's samples from any frame on; past its end silence.</summary>
    internal sealed class SoundStream
    {
        readonly SoundInfo info;
        readonly SoundDecoder decoder;
        readonly float[] block;
        int have, used;
        long at;                                            // the frame of block[used]
        bool ended;

        internal SoundStream(SoundInfo info, Stream file)
        {
            this.info = info;
            decoder = SoundDecoder.Open(info, new SoundBytes(file, info.At, info.Size));
            block = new float[decoder.Largest * info.Channels];
            Seek(info.First);
        }

        internal int Channels => info.Channels;

        internal void Seek(long frame)
        {
            if (!ended && frame >= at && frame <= at + have - used) { used += (int)(frame - at); at = frame; return; }
            if (at == frame && !ended && have > 0) return;
            at = decoder.Seek(Math.Clamp(frame, info.First, info.First + info.Frames));
            have = used = 0;
            ended = false;
            while (at < frame && Fill()) { int skip = (int)Math.Min(frame - at, have - used); used += skip; at += skip; }
            at = frame;
        }

        bool Fill()
        {
            while (used == have)
            {
                if (ended) return false;
                have = decoder.Next(block);
                used = 0;
                if (have < 0) { have = 0; ended = true; }
            }
            return true;
        }

        /// <summary>Interleaved, in the sound's own channels.</summary>
        internal void Read(float[] to, int frames)
        {
            int c = info.Channels, done = 0;
            long last = info.First + info.Frames;
            while (done < frames && at < last && Fill())
            {
                int n = (int)Math.Min(Math.Min(frames - done, have - used), last - at);
                Array.Copy(block, used * c, to, done * c, n * c);
                used += n; at += n; done += n;
            }
            Array.Clear(to, done * c, (frames - done) * c);
            at += frames - done;
        }
    }

    internal sealed class PcmSound : SoundDecoder
    {
        const int Frames = 1024;
        readonly SoundBytes bytes;
        readonly int channels;
        readonly long first;
        readonly byte[] raw;
        long at;

        internal PcmSound(SoundInfo info, SoundBytes bytes) { this.bytes = bytes; channels = info.Channels; first = info.First; raw = new byte[Frames * 2 * channels]; }
        internal override int Largest => Frames;
        internal override long Seek(long frame) { at = (frame - first) * 2 * channels; return frame; }
        internal override int Next(float[] block)
        {
            int n = bytes.Read(at, raw, raw.Length) / (2 * channels);
            if (n <= 0) return -1;
            for (int i = 0; i < n * channels; i++) block[i] = (short)(raw[2 * i] | raw[2 * i + 1] << 8) * (1f / 32768);
            at += n * 2 * channels;
            return n;
        }
    }

    // Per channel 36 bytes: two samples as they are, the step (0-11), 62 differences of 4 bits. Each sample is the line through the last two plus the difference, and a large
    // difference makes the step larger.
    internal sealed class PtadpcmSound : SoundDecoder
    {
        const int Blocks = 8;
        static readonly int[] Delta = new int[12 * 16];
        static readonly byte[] After = new byte[12 * 16];

        static PtadpcmSound()
        {
            var size = new[] { 1, 3, 5, 7, 10, 14, 20, 28 };
            var grow = new[] { -1, 0, 0, 0, 1, 1, 2, 2 };
            for (int step = 0; step < 12; step++)
                for (int code = 0; code < 16; code++)
                {
                    int k = code < 8 ? 7 - code : code - 8, d = size[k] << step >> 1;
                    Delta[step << 4 | code] = code < 8 ? -d : d;
                    After[step << 4 | code] = (byte)Math.Clamp(step + grow[k], 0, 11);
                }
        }

        readonly SoundBytes bytes;
        readonly int channels, size;
        readonly long first;
        readonly byte[] raw;
        long at;

        internal PtadpcmSound(SoundInfo info, SoundBytes bytes)
        {
            this.bytes = bytes; channels = info.Channels; first = info.First;
            size = 36 * channels;
            raw = new byte[Blocks * size];
        }

        internal override int Largest => Blocks * SoundInfo.PtadpcmFrames;

        internal override long Seek(long frame)
        {
            long b = (frame - first) / SoundInfo.PtadpcmFrames;
            at = b * size;
            return first + b * SoundInfo.PtadpcmFrames;
        }

        internal override int Next(float[] block)
        {
            int n = bytes.Read(at, raw, raw.Length) / size;
            if (n <= 0) return -1;
            for (int b = 0; b < n; b++)
                for (int c = 0; c < channels; c++)
                {
                    int p = b * size + 36 * c, o = b * SoundInfo.PtadpcmFrames * channels + c;
                    int x0 = (short)(raw[p] | raw[p + 1] << 8), x1 = (short)(raw[p + 2] | raw[p + 3] << 8), step = raw[p + 4];
                    if (step > 11) throw new InvalidDataException("The music file is damaged.");
                    block[o] = x0 * (1f / 32768); block[o += channels] = x1 * (1f / 32768);
                    for (int i = p + 5; i < p + 36; i++)
                    {
                        int two = raw[i], k = step << 4 | two & 15, x = 2 * x1 - x0 + Delta[k];
                        x = x > 32767 ? 32767 : x < -32768 ? -32768 : x;
                        step = After[k];
                        block[o += channels] = x * (1f / 32768);
                        k = step << 4 | two >> 4;
                        x0 = x;
                        x = 2 * x - x1 + Delta[k];
                        x1 = x > 32767 ? 32767 : x < -32768 ? -32768 : x;
                        step = After[k];
                        block[o += channels] = x1 * (1f / 32768);
                    }
                }
            at += n * size;
            return n * SoundInfo.PtadpcmFrames;
        }
    }
}
