// Music of the Nintendo DS games: the file Lustre keeps (one per game, ".ldsm"). Owned code.
//
// The games store the same waves again for every piece (Black: 34 MB, 4.6 MB without the copies), so one file holds each wave once, as the game had it, and per
// piece its sequence and the instrument entries it uses:
//   "LDSM", version, pieces, waves, long place of the lists | waves and pieces, one after the other | lists
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PcMusic
{
    internal sealed class NdsStoreWriter : IDisposable
    {
        public const int Magic = 0x4D53444C, Version = 1;
        readonly BinaryWriter file;
        readonly BinaryWriter waveList = new BinaryWriter(new MemoryStream()), pieceList = new BinaryWriter(new MemoryStream());
        readonly Dictionary<string, int> known = new Dictionary<string, int>();
        readonly HashSet<string> pieces = new HashSet<string>(), sequences = new HashSet<string>();
        readonly SHA256 sha = SHA256.Create();
        int waveCount, pieceCount;

        public NdsStoreWriter(string path)
        {
            file = new BinaryWriter(File.Create(path));
            file.Write(new byte[24]);
        }

        public int AddWave(in NdsRawWave w)
        {
            string key = Convert.ToBase64String(sha.ComputeHash(w.Data)) + w.Kind + "," + w.Timer + "," + w.Loops + "," + w.LoopStart + "," + w.Length;
            if (known.TryGetValue(key, out int n)) return n;
            waveList.Write((byte)w.Kind); waveList.Write(w.Loops); waveList.Write((ushort)w.Timer); waveList.Write(w.LoopStart); waveList.Write(w.Length);
            waveList.Write(file.BaseStream.Position); waveList.Write(w.Data.Length);
            file.Write(w.Data);
            return known[key] = waveCount++;
        }

        /// <summary>Whether a piece with the same notes is there already, whatever its instruments.</summary>
        public bool HasNotes(NdsSong song) => sequences.Contains(Convert.ToBase64String(sha.ComputeHash(song.Sequence)));

        /// <summary>The same text for the same music (its regions' Source: `wave` says which one each is).</summary>
        public string Key(NdsSong song, Func<int, string> wave)
        {
            var t = new System.Text.StringBuilder(Convert.ToBase64String(sha.ComputeHash(song.Sequence)));
            t.Append(song.Priority).Append(',').Append(song.Channels);
            foreach (var g in song.Regions)
            {
                t.Append(';').Append(g.Program).Append(',').Append(g.Low).Append(',').Append(g.High).Append(',').Append(g.Type).Append(',').Append(g.Root).Append(',').Append(g.Attack).Append(',').Append(g.Decay);
                t.Append(',').Append(g.Sustain).Append(',').Append(g.Release).Append(',').Append(g.Pan).Append(',').Append(g.Type == NdsRegion.Wave ? wave(g.Source) : g.Source.ToString());
            }
            return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.ASCII.GetBytes(t.ToString())));
        }

        /// <summary>A piece that was not wanted: its notes count as there all the same.</summary>
        public void LeftOut(NdsSong song) => sequences.Add(Convert.ToBase64String(sha.ComputeHash(song.Sequence)));

        /// <summary>Adds a piece (its regions' Source are numbers from AddWave); false when the same music is there already under another name.</summary>
        public bool AddSong(string name, NdsSong song, long frames, bool loops)
        {
            var m = new BinaryWriter(new MemoryStream());
            m.Write((ushort)song.Priority); m.Write((ushort)song.Channels);
            m.Write(song.Regions.Length);
            foreach (var g in song.Regions)
            {
                m.Write(g.Program); m.Write(g.Low); m.Write(g.High); m.Write(g.Type); m.Write(g.Root); m.Write(g.Attack); m.Write(g.Decay); m.Write(g.Sustain);
                m.Write(g.Release); m.Write(g.Pan); m.Write((byte)0); m.Write(g.Source);
            }
            m.Write(song.Sequence.Length);
            m.Write(song.Sequence);
            var b = ((MemoryStream)m.BaseStream).ToArray();
            if (!pieces.Add(Convert.ToBase64String(sha.ComputeHash(b)))) return false;
            sequences.Add(Convert.ToBase64String(sha.ComputeHash(song.Sequence)));
            Piece(name, 0, song.Volume, loops, frames, b.Length);
            file.Write(b);
            return true;
        }

        /// <summary>Adds a piece of Mystery Dungeon (its regions' Source are numbers from AddWave).</summary>
        public bool AddSong(string name, DseSong song, long frames, bool loops)
        {
            var m = new BinaryWriter(new MemoryStream());
            m.Write(song.Regions.Length);
            foreach (var g in song.Regions)
            {
                m.Write(g.Program); m.Write(g.Low); m.Write(g.High); m.Write(g.Softest); m.Write(g.Loudest); m.Write(g.Root); m.Write(g.Group); m.Write(g.BendRange);
                m.Write(g.Volume); m.Write(g.Pan); m.Write(g.AttackLevel); m.Write(g.Attack); m.Write(g.Hold); m.Write(g.Decay); m.Write(g.Sustain); m.Write(g.Fade);
                m.Write(g.Release); m.Write(g.Slower); m.Write(g.Tune); m.Write(g.Source);
            }
            foreach (ushort t in song.Times) m.Write(t);
            m.Write(song.Most);
            m.Write(song.Tracks.Length);
            foreach (int t in song.Tracks) m.Write(t);
            m.Write(song.Commands);
            var b = ((MemoryStream)m.BaseStream).ToArray();
            if (!pieces.Add(Convert.ToBase64String(sha.ComputeHash(b)))) return false;
            Piece(name, 2, 127, loops, frames, b.Length);
            file.Write(b);
            return true;
        }

        public void AddStream(string name, NdsPart data, long frames, bool loops)
        {
            Piece(name, 1, 127, loops, frames, (int)data.Length);
            for (long at = 0; at < data.Length; at += 1 << 20) file.Write(data.Bytes(at, Math.Min(1 << 20, data.Length - at)));
        }

        void Piece(string name, int kind, int volume, bool loops, long frames, int length)
        {
            pieceList.Write(name); pieceList.Write((byte)kind); pieceList.Write((byte)volume); pieceList.Write(loops); pieceList.Write(frames);
            pieceList.Write(file.BaseStream.Position); pieceList.Write(length);
            pieceCount++;
        }

        public void Finish()
        {
            long at = file.BaseStream.Position;
            waveList.Flush(); pieceList.Flush();
            file.Write(((MemoryStream)waveList.BaseStream).ToArray());
            file.Write(((MemoryStream)pieceList.BaseStream).ToArray());
            file.BaseStream.Position = 0;
            file.Write(Magic); file.Write(Version); file.Write(pieceCount); file.Write(waveCount); file.Write(at);
            file.Flush();
        }

        public void Dispose() { file.Dispose(); sha.Dispose(); }
    }

    internal static class NdsStore
    {
        const int WaveEntry = 24;
        const int LargestPiece = 64 << 20;     // bytes of a piece's waves, and samples (the games: 0.4 and 0.7 million)
        static InvalidDataException Broken() => new InvalidDataException("The imported music of this DS game is damaged; import the game's music again.");

        public static ITrackReader Open(string path, string part, bool light)
        {
            FileStream s = null;
            try
            {
                s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                var r = new BinaryReader(s, Encoding.UTF8);
                if (s.Length < 24 || r.ReadInt32() != NdsStoreWriter.Magic || r.ReadInt32() != NdsStoreWriter.Version) throw Broken();
                int pieces = r.ReadInt32(), waves = r.ReadInt32();
                long lists = r.ReadInt64();
                if (pieces < 0 || waves < 0 || lists < 24 || lists + (long)waves * WaveEntry > s.Length) throw Broken();
                s.Position = lists + (long)waves * WaveEntry;
                for (int i = 0; i < pieces; i++)
                {
                    string name = r.ReadString();
                    int kind = r.ReadByte(), volume = r.ReadByte();
                    bool loops = r.ReadBoolean();
                    long frames = r.ReadInt64(), at = r.ReadInt64();
                    int length = r.ReadInt32();
                    if (name != part) continue;
                    if (at < 24 || length < 8 || at + length > lists || volume > 127) throw Broken();
                    if (kind == 1)
                    {
                        var stream = new NdsStream(new NdsPart(s, at, length), s);
                        s = null;
                        return stream;
                    }
                    if (kind == 2) return new NdsTrack(new DseSynth(ReadDse(s, r, at, length, lists, waves), light), frames, loops);
                    return new NdsTrack(new NdsSynth(ReadSong(s, r, at, length, volume, lists, waves), light), frames, loops);
                }
                throw new InvalidDataException("The imported music has no piece called " + part + "; import the game's music again.");
            }
            catch (EndOfStreamException) { throw Broken(); }
            finally { s?.Dispose(); }
        }

        static NdsSong ReadSong(FileStream s, BinaryReader r, long at, int length, int volume, long lists, int waves)
        {
            s.Position = at;
            var song = new NdsSong { Volume = volume, Priority = r.ReadUInt16(), Channels = r.ReadUInt16() };
            int n = r.ReadInt32();
            if (n < 0 || n * 16L > length) throw Broken();
            song.Regions = new NdsRegion[n];
            var own = new Dictionary<int, int>();
            var list = new List<int>();
            for (int i = 0; i < n; i++)
            {
                ref var g = ref song.Regions[i];
                g.Program = r.ReadUInt16(); g.Low = r.ReadByte(); g.High = r.ReadByte(); g.Type = r.ReadByte(); g.Root = r.ReadByte(); g.Attack = r.ReadByte();
                g.Decay = r.ReadByte(); g.Sustain = r.ReadByte(); g.Release = r.ReadByte(); g.Pan = r.ReadByte(); r.ReadByte(); g.Source = r.ReadInt32();
                if (g.Type != NdsRegion.Wave) continue;
                if ((uint)g.Source >= (uint)waves) throw Broken();
                if (!own.TryGetValue(g.Source, out int k)) { own[g.Source] = k = list.Count; list.Add(g.Source); }
                g.Source = k;
            }
            int bytes = r.ReadInt32();
            if (bytes < 0 || s.Position + bytes > at + length) throw Broken();
            song.Sequence = r.ReadBytes(bytes);

            song.Waves = ReadWaves(s, r, list, lists, out song.Samples);
            return song;
        }

        static DseSong ReadDse(FileStream s, BinaryReader r, long at, int length, long lists, int waves)
        {
            s.Position = at;
            var song = new DseSong();
            int n = r.ReadInt32();
            if (n < 0 || n * 24L + 520 > length) throw Broken();
            song.Regions = new DseRegion[n];
            var own = new Dictionary<int, int>();
            var list = new List<int>();
            for (int i = 0; i < n; i++)
            {
                ref var g = ref song.Regions[i];
                g.Program = r.ReadByte(); g.Low = r.ReadByte(); g.High = r.ReadByte(); g.Softest = r.ReadByte(); g.Loudest = r.ReadByte(); g.Root = r.ReadByte(); g.Group = r.ReadByte();
                g.BendRange = r.ReadByte(); g.Volume = r.ReadByte(); g.Pan = r.ReadByte(); g.AttackLevel = r.ReadByte(); g.Attack = r.ReadByte(); g.Hold = r.ReadByte(); g.Decay = r.ReadByte();
                g.Sustain = r.ReadByte(); g.Fade = r.ReadByte(); g.Release = r.ReadByte(); g.Slower = r.ReadByte(); g.Tune = r.ReadInt16(); g.Source = r.ReadInt32();
                if ((g.Volume | g.Pan | g.AttackLevel | g.Attack | g.Hold | g.Decay | g.Sustain | g.Fade | g.Release) > 127 || (uint)g.Source >= (uint)waves) throw Broken();
                if (!own.TryGetValue(g.Source, out int k)) { own[g.Source] = k = list.Count; list.Add(g.Source); }
                g.Source = k;
            }
            song.Times = new ushort[128];
            for (int i = 0; i < 128; i++) song.Times[i] = r.ReadUInt16();
            song.Most = r.ReadBytes(256);
            int tracks = r.ReadInt32();
            long rest = at + length - s.Position - tracks * 4L;
            if (tracks < 2 || tracks > 65 || rest < 0) throw Broken();
            song.Tracks = new int[tracks];
            for (int i = 0; i < tracks; i++)
            {
                song.Tracks[i] = r.ReadInt32();
                if (song.Tracks[i] < (i == 0 ? 0 : song.Tracks[i - 1]) || song.Tracks[i] > rest) throw Broken();
            }
            song.Commands = r.ReadBytes((int)rest);
            if (song.Commands.Length < rest) throw Broken();
            song.Waves = ReadWaves(s, r, list, lists, out song.Samples);
            return song;
        }

        /// <summary>Reads and decodes the waves of a piece, one behind the other.</summary>
        static NdsVoiceWave[] ReadWaves(FileStream s, BinaryReader r, List<int> list, long lists, out float[] all)
        {
            var made = new NdsVoiceWave[list.Count];
            var raw = new NdsRawWave[list.Count];
            long samples = NdsSong.Pad, bytes = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                s.Position = lists + (long)list[i] * WaveEntry;
                ref var w = ref raw[i];
                w.Kind = r.ReadByte(); w.Loops = r.ReadBoolean(); w.Timer = r.ReadUInt16(); w.LoopStart = r.ReadInt32(); w.Length = r.ReadInt32();
                long place = r.ReadInt64();
                int size = r.ReadInt32();
                long need = w.Kind == NdsRawWave.Pcm8 ? w.Length : w.Kind == NdsRawWave.Pcm16 ? w.Length * 2L : 4 + w.Length / 2L;
                if (w.Kind > 2 || w.Length <= 0 || w.LoopStart < 0 || w.LoopStart >= w.Length || w.Timer < 1 || place < 24 || size < need || place > lists - size) throw Broken();
                long next = samples + w.Length + 3 * NdsSong.Pad;
                if ((bytes += size) > LargestPiece || next > LargestPiece) throw Broken();
                s.Position = place;
                w.Data = r.ReadBytes(size);
                made[i] = new NdsVoiceWave { First = (int)Math.Min(samples, int.MaxValue), Length = w.Length, LoopStart = w.LoopStart, Loops = w.Loops, Timer = w.Timer };
                samples = next;
            }
            all = new float[samples];
            for (int i = 0; i < raw.Length; i++) NdsWaves.Decode(raw[i], all, made[i].First);
            return made;
        }
    }

    /// <summary>A sequenced piece being played.</summary>
    internal sealed class NdsTrack : ITrackReader
    {
        public readonly NdsMixer Synth;
        public NdsTrack(NdsMixer synth, long frames, bool loops) { Synth = synth; Frames = frames; Loops = loops; }
        public int Rate => NdsMixer.Rate;
        public int Channels => 2;
        public long Frames { get; }
        public bool Loops { get; }
        public int Read(float[] buffer, int frames) => Synth.Read(buffer, Math.Min(frames, buffer.Length / 2));
        public void Restart() => Synth.Restart();
        public void Dispose() { }
    }

    /// <summary>A streamed piece (STRM: blocks of waves, one channel after the other) being played, read from the file block by block.</summary>
    internal sealed class NdsStream : ITrackReader
    {
        readonly NdsPart data;
        readonly IDisposable owner;
        readonly int kind, blocks, blockBytes, blockFrames, lastBytes, lastFrames;
        readonly long start, loopStart, whole;
        readonly float[] left;
        readonly byte[] raw;
        int block, at, have;
        long skip;

        public int Rate { get; }
        public int Channels { get; }
        public long Frames { get; }
        public bool Loops { get; }

        public NdsStream(NdsPart data, IDisposable owner)
        {
            this.data = data; this.owner = owner;
            var h = data.Bytes(0, 0x50);
            if (Encoding.ASCII.GetString(h, 0, 4) != "STRM" || Encoding.ASCII.GetString(h, 0x10, 4) != "HEAD") throw NdsPart.Broken("a streamed piece cannot be read");
            kind = h[0x18]; Channels = h[0x1A]; Rate = BitConverter.ToUInt16(h, 0x1C);
            loopStart = BitConverter.ToUInt32(h, 0x20); Frames = BitConverter.ToUInt32(h, 0x24); start = BitConverter.ToUInt32(h, 0x28);
            uint n = BitConverter.ToUInt32(h, 0x2C), size = BitConverter.ToUInt32(h, 0x30), count = BitConverter.ToUInt32(h, 0x34), lastSize = BitConverter.ToUInt32(h, 0x38), lastCount = BitConverter.ToUInt32(h, 0x3C);
            Loops = h[0x19] != 0 && loopStart < Frames;
            if (n == 1) { count = lastCount; size = lastSize; }     // (one block is the last one: what is said of the others means nothing)
            if (kind > 2 || Channels < 1 || Channels > 2 || Rate < 1000 || Rate > 100000 || n < 1 || n > 1 << 24 || count < 1 || size < 1 || lastSize < 1
                || Need(count) > size || Need(lastCount) > lastSize || Frames <= 0 || Frames != (n - 1L) * count + lastCount || start + (n - 1L) * size * Channels + (long)lastSize * Channels > data.Length)
                throw NdsPart.Broken("a streamed piece cannot be read");
            if (kind != NdsRawWave.Adpcm && n == 1 && lastSize == Need(Frames) && !Loops)
            {
                // plain samples can lie there as one block of many megabytes: read it in pieces
                whole = lastSize;
                count = 8192; size = (uint)Need(count);
                n = (uint)((Frames + count - 1) / count);
                lastCount = (uint)(Frames - (n - 1L) * count); lastSize = (uint)Need(lastCount);
            }
            if (size > 1 << 20 || lastSize > 1 << 20) throw NdsPart.Broken("a streamed piece cannot be read");
            blocks = (int)n; blockBytes = (int)size; blockFrames = (int)count; lastBytes = (int)lastSize; lastFrames = (int)lastCount;
            raw = new byte[Math.Max(blockBytes, lastBytes)];
            left = new float[Math.Max(blockFrames, lastFrames) * 2];
        }

        long Need(long frames) => kind == NdsRawWave.Pcm8 ? frames : kind == NdsRawWave.Pcm16 ? frames * 2 : 4 + (frames + 1) / 2;

        void Load()
        {
            bool last = block == blocks - 1;
            int size = last ? lastBytes : blockBytes;
            have = last ? lastFrames : blockFrames;
            at = 0;
            for (int c = 0; c < Channels; c++)
            {
                data.Into(raw, whole > 0 ? start + (long)block * blockBytes + c * whole : start + (long)block * blockBytes * Channels + (long)c * size, size);
                int to = c * (left.Length / 2);
                if (kind == NdsRawWave.Adpcm) NdsWaves.Adpcm(raw, 0, left, to, have);
                else if (kind == NdsRawWave.Pcm16) for (int i = 0; i < have; i++) left[to + i] = (short)(raw[2 * i] | raw[2 * i + 1] << 8) * (1f / 32768);
                else for (int i = 0; i < have; i++) left[to + i] = (sbyte)raw[i] * (1f / 128);
            }
            block++;
        }

        public int Read(float[] buffer, int frames)
        {
            int made = 0, right = left.Length / 2, channels = Channels;
            frames = Math.Min(frames, buffer.Length / channels);
            while (made < frames)
            {
                if (at == have)
                {
                    if (block == blocks)
                    {
                        if (!Loops) break;
                        block = (int)(loopStart / blockFrames); skip = loopStart % blockFrames;
                    }
                    Load();
                    at = (int)skip; skip = 0;
                }
                int n = Math.Min(frames - made, have - at);
                if (channels == 1) Array.Copy(left, at, buffer, made, n);
                else for (int i = 0; i < n; i++) { buffer[2 * (made + i)] = left[at + i]; buffer[2 * (made + i) + 1] = left[right + at + i]; }
                at += n; made += n;
            }
            return made;
        }

        public void Restart() { block = at = have = 0; skip = 0; }
        public void Dispose() => owner?.Dispose();
    }
}
