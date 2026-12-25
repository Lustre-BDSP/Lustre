// Clean-room implementation of Dpr.FureaiHiroba.PokeSanpoModel.SetDefaultDirection(int), written only from
// the clean-room batch 6 spec and
// its interface.

namespace Dpr.FureaiHiroba
{
    public sealed partial class PokeSanpoModel
    {
        /// <summary>Default facing from an angle in degrees: AngleToDirection[|Angle / 90|] (int division toward zero).</summary>
        public void SetDefaultDirection(int Angle)
        {
            // Index past the list -> ArgumentOutOfRangeException, property unchanged.
            defaultDirection = AngleToDirection[UnityEngine.Mathf.Abs(Angle / 90)];
        }
    }
}
