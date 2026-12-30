// Music of the Switch games: Sword / Shield, Let's Go, Legends: Arceus, Scarlet / Violet and Legends: Z-A, from the folder of the player's own copy (the "romfs" with its files).
// Owned code; nothing of UnityEngine.
//
//   WwiseMusicBank   the game's sound bank: which sounds make which piece, and its packages of sounds
//   WwiseMusicTree   from the bank's nodes to pieces of music
//   SwitchNames      what a piece is called
//   SwitchSound      the sounds (with VorbisSound, CeltSound)
//   LmtFile, LmtReader   what is kept and how it plays: the sounds stay as the game has them, nothing is packed again
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PcMusic
{
    public sealed class SwitchMusic : IMusicSource
    {
        const double Loudness = -18, Measured = 120;        // (the first is the same for all sources)
        const double Glance = 10;                           // s, of pieces that may be the same
        const float Silence = 0.0005f;
        const double ShortLoop = 9, ShortSound = 1.5, Shortest = 0.4;     // s
        const double Rounding = 50;                         // ms
        const string Ending = ".lmt";
        internal const string Old = "bin/sound/NX64/wwise/bank", New = "audio/wwise/bin/Switch";

        // Told apart by where the bank is and by the version it is written in.
        static readonly (string id, string name, string folder, string[] banks, uint version)[] All =
        {
            ("lgpe", "Let's Go, Pikachu! and Let's Go, Eevee!", Old, new[] { "BGM_Common.bnk", "BGM_Event.bnk" }, 0),
            ("swsh", "Sword and Shield", Old, new[] { "BGM.bnk" }, 128),
            ("pla", "Legends: Arceus", Old, new[] { "BGM.bnk", "ME.bnk" }, 135),
            ("sv", "Scarlet and Violet", New, new[] { "BGM.bnk", "ME.bnk" }, 140),
            ("plza", "Legends: Z-A", New, new[] { "BGM.bnk", "ME.bnk" }, 145),
        };

        public IReadOnlyList<(string id, string name)> Games { get; } = Array.ConvertAll(All, g => (g.id, g.name));
        public IReadOnlyList<string> Endings { get; } = new[] { Ending };

        public ITrackReader Open(string file, string part) => new LmtReader(file, part);

        public string Recognise(string path)
        {
            try { return Find(path).id; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException) { return null; }
        }

        static (string id, string root) Find(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return default;
            foreach (string root in new[] { path, Path.Combine(path, "romfs") })
                foreach (var g in All)
                {
                    string bank = Path.Combine(root, g.folder, g.banks[0]);
                    if (!File.Exists(bank)) continue;
                    if (g.version == 0) return (g.id, root);
                    using var s = new FileStream(bank, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
                    var head = new byte[12];
                    if (s.Length < 12) continue;
                    s.ReadExactly(head);
                    if (BitConverter.ToUInt32(head, 0) == 0x44484b42 && BitConverter.ToUInt32(head, 8) == g.version) return (g.id, root);
                }
            return default;
        }

        sealed class MissingSound : IOException { internal MissingSound() : base("A sound is not in this game copy.") { } }

        /// <summary>A piece on its way into a file.</summary>
        sealed class Item
        {
            internal Piece Piece;
            internal MusicTrack Track;
            internal LmtTrack Score;
            /// <summary>The sounds of the score, by their number in it.</summary>
            internal List<uint> Media = new List<uint>();
            internal bool Named;
            internal int Number;
        }

        public List<MusicTrack> Import(string path, string game, string folder, MusicWanted want, Action<string> say, Action<float> progress, CancellationToken stop)
        {
            say ??= _ => { };
            progress ??= _ => { };
            var entry = Array.Find(All, g => g.id == game);
            var (found, root) = Find(path);
            if (entry.id == null || found != game) throw new InvalidDataException("This game copy is not " + (entry.name ?? game) + ".");
            return Make(Path.Combine(root, entry.folder), entry.banks, new SwitchNames(game, root), folder, false, want, say, progress, stop);
        }

        /// <summary>
        /// The songs of the game that is played (Brilliant Diamond, Shining Pearl), from its converted data: only the scores are written, the sounds are played from where they are
        /// (OwnMusic.Sounds). It runs beside the game: with few threads.
        /// </summary>
        internal static List<MusicTrack> List(string sounds, string bank, string folder, Action<string> say, Action<float> progress, CancellationToken stop) =>
            Make(sounds, new[] { bank }, new SwitchNames(OwnMusic.Id, null), folder, true, null, say, progress, stop);

        static List<MusicTrack> Make(string sounds, string[] banks, SwitchNames names, string folder, bool list, MusicWanted want, Action<string> say, Action<float> progress, CancellationToken stop)
        {

            var nodes = new Dictionary<uint, WwiseNode>();
            var media = new WwiseMedia(sounds);
            foreach (string b in banks)
            {
                string file = Path.Combine(sounds, b);
                if (!PcConvert.PackFiles.Exists(file)) { say(b + " is missing in this game copy: some of its music will be missing."); continue; }
                var bank = new WwiseMusicBank(file);
                foreach (var (id, n) in bank.Nodes) nodes.TryAdd(id, n);
                media.Add(file, bank);
                stop.ThrowIfCancellationRequested();
            }
            var packages = list ? Array.Empty<string>() : Directory.GetFiles(sounds, "*.pck");
            Array.Sort(packages, StringComparer.Ordinal);
            foreach (string p in packages)
                try { media.AddPackage(p); }
                catch (InvalidDataException e) { say(e.Message); }
            progress(0.03f);

            var pieces = new WwiseMusicTree(nodes).Pieces();
            stop.ThrowIfCancellationRequested();
            var infos = new Dictionary<uint, (SoundInfo info, string path)>();
            var items = Items(pieces, media, infos, names, say, p => progress(0.03f + 0.07f * p), stop);
            Trim(items, say);
            Check(items, infos, list, say, p => progress(0.1f + 0.1f * p), stop);
            Number(items);
            if (items.Count == 0) throw new InvalidDataException("No music was found in this game copy.");
            // (asked with everything known: a track has the same title and id whatever else is imported)
            if (want != null)
            {
                var sizes = Sizes(items, infos);
                var wanted = new List<Item>();
                for (int i = 0; i < items.Count; i++) { stop.ThrowIfCancellationRequested(); if (want(items[i].Track, sizes[i])) wanted.Add(items[i]); }
                items = wanted;
            }
            if (items.Count > 0)
            {
                Write(items, infos, list ? media : null, folder, p => progress(0.2f + 0.4f * p), stop);
                Measure(items, folder, list, say, p => progress(0.6f + 0.4f * p), stop);
            }
            var tracks = items.ConvertAll(i => i.Track);
            if (tracks.Count == 0 && want == null) throw new InvalidDataException("No music was found in this game copy.");
            progress(1);
            return tracks;
        }

        // ------------------------------------------------ from pieces to scores

        static List<Item> Items(List<Piece> pieces, WwiseMedia media, Dictionary<uint, (SoundInfo, string)> infos, SwitchNames names, Action<string> say, Action<float> progress, CancellationToken stop)
        {
            var items = new List<Item>();
            var open = new Dictionary<string, FileStream>();
            names.Know(pieces);
            try
            {
                (SoundInfo info, string path) Sound(uint id)
                {
                    if (infos.TryGetValue(id, out var known)) return known;
                    var at = media.Find(id) ?? throw new MissingSound();
                    if (!open.TryGetValue(at.path, out var s))
                    {
                        if (open.Count > 32) { foreach (var o in open.Values) o.Dispose(); open.Clear(); }       // (loose files: each sound one)
                        open.Add(at.path, s = new FileStream(at.path, FileMode.Open, FileAccess.Read, FileShare.Read));
                    }
                    return infos[id] = (SoundInfo.Read(s, at.at, at.size), at.path);
                }
                int missing = 0;
                for (int i = 0; i < pieces.Count; i++)
                {
                    stop.ThrowIfCancellationRequested();
                    if ((i & 7) == 0) progress(i / (float)pieces.Count);
                    var piece = pieces[i];
                    var item = new Item { Piece = piece, Number = i + 1 };
                    var known = names.Of(piece);
                    if (known == null && names.Two) continue;
                    item.Named = known != null;
                    string id = "m" + piece.Node + (piece.Version > 0 ? "." + piece.Version : "");
                    item.Track = new MusicTrack { Id = id, Part = id, Title = known?.title ?? "Track " + item.Number.ToString("D4"), Kind = known?.kind ?? MusicKind.Other };
                    try
                    {
                        item.Score = Score(piece, id, item.Media, Sound);
                        double seconds = piece.Length / 1000;
                        if (seconds < Shortest || seconds * 1000 > LmtFile.Longest) continue;
                        item.Track.Seconds = (float)Math.Round(seconds, 2);
                        items.Add(item);
                    }
                    catch (MissingSound) { missing++; }
                    catch (InvalidDataException e) { say(item.Track.Title + " was left out: " + e.Message.TrimEnd('.') + "."); }
                }
                if (missing > 0) say(missing + (missing == 1 ? " piece was" : " pieces were") + " left out: the sounds are not in this game copy.");
            }
            finally { foreach (var s in open.Values) s.Dispose(); }
            return items;
        }

        static LmtTrack Score(Piece piece, string id, List<uint> used, Func<uint, (SoundInfo info, string path)> sound)
        {
            var t = new LmtTrack { Name = id, LoopFrom = piece.LoopFrom, Channels = 1 };
            foreach (var part in piece.Parts)
            {
                var to = new LmtPart { Entry = part.Entry, Exit = part.Exit };
                foreach (var c in part.Clips)
                {
                    var info = sound(c.Media).info;
                    int number = used.IndexOf(c.Media);
                    if (number < 0) { number = used.Count; used.Add(c.Media); }
                    t.Rate = Math.Max(t.Rate, info.Rate);
                    t.Channels = Math.Max(t.Channels, info.Channels);
                    double whole = (info.First + info.Frames) * 1000.0 / info.Rate;
                    // (a sound played by itself is as long as it is)
                    if (c.Length < 0) { c.Length = c.Whole = whole; }
                    if (part.Exit < 0) to.Exit = part.Exit = c.Length;
                    double from = c.From, left = c.Length, start = c.Start;
                    for (int rounds = 0; left > 0.01; rounds++)
                    {
                        if (rounds > 1000 || c.Whole < 1) throw new InvalidDataException("its bank is damaged");
                        // a clip longer than its sound begins again where the sound ends
                        double n = from + left > c.Whole + 1 ? Math.Min(left, c.Whole - from) : left;
                        // (a few ms more after the part's exit are only a rounding of who made it: they would sound over the next part's start)
                        if (rounds > 0 && n < Rounding && start > to.Exit - 1) break;
                        if (n > 0)
                            to.Clips.Add(new LmtClip
                            {
                                Sound = number, Start = start, From = from, Length = n, EnvelopeAt = start - c.Start, Volume = c.Volume,
                                Curves = c.Curves == null ? Array.Empty<(int, (float, float, int)[])>() : c.Curves.ToArray(),
                            });
                        start += n; left -= n; from = 0;
                    }
                }
                t.Parts.Add(to);
            }
            t.Order.AddRange(piece.Order);
            if (t.Order.Count == 0 || used.Count == 0) throw new InvalidDataException("it has no sound");
            t.PlayRate = (int)Math.Round(t.Rate * piece.Speed);
            if (t.PlayRate is < 4000 or > 192000) throw new InvalidDataException("its bank is damaged");
            return t;
        }

        // ------------------------------------------------ titles

        // The longest first: of a title it is the one meant.
        static List<Item> ByLength(List<Item> items)
        {
            var order = new List<Item>(items);
            order.Sort((a, b) => a.Track.Seconds != b.Track.Seconds ? b.Track.Seconds.CompareTo(a.Track.Seconds) : a.Number.CompareTo(b.Number));
            return order;
        }

        // A loop of a few seconds is what a game plays while it waits for the next part of a longer piece.
        static void Trim(List<Item> items, Action<string> say)
        {
            var titles = new HashSet<string>();
            int gone = 0;
            foreach (var i in ByLength(items))
            {
                bool more = i.Named && !titles.Add(i.Track.Title);
                if (i.Score.LoopFrom >= 0 ? i.Track.Seconds < ShortLoop && (!i.Named || more) : i.Track.Seconds < ShortSound && !i.Named) { items.Remove(i); gone++; }
            }
            if (gone > 0) say(gone + (gone == 1 ? " connecting piece" : " connecting pieces") + " of a few seconds left out.");
        }

        static void Number(List<Item> items)
        {
            var titles = new Dictionary<string, int>();
            foreach (var i in ByLength(items))
            {
                var t = i.Track;
                if (i.Named)
                {
                    titles.TryGetValue(t.Title, out int before);
                    titles[t.Title] = before + 1;
                    if (before > 0) t.Title += " (" + (before + 1) + ")";
                    continue;
                }
                int s = (int)Math.Round(t.Seconds);
                t.Title += " (" + s / 60 + ":" + (s % 60).ToString("D2") + ")";
                if (i.Score.LoopFrom < 0 && t.Seconds < 12) t.Kind = MusicKind.Jingle;
            }
        }

        /// <summary>
        /// Takes out what gives no sound, and of pieces the games have twice (packed again, or a little louder) all but one: the one with a name, the plainest. Before anything is
        /// written, so that the list one chooses from is the one that is imported. Only pieces of the same length are listened to, first a little, then as far as they are measured.
        /// </summary>
        static void Check(List<Item> items, Dictionary<uint, (SoundInfo info, string path)> infos, bool beside, Action<string> say, Action<float> progress, CancellationToken stop)
        {
            var trouble = new string[items.Count];
            Each(items.Count, beside, stop, i =>
            {
                try { using var r = Listen(items[i], infos); if (!Sounds(r, stop)) trouble[i] = ""; }
                catch (InvalidDataException e) { trouble[i] = e.Message.TrimEnd('.'); }
            });
            int silent = 0;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (trouble[i] == null) continue;
                if (trouble[i] == "") silent++; else say(items[i].Track.Title + " was left out: " + trouble[i] + ".");
                items.RemoveAt(i);
            }
            if (silent > 0) say(silent + (silent == 1 ? " piece" : " pieces") + " of silence left out.");
            progress(0.3f);

            var pairs = new List<(Item a, Item b)>();
            for (int i = 0; i < items.Count; i++)
                for (int j = i + 1; j < items.Count; j++)
                    if (Math.Abs(items[i].Piece.Length - items[j].Piece.Length) < 30 && items[i].Score.LoopFrom >= 0 == items[j].Score.LoopFrom >= 0) pairs.Add((items[i], items[j]));
            foreach (var (seconds, alike) in new[] { (Glance, 0.9), (Measured, 0.9985) })
            {
                var some = new HashSet<Item>();
                foreach (var (a, b) in pairs) { some.Add(a); some.Add(b); }
                var list = new List<Item>(some);
                var heard = new Listener[list.Count];
                var broken = new string[list.Count];
                Each(list.Count, beside, stop, i =>
                {
                    try { using var r = Listen(list[i], infos); heard[i] = new Listener(r, seconds, stop); }
                    catch (InvalidDataException e) { broken[i] = e.Message.TrimEnd('.'); }
                });
                var by = new Dictionary<Item, Listener>();
                for (int i = 0; i < list.Count; i++)
                {
                    if (broken[i] == null) { by.Add(list[i], heard[i]); continue; }
                    say(list[i].Track.Title + " was left out: " + broken[i] + ".");
                    items.Remove(list[i]);
                }
                pairs.RemoveAll(p => !by.TryGetValue(p.a, out var a) || !by.TryGetValue(p.b, out var b) || !a.Same(b, alike));
                progress(seconds == Glance ? 0.6f : 1);
            }
            var gone = new HashSet<Item>();
            foreach (var (a, b) in pairs) if (!gone.Contains(a) && !gone.Contains(b)) gone.Add(Rank(b) < Rank(a) ? a : b);
            items.RemoveAll(gone.Contains);
        }

        static void Each(int count, bool beside, CancellationToken stop, Action<int> each)
        {
            int threads = beside ? (Environment.ProcessorCount >= 6 ? 2 : 1) : Math.Max(1, Math.Min(4, Environment.ProcessorCount - 1));
            try { Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = stop }, each); }
            catch (AggregateException e) { throw e.InnerException ?? e; }
        }

        // The piece from the game's own files, as it will be from ours.
        static LmtReader Listen(Item item, Dictionary<uint, (SoundInfo info, string path)> infos)
        {
            var sounds = new SoundInfo[item.Media.Count];
            var files = new Stream[sounds.Length];
            var open = new Dictionary<string, Stream>();
            try
            {
                for (int i = 0; i < sounds.Length; i++)
                {
                    var (info, path) = infos[item.Media[i]];
                    sounds[i] = info;
                    if (!open.TryGetValue(path, out files[i])) open.Add(path, files[i] = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1));
                }
            }
            catch { foreach (var s in open.Values) s.Dispose(); throw; }
            return new LmtReader((sounds, item.Score, files));
        }

        static bool Sounds(LmtReader r, CancellationToken stop)
        {
            var b = new float[1024 * r.Channels];
            for (long left = (long)(Measured * r.Rate); left > 0; left -= 1024)
            {
                stop.ThrowIfCancellationRequested();
                int n = r.Read(b, 1024) * r.Channels;
                for (int i = 0; i < n; i++) if (b[i] > Silence || b[i] < -Silence) return true;
                if (n < b.Length) break;
            }
            return false;
        }

        // What a track takes of its file; a sound that several have is shared among them.
        static long[] Sizes(List<Item> items, Dictionary<uint, (SoundInfo info, string path)> infos)
        {
            var use = new Dictionary<uint, (int users, double from, double to)>();
            foreach (var item in items)
            {
                foreach (uint m in item.Media) use[m] = use.TryGetValue(m, out var u) ? (u.users + 1, u.from, u.to) : (1, double.MaxValue, 0);
                foreach (var p in item.Score.Parts)
                    foreach (var c in p.Clips) { uint m = item.Media[c.Sound]; var u = use[m]; use[m] = (u.users, Math.Min(u.from, c.From), Math.Max(u.to, c.From + c.Length)); }
            }
            var share = new Dictionary<uint, long>();
            foreach (var (m, u) in use) share.Add(m, Part(infos[m].info, u.from, u.to).Size / u.users);
            var sizes = new long[items.Count];
            for (int i = 0; i < sizes.Length; i++) foreach (uint m in items[i].Media) sizes[i] += share[m];
            return sizes;
        }

        // (some more at both sides: rounding, and what a change of the rate looks ahead)
        static SoundInfo Part(SoundInfo s, double from, double to) => s.Cut((long)(from * s.Rate / 1000) - 64, (long)(to * s.Rate / 1000) + 64);

        static int Rank(Item i) => (i.Named ? 0 : 1000) + i.Track.Title.Length;

        static void Remove(List<Item> items, int at, string folder)
        {
            string file = items[at].Track.File;
            items.RemoveAt(at);
            if (!items.Exists(o => o.Track.File == file)) File.Delete(Path.Combine(folder, file));
        }

        // ------------------------------------------------ files

        // Pieces that share sounds go into one file, each sound once, and of it only what is heard.
        static void Write(List<Item> items, Dictionary<uint, (SoundInfo info, string path)> infos, WwiseMedia of, string folder, Action<float> progress, CancellationToken stop)
        {
            var first = new Dictionary<uint, int>();
            var group = new int[items.Count];
            int Top(int i) { while (group[i] != i) i = group[i] = group[group[i]]; return i; }
            for (int i = 0; i < items.Count; i++)
            {
                group[i] = i;
                foreach (uint m in items[i].Media)
                    if (first.TryGetValue(m, out int other)) { int a = Top(i), b = Top(other); group[Math.Max(a, b)] = Math.Min(a, b); }
                    else first.Add(m, i);
            }
            for (int g = 0, done = 0; g < items.Count; g++)
            {
                if (Top(g) != g) continue;
                stop.ThrowIfCancellationRequested();
                var numbers = new Dictionary<uint, int>();
                var ids = new List<uint>();
                var range = new List<(double from, double to)>();
                var tracks = new List<LmtTrack>();
                string name = items[g].Track.Id + Ending;
                for (int i = g; i < items.Count; i++)
                {
                    if (Top(i) != g) continue;
                    var item = items[i];
                    foreach (var p in item.Score.Parts)
                        foreach (var c in p.Clips)
                        {
                            uint m = item.Media[c.Sound];
                            if (!numbers.TryGetValue(m, out int n)) { numbers.Add(m, n = ids.Count); ids.Add(m); range.Add((double.MaxValue, 0)); }
                            c.Sound = n;
                            range[n] = (Math.Min(range[n].from, c.From), Math.Max(range[n].to, c.From + c.Length));
                        }
                    tracks.Add(item.Score);
                    item.Track.File = name;
                    done++;
                }
                var sounds = new List<SoundInfo>();
                var sources = new List<string>();
                for (int n = 0; n < ids.Count; n++)
                {
                    var (info, path) = infos[ids[n]];
                    sounds.Add(Part(info, range[n].from, range[n].to));
                    sources.Add(path);
                }
                LmtFile.Write(Path.Combine(folder, name), sounds, sources, tracks, stop, of == null ? null : ids.ConvertAll(of.Source));
                progress(done / (float)items.Count);
            }
        }

        // Opens every track as the player will, and listens to its beginning: how loud it is, and that it can be played.
        static void Measure(List<Item> items, string folder, bool beside, Action<string> say, Action<float> progress, CancellationToken stop)
        {
            int done = 0;
            var trouble = new string[items.Count];
            Each(items.Count, beside, stop, i =>
            {
                var t = items[i].Track;
                try
                {
                    using var r = new LmtReader(Path.Combine(folder, t.File), t.Part);
                    double loud = NdsLoudness.Of(r, Measured);
                    if (double.IsNaN(loud)) trouble[i] = "it gives no sound";
                    else t.Gain = (float)Math.Round(Math.Clamp(Loudness - loud, -24, 24), 1);
                }
                catch (InvalidDataException e) { trouble[i] = e.Message.TrimEnd('.'); }
                lock (items) progress(++done / (float)items.Count);
            });
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (trouble[i] == null) continue;
                say(items[i].Track.Title + " was left out: " + trouble[i] + ".");
                Remove(items, i, folder);
            }
        }

        /// <summary>Some thousands of a piece's samples, evenly over its beginning, to know the same piece again.</summary>
        sealed class Listener
        {
            readonly float[] kept = new float[8192];
            readonly int rate, step = 1, count;
            readonly long frames;

            internal Listener(LmtReader r, double seconds, CancellationToken stop)
            {
                rate = r.Rate; frames = r.Frames;
                long all = Math.Min(frames, (long)(seconds * rate));
                while (all / step >= kept.Length) step *= 2;
                var b = new float[1024 * r.Channels];
                for (long at = 0; at < all; at += 1024)
                {
                    stop.ThrowIfCancellationRequested();
                    int n = r.Read(b, (int)Math.Min(1024, all - at));
                    for (int i = (int)((step - at % step) % step); i < n && count < kept.Length; i += step) kept[count++] = r.Channels == 2 ? b[2 * i] + b[2 * i + 1] : 2 * b[i];
                    if (n < 1024) break;
                }
            }

            internal bool Same(Listener o, double alike)
            {
                if (rate != o.rate || step != o.step || Math.Abs(frames - o.frames) > rate / 50) return false;
                double ab = 0, aa = 0, bb = 0;
                for (int i = 0, n = Math.Min(count, o.count); i < n; i++) { ab += kept[i] * o.kept[i]; aa += kept[i] * kept[i]; bb += o.kept[i] * o.kept[i]; }
                return ab > alike * Math.Sqrt(aa * bb);
            }
        }
    }
}
