// Clean-room implementation of FieldManager.ZoneChangeSetZenmetu(ZoneID), written only from
// the clean-room batch 1 spec and its interface.
// Global namespace (as the interface states). Game types are written with global:: so no member name can capture them.

public partial class FieldManager
{
    /// <summary>
    /// Records the whiteout return point of <paramref name="transition"/> in the save data when the zenmetu table has a row for it.
    /// </summary>
    public void ZoneChangeSetZenmetu(global::ZoneID transition)
    {
        // The table and its array are re-read through the static field on every step (no caching).
        for (int i = 0; i < global::GameData.DataManager.ZenmetuZone.data.Length; i++)
        {
            global::XLSXContent.ZenmetuZone.Sheetdata row = global::GameData.DataManager.ZenmetuZone.data[i];
            if (row.zoneID == transition)
            {
                // Copy of the whole struct; only worpPoint.zenmetu's five fields change.
                global::DPData.PLAYER_SAVE_DATA saveData = global::PlayerWork.PlayerSaveData;
                saveData.worpPoint.zenmetu.zoneID = (int)transition;
                saveData.worpPoint.zenmetu.posX = (float)row.gridX;
                saveData.worpPoint.zenmetu.posY = (float)row.height;
                saveData.worpPoint.zenmetu.posZ = (float)row.gridZ;
                saveData.worpPoint.zenmetu.dir = row.dir;
                global::PlayerWork.PlayerSaveData = saveData;
                return;
            }
        }
    }
}
