// Clean-room implementation of Dpr.Battle.View.Mathe.SecondToFrame(in float) (one-argument overload), written only from
// the clean-room batch 5 spec and its interface.

namespace Dpr.Battle.View
{
    public static partial class Mathe
    {
        /// <summary>Seconds -> whole frames at the game-logic rate (single-precision formula, ties-to-even rounding).</summary>
        public static int SecondToFrame(in float time)
        {
            // time first, then the rate.
            float seconds = time;

#if PC_UNLOCKED_FPS
            // Ours: the render rate is unlocked on PC, so use the fixed 30 Hz logic rate.
            int rate = global::PcPlatform.PcFrameClock.LogicRate;
#else
            int rate = UnityEngine.Application.targetFrameRate;
#endif

            // Rate 0: frameStep = +inf, frames = 0 for a finite time.
            float frameStep = (float)(1f / (float)rate);
            float frames = (float)(seconds / frameStep);

            // Math.Round(double) default = ties to even.
            return (int)System.Math.Round((double)frames);
        }
    }
}
