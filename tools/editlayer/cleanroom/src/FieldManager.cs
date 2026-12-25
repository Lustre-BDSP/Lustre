// Clean-room implementation (pilot 2). Written from specs/FieldManager.CheckEncount.spec.md and
// interface/FieldManager.interface.md only.
// Round 2: water test uses the attribute-table row's Code; FieldCommonParam.param is a float; namespaces per the corrected
// interface (EncountResult.BtlType, FieldCommon.ParamIndx, Dpr.Trainer.TrainerID, Dpr.UI.UIManager, DPData.MV_POKE_DATA,
// GameData.DataManager).
using Dpr.Field;
using Pml;
using Pml.PokePara;

public partial class FieldManager
{
    private bool CheckEncount()
    {
        // No encounter while a field menu is open.
        if (global::Dpr.UI.UIManager.IsFieldOpenMenu())
            return false;

        // Attribute of the player's cell.
        var player = EntityManager.activeFieldPlayer;
        int attrCode;
        int attrStop;
        GameManager.GetAttribute(player.gridPosition, out attrCode, out attrStop, false);
        var attrRow = GameManager.GetAttributeTable(attrCode);
        if (!attrRow.Encount)
        {
            _encountAttriLog = false;
            return false;
        }

        // Ours: only on frames where a 30 Hz game tick elapsed; and only while moving.
        if (global::PcPlatform.PcFrameClock.Ticks == 0)
            return false;
        if (player.oldMoveVector.x == 0f && player.oldMoveVector.z == 0f)
            return false;

        // Extended attribute at the player's height.
        var attrEx = GameManager.GetAttributeEx(player.gridPosition, player.Height, false);

        // Walk counting and the encounter check.
        int walkCount = PlayerWork.WalkEncountCount;
        if (walkCount <= _oldEncountWalkCount)
            _oldEncountWalkCount = walkCount;
        bool sameWalkCount = _oldEncountWalkCount == walkCount;
        bool attributeChanged = _encountAttriLog != attrRow.Encount;
        _encountAttriLog = attrRow.Encount;
        EncountResult result = FieldEncount.FieldEncount_Check(player, sameWalkCount || attributeChanged);
        _oldEncountWalkCount = PlayerWork.WalkEncountCount;
        if (result == null)
            return false;

        // An encounter.
        PlayReportManager.StartWildBattle(PlayReportManager.eCaptureType.Wild);
        PlayerWork.battleSetupParam.btlEffComponent.battleBgm = string.Empty;
        PlayerWork.MovePokemonIndex = -1;
        _oldEncountWalkCount = 0;
        PlayerWork.WalkEncountCount = 0;
        int btlBgIndex = AttributeID.MATR_IsWater(attrRow.Code) ? 1 : 0;
        ArenaID arenaID = GameManager.mapInfo[(int)PlayerWork.zoneID].BattleBg[btlBgIndex];

        // By result type.
        switch (result.Type)
        {
            case EncountResult.BtlType.Single:
            {
                PokeParty party;
                int safariBall;
                ResultSetUpWildBattle(result, btlBgIndex, out party, out safariBall);
                global::Udpr.Cheats.CheatService.ApplyShinyToRandomEncounter(party);
                string encSeq;
                string bgm;
                BattleSetupEffectId setupEffect;
                GetLegendPokeEncountInfo(party.GetMemberPointer(0u), out encSeq, ref arenaID, out bgm, out setupEffect);
                if (!string.IsNullOrEmpty(encSeq))
                    PreLoadEncEffect(encSeq);
                global::Dpr.EncountTools.SetupBattleWild(PlayerWork.battleSetupParam, party, arenaID, attrEx.AttributeEx,
                    GetBatleWeather(), PlayerWork.IsFormSwim(), false, global::Dpr.Trainer.TrainerID.NONE, false, safariBall, false, false,
                    bgm, setupEffect, false);
                break;
            }
            case EncountResult.BtlType.Double:
            {
                PokeParty party;
                int safariBall;
                ResultSetUpWildBattle(result, btlBgIndex, out party, out safariBall);
                global::Udpr.Cheats.CheatService.ApplyShinyToRandomEncounter(party);
                global::Dpr.EncountTools.SetupBattleWild(PlayerWork.battleSetupParam, party, arenaID, attrEx.AttributeEx,
                    GetBatleWeather(), PlayerWork.IsFormSwim(), false, result.Partner, false, safariBall, false, false,
                    null, (BattleSetupEffectId)0, false);
                break;
            }
            case EncountResult.BtlType.Safari:
            {
                PokeParty party;
                int safariBall;
                ResultSetUpWildBattle(result, btlBgIndex, out party, out safariBall);
                global::Udpr.Cheats.CheatService.ApplyShinyToRandomEncounter(party);
                global::Dpr.EncountTools.SetupBattleWild(PlayerWork.battleSetupParam, party, arenaID, attrEx.AttributeEx,
                    GetBatleWeather(), PlayerWork.IsFormSwim(), false, global::Dpr.Trainer.TrainerID.NONE, false, safariBall, false, false,
                    null, (BattleSetupEffectId)0, false);
                break;
            }
            case EncountResult.BtlType.MovePoke:
            {
                global::DPData.MV_POKE_DATA moveData = default(global::DPData.MV_POKE_DATA);
                EncountDataWork.GetMovePokeData(result.MP_SaveIndex, ref moveData);

                ushort seikaku = 65535;
                ushort sex = 255;
                if (result.HatudouTokusei == TokuseiNo.SINKURO)
                {
                    Seikaku fixSeikaku = result.FixSeikaku[0];
                    seikaku = fixSeikaku == Seikaku.NUM ? (ushort)65535 : (ushort)fixSeikaku;
                    sex = 255;
                }
                else if (result.HatudouTokusei == TokuseiNo.MEROMEROBODHI)
                {
                    Sex fixSex = result.FixSex[0];
                    sex = fixSex > Sex.FEMALE ? (ushort)255 : (ushort)fixSex;
                    seikaku = 65535;
                }

                PokemonParam pokemon = global::Dpr.EncountTools.CreateFixPokeParam(result.Enemy[0], (ushort)result.Level[0],
                    moveData.Hp, sex, seikaku, (Sick)moveData.Sick, moveData.RndSeed, 3);

                int itemRate = (result.HatudouTokusei == TokuseiNo.HUKUGAN || result.HatudouTokusei == TokuseiNo.KYOUUN) ? 60 : 50;
                if (global::Lumi.LumiMode.On)
                    itemRate = global::Lumi.ItemsUI.getRnd1((int)result.HatudouTokusei);
                global::Dpr.EncountTools.SetWildPokemonItem(pokemon, UnityEngine.Random.Range(0, 100), itemRate, 20);

                PlayerWork.MovePokemonIndex = result.MP_SaveIndex;
                PokeParty party = new PokeParty();
                party.AddMember(pokemon);
                global::Udpr.Cheats.CheatService.ApplyShinyToRandomEncounter(party);

                string encSeq;
                string bgm;
                BattleSetupEffectId setupEffect;
                GetLegendPokeEncountInfo(party.GetMemberPointer(0u), out encSeq, ref arenaID, out bgm, out setupEffect);
                if (!string.IsNullOrEmpty(encSeq))
                    PreLoadEncEffect(encSeq);
                global::Dpr.EncountTools.SetupBattleWild(PlayerWork.battleSetupParam, party, arenaID, attrEx.AttributeEx,
                    GetBatleWeather(), PlayerWork.IsFormSwim(), false, global::Dpr.Trainer.TrainerID.NONE, false, -1, false, false,
                    bgm, setupEffect, false);
                break;
            }
            default:
                break;
        }

        // Roaming Pokemon move after a non-roaming encounter.
        if (result.Type != EncountResult.BtlType.MovePoke)
        {
            var slots = PlayerWork.Enc_SV_Data.MovePokeData;
            for (int i = 0; i < slots.Length; i++)
            {
                // The move rate is a float parameter; the int draw is compared against it as a float.
                int draw = RandomGroupWork.RandomValue(100);
                float moveRate = global::GameData.DataManager.FieldCommonParam.data[(int)FieldCommon.ParamIndx.MVPokeEncMoveRate].param;
                if (draw < moveRate)
                    EncountDataWork.MovePoke_RandomZone(i);
            }
        }

        // Start the encounter.
        EncountStart(FieldManager.EncountFadeType.Normal);
        return true;
    }
}
