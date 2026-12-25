// Manual hooks for the National Dex battle rules that no event of BDSP's reaches (the rules themselves are in
// Assets/Scripts/_Ours/Species: Gen8Moves, Gen9Moves, Gen9Abilities). OURS. Nothing here changes a battle without the National Dex
// layer: each rule asks for a move, an ability or a mark that only that layer brings.
// - ServerCommandPutter.RankEffect (exit): the "a stat rose / fell this turn" turn flags, which BDSP has and never sets.
// - EventLauncher.Event_GetWazaPriority (exit): Grassy Glide.
// - Section_WazaExec.Execute (entry): Shell Side Arm's category, once the targets are known.
// - Section_WazaAdditionalEffect.additionalEffect (exit; the target section it calls is inlined there): the condition of a draining
//   move (Matcha Gotcha's burn). The game rolls a condition only for its "damage + condition" category, and none of its own
//   draining moves has one.
// - Section_SideEffect_Add.Execute (exit): Tailwind's start, for Wind Rider and Wind Power.
// - Section_FromEvent_Hensin.Execute (the clearing of the user's move handlers): Gen 9 conditions stay through Transform.
// - BTL_CLIENT.scproc_wazaEffProc_Start (its range check): the view reads a move's range from its row, so Expanding Force on
//   Psychic Terrain, which the host sends without a target position, is told to be the spread move it is at that moment.
namespace Dpr.Battle.Logic
{
    internal static class patch_Rules_m210
    {
        public static void StatChanged__m210(ServerCommandPutter self, BTL_POKEPARAM target, Pml.WazaData.WazaRankEffect effect,
            int volume, ushort itemID, bool putStdMsg, RankEffectViewType viewType) =>
            global::NatDex.Gen8Moves.StatChanged(self, target, effect, volume);

        public static byte Priority__m210(EventLauncher self, Pml.WazaNo waza, BTL_POKEPARAM bpp, byte value) =>
            global::NatDex.Gen8Moves.Priority(self, bpp, waza, value);

        public static void Category__m210(Section_WazaExec self, Section_WazaExec.Result pResult, ref Section_WazaExec.Description description) =>
            global::NatDex.Gen8Moves.ShellSideArm(description.pAttacker, description.pWazaParam, description.pTargets);

        public static void DrainCondition__m210(Section_WazaAdditionalEffect self, ActionDesc actionDesc, WazaParam move,
            BTL_POKEPARAM attacker, BTL_POKEPARAM defender, ushort damage)
        {
            if (WAZADATA.GetCategory(move.wazaID) == Pml.WazaData.WazaCategory.DRAIN
                && WAZADATA.GetSick(move.wazaID) != Pml.WazaData.WazaSick.WAZASICK_NONE)
                self.GetSectionContainer().GetSection_WazaAdditionalEffect_Target().addSick(move, attacker, defender);
        }

        public static void SideEffect__m210(Section_SideEffect_Add self, Section_SideEffect_Add.Result result, ref Section_SideEffect_Add.Description desc)
        {
            if (result.isSuccessed)
                global::NatDex.Gen9Abilities.SideEffectStarted(self.m_pEventLauncher, desc.side, desc.effect);
        }

        public static void KeepMarks__m210(ServerCommandPutter commands, byte pokeID) => global::NatDex.Gen9Moves.KeepMarks(commands, pokeID);
    }
}
