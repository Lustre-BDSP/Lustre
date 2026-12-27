// Music of the Switch games: what a Wwise sound bank says about its music. Owned code, written from the format; nothing of UnityEngine.
//
// A game asks for an event; its actions set states ("which town", "which battle") and play a node. Music nodes are a tree: a music switch picks a child by the states, a
// playlist plays segments in order (some for ever), a segment has tracks (heard together), a track has clips of a streamed sound. Bank versions 128 (Sword / Shield, Let's Go),
// 135 (Legends: Arceus), 140 (Scarlet / Violet) and 145 (Legends: Z-A) are read; every node has to be read to its last byte, so another version is an error, not nonsense.
using System;
using System.Collections.Generic;
using System.IO;

namespace PcMusic
{
    /// <summary>Little-endian values of a byte array. Past its end: InvalidDataException.</summary>
    internal struct ByteCursor
    {
        readonly byte[] bytes;
        internal int At;
        readonly int end;
        internal ByteCursor(byte[] bytes, int at, int length)
        {
            if (at < 0 || length < 0 || at > bytes.Length - length) throw Cut();
            this.bytes = bytes; At = at; end = at + length;
        }
        static InvalidDataException Cut() => new InvalidDataException("The file is cut off or damaged.");
        internal int Left => end - At;
        int Take(int n) { if (n < 0 || n > end - At) throw Cut(); int p = At; At += n; return p; }
        internal void Skip(int n) => Take(n);
        internal byte U8() => bytes[Take(1)];
        internal ushort U16() => BitConverter.ToUInt16(bytes, Take(2));
        internal uint U32() => BitConverter.ToUInt32(bytes, Take(4));
        internal int I32() => BitConverter.ToInt32(bytes, Take(4));
        internal float F32() => BitConverter.ToSingle(bytes, Take(4));
        internal double F64() => BitConverter.ToDouble(bytes, Take(8));
        /// <summary>7 bits a byte, the highest first.</summary>
        internal uint Var()
        {
            uint v = 0;
            for (int i = 0; i < 5; i++) { byte b = U8(); v = v << 7 | (uint)(b & 127); if (b < 128) return v; }
            throw Cut();
        }
        /// <summary>A count of things of at least so many bytes each: never more than fit.</summary>
        internal int Count(uint n, int each) { if (n > (uint)(Left / each)) throw Cut(); return (int)n; }
        internal int Count(int each) => Count(U32(), each);
        internal void ZeroText() { while (U8() != 0) { } }
    }

    internal sealed class WwiseClip
    {
        internal uint Media;
        /// <summary>ms: where the sound's first sample would lie on the segment, what is cut at its start and (negative) at its end, its whole length.</summary>
        internal double PlayAt, TrimStart, TrimEnd, Length;
        /// <summary>Volume over the clip's own time (s): kind 0 volume, 3 fade in, 4 fade out.</summary>
        internal List<(int kind, (float time, float value, int curve)[] points)> Curves;
    }

    internal sealed class WwiseNode
    {
        internal uint Id, Parent;
        internal byte Type;
        internal float Volume, Speed = 1f;                  // dB; with the make-up gain
        internal int Loop = 1;                              // a sound: 0 for ever
        /// <summary>Per state group: the values that change something, and to which state object.</summary>
        internal (uint group, (uint value, uint state)[] list)[] States = Array.Empty<(uint, (uint, uint)[])>();
        internal uint[] Children = Array.Empty<uint>();
        // event: the actions; action: what it does
        internal int Action;
        internal uint Target, Group, Value;
        // segment
        internal double Duration, Entry, Exit;
        // track (or sound): clips; a switching track: which value of its group each list belongs to
        internal List<WwiseClip>[] Clips;
        internal uint SwitchGroup, SwitchDefault;
        internal uint[] SwitchValues;
        // playlist, in reading order; Children of an item are the following ones
        internal (uint segment, int children, int order, int loop)[] Playlist;
        // music switch: its groups, and per outcome the value of every group (0: any) and the child
        internal uint[] Groups;
        internal (uint[] values, uint child)[] Outcomes;
        // state: its volume
        internal float StateVolume;
    }

    internal sealed class WwiseMusicBank
    {
        internal const byte StateType = 1, SoundType = 2, ActionType = 3, EventType = 4, SegmentType = 10, TrackType = 11, SwitchType = 12, PlaylistType = 13;
        const uint EntryCue = 43573010, ExitCue = 1539036744;       // (every segment has these two)
        const int Largest = 64 << 20;

        internal readonly Dictionary<uint, WwiseNode> Nodes = new Dictionary<uint, WwiseNode>();
        /// <summary>Sounds that lie in the bank itself.</summary>
        internal readonly Dictionary<uint, (long at, int size)> Inside = new Dictionary<uint, (long, int)>();
        internal uint Version { get; private set; }

        /// <summary>The names in a bank are kept as this number of their lower-case letters.</summary>
        internal static uint Hash(string name)
        {
            uint h = 2166136261;
            foreach (char c in name) h = unchecked(h * 16777619) ^ (c is >= 'A' and <= 'Z' ? (char)(c + 32) : c);
            return h;
        }

        internal WwiseMusicBank(string path)
        {
            using var s = PcConvert.PackFiles.OpenRead(path);
            var head = new byte[8];
            byte[] index = null, tree = null;
            long data = -1, dataSize = 0;
            while (s.Position <= s.Length - 8)
            {
                s.ReadExactly(head);
                uint tag = BitConverter.ToUInt32(head, 0);
                long size = BitConverter.ToUInt32(head, 4), next = s.Position + size;
                if (next > s.Length) throw new InvalidDataException("The sound bank is cut off.");
                if (tag == 0x44484b42) Version = BitConverter.ToUInt32(Read(s, size), 0);                       // BKHD
                else if (tag == 0x58444944) index = Read(s, size);                                              // DIDX
                else if (tag == 0x41544144) { data = s.Position; dataSize = size; }                             // DATA
                else if (tag == 0x43524948) tree = Read(s, size);                                               // HIRC
                s.Position = next;
            }
            if (Version is not (128 or 135 or 140 or 145)) throw new InvalidDataException("This version of sound bank (" + Version + ") is not known.");
            if (tree == null) throw new InvalidDataException("The sound bank has no music in it.");
            if (index != null && data >= 0)
                for (int i = 0; i + 12 <= index.Length; i += 12)
                {
                    long at = BitConverter.ToUInt32(index, i + 4), size = BitConverter.ToUInt32(index, i + 8);
                    if (at + size <= dataSize && size <= int.MaxValue) Inside[BitConverter.ToUInt32(index, i)] = (data + at, (int)size);
                }
            var all = new ByteCursor(tree, 0, tree.Length);
            int count = all.Count(9);
            for (int i = 0; i < count; i++)
            {
                byte type = all.U8();
                int size = all.Count(1);
                var c = new ByteCursor(tree, all.At, size);
                all.Skip(size);
                var n = Node(type, ref c, Version);
                if (n == null) continue;
                if (c.Left != 0) throw new InvalidDataException("The sound bank is damaged (a node of kind " + type + ").");
                Nodes[n.Id] = n;
            }
        }

        static byte[] Read(Stream s, long size)
        {
            if (size is < 4 or > Largest) throw new InvalidDataException("The sound bank is damaged.");
            var b = new byte[size];
            s.ReadExactly(b);
            return b;
        }

        static WwiseNode Node(byte type, ref ByteCursor c, uint version)
        {
            if (type is not (StateType or SoundType or ActionType or EventType or SegmentType or TrackType or SwitchType or PlaylistType)) return null;
            var n = new WwiseNode { Type = type, Id = c.U32() };
            switch (type)
            {
                case StateType:
                {
                    int count = c.U16();
                    c.Count((uint)count, 6);
                    var ids = new int[count];
                    for (int i = 0; i < count; i++) ids[i] = c.U16();
                    for (int i = 0; i < count; i++) { float v = c.F32(); if (ids[i] == 0) n.StateVolume = Sane(v); }
                    break;
                }
                case EventType:
                    n.Children = new uint[c.Count(c.Var(), 4)];
                    for (int i = 0; i < n.Children.Length; i++) n.Children[i] = c.U32();
                    break;
                case ActionType:
                    n.Action = c.U16();
                    n.Target = c.U32();
                    c.U8();
                    Properties(ref c, null);
                    if (n.Action >> 8 is 0x12 or 0x19) { n.Group = c.U32(); n.Value = c.U32(); }        // set state / switch
                    c.Skip(c.Left);
                    break;
                case SoundType:
                {
                    var clip = new WwiseClip { Media = Source(ref c) };
                    n.Clips = new[] { new List<WwiseClip> { clip } };
                    Basics(ref c, n, version);
                    break;
                }
                case SegmentType:
                {
                    Music(ref c, n, version);
                    n.Exit = n.Duration = Time(c.F64());
                    int marks = c.Count(13);
                    for (int i = 0; i < marks; i++)
                    {
                        uint id = c.U32();
                        double at = Time(c.F64());
                        if (version <= 136) c.Skip(c.Count(1)); else c.ZeroText();
                        if (id == EntryCue) n.Entry = at; else if (id == ExitCue) n.Exit = at;
                    }
                    break;
                }
                case TrackType: Track(ref c, n, version); break;
                case PlaylistType:
                {
                    Transitions(ref c, n, version);
                    n.Playlist = new (uint, int, int, int)[c.Count(30)];
                    for (int i = 0; i < n.Playlist.Length; i++)
                    {
                        uint segment = c.U32();
                        c.U32();
                        int children = c.I32(), order = c.I32(), loop = (short)c.U16();
                        c.Skip(4 + 4 + 2 + 2);
                        if (children < 0 || children > n.Playlist.Length) throw new InvalidDataException("The sound bank is damaged (a playlist).");
                        n.Playlist[i] = (segment, children, order, loop);
                    }
                    break;
                }
                case SwitchType:
                {
                    Transitions(ref c, n, version);
                    c.U8();
                    n.Groups = new uint[c.Count(5)];
                    for (int i = 0; i < n.Groups.Length; i++) n.Groups[i] = c.U32();
                    c.Skip(n.Groups.Length);
                    int size = c.Count(1);
                    c.U8();
                    if (n.Groups.Length > 64 || size % 12 != 0 || size > c.Left) throw new InvalidDataException("The sound bank is damaged (a music switch).");
                    var table = new (uint key, uint child)[size / 12];
                    for (int i = 0; i < table.Length; i++) { table[i] = (c.U32(), c.U32()); c.Skip(4); }
                    var list = new List<(uint[], uint)>();
                    int left = 1_000_000;                          // (the games: 1112)
                    Outcome(table, 0, 0, new uint[n.Groups.Length], list, ref left);
                    n.Outcomes = list.ToArray();
                    break;
                }
            }
            return n;
        }

        // `left`: how many steps may still come; in a damaged table many entries can lead to the same ones
        static void Outcome((uint key, uint child)[] table, int at, int depth, uint[] path, List<(uint[], uint)> list, ref int left)
        {
            if (at >= table.Length || list.Count > 100_000 || --left < 0) throw new InvalidDataException("The sound bank is damaged (a music switch).");
            var (key, child) = table[at];
            if (depth > 0) path[depth - 1] = key;
            if (depth == path.Length) { list.Add(((uint[])path.Clone(), child)); return; }
            int first = (int)(child & 0xffff), count = (int)(child >> 16);
            if (count > 0 && first <= at) throw new InvalidDataException("The sound bank is damaged (a music switch).");
            for (int i = 0; i < count; i++) Outcome(table, first + i, depth + 1, path, list, ref left);
        }

        static float Sane(float v) => v is >= -200f and <= 200f ? v : 0f;
        /// <summary>ms; a day is longer than any music.</summary>
        static double Time(double ms) => ms is >= -86_400_000 and <= 86_400_000 ? ms : throw new InvalidDataException("The sound bank is damaged (a time).");

        static void Properties(ref ByteCursor c, WwiseNode n)
        {
            int count = c.U8();
            c.Count((uint)count, 5);
            Span<byte> ids = stackalloc byte[255];
            for (int i = 0; i < count; i++) ids[i] = c.U8();
            for (int i = 0; i < count; i++)
            {
                float v = c.F32();
                if (n == null) continue;
                if (ids[i] is 0 or 6) n.Volume += Sane(v);                                  // volume, make-up gain
                else if (ids[i] == 0x36 && v is > 0.05f and < 20f) n.Speed = v;             // playing speed
                else if (ids[i] == 0x3a) n.Loop = BitConverter.SingleToInt32Bits(v);
            }
            count = c.U8();
            c.Skip(count);
            c.Skip(8 * count);
        }

        static uint Source(ref ByteCursor c)
        {
            uint plugin = c.U32();
            c.U8();
            uint media = c.U32();
            c.Skip(5);
            if ((plugin & 15) == 2) c.Skip(c.Count(1));
            return media;
        }

        // What every node has: effects, bus, parent, properties, place, sends, limits, states, curves.
        static void Basics(ref ByteCursor c, WwiseNode n, uint version)
        {
            c.U8();
            int effects = c.U8();
            if (effects > 0) c.Skip(1 + 7 * effects);
            if (version > 136) { c.U8(); c.Skip(6 * c.U8()); }
            c.Skip(1 + 4);
            n.Parent = c.U32();
            c.U8();
            Properties(ref c, n);
            int place = c.U8();
            if ((place & 1) != 0 && (place >> (version > 129 ? 1 : 3) & 1) != 0)
            {
                c.U8();
                if (version <= 129) c.U32();
                else if ((place >> 5 & 3) != 0)
                {
                    c.Skip(5);
                    c.Skip(16 * c.Count(16));
                    c.Skip(20 * c.Count(20));
                }
            }
            if ((c.U8() & 8) != 0) c.Skip(16);
            if (version > 134) c.U32();
            c.Skip(6);
            for (int i = c.Count(c.Var(), 3); i > 0; i--) { c.Var(); c.Skip(2); }
            n.States = new (uint, (uint, uint)[])[c.Count(c.Var(), 6)];
            for (int i = 0; i < n.States.Length; i++)
            {
                uint group = c.U32();
                c.U8();
                var list = new (uint, uint)[c.Count(c.Var(), 8)];
                for (int j = 0; j < list.Length; j++) list[j] = (c.U32(), c.U32());
                n.States[i] = (group, list);
            }
            for (int i = c.U16(); i > 0; i--)
            {
                c.Skip(6);
                c.Var();
                c.Skip(5);
                c.Skip(12 * c.U16());
            }
        }

        static void Music(ref ByteCursor c, WwiseNode n, uint version)
        {
            c.U8();
            Basics(ref c, n, version);
            n.Children = new uint[c.Count(4)];
            for (int i = 0; i < n.Children.Length; i++) n.Children[i] = c.U32();
            c.Skip(8 + 8 + 4 + 2 + 1);
            c.Skip(24 * c.Count(24));
        }

        // (How playlists go from one segment to the next. In all five games every playlist has the one plain rule: the next segment's entry lies on the exit of the one before, what
        // is before the entry and after the exit is heard over the other, no fades. So nothing of it is kept.)
        static void Transitions(ref ByteCursor c, WwiseNode n, uint version)
        {
            Music(ref c, n, version);
            for (int rules = c.Count(50); rules > 0; rules--)
            {
                c.Skip(4 * c.Count(4));
                c.Skip(4 * c.Count(4));
                c.Skip(21 + 20 + (version > 132 ? 2 : 0) + 4);
                if (c.U8() != 0) c.Skip(4 + 12 + 12 + 2);
            }
        }

        static void Track(ref ByteCursor c, WwiseNode n, uint version)
        {
            c.U8();
            for (int i = c.Count(14); i > 0; i--) Source(ref c);
            var clips = new WwiseClip[c.Count(version > 132 ? 44 : 40)];
            var of = new uint[clips.Length];
            for (int i = 0; i < clips.Length; i++)
            {
                of[i] = c.U32();
                clips[i] = new WwiseClip { Media = c.U32() };
                if (version > 132) c.U32();
                clips[i].PlayAt = Time(c.F64()); clips[i].TrimStart = Time(c.F64()); clips[i].TrimEnd = Time(c.F64()); clips[i].Length = Time(c.F64());
            }
            uint lists = clips.Length > 0 ? c.U32() : 0;
            if (lists > 4096) throw new InvalidDataException("The sound bank is damaged (a music track).");
            for (int i = c.Count(12); i > 0; i--)
            {
                uint clip = c.U32();
                int kind = c.I32();
                var points = new (float, float, int)[c.Count(12)];
                for (int j = 0; j < points.Length; j++) points[j] = (c.F32(), c.F32(), c.I32());
                if (clip < clips.Length && points.Length > 0 && kind is 0 or 3 or 4)
                    (clips[clip].Curves ??= new List<(int, (float, float, int)[])>()).Add((kind, points));
            }
            Basics(ref c, n, version);
            byte way = c.U8();
            if (way == 3)
            {
                c.U8();
                n.SwitchGroup = c.U32();
                n.SwitchDefault = c.U32();
                n.SwitchValues = new uint[c.Count(4)];
                for (int i = 0; i < n.SwitchValues.Length; i++) n.SwitchValues[i] = c.U32();
                c.Skip(12 + 4 + 4 + 12);
            }
            c.Skip(4);
            n.Clips = new List<WwiseClip>[Math.Max(1, (int)lists)];
            for (int i = 0; i < n.Clips.Length; i++) n.Clips[i] = new List<WwiseClip>();
            for (int i = 0; i < clips.Length; i++) if (of[i] < n.Clips.Length && clips[i].Media != 0) n.Clips[of[i]].Add(clips[i]);
        }
    }

    /// <summary>Where the games keep their sounds: packages (.pck), loose .wem files, banks.</summary>
    internal sealed class WwiseMedia
    {
        readonly Dictionary<uint, (string path, long at, int size)> places = new Dictionary<uint, (string, long, int)>(), inBanks = new Dictionary<uint, (string, long, int)>();
        readonly string folder;

        internal WwiseMedia(string folder) { this.folder = folder; }

        internal void Add(string bank, WwiseMusicBank from)
        {
            if (PcConvert.PackFiles.Locate(bank, out string file, out long at, out _))
                foreach (var (id, p) in from.Inside) if (inBanks.TryAdd(id, (file, at + p.at, p.size))) sources[id] = (Path.GetFileName(bank), at);
        }

        // sounds of a bank or a file of their own: its name in the folder, and where that file begins in the one on the disk
        readonly Dictionary<uint, (string name, long at)> sources = new Dictionary<uint, (string, long)>();
        internal (string name, long at) Source(uint id) => sources[id];

        internal void AddPackage(string path)
        {
            using var s = File.OpenRead(path);
            var head = new byte[28];
            if (s.Length < 28) throw new InvalidDataException("The sound package " + Path.GetFileName(path) + " is cut off.");
            s.ReadExactly(head);
            if (BitConverter.ToUInt32(head, 0) != 0x4b504b41) throw new InvalidDataException(Path.GetFileName(path) + " is no sound package.");
            long size = BitConverter.ToUInt32(head, 4), names = BitConverter.ToUInt32(head, 12), banks = BitConverter.ToUInt32(head, 16), streams = BitConverter.ToUInt32(head, 20);
            // (a fourth table, of sounds named by 64 bits, when its size is there and all sizes add up)
            bool four = 20 + names + banks + streams + BitConverter.ToUInt32(head, 24) == size;
            long at = (four ? 28 : 24) + names + banks;
            if (streams < 4 || at + streams > s.Length || streams > 1 << 28) throw new InvalidDataException("The sound package " + Path.GetFileName(path) + " is damaged.");
            var table = new byte[streams];
            s.Position = at;
            s.ReadExactly(table);
            var c = new ByteCursor(table, 0, table.Length);
            for (int i = c.Count(20); i > 0; i--)
            {
                uint id = c.U32();
                long unit = c.U32(), length = c.U32(), first = unit * c.U32();
                c.U32();
                if (length <= int.MaxValue && first >= 0 && first <= s.Length - length) places.TryAdd(id, (path, first, (int)length));
            }
        }

        internal (string path, long at, int size)? Find(uint id)
        {
            if (places.TryGetValue(id, out var p)) return p;
            if (PcConvert.PackFiles.Locate(Path.Combine(folder, id + ".wem"), out string file, out long at, out long length) && length is > 0 and <= int.MaxValue)
            {
                sources[id] = (id + ".wem", at);
                return (file, at, (int)length);
            }
            // (last: of a streamed sound a bank has only the beginning)
            return inBanks.TryGetValue(id, out p) ? p : null;
        }
    }
}
