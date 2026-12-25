// Clean-room implementation (pilot 2, batch 4). Written from specs/EvEntityCommand.UpdateEventNeck.spec.md and
// interface/EvEntityCommand.interface.md only.
using UnityEngine;

public partial class EvEntityCommand
{
    private bool UpdateEventNeck(float deltatime)
    {
        if (entityType != EvEntityCommand.EntityType.Chara || !_isNeckUpdate)
            return false;

        if (_isNeckRotate)
        {
            _charEntity.NeckAngle.x = _neckAngle;
            CalcNeckRotate();
            return true;
        }

        _charEntity.NeckAngle.x = 0f;
        // Ours: one step per shipped 30 Hz frame, scaled by this frame's count of them.
        float f = global::PcPlatform.PcFrameClock.Frames;
        float step = _neckAngleDiff * f;

        if (Mathf.Abs(_neckAngle) < Mathf.Abs(step))
        {
            _isNeckRotate = true;
            int idleIndex = 0;
            float idleDuration = 0f;
            if (_charEntity != null)
                _charEntity.GetIdleAnimationIndex(out idleIndex, out idleDuration);
            _entity.GetAnimationPlayer().Play(idleIndex, 0f, 0f);
            _charEntity.yawAngle += _neckAngle;
        }
        else
        {
            int walkIndex = _charEntity != null ? _charEntity.GetWalkAnimationIndex() : 1;
            AnimationPlayer player = _entity.GetAnimationPlayer();
            // Ours: a walk slot holding a run cycle turns in the idle pose instead.
            if (_charEntity != null && _charEntity.Pc_WalkIsRun(walkIndex))
            {
                int idleIndex;
                float idleDuration;
                _charEntity.GetIdleAnimationIndex(out idleIndex, out idleDuration);
                if (player.currentIndex != idleIndex)
                    player.Play(idleIndex, 0.15f, 0f);
            }
            else
            {
                player.Play(walkIndex, 0f, 0f);
            }
            _charEntity.yawAngle += step;
            _neckAngle -= step;
        }
        return true;
    }
}
