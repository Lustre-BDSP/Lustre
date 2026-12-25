using UnityEngine;

namespace Dpr.Field.Walking
{
    public partial class WalkData
    {
        public void LookAtTarget(Vector3 target, float deltaTime, float speed)
        {
            Quaternion look = Quaternion.LookRotation(target - entity.transform.position);
            float t = deltaTime * speed;

            float frames = global::PcPlatform.PcFrameClock.FramesOf(deltaTime);

            float k;
            if (frames == 1f)
            {
                k = t + 0.01f;
            }
            else
            {
                float c = Mathf.Clamp01(speed / (float)global::PcPlatform.PcFrameClock.LogicRate + 0.01f);
                k = 1f - Mathf.Pow(1f - c, frames);
            }

            Transform tr = entity.transform;
            tr.rotation = Quaternion.Lerp(tr.rotation, look, k);

            float angle = (look * Quaternion.Inverse(entity.transform.rotation)).eulerAngles.y;
            if (angle > 180f)
            {
                angle = Mathf.Abs(angle - 360f);
            }

            float frameTime = (frames > 0f && frames != 1f) ? deltaTime / frames : deltaTime;

            bool notMoving = moveVec.magnitude == 0f;
            bool needsTurn = frameTime * speed * angle > 0.2f;
            isNeedRotate = notMoving & needsTurn;

            Transform tr2 = entity.transform;
            tr2.localEulerAngles = new Vector3(0f, tr2.localEulerAngles.y, 0f);
        }
    }
}
