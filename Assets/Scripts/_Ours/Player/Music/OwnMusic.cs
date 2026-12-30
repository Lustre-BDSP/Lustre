// The songs of the game itself (Brilliant Diamond, Shining Pearl), to be chosen for other places and battles too, or to have a playlist with them. Owned code; nothing of UnityEngine.
//
// Nothing is imported and no sound is copied: a list (tracks.tsv and the songs' scores, some hundred KB) is made once from the game's sound bank, on a thread beside the game, and kept
// among the working files; the sounds are played from the converted game's own file. A list belongs to one bank and one version of the reader: with another one it is made again.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace PcMusic
{
    public sealed class OwnMusic
    {
        public const string Id = "bdsp", Name = "Brilliant Diamond and Shining Pearl";
        const string Bank = "Delphis_Main.bnk", FolderName = "songs of the game", Making = ".new-";
        const int Version = 1;                              // (goes up when the list becomes better)

        /// <summary>The folder of the game's sounds, in its data file.</summary>
        public static string Sounds { get; private set; }

        readonly string root, folder;
        readonly Action<string> say;
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        volatile bool finished;
        volatile float progress;

        /// <summary>Over, whatever came of it.</summary>
        public bool Finished => finished;
        public float Progress => progress;
        /// <summary>Its folder when it was made, else null.</summary>
        public string Made { get; private set; }

        /// <summary>The list for these sounds when it is there; else (null, the one that is being made now), or (null, null) when there are no sounds.</summary>
        public static (string folder, OwnMusic making) Of(string sounds, string cache, Action<string> say)
        {
            Sounds = sounds;
            string bank = Path.Combine(sounds, Bank);
            try
            {
                if (!PcConvert.PackFiles.Exists(bank)) return default;
                string root = Path.Combine(cache, FolderName), folder = Path.Combine(root, Version + "-" + KeyOf(bank));
                return File.Exists(Path.Combine(folder, MusicTable.FileName)) ? (folder, null) : (null, new OwnMusic(root, folder, say));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { say("the game's own songs: " + e.Message); return default; }
        }

        // the bank's number of its first and last bytes and its size: another bank has another one
        static string KeyOf(string bank)
        {
            const int Part = 1 << 16;
            using var s = PcConvert.PackFiles.OpenRead(bank);
            using var sum = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
            var b = new byte[(int)Math.Min(Part, s.Length)];
            s.ReadExactly(b);
            sum.AppendData(b);
            s.Position = s.Length - b.Length;
            s.ReadExactly(b);
            sum.AppendData(b);
            sum.AppendData(BitConverter.GetBytes(s.Length));
            return BitConverter.ToString(sum.GetHashAndReset(), 0, 8).Replace("-", "").ToLowerInvariant();
        }

        OwnMusic(string root, string folder, Action<string> say)
        {
            this.root = root; this.folder = folder; this.say = say;
            new Thread(Run) { IsBackground = true, Name = "Songs of the game", Priority = ThreadPriority.BelowNormal }.Start();
        }

        public void Cancel() => stop.Cancel();

        // by kind (what has none last), then by name ("Event music 2" before "Event music 10"); the DS sound's versions after all others
        static int InOrder(MusicTrack a, MusicTrack b)
        {
            static bool Old(MusicTrack t) => t.Title.EndsWith("DS sound)", StringComparison.Ordinal);
            static string Name(string s) => System.Text.RegularExpressions.Regex.Replace(s, "[0-9]+", m => m.Value.PadLeft(6, '0'));
            int by = Old(a).CompareTo(Old(b));
            if (by == 0) by = (a.Kind == MusicKind.Other).CompareTo(b.Kind == MusicKind.Other);
            if (by == 0) by = a.Kind.CompareTo(b.Kind);
            return by != 0 ? by : string.CompareOrdinal(Name(a.Title), Name(b.Title));
        }

        void Run()
        {
            string made = Path.Combine(root, Making + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                // (left by a game that was closed while it made one; a second window may be making its own just now)
                foreach (string left in Directory.GetDirectories(root, Making + "*")) if (Directory.GetLastWriteTimeUtc(left) < DateTime.UtcNow.AddHours(-1)) Directory.Delete(left, true);
                Directory.CreateDirectory(made);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var tracks = SwitchMusic.List(Sounds, Bank, made, say, p => progress = p, stop.Token);
                tracks.Sort(InOrder);
                MusicTable.Write(made, tracks);
                // (another window may have finished one meanwhile; one without its list is of no use, and would be made anew at every start)
                if (Directory.Exists(folder) && !File.Exists(Path.Combine(folder, MusicTable.FileName))) Directory.Delete(folder, true);
                if (!Directory.Exists(folder)) Directory.Move(made, folder);
                say("the game's own songs: " + tracks.Count + ", listed in " + clock.Elapsed.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s");
                Made = folder;
                foreach (string old in Directory.GetDirectories(root)) if (old != folder && !Path.GetFileName(old).StartsWith(Making, StringComparison.Ordinal)) Directory.Delete(old, true);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { say("the game's own songs cannot be listed: " + e); }
            finally
            {
                try { if (Directory.Exists(made)) Directory.Delete(made, true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { say("left over: " + e.Message); }
                finished = true;
            }
        }
    }
}
