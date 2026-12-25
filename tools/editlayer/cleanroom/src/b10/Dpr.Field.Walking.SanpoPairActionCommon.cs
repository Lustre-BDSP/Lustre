// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.Field.Walking.SanpoPairActionCommon.WaitFrame(int), written only from
// the clean-room batch 10 spec,
// its interface and its interface.

namespace Dpr.Field.Walking
{
    public partial class SanpoPairActionCommon
    {
        /// <summary>Waits <paramref name=count/> frames (shipped 30 Hz frames on PC); ends at once for count 0 or below.</summary>
        private global::System.Collections.IEnumerator WaitFrame(int count)
        {
#if PC_UNLOCKED_FPS
            // Ours: counts elapsed 30 Hz ticks (Ticks may be 0 at high frame rates); at least one rendered frame for a
            // positive count. Departs from shipped (shipped counts rendered frames).
            int elapsed = 0;
            while (elapsed < count)
            {
                yield return null;
                elapsed += global::PcPlatform.PcFrameClock.Ticks;
            }
#else
            for (int i = 0; i < count; i++)
            {
                yield return null;
            }
#endif
        }
    }
}
