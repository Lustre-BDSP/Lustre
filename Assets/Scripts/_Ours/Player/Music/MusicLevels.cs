#if !SWITCH
// Music from other games: how loud the player's own files (and a mod's) are, so that a remix mastered loud plays as loud as everything else. Owned code.
//
// The readers of the games measure at the import; these files are only there, so each is measured once, one after the other in the background, and the result kept in a list among the working files.
// Until then a file plays a little lower than it is, as most are mastered louder than the games.
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace PcMusic
{
    public sealed class MusicLevels
    {
        /// <summary>What every track is brought to, in LUFS (the readers' own aim).</summary>
        public const float Aim = -18f;
        const float Unknown = -6f, Lowest = -24f, Highest = 12f;
        const long LargestPacked = 60L << 20, LargestWave = 400L << 20;     // (the engine unpacks a whole file for this: hours of music stay at Unknown)
        const int Measured = 20 * 60;                                       // seconds of a file that are listened to

        readonly string file;
        readonly Dictionary<string, float> known = new Dictionary<string, float>(StringComparer.Ordinal);

        public MusicLevels(string file)
        {
            this.file = file;
            try
            {
                if (!File.Exists(file)) return;
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    int tab = line.LastIndexOf('\t');
                    if (tab > 0 && float.TryParse(line.Substring(tab + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float db)) known[line.Substring(0, tab)] = Mathf.Clamp(db, Lowest, Highest);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        static string KeyOf(MusicLibrary.Entry e, string path)
        {
            var f = new FileInfo(path);
            return e.Key + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks;
        }

        /// <summary>Sets the level of each of these tracks, measuring the ones not known yet. `on`: false ends it.</summary>
        public IEnumerator Run(List<MusicLibrary.Entry> entries, Func<MusicLibrary.Entry, ITrackReader> open, Func<bool> on, Action<string> say)
        {
            var todo = new List<(MusicLibrary.Entry entry, string path, string key)>();
            foreach (var e in entries)
            {
                e.Level = Unknown;
                try
                {
                    string path = e.Path, key = KeyOf(e, path);
                    if (known.TryGetValue(key, out float db)) e.Level = db; else todo.Add((e, path, key));
                }
                catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            }
            foreach (var (e, path, key) in todo)
            {
                yield return new WaitForSecondsRealtime(0.25f);
                if (!on()) yield break;
                Task<double> work = null;
                ITrackReader reader = null;
                try { reader = open(e); }
                catch (Exception x) when (x is not OutOfMemoryException) { continue; }
                if (reader != null)
                {
                    work = Task.Run(() => { using (reader) return Of(reader); });
                    while (!work.IsCompleted) yield return null;
                }
                else
                {
                    string ending = Path.GetExtension(path).ToLowerInvariant();
                    long size;
                    try { size = new FileInfo(path).Length; }
                    catch (Exception x) when (x is IOException or UnauthorizedAccessException) { continue; }      // (taken away meanwhile)
                    if (size > (ending == ".wav" ? LargestWave : LargestPacked)) continue;
                    using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, MusicDeck.TypeOf(ending));
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success) continue;
                    var clip = DownloadHandlerAudioClip.GetContent(request);
                    if (!clip) continue;
                    while (clip.loadState == AudioDataLoadState.Loading) yield return null;
                    if (clip.loadState == AudioDataLoadState.Loaded && clip.channels is 1 or 2)
                    {
                        var samples = new ClipReader(clip.frequency, clip.channels);
                        work = Task.Run(() => Of(samples));
                        // (a clip gives its samples to the main thread only: a few seconds of music each frame)
                        int step = clip.frequency * 4;
                        for (int at = 0; at < clip.samples && at < (long)Measured * clip.frequency; at += step)
                        {
                            while (samples.Waiting > 2 && !work.IsCompleted) yield return null;
                            if (!on() || work.IsCompleted) break;
                            var part = new float[Math.Min(step, clip.samples - at) * clip.channels];
                            if (!clip.GetData(part, at)) break;
                            samples.Add(part);
                            yield return null;
                        }
                        samples.Finish();
                        while (!work.IsCompleted) yield return null;
                    }
                    UnityEngine.Object.Destroy(clip);
                }
                if (!on()) yield break;
                if (work == null || work.IsFaulted) { say?.Invoke(e.Key + ": its loudness could not be measured"); continue; }
                double lufs = work.Result;
                e.Level = double.IsNaN(lufs) ? 0f : Mathf.Clamp(Aim - (float)lufs, Lowest, Highest);
                known[key] = e.Level;
                say?.Invoke(e.Key + ": " + lufs.ToString("0.0", CultureInfo.InvariantCulture) + " LUFS, played at " + e.Level.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + " dB");
                try { File.AppendAllText(file, key + "\t" + e.Level.ToString("0.00", CultureInfo.InvariantCulture) + "\n", new UTF8Encoding(false)); }
                catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            }
        }

        static double Of(ITrackReader r) => NdsLoudness.Of(r, Measured);

        /// <summary>The engine's samples as a track, for the measuring thread.</summary>
        sealed class ClipReader : ITrackReader
        {
            readonly BlockingCollection<float[]> parts = new BlockingCollection<float[]>();
            float[] part;
            int at;

            public ClipReader(int rate, int channels) { Rate = rate; Channels = channels; }
            public int Rate { get; }
            public int Channels { get; }
            public long Frames => -1;
            public bool Loops => false;
            public int Waiting => parts.Count;
            public void Add(float[] samples) => parts.Add(samples);
            public void Finish() => parts.CompleteAdding();

            public int Read(float[] buffer, int frames)
            {
                int want = frames * Channels, got = 0;
                while (got < want)
                {
                    if (part == null || at == part.Length)
                    {
                        if (!parts.TryTake(out part, -1)) break;
                        at = 0;
                    }
                    int n = Math.Min(want - got, part.Length - at);
                    Array.Copy(part, at, buffer, got, n);
                    at += n;
                    got += n;
                }
                return got / Channels;
            }

            public void Restart() { }
            public void Dispose() { }
        }
    }
}
#endif
