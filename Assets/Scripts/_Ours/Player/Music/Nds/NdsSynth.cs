// Music of the Nintendo DS games: the player. Owned code, written from what is publicly known of the DS sound hardware and of the driver nearly all its games
// use: a sequence (SSEQ) of notes and commands for up to 16 tracks plays on 16 channels (waves; 8-13 also square waves, 14-15 also noise).
//
// Kept as the driver does it: its tick (64 x 2728 cycles, 192 a second), tempo, envelopes, volumes in 1/10 dB, pitch in 1/64 semitones, sweep / portamento,
// modulation, ties, who gets a channel and whose note is cut. Cleaner than the DS on purpose: waves are interpolated (the DS repeats samples), a pitch is not
// rounded to the timer's whole steps, volumes glide over a tick instead of stepping, a cut note fades for a millisecond, square waves are band-limited, and
// the channels the games keep free for sound effects are used too.
using System;
using System.Collections.Generic;

namespace PcMusic
{
    /// <summary>One entry of a DS instrument: which wave (or square wave, noise) sounds for these keys, and its envelope.</summary>
    internal struct NdsRegion
    {
        public const int None = 0, Wave = 1, Square = 2, Noise = 3;
        public ushort Program;
        public byte Low, High, Type, Root, Attack, Decay, Sustain, Release, Pan;
        /// <summary>Index of the wave; of a square wave its duty (0..7).</summary>
        public int Source;
    }

    /// <summary>A decoded wave inside <see cref="NdsSong.Samples"/>.</summary>
    internal struct NdsVoiceWave
    {
        /// <summary>Its first sample in Samples (NdsSong.Pad silent ones before it, 2 x Pad after it that go on with the loop).</summary>
        public int First;
        public int Length, LoopStart;
        public bool Loops;
        /// <summary>Hardware timer at its own pitch: 16756991 / rate.</summary>
        public int Timer;
    }

    /// <summary>All one track needs to sound.</summary>
    internal sealed class NdsSong
    {
        public const int Pad = 20;
        public byte[] Sequence;
        public int Volume = 127, Priority = 64, Channels = 0xFFFF;
        public NdsRegion[] Regions;
        public NdsVoiceWave[] Waves;
        /// <summary>null: only the timing can be run.</summary>
        public float[] Samples;
    }

    /// <summary>The sound of a sequenced piece: waves, square waves and noise at any pitch, volumes that glide over a block. What sounds when is decided by the
    /// sequence players built on it.</summary>
    internal abstract class NdsMixer
    {
        public const int Rate = 48000;
        protected const double SoundClock = 33513982.0 / 2;
        protected const int MostBlock = 252;

        // ------------------------------------------------------------------ interpolation: windowed sinc, 512 places between two samples
        const int Phases = 512;
        protected sealed class Kernel { public int Taps; public double UpTo; public float[] Table; }
        static readonly Kernel[] Kernels = { MakeKernel(8, 1.03), MakeKernel(12, 1.5), MakeKernel(16, 2.1), MakeKernel(24, 3.1), MakeKernel(32, 1e9) };
        static readonly Kernel LightKernel = MakeKernel(4, 1e9);
        static Kernel MakeKernel(int taps, double upTo)
        {
            // cut-off as a share of the wave's own Nyquist frequency: lower when the wave is played faster than the output runs
            double cut = taps <= 8 ? 0.92 : Math.Min(0.92, 0.92 * 8.8 / taps), beta = taps == 4 ? 3 : 6;
            var k = new Kernel { Taps = taps, UpTo = upTo, Table = new float[(Phases + 1) * taps] };
            for (int p = 0; p <= Phases; p++)
            {
                double sum = 0, at = p / (double)Phases;
                for (int i = 0; i < taps; i++)
                {
                    double x = i - (taps / 2 - 1) - at, w = x / (taps / 2.0);
                    double v = Math.Abs(w) >= 1 ? 0 : Bessel(beta * Math.Sqrt(1 - w * w)) * (Math.Abs(x) < 1e-9 ? cut : Math.Sin(Math.PI * cut * x) / (Math.PI * x));
                    k.Table[p * taps + i] = (float)v;
                    sum += v;
                }
                for (int i = 0; i < taps; i++) k.Table[p * taps + i] = (float)(k.Table[p * taps + i] / sum);
            }
            return k;
        }

        static double Bessel(double x)
        {
            double s = 1, t = 1;
            for (int i = 1; i < 30; i++) { t *= x / (2 * i) * (x / (2 * i)); s += t; }
            return s;
        }

        // ------------------------------------------------------------------ state
        protected class Sound
        {
            public bool Active, Fresh;
            /// <summary>NdsRegion.Wave, Square or Noise.</summary>
            public int Type;
            public float Left, Right, LeftTo, RightTo, LastLeft, LastRight;
            public double Timer;
            public long Pos, Step;
            public int First, End, LoopLength;
            public bool Loops;
            public Kernel Kernel;
            public double Phase, Duty;
            public int Noise;
            public double NoiseLeft;
        }

        protected readonly Sound[] sounds;
        readonly float[] samples, block = new float[MostBlock * 2];
        readonly bool light;
        protected long frames;
        protected bool done;
        int blockAt, blockLength;
        float tailLeft, tailRight;

        /// <summary>Tracks (bits) that are not heard; for tests.</summary>
        public int Muted = 0;
        /// <summary>Counts for tests and the import: notes begun, notes cut short by another, notes that found no channel, notes without an instrument.</summary>
        public int Notes, Cut, Refused, Missing;
        /// <summary>Programs asked for (when set).</summary>
        public HashSet<int> Programs;
        /// <summary>When set, each state of the sequence is noted until one comes back: then the music repeats from LoopStart to LoopEnd (frames).</summary>
        public Dictionary<ulong, long> States;
        public long LoopStart = -1, LoopEnd = -1;
        /// <summary>With States: when the last of the tracks had come round for the first time by itself (they may have loops of different lengths), or -1.</summary>
        public long EachRound = -1;
        ulong around;
        /// <summary>For tests: (sequence step, track, key, velocity, length).</summary>
        public Action<long, int, int, int, int> NoteHeard = null;
        public long Steps;
        public bool Done => done;
        public long Frames => frames;

        /// <param name="light">For slow machines and measuring: 4 samples a point instead of 8 and more (a little duller, a little less clean at high notes).</param>
        protected NdsMixer(float[] samples, int voices, bool light) { this.samples = samples; this.light = light; sounds = new Sound[voices]; }

        public abstract void Restart();
        /// <summary>For tests: notes that sound though nothing will end them.</summary>
        public abstract int Lost();
        /// <summary>Goes on by one block: sets what sounds, and how, until its end. Gives its length in frames (1..MostBlock).</summary>
        protected abstract int Tick();

        protected void Clear()
        {
            foreach (var v in sounds) { v.Active = false; v.LastLeft = v.LastRight = 0; }
            frames = Steps = 0; blockAt = blockLength = 0; tailLeft = tailRight = 0;
            done = false;
            Notes = Cut = Refused = Missing = 0;
        }

        protected const ulong Nothing = 14695981039346656037;
        protected static ulong Mix(ulong h, int v) { h = unchecked((h ^ (uint)v) * 1099511628211); return h ^ h >> 29; }

        /// <summary>Takes note of where the tracks are (0: ended); the same places again mean that the music, or a track of it, has come round.</summary>
        protected void Remember(ulong[] tracks, ulong all)
        {
            for (int i = 0; i < tracks.Length; i++)
            {
                ulong h = tracks[i];
                all = Mix(Mix(all, (int)h), (int)(h >> 32));
                if ((around >> i & 1) == 0 && (h == 0 || !States.TryAdd(h, frames))) around |= 1ul << i;
            }
            if (EachRound < 0 && around == (tracks.Length == 64 ? ulong.MaxValue : (1ul << tracks.Length) - 1)) EachRound = frames;
            if (States.TryGetValue(all, out long at)) { LoopStart = at; LoopEnd = frames; }
            else States[all] = frames;
        }

        /// <summary>Ends a sound at once; what it last gave dies away over a millisecond instead of clicking.</summary>
        protected virtual void Stop(Sound v)
        {
            tailLeft += v.LastLeft; tailRight += v.LastRight;
            v.LastLeft = v.LastRight = 0;
            v.Active = false;
        }

        /// <summary>How many samples of its wave a sound takes per frame.</summary>
        protected void Pace(Sound v, double step)
        {
            v.Step = Math.Max(1, (long)(step * 4294967296.0));      // (a bend in a damaged piece can go down to nothing)
            int k = 0;
            if (light) v.Kernel = LightKernel;
            else { while (step > Kernels[k].UpTo) k++; v.Kernel = Kernels[k]; }
        }

        // ------------------------------------------------------------------ sound
        /// <summary>Fills the buffer (stereo); fewer frames only when the music has ended.</summary>
        public int Read(float[] buffer, int count)
        {
            int made = 0;
            while (made < count)
            {
                if (blockAt == blockLength)
                {
                    if (done) break;
                    Advance(true);
                }
                int n = Math.Min(count - made, blockLength - blockAt);
                Array.Copy(block, blockAt * 2, buffer, made * 2, n * 2);
                blockAt += n; made += n;
            }
            return made;
        }

        /// <summary>A tick without sound (timing only).</summary>
        public void Skip() => Advance(false);

        void Advance(bool sound)
        {
            int n = Tick();
            frames += n; blockAt = 0; blockLength = n;
            if (sound) Array.Clear(block, 0, n * 2);
            for (int i = 0; i < sounds.Length; i++)
            {
                var v = sounds[i];
                if (!v.Active) continue;
                if (v.Type == NdsRegion.Wave) MixWave(v, n, sound);
                else if (!sound) continue;
                else if (v.Type == NdsRegion.Square) MixSquare(v, n);
                else MixNoise(v, n);
                v.Left = v.LeftTo; v.Right = v.RightTo;
            }
            if (sound && (tailLeft != 0 || tailRight != 0)) MixTail(n);
        }

        void MixTail(int n)
        {
            float l = tailLeft, r = tailRight;
            var o = block;
            for (int i = 0; i < n; i++) { l *= 0.97f; r *= 0.97f; o[2 * i] += l; o[2 * i + 1] += r; }
            if (Math.Abs(l) < 1e-6f && Math.Abs(r) < 1e-6f) l = r = 0;
            tailLeft = l; tailRight = r;
        }

        void MixWave(Sound v, int n, bool sound)
        {
            float dl = (v.LeftTo - v.Left) / n, dr = (v.RightTo - v.Right) / n;
            int at = 0;
            // in a loop the turn is made Pad samples late, so that the samples around a place always belong to the loop
            long wrap = (long)(v.Loops ? v.End + NdsSong.Pad : v.End) << 32, back = (long)v.LoopLength << 32;
            while (at < n)
            {
                long left = wrap - v.Pos;
                int m = left <= 0 ? 0 : (int)Math.Min(n - at, (left + v.Step - 1) / v.Step);
                if (m > 0)
                {
                    if (sound) MixPiece(v, at, m, dl, dr);
                    v.Pos += m * v.Step;
                    at += m;
                }
                if (v.Pos < wrap) continue;
                if (!v.Loops || back <= 0) { Stop(v); return; }
                v.Pos -= back * ((v.Pos - wrap) / back + 1);
            }
        }

        void MixPiece(Sound v, int at, int m, float dl, float dr)
        {
            float[] s = samples, k = v.Kernel.Table, o = block;
            int taps = v.Kernel.Taps, first = v.First - (taps / 2 - 1);
            long pos = v.Pos, step = v.Step;
            float l = v.Left + dl * at, r = v.Right + dr * at, x = 0;
            int e = at * 2, stop = e + m * 2;
            if (taps == 8)
                for (; e < stop; e += 2, pos += step)
                {
                    int i = first + (int)(pos >> 32), c = (int)((uint)pos >> 23) << 3;
                    x = s[i] * k[c] + s[i + 1] * k[c + 1] + s[i + 2] * k[c + 2] + s[i + 3] * k[c + 3]
                        + s[i + 4] * k[c + 4] + s[i + 5] * k[c + 5] + s[i + 6] * k[c + 6] + s[i + 7] * k[c + 7];
                    o[e] += x * l; o[e + 1] += x * r;
                    l += dl; r += dr;
                }
            else if (taps == 4)
                for (; e < stop; e += 2, pos += step)
                {
                    int i = first + (int)(pos >> 32), c = (int)((uint)pos >> 23) << 2;
                    x = s[i] * k[c] + s[i + 1] * k[c + 1] + s[i + 2] * k[c + 2] + s[i + 3] * k[c + 3];
                    o[e] += x * l; o[e + 1] += x * r;
                    l += dl; r += dr;
                }
            else
                for (; e < stop; e += 2, pos += step)
                {
                    int i = first + (int)(pos >> 32), c = (int)((uint)pos >> 23) * taps;
                    x = 0;
                    for (int j = 0; j < taps; j += 4) x += s[i + j] * k[c + j] + s[i + j + 1] * k[c + j + 1] + s[i + j + 2] * k[c + j + 2] + s[i + j + 3] * k[c + j + 3];
                    o[e] += x * l; o[e + 1] += x * r;
                    l += dl; r += dr;
                }
            v.LastLeft = x * l; v.LastRight = x * r;
        }

        /// <summary>A square wave without its constant part, the edges rounded over a sample to either side so that high notes do not ring wrong.</summary>
        void MixSquare(Sound v, int n)
        {
            double phase = v.Phase, duty = v.Duty, step = SoundClock / (v.Timer * Rate * 8);
            if (duty == 0) { v.LastLeft = v.LastRight = 0; return; }
            if (step > 0.45) { v.LastLeft = v.LastRight = 0; return; }
            float dl = (v.LeftTo - v.Left) / n, dr = (v.RightTo - v.Right) / n, l = v.Left, r = v.Right, x = 0;
            float high = (float)(2 - 2 * duty), low = (float)(-2 * duty);
            double inverse = 1 / step;
            var o = block;
            for (int i = 0; i < n; i++)
            {
                x = phase < duty ? high : low;
                double a = phase * inverse, b = (1 - phase) * inverse;
                if (a < 1) x -= (float)((1 - a) * (1 - a));
                else if (b < 1) x += (float)((1 - b) * (1 - b));
                double d = phase - duty;
                if (d < 0) d += 1;
                a = d * inverse; b = (1 - d) * inverse;
                if (a < 1) x += (float)((1 - a) * (1 - a));
                else if (b < 1) x -= (float)((1 - b) * (1 - b));
                o[2 * i] += x * l; o[2 * i + 1] += x * r;
                l += dl; r += dr;
                phase += step;
                if (phase >= 1) phase -= 1;
            }
            v.Phase = phase;
            v.LastLeft = x * l; v.LastRight = x * r;
        }

        /// <summary>The noise channel: a 15 bit shift register; each output sample is the mean of the bits in its time.</summary>
        void MixNoise(Sound v, int n)
        {
            double step = SoundClock / (v.Timer * Rate), left = v.NoiseLeft;
            float dl = (v.LeftTo - v.Left) / n, dr = (v.RightTo - v.Right) / n, l = v.Left, r = v.Right, x = 0;
            float scale = (float)(1 / step);
            int bits = v.Noise;
            var o = block;
            for (int i = 0; i < n; i++)
            {
                double need = step, sum = 0;
                while (need > left)
                {
                    sum += (bits & 1) != 0 ? -left : left;
                    need -= left; left = 1;
                    bits = (bits & 1) != 0 ? bits >> 1 ^ 0x6000 : bits >> 1;
                }
                sum += (bits & 1) != 0 ? -need : need;
                left -= need;
                x = (float)sum * scale;
                o[2 * i] += x * l; o[2 * i + 1] += x * r;
                l += dl; r += dr;
            }
            v.Noise = bits; v.NoiseLeft = left;
            v.LastLeft = x * l; v.LastRight = x * r;
        }
    }

    internal sealed class NdsSynth : NdsMixer
    {
        const double FramesPerTick = Rate * (64.0 * 2728) / 33513982.0;
        const int Silence = -723, MostCommands = 20000;
        const double NoTimer = 8006;   // square waves and noise: middle C with 8 steps a cycle

        // ------------------------------------------------------------------ tables (computed)
        /// <summary>0..127 -> 1/10 dB, squared (volume, expression, velocity, sustain).</summary>
        static readonly int[] Level = MakeLevels();
        /// <summary>-723..0 in 1/10 dB -> factor.</summary>
        static readonly float[] Factor = MakeFactors();
        /// <summary>The fastest attacks (127..109) as shares of 1/256 left after each tick; slower ones are 255 - attack.</summary>
        static readonly byte[] FastAttack = { 0, 1, 5, 14, 26, 38, 51, 63, 73, 84, 92, 100, 109, 117, 123, 127, 132, 137, 143 };
        static readonly int[] Sine = MakeSine();
        /// <summary>Which channel is asked first.</summary>
        static readonly byte[] Order = { 4, 5, 6, 7, 2, 0, 3, 1, 8, 9, 10, 11, 14, 12, 15, 13 };

        static int[] MakeLevels()
        {
            var t = new int[128];
            t[0] = -32768;
            for (int i = 1; i < 128; i++) t[i] = Math.Max(Silence + 1, (int)Math.Round(400 * Math.Log10(i / 127.0)));
            return t;
        }

        static float[] MakeFactors()
        {
            var t = new float[-Silence + 1];
            for (int i = 1; i < t.Length; i++) t[i] = (float)Math.Pow(10, (i + Silence) / 200.0);
            return t;
        }

        static int[] MakeSine()
        {
            var t = new int[128];
            for (int i = 0; i < 128; i++) t[i] = (int)Math.Round(127 * Math.Sin(i * Math.PI / 64));
            return t;
        }

        static int AttackRate(int a) => a < 109 ? 255 - a : FastAttack[127 - a];
        static int FallRate(int r) => r == 127 ? 0xFFFF : r == 126 ? 0x3C00 : r < 50 ? r * 2 + 1 : 0x1E00 / (126 - r);

        // ------------------------------------------------------------------ state
        struct Mod { public int Target, Speed, Depth, Range, Delay; }

        sealed class Track
        {
            public bool Open;
            public int At, Wait, Program, Priority, Volume, Expression, Pan, Bend, BendRange, PortaKey, PortaTime, Sweep, Transpose;
            public int Attack, Decay, Sustain, Release, Channels, Depth;
            public bool Tie, NoteWait, Porta, Condition, WaitForEnd;
            public Mod Mod;
            public Voice Newest;
            public readonly int[] Back = new int[3];
            public readonly int[] Count = new int[3];

            public void Reset()
            {
                At = Wait = Program = Pan = Bend = PortaTime = Sweep = Transpose = Depth = 0;
                Priority = 64; Volume = Expression = 127; BendRange = 2; PortaKey = 60;
                Attack = Decay = Sustain = Release = 0xFF; Channels = 0xFFFF;
                Tie = Porta = WaitForEnd = false; NoteWait = Condition = true;
                Mod = new Mod { Speed = 16, Range = 1 };
                Newest = null;
                Array.Clear(Back, 0, 3); Array.Clear(Count, 0, 3);
            }
        }

        const int Rising = 0, Falling = 1, Holding = 2, Releasing = 3;

        sealed class Voice : Sound
        {
            public int Channel;
            public bool AutoSweep;
            public Track Owner;
            public Voice Next;
            // note
            public int Key, Root, Velocity, Length, Priority, InitPan;
            // envelope
            public int State, Envelope, Attack, Decay, Sustain, Release;
            // sweep, modulation
            public int SweepPitch, SweepLength, SweepAt, ModDelay, ModAt;
            public Mod Mod;
            // from the track
            public int TrackLevel, TrackPitch, TrackPan;
            /// <summary>1/10 dB, for the choice of a channel.</summary>
            public int Loudness;
            public double BaseTimer;
        }

        readonly NdsSong song;
        readonly byte[] seq;
        readonly Track[] tracks = new Track[16];
        readonly Voice[] voices = new Voice[16];
        readonly int[] vars = new int[32];
        readonly ulong[] places = new ulong[16];
        int allocated, tempo, tempoAt, playerLevel, seqEnd;
        uint random;
        long ticks, silentTicks;
        bool ended;

        public bool Ended => ended;
        public int Tempo => tempo;

        /// <param name="light">For slow machines and measuring: 4 samples a point instead of 8 and more (a little duller, a little less clean at high notes).</param>
        public NdsSynth(NdsSong song, bool light) : base(song.Samples, 16, light)
        {
            this.song = song;
            seq = song.Sequence;
            for (int i = 0; i < 16; i++) { tracks[i] = new Track(); sounds[i] = voices[i] = new Voice { Channel = i }; }
            Restart();
        }

        public override void Restart()
        {
            Clear();
            for (int i = 0; i < 16; i++)
            {
                tracks[i].Reset(); tracks[i].Open = false;
                var v = voices[i];
                v.Owner = null; v.Next = null; v.Priority = 0; v.Loudness = Silence;
            }
            for (int i = 0; i < 32; i++) vars[i] = -1;
            seqEnd = seq.Length;
            tempo = 120; tempoAt = 240; playerLevel = 0; random = 0x12345678;
            ticks = silentTicks = 0;
            ended = false;
            allocated = 1;
            var t = tracks[0];
            t.Open = true;
            if (seq.Length >= 3 && seq[0] == 0xFE) { allocated |= seq[1] | seq[2] << 8; t.At = 3; }
        }

        // ------------------------------------------------------------------ sequence
        int Random()
        {
            random = unchecked(random * 1664525 + 1013904223);
            return (int)(random >> 16);
        }

        int Byte(Track t)
        {
            if ((uint)t.At < (uint)seqEnd) return seq[t.At++];
            t.At = seqEnd + 1;   // behind the end: the track stops
            return 0;
        }

        int Short(Track t) { int a = Byte(t); return (short)(a | Byte(t) << 8); }
        int Address(Track t) { int a = Byte(t); a |= Byte(t) << 8; return a | Byte(t) << 16; }

        int Long(Track t)
        {
            int v = 0;
            for (int i = 0; i < 4; i++) { int b = Byte(t); v = v << 7 | b & 0x7F; if (b < 0x80) break; }
            return v;
        }

        const int AsByte = 0, AsShort = 1, AsLong = 2, AsRandom = 3, AsVariable = 4;

        int Value(Track t, int how)
        {
            switch (how)
            {
                case AsByte: return Byte(t);
                case AsShort: return Short(t);
                case AsLong: return Long(t);
                case AsRandom: { int lo = Short(t), hi = Short(t); return lo + (int)((long)Random() * (hi - lo + 1) >> 16); }
                default: { int n = Byte(t); return n < 32 ? vars[n] : 0; }
            }
        }

        /// <summary>One step (48 to a quarter note) of a track; false when it has ended.</summary>
        bool StepTrack(int number, Track t)
        {
            for (var v = t.Newest; v != null; v = v.Next)
            {
                if (v.Length > 0) v.Length--;
                if (!v.AutoSweep && v.SweepAt < v.SweepLength) v.SweepAt++;
            }
            if (t.WaitForEnd)
            {
                if (t.Newest != null) return true;
                t.WaitForEnd = false;
            }
            if (t.Wait > 0 && --t.Wait > 0) return true;
            int budget = MostCommands;
            while (t.Wait == 0 && !t.WaitForEnd)
            {
                if (--budget < 0 || t.At >= seqEnd) return false;
                bool run = true;
                int how = -1, c = Byte(t);
                if (c == 0xA2) { run = t.Condition; c = Byte(t); }
                if (c == 0xA0) { how = AsRandom; c = Byte(t); }
                else if (c == 0xA1) { how = AsVariable; c = Byte(t); }
                if (c < 0x80)
                {
                    int velocity = Byte(t) & 0x7F, length = Value(t, how < 0 ? AsLong : how), key = Clamp(c + t.Transpose, 0, 127);
                    if (!run) continue;
                    if ((Muted >> number & 1) == 0) Play(number, t, key, velocity, length > 0 ? length : -1);
                    t.PortaKey = key;
                    if (t.NoteWait) { t.Wait = Math.Max(0, length); if (length <= 0) t.WaitForEnd = true; }
                    continue;
                }
                switch (c & 0xF0)
                {
                    case 0x80:
                    {
                        int v = Value(t, how < 0 ? AsLong : how);
                        if (!run) break;
                        if (c == 0x80) t.Wait = Math.Max(0, v);
                        else if (c == 0x81 && v < 0x10000) t.Program = v;
                        break;
                    }
                    case 0x90:
                        if (c == 0x93)
                        {
                            int n = Byte(t) & 15, to = Address(t);
                            if (run && n != number && (allocated >> n & 1) != 0) { Close(tracks[n]); tracks[n].Reset(); tracks[n].At = to; tracks[n].Open = true; }
                        }
                        else if (c == 0x94) { int to = Address(t); if (run) t.At = to; }
                        else if (c == 0x95)
                        {
                            int to = Address(t);
                            if (run && t.Depth < 3) { t.Back[t.Depth++] = t.At; t.At = to; }
                        }
                        break;
                    case 0xB0:
                    {
                        int n = Byte(t), v = (short)Value(t, how < 0 ? AsShort : how);
                        if (run && n < 32) Variable(t, c, n, v);
                        break;
                    }
                    case 0xC0:
                    case 0xD0:
                    {
                        int v = Value(t, how < 0 ? AsByte : how);
                        if (run) Set(t, c, v & 0xFF);
                        break;
                    }
                    case 0xE0:
                    {
                        int v = Value(t, how < 0 ? AsShort : how);
                        if (!run) break;
                        if (c == 0xE0) t.Mod.Delay = v & 0xFFFF;
                        else if (c == 0xE1) tempo = Clamp(v, 0, 1023);
                        else if (c == 0xE3) t.Sweep = v;
                        break;
                    }
                    case 0xF0:
                        if (c == 0xFC)
                        {
                            if (!run || t.Depth == 0) break;
                            int n = t.Count[t.Depth - 1];
                            if (n != 0 && --n == 0) { t.Depth--; break; }
                            t.Count[t.Depth - 1] = n;
                            t.At = t.Back[t.Depth - 1];
                        }
                        else if (c == 0xFD) { if (run && t.Depth > 0) t.At = t.Back[--t.Depth]; }
                        else if (c == 0xFE) Short(t);
                        else if (c == 0xFF && run) return false;
                        break;
                }
            }
            return true;
        }

        void Set(Track t, int c, int v)
        {
            int signed = (sbyte)v;
            switch (c)
            {
                case 0xC0: t.Pan = v - 64; break;
                case 0xC1: t.Volume = v & 127; break;
                case 0xC2: playerLevel = Level[v & 127]; break;
                case 0xC3: t.Transpose = signed; break;
                case 0xC4: t.Bend = signed; break;
                case 0xC5: t.BendRange = v; break;
                case 0xC6: t.Priority = v; break;
                case 0xC7: t.NoteWait = v != 0; break;
                case 0xC8: t.Tie = v != 0; ReleaseAll(t); break;
                case 0xC9: t.PortaKey = v + t.Transpose; t.Porta = true; break;
                case 0xCA: t.Mod.Depth = v; break;
                case 0xCB: t.Mod.Speed = v; break;
                case 0xCC: t.Mod.Target = v; break;
                case 0xCD: t.Mod.Range = v; break;
                case 0xCE: t.Porta = v != 0; break;
                case 0xCF: t.PortaTime = v; break;
                case 0xD0: t.Attack = v; break;
                case 0xD1: t.Decay = v; break;
                case 0xD2: t.Sustain = v; break;
                case 0xD3: t.Release = v; break;
                case 0xD4: if (t.Depth < 3) { t.Back[t.Depth] = t.At; t.Count[t.Depth++] = v; } break;
                case 0xD5: t.Expression = v & 127; break;
            }
        }

        void Variable(Track t, int c, int n, int v)
        {
            int a = vars[n];
            switch (c)
            {
                case 0xB0: a = v; break;
                case 0xB1: a += v; break;
                case 0xB2: a -= v; break;
                case 0xB3: a *= v; break;
                case 0xB4: if (v != 0) a /= v; break;
                case 0xB5: a = v >= 0 ? a << Math.Min(v, 31) : a >> Math.Min(-v, 31); break;
                case 0xB6: a = v < 0 ? -(int)((long)Random() * (-v + 1) >> 16) : (int)((long)Random() * (v + 1) >> 16); break;
                case 0xB8: t.Condition = a == v; return;
                case 0xB9: t.Condition = a >= v; return;
                case 0xBA: t.Condition = a > v; return;
                case 0xBB: t.Condition = a <= v; return;
                case 0xBC: t.Condition = a < v; return;
                case 0xBD: t.Condition = a != v; return;
                default: return;
            }
            vars[n] = (short)a;
        }

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        // ------------------------------------------------------------------ notes
        void Play(int number, Track t, int key, int velocity, int length)
        {
            Notes++;
            NoteHeard?.Invoke(Steps, number, key, velocity, length);
            Voice v = t.Tie ? t.Newest : null;
            if (v != null) { v.Key = key; v.Velocity = Level[velocity]; }
            else
            {
                Programs?.Add(t.Program);
                int r = Find(t.Program, key);
                if (r < 0) { Missing++; return; }
                ref var g = ref song.Regions[r];
                int may = g.Type == NdsRegion.Square ? 0x3F00 : g.Type == NdsRegion.Noise ? 0xC000 : 0xFFFF;
                int priority = Math.Min(255, song.Priority + t.Priority);
                // the games keep some channels free for sound effects; here the music may have them all (its notes ring out longer), but no kind of channel it never had
                v = (may & song.Channels) == 0 ? null : Take(may, priority);
                if (v == null) { Refused++; return; }
                v.Priority = priority;
                Begin(v, ref g, key, velocity, t.Tie ? -1 : length);
                v.Owner = t; v.Next = t.Newest; t.Newest = v;
            }
            if (t.Attack != 0xFF) v.Attack = AttackRate(t.Attack & 127);
            if (t.Decay != 0xFF) v.Decay = FallRate(t.Decay & 127);
            if (t.Sustain != 0xFF) v.Sustain = t.Sustain & 127;
            if (t.Release != 0xFF) v.Release = FallRate(t.Release & 127);
            v.SweepPitch = t.Sweep;
            if (t.Porta) v.SweepPitch += (t.PortaKey - key) * 64;
            if (t.PortaTime == 0) { v.SweepLength = length; v.AutoSweep = false; }
            else v.SweepLength = (int)((long)t.PortaTime * t.PortaTime * Math.Abs(v.SweepPitch) >> 11);
            v.SweepAt = 0;
        }

        int Find(int program, int key)
        {
            var all = song.Regions;
            for (int i = 0; i < all.Length; i++)
                if (all[i].Program == program && key >= all[i].Low && key <= all[i].High) return all[i].Type == NdsRegion.None ? -1 : i;
            return -1;
        }

        /// <summary>A channel for a note: a free one, else the least important, of those the quietest; none when all are more important.</summary>
        Voice Take(int may, int priority)
        {
            Voice best = null;
            for (int i = 0; i < 16; i++)
            {
                var v = voices[Order[i]];
                if ((may >> v.Channel & 1) == 0) continue;
                if (best == null || v.Priority < best.Priority || v.Priority == best.Priority && v.Loudness < best.Loudness) best = v;
            }
            if (best == null || priority < best.Priority) return null;
            if (best.Active) { if (best.Loudness > -480) Cut++; Stop(best); }
            return best;
        }

        void Begin(Voice v, ref NdsRegion g, int key, int velocity, int length)
        {
            v.Active = v.Fresh = v.AutoSweep = true;
            v.Type = g.Type; v.Key = key; v.Root = g.Root; v.Velocity = Level[velocity]; v.Length = length; v.InitPan = g.Pan - 64;
            int release = g.Release;
            if (release == 0xFF) { v.Length = -1; release = 0; }
            v.State = Rising; v.Envelope = Silence << 7;
            v.Attack = AttackRate(g.Attack & 127); v.Decay = FallRate(g.Decay & 127); v.Sustain = g.Sustain & 127; v.Release = FallRate(release & 127);
            v.SweepPitch = v.SweepLength = v.SweepAt = v.ModDelay = v.ModAt = 0;
            v.Mod = new Mod { Speed = 16, Range = 1 };
            v.TrackLevel = v.TrackPitch = v.TrackPan = 0;
            v.LastLeft = v.LastRight = v.Left = v.Right = v.LeftTo = v.RightTo = 0;
            v.Pos = 0; v.Phase = 0; v.Noise = 0x7FFF; v.NoiseLeft = 0;
            v.BaseTimer = NoTimer;
            if (g.Type == NdsRegion.Wave)
            {
                ref var w = ref song.Waves[g.Source];
                v.BaseTimer = w.Timer; v.First = w.First; v.End = w.Length; v.Loops = w.Loops; v.LoopLength = w.Length - w.LoopStart;
            }
            else if (g.Type == NdsRegion.Square) v.Duty = ((g.Source & 7) + 1) / 8.0 % 1.0;
        }

        protected override void Stop(Sound s)
        {
            base.Stop(s);
            var v = (Voice)s;
            v.Priority = 0; v.Loudness = Silence;
            Leave(v);
        }

        static void Leave(Voice v)
        {
            var t = v.Owner;
            if (t == null) return;
            if (t.Newest == v) t.Newest = v.Next;
            else for (var o = t.Newest; o != null; o = o.Next) if (o.Next == v) { o.Next = v.Next; break; }
            v.Owner = null; v.Next = null;
        }

        void ReleaseAll(Track t)
        {
            Update(t, false);
            while (t.Newest != null) { t.Newest.Priority = 1; t.Newest.State = Releasing; Leave(t.Newest); }
        }

        void Close(Track t) { if (t.Open) ReleaseAll(t); t.Open = false; }

        /// <summary>Hands a track's volume, pitch, pan and modulation to its notes, and lets go of those whose time is over.</summary>
        void Update(Track t, bool release)
        {
            if (t.Newest == null) return;
            int level = Math.Max(-32768, Level[t.Volume] + Level[t.Expression] + playerLevel + Level[song.Volume & 127]);
            int pitch = t.Bend * (t.BendRange << 6) >> 7;
            for (var v = t.Newest; v != null; v = v.Next)
            {
                if (v.State == Releasing) continue;
                v.TrackLevel = level; v.TrackPitch = pitch; v.TrackPan = t.Pan; v.Mod = t.Mod;
                if (release && v.Length == 0) { v.Priority = 1; v.State = Releasing; }
            }
        }

        // ------------------------------------------------------------------ a tick
        protected override int Tick()
        {
            ticks++;
            if (!ended)
            {
                while (tempoAt >= 240 && !ended)
                {
                    tempoAt -= 240;
                    bool any = false;
                    for (int i = 0; i < 16; i++)
                    {
                        var t = tracks[i];
                        if (!t.Open) continue;
                        if (StepTrack(i, t)) any = true; else Close(t);
                    }
                    Steps++;
                    ended = !any;
                    if (States != null) Note();
                }
                tempoAt += tempo;
                for (int i = 0; i < 16; i++) if (tracks[i].Open) Update(tracks[i], true);
            }
            bool sounding = false;
            for (int i = 0; i < 16; i++) if (voices[i].Active) { UpdateVoice(voices[i]); sounding |= voices[i].Active; }
            Random();
            if (ended)
            {
                // a note may take minutes to die away: after six seconds it is let go
                if (++silentTicks > 192 * 6) for (int i = 0; i < 16; i++) voices[i].Release = Math.Max(voices[i].Release, 400);
                done = !sounding;
            }
            return (int)((long)(ticks * FramesPerTick) - frames);
        }

        /// <summary>Remembers where the tracks are.</summary>
        void Note()
        {
            if (LoopEnd >= 0 || ended) return;
            for (int i = 0; i < 16; i++)
            {
                var t = tracks[i];
                ulong h = Mix(Nothing, i);
                h = Mix(Mix(Mix(h, t.At), t.Wait), t.Depth | (t.WaitForEnd ? 16 : 0) | (t.Condition ? 32 : 0));
                for (int k = 0; k < t.Depth; k++) h = Mix(Mix(h, t.Back[k]), t.Count[k]);
                places[i] = t.Open ? h : 0;
            }
            ulong all = Nothing;
            for (int i = 0; i < 32; i++) all = Mix(all, vars[i]);
            Remember(places, all);
        }

        void UpdateVoice(Voice v)
        {
            int level = v.Velocity + v.TrackLevel, pitch = (v.Key - v.Root) * 64 + v.TrackPitch, pan = v.InitPan + v.TrackPan;
            // envelope
            switch (v.State)
            {
                case Rising: v.Envelope = -(-v.Envelope * v.Attack >> 8); if (v.Envelope == 0) v.State = Falling; break;
                case Falling:
                {
                    int to = Math.Max(Level[v.Sustain], Silence) << 7;
                    v.Envelope -= v.Decay;
                    if (v.Envelope <= to) { v.Envelope = to; v.State = Holding; }
                    break;
                }
                case Releasing: v.Envelope -= v.Release; break;
            }
            level += v.Envelope >> 7;
            // sweep
            if (v.SweepPitch != 0 && v.SweepAt < v.SweepLength)
            {
                pitch += (int)((long)v.SweepPitch * (v.SweepLength - v.SweepAt) / v.SweepLength);
                if (v.AutoSweep) v.SweepAt++;
            }
            // modulation
            if (v.Mod.Depth != 0 && v.ModDelay >= v.Mod.Delay)
            {
                long m = (long)Sine[v.ModAt >> 8 & 127] * v.Mod.Depth * v.Mod.Range;
                if (v.Mod.Target == 0) pitch += (int)(m * 64 >> 14);
                else if (v.Mod.Target == 1) level += (int)(m * 60 >> 14);
                else if (v.Mod.Target == 2) pan += (int)(m * 64 >> 14);
            }
            if (v.ModDelay < v.Mod.Delay) v.ModDelay++; else v.ModAt = v.ModAt + (v.Mod.Speed << 6) & 0x7FFF;
            if (v.State == Releasing && level <= Silence) { Stop(v); return; }

            level = Clamp(level, Silence, 0);
            pan = Clamp(pan + 64, 0, 127);
            v.Loudness = level;
            float f = Factor[level - Silence], right = (pan == 127 ? 128 : pan) / 128f;
            v.LeftTo = f * (1 - right); v.RightTo = f * right;
            if (v.Fresh) { v.Left = v.LeftTo; v.Right = v.RightTo; v.Fresh = false; }
            double timer = v.BaseTimer * Math.Pow(2, pitch / -768.0);
            v.Timer = timer < 16 ? 16 : timer > 65535 ? 65535 : timer;
            if (v.Type != NdsRegion.Wave) return;
            Pace(v, SoundClock / (v.Timer * Rate));
        }

        public override int Lost()
        {
            int n = 0;
            foreach (var v in voices) if (v.Active && v.State != Releasing && (v.Owner == null || !v.Owner.Open || v.Length == 0)) n++;
            return n;
        }

    }
}
