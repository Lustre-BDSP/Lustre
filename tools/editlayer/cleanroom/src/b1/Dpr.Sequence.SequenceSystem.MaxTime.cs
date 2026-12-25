// Clean-room implementation of the Dpr.Sequence.SequenceSystem.MaxTime getter, written only from
// the clean-room batch 1 spec, its interface and
// its interface.

namespace Dpr.Sequence
{
    public abstract partial class SequenceSystem
    {
        /// <summary>
        /// Length of the sequence in seconds: MaxFrame 30 Hz frames at the logic rate (ours: PcFrameClock.LogicRate, not
        /// Application.targetFrameRate). Reciprocal first, then the product, all in single precision.
        /// </summary>
        public float MaxTime
        {
            get
            {
                float secondsPerFrame = 1f / (float)global::PcPlatform.PcFrameClock.LogicRate;
                return (float)(secondsPerFrame * (float)MaxFrame);
            }
        }
    }
}
