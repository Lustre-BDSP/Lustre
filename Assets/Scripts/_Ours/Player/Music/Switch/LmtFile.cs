// Music of the Switch games: the file a track is kept in (.lmt). Owned code; nothing of UnityEngine.
//
//   "LMT1", length of the header, header, the sounds' data as the game has it.
//   header: the sounds (how packed, where in the data, which frames), then the tracks. A track is a score: parts with an entry and an exit and the clips heard in them, the order of
//   the parts (each one's entry lies on the exit of the one before; what is before the entry and after the exit sounds over its neighbour), and where the order goes on after its end.
// "LMT2" (the game's own songs, OwnMusic): the header alone. Each sound has the name of the game's file it is in, and its place is counted from that file's start.
// Tracks that use the same sounds (a town by day and by night) lie in one file, so nothing is kept twice; MusicTrack.Part names the track.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PcMusic
{
    internal sealed class LmtClip
    {
        internal int Sound;
        /// <summary>ms: where in the part, from where in the sound, how long. EnvelopeAt: how far into its volume curves it begins.</summary>
        internal double Start, From, Length, EnvelopeAt;
        internal float Volume;                              // dB
        internal (int kind, (float time, float value, int curve)[] points)[] Curves = Array.Empty<(int, (float, float, int)[])>();
    }

    internal sealed class LmtPart { internal double Entry, Exit; internal List<LmtClip> Clips = new List<LmtClip>(); }

    internal sealed class LmtTrack
    {
        internal string Name;
        /// <summary>Of the score, and what it is handed out as: a track the game plays faster has a higher one.</summary>
        internal int Rate, PlayRate, Channels;
        internal int LoopFrom;
        internal List<LmtPart> Parts = new List<LmtPart>();
        internal List<int> Order = new List<int>();
    }

    internal static class LmtFile
    {
        const uint Magic = 0x31544d4c, List = 0x32544d4c;
        const int LargestHeader = 16 << 20;
        internal const double Longest = 6 * 3_600_000.0;    // ms

        internal static void Write(string path, List<SoundInfo> sounds, List<string> sources, List<LmtTrack> tracks, System.Threading.CancellationToken stop, List<(string name, long at)> of = null)
        {
            var header = new MemoryStream();
            using (var w = new BinaryWriter(header, Encoding.ASCII, true))
            {
                w.Write((ushort)sounds.Count);
                long at = 0;
                for (int i = 0; i < sounds.Count; i++)
                {
                    var s = sounds[i];
                    if (of != null) { w.Write(of[i].name); at = s.At - of[i].at; }
                    w.Write((byte)s.Codec); w.Write((byte)s.Channels); w.Write(s.Rate); w.Write(s.First); w.Write(s.Frames); w.Write(at); w.Write(s.Size); w.Write(s.Block);
                    if (s.Codec == SoundCodec.Vorbis)
                    {
                        w.Write((byte)s.Small); w.Write((byte)s.Large); w.Write((ushort)s.Setup.Length); w.Write(s.Setup); w.Write(s.Index.Length);
                        foreach (var (p, frame) in s.Index) { w.Write((uint)p); w.Write((uint)frame); }
                    }
                    at += s.Size;
                }
                w.Write((ushort)tracks.Count);
                foreach (var t in tracks)
                {
                    w.Write(t.Name); w.Write(t.Rate); w.Write(t.PlayRate); w.Write((byte)t.Channels); w.Write(t.LoopFrom);
                    w.Write((ushort)t.Parts.Count);
                    foreach (var p in t.Parts)
                    {
                        w.Write(p.Entry); w.Write(p.Exit); w.Write((ushort)p.Clips.Count);
                        foreach (var c in p.Clips)
                        {
                            w.Write((ushort)c.Sound); w.Write(c.Start); w.Write(c.From); w.Write(c.Length); w.Write(c.EnvelopeAt); w.Write(c.Volume); w.Write((byte)c.Curves.Length);
                            foreach (var (kind, points) in c.Curves)
                            {
                                w.Write((byte)kind); w.Write((ushort)points.Length);
                                foreach (var (time, value, curve) in points) { w.Write(time); w.Write(value); w.Write((byte)curve); }
                            }
                        }
                    }
                    w.Write((ushort)t.Order.Count);
                    foreach (int o in t.Order) w.Write((ushort)o);
                }
            }
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1);
            file.Write(BitConverter.GetBytes(of != null ? List : Magic), 0, 4);
            file.Write(BitConverter.GetBytes((int)header.Length), 0, 4);
            header.Position = 0;
            header.CopyTo(file);
            if (of != null) return;
            var buffer = new byte[1 << 20];
            for (int i = 0; i < sounds.Count; i++)
            {
                using var from = new FileStream(sources[i], FileMode.Open, FileAccess.Read, FileShare.Read, 1);
                from.Position = sounds[i].At;
                for (long left = sounds[i].Size; left > 0;)
                {
                    stop.ThrowIfCancellationRequested();
                    int n = from.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                    if (n <= 0) throw new InvalidDataException("A sound is cut off.");
                    file.Write(buffer, 0, n);
                    left -= n;
                }
            }
        }

        /// <summary>All of the header, checked: what it says fits the file and can be played. `of`: the game's files the sounds are in, or null (they are in this one).</summary>
        internal static (SoundInfo[] sounds, LmtTrack[] tracks) Read(Stream file, out string[] of)
        {
            InvalidDataException Bad() => new InvalidDataException("The music file is damaged.");
            if (file.Length < 12) throw new InvalidDataException("The music file is cut off.");
            var head = new byte[8];
            file.Position = 0;
            file.ReadExactly(head);
            int size = BitConverter.ToInt32(head, 4);
            uint magic = BitConverter.ToUInt32(head, 0);
            bool list = magic == List;
            if (magic != Magic && !list) throw new InvalidDataException("This is no music file of Lustre.");
            if (size is < 4 or > LargestHeader || size > file.Length - 8) throw Bad();
            var bytes = new byte[size];
            file.ReadExactly(bytes);
            long data = 8 + size, room = file.Length - data;
            var c = new ByteCursor(bytes, 0, size);
            var sounds = new SoundInfo[c.Count(c.U16(), 42)];
            of = list ? new string[sounds.Length] : null;
            if (list) { data = 0; room = long.MaxValue; }          // (held against that file when it is opened)
            for (int i = 0; i < sounds.Length; i++)
            {
                if (list)
                {
                    var letters = new char[c.U8()];
                    for (int k = 0; k < letters.Length; k++) letters[k] = (char)c.U8();
                    of[i] = new string(letters);
                    if (!MusicTable.Inside(of[i])) throw Bad();
                }
                var s = sounds[i] = new SoundInfo
                {
                    Codec = (SoundCodec)c.U8(), Channels = c.U8(), Rate = c.I32(), First = I64(ref c), Frames = I64(ref c), At = I64(ref c), Size = I64(ref c), Block = c.I32()
                };
                int unit = s.Codec switch { SoundCodec.Ptadpcm => 36 * s.Channels, SoundCodec.Pcm16 => 2 * s.Channels, SoundCodec.Celt => s.Block, SoundCodec.Vorbis => 0, _ => -1 };
                if (s.Channels is < 1 or > 2 || s.Rate is < 4000 or > 192000 || unit < 0 || s.Block != unit || s.First is < -100_000 or > 1L << 40 || s.Frames is < 1 or > 1L << 40
                    || s.At < 0 || s.Size < 1 || s.At > room - s.Size) throw Bad();
                s.At += data;
                if (s.Codec != SoundCodec.Vorbis) continue;
                s.Small = c.U8(); s.Large = c.U8();
                if (s.Small < 6 || s.Large > 13 || s.Large < s.Small) throw Bad();
                s.Setup = new byte[c.Count(c.U16(), 1)];
                for (int k = 0; k < s.Setup.Length; k++) s.Setup[k] = c.U8();
                s.Index = new (long, long)[c.Count(8)];
                if (s.Index.Length == 0) throw Bad();
                for (int k = 0; k < s.Index.Length; k++)
                {
                    s.Index[k] = (c.U32(), c.U32());
                    if (k > 0 && (s.Index[k].at <= s.Index[k - 1].at || s.Index[k].frame < s.Index[k - 1].frame)) throw Bad();
                }
            }
            double Time(ref ByteCursor b) { double v = b.F64(); return v is >= -Longest and <= Longest ? v : throw Bad(); }
            var tracks = new LmtTrack[c.Count(c.U16(), 16)];
            for (int i = 0; i < tracks.Length; i++)
            {
                var name = new char[c.U8()];
                for (int k = 0; k < name.Length; k++) name[k] = (char)c.U8();
                var t = tracks[i] = new LmtTrack { Name = new string(name), Rate = c.I32(), PlayRate = c.I32(), Channels = c.U8(), LoopFrom = c.I32() };
                if (t.Rate is < 4000 or > 192000 || t.PlayRate is < 4000 or > 192000 || t.Channels is < 1 or > 2) throw Bad();
                for (int parts = c.Count(c.U16(), 18); parts > 0; parts--)
                {
                    var p = new LmtPart { Entry = Time(ref c), Exit = Time(ref c) };
                    if (p.Exit < p.Entry) throw Bad();
                    for (int clips = c.Count(c.U16(), 39); clips > 0; clips--)
                    {
                        var clip = new LmtClip { Sound = c.U16(), Start = Time(ref c), From = Time(ref c), Length = Time(ref c), EnvelopeAt = Time(ref c), Volume = c.F32() };
                        if (clip.Sound >= sounds.Length || clip.From < 0 || clip.Length < 0 || !(clip.Volume is >= -300 and <= 60)) throw Bad();
                        clip.Curves = new (int, (float, float, int)[])[c.Count(c.U8(), 3)];
                        for (int k = 0; k < clip.Curves.Length; k++)
                        {
                            int kind = c.U8();
                            var points = new (float time, float value, int curve)[c.Count(c.U16(), 9)];
                            for (int q = 0; q < points.Length; q++)
                            {
                                points[q] = (c.F32(), c.F32(), c.U8());
                                if (!(points[q].time is >= -1e6f and <= 1e6f) || !(points[q].value is >= -100 and <= 100)) throw Bad();
                            }
                            if (points.Length == 0) throw Bad();
                            clip.Curves[k] = (kind, points);
                        }
                        p.Clips.Add(clip);
                    }
                    t.Parts.Add(p);
                }
                for (int steps = c.Count(c.U16(), 2); steps > 0; steps--)
                {
                    int part = c.U16();
                    if (part >= t.Parts.Count) throw Bad();
                    t.Order.Add(part);
                }
                if (t.Order.Count == 0 || t.LoopFrom < -1 || t.LoopFrom >= t.Order.Count) throw Bad();
            }
            if (c.Left != 0 || tracks.Length == 0 || sounds.Length == 0) throw Bad();
            return (sounds, tracks);
        }

        static long I64(ref ByteCursor c) { long low = c.U32(); return low | (long)c.U32() << 32; }
    }
}
