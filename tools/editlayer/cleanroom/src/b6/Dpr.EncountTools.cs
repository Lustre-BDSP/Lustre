// Clean-room implementation of the 12-parameter Dpr.EncountTools.SetupBattleTowerTrainer overload, written only from
// the clean-room batch 6 spec and its interface.

namespace Dpr
{
    public static partial class EncountTools
    {
        /// <summary>Fills a Battle Tower battle setup: field situation, instance battle, intro effect, optional BGM overrides.</summary>
        public static void SetupBattleTowerTrainer(global::Dpr.Battle.Logic.BATTLE_SETUP_PARAM battleSetupParam,
            global::Pml.PokeParty playerParty, global::Dpr.Battle.Logic.BtlRule rule, global::ArenaID arenaID,
            global::SYS_WEATHER weatherType, global::TowerTrID enemy1, global::Pml.PokeParty enemy1Party,
            global::Dpr.Trainer.SealTemplateID[] enemy1SealTIDs, global::TowerTrID enemy2 = (global::TowerTrID)(-1),
            global::Pml.PokeParty enemy2Party = null, global::Dpr.Trainer.SealTemplateID[] enemy2SealTIDs = null,
            global::TowerLotResult lotResult = null)
        {
            battleSetupParam.Clear();

            global::Dpr.Battle.Logic.BTL_FIELD_SITUATION situation = new global::Dpr.Battle.Logic.BTL_FIELD_SITUATION();
            global::Dpr.Battle.Logic.Setup.BATTLE_SETUP_FIELD_SITUATION_Init(situation);
            situation.bgComponent.SetUpBgComponentData(arenaID);
            SetWeather(situation, weatherType);

            global::Dpr.Battle.Logic.Setup.BTL_SETUP_BattleInst(battleSetupParam, playerParty, enemy1, enemy1Party, enemy1SealTIDs,
                enemy2, enemy2Party, enemy2SealTIDs, situation, rule);

            // Default: every non-single rule counts as double.
            global::BattleSetupEffectId effectId;
            if (rule == global::Dpr.Battle.Logic.BtlRule.BTL_RULE_SINGLE)
            {
                effectId = global::BattleSetupEffectId.TR_SINGLE;
            }
            else
            {
                effectId = enemy2 != global::TowerTrID.NONE
                    ? global::BattleSetupEffectId.TR_DOUBLE2
                    : global::BattleSetupEffectId.TR_DOUBLE1;
            }

            // Override from the trainer type; here only exactly BTL_RULE_DOUBLE counts as double (shipped asymmetry).
            global::Dpr.Battle.Logic.BSP_TRAINER_DATA trData =
                battleSetupParam.tr_data[(int)global::Dpr.Battle.Logic.BTL_CLIENT_ID.BTL_CLIENT_ENEMY1];
            if (trData != null)
            {
                global::XLSXContent.TrainerTable.SheetTrainerType trType = trData.GetTrTypeData();
                if (trType != null)
                {
                    int index;
                    if (rule != global::Dpr.Battle.Logic.BtlRule.BTL_RULE_DOUBLE)
                    {
                        index = 0;
                    }
                    else
                    {
                        index = enemy2 != global::TowerTrID.NONE ? 2 : 1;
                    }

                    global::BattleSetupEffectId fromType = trType.BtlEffId[index];
                    if (fromType != global::BattleSetupEffectId.NONE)
                    {
                        effectId = fromType;
                    }
                }
            }

            battleSetupParam.btlEffComponent.SetUpBattleEffectComponentData(effectId, global::EffectBattleID.NONE, 0, null);

            if (lotResult != null)
            {
                string battleBGM;
                string winBGM;
                lotResult.GetBGM(out battleBGM, out winBGM);
                if (!string.IsNullOrEmpty(battleBGM))
                {
                    battleSetupParam.btlEffComponent.battleBgm = battleBGM;
                }
                if (!string.IsNullOrEmpty(winBGM))
                {
                    battleSetupParam.btlEffComponent.winBgm = winBGM;
                }
            }
        }
    }
}
