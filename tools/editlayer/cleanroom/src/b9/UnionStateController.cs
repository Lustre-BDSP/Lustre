// Clean-room implementation of ReciveMatchWaitListData(NetDataStandbyWaitListData) and SendStandbyPlayerData(int), written only
// from the clean-room batch 9 spec and its interface.

public partial class UnionStateController
{
    /// <summary>Adds every received waiting player to the wait list and, while waiting for a multi match, moves the flow on.</summary>
    public void ReciveMatchWaitListData(global::Dpr.NetworkUtils.NetDataStandbyWaitListData data)
    {
        global::Dpr.NetworkUtils.StandbyData[] standbyDataList = data.data.standbyDataList;
        if (standbyDataList == null)
        {
            return;
        }

        int fromStationIndex = data.FromStationIndex;

        for (int i = 0; i < standbyDataList.Length; i++)
        {
            global::Dpr.NetworkUtils.StandbyData standby = standbyDataList[i];
            if (standby.isAddPlayer == 0)
            {
                continue;
            }

            // The received hostIndex is ignored (shipped); hostStationIndex stays 0.
            global::Dpr.BattleMatching.UnionMatchWaitData waitData = new global::Dpr.BattleMatching.UnionMatchWaitData();
            waitData.myStationIndex = standby.myIndex;
            waitData.langId = (global::Dpr.Message.MessageEnumData.MsgLangId)standby.langId;
            if (global::Dpr.NetworkUtils.NetworkManager.Instance.IsGamerActive(waitData.myStationIndex))
            {
                waitData.playerName = global::Dpr.NetworkUtils.NetworkManager.GetGamerData(waitData.myStationIndex).gamerName;
            }

            // The AddMatchWait logic (append, no duplicate check; a null list throws here, shipped).
            AddMatchWait(waitData);
        }

        if (isMultiMatchWait)
        {
            global::OpcState.OnlineState targetState = global::UnionWork.GetTargetOpcState();
            if (targetState == global::OpcState.OnlineState.RECRUITMENT_RECORD)
            {
                systemController.SetOnlinePlayerSelectState(global::OpcState.OnlineState.RECRUITMENT_RECORD);
                systemController.SetFadeAfterSelectState(global::OpcState.OnlineState.RECRUITMENT_RECORD);
                transitionController.StartFadeOut();
                SendAddStanbyPlayer();
            }
            else if (targetState == global::OpcState.OnlineState.RECRUITMENT_BATTLE)
            {
                global::Dpr.NetworkUtils.BattleModeID battleMode = global::UnionWork.GetBattleMode();
                ShowBattleJoinYesNoMenu(fromStationIndex);
                ShowBattleStateWindow(unionMatchWaitDataList, battleMode);
            }
        }

        if (transitionController != null && unionMatchWaitDataList != null)
        {
            transitionController.SetStanbyWaitDataList(unionMatchWaitDataList);
        }
    }

    /// <summary>Sends the player's records and TV topics to one other station in the Union Room.</summary>
    private void SendRecodeData(global::DPData.RECORD recodeData, int targetStationIndex)
    {
        var packet = new global::Dpr.NetworkUtils.NetDataRecodeData();
        packet.data.myVersion = (byte)global::PlayerWork.cassetVersion;
        packet.data.randomSeed = global::PlayerWork.RandomGroup.group[(int)global::DPData.RANDOMGROUP.RANDOMGROUP_MINE];
        packet.data.recodeData = recodeData;
        CopyTvTopics(global::TvWork.CreateRecordData(), ref packet.data);

        packet.SendReliableData(targetStationIndex);
    }

    // A topic the player has nothing for is null. Its flag stays 0, which tells the receiver to skip it.
    private static void CopyTvTopics(global::TvWork.RecordData topics, ref global::Dpr.NetworkUtils.NetRecodeData data)
    {
        if (topics.BallDecoration is { } ballDecoration)
        {
            data.BallDecorationIsNotEmpty = 1;
            data.BallDecorationBranchData = ballDecoration.BranchData;
            data.Trainer = ballDecoration.Trainer;
        }

        if (topics.Fashion is { } fashion)
        {
            data.FashionIsNotEmpty = 1;
            data.FashionBranchData = fashion.BranchData;
            data.FashionPlayerName = fashion.PlayerName;
            data.PlaceNo = fashion.PlaceNo;
            data.Style = fashion.Style;
        }

        if (topics.Kasekihori is { } kasekihori)
        {
            data.KasekihoriIsNotEmpty = 1;
            data.KasekihoriBranchData = kasekihori.BranchData;
            data.KasekihoriPlayerName = kasekihori.PlayerName;
            data.ItemNo = kasekihori.ItemNo;
        }

        if (topics.Personality is { } personality)
        {
            data.PersonalityIsNotEmpty = 1;
            data.PersonalityBranchData = personality.BranchData;
            data.PersonalityPlayerName = personality.PlayerName;
        }

        if (topics.Statue is { } statue)
        {
            data.StatueIsNotEmpty = 1;
            data.StatueBranchData = statue.BranchData;
            data.StatuePlayerName = statue.PlayerName;
            data.StatueCount = statue.StatueCount;
        }
    }

    /// <summary>Sends the current multi-battle wait list (fixed 5 entries) to one station.</summary>
    private void SendStandbyPlayerData(int stationIndex)
    {
        global::System.Collections.Generic.List<global::Dpr.BattleMatching.UnionMatchWaitData> waitList = unionMatchWaitDataList;
        if (waitList == null)
        {
            return;
        }

        global::Dpr.NetworkUtils.NetDataStandbyWaitListData packet = new global::Dpr.NetworkUtils.NetDataStandbyWaitListData();
        global::Dpr.NetworkUtils.StandbyData[] standbyDataList = new global::Dpr.NetworkUtils.StandbyData[5]; // matchMemberMax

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

        packet.data.standbyDataList = standbyDataList;
        packet.SendReliableData(stationIndex);
    }
}
