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

        public static PcMusicImport Look(IMusicSource source, string game, string path) => new PcMusicImport(source, game, path, null, true);

        /// <summary>`want`: the tracks to import, null for all.</summary>
        public PcMusicImport(IMusicSource source, string game, string path, Predicate<MusicTrack> want = null) : this(source, game, path, want, false) { }

        PcMusicImport(IMusicSource source, string game, string path, Predicate<MusicTrack> want, bool look)
        {
            this.want = want;
            if (look) Found = new List<(MusicTrack, long)>();
            this.source = source;
            this.path = path;
            Game = game;
            Name = MusicSources.NameOf(game);
            new Thread(Run) { IsBackground = true, Name = "Music import", Priority = ThreadPriority.BelowNormal }.Start();
        }

        public void Cancel() => stop.Cancel();

        static void Say(string text) => PcConfig.Log("music import: " + text);

        void Run()
        {
            string root = PcMusicPlayer.GamesFolder, made = Path.Combine(root, ".new-" + Game), old = Path.Combine(root, ".old-" + Game), place = Path.Combine(root, Game);
            try
            {
                Problem = PcConvert.DataDisk.Problem(root, Found != null || source is NdsMusic ? 100_000_000 : 1_500_000_000, "Importing music");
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
            }
            finally
            {
                try { Remove(made); PutBack(old, place); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("left over: " + e.Message); }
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

        /// <summary>An earlier import whose replacing was cut off between its two moves (the game was closed just then) is back in its place.</summary>
        public static void PutBack()
        {
            string root = PcMusicPlayer.GamesFolder;
            try
            {
                if (!Directory.Exists(root)) return;
                foreach (string old in Directory.GetDirectories(root, ".old-*")) PutBack(old, Path.Combine(root, Path.GetFileName(old).Substring(5)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("left over: " + e.Message); }
        }

        /// <summary>An imported game taken away again; it can be imported anew from its copy. Null, or why not.</summary>
        public static string Delete(string game)
        {
            string folder = Path.Combine(PcMusicPlayer.GamesFolder, game);
            if (MusicSources.NameOf(game) == null || !File.Exists(Path.Combine(folder, MusicTable.FileName))) return "not there";
            try { Remove(folder); return null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
        }
    }
}
#endif
