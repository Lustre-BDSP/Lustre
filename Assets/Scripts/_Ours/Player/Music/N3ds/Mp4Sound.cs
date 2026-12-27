// Finds the AAC sound in an .m4a / .mp4 file (ISO/IEC 14496-12), whole or in pieces (fragmented, as video sites hand it out). Owned code.
using System;
using System.IO;
using System.Text;

namespace PcMusic
{
    internal static class Mp4Sound
    {
        const long LargestIndex = 64 << 20;

        sealed class Track
        {
            public uint Id;
            public bool Sound;
            public string Codec;
            public long Scale;
            public byte[] Config;
            public int Sizes = -1, Chunks = -1, Runs = -1;   // places of the tables in the index
            public int SizesEnd, ChunksEnd, RunsEnd;
            public bool WideChunks;
            public long EditStart, EditLength;               // of the first edit that shows something; in the track's and the film's time
            public int DefaultSize;                          // for the pieces
        }

        /// <summary>The packets of the first sound track. Throws with a sentence when there is none that can be played.</summary>
        public static AacPackets Read(Stream s)
        {
            long length = s.Length;
            byte[] index = null;
            // the boxes of the file: the index (moov) wherever it is
            foreach (var (type, _, start, end) in Boxes(s, 0, length))
                if (type == "moov")
                {
                    if (end - start > LargestIndex) throw Broken();
                    index = Load(s, start, end);
                    break;
                }
            if (index == null) throw Broken();
            long filmScale = 1000;
            Track track = null, other = null;
            string gapless = null;
            foreach (var box in Boxes(index, 0, index.Length))
            {
                if (box.type == "mvhd") filmScale = U32(index, box.start + (index[box.start] == 1 ? 20 : 12), box.end);
                else if (box.type == "udta") gapless = Gapless(index, box.start, box.end);
                else if (box.type == "trak")
                {
                    var t = ReadTrack(index, box.start, box.end);
                    if (!t.Sound) continue;
                    if (t.Codec == "mp4a" && t.Config != null) track ??= t;
                    else other ??= t;
                }
            }
            if (track == null)
                throw new InvalidDataException(other == null ? "There is no sound in this file."
                    : other.Codec == "alac" ? "This file has Apple Lossless sound, which Lustre does not know. AAC works." : "This file has a kind of sound that Lustre does not know. AAC works.");

            var packets = new AacPackets();
            Whole(index, track, packets, length);
            foreach (var box in Boxes(index, 0, index.Length))
                if (box.type == "mvex")
                    foreach (var d in Boxes(index, box.start, box.end))
                        if (d.type == "trex" && U32(index, d.start + 4, d.end) == track.Id) track.DefaultSize = Int(U32(index, d.start + 16, d.end));
            Pieces(s, length, track, packets);
            if (packets.Count == 0) throw new InvalidDataException("There is no sound in this file.");

            byte[] config = track.Config;
            packets.Decoder = () => AacDecoder.FromConfig(config, 0, config.Length);
            int rate = packets.Decoder().Rate;
            if (gapless != null && TryGapless(gapless, out long silence, out long frames)) { packets.Start = silence; packets.End = silence + frames; Halve(packets, rate, track.Scale); }
            else if (track.EditStart > 0 || track.EditLength > 0)
            {
                packets.Start = Scaled(track.EditStart, rate, track.Scale);
                if (track.EditLength > 0) packets.End = packets.Start + Scaled(track.EditLength, rate, filmScale);
            }
            long all = (long)packets.Count * AacDecoder.Frame;
            if (packets.Start >= all || packets.End <= packets.Start) { packets.Start = 0; packets.End = long.MaxValue; }
            return packets;
        }

        // iTunes counts in the frames that are heard; the LC part of HE-AAC has half as many
        static void Halve(AacPackets p, int rate, long scale) { if (scale == 2L * rate) { p.Start /= 2; p.End /= 2; } }

        static long Scaled(long time, long to, long from) => from <= 0 ? 0 : (long)Math.Round((double)time * to / from);

        static Track ReadTrack(byte[] b, int start, int end)
        {
            var t = new Track();
            foreach (var box in Boxes(b, start, end))
            {
                if (box.type == "tkhd") t.Id = U32(b, box.start + (b[box.start] == 1 ? 20 : 12), box.end);
                else if (box.type == "edts")
                {
                    foreach (var e in Boxes(b, box.start, box.end)) if (e.type == "elst") ReadEdits(b, e.start, e.end, t);
                }
                else if (box.type == "mdia")
                    foreach (var m in Boxes(b, box.start, box.end))
                    {
                        if (m.type == "mdhd") t.Scale = U32(b, m.start + (b[m.start] == 1 ? 20 : 12), m.end);
                        else if (m.type == "hdlr") t.Sound = U32(b, m.start + 8, m.end) == 0x736F756E;   // "soun"
                        else if (m.type == "minf")
                            foreach (var n in Boxes(b, m.start, m.end))
                                if (n.type == "stbl") foreach (var q in Boxes(b, n.start, n.end)) ReadTable(b, q.type, q.start, q.end, t);
                    }
            }
            return t;
        }

        static void ReadTable(byte[] b, string type, int start, int end, Track t)
        {
            switch (type)
            {
                case "stsz": t.Sizes = start; t.SizesEnd = end; break;
                case "stsc": t.Runs = start; t.RunsEnd = end; break;
                case "stco": case "co64": t.Chunks = start; t.ChunksEnd = end; t.WideChunks = type == "co64"; break;
                case "stsd":
                    foreach (var e in Boxes(b, start + 8, end))
                    {
                        t.Codec = e.type;
                        if (e.type != "mp4a" || e.end - e.start < 28) break;
                        int version = b[e.start + 8] << 8 | b[e.start + 9], skip = 28 + (version == 1 ? 16 : version == 2 ? 36 : 0);
                        FindConfig(b, e.start + skip, e.end, t, 0);
                        break;
                    }
                    break;
            }
        }

        static void FindConfig(byte[] b, int start, int end, Track t, int depth)
        {
            foreach (var x in Boxes(b, start, end))
                if (x.type == "wave" && depth == 0) FindConfig(b, x.start, x.end, t, 1);
                else if (x.type == "esds" && t.Config == null) t.Config = Config(b, x.start + 4, x.end);
        }

        // the description inside nested descriptors: stream (3) > decoder (4) > config (5)
        static byte[] Config(byte[] b, int at, int end)
        {
            while (at < end)
            {
                int tag = b[at++], size = 0;
                for (int i = 0; i < 4 && at < end; i++) { int v = b[at++]; size = size << 7 | v & 127; if (v < 128) break; }
                if (tag == 3)
                {
                    if (at + 3 > end) return null;
                    int flags = b[at + 2];
                    at += 3;
                    if ((flags & 128) != 0) at += 2;
                    if ((flags & 64) != 0 && at < end) at += 1 + b[at];
                    if ((flags & 32) != 0) at += 2;
                }
                else if (tag == 4)
                {
                    if (at + 13 > end) return null;
                    int kind = b[at];
                    if (kind != 0x40 && kind != 0x67) return null;   // (0x6B: MP3 inside mp4)
                    at += 13;
                }
                else if (tag == 5)
                {
                    if (size < 2 || size > end - at) return null;
                    var c = new byte[Math.Min(size, 256)];
                    Buffer.BlockCopy(b, at, c, 0, c.Length);
                    return c;
                }
                else at += size;
            }
            return null;
        }

        static void ReadEdits(byte[] b, int start, int end, Track t)
        {
            bool wide = b[start] == 1;
            long count = U32(b, start + 4, end);
            int step = wide ? 20 : 12;
            for (int i = 0, at = start + 8; i < count && at + step <= end; i++, at += step)
            {
                long length = wide ? U64(b, at, end) : U32(b, at, end), from = wide ? U64(b, at + 8, end) : (int)U32(b, at + 4, end);
                if (from < 0) continue;   // a pause in front
                t.EditStart = from;
                t.EditLength = Math.Max(0, length);
                return;
            }
        }

        // the tables of an unfragmented file
        static void Whole(byte[] b, Track t, AacPackets packets, long length)
        {
            if (t.Sizes < 0 || t.Chunks < 0 || t.Runs < 0) return;
            int same = Int(U32(b, t.Sizes + 4, t.SizesEnd)), count = Int(U32(b, t.Sizes + 8, t.SizesEnd));
            int chunks = Int(U32(b, t.Chunks + 4, t.ChunksEnd)), runs = Int(U32(b, t.Runs + 4, t.RunsEnd)), wide = t.WideChunks ? 8 : 4;
            if (count > AacPackets.Most || same == 0 && count > (t.SizesEnd - t.Sizes - 12) / 4 || chunks > (t.ChunksEnd - t.Chunks - 8) / wide || runs > (t.RunsEnd - t.Runs - 8) / 12) throw Broken();
            int sample = 0, run = 0, each = 0;
            for (int c = 0; c < chunks && sample < count; c++)
            {
                while (run < runs && U32(b, t.Runs + 8 + run * 12, t.RunsEnd) <= c + 1) { each = Int(U32(b, t.Runs + 12 + run * 12, t.RunsEnd)); run++; }
                int at = t.Chunks + 8 + c * wide;
                long place = t.WideChunks ? U64(b, at, t.ChunksEnd) : U32(b, at, t.ChunksEnd);
                for (int i = 0; i < each && sample < count; i++, sample++)
                {
                    int size = same != 0 ? same : Int(U32(b, t.Sizes + 12 + sample * 4, t.SizesEnd));
                    if (place < 0 || place > length - size) return;   // the file ends here: what is there is played
                    packets.Add(place, size);
                    place += size;
                }
            }
        }

        // the pieces (moof) of a fragmented file
        static void Pieces(Stream s, long length, Track t, AacPackets packets)
        {
            foreach (var (type, piece, start, end) in Boxes(s, 0, length))
            {
                if (type != "moof") continue;
                if (end - start > LargestIndex) throw Broken();
                var b = Load(s, start, end);
                long next = piece;
                foreach (var f in Boxes(b, 0, b.Length))
                {
                    if (f.type != "traf") continue;
                    long origin = piece;
                    int usual = t.DefaultSize;
                    bool mine = false;
                    foreach (var x in Boxes(b, f.start, f.end))
                    {
                        if (x.type == "tfhd")
                        {
                            uint flags = U32(b, x.start, x.end) & 0xFFFFFF;
                            mine = U32(b, x.start + 4, x.end) == t.Id;
                            int at = x.start + 8;
                            if ((flags & 1) != 0) { origin = U64(b, at, x.end); at += 8; }
                            if ((flags & 2) != 0) at += 4;
                            if ((flags & 8) != 0) at += 4;
                            if ((flags & 16) != 0) usual = Int(U32(b, at, x.end));
                            next = origin;
                        }
                        else if (x.type == "trun" && mine)
                        {
                            uint flags = U32(b, x.start, x.end) & 0xFFFFFF;
                            int count = Int(U32(b, x.start + 4, x.end)), at = x.start + 8;
                            if ((flags & 1) != 0) { next = origin + (int)U32(b, at, x.end); at += 4; }
                            if ((flags & 4) != 0) at += 4;
                            int step = ((flags & 0x100) != 0 ? 4 : 0) + ((flags & 0x200) != 0 ? 4 : 0) + ((flags & 0x400) != 0 ? 4 : 0) + ((flags & 0x800) != 0 ? 4 : 0);
                            if (count > AacPackets.Most || step > 0 && count > (x.end - at) / step) throw Broken();
                            int sizeAt = (flags & 0x100) != 0 ? 4 : 0;
                            for (int i = 0; i < count; i++, at += step)
                            {
                                int size = (flags & 0x200) != 0 ? Int(U32(b, at + sizeAt, x.end)) : usual;
                                if (next < 0 || next > length - size) return;
                                packets.Add(next, size);
                                next += size;
                            }
                        }
                    }
                }
            }
        }

        // iTunes writes how much silence the encoder put in front and how long the sound is: "iTunSMPB", " 00000000 00000840 000001C0 0000000000D3E5C0 ..."
        static string Gapless(byte[] b, int start, int end)
        {
            foreach (var m in Boxes(b, start, end))
            {
                if (m.type != "meta") continue;
                foreach (var l in Boxes(b, m.start + 4, m.end))
                {
                    if (l.type != "ilst") continue;
                    foreach (var item in Boxes(b, l.start, l.end))
                    {
                        if (item.type != "----") continue;
                        bool named = false;
                        foreach (var p in Boxes(b, item.start, item.end))
                        {
                            if (p.type == "name" && p.end - p.start == 12) named = Encoding.ASCII.GetString(b, p.start + 4, 8) == "iTunSMPB";
                            else if (p.type == "data" && named && p.end - p.start > 8) return Encoding.ASCII.GetString(b, p.start + 8, Math.Min(200, p.end - p.start - 8));
                        }
                    }
                }
            }
            return null;
        }

        static bool TryGapless(string text, out long silence, out long frames)
        {
            silence = frames = 0;
            var parts = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var hex = System.Globalization.NumberStyles.HexNumber;
            var c = System.Globalization.CultureInfo.InvariantCulture;
            return parts.Length >= 4 && long.TryParse(parts[1], hex, c, out silence) && long.TryParse(parts[3], hex, c, out frames)
                && silence >= 0 && silence < 1 << 20 && frames > 0 && frames < 1L << 40;
        }

        static byte[] Load(Stream s, long start, long end)
        {
            var b = new byte[end - start];
            s.Position = start;
            if (AacTrack.ReadSome(s, b, 0, b.Length) < b.Length) throw Broken();
            return b;
        }

        // (`box`: where its head begins, which has 8 or 16 bytes)
        static System.Collections.Generic.IEnumerable<(string type, long box, long start, long end)> Boxes(Stream s, long at, long end)
        {
            var h = new byte[16];
            for (int i = 0; i < 1 << 20 && at + 8 <= end; i++)
            {
                s.Position = at;
                int n = AacTrack.ReadSome(s, h, 0, 16), head = 8;
                if (n < 8) yield break;
                long size = U32(h, 0, 16);
                if (size == 1) { if (n < 16) yield break; size = U64(h, 8, 16); head = 16; }
                else if (size == 0) size = end - at;
                if (size < head) yield break;
                string type = Encoding.ASCII.GetString(h, 4, 4);
                if (size > end - at) yield break;   // cut off: what came before can still be played
                yield return (type, at, at + head, at + size);
                at += size;
            }
        }

        static System.Collections.Generic.IEnumerable<(string type, int start, int end)> Boxes(byte[] b, int at, int end)
        {
            while (at >= 0 && at + 8 <= end)
            {
                long size = U32(b, at, end);
                int head = 8;
                if (size == 1) { if (at + 16 > end) yield break; size = U64(b, at + 8, end); head = 16; }
                else if (size == 0) size = end - at;
                if (size < head || size > end - at) yield break;
                if (size - head >= 4) yield return (Encoding.ASCII.GetString(b, at + 4, 4), at + head, at + (int)size);   // (all that is read here has at least 4 bytes)
                at += (int)size;
            }
        }

        static uint U32(byte[] b, int at, int end)
        {
            if (at < 0 || at > end - 4) throw Broken();
            return (uint)(b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3]);
        }
        static long U64(byte[] b, int at, int end) => (long)((ulong)U32(b, at, end) << 32 | U32(b, at + 4, end));
        static int Int(uint v) => v <= int.MaxValue ? (int)v : throw Broken();
        static InvalidDataException Broken() => new InvalidDataException("This .m4a / .mp4 file is damaged.");
    }
}
