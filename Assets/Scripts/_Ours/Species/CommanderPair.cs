#if !SWITCH
// PC platform layer: Commander in doubles.
using Dpr.Battle.Logic;
using Pml.WazaData;
using Args = Dpr.Battle.Logic.EventFactor.EventHandlerArgs;
using Handler = Dpr.Battle.Logic.EventFactor.EventHandlerTable;

namespace NatDex
{
    public static class CommanderPair
    {
        // The four-byte continuous flag buffer is mirrored by battle commands and
        // cleared on departure. Leave 25 alone (the engine's NULL sentinel).
        // 28 is Gen9Moves.DollOnly. FormB / FormC: the form of the Tatsugiri a Dondozo carries (neither: the first), which Violet
        // keeps with Dondozo's flag, so Order Up still knows it when that Tatsugiri has fainted.
        const ContFlag Inside = (ContFlag)26, Carrying = (ContFlag)27, FormB = (ContFlag)29, FormC = (ContFlag)30;
        // This id belongs to the overlay. The normal SET lookup indexes a fixed array.
        public const ushort Message = 2015;
        const int Tatsugiri = 978, Dondozo = 977, OrderUp = 856;
        public static bool Hidden(BTL_POKEPARAM member) => member != null && member.CONTFLAG_Get(Inside);
        internal static bool Paired(BTL_POKEPARAM member) => Hidden(member) || member.CONTFLAG_Get(Carrying);

        // The visual slot is selected from the same live pair as the stat boost.
        // A mere ally of the right species is insufficient (e.g. suppressed ability).
        public static int OrderUpForm(BTL_POKEPARAM user,BTL_POKEPARAM ally) =>
            user!=null && user.GetMonsNo()==Dondozo && user.CONTFLAG_Get(Carrying) &&
            Hidden(ally) && ally.GetMonsNo()==Tatsugiri && !ally.IsDead() ? ally.GetFormNo()%3 : -1;

        static readonly Handler[] events =
        {
            new Handler(EventID.MEMBER_IN, Join),
            new Handler(EventID.CHANGE_TOKUSEI_AFTER, Join),
            new Handler(EventID.NOTIFY_DEAD, Leave),
            new Handler(EventID.MEMBER_OUT_FIXED, Leave),
            new Handler(EventID.NIGERU_FORBID, Trap)
        };
        public static Handler[] Handlers(ref EventPriority priority) => events;

        static void Join(in Args args, byte id)
        {
            if (!Mega.MegaOptions.On) return;
            var fish = Common.GetPokeParam(args, id);
            if (fish.GetMonsNo() != Tatsugiri || fish.IsDead() || fish.HENSIN_Check() || Paired(fish))
                return;
            var positions = new ExPokePos(ExPokePos.ExPosType.AREA_FRIENDS, Common.GetExistFrontPokePos(args, id));
            var ids = new byte[6];
            int count = Common.ExpandExistPokeID(args, positions, ids);
            for (int i = 0; i < count; i++)
            {
                var ally = Common.GetPokeParam(args, ids[i]);
                if (ally.GetMonsNo() != Dondozo || ally.IsDead() || ally.HENSIN_Check() || Paired(ally))
                    continue;
                var commands = args.pSectionContainer.m_section_FromEvent_SetContFlag.m_pServerCmdPutter;
                var notice = new Section_FromEvent_Message.Description { pokeID = id, isDisplayTokuseiWindow = true };
                notice.message.Setup(BtlStrType.BTL_STRTYPE_SET, Message);
                notice.message.AddArg(id);
                notice.message.AddArg(ids[i]);
                Common.Message(args, notice);
                commands.SetContFlag(fish, Inside);
                commands.SetContFlag(ally, Carrying);
                int form = fish.GetFormNo() % 3;
                if (form != 0) commands.SetContFlag(ally, form == 1 ? FormB : FormC);
                commands.Act_TameWazaHide(id, true);
                // MULTI5 expands only in the move path. Ability events take one
                // stat at a time, with each stage cap checked independently.
                for (var stat = WazaRankEffect.ATTACK; stat <= WazaRankEffect.AGILITY; stat++)
                    Boost(args, id, ids[i], stat, 2);
                PcPlatform.PcTest.Probe("commander_join");
                return;
            }
        }

        static void Boost(in Args args, byte source, byte target, WazaRankEffect stat, sbyte stages)
        {
            var change = new Section_FromEvent_RankEffect.Description
            {
                pokeID = source, targetPokeCount = 1, rankType = stat, rankVolume = stages,
                isDisplayTokuseiWindow = false
            };
            change.targetPokeID[0] = target;
            Common.RankEffect(args, change);
        }

        // Order Up: once it has worked, the user's stat by the form of the Tatsugiri it carries or carried: Violet reads Dondozo's own
        // flag, which stays when that Tatsugiri faints. A handler of the move, not of Commander, which goes with its holder.
        static Handler[] s_orderUp;
        public static Handler[] ADD_OrderUp() => s_orderUp ?? (s_orderUp = new[] { new Handler(EventID.WAZA_EXECUTE_EFFECTIVE, Order) });
        static void Order(in Args args, byte id)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != id) return;
            var user = Common.GetPokeParam(args, id);
            if (!user.CONTFLAG_Get(Carrying)) return;
            Boost(args, id, id, user.CONTFLAG_Get(FormB) ? WazaRankEffect.DEFENCE :
                user.CONTFLAG_Get(FormC) ? WazaRankEffect.AGILITY : WazaRankEffect.ATTACK, 1);
            PcPlatform.PcTest.Probe("commander_order");
        }

        static void Leave(in Args args, byte id)
        {
            byte outId = (byte)Common.GetEventVar(args, EventVar.Label.POKEID);
            var fish = Common.GetPokeParam(args, id);
            if (!Hidden(fish) || !Common.IsFriendPokeID(args, id, outId)) return;
            var ally = Common.GetPokeParam(args, outId);
            if (!ally.CONTFLAG_Get(Carrying)) return;
            var commands = args.pSectionContainer.m_section_FromEvent_SetContFlag.m_pServerCmdPutter;
            commands.ResetContFlag(ally, Carrying);
            commands.ResetContFlag(fish, Inside);
            commands.Act_TameWazaHide(id, false);
            PcPlatform.PcTest.Probe("commander_leave");
        }

        static void Trap(in Args args, byte id)
        {
            byte target = (byte)Common.GetEventVar(args, EventVar.Label.POKEID);
            if (Hidden(Common.GetPokeParam(args, id)) && Paired(Common.GetPokeParam(args, target)))
                Common.RewriteEventVar(args, EventVar.Label.FAIL_FLAG, 1);
        }

        // ---- neither of the two leaves the field, by any way: Violet's "may be switched" is false while a battler has either flag. It asks
        // that for the switch menu, U-turn and the like, Eject Button and Eject Pack, Roar and Red Card, and Shed Tail (Gen9Moves).
        // Dondozo stays bound after its Tatsugiri has fainted; only its own leaving frees the other. ----

        /// <summary>A switch out by a move, an item or an ability does not happen.</summary>
        public static bool Stays(BTL_POKEPARAM member)
        {
            if (!Paired(member)) return false;
            PcPlatform.PcTest.Probe("commander_stays");
            return true;
        }

        /// <summary>A trainer's AI does not aim at a hidden Tatsugiri: no move there gets a score.</summary>
        public static void IgnoreHidden(AiWazaJudge judge)
        {
            for (int pos = 0; pos < 4; pos++)
            {
                if (!Hidden(judge.m_pBattleEnv.GetPokeCon().GetFrontPokeDataConst((BtlPokePos)pos))) continue;
                for (int waza = 0; waza < 4; waza++)
                {
                    judge.m_wazaScoreStatus[pos][waza] = AiWazaJudge.ScoreStatus.STATUS_DISCOURAGE;
                    judge.m_wazaScore[pos][waza] = AiWazaJudge.SCORE_DISCOURAGE;
                }
                PcPlatform.PcTest.Probe("commander_ai_ignores");
            }
        }
    }
}
#endif
