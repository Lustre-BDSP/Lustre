// Music of the Nintendo DS games: HeartGold / SoulSilver, Platinum (with Diamond and Pearl's own versions), Diamond / Pearl, Black / White, Black 2 / White 2 and the three
// Ranger games, Mystery Dungeon: Explorers of Sky, from the player's own .nds copy. Owned code. See NdsArchive (the copy), NdsSynth (the player), NdsDse and DseSynth
// (the same for Mystery Dungeon's own sound driver), NdsStore (what is kept), NdsNames (titles).
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PcMusic
{
    public sealed class NdsMusic : IMusicSource
    {
        /// <summary>Loudness all tracks are brought to (LUFS).</summary>
        public const double Loudness = -18;
        /// <summary>Plays with a simpler interpolation, for slow machines; for tracks opened from then on.</summary>
        public static bool Light;

        const string FileName = "music.ldsm", OldVersion = "dp_";
        const double LongestPiece = 30 * 60, Measured = 60;

        // Diamond and Pearl: there was no copy to test with. The codes (ADA, APA) and the archive's place are from general knowledge; the archive itself is the one Platinum
        // carries beside its own, which is read. A copy whose archive has not the names of these games is refused (see Take).
        /// <summary>id, name, game codes, the sound archives (path ends; the first is the game's own, a second the older games' versions inside it).</summary>
        static readonly (string id, string name, string codes, string[] archives)[] All =
        {
            ("hgss", "HeartGold and SoulSilver", "IPK IPG", new[] { "gs_sound_data.sdat" }),
            ("platinum", "Platinum", "CPU", new[] { "pl_sound_data.sdat", "/sound_data.sdat" }),
            ("dp", "Diamond and Pearl", "ADA APA", new[] { "/sound_data.sdat" }),
            ("bw", "Black and White", "IRB IRA", new[] { "wb_sound_data.sdat" }),
            ("b2w2", "Black 2 and White 2", "IRE IRD", new[] { "swan_sound_data.sdat" }),
            ("ranger1", "Pokémon Ranger", "ARG", new[] { "tycho.sad" }),
            ("ranger2", "Ranger: Shadows of Almia", "YP2", new[] { "sound_data.sdat" }),
            ("ranger3", "Ranger: Guardian Signs", "B3R", new[] { "sound_data.sdat" }),
            ("pmdsky", "Mystery Dungeon: Explorers of Sky", "C2S", new string[0]),
        };

        public IReadOnlyList<(string id, string name)> Games { get; } = Array.ConvertAll(All, g => (g.id, g.name));
        public IReadOnlyList<string> Endings { get; } = new[] { ".ldsm" };

        public string Recognise(string path)
        {
            try
            {
                if (!path.EndsWith(".nds", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return null;
                using var s = File.OpenRead(path);
                return Game(NdsRom.ReadCode(s));
            }
            catch (Exception) { return null; }
        }

        static string Game(string code)
        {
            if (code != null) foreach (var g in All) if (Array.IndexOf(g.codes.Split(' '), code.Substring(0, 3)) >= 0) return g.id;
            return null;
        }

        public ITrackReader Open(string file, string part) => NdsStore.Open(file, part, Light);

        public List<MusicTrack> Import(string path, string game, string folder, MusicWanted want, Action<string> say, Action<float> progress, CancellationToken stop)
        {
            say ??= _ => { };
            progress ??= _ => { };
            using var s = File.OpenRead(path);
            var rom = new NdsRom(s);
            var entry = Array.Find(All, g => g.id == game);
            if (entry.id == null || Game(rom.Code) != game) throw new InvalidDataException("This game copy is not " + (entry.name ?? game) + ".");
            var tracks = new List<MusicTrack>();
            string file = Path.Combine(folder, FileName);
            using (var store = new NdsStoreWriter(file))
            {
                for (int a = 0; a < entry.archives.Length; a++)
                {
                    NdsPart part = null;
                    foreach (var f in rom.Files) if (("/" + f.Key).EndsWith(entry.archives[a], StringComparison.OrdinalIgnoreCase)) part = f.Value;
                    if (part == null)
                    {
                        if (a == 0) throw new InvalidDataException("The sound archive of " + entry.name + " is missing in this game copy.");
                        continue;
                    }
                    float from = 0.5f * a / entry.archives.Length, share = 0.5f / entry.archives.Length;
                    Take(new NdsArchive(part), game, a > 0, store, tracks, want, say, p => progress(from + share * p), stop);
                }
                if (game == "pmdsky") DseFiles.Take(rom, FileName, store, tracks, want, say, p => progress(0.5f * p), stop);
                store.Finish();
            }
            if (tracks.Count == 0 && want != null) return tracks;
            if (tracks.Count == 0) throw new InvalidDataException("No music was found in this game copy.");
            Measure(file, tracks, say, p => progress(0.5f + 0.5f * p), stop);
            if (tracks.Count == 0 && want == null) throw new InvalidDataException("None of the music in this game copy can be read.");
            progress(1);
            return tracks;
        }

        static void Take(NdsArchive archive, string game, bool old, NdsStoreWriter store, List<MusicTrack> tracks, MusicWanted want, Action<string> say, Action<float> progress, CancellationToken stop)
        {
            var names = archive.SequenceNames();
            bool named = Array.Exists(names, n => n != null);
            if (game == "dp" && !NdsNames.IsDiamond(names)) throw new InvalidDataException("The sound archive of this game copy is not the one of Diamond and Pearl; nothing was imported.");
            for (int i = 0; i < names.Length; i++)
            {
                stop.ThrowIfCancellationRequested();
                if ((i & 15) == 0) progress(i / (float)names.Length);
                if (!archive.Has(i)) continue;
                string title;
                MusicKind kind;
                string symbol = names[i];
                if (named) { if (symbol == null || !NdsNames.Describe(game, symbol, out title, out kind)) continue; }
                else { symbol = "track_" + i; title = "Track " + i; kind = MusicKind.Other; }
                string id = (old ? OldVersion : "") + NdsNames.Id(symbol);
                if (old) title += " (Diamond and Pearl)";
                try
                {
                    var song = archive.Song(i, out var source);
                    if (old && store.HasNotes(song)) continue;
                    if (!named && song.Sequence.Length < 1000) continue;   // most likely a sound effect
                    if (!Time(new NdsSynth(song, true), out long frames, out bool loops, out var programs)) continue;
                    var track = new MusicTrack { Id = id, Title = title, Kind = kind, File = FileName, Part = id, Seconds = frames / (float)NdsMixer.Rate };
                    // only the instruments it uses, and their waves
                    song.Regions = Array.FindAll(song.Regions, g => programs.Contains(g.Program));
                    if (want != null)
                    {
                        track.Same = store.Key(song, n => source[n].ToString());
                        if (!want(track, 0)) { store.LeftOut(song); continue; }
                    }
                    for (int k = 0; k < song.Regions.Length; k++)
                        if (song.Regions[k].Type == NdsRegion.Wave) { var (arc, wave) = source[song.Regions[k].Source]; song.Regions[k].Source = store.AddWave(archive.Wave(arc, wave)); }
                    while (tracks.Exists(t => t.Id == id)) id += "_";
                    if (!store.AddSong(id, song, frames, loops)) continue;
                    track.Id = track.Part = id;
                    tracks.Add(track);
                }
                catch (InvalidDataException e) { say(title + " was left out: " + e.Message); }
            }
            if (old) return;
            var streams = archive.StreamNames();
            for (int i = 0; i < archive.StreamCount; i++)
            {
                if (i >= streams.Length || streams[i] == null || !NdsNames.Describe(game, streams[i], out string title, out var kind)) continue;
                try
                {
                    var data = archive.Stream(i);
                    if (data == null) continue;
                    string id = "stream_" + NdsNames.Id(streams[i].Substring(5));
                    var r = new NdsStream(data, null);
                    var track = new MusicTrack { Id = id, Title = title, Kind = kind, File = FileName, Part = id, Seconds = r.Frames / (float)r.Rate };
                    if (want != null && !want(track, 0)) continue;
                    store.AddStream(id, data, r.Frames, r.Loops);
                    tracks.Add(track);
                }
                catch (InvalidDataException e) { say(title + " was left out: " + e.Message); }
            }
        }

        /// <summary>Runs a sequence without sound: how long one time through is, whether it goes on for ever, which instruments it asks for. False when it has no notes.</summary>
        internal static bool Time(NdsMixer synth, out long frames, out bool loops, out HashSet<int> programs)
        {
            programs = new HashSet<int>();
            synth.States = new Dictionary<ulong, long>();
            synth.Programs = programs;
            // tracks with loops of different lengths meet again only after many rounds, or never: then "once through" is until each has come round once
            while (synth.LoopEnd < 0 && !synth.Done && synth.Frames < LongestPiece * NdsMixer.Rate && !(synth.EachRound >= 0 && synth.Frames > 2 * synth.EachRound)) synth.Skip();
            loops = !synth.Done;
            frames = synth.LoopEnd >= 0 ? synth.LoopEnd : synth.EachRound >= 0 ? synth.EachRound : synth.Frames;
            return synth.Notes > synth.Missing;
        }

        /// <summary>How loud each track is (ITU-R BS.1770 over its first minute), four at a time.</summary>
        static void Measure(string file, List<MusicTrack> tracks, Action<string> say, Action<float> progress, CancellationToken stop)
        {
            int done = 0, threads = Math.Max(1, Math.Min(4, Environment.ProcessorCount - 1));
            var broken = new MusicTrack[tracks.Count];
            var why = new string[tracks.Count];
            try
            {
                Parallel.For(0, tracks.Count, new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = stop }, i =>
                {
                    try
                    {
                        using var r = NdsStore.Open(file, tracks[i].Part, true);
                        double loud = NdsLoudness.Of(r, Measured);
                        if (double.IsNaN(loud) || loud < -40 && tracks[i].Seconds < 5) { broken[i] = tracks[i]; why[i] = "it gives no sound."; }
                        else tracks[i].Gain = (float)Math.Round(Loudness - loud, 1);
                    }
                    catch (InvalidDataException e) { broken[i] = tracks[i]; why[i] = e.Message; }
                    int n = Interlocked.Increment(ref done);
                    lock (tracks) progress(n / (float)tracks.Count);
                });
            }
            catch (AggregateException e) { throw e.InnerException ?? e; }
            for (int i = 0; i < broken.Length; i++)
            {
                if (broken[i] == null) continue;
                tracks.Remove(broken[i]);
                say(broken[i].Title + " was left out: " + why[i]);
            }
        }
    }

    /// <summary>Loudness after ITU-R BS.1770: ears' weighting, 0.4 s blocks, silent and much quieter blocks not counted.</summary>
    internal static class NdsLoudness
    {
        public static double Of(ITrackReader r, double seconds)
        {
            int ch = r.Channels, size = r.Rate / 10;
            var b = new float[size * ch];
            // the two filters of the recommendation, for any rate
            double k = Math.Tan(Math.PI * 1681.974450955533 / r.Rate), q = 0.7071752369554196, vh = Math.Pow(10, 3.999843853973347 / 20), vb = Math.Pow(vh, 0.4996667741545416), a0 = 1 + k / q + k * k;
            double b0 = (vh + vb * k / q + k * k) / a0, b1 = 2 * (k * k - vh) / a0, b2 = (vh - vb * k / q + k * k) / a0, a1 = 2 * (k * k - 1) / a0, a2 = (1 - k / q + k * k) / a0;
            double k2 = Math.Tan(Math.PI * 38.13547087602444 / r.Rate), q2 = 0.5003270373238773, c0 = 1 + k2 / q2 + k2 * k2, c1 = 2 * (k2 * k2 - 1) / c0, c2 = (1 - k2 / q2 + k2 * k2) / c0;
            var z = new double[ch * 4];
            var parts = new List<double>();
            for (int p = 0; p < seconds * 10; p++)
            {
                int n = r.Read(b, size);
                if (n <= 0) break;
                double sum = 0;
                for (int c = 0; c < ch; c++)
                {
                    double x1 = z[c * 4], x2 = z[c * 4 + 1], y1 = z[c * 4 + 2], y2 = z[c * 4 + 3];
                    for (int i = 0; i < n; i++)
                    {
                        double x = b[i * ch + c], y = b0 * x + x1;
                        x1 = b1 * x - a1 * y + x2; x2 = b2 * x - a2 * y;
                        double w = y + y1;
                        y1 = -2 * y - c1 * w + y2; y2 = y - c2 * w;
                        sum += w * w;
                    }
                    z[c * 4] = x1; z[c * 4 + 1] = x2; z[c * 4 + 2] = y1; z[c * 4 + 3] = y2;
                }
                parts.Add(sum / size * (ch == 1 ? 2 : 1));
                if (n < size) break;
            }
            var blocks = new List<double>();
            for (int i = 0; i < Math.Max(1, parts.Count - 3) && parts.Count > 0; i++)
            {
                double m = 0;
                int n = Math.Min(4, parts.Count);
                for (int j = 0; j < n; j++) m += parts[i + j];
                blocks.Add(m / n);
            }
            double gate = Math.Pow(10, (-70 + 0.691) / 10), mean = Mean(blocks, gate);
            if (mean <= 0) return double.NaN;
            return -0.691 + 10 * Math.Log10(Mean(blocks, Math.Max(gate, mean / 10)));
        }

        static double Mean(List<double> v, double over)
        {
            double s = 0;
            int n = 0;
            foreach (double x in v) if (x > over) { s += x; n++; }
            return n == 0 ? 0 : s / n;
        }
    }
}
