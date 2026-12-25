// Clean-room implementation of Dpr.Field.Walking.WalkingCollisionModelBase.ObjectCollisionUpdate(float, bool), written only
// from the clean-room batch 10 spec,
// its interface and its interface.

namespace Dpr.Field.Walking
{
    public abstract partial class WalkingCollisionModelBase
    {
        /// <summary>
        /// Slides the entity's move for this frame along obstacles (and ledges unless <paramref name="isIgnoreJump"/>), writes the
        /// allowed move back to the entity's moveVector and returns whether an obstacle was hit.
        /// </summary>
        public virtual bool ObjectCollisionUpdate(float deltaTime, bool isIgnoreJump = false)
        {
            global::FieldObjectEntity ent = walkData.entity;

            float distance;
#if PC_UNLOCKED_FPS
            // Ours: a move that is long enough when scaled up to one 30 Hz frame is not cut by FastNormalize's cut-off.
            // At 30 fps the factor is exactly 1 and the shipped path runs. Departs from shipped.
            float factor = global::PcPlatform.PcFrameClock.FramesOf(deltaTime);
            bool keepMove = false;
            if (factor > 0f && factor != 1f)
            {
                global::UnityEngine.Vector3 perShippedFrame = ent.moveVector / factor;
                keepMove = global::SmartPoint.Mathematics.Vector3Ext.FastLengthSq(in perShippedFrame) >= global::UnityEngine.Vector3.kEpsilon;
            }

            if (keepMove)
            {
                distance = global::UnityEngine.Mathf.Sqrt(global::SmartPoint.Mathematics.Vector3Ext.FastLengthSq(in ent.moveVector));
                ent.moveVector = ent.moveVector * (1f / distance);
            }
            else
            {
                distance = global::SmartPoint.Mathematics.Vector3Ext.FastNormalize(ref ent.moveVector);
            }
#else
            // Shipped quirk kept: a tiny move is zeroed and its squared length is used as the distance.
            distance = global::SmartPoint.Mathematics.Vector3Ext.FastNormalize(ref ent.moveVector);
#endif

            int mask = isIgnoreJump
                ? global::Layer.Obstacle
                : (global::Layer.Obstacle | global::Layer.Jump);

            bool jump;
            bool isCollided;
            float dotAngle;
            ent.moveVector = global::CollisionUtility.CollideObstacle(
                walkData.transform.position, 0.4f, ent.moveVector, distance,
                out jump, out isCollided, out dotAngle, mask, 0.99f);

            // Only ever raised here, never cleared.
            if (isCollided)
            {
                isCollidedAdd = true;
            }

            return isCollided;
        }
    }
}
