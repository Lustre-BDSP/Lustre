// MANUAL (edit layer, 2026-12-23, OURS): raids, the rules on the battle server (NatDex.RaidRules). Every hook asks for
// the raid rule first.
namespace Dpr.Battle.Logic
{
    internal static class patch_RaidRules_m274
    {
        public static bool Over__m274(MainModule mainModule, BattleEnv battleEnv, out bool __result) => global::NatDex.RaidRules.Over(mainModule, battleEnv, out __result);
        public static void TurnEnd__m274(Section_TurnEnd self, Section_TurnEnd.Result pResult, in Section_TurnEnd.Description description)
        {
            global::NatDex.RaidRules.TurnEndStart(self);
            global::NatDex.TeraWildBattle.TurnEnd(self);          // (a wild Terastallized Pokemon's crystal: m280, no raid's)
        }
        public static void TurnEnded__m274(Section_TurnEnd self, Section_TurnEnd.Result pResult, in Section_TurnEnd.Description description) => global::NatDex.RaidRules.TurnEndDone(self);
        public static void Damage__m274(Section_CalcDamage self, Section_CalcDamage.Result pResult, in Section_CalcDamage.Description description) => global::NatDex.RaidRules.Damage(self, pResult, in description);
        public static bool Hit__m274(Section_RaidBoss_UpdateGWall self, Section_RaidBoss_UpdateGWall.Result pResult, in Section_RaidBoss_UpdateGWall.Description description) => global::NatDex.RaidRules.Hit(self, pResult, in description);
        public static bool Break__m274(Section_RaidBoss_BreakGWall self, Section_RaidBoss_BreakGWall.Result pResult, in Section_RaidBoss_BreakGWall.Description desc) => global::NatDex.RaidRules.Break(self);
        public static bool Script__m274(Section_RaidBoss_Angry self, Section_RaidBoss_Angry.Result pResult, in Section_RaidBoss_Angry.Description description) => global::NatDex.RaidRules.Script(self);
        public static bool Reinforce__m274(Section_RaidBoss_Reinforce self, Section_RaidBoss_Reinforce.Result pResult, in Section_RaidBoss_Reinforce.Description description) => global::NatDex.RaidRules.NoShieldExtras(self);
        public static bool Extra__m274(Section_RaidBoss_ExtraAction_Add self, Section_RaidBoss_ExtraAction_Add.Result pResult, in Section_RaidBoss_ExtraAction_Add.Description description) => global::NatDex.RaidRules.NoShieldExtras(self);
        public static bool Cheer__m274(Section_Cheer self, Section_Cheer.Result pResult, in Section_Cheer.Description desc) => global::NatDex.RaidRules.Cheer(self, in desc);
        // the engine's own line of a raid that BDSP has no text for: a fainted trainer's Pokemon is back
        public static global::Dpr.Message.MessageTextParseDataModel Std__m274(BattleStr self, int strID, int[] args, global::Dpr.Message.MessageTextParseDataModel value) =>
            strID == BTL_STRID_STD.RAID_Boss_12 && global::NatDex.RaidBattle.Is(self.mainModule)
                && global::NatDex.RaidText.Make(self, global::NatDex.RaidText.Back, args, out var line) ? line : value;
        public static void Boss__m274(BTL_POKEPARAM self, byte grade, in RaidBossDesc desc) => global::NatDex.RaidRules.NoGiant(self);
        public static ushort Share__m274(BTL_POKEPARAM target, byte numerator, byte denominator, ushort value) => global::NatDex.RaidRules.ShareOfHp(target, value);
        public static void NoPerish__m274(Section_AddSickCheckFail self, Section_AddSickCheckFail.Result pResult, in Section_AddSickCheckFail.Description description) =>
            global::NatDex.RaidRules.NoPerish(self, pResult, in description);
        public static bool NoBond__m274(Section_FromEvent_Kill self, Section_FromEvent_Kill.Result result, in Section_FromEvent_Kill.Description description) =>
            global::NatDex.RaidRules.NoBond(self, result, in description);
        public static void Send__m274(BTL_CLIENT self) => global::NatDex.RaidUi.Send(self);
        public static bool Side__m274(BTL_CLIENT self, ref int seq, int[] args, out bool __result)
        {
            __result = args != null && args.Length > 2 && global::NatDex.RaidView.NoEffect(self.m_mainModule, args[2]);
            return __result;
        }
    }
}
