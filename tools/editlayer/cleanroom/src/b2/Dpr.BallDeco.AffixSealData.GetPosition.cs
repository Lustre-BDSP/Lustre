// Clean-room implementation of Dpr.BallDeco.AffixSealData.GetPosition(), written only from
// the clean-room batch 2 spec and its interface.

namespace Dpr.BallDeco
{
    public partial struct AffixSealData
    {
        /// <summary>The seal's position on the capsule: each 16-bit field divided by 100f (hundredths of a unit).</summary>
        public UnityEngine.Vector3 GetPosition()
        {
            // The existing helper ConvertPositionValue(short) is exactly the per-component (float)value / 100f (spec Notes).
            return new UnityEngine.Vector3(
                ConvertPositionValue(PositionX),
                ConvertPositionValue(PositionY),
                ConvertPositionValue(PositionZ));
        }
    }
}
