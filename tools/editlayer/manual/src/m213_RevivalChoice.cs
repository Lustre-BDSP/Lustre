// Manual hooks for Revival Blessing's choice (NatDex.RevivalChoice, which explains the route). OURS. Each asks RevivalChoice first: without a
// request marked as a revival the game's own code runs as it is.
namespace Dpr.Battle.Logic
{
    internal static class patch_Revival_m213
    {
        public static unsafe void Mark__m213(ServerRequestGenerator self, void** data, ref uint dataSize, ServerRequest serverReq, uint serialNo) =>
            global::NatDex.RevivalChoice.Mark(self, serverReq);

        public static bool Answer__m213(Section_Root_InterruptPokeChange self, PokeActionContainer pokeActionContainer) =>
            global::NatDex.RevivalChoice.Answer(self, pokeActionContainer);

        // the party screen's step: SEQ_INIT is 0; the forced mode is U-turn's stop, the other a fainted Pokemon's replacement
        public static void ScreenBegin__m213(BTL_CLIENT self, ref int seq, bool bForceChangeMode)
        {
            if (seq == 0) global::NatDex.RevivalChoice.Begin(self, bForceChangeMode);
        }
        public static void ScreenEnd__m213(BTL_CLIENT self, ref int seq, bool bForceChangeMode, bool result)
        {
            if (result) global::NatDex.RevivalChoice.End(self);
            else global::NatDex.RevivalChoice.ScreenOpened(self);
        }

        public static byte Candidates__m213(BTL_CLIENT self, byte[] list, byte numFrontPos, byte count) =>
            global::NatDex.RevivalChoice.Candidates(self, list, count);
        public static bool TimeOut__m213(BTL_CLIENT self) => global::NatDex.RevivalChoice.TimeOut(self);
        public static unsafe bool Rank__m213(BTL_CLIENT self, byte* list, byte numPoke, BTL_POKEPARAM target, BtlPokePos posForCheckEffect) =>
            global::NatDex.RevivalChoice.Rank(self, list, numPoke, target);

        // the AI's step is one call, for both kinds of stop: the fifth position byte is 0 for a replacement (RevivalChoice.Mark)
        public static void AiBegin__m213(BTL_CLIENT self, ref int seq) => global::NatDex.RevivalChoice.Begin(self, true);
        public static void AiEnd__m213(BTL_CLIENT self, ref int seq, bool result) => global::NatDex.RevivalChoice.End(self);
    }
}
namespace Dpr.UI
{
    internal static class patch_PokemonBattleWindow_m213
    {
        public static void Tell__m213(PokemonBattleWindow self, float deltaTime) => global::NatDex.RevivalChoice.Tell(self);
        public static bool Pick__m213(PokemonBattleWindow self, Dpr.Battle.Logic.BTL_POKEPARAM pokeParam, PokemonBattleWindow.PositionType posType) =>
            Lacks(self, pokeParam) || global::NatDex.RevivalChoice.Pick(self, pokeParam, posType);
        // (National Dex: one the import lacks does not fight - m263 - and the page says so)
        static bool Lacks(PokemonBattleWindow self, Dpr.Battle.Logic.BTL_POKEPARAM pokeParam)
        {
            if (!global::NatDex.Missing.SitsOutOfBattle(pokeParam.GetSrcDataConst()) || global::NatDex.RevivalChoice.IsRevival(self._selParam)) return false;
            global::NatDex.RevivalChoice.Say(self, global::NatDex.Missing.BattleRefusal);
            return true;
        }
        public static System.Collections.Generic.List<ContextMenuItem.Param> Menu__m213(PokemonBattleWindow self, Dpr.Battle.Logic.BTL_POKEPARAM pokeParam,
            PokemonPartyItem partyItem, System.Collections.Generic.List<ContextMenuItem.Param> items)
        {
            global::NatDex.RevivalChoice.Menu(self, items);
            return items;
        }
    }
}
