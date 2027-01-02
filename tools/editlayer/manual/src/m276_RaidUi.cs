// MANUAL (edit layer, 2026-12-23, OURS): raids, the player's menu, the turn and shield display and the catch (NatDex.RaidUi). Every hook asks for
// the raid rule first. BattleViewBase's CMD_Raid_* are empty in BDSP and nobody overrides them.
using Dpr.Battle.Logic;

namespace Dpr.Battle.View.UI
{
    internal static class patch_RaidUi_m276
    {
        public static void Buttons__m276(BUIActionList self, ref BattleViewBase.SelectActionParam param) => global::NatDex.RaidUi.Buttons(param);
        public static void Labels__m276(BUIActionList self, ref BattleViewBase.SelectActionParam param) => global::NatDex.RaidUi.Labels(self);
        public static bool Choose__m276(global::Dpr.Battle.View.Systems.BattleViewUISystem self, out BtlAction __result) => global::NatDex.RaidUi.Choose(self, out __result);
        public static void Update__m276(global::Dpr.Battle.View.Systems.BattleViewUISystem self, float deltaTime) { global::NatDex.RaidUi.Update(self); global::NatDex.TeraWildLook.Update(); }
        public static bool CatchStart__m276(BattleViewBase self, BtlPokePos bossPos, uint seqNo) => global::NatDex.RaidUi.CatchStart(self);
        public static bool CatchStartWait__m276(BattleViewBase self, out bool __result) => global::NatDex.RaidUi.CatchStartWait(self, out __result);
        public static bool Balls__m276(BattleViewBase self, ref BattleViewBase.Raid_SelectBall_Param param) => global::NatDex.RaidUi.Balls(self);
        public static bool BallsWait__m276(BattleViewBase self, BattleViewBase.Raid_SelectBall_Result pResult, out bool __result) => global::NatDex.RaidUi.BallsWait(self, out __result);
        public static void Chosen__m276(BattleViewBase.Raid_SelectBall_Result self) => global::NatDex.RaidUi.Chosen(self);
        public static bool Throw__m276(BattleViewBase self, ref BattleViewBase.RaidCaptureParam param) => global::NatDex.RaidUi.Throw(self, param);
        public static bool ThrowWait__m276(BattleViewBase self, out bool __result) => global::NatDex.RaidUi.ThrowWait(self, out __result);
        public static bool Lose__m276(BattleViewBase self) => global::NatDex.RaidUi.Lose(self);
        public static bool LoseWait__m276(BattleViewBase self, out bool __result) => global::NatDex.RaidUi.LoseWait(self, out __result);
    }
}
