// Clean-room implementation of EvEntityCommand.ScriptMove(float), written only from
// the clean-room batch 1 spec and its interface.
// Global namespace (as the interface states). Unity / BCL types are fully qualified.

public partial class EvEntityCommand
{
    /// <summary>
    /// Per-frame driver of the entity's event-script movement: advances the current move command by
    /// <paramref name="deltatime"/> seconds, applies its effect for the elapsed fraction and finishes it when its
    /// duration is used up.
    /// </summary>
    public void ScriptMove(float deltatime)
    {
        // Neck-look update, always, result ignored.
        UpdateEventNeck(deltatime);

        // No script.
        if (_moveData == null)
        {
            return;
        }

        // Start the next command when the previous one finished (or a script was just installed).
        if (_moveUpdateTime == 0f)
        {
            _moveIndex++;
            SetMoveData();
            if (_moveData == null)
            {
                return;
            }
        }

        // Movement paused.
        if (_moveStop)
        {
            return;
        }

        // Advance the command clock.
        _moveUpdateTime += deltatime;

        // Follow the ground height (only Y of the start position is refreshed).
        _moveStartPos.y = _entity.Height;

        // Current command and its code.
        EvData.Command command = _moveData.Commands[_moveIndex];
        int code = command.Arg[0].data;

        // Progress rate, limited to 1 by a minimum that keeps NaN (0/0 stays NaN; x/0 with x > 0 gives 1).
        float rate = System.MathF.Min(_moveUpdateTime / _moveEndTime, 1f);

        // Per-code effect.
        UnityEngine.Vector3 offset = UnityEngine.Vector3.zero;
        float move = rate * _moveGrid;

        switch (code)
        {
            case 0x300:
                offset.z = -move;
                _entity.worldPosition = _moveStartPos + offset;
                break;

            case 0x301:
                offset.z = move;
                _entity.worldPosition = _moveStartPos + offset;
                break;

            case 0x302:
                offset.x = move;
                _entity.worldPosition = _moveStartPos + offset;
                break;

            case 0x303:
                offset.x = -move;
                _entity.worldPosition = _moveStartPos + offset;
                break;

            case 0x312:
            case 0x314:
                offset.x = move;
                _entity.worldPosition = _moveStartPos + offset;
                if (_moveGrid == 0f)
                {
                    _moveUpdateTime = _moveEndTime;
                }
                break;

            case 0x313:
            case 0x315:
                offset.z = move;
                _entity.worldPosition = _moveStartPos + offset;
                if (_moveGrid == 0f)
                {
                    _moveUpdateTime = _moveEndTime;
                }
                break;

            case 0x318:
            case 0x319:
            case 0x31A:
            case 0x31B:
                offset.x = rate * _moveVector3.x;
                offset.z = rate * _moveVector3.z;
                _entity.worldPosition = _moveStartPos + offset;
                break;

            case 0x305:
            case 0x306:
            case 0x307:
            case 0x308:
            case 0x30A:
            case 0x31C:
            case 0x31D:
            case 0x31E:
            case 0x31F:
                if (!_dirPause)
                {
                    float d = _moveRotateEnd - _moveRotateStart;
                    if (d < 0f)
                    {
                        d += 360f;
                    }
                    d = d % 360f;

                    float turn;
                    if (_isMoveRotateClockWise)
                    {
                        turn = d > 180f ? d - 360f : d;
                    }
                    else
                    {
                        turn = d > 180f ? d : d - 360f;
                    }

                    _entity.yawAngle = _moveRotateStart + rate * turn;
                }
                break;

            case 0x30F:
                if (!GameManager.fieldCamera.IsMoveStop())
                {
                    // Camera still moving: hold the command clock at one frame.
                    _moveUpdateTime = deltatime;
                }
                else if (_moveBallon is null)
                {
                    _moveBallon = FieldCanvas.SetBalloon(0, _entity.transform);
                    global::Audio.AudioManager.Instance.CreateSe(global::AK.EVENTS.S_FI004, 0).Play(null, false);
                }
                break;

            case 0x384:
                if (!GameManager.fieldCamera.IsMoveStop())
                {
                    _moveUpdateTime = deltatime;
                }
                else if (_moveBallon is null)
                {
                    // Arg[1] is a Float argument: data holds the float's bit pattern; truncate toward zero.
                    float typeValue = System.BitConverter.Int32BitsToSingle(command.Arg[1].data);
                    int balloonType = (int)typeValue;
                    _moveBallon = FieldCanvas.SetBalloon(balloonType, _entity.transform);
                }
                break;

            case 0x367:
            {
                AnimationPlayer player = _entity.GetAnimationPlayer();
                if (player.currentRemaingTime <= 0f)
                {
                    _moveEndTime = 0f;
                }
                else
                {
                    _moveEndTime = 999f;
                    _moveUpdateTime = deltatime;
                }
                break;
            }

            case 0x38C:
            {
                // Type test, then Unity equality (a destroyed object counts as null).
                FieldCharacterEntity character = _entity as FieldCharacterEntity;
                if (character != null)
                {
                    character.NeckAngle = _neckRotate * rate;
                }
                break;
            }

            default:
                // No per-frame action; only the completion rule applies.
                break;
        }

        // Completion rule.
        if (_moveEndTime <= _moveUpdateTime)
        {
            _moveUpdateTime = 0f;
            if (_moveBallon is not null)
            {
                FieldCanvas.DeleteBalloon(_moveBallon, false);
            }
            _moveBallon = null;
        }
    }
}
