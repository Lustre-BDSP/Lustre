// Clean-room implementation (pilot 2). Written from specs/Dpr.EvScript.EvDataManager.CreateWarpEntity.spec.md,
// specs/Dpr.EvScript.EvDataManager.WarpUpdateEnd.spec.md and interface/Dpr.EvScript.EvDataManager.interface.md only.
using System;
using UnityEngine;

namespace Dpr.EvScript
{
    public partial class EvDataManager
    {
        private FieldEventDoorEntity CreateWarpEntity(XLSXContent.MapWarp.SheetData data, int[] index, Vector2 size, int[] locator)
        {
            string objectName = _areaID.ToString() + "_W" + index[0].ToString("D2");
            GameObject go = new GameObject(objectName);
            FieldEventDoorEntity entity = go.AddComponent<FieldEventDoorEntity>();
            entity.transform.SetParent(_warpRoot.transform);
            entity.transform.localPosition = new Vector3(-data.Position.x, data.Position.y, data.Position.z);

            // Event parameters.
            entity.EventParams.IsContact = false;
            entity.EventParams.Type = EntityType.Warp;
            entity.mdIndexArray = index;
            entity.entityEname = go.name;

            // Trigger box.
            float width = size.x > 0f ? size.x : 1f;
            float depth = size.y > 0f ? size.y : 1f;
            entity.shapeType = FieldEventEntity.ShapeType.Box;
            entity.size = new Vector2(width, depth);
            float offsetX = width < 1f ? -(width * 0.5f) : -0.5f;
            float offsetY = depth < 1f ? depth * 0.5f : depth - 0.5f;
            entity.offset = new Vector2(offsetX, offsetY);

            // Start direction.
            switch (data.InputDir)
            {
                case 0: entity.startVectol = FieldDoor.StartVectol.Up; break;
                case 1: entity.startVectol = FieldDoor.StartVectol.Left; break;
                case 2: entity.startVectol = FieldDoor.StartVectol.Down; break;
                case 3: entity.startVectol = FieldDoor.StartVectol.Right; break;
                case 4: entity.startVectol = FieldDoor.StartVectol.All; break;
                default: break; // keep the entity's default
            }

            // Destination zone (ours: Spear Pillar follows the version played).
            ZoneID warpZone = data.WarpZone;
            if (!global::PcPlatform.PcConfig.IsShiningPearl)
            {
                if (warpZone == ZoneID.D05R0115)
                    warpZone = ZoneID.D05R0114;
            }
            else
            {
                if (warpZone == ZoneID.D05R0114)
                    warpZone = ZoneID.D05R0115;
            }
            entity.transitionZone = warpZone;

            entity.locatorIndex = data.WarpIndex;
            entity.locatorArray = locator;
            entity.callLabel = data.ScriptLabel;
            entity.exitLabel = data.ExitLabel;
            entity.connectionName = data.ConnectionName;

            // Nudge the offset one cell outward along the start direction.
            Vector2 offset = entity.offset;
            switch (entity.startVectol)
            {
                case FieldDoor.StartVectol.Up: offset.y -= 1f; break;
                case FieldDoor.StartVectol.Down: offset.y += 1f; break;
                case FieldDoor.StartVectol.Left: offset.x -= 1f; break;
                case FieldDoor.StartVectol.Right: offset.x += 1f; break;
                default: break;
            }
            entity.offset = offset;

            return entity;
        }

        private void WarpUpdateEnd()
        {
            FieldEventDoorEntity door = _worpEventData.Entity;

            // Exit label and link name.
            PlayerWork.FieldWorpLabel = door.exitLabel == FieldDoor.ExitLabel.none ? string.Empty : door.exitLabel.ToString();
            PlayerWork.FieldWorpLinkName = door.connectionName;

            // Which cell of a wide door the player uses.
            Vector3 doorPos = door.worldPosition;
            Vector3 playerPos = EntityManager.activeFieldPlayer.worldPosition;
            bool alongDepth = door.size.x < door.size.y;
            int cellCount = (int)(alongDepth ? door.size.y : door.size.x);
            float doorCoord = alongDepth ? Math.Abs(doorPos.z) : Math.Abs(doorPos.x);
            float playerCoord = alongDepth ? Math.Abs(playerPos.z) : Math.Abs(playerPos.x);
            int cell = 0;
            for (int i = 0; i < cellCount; i++)
            {
                if (doorCoord + i <= playerCoord && playerCoord < doorCoord + i + 1)
                {
                    cell = i;
                    break;
                }
            }

            // Destination zone (ours: Spear Pillar swap).
            ZoneID destZone = door.transitionZone;
            if (!global::PcPlatform.PcConfig.IsShiningPearl)
            {
                if (destZone == ZoneID.D05R0115)
                    destZone = ZoneID.D05R0114;
            }
            else
            {
                if (destZone == ZoneID.D05R0114)
                    destZone = ZoneID.D05R0115;
            }

            // Destination locator.
            int[] locators = door.locatorArray;
            int locatorIndex;
            if (locators != null && locators.Length > 0 && cell < locators.Length)
            {
                FieldManager.Instance.ResetSaveZoneBgm();
                locatorIndex = locators[cell];
            }
            else
            {
                FieldManager.Instance.ResetSaveZoneBgm();
                locatorIndex = door.locatorIndex;
            }
            PlayerWork.SetTransitionZone(destZone, locatorIndex);

            // Return points.
            ZoneID currentZone = FieldManager.Instance.zoneID;
            if (ZoneWork.IsPokecen(destZone) && !ZoneWork.IsPokecen(currentZone))
            {
                DPData.PLAYER_SAVE_DATA saveData = PlayerWork.PlayerSaveData;
                saveData.worpPoint.teleport.zoneID = (int)currentZone;
                saveData.worpPoint.teleport.dir = door.locatorIndex;
                PlayerWork.PlayerSaveData = saveData;
            }
            else if (ZoneWork.IsDungeon(destZone) && !ZoneWork.IsDungeon(currentZone))
            {
                DPData.PLAYER_SAVE_DATA saveData = PlayerWork.PlayerSaveData;
                float playerX = Mathf.Round(playerPos.x);
                float playerZ = Mathf.Round(playerPos.z);
                float doorX = Mathf.Round(doorPos.x);
                float doorZ = Mathf.Round(doorPos.z);
                float x;
                float z;
                int dir;
                switch (door.startVectol)
                {
                    case FieldDoor.StartVectol.Up: x = playerX; z = doorZ; dir = 1; break;
                    case FieldDoor.StartVectol.Left: x = doorX; z = playerZ; dir = 3; break;
                    case FieldDoor.StartVectol.Right: x = doorX; z = playerZ; dir = 2; break;
                    default: x = playerX; z = doorZ; dir = 0; break;
                }
                DPData.LOCATION_WORK escape = new DPData.LOCATION_WORK();
                escape.zoneID = (int)currentZone;
                escape.posX = -x;
                escape.posY = doorPos.y;
                escape.posZ = z;
                escape.dir = dir;
                saveData.worpPoint.ananuke = escape;
                PlayerWork.PlayerSaveData = saveData;
            }

            // Next step.
            if (destZone == FieldManager.Instance.zoneID)
            {
                _isEqZoneWorp = true;
                _updateDelegate = EqualZoneWarp;
            }
            else
            {
                _updateDelegate = null;
            }

            // Clear the warp state.
            _worpEventData.Entity = null;
            _worpEventData.State = 0;
            _worpEventData.Time = 0f;
        }
    }
}
