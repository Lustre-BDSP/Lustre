// Clean-room implementation of UnionRoomManager.SendStandbyPlayerData(int), written only from
// the clean-room batch 9 spec and its interface.

public partial class UnionRoomManager
{
    /// <summary>Sends the state controller's multi-battle wait list (fixed 5 entries) to the requesting station.</summary>
    private void SendStandbyPlayerData(int stationIndex)
    {
        if (stateController == null || stateController.unionMatchWaitDataList == null)
        {
            return;
        }

        global::System.Collections.Generic.List<global::Dpr.BattleMatching.UnionMatchWaitData> waitList = stateController.unionMatchWaitDataList;
        global::Dpr.NetworkUtils.NetDataStandbyWaitListData packet = new global::Dpr.NetworkUtils.NetDataStandbyWaitListData();

        // The array is stored in the packet BEFORE the walk (unlike UnionStateController's version).
        global::Dpr.NetworkUtils.StandbyData[] standbyDataList = new global::Dpr.NetworkUtils.StandbyData[5];
        packet.data.standbyDataList = standbyDataList;

        // Same position as the wait entry, no compaction; a sixth non-null entry throws (shipped).
        for (int i = 0; i < waitList.Count; i++)
        {
            global::Dpr.BattleMatching.UnionMatchWaitData waitData = waitList[i];
            if (waitData == null)
            {
                continue;
            }

            standbyDataList[i].isAddPlayer = 1;
            standbyDataList[i].myIndex = unchecked((byte)waitData.myStationIndex);
            standbyDataList[i].langId = unchecked((byte)waitData.langId);
            standbyDataList[i].hostIndex = 0; // never filled (shipped)
        }

        packet.SendReliableData(stationIndex);
    }
}
