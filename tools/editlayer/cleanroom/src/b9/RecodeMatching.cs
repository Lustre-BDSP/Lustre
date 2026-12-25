public partial class RecodeMatching
{
    /// <summary>Mixes the stored partner record into this save (on copies), merges the TV topics, then ends the trade.</summary>
    private void StartRecodeTradeFlow()
    {
        _isTradingRecode = true;

        // Copies passed by reference: what SetOtherRecord writes back is discarded, _recodeData stays unchanged.
        global::DPData.RECORD recode = _recodeData.recode;
        global::DPData.RECORD_HEAD recodeHeadData = _recodeData.recodeHeadData;
        global::RecordWork.SetOtherRecord(_recodeData.group, ref recode, ref recodeHeadData);

        ApplyTvRecode();

        // The RecodeTradeEnd logic: IllegalDataCheck, UnionSave, _isEndTrading.
        RecodeTradeEnd();
    }

    /// <summary>Sends our play records, group and newest TV topics to the partner.</summary>
    private void SendRecodeData()
    {
        var packet = new global::Dpr.NetworkUtils.NetDataRecodeData();
        ref global::Dpr.NetworkUtils.NetRecodeData content = ref packet.data;

        int version = global::PlayerWork.cassetVersion;
        int groupInUse = (int)global::DPData.RANDOMGROUP.RANDOMGROUP_MYUSE;

        content.myVersion = (byte)version;
        content.recodeHeadData = MakeOwnRecodeHead();
        content.recodeData = global::PlayerWork.record.records[0];
        content.randomSeed = WithCheckedGroupNames(global::PlayerWork.RandomGroup.group[groupInUse], version);
        WriteTvTopics(ref content, global::TvWork.CreateRecordData());

        packet.SendReliableData(_otherStationIndex);
        _isSendRecode = true;
    }

    /// <summary>Keeps the partner's records until both sides are through.</summary>
    private void ReceiveRecodeData(global::Dpr.NetworkUtils.NetDataRecodeData data)
    {
        AddRecodeMatching(
            data.FromStationIndex,
            WithCheckedGroupNames(data.data.randomSeed, data.data.myVersion),
            data.data.recodeData,
            data.data.recodeHeadData,
            global::UnionWork.GetTvRecodeData(data));

        _isReceivedRecode = true;
    }

    /// <summary>Describes the player to the partner.</summary>
    private static global::DPData.RECORD_HEAD MakeOwnRecodeHead()
    {
        var language = global::PlayerWork.msgLangID;
        string userName = global::PlayerWork.userName;

        return new global::DPData.RECORD_HEAD
        {
            uniqueID = global::PlayerWork.uniqueID,
            username = string.IsNullOrEmpty(userName)
                ? null
                : global::Dpr.SubContents.Utils.CheckNGTrainerName(userName, language),
            language = (int)language,
            sex = (byte)(global::PlayerWork.playerSex ? 0 : 1),
            body_type = global::PlayerWork.colorID,
        };
    }

    /// <summary>Returns the group with forbidden names replaced; the caller's group is a separate copy and keeps its names.</summary>
    private static global::DPData.RANDOM_SEED WithCheckedGroupNames(global::DPData.RANDOM_SEED group, int senderVersion)
    {
        var language = (global::Dpr.Message.MessageEnumData.MsgLangId)group.region_code;

        if (!string.IsNullOrEmpty(group.group_name))
        {
            group.group_name = global::Dpr.SubContents.Utils.CheckNGGroupName(ref group.group_name, language, senderVersion);
        }

        if (!string.IsNullOrEmpty(group.name))
        {
            group.name = global::Dpr.SubContents.Utils.CheckNGTrainerName(ref group.name, language, senderVersion);
        }

        return group;
    }

    /// <summary>Writes the TV topics that exist into the packet and flags them; the others stay 0.</summary>
    private static void WriteTvTopics(ref global::Dpr.NetworkUtils.NetRecodeData content, global::TvWork.RecordData topics)
    {
        if (topics.Personality is { } personality)
        {
            content.PersonalityIsNotEmpty = 1;
            content.PersonalityBranchData = personality.BranchData;
            content.PersonalityPlayerName = personality.PlayerName;
        }

        if (topics.Fashion is { } fashion)
        {
            content.FashionIsNotEmpty = 1;
            content.FashionBranchData = fashion.BranchData;
            content.FashionPlayerName = fashion.PlayerName;
            content.Style = fashion.Style;
            content.PlaceNo = fashion.PlaceNo;
        }

        if (topics.BallDecoration is { } ballDecoration)
        {
            content.BallDecorationIsNotEmpty = 1;
            content.BallDecorationBranchData = ballDecoration.BranchData;
            content.Trainer = ballDecoration.Trainer;
        }

        if (topics.Statue is { } statue)
        {
            content.StatueIsNotEmpty = 1;
            content.StatueBranchData = statue.BranchData;
            content.StatuePlayerName = statue.PlayerName;
            content.StatueCount = statue.StatueCount;
        }

        if (topics.Kasekihori is { } fossilDigging)
        {
            content.KasekihoriIsNotEmpty = 1;
            content.KasekihoriBranchData = fossilDigging.BranchData;
            content.KasekihoriPlayerName = fossilDigging.PlayerName;
            content.ItemNo = fossilDigging.ItemNo;
        }
    }
}
