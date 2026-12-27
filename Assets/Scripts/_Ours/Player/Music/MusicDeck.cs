#if !SWITCH
// Music from other games: one track being played. Owned code.
//
// A track of our readers is decoded on one sound thread of our own (all decks share it) into a second of samples ahead; Unity's stream only copies from there, so a slow moment of the game or
// of the decoder is never heard. The player's own .mp3 / .ogg / .wav files are decoded by the engine itself (streamed from the file).
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

namespace PcMusic
{
    /// <summary>A reader's samples, decoded ahead on the sound thread. One writer (that thread), one reader (Unity's stream).</summary>
    public sealed class MusicStream : IDisposable
    {
        const int Chunk = 1024;
        static readonly List<MusicStream> streams = new List<MusicStream>();
        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static Thread thread;

        readonly ITrackReader reader;
        readonly float[] ring, chunk;
        readonly int channels;
        readonly float gain;
        readonly bool repeat;
        long written, read;                                 // samples since the start
        volatile bool ended, closed;
        volatile string problem;
        float loudest;                                      // (tests: the loudest sample handed out since asked)

        /// <summary>`repeat`: a track without a loop starts again at its end.</summary>
        public MusicStream(ITrackReader reader, float gainDb, bool repeat)
        {
            this.reader = reader;
            this.repeat = repeat;
            channels = reader.Channels;
            if (channels is not (1 or 2) || reader.Rate is < 4000 or > 192000) { reader.Dispose(); throw new InvalidDataException("a track with " + channels + " channels at " + reader.Rate + " Hz"); }
            gain = Mathf.Pow(10f, gainDb / 20f);
            chunk = new float[Chunk * channels];
            ring = new float[reader.Rate / Chunk * Chunk * channels + chunk.Length];
            lock (streams)
            {
                streams.Add(this);
                if (thread == null)
                {
                    thread = new Thread(Run) { IsBackground = true, Name = "Lustre music", Priority = System.Threading.ThreadPriority.AboveNormal };
                    thread.Start();
                }
            }
            wake.Set();
        }

        public int Rate => reader.Rate;
        public int Channels => channels;
        /// <summary>Enough is decoded to start.</summary>
        public bool Ready => ended || Interlocked.Read(ref written) >= ring.Length / 3;
        /// <summary>Everything was heard, and it does not start again.</summary>
        public bool Ended => ended && Interlocked.Read(ref read) >= Interlocked.Read(ref written);
        /// <summary>Why it ended early, or null.</summary>
        public string Problem => problem;
        public float Loudest { get { float v = loudest; loudest = 0f; return v; } }
        public float Seconds => Interlocked.Read(ref read) / (float)(channels * reader.Rate);

        static void Run()
        {
            var now = new List<MusicStream>();
            while (true)
            {
                now.Clear();
                lock (streams) now.AddRange(streams);
                bool any = false;
                foreach (var s in now) any |= s.Step();
                if (!any) wake.WaitOne(now.Count > 0 ? 50 : 1000);
            }
        }

        // one piece decoded; false: nothing to do
        bool Step()
        {
            if (closed)
            {
                // (gone from the list only when its file is closed: WaitClosed goes by that)
                try { reader.Dispose(); }
                catch (Exception e) when (e is not OutOfMemoryException) { }
                finally { lock (streams) streams.Remove(this); }
                return false;
            }
            if (ended || ring.Length - (Interlocked.Read(ref written) - Interlocked.Read(ref read)) < chunk.Length) return false;
            int got = 0;
            bool end = false;
            try
            {
                got = reader.Read(chunk, Chunk);
                if (got < Chunk && repeat && !reader.Loops && written > 0)
                {
                    reader.Restart();
                    int more = 0;
                    if (got == 0) more = reader.Read(chunk, Chunk);
                    got += more;
                    if (got == 0) end = true;
                }
                else if (got < Chunk) end = true;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                problem = e.Message;
                end = true;
            }
            int n = Math.Clamp(got, 0, Chunk) * channels, at = (int)(written % ring.Length);
            for (int i = 0; i < n; i++)
            {
                ring[at] = chunk[i] * gain;
                if (++at == ring.Length) at = 0;
            }
            Interlocked.Add(ref written, n);
            if (end) ended = true;                          // (only now: the last samples are there to be heard)
            return true;
        }

        /// <summary>Unity's stream asks (its own thread): what is there, then silence.</summary>
        public void Fill(float[] data)
        {
            int n = (int)Math.Min(data.Length, Interlocked.Read(ref written) - Interlocked.Read(ref read)), at = (int)(read % ring.Length);
            float top = loudest;
            for (int i = 0; i < n; i++)
            {
                float v = ring[at];
                if (++at == ring.Length) at = 0;
                // (over 0.8 bent softly to 1: a loud track does not crackle)
                float a = v < 0f ? -v : v;
                if (a > 0.8f) { a = 0.8f + 0.2f * (1f - 1f / (1f + (a - 0.8f) * 5f)); v = v < 0f ? -a : a; }
                if (a > top) top = a;
                data[i] = v;
            }
            Array.Clear(data, n, data.Length - n);
            loudest = top;
            Interlocked.Add(ref read, n);
            wake.Set();
        }

        public void Dispose() { closed = true; wake.Set(); }

        /// <summary>Until the sound thread has closed the files of every stream that was disposed (a moment; half a second at most).</summary>
        public static void WaitClosed()
        {
            for (int i = 0; i < 100; i++)
            {
                lock (streams) if (!streams.Exists(s => s.closed)) return;
                wake.Set();
                Thread.Sleep(5);
            }
        }
    }

    /// <summary>A track on an AudioSource of its own, with fades.</summary>
    public sealed class MusicDeck : IDisposable
    {
        public readonly MusicLibrary.Entry Entry;
        readonly AudioSource source;
        readonly bool repeat;
        MusicStream stream;
        AudioClip clip;
        UnityWebRequest request;
        float level, target, speed, db;
        bool paused, started;

        /// <summary>What went wrong, or null: the deck is then silent and the game's own music plays.</summary>
        public string Problem { get; private set; }
        public bool Ended { get; private set; }
        public bool Playing => started && !paused && Problem == null;
        public float Level => level;
        public float Seconds => stream != null ? stream.Seconds : source ? source.time : 0f;
        /// <summary>(tests) The loudest sample since asked, before the volume.</summary>
        public float Loudest()
        {
            if (stream != null) return stream.Loudest;
            if (!Playing || !source) return 0f;
            if (AudioListener.volume <= 0f) return source.isPlaying && source.time > 0f ? 1f : 0f;      // (mute=1: the engine mixes nothing)
            var some = new float[256];
            source.GetOutputData(some, 0);
            float top = 0f;
            foreach (float v in some) top = Mathf.Max(top, Mathf.Abs(v));
            return top;
        }

        public MusicDeck(MusicLibrary.Entry entry, GameObject on, bool repeat, Func<MusicLibrary.Entry, ITrackReader> open)
        {
            Entry = entry;
            this.repeat = repeat;
            source = on.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.priority = 0;
            source.volume = 0f;
            source.ignoreListenerPause = false;
            try
            {
                var reader = open(entry);
                if (reader != null) { stream = new MusicStream(reader, entry.Track.Gain, repeat); return; }
                string path = entry.Path;
                var type = TypeOf(System.IO.Path.GetExtension(path).ToLowerInvariant());
                if (type == AudioType.UNKNOWN || !File.Exists(path)) { Problem = "cannot be played here"; return; }
                request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, type);
                ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = true;
                request.SendWebRequest();
            }
            catch (Exception e) when (e is not OutOfMemoryException) { Problem = e.Message; }
        }

        internal static AudioType TypeOf(string ending) => ending switch { ".mp3" => AudioType.MPEG, ".ogg" => AudioType.OGGVORBIS, ".wav" => AudioType.WAV, _ => AudioType.UNKNOWN };

        /// <summary>To that level (0..1) in so many seconds.</summary>
        public void Fade(float to, float seconds)
        {
            target = to;
            speed = seconds > 0.001f ? 1f / seconds : 1000f;
        }

        public void Pause(bool on)
        {
            if (paused == on) return;
            paused = on;
            if (!started || !source) return;
            if (on) source.Pause(); else source.UnPause();
        }

        /// <summary>Every frame, with the volume of the moment.</summary>
        public void Tick(float volume, float dt)
        {
            if (Problem != null || !source) return;
            level = Mathf.MoveTowards(level, target, speed * dt);
            // (measured while it plays: it goes there without a step)
            db = started ? Mathf.MoveTowards(db, Entry.Level, 6f * dt) : Entry.Level;
            source.volume = Mathf.Clamp01(level * volume * Mathf.Pow(10f, db / 20f));
            if (!started) { if (!paused) Start(); return; }
            if (stream != null)
            {
                if (stream.Problem != null) Fail(stream.Problem);
                else if (stream.Ended) Ended = true;
            }
            else if (!repeat && !paused && !source.isPlaying && !AudioListener.pause) Ended = true;
        }

        void Start()
        {
            if (stream != null)
            {
                if (!stream.Ready) return;
                if (stream.Problem != null) { Fail(stream.Problem); return; }
                // (the length says nothing: the clip goes round and round over the stream)
                clip = AudioClip.Create("Lustre music", stream.Rate * 8, stream.Channels, stream.Rate, true, stream.Fill);
                source.loop = true;
            }
            else
            {
                if (request == null || !request.isDone) return;
                if (request.result != UnityWebRequest.Result.Success) { Fail(request.error); return; }
                clip = DownloadHandlerAudioClip.GetContent(request);
                if (!clip || clip.loadState == AudioDataLoadState.Failed) { Fail("not a sound file the engine can read"); return; }
                source.loop = repeat;
            }
            source.clip = clip;
            source.Play();
            started = true;
        }

        void Fail(string why)
        {
            Problem = string.IsNullOrEmpty(why) ? "cannot be played" : why;
            if (source) source.Stop();
        }

        public void Dispose()
        {
            if (source) { source.Stop(); source.clip = null; UnityEngine.Object.Destroy(source); }
            stream?.Dispose();
            if (clip) UnityEngine.Object.Destroy(clip);
            request?.Dispose();
        }
    }
}
#endif
