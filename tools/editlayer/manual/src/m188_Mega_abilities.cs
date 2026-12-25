// Manual hooks for abilities used by imported forms. A commanding partner cannot
// choose an action or be hit even by moves that normally bypass concealment.
namespace Dpr.Battle.Logic
{
    internal static class patch_Abilities_m188
    {
        public static bool Force__m188(BTL_CLIENT self, BTL_POKEPARAM member, ref BTL_ACTION_PARAM action, bool result)
        {
            if (!NatDex.CommanderPair.Hidden(member)) return result;
            BTL_ACTION.SetSkip(ref action, member.GetID());
            return true;
        }

        public static void Targets__m188(Section_CheckWazaAvoid_ByHide self, Section_CheckWazaAvoid_ByHide.Result result,
            ref Section_CheckWazaAvoid_ByHide.Description desc)
        {
            var targets = desc.targets;
            targets.SeekStart();
            BTL_POKEPARAM next;
            while ((next = targets.SeekNext()) != null)
            {
                if (!NatDex.CommanderPair.Hidden(next)) continue;
                bool say = desc.wazaParam.canInvalidMessageDisplay(targets.GetCount());
                targets.Remove(next);
                if (say) self.m_pServerCmdPutter.Message_WazaAvoid(next, desc.wazaParam.wazaID);
            }
            targets.SeekStart();
        }

        // The Gen 9 rows of Violet's ability table (read at run time there; its columns agree with BDSP's lists on every older
        // ability): what Mold Breaker ignores, what cannot be copied, handed on or swapped, what cannot be replaced, and what a
        // transformed Pokemon does not get.
        public static bool Breakable__m188(Pml.TokuseiNo id, bool result) => result || (int)id switch
        {
            NatDex.Gen9Abilities.THERMAL_EXCHANGE or NatDex.Gen9Abilities.PURIFYING_SALT or NatDex.Gen9Abilities.WELL_BAKED_BODY
                or NatDex.Gen9Abilities.WIND_RIDER or NatDex.Gen9Abilities.GUARD_DOG or NatDex.Gen9Abilities.GOOD_AS_GOLD
                or NatDex.Gen9Abilities.VESSEL_OF_RUIN or NatDex.Gen9Abilities.SWORD_OF_RUIN or NatDex.Gen9Abilities.TABLETS_OF_RUIN
                or NatDex.Gen9Abilities.BEADS_OF_RUIN or NatDex.Gen9Abilities.ARMOR_TAIL or NatDex.Gen9Abilities.EARTH_EATER
                or NatDex.Gen9Abilities.MINDS_EYE or NatDex.Gen9Abilities.TERA_SHELL => true,
            35 => NatDex.Gen9Abilities.IlluminateOn,
            _ => false
        };

        // Role Play and Doodle, Receiver, Entrainment, Trace and Skill Swap: one list for all five.
        public static bool NoCopy__m188(Pml.TokuseiNo id, bool result) => result || (int)id is AS_ONE_ICE or AS_ONE_SHADOW
            or NatDex.Gen9Abilities.ZERO_TO_HERO or NatDex.Gen9Abilities.COMMANDER or NatDex.Gen9Abilities.PROTOSYNTHESIS
            or NatDex.Gen9Abilities.QUARK_DRIVE or NatDex.Gen9Abilities.ASPECT_TEAL or NatDex.Gen9Abilities.ASPECT_HEARTHFLAME
            or NatDex.Gen9Abilities.ASPECT_WELLSPRING or NatDex.Gen9Abilities.ASPECT_CORNERSTONE or NatDex.Gen9Abilities.TERA_SHIFT
            or NatDex.Gen9Abilities.TERA_SHELL or NatDex.Gen9Abilities.TERAFORM_ZERO or 310;
        const int AS_ONE_ICE = 266, AS_ONE_SHADOW = 267;

        // Trace's check, whole: Role Play's list (with ours) except Wonder Guard. It and Entrainment's have the same code in the game, and
        // the generator, which writes a call for code that another hooked method holds, made each call the other: an endless loop that ended
        // the game on Trace and Entrainment. Entrainment's calls this one, so one body of its own is enough.
        public static bool Trace__m188(Pml.TokuseiNo id, out bool __result)
        {
            __result = id != Pml.TokuseiNo.HUSIGINAMAMORI && tables.CheckNarikiriFailTokusei(id);
            return true;       // (skip the generated body)
        }

        // Worry Seed, Simple Beam, Entrainment and Mummy cannot replace these (Tera Shell and Teraform Zero can be replaced).
        public static bool NeverChange__m188(Pml.TokuseiNo id, bool result) => result || (int)id is AS_ONE_ICE or AS_ONE_SHADOW
            or NatDex.Gen9Abilities.ZERO_TO_HERO or NatDex.Gen9Abilities.TERA_SHIFT;

        public static bool NotTransformed__m188(Pml.TokuseiNo id, bool result) => result || (int)id is NatDex.Gen9Abilities.ZERO_TO_HERO
            or NatDex.Gen9Abilities.PROTOSYNTHESIS or NatDex.Gen9Abilities.QUARK_DRIVE or NatDex.Gen9Abilities.ASPECT_TEAL
            or NatDex.Gen9Abilities.ASPECT_HEARTHFLAME or NatDex.Gen9Abilities.ASPECT_WELLSPRING
            or NatDex.Gen9Abilities.ASPECT_CORNERSTONE or NatDex.Gen9Abilities.TERA_SHIFT;
    }
}
