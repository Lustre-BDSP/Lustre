// Music of Pokémon Mystery Dungeon: Explorers of Sky: the player. Owned code, from public descriptions of its sound driver ("DSE") and from what the game's own files
// show (which commands there are and how long each is, what tempo, tuning, bends and groups mean).
//
// A sequence of up to 64 tracks: notes with their length, pauses, instrument, volume, expression, place, bend. An instrument gives each key a wave, a volume and an
// envelope: rise, hold, fall to a level, fade from it, release, each a time from the driver's table; the volume runs evenly in between.
//
// Not played, because nothing public says how they sound: the slow waves (LFO) some instruments have and the command that seems to turn them up (BE), and the hold
// command (BF) of a single piece.
using System;
using System.Collections.Generic;

namespace PcMusic
{
    internal sealed class DseSynth : NdsMixer
    {
        public const int StepsPerBeat = 48;
        /// <summary>The DS has 16 channels; with some more no note is cut while it is held, and hardly any while it dies away.</summary>
        const int Voices = 24;
        const int Block = 240, MostCommands = 20000;

        /// <summary>Pauses 80..8F, in steps.</summary>
        static readonly byte[] Pauses = { 96, 72, 64, 48, 36, 32, 24, 18, 16, 12, 9, 8, 6, 4, 3, 2 };

        /// <summary>Bytes behind each command from 90 on; - for those the game never has.</summary>
        const string Lengths = "01123---00--10--" + "11--1---211-1---" + "--1-21--------11" + "0---------------" + "111-3-22---15---" + "1-31----1-3-----" + "------1---------";

        /// <summary>Whether all commands are known; else a piece is better left out than played wrong.</summary>
        public static bool Known(DseSong song)
        {
            var q = song.Commands;
            for (int i = 0; i + 1 < song.Tracks.Length; i++)
                for (int at = song.Tracks[i], end = song.Tracks[i + 1]; at < end; )
                {
                    int c = q[at++];
                    if (c < 0x80) { if (at < end) at += 1 + (q[at] >> 6); continue; }
                    if (c < 0x90) continue;
                    if (c == 0x98) break;   // what lies behind the end is never reached
                    int n = Lengths[c - 0x90] - '0';
                    if (n < 0) return false;
                    at += n;
                }
            return true;
        }

        sealed class Track
        {
            public bool Open;
            public int At, Begin, End, Loop, Wait, Pause, Length, Octave, Program, Volume, Expression, Pan, Bend, Range;
            public void Reset()
            {
                At = Begin; Open = Begin < End;
                Loop = Program = Range = -1; Wait = Pause = Length = Bend = 0;
                Octave = 4; Volume = Expression = 127; Pan = 64;
            }
        }

        const int Rising = 0, Holding = 1, Falling = 2, Fading = 3, Releasing = 4, Over = 5;

        sealed class Voice : Sound
        {
            public Track Owner;
            public int Region, Key, Length, State;
            public long Age;
            /// <summary>Its velocity and the instrument's volume, 0..1; where its envelope is, 0..1; where the step it is in began, and how much of it is over (ms).</summary>
            public float Loud, Level, From, Spent;
        }

        readonly DseSong song;
        readonly byte[] seq;
        readonly Track[] tracks;
        readonly Voice[] voices = new Voice[Voices];
        readonly ulong[] places;
        int tempo;
        double next;
        long age;
        bool ended;
        double silent;

        public DseSynth(DseSong song, bool light) : base(song.Samples, Voices, light)
        {
            this.song = song;
            seq = song.Commands;
            tracks = new Track[song.Tracks.Length - 1];
            places = new ulong[tracks.Length];
            for (int i = 0; i < tracks.Length; i++) tracks[i] = new Track { Begin = song.Tracks[i], End = song.Tracks[i + 1] };
            for (int i = 0; i < Voices; i++) sounds[i] = voices[i] = new Voice();
            Restart();
        }

        public int Tempo => tempo;
        public bool Ended => ended;

        public override void Restart()
        {
            Clear();
            foreach (var t in tracks) t.Reset();
            tempo = 120; next = 0; age = 0; silent = 0;
            ended = false;
        }

        public override int Lost()
        {
            int n = 0;
            foreach (var v in voices) if (v.Active && v.State < Releasing && v.Length <= 0) n++;
            return n;
        }

        // ------------------------------------------------------------------ sequence
        protected override int Tick()
        {
            while (frames >= (long)next)
            {
                Step();
                next += Rate * 60.0 / (tempo * StepsPerBeat);
            }
            int n = (int)Math.Max(1, Math.Min(Block, (long)next - frames));
            float ms = n * (1000f / Rate);
            bool sounding = false;
            foreach (var v in voices) if (v.Active) { Update(v, ms); sounding |= v.Active; }
            if (ended)
            {
                silent += ms;
                // what has not died away after ten seconds is let go
                if (silent > 10000) foreach (var v in voices) if (v.Active) Stop(v);
                done = !sounding;
            }
            return n;
        }

        void Step()
        {
            foreach (var v in voices)
                if (v.Active && v.State < Releasing && --v.Length <= 0) Release(v);
            if (ended) return;
            bool any = false;
            for (int i = 0; i < tracks.Length; i++)
            {
                var t = tracks[i];
                if (t.Open && (t.Wait == 0 || --t.Wait == 0) && !Run(i, t)) t.Open = false;
                any |= t.Open;
            }
            Steps++;
            ended = !any;
            if (States == null || LoopEnd >= 0 || ended) return;
            for (int i = 0; i < tracks.Length; i++) places[i] = tracks[i].Open ? Mix(Mix(Mix(Nothing, i), tracks[i].At), tracks[i].Wait) : 0;
            Remember(places, Nothing);
        }

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        /// <summary>The commands of a track up to its next pause; false when it has ended.</summary>
        bool Run(int number, Track t)
        {
            for (int budget = MostCommands; t.Wait == 0; )
            {
                if (--budget < 0 || t.At >= t.End) return false;
                int c = seq[t.At++];
                if (c < 0x80)
                {
                    if (t.At >= t.End) return false;
                    int p = seq[t.At++], bytes = p >> 6;
                    if (t.At + bytes > t.End) return false;
                    t.Octave = Clamp(t.Octave + (p >> 4 & 3) - 2, -1, 10);
                    if (bytes > 0) for (t.Length = 0; bytes > 0; bytes--) t.Length = t.Length << 8 | seq[t.At++];
                    int key = t.Octave * 12 + (p & 15);
                    if (key >= 0 && key < 128 && (Muted >> number & 1) == 0) Play(number, t, key, c, Math.Max(1, t.Length));
                    continue;
                }
                if (c < 0x90) { t.Wait = t.Pause = Pauses[c & 15]; continue; }
                int length = Lengths[c - 0x90] - '0', at = t.At;
                if (length < 0 || at + length > t.End) return false;
                t.At += length;
                int a = length > 0 ? seq[at] : 0, b = length > 1 ? seq[at + 1] : 0;
                switch (c)
                {
                    case 0x90: t.Wait = t.Pause; break;
                    case 0x91: t.Wait = t.Pause = Math.Max(0, t.Pause + (sbyte)a); break;
                    case 0x92: t.Wait = t.Pause = a; break;
                    case 0x93: t.Wait = t.Pause = a | b << 8; break;
                    case 0x94: t.Wait = t.Pause = a | b << 8 | seq[at + 2] << 16; break;
                    case 0x98: if (t.Loop < 0) return false; t.At = t.Loop; break;
                    case 0x99: t.Loop = t.At; break;
                    case 0xA0: t.Octave = Math.Min(a, 10); break;
                    case 0xA1: t.Octave = Clamp(t.Octave + (sbyte)a, -1, 10); break;
                    case 0xA4: tempo = Math.Max(1, a); break;
                    case 0xAC: t.Program = a; break;
                    case 0xD7: t.Bend = (short)(a << 8 | b); break;
                    case 0xDB: t.Range = a; break;
                    case 0xE0: t.Volume = a & 127; break;
                    case 0xE3: t.Expression = a & 127; break;
                    case 0xE8: t.Pan = a & 127; break;
                }
            }
            return true;
        }

        // ------------------------------------------------------------------ notes
        void Play(int number, Track t, int key, int velocity, int length)
        {
            Notes++;
            NoteHeard?.Invoke(Steps, number, key, velocity, length);
            if (t.Program >= 0) Programs?.Add(t.Program);
            int r = -1;
            for (int i = 0; i < song.Regions.Length && r < 0; i++)
            {
                ref var q = ref song.Regions[i];
                if (q.Program == t.Program && key >= q.Low && key <= q.High && velocity >= q.Softest && velocity <= q.Loudest) r = i;
            }
            if (r < 0) { Missing++; return; }
            if (song.Waves == null) return;   // only the timing
            ref var g = ref song.Regions[r];
            var v = Take(g.Group);
            ref var w = ref song.Waves[g.Source];
            v.Active = v.Fresh = true;
            v.Type = NdsRegion.Wave;
            v.Owner = t; v.Region = r; v.Key = key; v.Length = length; v.Age = age++;
            v.Loud = velocity * g.Volume / (127f * 127f);
            v.First = w.First; v.End = w.Length; v.Loops = w.Loops; v.LoopLength = w.Length - w.LoopStart; v.Pos = 0;
            v.State = Rising; v.Spent = 0;
            v.From = v.Level = g.AttackLevel / 127f;
        }

        /// <summary>A voice for a note of this group: when the group is full its oldest one, else a free one, else the quietest of those that are dying away, else the oldest.</summary>
        Voice Take(int group)
        {
            Voice best = null, first = null;
            int same = 0;
            foreach (var v in voices)
            {
                if (!v.Active || song.Regions[v.Region].Group != group) continue;
                same++;
                if (first == null || v.Age < first.Age) first = v;
            }
            if (song.Most[group] > 0 && same >= song.Most[group]) best = first;
            else
            {
                foreach (var v in voices) if (!v.Active) return v;
                foreach (var v in voices) if (v.State >= Releasing && (best == null || v.Level * v.Loud < best.Level * best.Loud)) best = v;
                if (best == null) foreach (var v in voices) if (best == null || v.Age < best.Age) best = v;
                if (best.Level * best.Loud > 0.004f) Cut++;
            }
            Stop(best);
            return best;
        }

        static void Release(Voice v) { v.State = Releasing; v.From = v.Level; v.Spent = 0; }

        /// <summary>How long a step of the envelope lasts (ms).</summary>
        float Time(ref DseRegion g, int step) => song.Times[step] * (float)g.Slower;

        void Update(Voice v, float ms)
        {
            if (v.State == Over) { Stop(v); return; }
            ref var g = ref song.Regions[v.Region];
            var t = v.Owner;
            float before = v.Level;
            if (v.Fresh && g.Attack == 0) before = 1;
            // the envelope, over as many of its steps as end in this time
            for (float left = ms; left > 0 && v.State != Over; )
            {
                int step = v.State == Rising ? g.Attack : v.State == Holding ? g.Hold : v.State == Falling ? g.Decay : v.State == Fading ? g.Fade : g.Release;
                float to = v.State <= Holding ? 1 : v.State == Falling ? g.Sustain / 127f : 0;
                if (v.State == Fading && step == 127) { v.Level = v.From; break; }   // stays
                float all = Time(ref g, step);
                if (v.Spent + left < all)
                {
                    v.Spent += left;
                    v.Level = v.From + (to - v.From) * (v.Spent / all);
                    break;
                }
                left -= all - v.Spent;
                v.Spent = 0; v.Level = v.From = to;
                v.State = v.State >= Fading ? Over : v.State + 1;
            }
            if (v.State == Over) v.Level = 0;   // it still glides down to nothing in this block

            float loud = v.Loud * t.Volume * t.Expression / (127f * 127f);
            int pan = Clamp(t.Pan + g.Pan - 64, 0, 127);
            float right = (pan == 127 ? 128 : pan) / 128f, f = loud * v.Level;
            v.LeftTo = f * (1 - right); v.RightTo = f * right;
            if (v.Fresh) { v.Fresh = false; f = loud * before; v.Left = f * (1 - right); v.Right = f * right; }
            double semitones = v.Key - g.Root + g.Tune / 256.0 + t.Bend * (double)(t.Range >= 0 ? t.Range : g.BendRange) / 8192;
            Pace(v, Math.Min(64, DseFiles.Rate / Rate * Math.Pow(2, semitones / 12)));
        }
    }
}
