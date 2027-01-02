// MANUAL (edit layer, 2026-12-31, OURS): the fight against a wild Terastallized Pokemon (NatDex.TeraWildBattle, off unless the option brought one).
// More of it is called from hooks that were there: the end of a turn (m274), balls (m108, m041, m261), the crown and the breaking crystal (m276, m193) and the
// shards afterwards (m001).
namespace Dpr.Battle.Logic
{
    internal static class patch_TeraWild_m280
    {
        public static void Joins__m280(MainModule self, BattleEnv battleEnv, byte clientID, bool forServer) => global::NatDex.TeraWildBattle.Joins(self, battleEnv, clientID);
        public static void Hit__m280(EventLauncher self, BTL_POKEPARAM attacker, BTL_POKEPARAM defender, bool isWazaDamage, ref ushort damage) =>
            global::NatDex.TeraWildBattle.Hit(defender, isWazaDamage, ref damage);
        public static bool NoKnockOut__m280(BTL_POKEPARAM target) => global::NatDex.TeraWildBattle.NoKnockOut(target, target.IsGMode());
    }
}
