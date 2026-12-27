// MANUAL (edit layer, ours): EvDataManager.BattleTrainer
// - uDPRE 0.5.15 Nuzlocke (rules option; nothing without an active run): NzField.BeforeTrainerBattle once the rematch ids are
//   known. It runs at the start of the wrapped SetupBattleTrainer call, which gets the same two ids; nothing before that call
//   reads what the Nuzlocke run sets;
// - ours: the strong trainers' Mega Stones, Z-Crystals and Terastallization (Mega.TrainerGimmicks), once the teams are made;
// - uDPRE Luminescent pack, option LumiMode or the vanilla "doubles" toggle: Lumi.BattleSetup's SetupBattleTrainer (double
//   battles).
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m076
{
	public static void BattleTrainer__m076(global::Dpr.Battle.Logic.BATTLE_SETUP_PARAM battleSetupParam, global::ArenaID arenaID, global::AttributeData.MapAttributeEx mapAttrib, global::SYS_WEATHER weatherType, global::Dpr.Battle.Logic.BtlRule rule, global::Dpr.Trainer.TrainerID enemyID0, global::Dpr.Trainer.TrainerID enemyID1, global::Dpr.Trainer.TrainerID partnerID)
	{
		global::Nuzlocke.NzField.BeforeTrainerBattle(enemyID0, enemyID1);
		if (global::Lumi.Toggles.Hook("doubles")) global::Lumi.BattleSetup.Dpr_EncountTools_SetupBattleTrainer(battleSetupParam, arenaID, mapAttrib, weatherType, rule, enemyID0, enemyID1, partnerID);
		else global::Dpr.EncountTools.SetupBattleTrainer(battleSetupParam, arenaID, mapAttrib, weatherType, rule, enemyID0, enemyID1, partnerID);
		global::Mega.TrainerGimmicks.Apply(battleSetupParam);
	}
}
}
