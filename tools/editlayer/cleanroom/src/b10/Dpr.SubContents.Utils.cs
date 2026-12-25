// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.SubContents.Utils.OtherPlayerRising(float, FieldObjectEntity, Action) and
// WaitFrameCoroutine(int, Action), written only from the clean-room batch 10 spec,WaitFrameCoroutine}.spec.md,
// its interface and its interface.

namespace Dpr.SubContents
{
    public static partial class Utils
    {
        /// <summary>
        /// Spins another player's character up and away until its world y reaches <paramref name=height/>, then calls
        /// <paramref name="OnComplete"/> (if any).
        /// </summary>
        public static global::System.Collections.IEnumerator OtherPlayerRising(float height, global::FieldObjectEntity entity, global::System.Action OnComplete)
        {
            entity.isLanding = false;
            float speed = 10f;

            // The height check runs before any movement (an entity already at / above height completes at once).
            while (!(height <= entity.worldPosition.y))
            {
#if PC_UNLOCKED_FPS
                // Ours: the acceleration is per shipped 30 Hz frame (Frames is exactly 1 at 30 fps). Departs from shipped.
                speed += 0.5f * global::PcPlatform.PcFrameClock.Frames;
#else
                speed += 0.5f; // shipped: per rendered frame, while the move itself uses delta time
#endif
                float elapsed = global::SmartPoint.AssetAssistant.Sequencer.elapsedTime;
                global::UnityEngine.Vector3 position = entity.worldPosition;
                position.y += elapsed * speed;
                entity.worldPosition = position;
                entity.yawAngle += elapsed * 1050f; // degrees, no wrapping

                yield return null;
            }

            if (OnComplete != null)
            {
                OnComplete();
            }
        }

        /// <summary>Runs <paramref name="act"/> after <paramref name=frame/> frames (shipped 30 Hz frames on PC).</summary>
        private static global::System.Collections.IEnumerator WaitFrameCoroutine(int frame, global::System.Action act)
        {
            while (frame > 0)
            {
#if PC_UNLOCKED_FPS
                // Ours: counts down whole 30 Hz ticks (possibly 0 at high frame rates). Departs from shipped.
                frame -= global::PcPlatform.PcFrameClock.Ticks;
#else
                frame--;
#endif
                yield return null;
            }

            act(); // shipped: no null check (NullReferenceException when act is null)
        }
    }
}
