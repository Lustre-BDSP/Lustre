// The progress bar of a step whose last part cannot be counted (PcPace).
using System;
using PcPlatform;

static class PaceChecks
{
    static void Expect(bool ok, string what) { if (!ok) throw new Exception("Pace: " + what); }

    internal static void Run()
    {
        // the first start of 25 December 2026: everything begun after 130 s, done after 407; the conversion: 50 s of 146
        foreach (var (counted, all) in new[] { (130.0, 407.0), (50.0, 146.0), (400.0, 500.0), (20.0, 200.0) })
        {
            var pace = new PcPace();
            double last = 0, moved = 0;
            for (double t = 0; t <= all; t += 0.5)
            {
                double at = pace.At(Math.Min(1, t / counted), 1000 + t);
                Expect(at >= last && at < 1, $"never back and never full: {at} after {last} at {t} s");
                if ((int)(at * 100) > (int)(last * 100)) moved = t;
                Expect(t - moved < 20 || t > counted * 3, $"stands still from {moved} to {t} s of {all}");
                last = at;
            }
            if (all > counted * 2.5 && all < counted * 4) Expect(last > 0.8, $"{last} at the end of {all} s");
        }
        // a step taken up again with everything counted already; a count that goes back
        var again = new PcPace();
        Expect(again.At(1, 5) < 0.4 && again.At(1, 6) > 0.35 && again.At(0.2, 7) > 0.35 && again.At(1, 5000) < 1, "taken up again");
        Expect(PcPace.Towards(1, 5, 0, 20) == 1 && PcPace.Towards(1, 5, 20, 20) > 3.5 && PcPace.Towards(1, 5, 9999, 20) <= 5, "between two marks");
    }
}
