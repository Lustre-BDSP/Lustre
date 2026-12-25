// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of PlayReportManager.SaveCheckPointEvent(int), written only from
// the clean-room batch 2 spec and its interface.

public partial class PlayReportManager
{
    /// <summary>Fills and saves the play-report record of one story check point (ours: no TV/handheld mode entry).</summary>
    public static void SaveCheckPointEvent(int eventId)
    {
        if (eventId >= (int)EventID.CHECK_POINT_END)
        {
            return;
        }

        // A negative id throws IndexOutOfRangeException.
        var prepo = Events[eventId];

        // In this order.
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(14985), eventId);
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(14986),
            global::PlayerWork.battleSetupParam.result == global::Dpr.Battle.Logic.BtlResult.BTL_RESULT_WIN ? 1L : 0L);

        var playtime = global::PlayerWork.playerData.playtime;
        prepo.AddString(global::PcPlatform.PcGameText.Lit(14987), System.String.Format(global::PcPlatform.PcGameText.Lit(14988), playtime.hour, playtime.minute, playtime.second));

        System.DateTime saveTime = System.DateTime.FromFileTime(global::PlayerWork.SystemData.SaveTime.timestmp);
        prepo.AddString(global::PcPlatform.PcGameText.Lit(14989), System.String.Format(global::PcPlatform.PcGameText.Lit(14990),
            saveTime.Year, saveTime.Month, saveTime.Day, saveTime.Hour, saveTime.Minute, saveTime.Second));

        prepo.AddLong(global::PcPlatform.PcGameText.Lit(14991), global::ZukanWork.SeeCount());
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(14992), global::ZukanWork.GetCount());

        // Party: read once, member count once.
        global::Pml.PokeParty party = global::PlayerWork.playerParty;
        uint memberCount = party.GetMemberCount();
        for (uint i = 0; i < global::Pml.PokeParty.MAX_MEMBERS; i++)
        {
            long monsNo = 0;
            long formNo = 0;
            long level = 0;
            if (i < memberCount)
            {
                global::Pml.PokePara.PokemonParam member = party.GetMemberPointerConst(i);
                monsNo = (int)member.GetMonsNo();
                formNo = member.GetFormNo();
                level = member.GetLevel();
            }
            prepo.AddLong(System.String.Format(global::PcPlatform.PcGameText.Lit(14983), i), monsNo);
            prepo.AddLong(System.String.Format(global::PcPlatform.PcGameText.Lit(14984), i), formNo);
            prepo.AddLong(System.String.Format(global::PcPlatform.PcGameText.Lit(14993), i), level);
        }

        prepo.AddLong(global::PcPlatform.PcGameText.Lit(14994), 0L);
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(14995), (int)global::PlayerWork.msgLangID);
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(14996), global::PlayerWork.playerSex ? 0L : 1L);
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(14997), global::PlayerWork.playerStatus.body_type);

        // Ours: the shipped entry for the Switch operation mode (TV or handheld) is left out entirely on PC.

        global::nn.hid.NpadStyle npadStyle = global::GameController.npadStyle;
        long controller;
        if (npadStyle == global::nn.hid.NpadStyle.Handheld)
        {
            controller = 0L;
        }
        else if (npadStyle == global::nn.hid.NpadStyle.FullKey)
        {
            controller = 2L;
        }
        else
        {
            controller = 1L;
        }
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(14999), controller);

        prepo.AddLong(global::PcPlatform.PcGameText.Lit(15000), global::PlayerWork.playReportData.total_all_battle);
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(15001), global::RecordWork.Get(2));
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(15002), global::PlayerWork.playReportData.btl_lose_cnt);
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(15003), global::PlayerWork.GetMoney());
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(15004),
            global::PlayerWork.GetInt(global::Dpr.EvScript.EvWork.WORK_INDEX.WK_SCENE_T03_SP_MADAM) == 3 ? 1L : 0L);
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(15005),
            global::PlayerWork.GetInt(global::Dpr.EvScript.EvWork.WORK_INDEX.WK_SCENE_T03_SP_GENTLEMAN) == 3 ? 1L : 0L);
        prepo.AddLong(global::PcPlatform.PcGameText.Lit(15006),
            global::PlayerWork.GetInt(global::Dpr.EvScript.EvWork.WORK_INDEX.WK_SCENE_WILDCARD_001) == 3 ? 1L : 0L);

        prepo.SaveEvent();
    }
}
