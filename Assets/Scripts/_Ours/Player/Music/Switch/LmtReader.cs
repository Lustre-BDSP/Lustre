// Music of the Switch games: plays a score (LmtFile). Owned code; nothing of UnityEngine.
//
// The parts follow each other on one clock of frames; a part's clips are started when the clock comes to them and are added up. Everything is made ready when the file is opened:
// Read takes no memory. A loop is only the order going on: the sounds at its end ring on over its start as the game has them, and no frame is lost or doubled. Where one sound is cut and
// the next begins at another level (some of the games' loops do: a click), the step is taken out over the next few samples.
using System;
using System.Collections.Generic;
using System.IO;

namespace PcMusic
{
    internal sealed class LmtReader : ITrackReader
    {
        const int Chunk = 512, MostVoices = 64, MostCues = 100_000, MostStarts = 1_000_000, Near = 64;
        const float Step = 0.0005f, Fall = 0.98f;           // a jump that is smoothed (-66 dB), and how fast that fades: a thousandth of a second

        struct Clip
        {
            internal int Sound;
            internal long Length, From;                     // frames of the score; From in the sound's own frames
            internal float Gain;
            internal (int kind, (float time, float value, int curve)[] points)[] Curves;
            internal double EnvelopeAt;                     // s
        }

        // A sound being played, or ready to be.
        sealed class Voice
        {
            internal int Sound;
            internal SoundStream Stream;
            internal Bend Bend;                             // when its rate is not the score's
            internal bool Busy;
            internal long Start, End;
            internal Clip Clip;
        }

        /// <summary>A clip and when it is started: on the clock, or in the loop from the loop's start on, there with how many passes later its time has come.</summary>
        struct Cue { internal long At; internal int Later; internal Clip Clip; }

        readonly Stream[] files;                            // a sound's, by its number
        readonly SoundInfo[] sounds;
        readonly Cue[] first, again;                        // of the first pass, and of all later ones; by time
        readonly int rate;
        readonly long origin, end, loopAt, loop;
        readonly Voice[] voices;
        readonly float[] piece;
        readonly float[] last = new float[2], fix = new float[2], steep = new float[2];
        long now, pass;                                     // the clock; the loop's pass that is being gone through (0: the first)
        int nextFirst, nextAgain;
        /// <summary>For the tests: the plain sum, with the games' own steps.</summary>
        internal bool Plain;

        public int Rate { get; }
        public int Channels { get; }
        public long Frames => end - origin;
        public bool Loops => loop > 0;

        internal LmtReader(string path, string name) : this(Load(path, name)) { }

        static (SoundInfo[], LmtTrack, Stream[]) Load(string path, string name)
        {
            var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1);
            try
            {
                var (sounds, tracks) = LmtFile.Read(file, out var of);
                var t = string.IsNullOrEmpty(name) ? tracks[0] : Array.Find(tracks, x => x.Name == name) ?? throw new InvalidDataException("The music file has no track of that name.");
                var files = new Stream[sounds.Length];
                if (of == null) { Array.Fill(files, file); return (sounds, t, files); }
                var open = new Dictionary<string, Stream>();
                try
                {
                    for (int i = 0; i < sounds.Length; i++)
                    {
                        // (another song in the same file may need sounds this one does not: they are not looked for)
                        if (!t.Parts.Exists(p => p.Clips.Exists(c => c.Sound == i))) { files[i] = Stream.Null; continue; }
                        if (OwnMusic.Sounds == null || !PcConvert.PackFiles.Locate(Path.Combine(OwnMusic.Sounds, of[i]), out string real, out long at, out long length) || sounds[i].At > length - sounds[i].Size)
                            throw new InvalidDataException("A sound of the game is missing.");
                        sounds[i].At += at;
                        if (!open.TryGetValue(real, out files[i])) open.Add(real, files[i] = new FileStream(real, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1));
                    }
                }
                catch { foreach (var s in open.Values) s.Dispose(); throw; }
                file.Dispose();
                return (sounds, t, files);
            }
            catch { file.Dispose(); throw; }
        }

        /// <summary>A score that is in no file yet, with where its sounds are. The streams are the reader's from here on.</summary>
        internal LmtReader((SoundInfo[] sounds, LmtTrack track, Stream[] files) score)
        {
            LmtTrack t;
            (sounds, t, files) = score;
            try
            {
                rate = t.Rate; Rate = t.PlayRate; Channels = t.Channels;
                var entry = new long[t.Order.Count + 1];
                double ms = 0;
                for (int i = 0; i < t.Order.Count; i++)
                {
                    entry[i] = Frame(ms);
                    ms += t.Parts[t.Order[i]].Exit - t.Parts[t.Order[i]].Entry;
                    if (ms > LmtFile.Longest) throw new InvalidDataException("The music file is damaged.");
                }
                entry[t.Order.Count] = end = Frame(ms);
                if (t.LoopFrom >= 0)
                {
                    loopAt = entry[t.LoopFrom];
                    loop = end - loopAt;
                    if (loop < Chunk) throw new InvalidDataException("The music file is damaged.");
                }
                var once = new List<Cue>();
                var more = new List<Cue>();
                for (int i = 0; i < t.Order.Count; i++)
                {
                    var part = t.Parts[t.Order[i]];
                    foreach (var c in part.Clips)
                    {
                        long start = Frame(c.Start - part.Entry), length = Frame(c.Start + c.Length - part.Entry) - start, at = entry[i] + start;
                        if (length <= 0) continue;
                        var clip = new Clip
                        {
                            Sound = c.Sound, Length = length, From = (long)Math.Round(c.From * sounds[c.Sound].Rate / 1000),
                            Gain = (float)Math.Pow(10, c.Volume / 20), Curves = c.Curves, EnvelopeAt = c.EnvelopeAt / 1000
                        };
                        once.Add(new Cue { At = at, Clip = clip });
                        if (once.Count > MostCues) throw new InvalidDataException("The music file is damaged.");
                        if (i == 0) origin = Math.Min(origin, at);
                        if (!Loops) end = Math.Max(end, at + length);       // (what rings on after the last exit is still music)
                        if (!Loops || i < t.LoopFrom) continue;
                        // (a clip may begin before the loop's start, that is in the pass before, or after its end)
                        long from = at - loopAt, later = from >= 0 ? from / loop : -((loop - 1 - from) / loop);
                        if (Math.Abs(later) > 1000) throw new InvalidDataException("The music file is damaged.");
                        more.Add(new Cue { At = from - later * loop, Later = (int)later, Clip = clip });
                    }
                }
                if (end <= origin) throw new InvalidDataException("The music file is damaged.");
                Comparison<Cue> byTime = (a, b) => a.At != b.At ? a.At.CompareTo(b.At) : a.Clip.Sound.CompareTo(b.Clip.Sound);
                once.Sort(byTime);
                more.Sort(byTime);
                first = once.ToArray();
                again = more.ToArray();
                voices = MakeVoices();
                piece = new float[2 * Chunk];
                Restart();
            }
            catch { Dispose(); throw; }
        }

        long Frame(double ms) => (long)Math.Round(ms * rate / 1000);

        public void Dispose() { foreach (var f in files) f.Dispose(); }

        public void Restart()
        {
            foreach (var v in voices) v.Busy = false;
            now = origin;
            nextFirst = nextAgain = 0;
            pass = 0;
            last[0] = last[1] = fix[0] = fix[1] = steep[0] = steep[1] = 0;
        }

        // How many clips of each sound are heard at once at most: gone through is the first pass, then the loop until the first clips of each have ended, and one pass more. After that
        // every pass is like the one before.
        Voice[] MakeVoices()
        {
            var most = new int[sounds.Length];
            var open = new List<(int sound, long end)>();
            long settled = 0;
            foreach (var c in first) settled = Math.Max(settled, c.At + c.Clip.Length);
            foreach (var c in again) settled = Math.Max(settled, loopAt + Math.Max(0, 1 + c.Later) * loop + c.At + c.Clip.Length);
            settled += loop + 2 * Chunk;
            // (in the order Begin starts them)
            for (int i = 0, k = 0, p = 0, steps = 0; ; )
            {
                long once = i < first.Length ? first[i].At : long.MaxValue, more = again.Length > 0 ? loopAt + p * loop + again[k].At : long.MaxValue;
                if (Math.Min(once, more) > settled) break;
                if (++steps > MostStarts) throw new InvalidDataException("The music file is damaged.");
                Cue c;
                if (once <= more) c = first[i++];
                else
                {
                    c = again[k];
                    bool heard = p - c.Later >= 1;
                    if (++k == again.Length) { k = 0; p++; }
                    if (!heard) continue;
                }
                long at = Math.Min(once, more), until = at + c.Clip.Length;
                int sound = c.Clip.Sound;
                // (two chunks more: a voice is taken when the chunk its clip lies in begins, and is free again when the chunk of its end is over)
                open.RemoveAll(o => o.end + 2 * Chunk <= at);
                open.Add((sound, until));
                if (open.Count > MostVoices) throw new InvalidDataException("The music file is damaged.");
                int n = 0;
                foreach (var o in open) if (o.sound == sound) n++;
                most[sound] = Math.Max(most[sound], n);
            }
            var list = new List<Voice>();
            for (int s = 0; s < sounds.Length; s++)
                for (int i = 0; i < most[s]; i++)
                {
                    var v = new Voice { Sound = s, Stream = new SoundStream(sounds[s], files[s]) };
                    if (sounds[s].Rate != rate) v.Bend = new Bend(v.Stream, sounds[s].Rate, rate, Chunk);
                    list.Add(v);
                }
            return list.ToArray();
        }

        public int Read(float[] buffer, int frames)
        {
            frames = Math.Min(frames, buffer.Length / Channels);
            int done = 0;
            try
            {
                while (done < frames)
                {
                    int n = Math.Min(Chunk, frames - done);
                    if (!Loops) n = (int)Math.Min(n, end - now);
                    if (n <= 0) break;
                    Begin(now + n);
                    Array.Clear(buffer, done * Channels, n * Channels);
                    long edge = long.MaxValue;
                    foreach (var v in voices)
                    {
                        if (!v.Busy) continue;
                        if (v.Start >= now) edge = Math.Min(edge, v.Start);
                        if (v.End >= now) edge = Math.Min(edge, v.End);
                        Mix(v, buffer, done, n);
                    }
                    if (!Plain) Smooth(buffer, done, n, edge);
                    now += n;
                    done += n;
                }
            }
            catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or ArithmeticException or EndOfStreamException)
            {
                throw new InvalidDataException("The music file is damaged.", e);
            }
            return done;
        }

        // Starts the clips that are heard before this frame.
        void Begin(long until)
        {
            for (; nextFirst < first.Length && first[nextFirst].At < until; nextFirst++) Begin(first[nextFirst].Clip, first[nextFirst].At);
            if (again.Length == 0) return;
            while (loopAt + pass * loop + again[nextAgain].At < until)
            {
                // (the first pass has its own list)
                if (pass - again[nextAgain].Later >= 1) Begin(again[nextAgain].Clip, loopAt + pass * loop + again[nextAgain].At);
                if (++nextAgain == again.Length) { nextAgain = 0; pass++; }
            }
        }

        void Begin(in Clip c, long at)
        {
            foreach (var v in voices)
            {
                if (v.Busy || v.Sound != c.Sound) continue;
                v.Busy = true;
                v.Clip = c;
                v.Start = at;
                v.End = at + c.Length;
                if (v.Bend != null) v.Bend.Seek(c.From); else v.Stream.Seek(c.From);
                return;
            }
        }

        // `edge`: the first frame from here on where a clip begins or has ended. A second one in the same chunk is found by going on from the first.
        void Smooth(float[] to, int done, int n, long edge)
        {
            int c2 = Channels, i = 0;
            if (fix[0] == 0 && fix[1] == 0) i = (int)Math.Min(n, edge - now);
            for (; i < n; i++)
            {
                bool here = now + i == edge && edge > origin;
                for (int c = 0, o = (done + i) * c2; c < c2; c++, o++)
                {
                    if (here)
                    {
                        // (only what is steeper than the music just before)
                        float before = i > 0 ? to[o - c2] : last[c], jump = before - to[o] - fix[c], usual = Math.Max(Step, Steepest(to, o, Math.Min(i, Near), c2));
                        if (i < Near) usual = Math.Max(usual, steep[c]);
                        if (jump > usual || jump < -usual) fix[c] += jump;
                    }
                    to[o] += fix[c];
                    fix[c] *= Fall;
                    if (fix[c] < 1e-6f && fix[c] > -1e-6f) fix[c] = 0;
                }
                if (now + i < edge) continue;
                edge = long.MaxValue;
                foreach (var v in voices)
                {
                    if (v.Start > now + i) edge = Math.Min(edge, v.Start);
                    if (v.End > now + i) edge = Math.Min(edge, v.End);
                }
                if (fix[0] == 0 && fix[1] == 0) i = (int)Math.Min(n, edge - now) - 1;
            }
            for (int c = 0; c < c2; c++)
            {
                last[c] = to[(done + n - 1) * c2 + c];
                steep[c] = Steepest(to, (done + n) * c2 + c, Math.Min(n, Near), c2);
            }
        }

        // The largest jump from one sample to the next in the n samples before this one.
        static float Steepest(float[] of, int at, int n, int channels)
        {
            float most = 0;
            for (int k = 1; k < n; k++)
            {
                float jump = of[at - k * channels] - of[at - (k + 1) * channels];
                most = Math.Max(most, Math.Abs(jump));
            }
            return most;
        }

        void Mix(Voice v, float[] to, int done, int n)
        {
            if (v.Start >= now + n) return;
            int skip = (int)Math.Max(0, v.Start - now), count = (int)(Math.Min(now + n, v.End) - now) - skip;
            if (count > 0)
            {
                if (v.Bend != null) v.Bend.Read(piece, count); else v.Stream.Read(piece, count);
                int o = (done + skip) * Channels, from = v.Stream.Channels;
                if (v.Clip.Curves.Length == 0) Add(piece, 0, from, to, o, count, v.Clip.Gain, 0);
                else
                    // The level is taken every 64 frames from the clip's start on, with a straight line between: the same however it is read, and a sudden change of the level does not click.
                    for (int i = 0, m; i < count; i += m)
                    {
                        long t = now + skip + i - v.Start;
                        int into = (int)(t & 63);
                        m = Math.Min(64 - into, count - i);
                        float a = Level(v.Clip, (double)(t - into) / rate + v.Clip.EnvelopeAt), b = Level(v.Clip, (double)(t - into + 64) / rate + v.Clip.EnvelopeAt), more = (b - a) / 64;
                        Add(piece, i * from, from, to, o + i * Channels, m, a + more * into, more);
                    }
            }
            if (v.End <= now + n) v.Busy = false;
        }

        void Add(float[] p, int i, int from, float[] to, int o, int n, float gain, float more)
        {
            if (from == 2 && Channels == 2) for (; n > 0; n--, i += 2, o += 2, gain += more) { to[o] += p[i] * gain; to[o + 1] += p[i + 1] * gain; }
            else if (Channels == 2) for (; n > 0; n--, i++, o += 2, gain += more) { float s = p[i] * gain; to[o] += s; to[o + 1] += s; }
            else if (from == 1) for (; n > 0; n--, i++, o++, gain += more) to[o] += p[i] * gain;
            else for (; n > 0; n--, i += 2, o++, gain += more) to[o] += 0.5f * (p[i] + p[i + 1]) * gain;
        }

        // ------------------------------------------------ volume curves

        static float Level(in Clip clip, double at)
        {
            float g = clip.Gain;
            foreach (var (kind, points) in clip.Curves)
            {
                int k = 0;
                while (k < points.Length && points[k].time <= at) k++;
                float v;
                if (k == 0) v = points[0].value;
                else if (k == points.Length) v = points[k - 1].value;
                else
                {
                    var (t0, v0, curve) = points[k - 1];
                    var (t1, v1, _) = points[k];
                    v = curve == 9 || t1 <= t0 ? v0 : v0 + (v1 - v0) * Shape(curve, (float)((at - t0) / (t1 - t0)));
                }
                g *= Math.Max(0, kind == 0 ? 1 + v : v);         // (a volume curve says how much is taken away: -0.5 is half)
            }
            return g;
        }

        static float Shape(int curve, float t) => curve switch
        {
            0 => 1 - (1 - t) * (1 - t) * (1 - t),
            1 => (float)Math.Sin(Math.PI / 2 * t),
            2 => 1 - (float)Math.Pow(1 - t, 1.41),
            3 => t < 0.5f ? 0.5f * (float)Math.Sin(Math.PI * t) : 1 - 0.5f * (float)Math.Sin(Math.PI * t),
            5 => 0.5f - 0.5f * (float)Math.Cos(Math.PI * t),
            6 => (float)Math.Pow(t, 1.41),
            7 => 1 - (float)Math.Cos(Math.PI / 2 * t),
            8 => t * t * t,
            _ => t,
        };

        // ------------------------------------------------ another rate

        /// <summary>A sound of a lower (or higher) rate than the score, by a windowed sinc of 32 places.</summary>
        sealed class Bend
        {
            const int Taps = 32, Phases = 256;
            readonly SoundStream stream;
            readonly double step;
            readonly float[] table, input, block;
            readonly int channels;
            double at;                                      // the next output's place in `input`
            int have;

            internal Bend(SoundStream stream, int from, int to, int most)
            {
                this.stream = stream;
                step = (double)from / to;
                channels = stream.Channels;
                double cut = Math.Min(1, 1 / step) * 0.96;
                table = new float[(Phases + 1) * Taps];
                for (int p = 0; p <= Phases; p++)
                {
                    double sum = 0;
                    for (int k = 0; k < Taps; k++)
                    {
                        double x = k - (Taps / 2 - 1) - (double)p / Phases, w = 0.5 + 0.5 * Math.Cos(Math.PI * x / (Taps / 2 + 0.5)), v = x == 0 ? cut : Math.Sin(Math.PI * cut * x) / (Math.PI * x);
                        table[p * Taps + k] = (float)(v * w);
                        sum += v * w;
                    }
                    for (int k = 0; k < Taps; k++) table[p * Taps + k] = (float)(table[p * Taps + k] / sum);
                }
                int room = (int)(most * step) + 2 * Taps + 4;
                input = new float[room * channels]; block = new float[room * channels];
            }

            internal void Seek(long frame)
            {
                stream.Seek(frame);
                Array.Clear(input, 0, (Taps / 2 - 1) * channels);
                have = Taps / 2 - 1;
                at = 0;
            }

            internal void Read(float[] to, int n)
            {
                int need = (int)(at + n * step) + Taps + 1;
                if (need > have)
                {
                    stream.Read(block, need - have);
                    Array.Copy(block, 0, input, have * channels, (need - have) * channels);
                    have = need;
                }
                for (int i = 0; i < n; i++)
                {
                    double p = at + i * step;
                    int first = (int)p;
                    double phase = (p - first) * Phases;
                    int row = (int)phase * Taps;
                    float f = (float)(phase - (int)phase);
                    for (int c = 0; c < channels; c++)
                    {
                        float s = 0;
                        for (int k = 0, q = first * channels + c; k < Taps; k++, q += channels) s += input[q] * (table[row + k] + f * (table[row + Taps + k] - table[row + k]));
                        to[i * channels + c] = s;
                    }
                }
                at += n * step;
                int gone = (int)at;
                at -= gone;
                have -= gone;
                Array.Copy(input, gone * channels, input, 0, have * channels);
            }
        }
    }
}
