// Music of Pokémon Mystery Dungeon: Explorers of Sky: its files. Owned code, from public descriptions of the formats.
//
// The game does not use the DS maker's sound files but those of another sound driver ("DSE"): one sequence (.smd) and one set of instruments (.swd) per piece, and one
// .swd with the waves of all of them. How long an envelope step lasts is a number of a table in the driver, which is read from the player's copy too.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PcMusic
{
    /// <summary>One entry of an instrument: which wave sounds for these keys, how high, how loud, and its envelope (numbers of the table of times).</summary>
    internal struct DseRegion
    {
        public byte Program, Low, High, Softest, Loudest, Root, Group, BendRange;
        /// <summary>0..127, the instrument's and the entry's own multiplied; the place, 64 in the middle.</summary>
        public byte Volume, Pan;
        public byte AttackLevel, Attack, Hold, Decay, Sustain, Fade, Release, Slower;
        /// <summary>1/256 semitones, the correction for the wave's own rate included.</summary>
        public short Tune;
        public int Source;
    }

    /// <summary>All one piece needs to sound.</summary>
    internal sealed class DseSong
    {
        /// <summary>The commands of all tracks, one after the other; where each begins (and the end of the last).</summary>
        public byte[] Commands;
        public int[] Tracks;
        public DseRegion[] Regions = new DseRegion[0];
        /// <summary>Milliseconds of the envelope steps 0..127.</summary>
        public ushort[] Times;
        /// <summary>How many notes of a group (DseRegion.Group) may sound at once; 0: any number.</summary>
        public byte[] Most;
        public NdsVoiceWave[] Waves;
        /// <summary>null: only the timing can be run.</summary>
        public float[] Samples;
        /// <summary>The name inside the file.</summary>
        public string Name;
    }

    internal static class DseFiles
    {
        /// <summary>The driver's own rate (33513982 / 1024 Hz): a wave at this rate needs no correction. As a hardware timer it is 512.</summary>
        public const double Rate = 33513982 / 1024.0;
        const int WaveEntry = 64, RegionEntry = 48, MostTracks = 64;

        static uint U32(byte[] b, long at) => at >= 0 && at + 4 <= b.Length ? BitConverter.ToUInt32(b, (int)at) : throw NdsPart.Broken("a table of a music file ends too early");
        static int U16(byte[] b, long at) => at >= 0 && at + 2 <= b.Length ? BitConverter.ToUInt16(b, (int)at) : throw NdsPart.Broken("a table of a music file ends too early");
        static bool Is(byte[] b, long at, string word)
        {
            for (int i = 0; i < 4; i++) if (at + i >= b.Length || b[at + i] != word[i]) return false;
            return true;
        }

        /// <summary>The parts of a file: name, start of the content, length; they begin on multiples of `step` bytes.</summary>
        static IEnumerable<(string name, long at, long length)> Parts(byte[] b, long at, int step)
        {
            while (at + 16 <= b.Length)
            {
                string name = Encoding.ASCII.GetString(b, (int)at, 4);
                if (name == "eoc " || name == "eod ") yield break;
                long length = U32(b, at + 12);
                yield return (name, at + 16, length);
                at = (at + 16 + length + step - 1) / step * step;
            }
        }

        /// <summary>The table of envelope times, found by its shape: 128 rising numbers of 2 bytes from 0 to 32767 and, right behind it, 128 of 4 bytes from 0 to 2147483647.</summary>
        public static ushort[] Times(NdsPart program)
        {
            var b = program.All();
            for (int at = 0; at + 768 <= b.Length; at += 2)
            {
                if (b[at] != 0 || b[at + 1] != 0 || BitConverter.ToUInt16(b, at + 254) != 32767 || BitConverter.ToInt32(b, at + 256) != 0 || BitConverter.ToInt32(b, at + 764) != int.MaxValue) continue;
                var t = new ushort[128];
                bool rises = true;
                for (int i = 0; i < 128 && rises; i++)
                {
                    t[i] = BitConverter.ToUInt16(b, at + 2 * i);
                    if (i > 0) rises = t[i] > t[i - 1] && BitConverter.ToInt32(b, at + 256 + 4 * i) > BitConverter.ToInt32(b, at + 252 + 4 * i);
                }
                if (rises) return t;
            }
            throw new InvalidDataException("The table of envelope times was not found in this game copy.");
        }

        /// <summary>A sequence file: its name and the commands of its tracks.</summary>
        public static DseSong Sequence(byte[] b)
        {
            if (!Is(b, 0, "smdl") || !Is(b, 0x40, "song") || U16(b, 0x0C) != 0x415) throw NdsPart.Broken("a sequence cannot be read");
            if (U16(b, 0x52) != DseSynth.StepsPerBeat) throw NdsPart.Broken("a sequence has an unknown time base");
            int n = 0;
            while (n < 15 && b[0x20 + n] >= 32 && b[0x20 + n] < 127) n++;
            var song = new DseSong { Name = Encoding.ASCII.GetString(b, 0x20, n) };
            var all = new MemoryStream();
            var starts = new List<int>();
            foreach (var (name, at, length) in Parts(b, 0x80, 4))
            {
                if (name != "trk ") continue;
                if (length < 4 || at + length > b.Length || starts.Count >= MostTracks) throw NdsPart.Broken("a track of a sequence cannot be read");
                starts.Add((int)all.Length);
                all.Write(b, (int)at + 4, (int)length - 4);
            }
            if (starts.Count == 0) throw NdsPart.Broken("a sequence has no tracks");
            starts.Add((int)all.Length);
            song.Commands = all.ToArray();
            song.Tracks = starts.ToArray();
            if (!DseSynth.Known(song)) throw NdsPart.Broken("a sequence has an unknown command");
            return song;
        }

        /// <summary>The file with the waves.</summary>
        internal sealed class Bank
        {
            readonly NdsPart file;
            readonly byte[] entries;
            readonly long start, length;

            public Bank(NdsPart file)
            {
                this.file = file;
                var h = file.Bytes(0, 0x50);
                if (!Is(h, 0, "swdl") || U16(h, 0x0C) != 0x415) throw NdsPart.Broken("its waves cannot be read");
                Waves = U16(h, 0x46);
                // the parts, without reading the waves themselves
                for (long at = 0x50; at + 16 <= file.Length;)
                {
                    var p = file.Bytes(at, 16);
                    if (Is(p, 0, "eod ") || Is(p, 0, "eoc ")) break;
                    long n = U32(p, 12);
                    if (Is(p, 0, "wavi")) entries = file.Bytes(at + 16, n);
                    if (Is(p, 0, "pcmd")) { start = at + 16; length = Math.Min(n, file.Length - start); }
                    at = (at + 16 + n + 15) / 16 * 16;
                }
                if (entries == null || start == 0) throw NdsPart.Broken("its waves cannot be read");
            }

            public int Waves { get; }

            public bool Has(int wave) => wave < Waves && U16(entries, 2L * wave) != 0;

            public NdsRawWave Wave(int wave)
            {
                long e = U16(entries, 2L * wave);
                if (e + WaveEntry > entries.Length) throw NdsPart.Broken("a wave is missing");
                var w = new NdsRawWave { Timer = 512, Loops = entries[e + 0x15] != 0 };
                int format = U16(entries, e + 0x12);
                w.Kind = format == 0 ? NdsRawWave.Pcm8 : format == 0x100 ? NdsRawWave.Pcm16 : format == 0x200 ? NdsRawWave.Adpcm : throw NdsPart.Broken("a wave has an unknown form");
                // lengths are in words of 4 bytes; the first word of a packed wave is its head
                long at = U32(entries, e + 0x24), loop = U32(entries, e + 0x28), words = loop + U32(entries, e + 0x2C);
                if (at + words * 4 > length || words * 4 > 16 << 20) throw NdsPart.Broken("a wave lies outside its file");
                int each = w.Kind == NdsRawWave.Pcm8 ? 4 : w.Kind == NdsRawWave.Pcm16 ? 2 : 8, head = w.Kind == NdsRawWave.Adpcm ? 1 : 0;
                w.Length = (int)Math.Max(0, (words - head) * each);
                w.LoopStart = w.Loops ? (int)Math.Max(0, (loop - head) * each) : 0;
                if (w.Length == 0) throw NdsPart.Broken("a wave is empty");
                if (w.LoopStart >= w.Length) { w.Loops = false; w.LoopStart = 0; }
                w.Data = file.Bytes(start + at, words * 4);
                return w;
            }
        }

        /// <summary>The instruments a piece uses and the groups of notes that cut each other. Source is the number of the wave in the bank.</summary>
        public static void Instruments(byte[] b, DseSong song, HashSet<int> programs)
        {
            if (!Is(b, 0, "swdl") || U16(b, 0x0C) != 0x415) throw NdsPart.Broken("the instruments of a piece cannot be read");
            int count = U16(b, 0x48);
            var regions = new List<DseRegion>();
            song.Most = new byte[256];
            foreach (var (name, at, length) in Parts(b, 0x50, 16))
            {
                if (name == "kgrp")
                    for (long i = at; i + 8 <= Math.Min(at + length, b.Length); i += 8) { if (b[i] != 0 && b[i + 1] == 0 && b[i + 2] < 128) song.Most[b[i]] = b[i + 2]; }
                if (name != "prgi") continue;
                for (int p = 0; p < count && p < 128; p++)
                {
                    long e = U16(b, at + 2 * p);
                    if (e == 0 || !programs.Contains(p)) continue;
                    e += at;
                    int n = U16(b, e + 2);
                    if (e + 16 > b.Length) throw NdsPart.Broken("an instrument cannot be read");
                    int volume = b[e + 4], pan = b[e + 5], waves = b[e + 11];
                    // behind the head: the instrument's slow waves (16 bytes each), 16 empty bytes, its entries
                    long q = e + 16 + 16L * waves + 16;
                    if (n > 128 || q + (long)n * RegionEntry > b.Length) throw NdsPart.Broken("an instrument cannot be read");
                    for (int i = 0; i < n; i++, q += RegionEntry)
                    {
                        // (the driver also knows envelopes switched off and a second table of times; no piece of the game uses them)
                        if (b[q + 0x20] == 0 || b[q + 0x21] == 0) throw NdsPart.Broken("an instrument has an unknown kind of envelope");
                        regions.Add(new DseRegion
                        {
                            Program = (byte)p, BendRange = b[q + 2], Low = b[q + 4], High = b[q + 5], Softest = b[q + 8], Loudest = b[q + 9], Source = U16(b, q + 0x12),
                            Tune = (short)((sbyte)b[q + 0x15] * 256 + b[q + 0x14]), Root = b[q + 0x16], Volume = (byte)Math.Round(Math.Min((int)b[q + 0x18], 127) * Math.Min(volume, 127) / 127.0),
                            Pan = (byte)Math.Max(0, Math.Min(127, b[q + 0x19] + pan - 64)), Group = b[q + 0x1A], Slower = b[q + 0x21], AttackLevel = Seven(b[q + 0x28]), Attack = Seven(b[q + 0x29]),
                            Decay = Seven(b[q + 0x2A]), Sustain = Seven(b[q + 0x2B]), Hold = Seven(b[q + 0x2C]), Fade = Seven(b[q + 0x2D]), Release = Seven(b[q + 0x2E]),
                        });
                    }
                }
            }
            song.Regions = regions.ToArray();
        }

        static byte Seven(byte v) => v > 127 ? (byte)127 : v;

        /// <summary>Takes the game's music: the pieces of SOUND/BGM and the short ones of SOUND/ME.</summary>
        public static void Take(NdsRom rom, string file, NdsStoreWriter store, List<MusicTrack> tracks, MusicWanted want, Action<string> say, Action<float> progress, System.Threading.CancellationToken stop)
        {
            if (!rom.Files.TryGetValue("SOUND/BGM/bgm.swd", out var bgm)) throw new InvalidDataException("The music of Explorers of Sky is missing in this game copy.");
            var times = Times(rom.Program);
            var bank = new Bank(bgm);
            rom.Files.TryGetValue("SOUND/ME/me.swd", out var short_);
            var shortBank = short_ == null ? null : new Bank(short_);
            var list = new List<string>();
            foreach (string f in rom.Files.Keys)
                if (f.EndsWith(".smd", StringComparison.OrdinalIgnoreCase) && (f.StartsWith("SOUND/BGM/", StringComparison.OrdinalIgnoreCase) || shortBank != null && f.StartsWith("SOUND/ME/", StringComparison.OrdinalIgnoreCase))) list.Add(f);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < list.Count; i++)
            {
                stop.ThrowIfCancellationRequested();
                progress(i / (float)list.Count);
                string id = Path.GetFileNameWithoutExtension(list[i]).ToLowerInvariant(), title = id;
                try
                {
                    bool isShort = list[i].StartsWith("SOUND/ME/", StringComparison.OrdinalIgnoreCase);
                    var song = Sequence(rom.Files[list[i]].All());
                    if (!NdsNames.Explorers(id, song.Name, out title, out var kind)) continue;
                    NdsPart instruments = short_;
                    if (!isShort && !rom.Files.TryGetValue(list[i].Substring(0, list[i].Length - 3) + "swd", out instruments)) throw NdsPart.Broken("its instruments are missing");
                    song.Times = times;
                    Instruments(isShort ? instruments.Bytes(0, Head(instruments)) : instruments.All(), song, Programs(song));
                    if (!NdsMusic.Time(new DseSynth(song, true), out long frames, out bool loops, out _)) { say(title + " was left out: it has no notes."); continue; }
                    var track = new MusicTrack { Id = id, Title = title, Kind = kind, File = file, Part = id, Seconds = frames / (float)NdsMixer.Rate };
                    if (want != null && !want(track, 0)) continue;
                    var from = isShort ? shortBank : bank;
                    var known = new Dictionary<int, int>();
                    var regions = new List<DseRegion>();
                    foreach (var r in song.Regions)
                    {
                        var g = r;
                        if (!from.Has(g.Source)) continue;
                        if (!known.TryGetValue(g.Source, out int n)) known[g.Source] = n = store.AddWave(from.Wave(g.Source));
                        g.Source = n;
                        regions.Add(g);
                    }
                    song.Regions = regions.ToArray();
                    if (!store.AddSong(id, song, frames, loops)) continue;
                    tracks.Add(track);
                }
                catch (InvalidDataException e) { say(title + " was left out: " + e.Message); }
            }
        }

        /// <summary>The length of an instrument file without its waves.</summary>
        static long Head(NdsPart file)
        {
            for (long at = 0x50; at + 16 <= file.Length;)
            {
                var p = file.Bytes(at, 16);
                if (Is(p, 0, "pcmd") || Is(p, 0, "eod ")) return at;
                at = (at + 16 + U32(p, 12) + 15) / 16 * 16;
            }
            return file.Length;
        }

        static HashSet<int> Programs(DseSong song)
        {
            var found = new HashSet<int>();
            NdsMusic.Time(new DseSynth(song, true) { Programs = found }, out _, out _, out found);
            return found;
        }
    }
}
