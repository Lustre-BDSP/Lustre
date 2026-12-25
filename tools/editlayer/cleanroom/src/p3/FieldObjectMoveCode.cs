// Clean-room implementation (pilot 3, batch 1) - written from pilot3/interface + pilot3/specs only.
using UnityEngine;

public partial class FieldObjectMoveCode
{
    // The shipped per-frame axis speed 0.13333334 (4 / 30) is kept as a literal inside the methods so no new
    // member is added to the host class.

    // Spec: FieldObjectMoveCode.MoveCodeUpdate
    public void MoveCodeUpdate(float time, ref Vector3 pWorld, ref Vector2Int pGrid, bool isrun)
    {
        if (!Entity.gameObject.activeInHierarchy)
            return;
        if (MoveCode == MV_DMY)
            return;
        if (_moveProc == null)
            return;
        if (SmartPoint.Components.Fader.isBusy)
            return;

        playerPosition = pWorld;
        playerGridPosition = pGrid;
        isPlayerRun = isrun;

        if (FieldConnector.IsSetupOperationRunning)
            return;
        if (Entity.IsBusyRouteMove)
            return;
        if (MvState == MV_STATE.Encount || MvState == MV_STATE.Stop || MvState == MV_STATE.TrainerStop)
        {
            Entity.moveVector = Vector3.zero;
            return;
        }

        float frames = global::PcPlatform.PcFrameClock.Frames;
        float step = 0.13333334f * frames;

        // Goal check.
        _mvParam.isGoalPos = false;
        {
            Vector3 world = Entity.worldPosition;
            float distZ = Mathf.Abs(Mathf.Floor((_mvParam.goalPos.z - world.z) * 100f) * 0.01f);
            float distX = Mathf.Abs(Mathf.Floor((_mvParam.goalPos.x - world.x) * 100f) * 0.01f);
            if (_mvParam.goalDir == DIR.DIR_NOT && distZ < step && distX < step && IsWaitEnd())
            {
                _mvParam.isGoalPos = true;
                if (_mvParam.walkCountStart)
                {
                    _subWork.walk_count += 1;
                    _mvParam.walkCountStart = false;
                }
                if (IsSubProcActive() && SubStart())
                    _isSubProc = true;
            }
        }

        // Procedure.
        if (!_isSubProc)
        {
            _moveProc.UpdateProc(time);
        }
        else if (!SubUpdate())
        {
            _isSubProc = false;
        }

        // Movement decision.
        bool moving = false;
        if (_mvParam.waitTime <= _mvParam.endWait)
        {
            _mvParam.waitTime += time;
        }
        else if (_mvParam.goalDir != DIR.DIR_NOT)
        {
            _isEyeHitStop = true;
            if (UpdateAngle(GetDirAngle(_mvParam.goalDir), 30f, _mvParam.isZeroFrameAngle))
            {
                moving = true;
            }
            else
            {
                _isEyeHitStop = false;
                _mvParam.goalDir = DIR.DIR_NOT;
            }
        }
        else
        {
            Entity.moveVector = Vector3.zero;

            Vector3 world = Entity.worldPosition;
            float moveX = Mathf.Floor((_mvParam.goalPos.x - world.x) * 100f) * 0.01f;
            float moveZ = Mathf.Floor((_mvParam.goalPos.z - world.z) * 100f) * 0.01f;
            if (moveX > -step && moveX < step)
                moveX = 0f;
            if (moveZ > -step && moveZ < step)
                moveZ = 0f;

            DIR dir = _mvParam.object_hit ? (DIR)_mvParam.object_hit_move_dir : DIR.DIR_NOT;
            if (dir == DIR.DIR_NOT)
            {
                if (moveX < 0f)
                    dir = DIR.DIR_RIGHT;
                else if (moveX > 0f)
                    dir = DIR.DIR_LEFT;
                else if (moveZ < 0f)
                    dir = DIR.DIR_UP;
                else if (moveZ > 0f)
                    dir = DIR.DIR_DOWN;
            }
            int angle = GetDirAngle(dir);

            if (_mvParam.krkr_start)
            {
                Entity.yawAngle += 22.5f * frames;
                if (Entity.yawAngle > 360f)
                    Entity.yawAngle -= 360f;
            }

            if (dir == DIR.DIR_NOT || Entity.yawAngle == angle || _mvParam.krkr_start)
            {
                _isEyeHitStop = false;
            }
            else
            {
                moving = UpdateAngle(angle, 30f, _mvParam.isZeroFrameAngle);
                _isEyeHitStop = true;
            }

            if (moveX != 0f)
            {
                Entity.moveVector.x = Mathf.Clamp(moveX, -step, step);
                moving = true;
            }
            else if (moveZ != 0f)
            {
                Entity.moveVector.z = Mathf.Clamp(moveZ, -step, step);
                moving = true;
            }

            if (_mvParam._isForceWalkAnime)
            {
                moving = true;
                _mvParam._isForceWalkAnime = false;
            }
        }

        if (PlayerGridDistance < 300)
            MoveCodeUpdateAfter(moving, time);
    }

    // Spec: FieldObjectMoveCode.PlayerApproach
    public bool PlayerApproach(float time)
    {
        if (IsForceEyeHit)
        {
            IsForceEyeHit = false;
            return true;
        }

        Vector2 my = new Vector2(Entity.worldPosition.x, Entity.worldPosition.z);
        playerPosition = EntityManager.activeFieldPlayer.worldPosition;
        MoveCode = MV_DMY;

        float frames = global::PcPlatform.PcFrameClock.Frames;
        float step = 0.13333334f * frames;

        // "Face the player": flat look rotation from the entity's current world position to the player position.
        void FacePlayer()
        {
            Vector3 world = Entity.worldPosition;
            Vector3 look = new Vector3(playerPosition.x - world.x, 0f, playerPosition.z - world.z).normalized;
            Entity.yawAngle = Quaternion.LookRotation(look).eulerAngles.y;
        }

        if (BaseMoveCode == MV_TR_PAIR)
        {
            FieldObjectMoveCode partner = Dpr.EvScript.EvDataManager.Instanse.FieldObjectMoveCodes[_mvParam.tbl_no];
            FieldObjectEntity partnerEntity = partner.Entity;

            if (partnerEntity.logcount < 2)
            {
                FacePlayer();
                MoveCodeUpdateAfter(false, time);
                return true;
            }

            Vector3 target = partnerEntity.logPosition[1];
            Entity.moveVector = Vector3.zero;

            float moveX = target.x - my.x;
            float moveZ = target.z - my.y;
            float playerX = playerPosition.x - my.x;
            float playerZ = playerPosition.z - my.y;

            if (Mathf.Abs(playerZ - moveZ) <= 1f)
            {
                float limit = playerX > 0f ? Mathf.Max(0f, playerX - 1f) : Mathf.Min(0f, playerX + 1f);
                if (moveX * limit >= 0f && Mathf.Abs(limit) < Mathf.Abs(moveX))
                    moveX = limit;
            }
            if (Mathf.Abs(playerX - moveX) <= 1f)
            {
                float limit = playerZ > 0f ? Mathf.Max(0f, playerZ - 1f) : Mathf.Min(0f, playerZ + 1f);
                if (moveZ * limit >= 0f && Mathf.Abs(limit) < Mathf.Abs(moveZ))
                    moveZ = limit;
            }

            if (moveX > -0.001f && moveX < 0.001f)
                moveX = 0f;
            if (moveZ > -0.001f && moveZ < 0.001f)
                moveZ = 0f;

            bool hasTurn = true;
            float angle = 0f;
            if (moveX < 0f)
                angle = 270f;
            else if (moveX > 0f)
                angle = 90f;
            else if (moveZ < 0f)
                angle = 180f;
            else if (moveZ > 0f)
                angle = 0f;
            else
                hasTurn = false;

            bool moving = false;
            if (hasTurn && Entity.yawAngle != angle && !_mvParam.krkr_start)
                moving = UpdateAngle(angle, 22.5f, _mvParam.isZeroFrameAngle);

            if (moveX != 0f)
            {
                Entity.moveVector.x = Mathf.Clamp(moveX, -step, step);
                MoveCodeUpdateAfter(true, time);
                return false;
            }
            if (moveZ != 0f)
            {
                Entity.moveVector.z = Mathf.Clamp(moveZ, -step, step);
                MoveCodeUpdateAfter(true, time);
                return false;
            }

            FacePlayer();
            MoveCodeUpdateAfter(moving, time);
            return true;
        }

        DIR lookDir = (DIR)_hitData.dir;
        bool walk = false;

        if (_hitData.seqNo == 0)
        {
            float yaw = Entity.yawAngle;
            switch (lookDir)
            {
                case DIR.DIR_UP: yaw = 180f; break;
                case DIR.DIR_DOWN: yaw = 0f; break;
                case DIR.DIR_LEFT: yaw = 90f; break;
                case DIR.DIR_RIGHT: yaw = 270f; break;
            }
            Entity.SetYawAngleDirect(yaw);

            Vector2 end = new Vector2(playerPosition.x, playerPosition.z);
            bool close = false;
            switch (lookDir)
            {
                case DIR.DIR_UP:
                    end = new Vector2(my.x, playerPosition.z + 1f);
                    close = my.y - 1.5f <= playerPosition.z;
                    break;
                case DIR.DIR_DOWN:
                    end = new Vector2(my.x, playerPosition.z - 1f);
                    close = my.y + 1.5f >= playerPosition.z;
                    break;
                case DIR.DIR_LEFT:
                    end = new Vector2(playerPosition.x - 1f, my.y);
                    close = my.x + 1.5f >= playerPosition.x;
                    break;
                case DIR.DIR_RIGHT:
                    end = new Vector2(playerPosition.x + 1f, my.y);
                    close = my.x - 1.5f <= playerPosition.x;
                    break;
            }
            _hitData.endpos = end;
            _hitData.seqNo = 1;

            if (close)
            {
                FacePlayer();
                _hitData.seqNo = 2;
            }
            else
            {
                walk = true;
            }
        }
        else if (_hitData.seqNo == 1)
        {
            walk = true;
        }

        if (walk)
        {
            Vector3 move = Vector3.zero;
            Vector2 moved = my;
            bool arrived = false;
            switch (lookDir)
            {
                case DIR.DIR_UP:
                    move.z = -step;
                    moved.y += move.z;
                    arrived = moved.y - 1f <= playerPosition.z;
                    break;
                case DIR.DIR_DOWN:
                    move.z = step;
                    moved.y += move.z;
                    arrived = moved.y + 1f >= playerPosition.z;
                    break;
                case DIR.DIR_LEFT:
                    move.x = step;
                    moved.x += move.x;
                    arrived = moved.x + 1f >= playerPosition.x;
                    break;
                case DIR.DIR_RIGHT:
                    move.x = -step;
                    moved.x += move.x;
                    arrived = moved.x - 1f <= playerPosition.x;
                    break;
            }

            if (arrived)
            {
                Vector3 world = Entity.worldPosition;
                world.x = _hitData.endpos.x;
                world.z = _hitData.endpos.y;
                Entity.worldPosition = world;
                FacePlayer();
                _hitData.seqNo += 1;
            }
            else
            {
                var player = EntityManager.activeFieldPlayer;
                Vector3 toTrainer = new Vector3(moved.x - playerPosition.x, 0f, moved.y - playerPosition.z).normalized;
                float targetYaw = Quaternion.LookRotation(toTrainer).eulerAngles.y;
                float fraction = 1f - Mathf.Pow(0.5f, frames);
                player.yawAngle += (targetYaw - player.yawAngle) * fraction;

                Entity.moveVector = move;
                MoveCodeUpdateAfter(true, time);
            }
        }

        if (_hitData.seqNo == 2)
        {
            MoveCodeUpdateAfter(false, time);
            return true;
        }
        return false;
    }

    // ---- Batch 4 ----

    // Spec: FieldObjectMoveCode.UpdateAngle
    private bool UpdateAngle(float dir, float anglespd, bool zeroframe = false)
    {
        if (zeroframe)
        {
            Entity.yawAngle = dir;
            return false;
        }

        float diff = dir - Entity.yawAngle;
        if (diff < 0f)
            diff += 360f;
        diff %= 360f;
        if (diff > 180f)
            diff -= 360f;

        float step = anglespd * global::PcPlatform.PcFrameClock.Frames;
        float turn = Mathf.Clamp(diff, -step, step);
        Entity.yawAngle += turn;

        float cut = Mathf.Floor(Entity.yawAngle * 100f) * 0.01f;
        if (!Mathf.Approximately(cut, dir))
            return true;

        Entity.yawAngle = dir;
        return false;
    }
}
