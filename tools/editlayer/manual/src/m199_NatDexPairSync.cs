// PC platform layer: retain the server's doubles damage timing.
namespace Dpr.Battle.Logic
{
    internal static class patch_BTL_CLIENT_m199
    {
        public static void Start__m199(BattleViewBase view, BtlPokePos attack, BtlPokePos defender,
            Pml.WazaNo move, byte type, Pml.WazaData.WazaTarget range, BtlvWazaEffect_TurnType turn,
            byte count, bool sync, bool giant, BTL_CLIENT client, int[] args)
        {
            // The generated client branches on args[6] but sends two literal
            // false values to the view. Both ACT_WAZA_EFFECT writers put sync
            // and G-Shock in slots 6 and 7. Let the damage command start the
            // view when requested, so m194 sees only the confirmed hit list.
            if ((int)move is 856 or 902 && args != null && args.Length >= 8 &&
                view.GetBattleRule() == BtlRule.BTL_RULE_DOUBLE && global::NatDexFossils.On)
            {
                sync = args[6] != 0;
                giant = args[7] != 0;
            }
            view.CMD_ACT_WazaEffect_Start(attack, defender, move, type, range, turn, count, sync, giant);
        }

        // The same method's range: Expanding Force without a target hits both opponents.
        public static Pml.WazaData.WazaTarget Range__m199(Pml.WazaNo waza, BTL_POKEPARAM attacker, BTL_CLIENT client, int[] args) =>
            (int)waza == global::NatDex.Gen8Moves.EXPANDING_FORCE && (BtlPokePos)args[1] == BtlPokePos.POS_NULL
                ? Pml.WazaData.WazaTarget.TARGET_ENEMY_ALL : calc.GetWazaTarget(waza, attacker);
    }
}
