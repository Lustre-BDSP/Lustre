// Clean-room implementation of FieldManager.PcSymbolBattle(EncountResult, PokeParty, bool) (ours), written only from
// the clean-room fast 3 spec and its interface.

public partial class FieldManager
{
    /// <summary>Ours (visible wild Pokemon): sets up the wild battle against the touched visible Pokemon as a symbol
    /// encounter and starts the encounter transition.</summary>
    public void PcSymbolBattle(global::Dpr.Field.EncountResult result, global::Pml.PokeParty party, bool water)
    {
        global::PlayReportManager.StartWildBattle(global::PlayReportManager.eCaptureType.Wild);
        global::PlayerWork.battleSetupParam.btlEffComponent.battleBgm = ""; // shipped literal

        global::PlayerWork.MovePokemonIndex = -1;
        _oldEncountWalkCount = 0;
        global::PlayerWork.WalkEncountCount = 0;

        if (!water)
        {
            // Ours: the swaying grass is reset here (the game does it inside its land encounter pick).
            global::Dpr.Field.SwayGrass.SwayGrass_InitSwayGrass();
        }

        global::FieldPlayerEntity fieldPlayer = global::EntityManager.activeFieldPlayer;
        global::XLSXContent.MapAttributeExTable.SheetData attributeData =
            global::GameManager.GetAttributeEx(fieldPlayer.gridPosition, fieldPlayer.Height, false);
        global::AttributeData.MapAttributeEx mapAttribute = attributeData.AttributeEx;

        global::ArenaID arenaId = global::GameManager.mapInfo[(int)global::PlayerWork.zoneID].BattleBg[water ? 1 : 0];

        if (result.Type == global::Dpr.Field.EncountResult.BtlType.Safari)
        {
            PreLoadEncEffect("symbol01"); // our literal
            global::Dpr.EncountTools.SetupBattleWild(
                global::PlayerWork.battleSetupParam,
                party,
                arenaId,
                mapAttribute,
                GetBatleWeather(),
                global::PlayerWork.IsFormSwim(),
                false,
                global::Dpr.Trainer.TrainerID.NONE,
                false,
                global::PlayerWork.SafariBallNum,
                true,
                false,
                null,
                (global::BattleSetupEffectId)0,
                false);
        }
        else
        {
            string encSeq;
            string bgm;
            global::BattleSetupEffectId setupEffect;
            GetLegendPokeEncountInfo(party.GetMemberPointer(0), out encSeq, ref arenaId, out bgm, out setupEffect);
            PreLoadEncEffect(string.IsNullOrEmpty(encSeq) ? "symbol01" : encSeq); // "symbol01": our literal
            global::Dpr.EncountTools.SetupBattleWild(
                global::PlayerWork.battleSetupParam,
                party,
                arenaId,
                mapAttribute,
                GetBatleWeather(),
                global::PlayerWork.IsFormSwim(),
                false,
                global::Dpr.Trainer.TrainerID.NONE,
                false,
                -1,
                true,
                false,
                bgm,
                setupEffect,
                false);
        }

        // Every roaming legendary slot moves on with the game's chance.
        global::DPData.MV_POKE_DATA[] movePokeData = global::PlayerWork.Enc_SV_Data.MovePokeData;
        for (int i = 0; i < movePokeData.Length; i++)
        {
            if (global::RandomGroupWork.RandomValue(100)
                < global::GameData.DataManager.FieldCommonParam[(int)global::FieldCommon.ParamIndx.MVPokeEncMoveRate].param)
            {
                global::EncountDataWork.MovePoke_RandomZone(i);
            }
        }

        EncountStart(global::FieldManager.EncountFadeType.Normal);
    }
}
