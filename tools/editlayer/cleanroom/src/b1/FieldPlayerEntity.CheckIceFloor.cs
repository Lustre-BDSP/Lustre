// Clean-room implementation of FieldPlayerEntity.CheckIceFloor(float), written only from
// the clean-room batch 1 spec and its interface.
// Global namespace (as the interface states). Unity types fully qualified; game types with global::.

public partial class FieldPlayerEntity
{
    /// <summary>
    /// Decides whether the player starts sliding on an ice floor this frame. Returns true and stores the slide direction in
    /// <c>IceFloorDirection</c> when a slide must start.
    /// </summary>
    private bool CheckIceFloor(float deltaTime)
    {
        // Queue the current direction while the Pokétch is being controlled (even if we return false below).
        if (global::FieldPoketch.IsControlPoketch() && IceFloorDirtyNextDir == global::DIR.DIR_NOT)
        {
            IceFloorDirtyNextDir = GetDir();
        }

        // Only in the active sequence with player input enabled.
        if (currentSequence != global::FieldObjectEntity.SequenceID.Active || !global::PlayerWork.isPlayerInputActive)
        {
            return false;
        }

        // The cell the move leads into.
        UnityEngine.Vector2Int targetGrid = PositionToGrid(worldPosition + moveVector);

        // Not ice -> no slide (the height argument is ignored by the callee).
        if (!IsIceGrid(targetGrid, worldPosition.y))
        {
            return false;
        }

        // Slide direction.
        UnityEngine.Vector3 direction;
        if (IceFloorDirtyNextDir != global::DIR.DIR_NOT)
        {
            // Direction queued while using the Pokétch.
            global::DIR queued = IceFloorDirtyNextDir;
            IceFloorDirtyNextDir = global::DIR.DIR_NOT;
            switch (queued)
            {
                case global::DIR.DIR_UP:
                    direction = UnityEngine.Vector3.back;
                    break;
                case global::DIR.DIR_DOWN:
                    direction = UnityEngine.Vector3.forward;
                    break;
                case global::DIR.DIR_LEFT:
                    direction = UnityEngine.Vector3.right;
                    break;
                case global::DIR.DIR_RIGHT:
                    direction = UnityEngine.Vector3.left;
                    break;
                default:
                    return false;
            }

            UnityEngine.Vector3 centre = global::FieldObjectEntity.Vec2ToVec3Position(
                global::FieldObjectEntity.GridToPosition(targetGrid), worldPosition.y);
            if (global::CollisionUtility.CollideGround(centre + direction, 1.0f, global::Layer.Ground) > 0.1f)
            {
                return false;
            }
        }
        else if (targetGrid != gridPosition)
        {
            // The move crosses into another cell.
            UnityEngine.Vector2 diff = global::FieldObjectEntity.GridToPosition(targetGrid)
                                       - global::FieldObjectEntity.GridToPosition(gridPosition);
            float dz = (diff.x != 0f && diff.y != 0f) ? 0f : diff.y;
            direction = new UnityEngine.Vector3(diff.x, 0f, dz);
        }
        else
        {
            // Same cell.
            if (moveVector == UnityEngine.Vector3.zero)
            {
                return false;
            }

            direction = CalcIceMoveDirection(moveVector);
            if (UnityEngine.Vector3.Dot(InputMoveVector, direction) <= 0f)
            {
                return false;
            }
        }

        // Blocking test with the level-1 ice speed scaled by this frame's time.
        float speed = global::GameData.DataManager.FieldCommonParam[(int)global::FieldCommon.ParamIndx.IceFloorSpdLv1].param * deltaTime;
        if (CheckColIceFloor(direction, speed, out _))
        {
            return false;
        }

        // Store the full direction and start the slide.
        IceFloorDirection = direction;
        return true;
    }
}
