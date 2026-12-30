// The bar of a whole conversion (PcProgress) and the shaders' count (ShaderCount).
using System;
using System.Collections.Generic;
using System.Linq;
using PcConvert;
using PcPlatform;
using Step = PcPlatform.PcProgress.Step;

static class ProgressChecks
{
    static void Expect(bool ok, string what) { if (!ok) throw new Exception("Progress: " + what); }

    sealed class Run
    {
        public double Now, Last, Still, Longest;
        double shownAt;
        public readonly PcProgress Bar;
        readonly string name;
        public Run(string name, bool phone) { this.name = name; Bar = new PcProgress(phone, () => Now); }

        public void Look()
        {
            double at = Bar.Share;
            Expect(at >= Last && at < 1, $"{name}: {at} after {Last} at {Now} s, {Bar.At}");
            if ((int)(at * 100) > (int)(Last * 100)) shownAt = Now;
            Longest = Math.Max(Longest, Now - shownAt);
            Last = at;
        }

        // the step at work for so many seconds; how: its count, by the part of that time which is over
        public void Go(double seconds, Func<double, double> how = null)
        {
            double from = Now;
            if (how != null) Bar.Count(Bar.At, t => how(Math.Min(1, (Now - from) / seconds)));
            for (int i = 0; i <= 200; i++) { Now = from + seconds * i / 200; Look(); }
        }
        public void Do(Step step, double seconds, Func<double, double> how = null) { Bar.Enter(step); Look(); Go(seconds, how); }
        public void End() { Bar.Done(); Expect(Bar.Share == 1, name + ": full at the end"); }
    }

    static readonly Step[] Code = { Step.Program, Step.Exceptions, Step.Types, Step.Preparing, Step.Largest, Step.Bodies, Step.Writing };
    static readonly Dictionary<Step, double> PhoneTimes = new() { [Step.Reading] = 2, [Step.Program] = 14, [Step.Exceptions] = 57, [Step.Types] = 1, [Step.Preparing] = 76, [Step.Largest] = 390,
        [Step.Bodies] = 716, [Step.Writing] = 43, [Step.EditLayer] = 48, [Step.Lists] = 8, [Step.Files] = 162, [Step.Finishing] = 3 };
    static readonly Dictionary<Step, double> ComputerTimes = new() { [Step.Reading] = 1, [Step.Program] = 2, [Step.Exceptions] = 20, [Step.Types] = 1, [Step.Preparing] = 17, [Step.Bodies] = 138,
        [Step.Writing] = 8, [Step.EditLayer] = 19, [Step.Lists] = 2, [Step.Files] = 40, [Step.Finishing] = 2 };

    internal static void Go()
    {
        // whole conversions, on devices as fast as the measured one and on others; and with every step off by itself, up to three times either way
        var dice = new Random(28);
        foreach (bool phone in new[] { true, false })
            foreach (double slower in new[] { 0.3, 1, 2.5, 6 })
                for (int uneven = 0; uneven < 20; uneven++)
                {
                    var times = phone ? PhoneTimes : ComputerTimes;
                    double all = times.Values.Sum() * slower;
                    var run = new Run($"phone {phone}, {slower} times as long, {uneven}", phone);
                    double Time(Step s) => times[s] * slower * (uneven == 0 ? 1 : Math.Pow(3, dice.NextDouble() * 2 - 1));
                    run.Go(Time(Step.Reading));
                    run.Bar.Plan(true, true, 1, false);
                    double gone = Time(Step.Reading);
                    foreach (var s in times.Keys.Where(s => s != Step.Reading))
                    {
                        run.Bar.Enter(s);
                        run.Look();
                        // (as measured: the bar is where the time is)
                        if (uneven == 0) Expect(Math.Abs(run.Last - gone / all) < 0.03, $"{run.Last} at {gone / all} of the time, {s}, phone {phone}, {slower}");
                        run.Go(Time(s), s is Step.Largest or Step.Bodies or Step.Files ? x => x : null);
                        gone += times[s] * slower;
                    }
                    if (uneven == 0) Expect(run.Longest < all * 0.05, $"stood still for {run.Longest} of {all} s, phone {phone}");
                    run.End();
                }

        // the code made with a stopped run's method bodies is wrong: once more without them
        var again = new Run("once more", true);
        again.Go(2);
        again.Bar.Plan(true, true, 1, true);
        again.Bar.Had(Step.Largest, 1);
        again.Bar.Had(Step.Bodies, 0.5);
        again.Look();
        Expect(again.Last > 0.45 && again.Last < 0.55, "what a stopped run had made counts: " + again.Last);
        foreach (var s in Code) again.Do(s, s == Step.Largest ? 1 : PhoneTimes[s] * 0.6, s is Step.Largest or Step.Bodies ? x => x : null);
        double first = again.Last;
        foreach (var s in Code) again.Do(s, PhoneTimes[s], s is Step.Largest or Step.Bodies ? x => x : null);
        Expect(again.Last > first && again.Last < 0.98, "the second time takes from what is left: " + again.Last);
        foreach (var s in new[] { Step.EditLayer, Step.Lists, Step.Files, Step.Finishing }) again.Do(s, PhoneTimes[s]);
        again.End();

        // stopped in each step and gone on with: the bar is about where it was, less what has to be done again
        foreach (var (had, code, layer, files) in new[] { (0.03, true, true, 0.0), (0.85, false, true, 0.0), (0.88, false, false, 0.0), (0.94, false, false, 0.5), (0.98, false, false, 0.9) })
        {
            var on = new Run("gone on with at " + had, true);
            on.Go(2);
            on.Bar.Plan(code, layer, 1, had > 0.1);
            if (code) foreach (var s in Code) on.Do(s, PhoneTimes[s]);
            if (layer) on.Do(Step.EditLayer, 48);
            on.Do(Step.Lists, 5);
            on.Bar.Enter(Step.Files);
            on.Bar.Had(Step.Files, files);
            on.Look();
            if (!code && !layer) Expect(Math.Abs(on.Last - had) < 0.02, $"{on.Last} for {had}");
            on.Go(162 * (1 - files), x => x);
            on.Do(Step.Finishing, 3);
            on.End();
        }

        // brought up to date: only the code; and an edition added, with nothing but its movies
        foreach (bool code in new[] { true, false })
        {
            var up = new Run("up to date, code " + code, false);
            up.Go(1);
            up.Bar.Plan(code, code, 0, false);
            up.Look();
            Expect(up.Last < 0.5, "begins at the beginning: " + up.Last);
            if (code) foreach (var s in Code.Append(Step.EditLayer).Where(ComputerTimes.ContainsKey)) up.Do(s, ComputerTimes[s]);
            if (code) Expect(up.Last > 0.9, "the code is all of it: " + up.Last);
            up.Do(Step.Lists, 1);
            up.Do(Step.Finishing, 10);
            up.End();
        }

        Checked();

        Shaders();
    }

    static SerializedFile File(params int[] sizes)
    {
        var f = new SerializedFile { Types = { new SerializedType { ClassId = 48 }, new SerializedType { ClassId = 21 } } };
        f.TableOrder.Add(new SerializedObject { TypeIndex = 1, File = f, Data = new byte[9] });
        foreach (int n in sizes) f.TableOrder.Add(new SerializedObject { File = f, Data = new byte[n] });
        return f;
    }

    // "Make it again": the check takes half of the bar, what is made after it the other, however little or much that is
    static void Checked()
    {
        foreach (bool phone in new[] { true, false })
            foreach (bool code in new[] { true, false })
            {
                var run = new Run($"checked, phone {phone}, code {code}", phone);
                run.Go(1);
                run.Bar.Checks();
                run.Do(Step.Checking, 40, x => x);
                Expect(run.Last > 0.45 && run.Last < 0.55, "the check is half of it: " + run.Last);
                run.Bar.Plan(code, code, 1, true);
                run.Look();
                Expect(run.Last < 0.6 || !code, "the other half is left: " + run.Last);
                if (code) foreach (var s in Code.Append(Step.EditLayer)) run.Do(s, (phone ? PhoneTimes : ComputerTimes).GetValueOrDefault(s, 0.1));
                foreach (var s in new[] { Step.Lists, Step.Files, Step.Finishing }) run.Do(s, 3);
                run.End();
            }
    }

    // a file whose first shader is done; what that one was before
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static WeakReference Half(ShaderCount count)
    {
        SerializedFile file = File(100, 100);
        var old = new WeakReference(file.TableOrder[1].Data);
        count.Begin("one", file);
        file.TableOrder[1].Data = new byte[50];
        Expect(count.Done == 1, "half");
        return old;
    }

    static void Shaders()
    {
        double Piece(double t, double about) => PcProgress.ByTime(t, about);
        var c = new ShaderCount();
        c.Add("large", new long[] { 600 });
        c.Add("many", new long[] { 100, 200, 100 });
        Expect(c.Bundles == 2 && c.Total == 4 && c.Done == 0 && c.Part(0, 100, Piece) == 0, "nothing is done");
        SerializedFile many = File(100, 200, 100), large = File(600);
        c.Begin("many", many);
        many.TableOrder[1].Data = new byte[70];
        Expect(c.Done == 1 && Math.Abs(c.Part(1, 100, Piece) - 0.1) < 1e-9, "one of four, a tenth by its size");
        double half = c.Part(11, 100, Piece);
        Expect(half > 0.17 && half < 0.19, "the one at work counts by its time: " + half);
        c.Begin("large", large);
        double last = half;
        for (int t = 11; t < 500; t++) { double at = c.Part(t, 100, Piece); Expect(at >= last && at < 0.9, $"{at} after {last}"); last = at; }
        large.TableOrder[1].Data = new byte[600];                    // (the same length: it is the new array that counts)
        foreach (var o in many.TableOrder) o.Data = new byte[1];
        Expect(c.Done == 4 && c.Part(500, 100, Piece) == 1, "all");
        c.Finished("many"); c.Finished("large"); c.Finished("another");
        Expect(c.Done == 4 && c.Total == 4 && c.Part(501, 100, Piece) == 1, "finished");
        // a writer that gives up: nothing counts as done, nothing is kept, and the file can come again
        var lost = new ShaderCount();
        lost.Add("one", new long[] { 100, 100 });
        WeakReference old = Half(lost);
        Expect(lost.Done == 1, "one of two");
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Expect(!old.IsAlive && lost.Done == 1, "what a converted shader was before is let go of, and it stays done");
        lost.Failed("one"); lost.Failed("another");
        Expect(lost.Done == 0 && lost.Total == 2 && lost.Part(5, 100, Piece) == 0, "given up");
        lost.Begin("one", File(100, 100)); lost.Finished("one");
        Expect(lost.Done == 2, "made at the second try");
        var had = new ShaderCount();
        had.Add("large", new long[] { 600 });
        had.Finished("large");
        Expect(had.Done == 1 && had.Part(0, 100, Piece) == 1 && new ShaderCount().Part(0, 100, Piece) == 1, "done by an earlier run; none at all");
    }
}
