// PC platform layer: how far a step of the first start is whose last part cannot be counted.
using System;

namespace PcPlatform
{
    /// <summary>
    /// A step whose pieces can be counted, but whose few largest ones keep working long after the last piece was begun: the game's code
    /// (a handful of very long methods) and the conversion (two shaders with thousands of programs each). The counted part gets a third of
    /// the bar. The rest goes on by the time the counted part took on this computer, slower and slower once that is used up, so the bar
    /// neither stands still nor goes back, and is only full when the step is over.
    /// </summary>
    public sealed class PcPace
    {
        const double Counted = 0.35, Rest = 2, Least = 10;     // (the rest takes about twice as long; a resumed step counts for at least 10 s)
        double start = -1, countedAt = -1, shown;

        /// <summary>0 to just below 1. counted: how much of what can be counted is done, 0 to 1; now: seconds of any clock.</summary>
        public double At(double counted, double now)
        {
            if (start < 0) start = now;
            if (countedAt < 0 && counted >= 0.985) countedAt = now;
            double at = Counted * Math.Clamp(counted, 0, 1);
            if (countedAt >= 0)
            {
                double x = (now - countedAt) / (Rest * Math.Max(Least, countedAt - start));
                at = Counted + (1 - Counted) * (x < 1 ? 0.9 * x : 1 - 0.1 * Math.Exp(1 - x));
            }
            return shown = Math.Max(shown, Math.Min(at, 0.999));
        }

        /// <summary>From one mark towards the next, for a part of about this many seconds: never quite there.</summary>
        public static double Towards(double from, double to, double seconds, double about) => from + (to - from) * (1 - Math.Exp(-1.5 * Math.Max(0, seconds) / about));
    }
}
