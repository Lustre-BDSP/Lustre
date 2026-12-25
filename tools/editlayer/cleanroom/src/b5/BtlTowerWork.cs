// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of UpdateRenshou, AddLose and GetNowModeEnum, written only from the clean-room batch 5 spec and its interface.
// (batch 4 wrote AddChallengeCount in its own file.)

public static partial class BtlTowerWork
{
    /// <summary>Sets the rank of one play mode, kept within 1 to 10.</summary>
    public static void SetRank(int mode, byte value)
    {
        global::DPData.BTLTOWER_SAVEWORK save = global::PlayerWork.btlTowerSave;
        save.class_data[mode].rank = (uint)global::System.Math.Clamp((int)value, 1, 10);
        global::PlayerWork.btlTowerSave = save;
    }

    /// <summary>Ends the current run. The streak it reached is kept as the old one.</summary>
    public static void Clear()
    {
        global::DPData.BTLTOWER_SAVEWORK save = global::PlayerWork.btlTowerSave;

        // Without a run in progress there is no mode to clean up.
        if (save.play_mode >= 0 && save.play_mode < save.class_data.Length)
        {
            ref global::DPData.BTLTOWER_CLASSDATA run = ref save.class_data[save.play_mode];
            run.old_renshou_cnt = run.renshou_cnt;
            run.renshou_cnt = 0;
            run.tower_round = 0;
            run.rank_down_lose = 0;
            run.suspension_flag = false;
            run.btl_play_rand_seed = 0;
            global::System.Array.Clear(run.trainer_random, 0, run.trainer_random.Length);
        }

        save.play_mode = -1;
        save.old_playmode = -1;
        global::PlayerWork.btlTowerSave = save;
        _contRound = 0;
    }

    /// <summary>Commits a win streak of play mode <paramref name=mode/> (records, TV news, Master total wins / average).</summary>
    public static void UpdateRenshou(int mode, uint wins)
    {
        // Outside 0..3: nothing at all.
        if (mode < 0 || mode > 3)
        {
            return;
        }

        if (wins >= 9999u)
        {
            wins = 9999u;
        }

        int bestRecordId = (int)global::DPData.RECORD_ID.RECID_RENSHOU_SINGLE + 2 * mode;
        int nowRecordId = bestRecordId + 1;

        // New best.
        if (RecordWork.Get(bestRecordId) < wins)
        {
            if (wins >= 2u)
            {
                global::Pml.PokeParty party = PlayerWork.playerParty;
                int slot = UnityEngine.Random.Range(0, (int)party.GetMemberCount());
                global::Pml.MonsNo monsNo = party.GetMemberPointer((uint)slot).GetMonsNo();
                bool isDouble = mode == 1 || mode == 3;
                TvWork.BtlTowerRensyouKousin(monsNo, (int)wins, isDouble);
            }

            RecordWork.Set(bestRecordId, wins);
        }

        RecordWork.Set(nowRecordId, wins);

        // Master modes only.
        if (mode == 2 || mode == 3)
        {
            global::DPData.BTLTOWER_SAVEWORK data = PlayerWork.btlTowerSave;
            int contRound;
            if (data.challenge_cnt == 0u)
            {
                data.challenge_cnt = 1u;
                PlayerWork.btlTowerSave = data;
                contRound = 0;
            }
            else if (data.challenge_cnt > 999998u)
            {
                FlagWork.SetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FE_BTLTW_CLEAR_ALL_SUB, false);
                return;
            }
            else
            {
                contRound = _contRound;
            }

            // Extra wins.
            global::DPData.BTLTOWER_CLASSDATA classData = data.class_data[mode];
            int addWins = classData.tower_round - contRound - 1;
            if (FlagWork.GetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FE_BTLTW_CLEAR_ALL_SUB))
            {
                addWins = 7 - contRound;
            }

            if (FlagWork.GetWork(global::Dpr.EvScript.EvWork.WORK_INDEX.WK_SCENE_D31R0201) == 255)
            {
                addWins = 0;
            }

            if (addWins >= 1)
            {
                uint totalWins = unchecked(classData.total_wins + (uint)addWins);
                if (totalWins >= 6999993u)
                {
                    totalWins = 6999993u;
                }

                classData.total_wins = totalWins;
                data.class_data[mode] = classData;
                PlayerWork.btlTowerSave = data;
            }

            // Average over the save's (shared) array, after the update above.
            uint masterWins = unchecked(data.class_data[2].total_wins + data.class_data[3].total_wins);
            uint count = data.challenge_cnt;
            uint average;
            if (count <= 1u)
            {
                average = masterWins;
            }
            else
            {
                // Single-precision quotient, then ceiling (exact in double for a float value).
                float quotient = (float)((float)masterWins / (float)count);
                average = (uint)System.Math.Ceiling((double)quotient);
            }

            if (average >= 7u)
            {
                average = 7u;
            }

            RecordWork.Set(global::DPData.RECORD_ID.RECID_BTL_TOWER_AVERAGE, average);
        }

        FlagWork.SetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FE_BTLTW_CLEAR_ALL_SUB, false);
    }

    /// <summary>Records one loss (rank-down counter, total losses capped at 9999).</summary>
    public static void AddLose(int mode)
    {
        // (1)
        global::DPData.BTLTOWER_SAVEWORK data = PlayerWork.btlTowerSave;

        // (2)
        global::DPData.BTLTOWER_CLASSDATA classData = data.class_data[mode];

        // (3)
        classData.rank_down_lose = unchecked(classData.rank_down_lose + 1u);
        uint totalLose = unchecked(classData.total_lose + 1u);
        if (totalLose >= 9999u)
        {
            totalLose = 9999u;
        }

        classData.total_lose = totalLose;

        // (4) SHIPPED QUIRK (kept): read from `mode`, stored at `play_mode`.
        data.class_data[data.play_mode] = classData;

        // (5)
        PlayerWork.btlTowerSave = data;
    }

    /// <summary>Splits a play mode into its battle rule and its class.</summary>
    public static void ChangeModeEnum(int mode, out global::TowerLotRule rule, out global::TowerLotCls cls)
    {
        rule = mode switch
        {
            0 or 2 => global::TowerLotRule.Single,
            1 or 3 => global::TowerLotRule.Double,
            _ => global::TowerLotRule.Invalid,
        };
        cls = mode switch
        {
            0 or 1 => global::TowerLotCls.Normal,
            2 or 3 => global::TowerLotCls.Master,
            _ => global::TowerLotCls.Invalid,
        };
    }

    /// <summary>(rule, class) of the current play mode (one getter read, nothing written).</summary>
    public static void GetNowModeEnum(out global::TowerLotRule rule, out global::TowerLotCls cls)
    {
        ChangeModeEnum(PlayerWork.btlTowerSave.play_mode, out rule, out cls);
    }
}
