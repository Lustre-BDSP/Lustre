// PC platform layer: Z-Move selection, usage and attack category.
using Pml;
namespace Dpr.Battle.Logic
{
    internal static class patch_UltraZMove_m192
    {
        public static WazaNo Resolve__m192(PokeAction action, Section_WazaExecStart section)
            => global::Mega.UltraZMove.Resolve(action, section);

        public static void Announce__m192(Section_WazaExecStart section, BTL_POKEPARAM user, WazaNo original,
            WazaNo move, BtlPokePos target)
            => global::Mega.UltraZMove.Announce(section, user, original, move);

        // Every move's called-move event: a pending status Z resolves right before it (as in Ultra Sun), and a damaging move it
        // calls becomes that move's Z-Move.
        public static bool ReqWaza__m192(EventLauncher launcher, BTL_POKEPARAM attacker, WazaNo original, BtlPokePos target,
            REQWAZA_WORK work, Section_WazaExecStart section)
        {
            bool z = global::Mega.UltraZMove.StartStatus(section, attacker, original);
            bool ok = launcher.Event_GetReqWazaParam(attacker, original, target, work);
            if (z && ok && global::Mega.UltraZMove.UpgradeCalled(attacker, original, work.wazaID) is var called && called != WazaNo.NULL)
                work.wazaID = called;
            return ok;
        }

        // Reuse the engine's Protect damage modifier and message without
        // classifying the attack as a Max Move during target or PP selection.
        public static bool Guard__m192(BTL_POKEPARAM user, EventLauncher self, BTL_POKEPARAM attacker,
            BTL_POKEPARAM defender, WazaParam move, Pml.Battle.TypeAffinity.AffinityID affinity, int ratio,
            bool critical, bool fixedRoll, bool substitute, BtlWeather weather, ref ushort damage)
            => user.IsGMode() || (tables.IsZWaza(move.wazaID) && global::Mega.MegaOptions.On);

        // Generic Z-Moves have placeholder power. Keep the base slot
        // available for PP and take its per-move power from the USUM pack.
        public static uint Power__m192(WazaNo move, EventLauncher self, WazaNo current, WazaNo original,
            WazaNo source, int priority, BTL_POKEPARAM attacker, WazaParam destination)
            => global::Mega.UltraZMove.Power(move, original, WAZADATA.GetPower(move), attacker);

        // Photon Geyser already chooses the stronger stat and suspends
        // breakable defensive abilities only for the duration of the attack.
        public static Handler.Waza.HandlerGetFunc Handlers__m192(WazaNo move)
            => global::Mega.MegaBattle.ZHandlers(move);
    }
}
