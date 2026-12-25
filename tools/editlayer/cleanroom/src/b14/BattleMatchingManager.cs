// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of BattleMatchingManager.ReceiveData(INetData), written only from
// the clean-room batch 14 spec and its interface (BattleMatchingManager, INetData, ANetData,
// the fifteen message classes, BattleMatchingWork).
// Round 2: CheckReceivedPacket() added from the clean-room batch 14 spec.
// OURS: the PC-only (#if !SWITCH) Unity console line in the dispatch path (our uDPR port multiplayer diagnostics).
// OURS (security): the parked-queue cap of 256 in ReceiveData and the bounded replay in CheckReceivedPacket.

public partial class BattleMatchingManager
{
    /// <summary>Parks a received matching message while the manager starts up, otherwise hands it to its handler.</summary>
    public void ReceiveData(global::Dpr.NetworkUtils.INetData netData)
    {
        // OURS (security): the parked queue holds at most this many messages (a constant of the method, no new member).
        const int ParkedQueueCap = 256;

        // Parks a copy of the message for CheckReceivedPacket (both parking paths).
        void Park()
        {
            global::Dpr.BattleMatching.BattleMatchingWork.EmitLog(string.Format(global::PcPlatform.PcGameText.Lit(3225), netData));

            // OURS (security): queue full -> drop the message (no copy taken, nothing queued).
            if (_loadingRecieveData.Count >= ParkedQueueCap)
            {
#if !SWITCH
                global::UnityEngine.Debug.LogWarning("[BattleMatching] parked queue full, dropped id " + netData.GetDataID.ToString());
#endif
                return;
            }

            _loadingRecieveData.Enqueue(netData.Clone); // null message: NullReferenceException here, nothing queued (shipped)
        }

        // Still starting up: park a copy of the message (no handler, no console line).
        if (_currentState == MatchingState.None || _currentState == MatchingState.Initialize)
        {
            Park();
            return;
        }

        // Dispatch.
        global::Dpr.BattleMatching.BattleMatchingWork.EmitLog(string.Format(global::PcPlatform.PcGameText.Lit(3226), netData));

#if !SWITCH
        // OURS: multiplayer diagnostics line, read by the port's playtests; text must stay exactly like this.
        global::UnityEngine.Debug.Log("[BattleMatching] " + "receive id " + netData.GetDataID.ToString() + " in "
            + _currentState.ToString() + " from station " + netData.FromStationIndex.ToString());
#endif

        byte dataId = netData.GetDataID; // null message: NullReferenceException (shipped: at the first comparison)

        if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingJoin.DataID)
        {
            ReceiveJoinData((global::Dpr.NetworkUtils.NetDataBattleMatchingJoin)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingLeave.DataID)
        {
            ReceiveLeaveData((global::Dpr.NetworkUtils.NetDataBattleMatchingLeave)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingReady.DataID)
        {
            ReceiveReadyData((global::Dpr.NetworkUtils.NetDataBattleMatchingReady)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingState.DataID)
        {
            ReceiveStateData((global::Dpr.NetworkUtils.NetDataBattleMatchingState)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingSelectTeam.DataID)
        {
            ReceiveSelectTeamData((global::Dpr.NetworkUtils.NetDataBattleMatchingSelectTeam)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingDecideTeam.DataID)
        {
            ReceiveDecideTeamData((global::Dpr.NetworkUtils.NetDataBattleMatchingDecideTeam)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingSelectRuleMember.DataID)
        {
            ReceiveSelectRuleMemberData((global::Dpr.NetworkUtils.NetDataBattleMatchingSelectRuleMember)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingDecideRuleMember.DataID)
        {
            ReceiveDecideRuleMemberData((global::Dpr.NetworkUtils.NetDataBattleMatchingDecideRuleMember)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingRule.DataID)
        {
            ReceiveRuleData((global::Dpr.NetworkUtils.NetDataBattleMatchingRule)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingSelectPokemon.DataID)
        {
            ReceiveSelectPokemonData((global::Dpr.NetworkUtils.NetDataBattleMatchingSelectPokemon)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingCancelPokemon.DataID)
        {
            ReceiveCancelPokemonData((global::Dpr.NetworkUtils.NetDataBattleMatchingCancelPokemon)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingResume.DataID)
        {
            if (_currentState == MatchingState.Resume)
            {
                ReceiveResumeData((global::Dpr.NetworkUtils.NetDataBattleMatchingResume)netData);
            }
            else
            {
                // Not resuming: park it like a start-up message (shipped; with the OURS (security) cap).
                Park();
            }
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleMatchingCountDown.DataID)
        {
            ReceiveCountDownData((global::Dpr.NetworkUtils.NetDataBattleMatchingCountDown)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataTalkCancelEndData.DataID)
        {
            ReceiveTalkCancelData((global::Dpr.NetworkUtils.NetDataTalkCancelEndData)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDataBattleRuleCancelData.DataID)
        {
            ReceiveTalkCancelData((global::Dpr.NetworkUtils.NetDataBattleRuleCancelData)netData);
        }
        // Any other id: nothing more (no error, no log of its own).
    }

    /// <summary>Replays the parked messages, oldest first, through ReceiveData.</summary>
    private void CheckReceivedPacket()
    {
        // OURS (security): replay at most the messages waiting now; anything parked again during the replay (a Resume
        // message outside the Resume state) stays for the next replay instead of looping forever (shipped froze here).
        int roundsLeft = _loadingRecieveData.Count;

        // Stops early when the queue is empty (a nested replay may already have taken some). The field is read each round.
        while (roundsLeft > 0 && _loadingRecieveData.Count > 0)
        {
            roundsLeft--;
            global::Dpr.NetworkUtils.INetData netData = _loadingRecieveData.Dequeue();
            global::Dpr.BattleMatching.BattleMatchingWork.EmitLog(string.Format(global::PcPlatform.PcGameText.Lit(3216), netData));
            ReceiveData(netData);
        }
    }
}
