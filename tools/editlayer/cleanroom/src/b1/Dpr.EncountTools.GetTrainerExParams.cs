// Clean-room implementation of Dpr.EncountTools.GetTrainerExParams(...), written only from
// the clean-room batch 1 spec and its interface.

namespace Dpr
{
    public static partial class EncountTools
    {
        /// <summary>
        /// Looks up a trainer battle's arena, set-up (intro) effect and special battle effect. All three outputs are always assigned.
        /// </summary>
        public static void GetTrainerExParams(global::Dpr.Trainer.TrainerID enemyID0, global::Dpr.Trainer.TrainerID enemyID1,
            global::Dpr.Trainer.TrainerID partnerId, global::Dpr.Battle.Logic.BtlRule rule, out global::ArenaID trainerArenaID,
            out global::BattleSetupEffectId trainerSetupEffectId, out global::EffectBattleID trainerEffectBattleId)
        {
            // "none" values.
            trainerArenaID = global::ArenaID.UNKNOWN;
            trainerSetupEffectId = global::BattleSetupEffectId.NONE;
            trainerEffectBattleId = global::EffectBattleID.NONE;

            if (enemyID0 == global::Dpr.Trainer.TrainerID.NONE || enemyID0 == global::Dpr.Trainer.TrainerID.MAX)
            {
                return;
            }

            // Both looked up first, no null checks.
            global::XLSXContent.TrainerTable.SheetTrainerData data = global::TrainerSystem.GetTrainerData(enemyID0);
            global::XLSXContent.TrainerTable.SheetTrainerType type = global::TrainerSystem.GetTrainerType(data.TypeID);

            // arena.
            if (data.ArenaID != global::ArenaID.UNKNOWN)
            {
                trainerArenaID = data.ArenaID;
            }

            // Set-up effect slot.
            int slot;
            if (rule == global::Dpr.Battle.Logic.BtlRule.BTL_RULE_DOUBLE)
            {
                if (enemyID1 == global::Dpr.Trainer.TrainerID.NONE)
                {
                    slot = 1;
                }
                else if (partnerId != global::Dpr.Trainer.TrainerID.NONE)
                {
                    slot = 3;
                }
                else
                {
                    slot = 2;
                }
            }
            else
            {
                slot = 0;
            }

            global::BattleSetupEffectId setupEffectId = type.BtlEffId[slot];
            if (setupEffectId != global::BattleSetupEffectId.NONE)
            {
                trainerSetupEffectId = setupEffectId;
            }

            // Special battle effect.
            if (data.EffectID != global::EffectBattleID.NONE)
            {
                trainerEffectBattleId = data.EffectID;
            }
        }
    }
}
