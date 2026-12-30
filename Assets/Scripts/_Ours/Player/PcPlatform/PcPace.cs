// PC platform layer: how far a step of the first start is whose last part cannot be counted.
using System;

namespace PcPlatform
{
    /// <summary>
    /// A step whose pieces can be counted, but whose few largest ones keep working long after the last piece was begun: the game's code on a
    /// computer (a handful of very long methods, beside the others). The counted part is about half of the time. The rest goes on by the time the
    /// counted part took on this computer, slower and slower once that is used up, so the step's part of the bar neither stands still nor goes
    /// back, and is only full when the step is over.
    /// </summary>
    public sealed class PcPace
    {
        const double Counted = 0.52, Rest = 0.9, Least = 10;     // (28 December 2026, eight cores: 75 s of 140; a resumed step counts for at least 10 s)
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
                at = Counted + (1 - Counted) * PcProgress.ByTime(x, 1);
            }
            return shown = Math.Max(shown, Math.Min(at, 0.999));
        }
    }
}
