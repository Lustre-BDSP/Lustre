// Plays AAC: .aac files (ADTS), .m4a / .mp4 files (see Mp4Sound) and the tracks of X and Y as Lustre keeps them. Owned code.
//
// AacTrack.Open(file) is all that is needed for a file of the player's own.
using System;
using System.IO;

namespace PcMusic
{
    /// <summary>The packets of a piece of AAC and what to play of them. Places and lengths are in the file; frames are the decoder's.</summary>
    internal sealed class AacPackets
    {
        public long[] Place;
        public int[] Size;
        public int Count;
        public Func<AacDecoder> Decoder;
        /// <summary>From an ADTS file: the numbers of the sample rate and the channel layout.</summary>
        public int Rate, Layout;
        /// <summary>The first frame to be heard (encoders put silence before it) and the one behind the last.</summary>
        public long Start, End = long.MaxValue;
        /// <summary>Where it goes on after End, or -1.</summary>
        public long LoopStart = -1;

        public void Add(long place, int size)
        {
            if (Count == Place.Length)
            {
                if (Count >= Most) throw new InvalidDataException("This file is longer than Lustre can play.");
                Array.Resize(ref Place, Count * 2);
                Array.Resize(ref Size, Count * 2);
            }
            Place[Count] = place;
            Size[Count++] = size;
        }
        public const int Most = 1 << 21;   // 12 hours
        public AacPackets(int expected = 4096) { Place = new long[Math.Max(16, Math.Min(expected, Most))]; Size = new int[Place.Length]; }
    }

    public sealed class AacTrack : ITrackReader
    {
        readonly Stream stream;
        readonly AacPackets packets;
        readonly AacDecoder decoder;
        readonly byte[] packet = new byte[8192], ahead = new byte[32768];
        readonly float[] frame;
        readonly long start, end, loop;
        long aheadPlace;
        int aheadCount;
        long at;          // the next frame to hand out
        int decoded = -1; // the packet that `frame` holds
        bool primed;      // the decoder has seen the packet before the next one

        // Loops of X and Y jump from one beat to another with a small step in the wave, a click. The last 5 ms before the loop's end therefore turn into what was
        // heard just before its start, and the start follows without a step.
        const int LongestBlend = 240;
        readonly int blend;
        readonly float[] before;

        public int Rate => decoder.Rate;
        public int Channels => decoder.Channels;
        public long Frames => end - start;
        public bool Loops => loop >= 0;
        /// <summary>Damaged packets met so far; silence was played for them.</summary>
        public int Damaged { get; private set; }

        /// <summary>Opens a file of AAC (.aac, .m4a, .mp4). Throws InvalidDataException with a sentence for the player when it cannot be played.</summary>
        public static AacTrack Open(string file) => Open(file, -1, -1);

        /// <summary>The same with a loop: at frame `loopEnd` (-1: the end) it goes on at `loopStart`, counted from the first frame that is heard.</summary>
        public static AacTrack Open(string file, long loopStart, long loopEnd)
        {
            var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
            try
            {
                var head = new byte[12];
                int n = ReadSome(s, head, 0, 12);
                var p = n == 12 && head[4] == 'f' && head[5] == 't' && head[6] == 'y' && head[7] == 'p' ? Mp4Sound.Read(s) : Adts.Read(s);
                if (loopStart >= 0)
                {
                    p.LoopStart = p.Start + loopStart;
                    if (loopEnd >= 0) p.End = Math.Min(p.End, p.Start + loopEnd);
                }
                return new AacTrack(s, p);
            }
            catch { s.Dispose(); throw; }
        }

        internal AacTrack(Stream stream, AacPackets packets)
        {
            if (packets.Count == 0) throw new InvalidDataException("There is no sound in this file.");
            this.stream = stream;
            this.packets = packets;
            decoder = packets.Decoder();
            frame = new float[AacDecoder.Frame * decoder.Channels];
            start = Math.Max(0, packets.Start);
            end = Math.Min(packets.End, (long)packets.Count * AacDecoder.Frame);
            loop = packets.LoopStart;
            if (end <= start || loop >= end || loop >= 0 && loop < start) throw new InvalidDataException("The start and the end of the sound in this file do not fit together.");
            at = start;
            if (loop >= 0) blend = (int)Math.Min(LongestBlend, Math.Min(loop - start, end - loop));
            before = new float[blend * decoder.Channels];
        }

        public void Restart() { if (at != start) { at = start; primed = false; } }

        public int Read(float[] buffer, int frames)
        {
            int channels = decoder.Channels, done = 0;
            while (done < frames)
            {
                if (at >= end)
                {
                    if (loop < 0) break;
                    at = loop;
                    primed = false;
                }
                int index = (int)(at / AacDecoder.Frame), inside = (int)(at % AacDecoder.Frame);
                if (index != decoded || !primed) Need(index);
                int count = (int)Math.Min(Math.Min(frames - done, AacDecoder.Frame - inside), end - at);
                Array.Copy(frame, inside * channels, buffer, done * channels, count * channels);
                if (blend > 0 && at < loop && at + count > loop - blend) KeepBefore(buffer, done, count);
                if (blend > 0 && at + count > end - blend) Blend(buffer, done, count);
                done += count;
                at += count;
            }
            return done;
        }

        void KeepBefore(float[] buffer, int from, int count)
        {
            int channels = decoder.Channels;
            long first = loop - blend;
            for (int i = (int)Math.Max(0, first - at); i < count && at + i < loop; i++)
                for (int c = 0; c < channels; c++) before[(int)(at + i - first) * channels + c] = buffer[(from + i) * channels + c];
        }

        void Blend(float[] buffer, int from, int count)
        {
            int channels = decoder.Channels;
            long first = end - blend;
            for (int i = (int)Math.Max(0, first - at); i < count; i++)
            {
                int k = (int)(at + i - first);
                float share = (k + 1f) / (blend + 1);
                for (int c = 0; c < channels; c++)
                {
                    int p = (from + i) * channels + c;
                    buffer[p] += (before[k * channels + c] - buffer[p]) * share;
                }
            }
        }

        void Need(int index)
        {
            if (index != decoded + 1 || !primed)
            {
                // each packet builds on the one before
                decoder.Reset();
                if (index > 0) Decode(index - 1);
            }
            Decode(index);
            primed = true;
        }

        void Decode(int index)
        {
            int size = packets.Size[index];
            bool good = size <= packet.Length && Fetch(packets.Place[index], size);
            if (!decoder.Decode(packet, 0, good ? size : 0, frame)) Damaged++;
            decoded = index;
        }

        bool Fetch(long place, int size)
        {
            if (place < aheadPlace || place + size > aheadPlace + aheadCount)
            {
                aheadPlace = place;
                aheadCount = 0;
                try { stream.Position = place; aheadCount = ReadSome(stream, ahead, 0, ahead.Length); }
                catch (IOException) { return false; }
                if (size > aheadCount) return false;
            }
            Buffer.BlockCopy(ahead, (int)(place - aheadPlace), packet, 0, size);
            return true;
        }

        internal static int ReadSome(Stream s, byte[] to, int start, int count)
        {
            int done = 0;
            while (done < count)
            {
                int n = s.Read(to, start + done, count - done);
                if (n <= 0) break;
                done += n;
            }
            return done;
        }

        public void Dispose() => stream.Dispose();
    }

    /// <summary>Packets one after the other, each with a small header (ADTS): .aac files, and the music of X and Y.</summary>
    internal static class Adts
    {
        public static AacPackets Read(Stream s)
        {
            var window = new byte[1 << 16];
            long length = s.Length, place = SkipTag(s), from = 0;
            int have = 0, rate = -1, layout = 0, lost = 0;
            var packets = new AacPackets((int)Math.Min(length / 256, 1 << 16));
            while (place + 7 <= length)
            {
                if (place < from || place + 7 > from + have)
                {
                    s.Position = from = place;
                    have = AacTrack.ReadSome(s, window, 0, window.Length);
                    if (have < 7) break;
                }
                int i = (int)(place - from);
                int size = (window[i + 3] & 3) << 11 | window[i + 4] << 3 | window[i + 5] >> 5;
                bool header = window[i] == 0xFF && (window[i + 1] & 0xF6) == 0xF0;
                int head = (window[i + 1] & 1) != 0 ? 7 : 9;
                if (!header || size <= head)
                {
                    // something else in between: looks for the next header, but not for ever
                    if (packets.Count == 0 || ++lost > 1 << 16) { if (packets.Count == 0) throw new InvalidDataException("This is not an AAC file."); break; }
                    place++;
                    continue;
                }
                int r = window[i + 2] >> 2 & 15, l = (window[i + 2] & 1) << 2 | window[i + 3] >> 6;
                if (packets.Count == 0)
                {
                    if (window[i + 2] >> 6 != 1) throw new InvalidDataException("This file has a kind of AAC that Lustre does not know (only AAC-LC and HE-AAC).");
                    if ((window[i + 6] & 3) != 0) throw new InvalidDataException("This AAC file has several blocks in each packet, which Lustre does not know.");
                    rate = r;
                    layout = l;
                }
                else if (r != rate || l != layout) { place++; lost++; continue; }
                if (place + size > length) break;   // the last one is cut off
                packets.Add(place + head, size - head);
                place += size;
            }
            if (packets.Count == 0) throw new InvalidDataException("There is no sound in this file.");
            packets.Decoder = () => new AacDecoder(rate, layout);
            packets.Decoder();   // refuses now what it does not know
            packets.Rate = rate;
            packets.Layout = layout;
            return packets;
        }

        // an ID3 tag in front
        static long SkipTag(Stream s)
        {
            var h = new byte[10];
            s.Position = 0;
            if (AacTrack.ReadSome(s, h, 0, 10) < 10 || h[0] != 'I' || h[1] != 'D' || h[2] != '3') return 0;
            return 10 + ((h[6] & 127) << 21 | (h[7] & 127) << 14 | (h[8] & 127) << 7 | h[9] & 127);
        }
    }
}
