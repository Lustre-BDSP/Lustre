// Clean-room implementation (pilot 3, batch 1) - written from pilot3/interface + pilot3/specs only.
using System;
using UnityEngine;
using SmartPoint.AssetAssistant.UnityExtensions;

namespace Dpr.EvScript
{
    public partial class EvDataManager
    {
        // Spec: Dpr.EvScript.EvDataManager.UG_HoleDive
        private void UG_HoleDive(float time)
        {
            var player = EntityManager.activeFieldPlayer;
            _toUgInvisibleObjects.Update(time);

            switch (_ugDiveSeq)
            {
                case 0:
                {
                    PlayerInputActive(false);
                    _ugDiveRotStart = player.yawAngle;
                    _ugDiveRotEnd = 0f;

                    float diff = _ugDiveRotEnd - _ugDiveRotStart;
                    if (diff < 0f)
                        diff += 360f;
                    diff %= 360f;
                    if (diff > 180f)
                        diff -= 360f;
                    float turnSize = Mathf.Abs(diff);

                    if (turnSize >= 30f)
                        player.GetAnimationPlayer().Play(1, 0.2f, 0f);

                    _ugDiveUpdateTime = 0f;
                    _ugDiveRotTime = turnSize / 540f;
                    _toUgInvisibleObjects.SearchObjects();
                    break;
                }

                case 1:
                {
                    _ugDiveUpdateTime += time;
                    float progress = _ugDiveUpdateTime / _ugDiveRotTime;
                    if (progress >= 1f)
                    {
                        player.GetAnimationPlayer().Play(0, 0.2f, 0f);
                        player.yawAngle = 0f;
                        _ugDiveSeq = 10;
                        return;
                    }

                    float diff = _ugDiveRotEnd - _ugDiveRotStart;
                    if (diff < 0f)
                        diff += 360f;
                    diff %= 360f;
                    if (diff >= 180f)
                        diff -= 360f;
                    player.yawAngle = _ugDiveRotStart + diff * progress;
                    return;
                }

                case 10:
                {
                    global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.S_UND001, null);
                    var hole = FieldManager.Instance.UG_Hole;
                    hole.transform.localScale = Vector3.zero;
                    hole.SetActive(true);
                    _toUgInvisibleObjects.ChangeScale(0f, 0.1f);
                    break;
                }

                case 11:
                {
                    var hole = FieldManager.Instance.UG_Hole;
                    float x = hole.transform.localScale.x + 30f * time;
                    if (x >= 2f)
                    {
                        x = 2f;
                        _ugDiveSeq++;
                    }
                    hole.transform.localScale = new Vector3(x, x, x);
                    return;
                }

                case 12:
                case 13:
                case 14:
                case 15:
                    // Frame-rate independent four-tick wait (ours): count shipped 30 Hz ticks, never past 16.
                    _ugDiveSeq = Math.Min(_ugDiveSeq + global::PcPlatform.PcFrameClock.Ticks, 16);
                    return;

                case 16:
                    player.nextSequence = FieldPlayerEntity.SequenceID.HoleJump;
                    break;

                case 17:
                    _ugDiveJumpingTime += time;
                    if (_ugDiveJumpingTime >= 0.4f)
                    {
                        SmartPoint.Components.Fader.FadeOut(0.3f);
                        _ugDiveSeq = 100;
                    }
                    return;

                case 100:
                {
                    if (SmartPoint.Components.Fader.isBusy)
                        return;

                    Cmd_ObjPauseClearAll();
                    PlayerWork.isPlayerInputActive = false;
                    FieldManager.Instance.LockHoleEnd();
                    _updateDelegate = null;
                    player.nextSequence = FieldPlayerEntity.SequenceID.Active;
                    EntityManager.activeFieldPlayer.isLanding = true;

                    var hole = FieldManager.Instance.UG_Hole;
                    hole.transform.parent = player.transform;
                    hole.transform.SetLocalRotationEuler(_ugHoleRot);
                    hole.transform.SetLocalPositionY(0.1f);

                    PlayerWork.SetPlayerGrid(Vector2Int.FloorToInt(_ugNextJumpPos.Locators));
                    PlayerWork.SetPlayerHeight(0f);
                    PlayerWork.SetPlayerRotation(0f);
                    FieldManager.Instance.ResetSaveZoneBgm();
                    PlayerWork.SetTransitionZone(_ugNextJumpPos.ZoneID, -1);
                    _toUgInvisibleObjects.Reset();
                    return;
                }

                default:
                    // No action of its own; advances below.
                    break;
            }

            _ugDiveSeq++;
        }

        // Spec: Dpr.EvScript.EvDataManager.UG_From
        private void UG_From(float time)
        {
            var player = EntityManager.activeFieldPlayer;
            _toUgInvisibleObjects.Update(time);

            bool advance = false;
            switch (_ugFromSeq)
            {
                case 0:
                {
                    if (!player.gameObject.activeInHierarchy)
                        break;

                    var hole = FieldManager.Instance.UG_Hole;
                    hole.transform.parent = player.transform.parent;
                    SetupUgHolePosRot(hole);
                    player.isLanding = false;
                    player.transform.SetPositionY(player.transform.position.y - 2.0f);
                    advance = true;
                    break;
                }

                case 1:
                    if (SmartPoint.Components.Fader.isBusy)
                        break;
                    advance = true;
                    break;

                case 2:
                    global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.S_UND002_2, null);
                    player.nextSequence = FieldPlayerEntity.SequenceID.HoleOutJump;
                    advance = true;
                    break;

                case 3:
                {
                    _ugFromJumpTime += time;
                    float progress = Mathf.Min(_ugFromJumpTime / 0.6f, 1f);
                    player.yawAngle = Mathf.Lerp(0f, 360f, progress);
                    if (progress >= 1f)
                    {
                        _ugFromJumpTime = 0f;
                        _ugFromSeq++;
                    }
                    break;
                }

                case 4:
                {
                    _ugFromJumpTime += time;
                    float progress = Mathf.Min(_ugFromJumpTime / 0.4f, 1f);
                    player.yawAngle = Mathf.Lerp(0f, 360f, progress);
                    if (progress >= 1f)
                        _ugFromSeq++;
                    break;
                }

                case 5:
                {
                    float speed = Mathf.Max(
                        _ugFromRotSpdCurrent - _fromRotAcce * global::PcPlatform.PcFrameClock.Frames,
                        _fromRotSpdMin);
                    _ugFromRotSpdCurrent = speed;

                    float candidate = player.yawAngle + speed * 30f * time;
                    if (speed <= _fromRotSpdMin && candidate >= 360f)
                    {
                        player.yawAngle = 0f;
                        _toUgInvisibleObjects.ChangeScale(1f, 0.1f);
                        advance = true;
                    }
                    else
                    {
                        player.yawAngle = candidate;
                    }
                    break;
                }

                case 6:
                {
                    var hole = FieldManager.Instance.UG_Hole;
                    Vector3 scale = hole.transform.localScale;
                    float x = scale.x - 20f * time;
                    if (x <= 0f)
                    {
                        x = 0f;
                        _ugFromSeq = 100;
                    }
                    scale.x = x;
                    scale.y = x;
                    scale.z = x;
                    hole.transform.localScale = scale;
                    break;
                }

                case 100:
                {
                    SmartPoint.Components.Fader.fillColor = Color.black;
                    PlayerInputActive(false);

                    var hole = FieldManager.Instance.UG_Hole;
                    hole.transform.parent = player.transform;
                    hole.transform.SetLocalRotationEuler(_ugHoleRot);
                    hole.transform.SetLocalPositionY(0.1f);
                    hole.SetActive(false);

                    _toUgInvisibleObjects.Reset();
                    player.isLanding = true;
                    _updateDelegate = null;
                    break;
                }

                default:
                    // As the shipped game: the DIVE step is bumped, not this one.
                    _ugDiveSeq++;
                    break;
            }

            if (advance)
                _ugFromSeq++;
        }

        // Spec: Dpr.EvScript.EvDataManager.UG_GuruGuruHole
        private void UG_GuruGuruHole(float time)
        {
            float startYaw = EntityManager.activeFieldPlayer.yawAngle;
            EntityManager.activeFieldPlayer.isLanding = false;

            switch (_ugSeq)
            {
                case 0:
                {
                    var player = EntityManager.activeFieldPlayer;
                    Vector3 pos = player.worldPosition;
                    pos.y -= _fallSpd * global::PcPlatform.PcFrameClock.Frames;
                    pos.x = _ugEndPos.x;
                    pos.z = _ugEndPos.z;
                    player.worldPosition = pos;

                    if (player.worldPosition.y <= _ugEndPos.y)
                    {
                        player.worldPosition = _ugEndPos;
                        _ugSeq++;
                    }
                    break;
                }

                case 1:
                    if (startYaw >= 325f || startYaw <= 0f)
                    {
                        EntityManager.activeFieldPlayer.yawAngle = 0f;
                        _ugSeq++;
                        return;
                    }
                    break;

                case 2:
                    _ugSeq = 3;
                    return;

                default:
                {
                    var player = EntityManager.activeFieldPlayer;
                    GameManager.fieldCamera.Target = player.transform;
                    player.isLanding = true;
                    _updateDelegate = null;
                    PlayerWork.isPlayerInputActive = true;
                    return;
                }
            }

            // The spin. Not wrapped.
            EntityManager.activeFieldPlayer.yawAngle =
                startYaw + _fallRotSpd * global::PcPlatform.PcFrameClock.Frames;
        }

        // Spec: Dpr.EvScript.EvDataManager.CmdPlayerMoveGridCenter
        private bool CmdPlayerMoveGridCenter(global::EvData.Command data)
        {
            // Round 1 (B): the facing argument is evaluated on every call, before the state is looked at; only Init uses it.
            int facing = GetArgInt(data.Arg[1]);
            var player = EntityManager.activeFieldPlayer;

            switch (_talkStart)
            {
                case TalkState.Init:
                {
                    float yaw;
                    if (facing == 1)
                        yaw = 270f;
                    else if (facing == 2)
                        yaw = 0f;
                    else if (facing == 3)
                        yaw = 90f;
                    else
                        yaw = 180f;

                    _talkStart = TalkState.EndWait;
                    player.PlayWalk();
                    _moveGridCenterStart = player.transform.rotation;
                    _moveGridCenterEnd = Quaternion.Euler(0f, yaw, 0f);
                    _turnTime[0] = 0f;

                    Vector2 ground = new Vector2(player.worldPosition.x, player.worldPosition.z);
                    Vector2Int grid = player.gridPosition;
                    Vector2 centre = new Vector2(-grid.x, grid.y);
                    Vector2 dir = centre - ground;
                    dir.Normalize();
                    _playerMoveGridCenterAngle = dir;
                    return false;
                }

                case TalkState.EndWait:
                {
                    Vector2 ground = new Vector2(player.worldPosition.x, player.worldPosition.z);
                    Vector2Int grid = player.gridPosition;
                    Vector2 centre = new Vector2(-grid.x, grid.y);
                    Vector2 offset = centre - ground;
                    float sqrLength = offset.sqrMagnitude;

                    float step = 0.05f * global::PcPlatform.PcFrameClock.Frames;
                    float dx = Mathf.Clamp(offset.x, -step, step);
                    float dz = Mathf.Clamp(offset.y, -step, step);

                    Vector3 pos = player.worldPosition;
                    pos.x += dx;
                    pos.z += dz;
                    player.worldPosition = pos;

                    if (sqrLength >= 0.05f)
                    {
                        // Round 1 (A): atan2 in double, converted to float, then multiplied by Rad2Deg in single precision.
                        float radians = (float)Math.Atan2(_playerMoveGridCenterAngle.x, _playerMoveGridCenterAngle.y);
                        player.yawAngle = radians * Mathf.Rad2Deg;
                        return false;
                    }

                    _turnTime[0] += _deltatime;
                    float progress = _turnTime[0] / 0.1f;
                    player.yawAngle = Quaternion.Lerp(_moveGridCenterStart, _moveGridCenterEnd, progress).eulerAngles.y;
#if !SWITCH
                    // Ours: the turn ends only once this frame's clamped move reached the centre (shipped
                    // ended on the turn timer and could leave the player up to about 0.07 units off it). The turn's length twice
                    // over still ends it, so a stopped clock cannot hold the command.
                    bool centred = Mathf.Abs(offset.x) <= step && Mathf.Abs(offset.y) <= step;
                    if (progress > 1f && (centred || progress > 2f))
#else
                    if (progress > 1f)
#endif
                    {
                        player.GetAnimationPlayer().Play(0);
                        _turnTime[0] = 0f;
                        _talkStart = TalkState.Init;
                        return true;
                    }
                    return false;
                }

                default:
                    return false;
            }
        }

        // ---- Batch 2 ----

        // Spec: Dpr.EvScript.EvDataManager.PlayerFall
        public void PlayerFall(float deltaTime)
        {
            GameManager.fieldCamera.Target = Instanse._dummyPlayer.transform;

            _ugFallSpdCurrent += _fallDiveAcce * global::PcPlatform.PcFrameClock.Frames;

            var player = EntityManager.activeFieldPlayer;
            Vector3 pos = player.worldPosition;
            player.worldPosition = new Vector3(pos.x, pos.y - _ugFallSpdCurrent * deltaTime, pos.z);

            PlayerWork.isPlayerInputActive = false;
        }

        // Spec: Dpr.EvScript.EvDataManager.PlayerRising
        public void PlayerRising(float deltaTime)
        {
            GameManager.fieldCamera.Target = Instanse._dummyPlayer.transform;

            var player = EntityManager.activeFieldPlayer;
            player.isLanding = false;

            _ugFallSpdCurrent += _fallDiveAcce * global::PcPlatform.PcFrameClock.Frames;

            Vector3 pos = player.worldPosition;
            player.worldPosition = new Vector3(pos.x, pos.y + _ugFallSpdCurrent * deltaTime, pos.z);

            PlayerWork.isPlayerInputActive = false;
        }
    }
}
