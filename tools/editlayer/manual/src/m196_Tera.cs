// PC platform layer: pass battle-local Terastallization state to the type checks and the move power (Violet's 60-power
// floor).
namespace Dpr.Battle.Logic
{
    internal static class patch_Pokemon_m196
    {
        public static PokeTypePair Defense__m196(BTL_POKEPARAM self, PokeTypePair value) =>
            global::NatDex.TeraCommands.Defense(self, value);
        public static bool Matches__m196(BTL_POKEPARAM self, byte type, bool value) =>
            global::NatDex.TeraCommands.Matches(self, type, value);
        public static void Faint__m196(BTL_POKEPARAM self) =>
            global::NatDex.TeraCommands.Faint(self);
    }

    internal static class patch_Event_m196
    {
        public static int Ratio__m196(EventLauncher self, BTL_POKEPARAM user, byte type, int value) =>
            global::NatDex.TeraCommands.Ratio(user, type, value);
        public static ushort Power__m196(EventLauncher self, BTL_POKEPARAM attacker, BTL_POKEPARAM defender, WazaParam move, ushort value) =>
            global::NatDex.TeraCommands.Power(attacker, move, value);
        // Once per damaging move, after every target and hit: Violet's Stellar mark.
        public static void MoveDone__m196(EventLauncher self, BTL_POKEPARAM attacker, PokeSet targets, WazaParam move, bool delayed) =>
            global::NatDex.TeraCommands.MoveDone(attacker, move, delayed);
    }

    // A Stellar move is typeless to BDSP's chart; it is super effective on a Terastallized target.
    internal static class patch_Affinity_m196
    {
        public static void Affinity__m196(Section_CheckWazaDamageAffinity self, Section_CheckWazaDamageAffinity.Result result,
            in Section_CheckWazaDamageAffinity.Description description) =>
            result.typeAffinity = global::NatDex.TeraCommands.Affinity(description.attacker, description.defender,
                description.wazaParam, global::NatDex.Gen9Abilities.ShellMove(description.attacker, description.defender,
                    description.wazaParam, result.typeAffinity));
    }
    // Tera Shell's line: once per move, from the move's own affinity pass (the battle simulator calls the affinity section
    // directly and never shows it).
    internal static class patch_TypeAffinity_m196
    {
        public static void Start__m196(Section_CheckTypeAffinity self, Section_CheckTypeAffinity.Result result,
            ref Section_CheckTypeAffinity.Description description) => global::NatDex.Gen9Abilities.ShellAnnounceStart();
        public static void Shell__m196(Section_CheckTypeAffinity self, Section_CheckTypeAffinity.Result result,
            in Section_CheckTypeAffinity.Description description) =>
            global::NatDex.Gen9Abilities.ShellAnnounce(self, description.attacker);
    }
    // Violet's type-change and type-add sections end without a change when the target is Terastallized. Soak, Reflect Type,
    // Conversion, Burn Up's and Double Shock's type loss (the change section), Forest's Curse and Trick-or-Treat (the add
    // section) reach them there; BDSP's own users of the two sections are held the same way.
    internal static class patch_TypeChange_m196
    {
        public static bool Change__m196(Section_FromEvent_ChangePokeType self, Section_FromEvent_ChangePokeType.Result result,
            in Section_FromEvent_ChangePokeType.Description description)
        {
            if (!global::NatDex.TeraCommands.TypeLocked(self.m_pBattleEnv, description.pokeID)
                && !global::NatDex.FormAbilities.FixedType(self.m_pBattleEnv.GetPokeCon().GetPokeParam(description.pokeID).GetMonsNo())) return false;
            result.isSuccessed = false;
            return true;
        }
    }

    internal static class patch_TypeExtend_m196
    {
        public static bool Extend__m196(Section_FromEvent_ExtendPokeType self, Section_FromEvent_ExtendPokeType.Result result,
            in Section_FromEvent_ExtendPokeType.Description description)
        {
            if (!global::NatDex.TeraCommands.TypeLocked(self.m_pBattleEnv, description.pokeID)) return false;
            result.isSuccessed = false;
            return true;
        }
    }
}

namespace Dpr.Battle.View.Systems
{
    internal static class patch_BattleViewSystem_m196
    {
        // BDSP's faint starts here; a Terastallized Pokemon's crown fade and crystal debris wait for it, and the
        // battle framing keeps the faint camera out of a large imported body (a Lustre fit).
        public static void DeadAct__m196(BattleViewSystem self, global::Dpr.Battle.Logic.BtlPokePos pokePos, bool isKillCountEffectExist)
        {
            var position = self.BtlPosToViewPos(pokePos);
            global::NatDex.TeraCommands.DeadAct(position);
            var model = self.GetPokeModel(position);
            if (model != null) global::PcPlatform.PcBattleFraming.Faint(model.gameObject);
        }

        // Let the battle prepare its own targets, ball, seals, and faint state.
        // Delay only the visual sequence, keeping deletion in CMD_WaitDeadAct.
        public static void Start__m196(BattleViewSystem self,string sequence,bool flag)
        {
            if (self.m_comTargetPoke.Length>0 && self.m_comTargetPoke[0]!=Dpr.Battle.Logic.BtlvPos.BTL_VPOS_ERROR)
            {
                var model=self.GetPokeModel(self.m_comTargetPoke[0]);
                if (model!=null && global::PcPlatform.PcMegaSequence.QueueTeraRecall(model.gameObject,sequence,flag,
                    (int)self.m_effectBallInfo[0].ballId)) return;
            }
            self.PlaySequenceCore(sequence,flag);
        }

        public static bool Wait__m196(BattleViewSystem self,out bool __result)
        {
            __result=false;
            if (self.m_comTargetPoke.Length==0 || self.m_comTargetPoke[0]==Dpr.Battle.Logic.BtlvPos.BTL_VPOS_ERROR ||
                self.m_subSequence!=0) return false;
            var model=self.GetPokeModel(self.m_comTargetPoke[0]);
            if (model==null || !global::PcPlatform.PcMegaSequence.PollTeraRecall(model.gameObject,out string sequence,out bool flag))
                return false;
            if (sequence!=null) self.PlaySequenceCore(sequence,flag);
            return true;
        }
    }
}
