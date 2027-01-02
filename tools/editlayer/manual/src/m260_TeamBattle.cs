// MANUAL (edit layer, OURS): multiplayer team battles (MpTeam, MpTeamField, MpTeamBattle; the behaviour is backported from uDPRE's Team Up).
// The encounter waits while the team is asked; a machine that only shows the battle does not work it out a second time and never takes it over;
// the end of the battle reads this player's own records. The opening scene is that of a wild or Trainer battle, not the link battle's. Every hook does nothing outside a team battle.
using Dpr.Battle.Logic;
using Udpr.Multiplayer;

internal static class patch_FieldManager_m260
{
    public static bool Hold__m260(FieldManager self, FieldManager.EncountFadeType type, global::Dpr.Trainer.TrainerID trainerid1, global::Dpr.Trainer.TrainerID trainerid2)
        => MpTeamField.Hold(self, type, trainerid1, trainerid2);
}

namespace Dpr.Battle.Logic
{
    internal static class patch_TeamBattle_m260
    {
        public static bool NoSecondServer__m260(BTL_CLIENT self, BTL_SERVER server) => MpTeamBattle.OnlyShows;
        public static void Ending__m260(BTL_CLIENT self, ServerRequest serverReq, out bool fRecCtrlLock) { fRecCtrlLock = false; MpTeamBattle.Ending(self, serverReq); }
        public static bool NoTakeover__m260(MainModule self) { MpTeamBattle.WatchServer(self); return MpTeamBattle.InBattle; }
        // (one Trainer whose party was dealt out stands, speaks and is beaten once)
        public static byte Beaten__m260(MainModule main, byte idx) => main.GetEnemyClientID(MpTeamBattle.OneTrainer ? (byte)0 : idx);
        public static void Storing__m260(MainModule self) => MpTeamBattle.Storing(self);
        public static void Stored__m260(MainModule self) => MpTeamBattle.Stored(self);
    }
}

namespace Dpr.Battle.View.Systems
{
    internal static class patch_BattleViewSystem_m260
    {
        public static void AsAlone__m260(BattleViewSystem self) => MpTeamBattle.Opening(self.GetMainModule(), true);
        public static void AsLinked__m260(BattleViewSystem self) => MpTeamBattle.Opening(self.GetMainModule(), false);
        /// <summary>(a raid begins here too)</summary>
        public static void SetUp__m260(BattleViewSystem self)
        {
            AsLinked__m260(self);
            global::NatDex.RaidView.Begin(self);
        }
        /// <summary>(the second foe's Trainer: a wild Pokemon has none, and one Trainer is there once)</summary>
        public static bool SecondTrainer__m260(MainModule main, byte clientID)
            => main.IsExistClient(clientID) && !MpTeamBattle.OneTrainer && !(MpTeamBattle.InBattle && !MpTeamBattle.IsRaid && main.GetCompetitor(true) == BtlCompetitor.BTL_COMPETITOR_WILD);
        /// <summary>(who throws the foes' balls)</summary>
        public static bool TwoTrainers__m260(BattleViewSystem self) => self.IsMultiMode() && !MpTeamBattle.OneTrainer;
    }
}
