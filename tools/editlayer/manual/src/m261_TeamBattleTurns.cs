// MANUAL (edit layer, OURS): multiplayer team battles, what belongs to one person while the battle runs (Udpr.Multiplayer.MpTeamBattle, MpTeamTurns.cs):
// experience for everybody's Pokemon, whose badges / Pokedex / bag count, which wild Pokemon a ball goes to and who keeps it, prize money.
// Every hook leaves the game's answer alone outside a team battle.
using Dpr.Battle.Logic;
using Udpr.Multiplayer;
using Commands = Dpr.Battle.Logic.ServerCommandPutter;

namespace Dpr.Battle.Logic
{
    internal static class patch_TeamTurns_m261
    {
        // experience
        public static void ExpBegins__m261(Section_CheckExpGet self, Section_CheckExpGet.Result pResult, in Section_CheckExpGet.Description description) => MpTeamBattle.ExpBegins(self);
        public static void ExpEnds__m261(Section_CheckExpGet self, Section_CheckExpGet.Result pResult, in Section_CheckExpGet.Description description) => MpTeamBattle.ExpEnds(self, pResult, in description);
        public static void WinMusic__m261(ServerCommandQueue queue, uint bgmNo)
        {
            if (!MpTeamBattle.MusicPlays()) Commands.SCQUE_PUT_ACT_PlayWinBGM(queue, bgmNo);
        }
        public static bool ExpScreen__m261(BTL_CLIENT self, ref int seq, int[] args, ref bool result)
        {
            if (seq != 0 || !MpTeamBattle.NoExpHere(self)) return false;
            result = true;
            return true;
        }
        public static void LevelledUp__m261(BTL_CLIENT self, in BattleViewBase.ExpGetResult result) => MpTeamBattle.LevelledUp(self, in result);

        // steps that ask whose Pokemon it is
        public static void ItemBegins__m261(Section_UseItem self, Section_UseItem.Result pResult, in Section_UseItem.Description description) => MpTeamBattle.StepBegins(self, description.poke);
        public static void ItemEnds__m261(Section_UseItem self, Section_UseItem.Result pResult, in Section_UseItem.Description description) => MpTeamBattle.StepEnds(self);
        public static void EscapeBegins__m261(Section_Escape self, Section_Escape.Result pResult, in Section_Escape.Description description) => MpTeamBattle.StepBegins(self, description.poke);
        public static void EscapeEnds__m261(Section_Escape self, Section_Escape.Result pResult, in Section_Escape.Description description) => MpTeamBattle.StepEnds(self);
        public static void MoveBegins__m261(Section_WazaExec_CheckFail_1st self, Section_WazaExec_CheckFail_1st.Result pResult, in Section_WazaExec_CheckFail_1st.Description description) => MpTeamBattle.StepBegins(self, description.attacker);
        public static void MoveEnds__m261(Section_WazaExec_CheckFail_1st self, Section_WazaExec_CheckFail_1st.Result pResult, in Section_WazaExec_CheckFail_1st.Description description) => MpTeamBattle.StepEnds(self);

        // what the game looks up in this machine's save during such a step
        public static bool Registered__m261(MainModule self, global::Pml.MonsNo monsno, ref bool result) => MpTeamBattle.Caught((int)monsno, ref result);
        public static bool Registered2__m261(MainModule self, BTL_POKEPARAM bpp, ref bool result) => MpTeamBattle.Caught(bpp.GetMonsNo(), ref result);
        public static bool CaughtCount__m261(MainModule self, ref uint result) => MpTeamBattle.CaughtCount(ref result);
        public static bool TakeItem__m261(MainModule self, byte clientID, ushort itemID, ref bool result) => MpTeamBattle.TakeItem(self, clientID, itemID, ref result);
        public static bool Record__m261(MainModule self, global::DPData.RECORD_ID recID) => MpTeamBattle.NotMine;
        public static bool DexBattle__m261(MainModule self, BTL_POKEPARAM bpp, bool isCaptured) => MpTeamBattle.NotMine;
        public static bool CaughtRecord__m261(MainModule self, BTL_POKEPARAM bpp) => MpTeamBattle.InBattle;

        // balls
        public static BTL_POKEPARAM ServerTarget__m261(Section_UseItem_Core self, ref BtlPokePos pTargetPos, BTL_POKEPARAM userPoke, BTL_POKEPARAM value) => MpTeamBattle.BallTarget(self, ref pTargetPos, userPoke, value);
        public static BTL_POKEPARAM ClientTarget__m261(BTL_CLIENT self, BTL_POKEPARAM value) => MpTeamBattle.BallTarget(self, value);
        public static bool ClientHides__m261(BTL_CLIENT self, bool value) => MpTeamBattle.BallTargetHides(self, value);
        public static bool NoRoom__m261(BTL_CLIENT self, BTLV_STRPARAM pCantMessage, ushort itemno, byte procPokeIdx, ref bool result)
        {
            if (!MpTeamBattle.NoRoom(self)) return false;
            BTLV_STRPARAM.Setup(pCantMessage, BtlStrType.BTL_STRTYPE_STD, (ushort)global::BTL_STRID_STD.Ball_NG2);
            result = false;
            return true;
        }
        public static bool Thrown__m261(BTL_CLIENT self, ref int seq, int[] args, bool value) { MpTeamBattle.BallThrown(self, args, value); global::NatDex.TeraWildBattle.Thrown(self, args, value); return value; }

        // friendship and money
        public static bool Friendship__m261(MainModule self, BTL_POKEPARAM bpp, bool value) => MpTeamBattle.Friendship(self, bpp, value);
        public static uint Prize__m261(BATTLE_SETUP_PARAM sp, uint value) => MpTeamBattle.Prize(sp, value);
        public static uint Lost__m261(BATTLE_SETUP_PARAM sp, POKECON pokeCon, uint value) => MpTeamBattle.Lost(sp, value);
        // the catch charm counts for the one who throws
        public static bool Charm__m261(ushort itemNo, ref bool result) => MpTeamBattle.Charm(itemNo, ref result);
    }
}

namespace Dpr
{
    internal static class patch_EncountTools_m261
    {
        // (EncountTools.SetTrainerWinFlag, inlined here)
        public static void WinFlag__m261(global::Dpr.Trainer.TrainerID id, BATTLE_SETUP_PARAM bsp)
        {
            if (!MpTeamBattle.StoryKeeps(bsp, id)) TrainerWork.SetWinFlag(id);
        }
    }
}
