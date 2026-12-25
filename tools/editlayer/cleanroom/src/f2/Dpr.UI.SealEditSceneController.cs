// Clean-room implementation of Dpr.UI.SealEditSceneController.OnUpdate3DMode(float), written only from
// the clean-room fast 2 spec and its interface.

namespace Dpr.UI
{
    public partial class SealEditSceneController
    {
        /// <summary>3D-mode input: left stick / direction buttons move the sticker cursor, right stick turns the capsule.</summary>
        private void OnUpdate3DMode(float deltaTime) // deltaTime not used (shipped)
        {
            float moveX;
            float moveY;
            global::UnityEngine.Vector2 stickL = global::GameController.analogStickL;
            if (stickL.x != 0f || stickL.y != 0f)
            {
                global::UnityEngine.Vector2 stickMove = stickL * CursorMoveValue;
                moveX = stickMove.x;
                moveY = stickMove.y;
            }
            else
            {
                moveX = 0f;
                moveY = 0f;

                // All four buttons are always asked, in this order.
                if (input.IsOnButton(global::Dpr.UI.UIWindow.MoveLeftButton, false))
                {
                    moveX -= CursorMoveValue;
                }

                if (input.IsOnButton(global::Dpr.UI.UIWindow.MoveRightButton, false))
                {
                    moveX += CursorMoveValue;
                }

                if (input.IsOnButton(global::Dpr.UI.UIWindow.MoveUpButton, false))
                {
                    moveY += CursorMoveValue;
                }

                if (input.IsOnButton(global::Dpr.UI.UIWindow.MoveDownButton, false))
                {
                    moveY -= CursorMoveValue;
                }
            }

#if PC_UNLOCKED_FPS
            // Ours (PC_UNLOCKED_FPS): only the amounts handed over are scaled; the decisions above use the unscaled values.
            float moveFrames = global::PcPlatform.PcFrameClock.Frames;
            MoveCursor(moveX * moveFrames, moveY * moveFrames);
#else
            MoveCursor(moveX, moveY);
#endif

            global::UnityEngine.Vector2 stickR = global::GameController.analogStickR;
            if (stickR.x != 0f || stickR.y != 0f)
            {
#if PC_UNLOCKED_FPS
                // Ours (PC_UNLOCKED_FPS): the stick values handed to Rotation are scaled.
                float rotateFrames = global::PcPlatform.PcFrameClock.Frames;
                Capsule3DViewController.Rotation(stickR.x * rotateFrames, stickR.y * rotateFrames);
#else
                Capsule3DViewController.Rotation(stickR.x, stickR.y);
#endif
                isChangeRotate = true;
                CheckCursorRaycast(false, true, true);
            }
        }
    }
}
