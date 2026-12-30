// PC platform layer: how far converting the game is, as one bar over all its steps.
using System;
using System.Linq;

namespace PcPlatform
{
    /// <summary>
    /// One bar for the whole conversion. Every step has the share of it that it has of the time (measured, below: a phone makes the game's code
    /// with one worker, a computer with all). A step entered gets its part of what is left of the bar, so the bar only ever goes forward, whatever
    /// the steps do: one that is not needed gives its part to the others, one that has to be done again takes from what is left. What a
    /// stopped run had finished counts as done.
    /// Within a step the bar follows what can be counted (Count). Where nothing can be, it goes on by the time the step takes on such a device,
    /// corrected by what the steps before took on this one, slower and slower once that is used up.
    /// </summary>
    public sealed class PcProgress
    {
        public enum Step { Reading, Checking, Program, Exceptions, Types, Preparing, Largest, Bodies, Writing, EditLayer, Lists, Files, Finishing }

        // Seconds of each step, 28 December 2026. Phone: the phones' player on a PC held down to 3,376 MB and four cores, 1,516 s. Computer: the first start with eight cores.
        static readonly double[] Phone = { 2, 0, 14, 57, 1, 76, 390, 716, 43, 48, 8, 162, 3 };
        static readonly double[] Computer = { 1, 0, 2, 20, 1, 17, 0, 138, 8, 19, 2, 40, 2 };

        readonly double[] weights, planned;                  // (planned: before Had)
        readonly Func<double> clock;
        readonly object gate = new object();
        Step at;
        double from, to, began, shown, took, expected;       // (took, expected: of the steps gone through, for this device's speed)
        Func<double, double> count;

        /// <summary>clock: seconds (tests).</summary>
        public PcProgress(bool phone, Func<double> clock = null)
        {
            weights = (double[])(phone ? Phone : Computer).Clone();
            planned = (double[])weights.Clone();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            this.clock = clock ?? (() => watch.Elapsed.TotalSeconds);
            Begin(Step.Reading);
        }

        /// <summary>The prepared game is looked at first, whether it is whole (else that step takes no time): half of the bar, for what has to be made
        /// after it is known only then.</summary>
        public void Checks()
        {
            lock (gate)
            {
                weights[(int)Step.Checking] = weights.Sum() - weights[(int)Step.Checking];
                weights.CopyTo(planned, 0);
                Begin(at);
            }
        }

        /// <summary>What this run has to do, once that is known: the generator's steps, the edit layer's, and how much of the files (0 to 1).
        /// goingOn: it goes on with a run that was stopped, whose finished steps count as done; otherwise they are no part of this one.</summary>
        public void Plan(bool code, bool layer, double files, bool goingOn)
        {
            lock (gate)
            {
                double all = weights.Sum(), done = weights[(int)Step.Reading] + weights[(int)Step.Checking];
                void Out(Step first, Step last, double part)
                {
                    for (var s = first; s <= last; s++) { done += weights[(int)s] * (1 - part); weights[(int)s] *= part; }
                }
                if (!code) Out(Step.Program, Step.Writing, 0);
                if (!layer) Out(Step.EditLayer, Step.EditLayer, 0);
                if (files < 1) Out(Step.Lists, Step.Files, Math.Max(0, files));
                weights[(int)Step.Checking] = 0;                       // (over)
                weights.CopyTo(planned, 0);
                if (goingOn) shown = Math.Max(Now(), done / all);
                Begin(at);
            }
        }

        /// <summary>The next step begins (every one before it is over). Nothing happens when it is the one at work. An earlier one: that work is done again, all of it.</summary>
        public void Enter(Step next)
        {
            lock (gate)
            {
                if (next == at) return;
                double t = clock() - began;
                shown = next > at ? Math.Max(Now(), to) : Now();
                // (a counted step can be shorter because an earlier run had done a part of it: it says nothing about this device)
                if (next > at && count == null && weights[(int)at] >= 2) { took += t; expected += weights[(int)at]; }
                if (next < at) Array.Copy(planned, (int)next, weights, (int)next, at - next + 1);
                Begin(next);
            }
        }

        /// <summary>An earlier run did this much (0 to 1) of the step at work or of a later one: it counts as done.</summary>
        public void Had(Step step, double part)
        {
            lock (gate)
            {
                if (step < at || !(part > 0)) return;
                part = Math.Min(part, 1);
                double rest = 0, had = weights[(int)step] * part;
                for (int i = (int)at; i < weights.Length; i++) rest += weights[i];
                if (rest > 0) shown = Math.Max(Now(), shown + (1 - shown) * had / rest);
                weights[(int)step] -= had;
                Begin(at);
            }
        }

        void Begin(Step step)
        {
            at = step;
            began = clock();
            count = null;
            double rest = 0;
            for (int i = (int)step; i < weights.Length; i++) rest += weights[i];
            from = shown;
            to = rest <= 0 ? shown : shown + (1 - shown) * weights[(int)step] / rest;
        }

        /// <summary>How the step at work is counted: 0 to 1, from the seconds since it began (null: by the time alone).</summary>
        public void Count(Step step, Func<double, double> how) { lock (gate) if (at == step) count = how; }

        /// <summary>What a second of the measured device is on this one.</summary>
        public double Speed { get { lock (gate) return Slower(); } }
        double Slower() => expected <= 0 ? 1 : Math.Clamp(took / expected, 0.1, 20);

        /// <summary>How far a piece of work is that takes about this many seconds: never quite done.</summary>
        public static double ByTime(double seconds, double about)
        {
            double x = Math.Max(0, seconds) / Math.Max(0.1, about);
            return x < 1 ? 0.8 * x : 1 - 0.2 / x;
        }

        double Now()
        {
            double t = clock() - began, part = count != null ? count(t) : ByTime(t, weights[(int)at] * Slower());
            if (double.IsNaN(part)) part = 0;
            return shown = Math.Max(shown, from + (to - from) * Math.Clamp(part, 0, 1));
        }

        /// <summary>How far the whole conversion is, 0 to 1: never less than it was, and 1 only once it is Done.</summary>
        public double Share { get { lock (gate) return done ? 1 : Math.Min(Now(), 0.999); } }

        /// <summary>It is finished.</summary>
        public void Done() { lock (gate) done = true; }
        bool done;
        public Step At { get { lock (gate) return at; } }
    }
}
