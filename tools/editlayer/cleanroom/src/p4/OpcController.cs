using UnityEngine;

public abstract partial class OpcController
{
    protected override void MyUpdate(float deltaTime)
    {
        if (this == null)
        {
            global::SmartPoint.AssetAssistant.Sequencer.update -= MyUpdate;
            return;
        }
        if (transform == null)
        {
            return;
        }
        if (_CharacterMove is null)
        {
            return;
        }

        float distance = 0f;
        if (_PosList.Count > 0)
        {
            while (_PosList.Count > 12)
            {
                _PosList.RemoveAt(0);
            }

            Vector3 position = transform.position;
            distance = Vector2.Distance(_PosList[0], new Vector2(position.x, position.z));
            if (distance > _moveThreshold)
            {
                PlayAnimMove();
            }

            // Ours: one sample per whole 30 Hz tick.
            int ticksLeft = global::PcPlatform.PcFrameClock.Ticks;
            while (ticksLeft > 0 && _PosList.Count > 0)
            {
                pcFromPos = _PosList[0];
                pcFromRot = _RotList[0];
                pcHasFrom = true;
                _CharacterMove.Move(deltaTime, _PosList[0]);
                _PosList.RemoveAt(0);
                _CharacterMove.SetRotY(_RotList[0]);
                _RotList.RemoveAt(0);
                ticksLeft--;
            }

            // Ours: draw between the last taken sample and the next one.
            if (pcHasFrom && _PosList.Count > 0)
            {
                float f = global::PcPlatform.PcFrameClock.TickFraction;
                _CharacterMove.Move(deltaTime, Vector2.Lerp(pcFromPos, _PosList[0], f));
                _CharacterMove.SetRotY(Mathf.LerpAngle(pcFromRot, _RotList[0], f));
            }
        }

        if (distance <= _moveThreshold)
        {
            _IdleTransutuonTime = _IdleTransutuonTime - deltaTime;
            if (_IdleTransutuonTime <= 0f && !_IsAnimStop)
            {
                _CharacterMove._MoveAnimationPlayer.Play(ANIM_INDEX_IDLE, 0f, 0f);
            }
        }
        else
        {
            _IdleTransutuonTime = 0.1f;
        }
    }
}
