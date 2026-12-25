using UnityEngine;

public partial class FieldPlayerEntity
{
    private bool CorrectionRotate(float angle)
    {
        float diff = angle - yawAngle;
        if (diff < 0f)
        {
            diff = diff + 360f;
        }
        if (diff > 180f)
        {
            diff = diff - 360f;
        }

        float r = diff % 360f;
        float s30 = r * 0.4f; // shipped per-30 Hz-frame step, also the snap test

        float frames = global::PcPlatform.PcFrameClock.Frames;
        float step;
        if (frames == 1f)
        {
            step = s30;
        }
        else
        {
            float fraction = 1f - Mathf.Pow(0.6f, frames);
            step = r * fraction;
        }

        if (s30 * s30 < 0.01f)
        {
            yawAngle = angle;
        }
        else
        {
            yawAngle = yawAngle + step;
        }

        return yawAngle == angle;
    }

    private void BicycleDecelerate(float deltatime)
    {
        _bicAccelerationTime = 0f;

        if (_bicOldAcceleration <= 0f)
        {
            return;
        }

        if (!PlayerWork.IsFormBicycle())
        {
            _bicOldAcceleration = 0f;
            return;
        }

        float stopSpeed = PlayerWork.bicycleGear
            ? global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.BicStopSpd_High].param
            : global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.BicStopSpd_Low].param;

        float t = _bicDecelerateTime;
        float frames = global::PcPlatform.PcFrameClock.Frames; // ours: shipped step per 30 Hz frame
        float newSpeed = _bicOldAcceleration + ((stopSpeed * t) * 30f) * frames;
        _bicOldAcceleration = newSpeed <= 0f ? 0f : newSpeed;

        _bicDecelerateTime = System.Math.Min(t + deltatime, 10f);

        Vector3 forward = transform.forward;
        float radian = (float)System.Math.Atan2((double)forward.x, (double)forward.z);
        Vector3 direction = new Vector3((float)System.Math.Sin(radian), 0f, (float)System.Math.Cos(radian));

        Vector2Int grid = PositionToGrid(worldPosition + direction * 0.5f);
        int code;
        int stop;
        GameManager.GetAttribute(grid, out code, out stop);

        Vector3 jumpvector;
        if (CanEntryAttributeBycJump(code, stop, direction, out jumpvector) && IsBicJumpObjectEntity(ref grid, jumpvector.x))
        {
            if (jumpvector.x == -1f)
            {
                yawAngle = 270f;
            }
            if (jumpvector.x == 1f)
            {
                yawAngle = 90f;
            }

            Vector2 p = GridToPosition(grid);
            Vector3 target = new Vector3(p.x, Height, p.y) + jumpvector * (PlayerWork.bicycleGear ? 3f : 1f);
            _bicJump.SetUp(transform.position, target, PlayerWork.bicycleGear);

            PlayRun();
            StopBicycleDecelerate();
            nextSequence = SequenceID.BicycleJump;
            return;
        }

        bool jump;
        float dotAngle;
        moveVector = CollisionUtility.CollideObstacle(worldPosition, 0.4f, direction, (_bicOldAcceleration * 0.3f) * deltatime,
            out jump, out isExtruded, out dotAngle, Layer.Obstacle | Layer.Jump, 0.99f);

        if (jump || isExtruded)
        {
            moveVector = Vector3.zero;
            _bicOldAcceleration = 0f;
            return;
        }

        Vector3 outVelocity;
        if (global::Dpr.FieldGridCollision.CheckGriCollisionMoveEntity(out outVelocity, worldPosition, moveVector, 0.4f, CheckGridCollision)
            != global::Dpr.FieldGridCollision.GridCollisionType.None)
        {
            moveVector = Vector3.zero;
            _bicOldAcceleration = 0f;
            isExtruded = true;
        }
    }

    private float GetMoveSpeed(bool isDash, float deltatime, bool gear, bool colHit, bool isdebug)
    {
        _bicDecelerateTime = 0f;

        float speed;
        if (!PlayerWork.IsFormBicycle() || colHit)
        {
            speed = isDash
                ? global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.DashSpd].param
                : global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.WalkSpd].param;
        }
        else
        {
            float maxSpeed = global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.Gear3].param;
            var accel = global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.Gear3Accel];
            if (gear)
            {
                maxSpeed = global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.Gear4].param;
                accel = global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.Gear4Accel];
            }

            float a = _bicAccelerationTime;
            float frames = global::PcPlatform.PcFrameClock.Frames; // ours: shipped step per 30 Hz frame
            float acceleration = _bicOldAcceleration + ((accel.param * a) * 30f) * frames;
            if (acceleration >= maxSpeed / 0.3f)
            {
                _isBicMaxSpeed = true;
                acceleration = maxSpeed / 0.3f;
            }
            _bicAccelerationTime = System.Math.Min(a + deltatime, 10f);
            _bicOldAcceleration = acceleration;
            speed = acceleration * 0.3f;
        }

        int code;
        int stop;
        GameManager.GetAttribute(gridPosition, out code, out stop);

        float rate;
        if (AttributeID.MATR_IsShallowSnow(code))
        {
            rate = global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.SnowLv1_MoveSpdRate].param;
        }
        else if (AttributeID.MATR_IsSnowDeep(code))
        {
            rate = global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.SnowLv2_MoveSpdRate].param;
        }
        else if (AttributeID.MATR_IsSnowDeepMost(code))
        {
            rate = global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.SnowLv3_MoveSpdRate].param;
        }
        else if (AttributeID.MATR_IsSwamp(code) || AttributeID.MATR_IsSwampGrass(code))
        {
            rate = global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.Swamp_MoveSpdRate].param;
        }
        else if (AttributeID.MATR_IsLongGrass(code))
        {
            rate = global::GameData.DataManager.FieldCommonParam[(int)FieldCommon.ParamIndx.LongGrass_MoveSpdRate].param;
        }
        else if (code == AttributeID.MATTER_TENKAI)
        {
            float kaidanSpd = global::GameData.DataManager.GetFieldCommonParam(FieldCommon.ParamIndx.Tenkai_KaidanSpd);
            float spdL = global::GameData.DataManager.GetFieldCommonParam(FieldCommon.ParamIndx.Tenkai_KaidanHeightSpd_L);
            float spdH = global::GameData.DataManager.GetFieldCommonParam(FieldCommon.ParamIndx.Tenkai_KaidanHeightSpd_H);
            float hH = global::GameData.DataManager.GetFieldCommonParam(FieldCommon.ParamIndx.Tenkai_KaidanHeight_H);

            float h = Height;
            float t;
            if (h >= hH * 0.5f)
            {
                t = (1f / spdH) * (hH - Height);
            }
            else
            {
                t = (1f / spdL) * h;
            }

            float c;
            if (t > 1f)
            {
                c = 1f;
            }
            else if (t < 0f)
            {
                c = 0f;
            }
            else
            {
                c = t;
            }

            rate = 1f - (1f - kaidanSpd) * c;
            TenkaiWwise();
        }
        else
        {
            rate = 1f;
        }

        return speed * rate;
    }
}
