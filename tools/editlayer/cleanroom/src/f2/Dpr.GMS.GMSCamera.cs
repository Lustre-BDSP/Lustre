// Clean-room implementation of Dpr.GMS.GMSCamera.UpdateMove(float), written only from
// the clean-room fast 2 spec and its interface.

namespace Dpr.GMS
{
    public partial class GMSCamera
    {
        /// <summary>Carries the globe's free-spin momentum; slows it down after release until it snaps to a stop.</summary>
        private void UpdateMove(float deltaTime)
        {
            if (addAngle <= 0f) // a NaN addAngle proceeds (shipped compares the same way)
            {
                return;
            }

            if (!bIsInputMoving)
            {
                DecSpeed(deltaTime);
                if (addAngle < cameraConfig.snapThreshold)
                {
                    SetNowCameraTransformParams();
                    addAngle = 0f;
                    onStopMove?.Invoke();
                    return;
                }
            }

#if PC_UNLOCKED_FPS
            // Ours (PC_UNLOCKED_FPS): scale the per-Update step by this frame's length in shipped 30 Hz frames.
            float angle = addAngle * (CalcMoveSpeedDemical() * global::PcPlatform.PcFrameClock.Frames);
#else
            // Shipped: a fixed step per Update; deltaTime is not used here.
            float angle = CalcMoveSpeedDemical() * addAngle;
#endif
            currentCameraRot = currentCameraRot * global::UnityEngine.Quaternion.Euler((cameraRot * addAngleAxis) * angle);
        }
    }
}
