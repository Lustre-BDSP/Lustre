public partial class UgNetworkManager
{
    // Every rendered frame: keeps the other players' characters up to date and tells the others where the player is.
    protected override void MyUpdate(float deltaTime)
    {
        // There may be no manager while the session is taken down; the sending goes on without it.
        var characters = _OpcManager as global::UgOpcManager;
        characters?.Update(deltaTime);

        if (!global::Dpr.NetworkUtils.NetworkManager.Instance.IsJoinOtherPlayer()
            || global::Dpr.UnderGround.UgFieldManager.Instance == null)
        {
            return;
        }

        // Nobody else stands in a secret base.
        if (characters != null
            && global::ZoneWork.IsSecretBase(global::PlayerWork.zoneID)
            && characters.GetOpcControllerList().Count > 0)
        {
            characters.RemoveAllCharacter();
        }

        if (global::PlayerWork.isPlayerInputActive)
        {
            // After a change of surfing the batch goes out at once, so that the character is in the
            // right place with it. One call either way: each one adds a position.
            bool isBatchUrgent = TellSwimChange();
            SendSameZone(isBatchUrgent);
            SendOtherZone();
        }
        else if (posDataIndex > 0)
        {
            // The player cannot move any more: what was collected before goes out, which empties the batch.
            SendSameZone(true);
        }
    }

    // Tells the others when the player has begun or stopped surfing; true when there was something to tell.
    private bool TellSwimChange()
    {
        bool isSwimNow = global::EntityManager.activeFieldPlayer.IsSwim();
        if (isSwimNow == isSwim)
        {
            return false;
        }

        isSwim = isSwimNow;
        netNaminoriData.data.Value = isSwimNow;
        SendToSameZonePlayers(netNaminoriData, true);
        return true;
    }

    /// <summary>Stores the matching parameters (whole struct copy).</summary>
    public override void SetMatchingParam(global::Dpr.SubContents.MatchingParam matchingParam)
    {
        this.matchingParam = matchingParam;
    }

    /// <summary>Tells one player where the local player's secret base is (zone, entrance with negated x).</summary>
    private void SendSecretBaseInfo(int stationIndex)
    {
        global::DPData.UgSecretBase myBase = global::PlayerWork.ugSaveData.ugRecord.myBase;
        if (myBase.isNull)
        {
            return;
        }

        netSecretBaseInfo.data.zoneID = (global::ZoneID)myBase.zoneID;
        global::UnityEngine.Vector2Int returnPos = myBase.ReturnPos();
        // Shipped: x is sent negated.
        netSecretBaseInfo.data.pos = new global::UnityEngine.Vector3((float)unchecked(-returnPos.x), 0f, (float)returnPos.y);
        netSecretBaseInfo.SendReliableData(stationIndex);
    }

    /// <summary>Sends the local player's own secret base layout to one player (nothing when there is no base).</summary>
    public void SendMySecretBaseData(int stationIndex)
    {
        global::DPData.UgSecretBase myBase = global::PlayerWork.ugSaveData.ugRecord.myBase;
        if (myBase.isNull)
        {
            return;
        }

        netSecretBaseData.data = myBase;
        netSecretBaseData.SendReliableData(stationIndex);
    }

    /// <summary>Sends the packet to every other joined player in the local player's (effective) zone, skipping IgnoreSendList, then clears it.</summary>
    public void SendToSameZonePlayers<T>(global::Dpr.NetworkUtils.ANetData<T> netData, bool isReliable = true) where T : struct
    {
        if (!global::Dpr.NetworkUtils.NetworkManager.Instance.IsJoinOtherPlayer())
        {
            return; // IgnoreSendList kept
        }

        for (int i = 0; i < ugOnlinePlayerDatas.Count; i++)
        {
            if (i == global::Dpr.NetworkUtils.NetworkManager.Instance.MyStationIndex)
            {
                continue;
            }

            global::UgNetworkManager.UgOnlinePlayerData record = ugOnlinePlayerDatas[i];
            if (record.isNull)
            {
                continue;
            }

            if (IgnoreSendList.Exists(index => index == i))
            {
                continue;
            }

            // During a zone transition the zone being entered is the target.
            global::ZoneID zone = global::PlayerWork.transitionZoneID != (global::ZoneID)(-1) ? global::PlayerWork.transitionZoneID : global::PlayerWork.zoneID;
            if (record.nowZoneID != zone)
            {
                continue;
            }

            if (isReliable)
            {
                netData.SendReliableData(i);
            }
            else
            {
                netData.SendUnReliableData(i);
            }
        }

        IgnoreSendList.Clear();
    }

    /// <summary>Underground packet dispatcher: the first matching packet kind wins; some kinds are dropped while isOtherScene.</summary>
    protected override void OnReceiveData(global::Dpr.NetworkUtils.INetData netData)
    {
        byte dataId = netData.GetDataID;

        if (dataId == global::Dpr.NetworkUtils.NetPosData.DataID)
        {
            if (!isOtherScene)
            {
                _OpcManager.SetNetData(netData);
            }
        }
        else if (dataId == global::Dpr.NetworkUtils.NetPosZoneData.DataID)
        {
            // Handled even while isOtherScene: a player reported from another zone never keeps a visible character.
            global::Dpr.NetworkUtils.NetPosZoneData posZone = (global::Dpr.NetworkUtils.NetPosZoneData)netData;
            int from = posZone.FromStationIndex;
            if (ugOnlinePlayerDatas[from].nowZoneID != posZone.data.zoneID)
            {
                _OpcManager.RemoveCharacter(from, true);
            }

            if (_OpcManager.GetOpc(from) != null)
            {
                _OpcManager.RemoveCharacter(from, true);
            }

            // The effect of SetPlayerPosition; nowZoneID is NOT updated here.
            ugOnlinePlayerDatas[from].position = posZone.data.pos;
        }
        else if (dataId == global::Dpr.NetworkUtils.NetZoneData.DataID)
        {
            OnReceiveZoneData(netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetCharacterStateData.DataID)
        {
            if (!isOtherScene)
            {
                OnReceiveStateData(netData);
            }
        }
        else if (dataId == global::Dpr.NetworkUtils.NetUgJoinData.DataID)
        {
            if (!isOtherScene)
            {
                OnReceiveJoinData(netData);
            }
        }
        else if (dataId == global::Dpr.NetworkUtils.NetRequestData.DataID)
        {
            OnReceiveRequestData(netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetSecretBaseInfo.DataID)
        {
            OnReceiveSecretBase_Info(netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetSecretBaseData.DataID)
        {
            // Shipped: no null test on the delegate.
            OnSecretBaseEnter((global::Dpr.NetworkUtils.NetSecretBaseData)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetSecretBaseUpdate.DataID)
        {
            OnReceiveSecretBaseUpdate(netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDigData.DataID)
        {
            OnReceiveDigPointData(netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetJoinDigPermission.DataID)
        {
            OnReceiveJoinDigPermission((global::Dpr.NetworkUtils.NetJoinDigPermission)netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDigAttackData.DataID
            || dataId == global::Dpr.NetworkUtils.NetDigEndData.DataID
            || dataId == global::Dpr.NetworkUtils.NetDigJoinData.DataID
            || dataId == global::Dpr.NetworkUtils.NetDigJoinMemberCount.DataID)
        {
            OnReceiveDigJoinData(netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetPlayerNameData.DataID)
        {
            OnReceivePlayerNameData(netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetKousekiAdd.DataID)
        {
            OnReceiveAddKouseki(netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetBonusStart.DataID)
        {
            OnReceiveBonusStart(netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetRemainBonusTime.DataID)
        {
            OnReceiveRemainBonusTime(netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetKousekiCount.DataID)
        {
            OnReceiveKousekiCount(netData);
        }
        else if (dataId == global::Dpr.NetworkUtils.NetNaminoriData.DataID)
        {
            if (!isOtherScene)
            {
                OnReceiveNaminoriData(netData);
            }
        }
        else if (dataId == global::Dpr.NetworkUtils.NetDigTableData.DataID)
        {
            OnReceiveDigTableData(netData);
        }
    }

    /// <summary>Records a joining player's zone and position; in our zone creates the character and requests state and surfing flag.</summary>
    private void OnReceiveJoinData(global::Dpr.NetworkUtils.INetData netData)
    {
        global::Dpr.NetworkUtils.NetUgJoinData joinData = (global::Dpr.NetworkUtils.NetUgJoinData)netData;
        int from = joinData.FromStationIndex;
        global::ZoneID zoneID = (global::ZoneID)joinData.data.zoneID;

        SetZoneID(from, zoneID);
        ugOnlinePlayerDatas[from].position = joinData.data.InitPos; // the effect of SetPlayerPosition

        if (zoneID == global::PlayerWork.zoneID)
        {
            _OpcManager.CreateCharacter(netData);

            // The effect of SendReqData, twice with the one request object.
            netReqData.data.RequestDataID = global::Dpr.NetworkUtils.NetCharacterStateData.DataID;
            netReqData.SendReliableData(from);
            netReqData.data.RequestDataID = global::Dpr.NetworkUtils.NetNaminoriData.DataID;
            netReqData.SendReliableData(from);
        }
    }

    /// <summary>Records another player's new zone and position; greets them into our zone or removes their character.</summary>
    private void OnReceiveZoneData(global::Dpr.NetworkUtils.INetData netData)
    {
        global::Dpr.NetworkUtils.NetZoneData zoneData = (global::Dpr.NetworkUtils.NetZoneData)netData;
        int from = zoneData.FromStationIndex;

        SetZoneID(from, zoneData.data.zoneID);
        ugOnlinePlayerDatas[from].position = zoneData.data.pos; // the effect of SetPlayerPosition

        if (zoneData.data.zoneID == global::PlayerWork.zoneID)
        {
            SendOnOtherPlayerToSameZone(from);
        }
        else
        {
            _OpcManager.RemoveCharacter(from, true);
        }
    }

    /// <summary>Stores another player's secret base location; when it is in our zone the field manager places it.</summary>
    private void OnReceiveSecretBase_Info(global::Dpr.NetworkUtils.INetData netData)
    {
        global::Dpr.NetworkUtils.NetSecretBaseInfo info = (global::Dpr.NetworkUtils.NetSecretBaseInfo)netData;
        int from = info.FromStationIndex;

        ugOnlinePlayerDatas[from].secretBaseInfo = info.data; // the effect of SetSecretBaseInfo

        if (info.data.zoneID == global::PlayerWork.zoneID)
        {
            global::Dpr.UnderGround.UgFieldManager.Instance.CreateSecretBaseRandom(from);
        }
    }

    // Another player's character has just appeared: puts on it what is known of that player.
    private void OnCreateOpc(int stationIndex)
    {
        // The character may be gone again already.
        var character = _OpcManager?.GetOpc(stationIndex) as global::UgOpcController;
        if (character == null)
        {
            return;
        }

        var player = ugOnlinePlayerDatas[stationIndex];
        character.SetOpcOnlineState(player.onlineState);
        character.SetNaminoriState(player.isNaminori);
    }
}
