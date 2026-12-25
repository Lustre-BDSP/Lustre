using UnityEngine;

namespace Dpr.Field.Walking
{
    public partial class WalkingCharacterView
    {
        public void AutoSelectAnimation(WalkingCharacterModel model)
        {
            float frameTime = global::SmartPoint.AssetAssistant.Sequencer.elapsedTime;
            if (frameTime == 0f)
            {
                frameTime = 0.016666f;
            }

            if (model.isForceAnimation || IsStopUpdate || CheckSleepState(model) || !animPlayer.IsValidCurrentPlayable)
            {
                return;
            }

            float nowSpeed = model.walkData.nowSpeed;

            if (isHokanAnimation(PrevAnimID) && !animPlayer.IsPlayingEnd)
            {
                return;
            }

            float walkSpeed = model.walkData.walkSpeed * model.walkData.baseSpeed;
            toRunSpeed = walkSpeed * 0.8f + (model.walkData.baseSpeed * model.walkData.runSpeed) * 0.2f;

            float speed;
            if (model.walkData.pcNowSpeedPerSecond)
            {
                speed = (float)global::PcPlatform.PcFrameClock.LogicRate * nowSpeed;
            }
            else
            {
                speed = (1f / frameTime) * nowSpeed;
            }

            toRunSpeed = model.controller.isChousei ? toRunSpeed : 150f;

            if (speed < walkSpeed * 0.5f)
            {
                model.walkData.moveVec = Vector3.zero;
                if (model.walkData.isNeedRotate)
                {
                    AnimPlay(GetAnimIndex(AnimType.Walk), 0f, 0f);
                    model.walkData.isNeedRotate = false;
                    return;
                }
                AnimPlay(GetAnimIndex(AnimType.Wait), 0f, 0f);
            }
            else if (toRunSpeed < speed)
            {
                AnimPlay(GetAnimIndex(AnimType.Run), 0f, 0f);
            }
            else
            {
                AnimPlay(GetAnimIndex(AnimType.Walk), 0f, 0f);
            }
        }
    }
}
