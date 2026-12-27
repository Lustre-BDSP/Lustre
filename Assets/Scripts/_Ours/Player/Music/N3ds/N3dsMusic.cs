// Music of the Nintendo 3DS games: X and Y, Omega Ruby and Alpha Sapphire, Sun and Moon, Ultra Sun and Ultra Moon, and
// Pokémon Super Mystery Dungeon. Owned code.
//
// All their music lies as streams in the game's files: AAC in X and Y (.aac), DSP ADPCM in the others (.bcstm). The latter are copied as they are. The AAC goes
// into a small file of ours (.n3a): the same packets, with the loop beside them that the game keeps in its list of sounds. Sister games have the same music, so
// each pair is one game here. A few pieces are sequences (the minigames of Pokémon-Amie, short signals of trainers in Sun and Moon) and are left out.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace PcMusic
{
    public sealed class N3dsMusic : IMusicSource
    {
        const double Loudness = -18, Measured = 60;   // (the same for all sources)
        const int LargestTrack = 64 << 20, LargestList = 64 << 20;

        static readonly (string id, string name)[] games =
        {
            ("xy", "X and Y"), ("oras", "Omega Ruby and Alpha Sapphire"), ("sm", "Sun and Moon"), ("usum", "Ultra Sun and Ultra Moon"), ("psmd", "Pokémon Super Mystery Dungeon"),
        };
        // the letters of the product code that name a game: CTR-P-xxx
        static readonly (string code, string id)[] codes =
        {
            ("EKJ", "xy"), ("EK2", "xy"), ("ECR", "oras"), ("ECL", "oras"), ("BND", "sm"), ("BNE", "sm"), ("A2A", "usum"), ("A2B", "usum"), ("BPX", "psmd"),
        };
        static readonly string[] endings = { N3dsStore.Ending, ".bcstm", ".m4a", ".mp4", ".aac" };

        public IReadOnlyList<(string id, string name)> Games => games;
        /// <summary>The files it writes, and AAC of the player's own.</summary>
        public IReadOnlyList<string> Endings => endings;

        public string Recognise(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    using var rom = new N3dsRom(path);
                    return GameOf(rom, out _, out _);
                }
                if (!File.Exists(path)) return null;
                // the header is readable in encrypted copies too: Import then says what is wrong with them
                string code = N3dsRom.ProductCode(path);
                if (code == null || code.Length < 9) return null;
                foreach (var (letters, id) in codes) if (string.CompareOrdinal(code, 6, letters, 0, 3) == 0) return id;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException) { }
            return null;
        }

        static string GameOf(N3dsRom rom, out string list, out string folder)
        {
            folder = "sound";
            list = "sound/xy_sound.bcsar";
            if (rom.Size(list) > 0) return "xy";
            list = "sound/sango_sound.bcsar";
            if (rom.Size(list) > 0) return "oras";
            folder = "sound/stream";
            list = "sound/Paradise.bcsar";
            if (rom.Size(list) > 0) return "psmd";
            folder = "data/sound";
            list = "data/sound/niji_sound.bcsar";
            if (rom.Size(list) > 0) return rom.Size("data/sound/bgm_mj_vs_norapoke.dspadpcm.bcstm") > 0 ? "usum" : "sm";
            return null;
        }

        sealed class Item
        {
            public string Id, File;
            public N3dsSoundList.Sound Sound;
            public MusicTrack Track;
            public string Same;      // of its content
            public string Trouble;
        }

        public List<MusicTrack> Import(string path, string game, string folder, MusicWanted want, Action<string> say, Action<float> progress, CancellationToken stop)
        {
            using var rom = new N3dsRom(path);
            string found = GameOf(rom, out string listFile, out string from);
            if (found == null) throw new InvalidDataException("The music was not found in this copy.");
            if (game != null && game != found) throw new InvalidDataException("This copy is another game than expected.");
            game = found;
            var list = new N3dsSoundList(rom.Read(listFile, LargestList));
            N3dsPlaces places = null;
            try { places = new N3dsPlaces(rom, game, list, N3dsNames.Id); }
            catch (InvalidDataException) { say("Where each tune plays could not be read from this copy: some titles are general ones."); }

            // the game's own order; then the files its list does not name
            var items = new List<Item>();
            var known = new HashSet<string>(StringComparer.Ordinal);
            var there = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string f in rom.Names(from)) if (f.EndsWith(".aac", StringComparison.Ordinal) || f.EndsWith(".bcstm", StringComparison.Ordinal)) there[N3dsNames.Id(f)] = f;
            void Add(string id, N3dsSoundList.Sound s)
            {
                if (!there.TryGetValue(id, out string f) || N3dsNames.Left(id) || !known.Add(id)) return;
                var t = new MusicTrack { Id = id };
                N3dsNames.Describe(game, id, places, out t.Title, out t.Kind);
                if (want == null || want(t, rom.Size(from + "/" + f))) items.Add(new Item { Id = id, File = from + "/" + f, Sound = s, Track = t });
            }
            foreach (var s in list.Sounds) if (s.File != null) Add(N3dsNames.Id(s.File), s);
            foreach (string id in there.Keys) Add(id, new N3dsSoundList.Sound { LoopStart = -1, LoopEnd = -1 });
            if (items.Count == 0 && want != null) return new List<MusicTrack>();
            if (items.Count == 0) throw new InvalidDataException("There is no music in this copy.");

            // one after the other from the copy, side by side into the folder
            int done = 0;
            var reading = new object();
            try
            {
                Parallel.ForEach(items, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount - 1)), CancellationToken = stop }, item =>
                {
                    try
                    {
                        byte[] data;
                        lock (reading) data = rom.Read(item.File, LargestTrack);
                        using (var sha = SHA256.Create()) item.Same = Convert.ToBase64String(sha.ComputeHash(data));
                        Write(item, data, folder);
                    }
                    catch (InvalidDataException e) { item.Trouble = e.Message; }
                    lock (items) progress(++done / (float)items.Count);
                });
            }
            catch (AggregateException e) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException ?? e).Throw(); }

            var tracks = new List<MusicTrack>();
            // a piece that is there under two names stays once: under the first, or under the one the game itself has a title for
            var kept = new Dictionary<string, Item>(StringComparer.Ordinal);
            bool Titled(Item i) => places != null && places.Titles.ContainsKey(i.Id);
            foreach (var item in items)
                if (item.Trouble == null && (!kept.TryGetValue(item.Same, out var other) || Titled(item) && !Titled(other))) kept[item.Same] = item;
            var titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                if (item.Trouble != null) say(item.Track.Title + " (" + item.Id + ") was left out: " + item.Trouble);
                else if (kept[item.Same] != item) File.Delete(Path.Combine(folder, item.Track.File));
                else
                {
                    string title = item.Track.Title;
                    for (int n = 2; !titles.Add(item.Track.Title); n++) item.Track.Title = title + " " + n;
                    tracks.Add(item.Track);
                }
            }
            if (tracks.Count == 0) throw new InvalidDataException("None of the music in this copy can be read.");
            return tracks;
        }

        static void Write(Item item, byte[] data, string folder)
        {
            bool aac = item.File.EndsWith(".aac", StringComparison.Ordinal);
            string file = item.Id + (aac ? N3dsStore.Ending : ".bcstm"), to = Path.Combine(folder, file);
            try
            {
                if (aac) N3dsStore.Write(to, data, item.Sound.LoopStart, item.Sound.LoopEnd);
                else
                {
                    using (new CtrStream(new MemoryStream(data, false))) { }   // is it whole?
                    File.WriteAllBytes(to, data);
                }
                using var r = Track(to);
                double loud = NdsLoudness.Of(r, Measured);
                if (double.IsNaN(loud)) throw new InvalidDataException("it is silent.");
                item.Track.File = file;
                item.Track.Seconds = r.Frames / (float)r.Rate;
                item.Track.Gain = (float)Math.Round(Loudness - loud, 1);
            }
            catch (InvalidDataException) { File.Delete(to); throw; }
        }

        public ITrackReader Open(string file, string part) => Track(file);

        static ITrackReader Track(string file)
        {
            if (file.EndsWith(N3dsStore.Ending, StringComparison.OrdinalIgnoreCase)) return N3dsStore.Open(file);
            if (file.EndsWith(".bcstm", StringComparison.OrdinalIgnoreCase)) return CtrStream.Open(file);
            return AacTrack.Open(file);
        }
    }

    /// <summary>The file of a piece of X and Y (.n3a), numbers with the low byte first: "N3A1", number of the sample rate, channel layout, first frame to be heard (2 bytes),
    /// count of packets, the frame behind the last, first frame of the loop (-1: none), then the size of each packet in 2 bytes, then the packets. Frames are the decoder's.</summary>
    internal static class N3dsStore
    {
        public const string Ending = ".n3a";
        const int Head = 20;
        // What the encoder put in front of the music. The game's list of sounds counts from behind it. (Found by laying recordings that Omega Ruby has as well, in
        // another coding, over these: 18 of 18 lie 1600 frames later here, and so do the loops.)
        const int LeadIn = 1600;

        public static void Write(string file, byte[] adts, long loopStart, long loopEnd)
        {
            var p = Adts.Read(new MemoryStream(adts, false));
            long frames = (long)p.Count * AacDecoder.Frame;
            if (frames <= LeadIn) throw new InvalidDataException("There is no sound in this file.");
            if (loopStart < 0 || loopEnd <= loopStart || loopEnd > frames) { loopStart = -1; loopEnd = frames; }
            else
            {
                // (a few files end a moment before their loop does: both its ends move back, it stays as long as it is)
                long shift = Math.Min(LeadIn, frames - loopEnd);
                loopStart += shift;
                loopEnd += shift;
            }
            var head = new byte[Head + p.Count * 2];
            head[0] = (byte)'N'; head[1] = (byte)'3'; head[2] = (byte)'A'; head[3] = (byte)'1';
            head[4] = (byte)p.Rate;
            head[5] = (byte)p.Layout;
            head[6] = LeadIn & 255;
            head[7] = LeadIn >> 8;
            Put(head, 8, p.Count);
            Put(head, 12, (int)loopEnd);
            Put(head, 16, (int)loopStart);
            for (int i = 0; i < p.Count; i++) { head[Head + i * 2] = (byte)p.Size[i]; head[Head + 1 + i * 2] = (byte)(p.Size[i] >> 8); }
            using var s = new FileStream(file, FileMode.CreateNew, FileAccess.Write);
            s.Write(head, 0, head.Length);
            for (int i = 0; i < p.Count; i++) s.Write(adts, (int)p.Place[i], p.Size[i]);
        }

        public static AacTrack Open(string file)
        {
            var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1);
            try
            {
                var h = new byte[Head];
                if (AacTrack.ReadSome(s, h, 0, Head) < Head || h[0] != 'N' || h[1] != '3' || h[2] != 'A' || h[3] != '1') throw Broken();
                int rate = h[4], layout = h[5], count = Get(h, 8);
                if (count < 1 || count > AacPackets.Most || count > (s.Length - Head) / 2) throw Broken();
                var sizes = new byte[count * 2];
                if (AacTrack.ReadSome(s, sizes, 0, sizes.Length) < sizes.Length) throw Broken();
                var p = new AacPackets(count) { Start = h[6] | h[7] << 8, End = Get(h, 12), LoopStart = Get(h, 16), Decoder = () => new AacDecoder(rate, layout) };
                long place = Head + sizes.Length;
                for (int i = 0; i < count; i++)
                {
                    int size = sizes[i * 2] | sizes[i * 2 + 1] << 8;
                    p.Add(place, size);
                    place += size;
                }
                if (place > s.Length) throw Broken();
                return new AacTrack(s, p);
            }
            catch { s.Dispose(); throw; }
        }

        static void Put(byte[] b, int at, int v) { b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); b[at + 2] = (byte)(v >> 16); b[at + 3] = (byte)(v >> 24); }
        static int Get(byte[] b, int at) => b[at] | b[at + 1] << 8 | b[at + 2] << 16 | b[at + 3] << 24;
        static InvalidDataException Broken() => new InvalidDataException("This track of X and Y is damaged.");
    }
}
