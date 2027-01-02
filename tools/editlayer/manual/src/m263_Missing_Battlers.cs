// MANUAL (edit layer, ours - National Dex): a Pokemon the installed import lacks does not fight while anybody else of the party can (NatDex.Missing).
// The game passes an Egg over wherever it picks, counts or offers battlers. IsFightEnable and CheckCanBattlePokemonParam ask it for most of them (hooked,
// they are calls in the generated code and not compiled into their callers), the others ask themselves. So each of these calls of IsEgg says yes for such a Pokemon too: in the battle by what was settled when its
// parties were made, in the field and in the Box beside the player's party as it is now, in the Pokemon choice of a facility always.
// Its slot on the battle's party page says why it cannot come in (m213, which has that page's hook). Counted and released elsewhere: PokeParty.GetMemberCountEx, BoxWindow.OnContextMenu
// (clean-room files), the Nuzlocke rules, Lumi.Encounters.CheckRepel.
namespace NatDex
{
    internal static class patch_Missing_m263
    {
        public static void Party__m263(Dpr.Battle.Logic.POKECON self, byte clientID, Pml.PokeParty srcParty) => Missing.BattleParty(srcParty);

        public static bool Battle__m263(Pml.PokePara.CoreParam __recv, Pml.PokePara.EggCheckType type) => __recv.IsEgg(type) || Missing.SitsOutOfBattle(__recv);
        // The places in front are the party's first ones, and the battle asks there only for a fainted Pokemon: with nobody left for the second one of a
        // double battle such a Pokemon would stand on it. So in the battle it counts as fainted; its HP stay as they are, and a Revive does not take them for 0.
        public static bool Down__m263(Dpr.Battle.Logic.BTL_POKEPARAM self, bool result) => result || Missing.SitsOutOfBattle(self.GetSrcDataConst());
        public static bool Fainted__m263(Dpr.Battle.Logic.BTL_POKEPARAM __recv) => Missing.HasNoHp(__recv);
        // The game loads a model for every place of a double battle and tells of both. Loaded it is, but not shown, has no gauge and is not in "Go!".
        public static void Model__m263(Dpr.Battle.View.Objects.BOPokemon self)
        {
            if (Missing.SitsOutOfBattle(self.Param)) self.IsVisibleTame = false;
        }
        public static bool Go__m263(Dpr.Battle.Logic.BattleStr self, int strID, int[] args, out Dpr.Message.MessageTextParseDataModel __result)
        {
            __result = null;
            if (strID != (int)global::BTL_STRID_STD.PutDouble || args == null || args.Length < 2) return false;
            var second = Dpr.Battle.View.BattleViewCore.Instance.ViewSystem.GetBattlePokeParam(Dpr.Battle.Logic.BtlvPos.BTL_VPOS_NEAR_2);
            if (second == null || !Missing.SitsOutOfBattle(second.GetSrcDataConst())) return false;
            __result = self.MakeStringStdWithArgArray((int)global::BTL_STRID_STD.PutSingle, new[] { args[0] });
            return true;
        }
        public static void Gauge__m263(Dpr.Battle.View.UI.BUIStatusWindow self, Dpr.Battle.Logic.BTL_PARTY party, Dpr.Battle.Logic.BTL_POKEPARAM param, bool isImmediate, bool isUpPosition)
        {
            if (Missing.SitsOutOfBattle(param.GetSrcDataConst())) self.DoDisplay = false;
            global::PcPlatform.PcSigns.Plate(self, param);      // (a shiny and an Alpha sign behind the name, an option: m281)
        }
        public static bool Field__m263(Pml.PokePara.CoreParam __recv, Pml.PokePara.EggCheckType type) =>
            __recv.IsEgg(type) || Missing.SitsOut(__recv, PlayerWork.playerParty);
        public static bool Facility__m263(Pml.PokePara.CoreParam __recv, Pml.PokePara.EggCheckType type) => __recv.IsEgg(type) || Missing.Keeps(__recv);
        // (the Battle Tower counts who could enter, in the Boxes too)
        public static bool Boxed__m263(Dpr.EvScript.EvDataManager __recv, Pml.PokePara.PokemonParam param) => __recv.CheckValidPokemonParam(param) && !Missing.Keeps(param);
    }
}
