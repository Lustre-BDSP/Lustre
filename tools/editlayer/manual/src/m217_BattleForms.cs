// MANUAL (edit layer, OURS): the forms a Pokemon has in battle only, from its first moment there (Xerneas, Zacian and
// Zamazenta with their Rusted item; NatDex.FormAbilities): the battler is made from that form, and the party gets its own back.
// Held items above the game's own list stay with their Pokemon (NatDex.LaterItems). And Relic Song's form change, whose handler BDSP left empty.
using Dpr.Battle.Logic;

namespace Dpr.Battle.Logic
{
    internal static class patch_BattleForms_m217
    {
        public static void Start__m217(BTL_POKEPARAM self, ref BTL_POKEPARAM.SetupParam setup) =>
            global::NatDex.FormAbilities.SetupStart(self, setup.srcParam);
        public static void Made__m217(BTL_POKEPARAM self, ref BTL_POKEPARAM.SetupParam setup)
        {
            global::NatDex.LaterItems.Keep(self, setup.srcParam);
            global::NatDex.FormAbilities.SetupEnd(self);
        }
        public static void Reflect__m217(BTL_POKEPARAM self, bool defaultForm) => global::NatDex.FormAbilities.Reflect(self);
        public static void Song__m217(in EventFactor.EventHandlerArgs args, byte pokeID) => global::NatDex.FormAbilities.RelicSong(args, pokeID);
    }
}
