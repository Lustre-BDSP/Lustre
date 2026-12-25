// MANUAL (edit layer, OURS): the hooks of Commander, As One and Telekinesis.
// - Section_FromEvent_MemberChange and Section_PushOut (entry): Commander's two do not leave the field (NatDex.CommanderPair.Stays).
// - Eject Button and Eject Pack (entry): not set off, so not used up, for the same reason.
// - AiWazaJudge.wazaScore_DecideBest (entry): a trainer's AI does not aim at a hidden Tatsugiri.
// - Section_ClearPokeDependEffect (exit): Berries are eaten when As One's holder has gone, as when Unnerve's has.
// - BTL_CLIENT.scProc_TOKWIN_In (entry): the ability panel with the name of a part of As One.
// - Section_AddSickCheckFail (entry): Telekinesis' row names no condition (65535, "by its handler", and BDSP has none for it): the check
//   read a list past its end and threw, and so would setting it. It fails, so the move does. No Pokemon can have this move.
namespace Dpr.Battle.Logic
{
    internal static class patch_LateAbilities_m215
    {
        public static bool Change__m215(Section_FromEvent_MemberChange self, Section_FromEvent_MemberChange.Result result,
            ref Section_FromEvent_MemberChange.Description description)
        {
            if (!global::NatDex.CommanderPair.Stays(self.m_pBattleEnv.GetPokeCon().GetPokeParam(description.outPokeID))) return false;
            result.isSucceeded = false;
            return true;
        }

        public static bool Eject__m215(ref EventFactor.EventHandlerArgs args, byte pokeID) =>
            global::NatDex.CommanderPair.Stays(Common.GetPokeParam(args, pokeID));

        public static void Aim__m215(AiWazaJudge self) => global::NatDex.CommanderPair.IgnoreHidden(self);

        public static void Gone__m215(Section_ClearPokeDependEffect self, Section_ClearPokeDependEffect.Result pResult,
            ref Section_ClearPokeDependEffect.Description description) => global::NatDex.Gen9Abilities.AsOneGone(self, description.poke);

        public static bool Panel__m215(BTL_CLIENT self, ref int seq, int[] args, out bool __result) =>
            global::NatDex.Gen9Abilities.PanelOther(self, ref seq, args, out __result);

        public static bool NoSick__m215(Section_AddSickCheckFail self, Section_AddSickCheckFail.Result pResult,
            ref Section_AddSickCheckFail.Description description)
        {
            if ((int)description.sick != 65535) return false;
            self.m_pServerCmdPutter.Message_WazaFailed();
            pResult.isFail = true;
            return true;
        }
    }
}
