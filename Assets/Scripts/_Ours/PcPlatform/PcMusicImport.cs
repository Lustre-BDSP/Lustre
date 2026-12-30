#if !SWITCH
// PC platform layer, music from other games: one import, or the look at what a game copy has before it, on a thread of its own (the start menu's Music page). NOT
// shipped code.
//
// The reader writes into a new folder beside the others; only a whole import is put in place of an earlier one of the same game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PcMusic;

namespace PcPlatform
{
    public sealed class PcMusicImport
    {
        readonly IMusicSource source;
        readonly string path;
        readonly Predicate<MusicTrack> want;
        /// <summary>A look only (nothing is kept): what the game copy has, and about how many bytes each takes (0: not known).</summary>
        public readonly List<(MusicTrack track, long bytes)> Found;
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        volatile bool finished;
        volatile float progress;

        public readonly string Game, Name;
        public bool Finished => finished;
        public float Progress => progress;
        public bool Stopped { get; private set; }
        /// <summary>Why nothing was imported, or null.</summary>
        public string Problem { get; private set; }
        public int Tracks { get; private set; }
        public long Bytes { get; private set; }

        public static PcMusicImport Look(IMusicSource source, string game, string path) => new PcMusicImport(source, game, path, null, true).Start();

        /// <summary>`want`: the tracks to import, null for all. `bytes`: about what those take (0: not known).</summary>
        public PcMusicImport(IMusicSource source, string game, string path, Predicate<MusicTrack> want = null, long bytes = 0) : this(source, game, path, want, false) => needs = Needs(source, game, bytes);

        /// <summary>What has to be free for an import whose songs take about so many bytes: they lie beside an earlier import until they are whole.</summary>
        public static long Needs(IMusicSource source, string game, long bytes)
        {
            if (bytes <= 0) bytes = MusicSources.SizeOf(game) * 1_000_000L;
            return bytes > 0 ? bytes + bytes / 10 + 50_000_000 : source is NdsMusic ? 100_000_000 : 1_500_000_000;
        }

        /// <summary>Why an import like that cannot start, or null.</summary>
        public static string NoRoom(IMusicSource source, string game, long bytes) => PcPhoneWays.NoRoom(PcMusicPlayer.GamesFolder, Needs(source, game, bytes));

        readonly long needs;

        PcMusicImport(IMusicSource source, string game, string path, Predicate<MusicTrack> want, bool look)
        {
            this.want = want;
            if (look) Found = new List<(MusicTrack, long)>();
            this.source = source;
            this.path = path;
            Game = game;
            Name = MusicSources.NameOf(game);
        }

        /// <summary>Begins; asked for by whoever made it.</summary>
        public PcMusicImport Start()
        {
            new Thread(Run) { IsBackground = true, Name = "Music import", Priority = ThreadPriority.BelowNormal }.Start();
            return this;
        }

        public void Cancel() => stop.Cancel();

        static void Say(string text) => PcConfig.Log("music import: " + text);

        void Run()
        {
            string root = PcMusicPlayer.GamesFolder, made = Path.Combine(root, ".new-" + Game), old = Path.Combine(root, ".old-" + Game), place = Path.Combine(root, Game);
            PcStageLog.Begin((Found != null ? "music, a look: " : "music: ") + Name, 1);
            PcStageLog.Next("music import");
            try
            {
                Problem = PcPhoneWays.NoRoom(root, Found != null ? 0 : needs);
                if (Problem != null) return;
                Directory.CreateDirectory(root);
                Remove(made);
                PutBack(old, place);
                Remove(old);
                Directory.CreateDirectory(made);
                List<MusicTrack> tracks = source.Import(path, Game, made, Wanted(), Say, p => progress = Math.Clamp(p, 0f, 1f), stop.Token);
                stop.Token.ThrowIfCancellationRequested();
                if (Found != null) { if (Found.Count == 0) Problem = "No music was found in this game copy."; return; }
                if (tracks.Count == 0) { Problem = "No music was found in this game copy."; return; }
                MusicTable.Write(made, tracks, MusicSources.ReaderOf(Game));
                foreach (var f in new DirectoryInfo(made).EnumerateFiles("*", SearchOption.AllDirectories)) Bytes += f.Length;
                if (Directory.Exists(place)) Directory.Move(place, old);
                Directory.Move(made, place);
                Remove(old);
                Tracks = tracks.Count;
                Say(Name + ": " + Tracks + " tracks, " + (Bytes / 1e6).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " MB");
            }
            catch (OperationCanceledException) { Stopped = true; }
            catch (Exception e)
            {
                Problem = e is OutOfMemoryException ? "There is not enough memory to import this game's music." : e.Message;
                Say(Name + ": " + e);
                PcStageLog.Failure(e.GetType().Name + ": " + e.Message, e.StackTrace);
            }
            finally
            {
                try { Remove(made); PutBack(old, place); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("left over: " + e.Message); }
                PcStageLog.End(Problem != null ? "FAILED: " + Problem : Stopped ? "stopped by the player" : "done");
                finished = true;
            }
        }

        MusicWanted Wanted()
        {
            if (Found != null) 
            {
                var known = new HashSet<string>(StringComparer.Ordinal);
                return (t, bytes) => { if (t.Same == null || known.Add(t.Same)) Found.Add((t, bytes)); return false; };
            }
            return want == null ? null : (t, _) => want(t);
        }

        // (our own folders only: made above, or the earlier import of the same game)
        static void Remove(string folder) { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

        static void PutBack(string old, string place) { if (Directory.Exists(old) && !Directory.Exists(place)) Directory.Move(old, place); }

        /// <summary>An earlier import whose replacing was cut off between its two moves (the game was closed just then) is back in its place; one that has been replaced and
        /// could not be deleted then goes.</summary>
        public static void PutBack()
        {
            string root = PcMusicPlayer.GamesFolder;
            try
            {
                if (!Directory.Exists(root)) return;
                foreach (string old in Directory.GetDirectories(root, ".old-*"))
                {
                    string place = Path.Combine(root, Path.GetFileName(old).Substring(5));
                    PutBack(old, place);
                    if (File.Exists(Path.Combine(place, MusicTable.FileName))) Remove(old);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("left over: " + e.Message); }
        }

        /// <summary>An imported game taken away again; it can be imported anew from its copy. Null, or why not.</summary>
        public static string Delete(string game)
        {
            string folder = Path.Combine(PcMusicPlayer.GamesFolder, game);
            if (MusicSources.NameOf(game) == null || !File.Exists(Path.Combine(folder, MusicTable.FileName))) return "not there";
            // (an earlier import that is still beside it first: PutBack would bring it back)
            try { Remove(Path.Combine(PcMusicPlayer.GamesFolder, ".old-" + game)); Remove(folder); return null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
        }

        /// <summary>Songs of the player's own into their folder: Android's chooser has put them there, an iPhone's shows where they are. Null, or what went wrong.</summary>
        public static string TakeSongs(string[] chosen, string folder)
        {
            foreach (string f in chosen)
            {
                string part = null;
                try
                {
                    string name = Path.GetFileName(f), to = Path.Combine(folder, name);
                    if (string.Equals(Path.GetFullPath(f), Path.GetFullPath(to), StringComparison.Ordinal)) continue;
                    // (another song of that name stays, this one gets a number, as Android's chooser does it: LustrePicker)
                    bool there = false;
                    for (int n = 2; File.Exists(to) && !(there = Same(f, to)); n++) to = Path.Combine(folder, n + " " + name);
                    if (there) continue;
                    if (PcPhoneWays.NoRoom(folder, new FileInfo(f).Length + 50_000_000) is string full) return full;
                    // (under its name once it is whole)
                    File.Copy(f, part = to + ".coming", true);
                    File.Move(part, to);
                    part = null;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
                finally
                {
                    try { if (part != null) File.Delete(part); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("left over: " + e.Message); }
                }
            }
            return null;
        }

        static bool Same(string a, string b)
        {
            using FileStream x = File.OpenRead(a), y = File.OpenRead(b);
            if (x.Length != y.Length) return false;
            byte[] p = new byte[1 << 16], q = new byte[1 << 16];
            for (int n; (n = x.Read(p, 0, p.Length)) > 0; )
            {
                for (int have = 0, k; have < n; have += k) if ((k = y.Read(q, have, n - have)) <= 0) return false;
                if (!p.AsSpan(0, n).SequenceEqual(q.AsSpan(0, n))) return false;
            }
            return true;
        }
    }
}
#endif
