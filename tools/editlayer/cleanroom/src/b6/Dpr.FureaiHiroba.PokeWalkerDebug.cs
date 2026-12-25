// Clean-room implementation of Dpr.FureaiHiroba.PokeWalkerDebug.Update(), written only from
// the clean-room batch 6 spec and its interface.
// Debug-only and never called in the shipped game.

namespace Dpr.FureaiHiroba
{
    internal partial class PokeWalkerDebug
    {
        /// <summary>Sizes the three debug discs to the walk / run / target distances and mirrors three walk tuning values.</summary>
        public void Update()
        {
            // Lazy creation: Unity null rule for the disc, plain reference test for walkData.
            if (WalkStartArea == null && model.walkData is not null)
            {
                CreateReactionArea();
            }
            if (WalkStartArea == null)
            {
                return;
            }

            // Disc sizes: world diameter = 2 * distance, compensated by the Pokemon's own uniform scale (x).
            // Round 2 (feedback F1): the scale x is read once, before the first walk-data access of the sizing, and its
            // single-precision reciprocal is taken once; each disc = reciprocal * (2 * distance), every step rounded to float.
            float invScale = (float)(1f / model.transform.localScale.x);

            float walkDiameter = (float)(invScale * (float)(model.walkData.GetAwayDistance() * 2f));
            WalkStartArea.localScale = new UnityEngine.Vector3(walkDiameter, 0.01f, walkDiameter);

            float runDiameter = (float)(invScale * (float)(model.walkData.GetFarDistance() * 2f));
            RunStartArea.localScale = new UnityEngine.Vector3(runDiameter, 0.01f, runDiameter);

            float targetDiameter = (float)(invScale * (float)(model.walkData.targetDistance * 2f));
            TargetDistance.localScale = new UnityEngine.Vector3(targetDiameter, 0.01f, targetDiameter);

            // Inspector mirror.
            PositionHosei = model.walkData.PositionHosei;
            WalkHosei = model.walkData.walkHosei;
            RunHosei = model.walkData.runHosei;
        }
    }
}
