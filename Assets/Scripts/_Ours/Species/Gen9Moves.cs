#if !SWITCH
// National Dex mod: the Gen 9 moves (#827-919) for the battle engine. Written for Lustre from the
// move descriptions and the existing BDSP handlers; several moves (among them Misty Explosion, Fickle Beam, Raging Bull and Ivy Cudgel)
// were later checked against or corrected from what Scarlet / Violet's own handlers do.
// Gen 9 ids are outside BDSP's table. The missing Gen 8 handler for Misty Explosion is explicitly
// gated on the installed National Dex layer because BDSP already defines that move number.
// The move ROWS (power, accuracy, flags, stat changes...) are data: the National Dex import writes them from
// the player's own Violet dump into the mod; the effects that need code are here.
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Dpr.Battle.Logic;
using Pml;
using Pml.WazaData;
using EventHandlerTable = Dpr.Battle.Logic.EventFactor.EventHandlerTable;
using EventHandlerArgs = Dpr.Battle.Logic.EventFactor.EventHandlerArgs;
using W = Dpr.Battle.Logic.Handler.Waza;

namespace NatDex
{
    // Violet shares both explosion death events with Self-Destruct.
    // BDSP's full explosion table would issue a second, self-targeted scene
    // before our already combined field blast and impact. Keep its two logic
    // callbacks only, including the execution-end fallback for a protected foe.
    internal static class MistyExplosion
    {
        internal static bool Enabled => PcPlatform.PcMods.HasModFile("NatDex/natdex.json");
        static readonly EventHandlerTable[] events={
            new EventHandlerTable(EventID.WAZA_DMG_DETERMINE,Damage),
            new EventHandlerTable(EventID.WAZA_EXECUTE_DONE,Done),
            new EventHandlerTable(EventID.WAZA_POWER,Power)
        };
        internal static EventHandlerTable[] Handlers()=>events;

        static void Damage(in EventHandlerArgs args,byte user)
        {
            if (Common.GetEventVar(args,EventVar.Label.POKEID_ATK)!=user) return;
            var battler=Common.GetPokeParam(args,user);
            if (battler.IsDead()) return;
            W.handler_Daibakuhatsu_DmgDetermine(args,user);
            if (battler.IsDead()) PcPlatform.PcTest.Probe("misty_explosion_self");
        }
        static void Done(in EventHandlerArgs args,byte user)
        {
            if (Common.GetEventVar(args,EventVar.Label.POKEID)!=user) return;
            var battler=Common.GetPokeParam(args,user);
            if (battler.IsDead()) return;
            W.handler_Daibakuhatsu_ExeFix(args,user);
            if (battler.IsDead()) PcPlatform.PcTest.Probe("misty_explosion_self");
        }

        // Violet tests the attacker's terrain
        // including its floating state. This is a power ratio, before damage.
        static void Power(in EventHandlerArgs args,byte user)
        {
            if (Common.GetEventVar(args,EventVar.Label.POKEID_ATK)!=user ||
                Common.GetGround(args)!=BtlGround.BTL_GROUND_MIST) return;
            var check=new Section_CheckFloating.Description {
                target=Common.GetPokeParam(args,user),isIncludeHikouType=true
            };
            if (Common.CheckFloating(args,check)) return;
            Common.MulEventVar(args,EventVar.Label.WAZA_POWER_RATIO,0x1800);
            PcPlatform.PcTest.Probe("misty_explosion_terrain");
        }

        // Only the initial ability check omits #802 in BDSP. Keep its
        // priority, suppression, message and skip checks on the same factor.
        static EventHandlerTable[] damp;
        internal static EventHandlerTable[] Damp(ref EventPriority priority)
        {
            var original=Dpr.Battle.Logic.Handler.Tokusei.ADD_Simerike(ref priority);
            if (damp!=null) return damp;
            var table=(EventHandlerTable[])original.Clone();
            for (int i=0;i<table.Length;i++)
                if (table[i].eventID==EventID.WAZA_EXECUTE_CHECK_3RD)
                    table[i]=new EventHandlerTable(table[i].eventID,CheckDamp);
            return damp=table;
        }
        static void CheckDamp(in EventHandlerArgs args,byte holder)
        {
            // Violet adds 802 to 120, 153 and 720. Delegate
            // normal work-slot initialization and all other moves to BDSP.
            Dpr.Battle.Logic.Handler.Tokusei.handler_Simerike(args,holder);
            if (Common.GetEventVar(args,EventVar.Label.WAZAID)!=(int)WazaNo.MISUTOBAASUTO ||
                Common.GetEventVar(args,EventVar.Label.FAIL_CAUSE)!=(int)WazaFailCause.NONE ||
                !Common.RewriteEventVar(args,EventVar.Label.FAIL_CAUSE,(int)WazaFailCause.TOKUSEI)) return;
            Common.SetWorkValue(args,0,1);
            Common.SetWorkValue(args,1,(int)WazaNo.MISUTOBAASUTO);
            PcPlatform.PcTest.Probe("misty_explosion_damp");
        }
    }

    // The presentation consumes the existing damage roll exactly once.
    // Key it by battle and position so a different battler cannot inherit it.
    internal static class FickleBeamView
    {
        static readonly ConditionalWeakTable<object,System.Collections.Generic.HashSet<int>> boosted=new();
        internal static void Record(object battle,int position,bool doubled)
        {
            var slots=boosted.GetOrCreateValue(battle);
            if (doubled) slots.Add(position);
            else slots.Remove(position);
        }
        internal static bool Take(object battle,int position) =>
            boosted.TryGetValue(battle,out var slots) && slots.Remove(position);
    }

    // Shed Tail: half the user's HP for a substitute that stays for the Pokemon that comes in; nothing else is passed on.
    internal static class ShedTail
    {
        internal const int Move=880;
        // Marks that only the substitute is passed on. BDSP's Baton Pass effect has no place for that, so the user carries this flag from the move to the copy, where the m194 hooks read it. A continuous
        // flag is mirrored to every client by the battle's own command, and the copy clears it with the user's other flags.
        internal const ContFlag DollOnly=(ContFlag)28;
        static readonly EventHandlerTable[] handlers={
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA,Use),
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA_NO_TARGET,Use)
        };
        internal static EventHandlerTable[] Handlers()=>handlers;
        internal static bool Passing(BTL_POKEPARAM user)=>user!=null && user.CONTFLAG_Get(DollOnly);

        /// <summary>The user pays half its HP, puts up a substitute and leaves the field.</summary>
        static void Use(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_ATK) != pokeID) return;

            // Two events lead here; only the first one in a move may act, even if it fails.
            if (Common.GetWorkValue(args, 0) != 0) return;
            Common.SetWorkValue(args, 0, 1);

            BTL_POKEPARAM user = Common.GetPokeParam(args, pokeID);

            // These two leave GEN_FLAG alone, so the engine shows its general fail line.
            if (CommanderPair.Paired(user))
            {
                PcPlatform.PcTest.Probe("shed_tail_failed");
                PcPlatform.PcTest.Probe("shed_tail_fail_commander");
                return;
            }
            if (!Common.IsExistBenchPoke(args, pokeID) || Common.IsExistPokeChangeRequest(args))
            {
                PcPlatform.PcTest.Probe("shed_tail_failed");
                return;
            }

            if (user.MIGAWARI_IsExist())
            {
                Say(args, pokeID, BtlStrType.BTL_STRTYPE_SET, (ushort)BTL_STRID_SET.MigawariExist, true);
                FailedWithOwnLine(args, "shed_tail_fail_exist");
                return;
            }

            int maxHp = user.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP);
            int cost = (maxHp + 1) / 2;
            if (user.GetValue(BTL_POKEPARAM.ValueID.BPP_HP) <= cost)
            {
                Say(args, pokeID, BtlStrType.BTL_STRTYPE_STD, (ushort)BTL_STRID_STD.MigawariFail, false);
                FailedWithOwnLine(args, "shed_tail_fail_hp");
                return;
            }

            BtlPokePos place = Common.GetExistFrontPokePos(args, pokeID);
            if (place == BtlPokePos.POS_NULL) return;

            if (!PayHp(args, pokeID, cost)) return;
            PutUpDoll(args, pokeID, place, maxHp);
            Leave(args, pokeID, place);
        }

        static bool PayHp(in EventHandlerArgs args, byte pokeID, int cost)
        {
            var loss = new Section_FromEvent_ShiftHP.Description();
            loss.pokeID = pokeID;
            loss.targetPokeCount = 1;
            loss.targetPokeID[0] = pokeID;
            loss.volume[0] = -cost;
            loss.damageCause = DamageCause.MIGAWARI;
            return Common.ShiftHP(args, loss);
        }

        static void PutUpDoll(in EventHandlerArgs args, byte pokeID, BtlPokePos place, int maxHp)
        {
            // A maximum below 4 would otherwise give a substitute without HP.
            int dollHp = maxHp < 4 ? 1 : maxHp / 4;

            var commands = args.pSectionContainer.m_section_FromEvent_SetContFlag.m_pServerCmdPutter;
            commands.CreateMigawari(pokeID, (ushort)dollHp);
            commands.Act_CreateMigawari(place);
            Say(args, pokeID, BtlStrType.BTL_STRTYPE_SET, BattleText.ShedTail, true);
            PcPlatform.PcTest.Probe("shed_tail_doll_user");
        }

        static void Leave(in EventHandlerArgs args, byte pokeID, BtlPokePos place)
        {
            // The position remembers that something is handed over to whoever comes in there.
            var handOver = new Section_FromEvent_PosEffect_Add.Description();
            handOver.userPokeID = pokeID;
            handOver.effect = BtlPosEffect.BTL_POSEFF_BATONTOUCH;
            handOver.pos = place;
            if (!Common.AddPosEffect(args, handOver)) return;

            // The first flag asks for a hand-over, the second limits it to the substitute.
            Mark(args, pokeID, ContFlag.CONTFLG_BATONTOUCH);
            Mark(args, pokeID, DollOnly);

            // Pursuit and the like may not strike the leaving user.
            var change = new Section_FromEvent_MemberChange.Description();
            change.outPokeID = pokeID;
            change.isInterruptDisable = true;
            Common.MemberChange(args, change);

            // HP and substitute are spent by now, so the move counts even if the switch was refused.
            Common.RewriteEventVar(args, EventVar.Label.SUCCESS_FLAG, 1);
            PcPlatform.PcTest.Probe("shed_tail_switch");
        }

        static void Mark(in EventHandlerArgs args, byte pokeID, ContFlag flag)
        {
            var mark = new Section_FromEvent_SetContFlag.Description();
            mark.pokeID = pokeID;
            mark.flag = flag;
            Common.SetContFlag(args, mark);
        }

        static void Say(in EventHandlerArgs args, byte pokeID, BtlStrType kind, ushort line, bool withName)
        {
            var text = new Section_FromEvent_Message.Description();
            text.pokeID = pokeID;
            text.message.Setup(kind, line);
            if (withName) text.message.AddArg(pokeID);
            Common.Message(args, text);
        }

        // The reason was already told, so the engine must not add its general fail line.
        static void FailedWithOwnLine(in EventHandlerArgs args, string reasonProbe)
        {
            Common.RewriteEventVar(args, EventVar.Label.GEN_FLAG, 0);
            PcPlatform.PcTest.Probe("shed_tail_failed");
            PcPlatform.PcTest.Probe(reasonProbe);
        }
    }

    // Corrosive Gas has a move row but needs an uncategorized event
    // before the engine will dispatch the Galar presentation.
    // Every target loses its item, unless that item cannot be taken; such a target gets a line of its own. Targets behind a substitute
    // are not among them: the engine has dropped them before (Sword / Shield shows a line for them, BDSP has no event for it).
    internal static class CorrosiveGas
    {
        internal const int Move=810;
        static readonly EventHandlerTable[] events={
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA,Use)
        };
        public static EventHandlerTable[] Handlers() => events;

        /// <summary>Every target loses its held item for the rest of the battle.</summary>
        static void Use(in EventHandlerArgs args, byte user)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_ATK) != user) return;

            // Look at all targets before the first item goes: losing one can set off
            // reactions that would change the answer for the targets after it.
            var held = new ushort[Common.GetEventVar(args, EventVar.Label.TARGET_POKECNT)];
            bool mayTake = !Common.CheckCantStealWildPoke(args, user);
            bool any = false;
            for (int i = 0; i < held.Length; i++)
            {
                byte target = TargetAt(args, i);
                if (!mayTake || Common.CheckCantChangeItemPoke(args, target)) continue;
                held[i] = Common.GetPokeParam(args, target).GetItem();
                any |= held[i] != 0;
            }

            for (int i = 0; i < held.Length; i++)
            {
                byte target = TargetAt(args, i);
                if (held[i] != 0) Dissolve(args, user, target, held[i]);
                else Unaffected(args, user, target);
            }

            // Each target got its own line, so the general fail line is never wanted.
            Common.RewriteEventVar(args, EventVar.Label.GEN_FLAG, 0);
            Common.RewriteEventVar(args, EventVar.Label.SUCCESS_FLAG, any ? 1 : 0);
        }

        static byte TargetAt(in EventHandlerArgs args, int index)
        {
            return (byte)Common.GetEventVar(args, (EventVar.Label)((int)EventVar.Label.POKEID_TARGET1 + index));
        }

        static void Dissolve(in EventHandlerArgs args, byte user, byte target, ushort item)
        {
            var removal = new Section_FromEvent_SetItem.Description();
            removal.targetPokeID = target;
            removal.userPokeID = user;
            removal.itemID = 0;
            // Not used up by its holder: Recycle and Harvest must not bring it back.
            removal.isConsumeItem = false;
            removal.successMessage.Setup(BtlStrType.BTL_STRTYPE_SET, BattleText.Corrode);
            removal.successMessage.AddArg(user);
            removal.successMessage.AddArg(target);
            removal.successMessage.AddArg(item);

            // When refused, the call has already shown what protected the item.
            if (Common.SetItem(args, removal)) PcPlatform.PcTest.Probe("corrosive_gas_removed");
        }

        static void Unaffected(in EventHandlerArgs args, byte user, byte target)
        {
            var text = new Section_FromEvent_Message.Description();
            text.pokeID = user;
            text.message.Setup(BtlStrType.BTL_STRTYPE_SET, BattleText.CorrodeFail);
            text.message.AddArg(target);
            Common.Message(args, text);
            PcPlatform.PcTest.Probe("corrosive_gas_failed");
        }
    }

    public static class Gen9Moves
    {
        public const int FIRST = 827, LAST = 919;
        const int TRUE = 1;

        // Gen 9 move ids (Scarlet / Violet numbering, = the National Dex mod's WazaTable rows)
        public const int DIRE_CLAW = 827, POWER_SHIFT = 829, RAGING_FURY = 833, SILK_TRAP = 852,
            AXE_KICK = 853, LAST_RESPECTS = 854, POPULATION_BOMB = 860, MORTAL_SPIN = 866, DOODLE = 867, RAGING_BULL = 873,
            PSYBLADE = 875, HYDRO_STEAM = 876, RUINATION = 877, COLLISION_COURSE = 878, ELECTRO_DRIFT = 879, SNOWSCAPE = 883,
            RAGE_FIST = 889, DOUBLE_SHOCK = 892, COMEUPPANCE = 894, ELECTRO_SHOT = 905, FICKLE_BEAM = 907,
            BURNING_BULWARK = 908, THUNDERCLAP = 909, HARD_PRESS = 912, TEMPER_FLARE = 915, SUPERCELL_SLAM = 916,
            STONE_AXE = 830, CEASELESS_EDGE = 845, LUNAR_BLESSING = 849, TAKE_HEART = 850, ICE_SPINNER = 861, FILLET_AWAY = 868,
            TIDY_UP = 882, GIGATON_HAMMER = 893, BLOOD_MOON = 901, IVY_CUDGEL = 904, DRAGON_CHEER = 913, ALLURING_VOICE = 914,
            UPPER_HAND = 918, GLAIVE_RUSH = 862, REVIVAL_BLESSING = 863, SALT_CURE = 864, CHILLY_RECEPTION = 881,
            SYRUP_BOMB = 903, BARB_BARRAGE = 839, INFERNAL_PARADE = 844, BLEAKWIND_STORM = 846, WILDBOLT_STORM = 847,
            SANDSEAR_STORM = 848, MATCHA_GOTCHA = 902;
        // Sword / Shield moves no shipped or Luminescent handler covers
        public const int STEEL_ROLLER = 798;
        // conditions Gen 9 adds that BDSP's WazaSick has no slot for: a sticky WAZA factor on the AFFECTED Pokemon, its sub ID one
        // no move has (the factor goes when that Pokemon leaves the field - Handler.Waza.RemoveForceAll)
        const ushort MARK_SALT_CURE = 0xF901, MARK_SYRUP_BOMB = 0xF902, MARK_GLAIVE_RUSH = 0xF903, MARK_CHARGE = 0xF904;
        const byte WORKIDX_STICK = 6;     // (Handler.Waza's: a stuck factor outlives its move)
        const int MONS_TAUROS = 128, MONS_OGERPON = 1017;

        // ---- per-battler state the BDSP structures have no room for (one per BTL_POKEPARAM = per battle) ----

        public class State
        {
            public object battle;       // the MainModule it belongs to: POKECON's BTL_POKEPARAMs are reused by later battles
            public int timesHit;        // Rage Fist: hits taken this battle (switching keeps it)
        }
        static readonly ConditionalWeakTable<BTL_POKEPARAM, State> s_state = new ConditionalWeakTable<BTL_POKEPARAM, State>();
        public static State Of(BTL_POKEPARAM bpp, object battle)
        {
            State st = s_state.GetOrCreateValue(bpp);
            if (!ReferenceEquals(st.battle, battle))
            {
                st.battle = battle;
                st.timesHit = 0;
            }
            return st;
        }

        // Section_DamageDetermine (m061): every damaging hit a battler takes itself; a hit its substitute took is left out there
        public static void OnDamaged(BTL_POKEPARAM defender, int damage, object battle)
        {
            if (defender != null && damage > 0)
                Of(defender, battle).timesHit++;
        }
        static void Log(string s) => UnityEngine.Debug.Log("[NatDex] " + s);

        // ---- the table: Waza.NatDex_GrowFuncTable appends these after the shipped (and Luminescent's) entries ----

        public static List<KeyValuePair<int, W.HandlerGetFunc>> Table()
        {
            var t = new List<KeyValuePair<int, W.HandlerGetFunc>>();
            void Add(int no, W.HandlerGetFunc fn) => t.Add(new KeyValuePair<int, W.HandlerGetFunc>(no, fn));
            if (MistyExplosion.Enabled) Add((int)WazaNo.MISUTOBAASUTO,MistyExplosion.Handlers);
            // same effect as an existing move: its handler as is
            Add(POWER_SHIFT, W.ADD_PowerTrick);         // swaps Attack and Defense (= Power Trick)
            Add(RAGING_FURY, W.ADD_Abareru);            // rampages 2-3 turns, then confusion (= Outrage / Thrash)
            // Chloroblast (835) has no handler, as in Violet: its row's HP ratio (-50) is the whole cost, paid once and only
            // on a hit. Mind Blown and Steel Beam carry 0 there, which is why they have one.
            Add(AXE_KICK, W.ADD_Tobigeri);              // misses -> crash damage (= High Jump Kick)
            Add(SUPERCELL_SLAM, ADD_SupercellSlam);     // the same crash, and Body Slam's rule against Minimize
            Add(BARB_BARRAGE, W.ADD_BenomShock);        // double power on a poisoned target (= Venoshock)
            Add(INFERNAL_PARADE, W.ADD_Tatarime);       // double power on a target with a status condition (= Hex)
            Add(BLEAKWIND_STORM, ADD_StormInRain);
            Add(WILDBOLT_STORM, ADD_StormInRain);
            Add(SANDSEAR_STORM, ADD_StormInRain);
            Add(MATCHA_GOTCHA, W.ADD_Nettou);           // thaws its targets (= Scald); its burn is m210's
            Add(MORTAL_SPIN, W.ADD_KousokuSpin);        // clears binds / hazards / Leech Seed (= Rapid Spin); poison is data
            Add(DOODLE, W.ADD_Narikiri);                // user takes the target's ability (= Role Play; the ally part is not done)
            Add(RUINATION, W.ADD_IkariNoMaeba);         // half the target's HP (= Super Fang)
            Add(COMEUPPANCE, W.ADD_MetalBurst);         // 1.5x the damage last taken (= Metal Burst)
            Add(THUNDERCLAP, W.ADD_Fuiuti);             // only if the target readies an attack (= Sucker Punch)
            Add(TEMPER_FLARE, W.ADD_Zidanda);           // double power after a failed move (= Stomping Tantrum)
            // written for Lustre (some checked against Scarlet / Violet)
            Add(DIRE_CLAW, ADD_DireClaw);
            Add(SILK_TRAP, ADD_SilkTrap);
            Add(LAST_RESPECTS, ADD_LastRespects);
            Add(POPULATION_BOMB, ADD_PopulationBomb);
            Add(PSYBLADE, ADD_Psyblade);
            Add(HYDRO_STEAM, ADD_HydroSteam);
            Add(COLLISION_COURSE, ADD_SuperEffectiveBoost);
            Add(ELECTRO_DRIFT, ADD_SuperEffectiveBoost);
            Add(RAGE_FIST, ADD_RageFist);
            Add(DOUBLE_SHOCK, ADD_DoubleShock);
            Add(ELECTRO_SHOT, ADD_ElectroShot);
            Add(FICKLE_BEAM, ADD_FickleBeam);
            Add(BURNING_BULWARK, ADD_BurningBulwark);
            Add(HARD_PRESS, ADD_HardPress);
            Add(RAGING_BULL, ADD_RagingBull);
            Add(IVY_CUDGEL, ADD_IvyCudgel);
            Add(TeraCommands.BlastMove, TeraCommands.BlastHandlers);
            Add(TeraCommands.Starstorm, TeraCommands.StarstormHandlers);
            Add(STONE_AXE, ADD_StoneAxe);
            Add(CEASELESS_EDGE, ADD_CeaselessEdge);
            // Jungle Healing has a Luminescent move row but needs an
            // uncategorized handler before the battle will play its script.
            Add(816, ADD_LunarBlessing);
            Add(CorrosiveGas.Move, CorrosiveGas.Handlers);
            Add(LUNAR_BLESSING, ADD_LunarBlessing);
            Add(TAKE_HEART, ADD_TakeHeart);
            Add(ICE_SPINNER, ADD_IceSpinner);
            Add(STEEL_ROLLER, ADD_SteelRoller);
            Add(FILLET_AWAY, ADD_FilletAway);
            Add(TIDY_UP, ADD_TidyUp);
            Add(DRAGON_CHEER, ADD_DragonCheer);
            Add(ALLURING_VOICE, () => Gen8Moves.IfRoseThisTurn);    // confuses (data: 100%) a target whose stats rose this turn
            Add(UPPER_HAND, ADD_UpperHand);
            Add(SALT_CURE, ADD_SaltCure);
            Add(856, CommanderPair.ADD_OrderUp);
            Add(SYRUP_BOMB, ADD_SyrupBomb);
            Add(GLAIVE_RUSH, ADD_GlaiveRush);
            Add(ShedTail.Move, ShedTail.Handlers);
            Add(CHILLY_RECEPTION, ADD_ChillyReception);
            Add(REVIVAL_BLESSING, ADD_RevivalBlessing);
            Gen8Moves.Register(Add);
            return t;
        }

        // Waza.cctor: Silk Trap and Burning Bulwark count as protect moves for the consecutive-use chance
        public static ushort[] GrowProtectTable(ushort[] table)
        {
            var grown = new ushort[table.Length + 2];
            System.Array.Copy(table, grown, table.Length);
            grown[table.Length] = SILK_TRAP;
            grown[table.Length + 1] = BURNING_BULWARK;
            return grown;
        }

        static bool IsAtk(in EventHandlerArgs args, byte pokeID) => Common.GetEventVar(args, EventVar.Label.POKEID_ATK) == pokeID;

        // The turn events go to every factor once for the field (PokeID.INVALID) and then once per Pokemon in front, so a
        // turn-end handler has to pick out its own: without this a mark acted 3 times a turn in singles and 5 in doubles.
        static bool IsTurnOf(in EventHandlerArgs args, byte pokeID) => Common.GetEventVar(args, EventVar.Label.POKEID) == pokeID;

        static void Probe(string name)
        {
            PcPlatform.PcTest.Probe("gen9_" + name);
        }

        // ---- Dire Claw: poison, paralysis or sleep ----

        const int DireClawPercent = 50;

        static EventHandlerTable[] direClawRows;

        public static EventHandlerTable[] ADD_DireClaw()
        {
            return direClawRows ??= new[]
            {
                new EventHandlerTable(EventID.ADD_SICK, DireClaw_ChooseCondition),
            };
        }

        // Asked once per target. Only the kind of condition is drawn here; whether it is added at all,
        // and whether the target can have it, is the engine's part.
        static void DireClaw_ChooseCondition(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID)) return;

            Pml.PokePara.Sick condition;
            switch (calc.GetRand(3))
            {
                case 0: condition = Pml.PokePara.Sick.DOKU; break;
                case 1: condition = Pml.PokePara.Sick.MAHI; break;
                default: condition = Pml.PokePara.Sick.NEMURI; break;
            }

            Common.RewriteEventVar(args, EventVar.Label.SICKID, (int)condition);
            Common.RewriteEventVar(args, EventVar.Label.ADD_PER, DireClawPercent);

            var duration = Common.GetEventVarAddress(args, EventVar.Label.SICK_CONT_ADRS) as BTL_SICKCONTOBJ;
            if (duration != null) duration.value = calc.MakeDefaultPokeSickCont(condition, pokeID, false);

            Probe("direclaw");
        }

        // ---- Silk Trap and Burning Bulwark: a protection that punishes contact ----

        // The game's own protection code sets this work number to 1 when a hit pierces the protection.
        const int PierceMark = 1;

        static EventHandlerTable[] silkTrapRows;
        static EventHandlerTable[] burningBulwarkRows;

        // Holds off damaging moves only; status moves come through.
        public static EventHandlerTable[] ADD_SilkTrap()
        {
            return silkTrapRows ??= ProtectionRows(
                new EventHandlerTable(EventID.UNCATEGORIZE_WAZA, W.handler_KingShield),
                new EventHandlerTable(EventID.MAMORU_SUCCESS, SilkTrap_HeldOff),
                new EventHandlerTable(EventID.WAZA_DMG_REACTION_L2, SilkTrap_Pierced));
        }

        // Holds off every move. With W.handler_KingShield in the first row status moves would come through.
        public static EventHandlerTable[] ADD_BurningBulwark()
        {
            return burningBulwarkRows ??= ProtectionRows(
                new EventHandlerTable(EventID.UNCATEGORIZE_WAZA, W.handler_Mamoru),
                new EventHandlerTable(EventID.MAMORU_SUCCESS, BurningBulwark_HeldOff),
                new EventHandlerTable(EventID.WAZA_DMG_REACTION_L2, BurningBulwark_Pierced));
        }

        // What every protecting move shares, plus the rows that make up this one.
        static EventHandlerTable[] ProtectionRows(EventHandlerTable whatIsHeldOff, EventHandlerTable onHeldOff, EventHandlerTable onPierced)
        {
            return new[]
            {
                new EventHandlerTable(EventID.WAZASEQ_START, W.handler_Mamoru_StartSeq),
                new EventHandlerTable(EventID.WAZA_EXECUTE_CHECK_3RD, W.handler_Mamoru_ExeCheck),
                new EventHandlerTable(EventID.WAZA_EXECUTE_FAIL, W.handler_Mamoru_ExeFail),
                whatIsHeldOff,
                onHeldOff,
                new EventHandlerTable(EventID.WAZA_DMG_PROC_G, W.handler_Mamoru_Dmg),
                new EventHandlerTable(EventID.AFTER_CRITICAL, W.handler_KingShield_MsgAfterCritical),
                onPierced,
                new EventHandlerTable(EventID.TURNCHECK_BEGIN, W.handler_Mamoru_Off),
            };
        }

        static void SilkTrap_HeldOff(in EventHandlerArgs args, byte pokeID)
        {
            if (TouchedWhenHeldOff(args, pokeID)) SilkTrap_Slow(args, pokeID);
        }

        static void SilkTrap_Pierced(in EventHandlerArgs args, byte pokeID)
        {
            if (TouchedWhenPierced(args, pokeID)) SilkTrap_Slow(args, pokeID);
        }

        static void BurningBulwark_HeldOff(in EventHandlerArgs args, byte pokeID)
        {
            if (TouchedWhenHeldOff(args, pokeID)) BurningBulwark_Burn(args, pokeID);
        }

        static void BurningBulwark_Pierced(in EventHandlerArgs args, byte pokeID)
        {
            if (TouchedWhenPierced(args, pokeID)) BurningBulwark_Burn(args, pokeID);
        }

        // A move bounced off somebody's protection: was it ours, and did the attacker touch it?
        static bool TouchedWhenHeldOff(in EventHandlerArgs args, byte pokeID)
        {
            return Common.GetEventVar(args, EventVar.Label.POKEID_DEF) == pokeID
                && Common.GetEventVar(args, EventVar.Label.WAZA_TOUCH_FLAG) != 0;
        }

        // A hit landed: did it come through our protection, and with contact? The mark counts for this one hit,
        // so it is cleared even when there was no contact. A hit on somebody else leaves it alone.
        static bool TouchedWhenPierced(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_DEF) != pokeID) return false;
            if (Common.GetWorkValue(args, PierceMark) == 0) return false;
            Common.SetWorkValue(args, PierceMark, 0);
            return Common.GetEventVar(args, EventVar.Label.WAZA_TOUCH_FLAG) != 0;
        }

        static void SilkTrap_Slow(in EventHandlerArgs args, byte pokeID)
        {
            var drop = new Section_FromEvent_RankEffect.Description();
            drop.pokeID = pokeID;
            drop.targetPokeCount = 1;
            drop.targetPokeID[0] = (byte)Common.GetEventVar(args, EventVar.Label.POKEID_ATK);
            drop.rankType = WazaRankEffect.AGILITY;
            drop.rankVolume = -1;
            drop.cause = RankEffectCause.KINGSHIELD; // items and abilities look at this
            drop.isMigawariThrew = true;
            drop.isSpFailMessageDisplay = true;
            drop.byWazaEffect = true;
            if (Common.RankEffect(args, drop)) Probe("silktrap_speed");
        }

        static void BurningBulwark_Burn(in EventHandlerArgs args, byte pokeID)
        {
            var burn = new Section_AddSick.Description();
            burn.pokeID = pokeID;
            burn.targetPokeID = (byte)Common.GetEventVar(args, EventVar.Label.POKEID_ATK);
            burn.sickID = WazaSick.WAZASICK_YAKEDO;
            burn.sickCont = calc.MakeDefaultPokeSickCont(Pml.PokePara.Sick.YAKEDO, pokeID, false);
            burn.sickCause = SickCause.TOOTIKA; // items that guard against contact effects look at this
            if (Common.AddSick(args, burn)) Probe("burningbulwark_burn");
        }

        /// <summary>How often a trainer's Pokemon have fainted this battle: the battle's own count per Pokemon, so one that was
        /// revived still counts, and twice when it faints again (Violet reads such a count, not the party's state).</summary>
        internal static int FaintCount(BTL_PARTY party)
        {
            int n = 0;
            for (byte i = 0; i < party.GetMemberCount(); i++)
                n += (int)party.GetMemberData(i).PERMCOUNTER_Get(BTL_POKEPARAM.PermCounter.DEAD);
            return n;
        }

        // ---- Last Respects: 50 + 50 for each time a party member fainted this battle ----

        static EventHandlerTable[] s_LastRespects;
        public static EventHandlerTable[] ADD_LastRespects() => s_LastRespects ?? (s_LastRespects = new[] {
            new EventHandlerTable(EventID.WAZA_POWER, handler_LastRespects) });
        static void handler_LastRespects(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID))
                return;
            BTL_PARTY party = Common.GetPartyData(args, pokeID);
            int dead = FaintCount(party);
            int pow = System.Math.Min(50 + 50 * dead, 5050);
            bool ok = Common.RewriteEventVar(args, EventVar.Label.WAZA_POWER, pow);
            Log("Last Respects: party " + party.GetMemberCount() + " fainted " + dead + " power " + pow + (ok ? "" : " (not rewritten)"));
            Probe(dead == 0 ? "lastrespects_base" : "lastrespects_more");
        }

        // ---- Population Bomb: up to 10 hits, accuracy checked on each ----

        static EventHandlerTable[] s_PopulationBomb;
        public static EventHandlerTable[] ADD_PopulationBomb() => s_PopulationBomb ?? (s_PopulationBomb = new[] {
            new EventHandlerTable(EventID.WAZA_HIT_COUNT, handler_PopulationBomb) });
        static void handler_PopulationBomb(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID))
                return;
            Common.RewriteEventVar(args, EventVar.Label.AVOID_FLAG, TRUE);
            Probe("populationbomb");
        }

        // ---- Psyblade: 1.5x on Electric Terrain ----

        static EventHandlerTable[] s_Psyblade;
        public static EventHandlerTable[] ADD_Psyblade() => s_Psyblade ?? (s_Psyblade = new[] {
            new EventHandlerTable(EventID.WAZA_POWER, handler_Psyblade) });
        static void handler_Psyblade(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetGround(args) != BtlGround.BTL_GROUND_ELEKI)
                return;
            Common.MulEventVar(args, EventVar.Label.WAZA_POWER_RATIO, 0x1800);
            Probe("psyblade_terrain");
        }

        // ---- Hydro Steam: harsh sunlight boosts it 1.5x instead of halving it (x3 over the weather's 0.5) ----

        static EventHandlerTable[] s_HydroSteam;
        public static EventHandlerTable[] ADD_HydroSteam() => s_HydroSteam ?? (s_HydroSteam = new[] {
            new EventHandlerTable(EventID.WAZA_DMG_PROC3, handler_HydroSteam),
            new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_REAL, W.handler_Nettou) });    // thaws the target, as Scald
        static void handler_HydroSteam(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID))
                return;
            byte def = (byte)Common.GetEventVar(args, EventVar.Label.POKEID_DEF);
            if (calc.GetWeatherDmgRatio(Common.GetLocalWeather(args, def), (byte)Common.GetEventVar(args, EventVar.Label.WAZA_TYPE)) != 0x800)
                return;
            Common.MulEventVar(args, EventVar.Label.RATIO, 0x3000);
            Probe("hydrosteam_sun");
        }

        // ---- Bleakwind / Wildbolt / Sandsear Storm: never miss in rain. Violet gives the three one handler with this event alone:
        // no penalty in sunlight and no reach into the air, unlike Thunder and Hurricane. ----

        static EventHandlerTable[] s_StormInRain;
        public static EventHandlerTable[] ADD_StormInRain() => s_StormInRain ?? (s_StormInRain = new[] {
            new EventHandlerTable(EventID.CALC_HIT_CANCEL, W.handler_Kaminari_excuseHitCalc) });

        // ---- Supercell Slam: a miss crashes (High Jump Kick); a minimized target is always hit, for double damage ----

        static EventHandlerTable[] s_SupercellSlam;
        public static EventHandlerTable[] ADD_SupercellSlam() => s_SupercellSlam ?? (s_SupercellSlam = new[] {
            new EventHandlerTable(EventID.WAZA_EXECUTE_NO_EFFECT, W.handler_Tobigeri_NoEffect),
            new EventHandlerTable(EventID.CALC_HIT_CANCEL, W.handler_Fumituke_HitCheckSkip),
            new EventHandlerTable(EventID.WAZA_DMG_PROC3, W.handler_Fumituke_DamegeProc) });

        // ---- Collision Course / Electro Drift: 5461/4096 (x1.33) on a super-effective hit ----

        static EventHandlerTable[] s_SuperEffectiveBoost;
        public static EventHandlerTable[] ADD_SuperEffectiveBoost() => s_SuperEffectiveBoost ?? (s_SuperEffectiveBoost = new[] {
            new EventHandlerTable(EventID.WAZA_DMG_PROC3, handler_SuperEffectiveBoost) });
        static void handler_SuperEffectiveBoost(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID))
                return;
            if (Common.GetEventVar(args, EventVar.Label.TYPEAFF) <= (int)Pml.Battle.TypeAffinity.AffinityID.TYPEAFF_1)
                return;
            Common.MulEventVar(args, EventVar.Label.RATIO, 5461);
            Probe("supereffective_boost");
        }

        // ---- Rage Fist: 50 + 50 per hit taken this battle, up to 350 ----

        static EventHandlerTable[] s_RageFist;
        public static EventHandlerTable[] ADD_RageFist() => s_RageFist ?? (s_RageFist = new[] {
            new EventHandlerTable(EventID.WAZA_POWER, handler_RageFist) });
        static void handler_RageFist(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID))
                return;
            int hits = Of(Common.GetPokeParam(args, pokeID), args.pMainModule).timesHit;
            int pow = System.Math.Min(50 + 50 * hits, 350);
            bool ok = Common.RewriteEventVar(args, EventVar.Label.WAZA_POWER, pow);
            Log("Rage Fist: hits taken " + hits + " power " + pow + (ok ? "" : " (not rewritten)"));
            Probe(hits == 0 ? "ragefist_base" : "ragefist_more");
        }

        // ---- Double Shock: spends the user's Electric type ----

        static EventHandlerTable[] doubleShockRows;

        public static EventHandlerTable[] ADD_DoubleShock()
        {
            return doubleShockRows ??= new[]
            {
                new EventHandlerTable(EventID.WAZA_EXECUTE_CHECK_2ND, DoubleShock_NeedsElectric),
                new EventHandlerTable(EventID.DAMAGEPROC_END, DoubleShock_SpendElectric),
            };
        }

        // Without the Electric type the move fails.
        static void DoubleShock_NeedsElectric(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID) return;
            if (Common.GetPokeParam(args, pokeID).IsMatchType((byte)PokeType.DENKI)) return;
            Common.RewriteEventVar_FAIL_CAUSE(args, WazaFailCause.OTHER);
        }

        // After the damage the Electric type goes; a second type and an added third type stay.
        static void DoubleShock_SpendElectric(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID)) return;
            if (Common.GetEventVar(args, EventVar.Label.DELAY_ATTACK_FLAG) != 0) return; // an earlier Future Sight, not this move

            var user = Common.GetPokeParam(args, pokeID);
            if (!user.IsMatchType((byte)PokeType.DENKI)) return; // nothing to lose

            var left = PokeTypePair.Replace(user.GetPokeType(), (byte)PokeType.DENKI, (byte)PokeType.NULL);
            bool keepsThirdType = (byte)PokeTypePair.GetTypeEx(left) != (byte)PokeType.NULL;

            var change = new Section_FromEvent_ChangePokeType.Description();
            change.pokeID = pokeID;
            change.nextType = left;
            change.exTypeCause = keepsThirdType ? user.GetExTypeCause() : BTL_POKEPARAM.ExTypeCause.EXTYPE_CAUSE_NONE;
            change.isStandardMessageDisable = true; // the move has a line of its own
            change.isFailMessageEnable = false;
            if (!Common.ChangeType(args, change)) return;

            BattleText.Say(args, pokeID, BattleText.DoubleShock);
            Probe("doubleshock_typeloss");
        }

        // ---- Electro Shot: Sp. Atk rises while it charges ----

        static EventHandlerTable[] electroShotRows;

        public static EventHandlerTable[] ADD_ElectroShot()
        {
            return electroShotRows ??= new[]
            {
                new EventHandlerTable(EventID.CHECK_TAMETURN_SKIP, ElectroShot_SkipInRain),
                new EventHandlerTable(EventID.TAME_START_FIXED, ElectroShot_Charged),
            };
        }

        // Comes once per use, also when rain or a Power Herb lets the strike follow in the same turn.
        // The strike is worked out later, so it already has the higher Sp. Atk.
        static void ElectroShot_Charged(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID)) return;

            Probe("electroshot_charge");
            BattleText.Say(args, pokeID, BattleText.ElectroShot);

            var rise = new Section_FromEvent_RankEffect.Description();
            rise.pokeID = pokeID;
            rise.targetPokeCount = 1;
            rise.targetPokeID[0] = pokeID;
            rise.rankType = WazaRankEffect.SP_ATTACK;
            rise.rankVolume = 1;
            rise.isMigawariThrew = true; // the user's own Substitute is no obstacle
            rise.isSpFailMessageDisplay = true;
            rise.byWazaEffect = true;
            Common.RankEffect(args, rise);
        }

        static void ElectroShot_SkipInRain(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID))
                return;
            if (calc.IsRainWeather(Common.GetLocalWeather(args, pokeID)))
            {
                Common.RewriteEventVar(args, EventVar.Label.GEN_FLAG, TRUE);
                Probe("electroshot_rain");
            }
        }

        // ---- Fickle Beam: 30% chance of double power ----

        static EventHandlerTable[] s_FickleBeam;
        public static EventHandlerTable[] ADD_FickleBeam() => s_FickleBeam ?? (s_FickleBeam = new[] {
            new EventHandlerTable(EventID.WAZA_EXE_DECIDE, handler_FickleBeam_Roll),
            new EventHandlerTable(EventID.WAZA_POWER, handler_FickleBeam) });
        // (rolled and said as the move goes ahead, before its scene, as in Violet)
        static void handler_FickleBeam_Roll(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID)) return;
            bool doubled=calc.GetRand(100)<30;
            if (PcPlatform.PcTest.FickleBeamForce>=0) doubled=PcPlatform.PcTest.FickleBeamForce==1;   // test step ficklebeam
            FickleBeamView.Record(args.pMainModule,(int)Common.GetExistFrontPokePos(args,pokeID),doubled);
            Common.SetWorkValue(args, 0, doubled ? 1 : 0);
            if (doubled) BattleText.Say(args, pokeID, BattleText.FickleBeam);
        }
        static void handler_FickleBeam(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetWorkValue(args, 0) == 0) return;
            Common.MulEventVar(args, EventVar.Label.WAZA_POWER_RATIO, 0x2000);
            Probe("ficklebeam_double");
        }

        // ---- Hard Press: 100 x the target's remaining HP share (at least 1) ----

        static EventHandlerTable[] s_HardPress;
        public static EventHandlerTable[] ADD_HardPress() => s_HardPress ?? (s_HardPress = new[] {
            new EventHandlerTable(EventID.WAZA_POWER, handler_HardPress) });
        static void handler_HardPress(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID))
                return;
            BTL_POKEPARAM target = Common.GetPokeParam(args, (byte)Common.GetEventVar(args, EventVar.Label.POKEID_DEF));
            int hp = target.GetValue(BTL_POKEPARAM.ValueID.BPP_HP);
            int max = System.Math.Max(1, target.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP));
            int pow = System.Math.Max(1, 100 * hp / max);
            Common.RewriteEventVar(args, EventVar.Label.WAZA_POWER, pow);
            Probe("hardpress_" + pow);
        }

        // ---- Gigaton Hammer / Blood Moon: not selectable twice in a row (BTL_CLIENT.is_unselectable_waza) ----

        public static bool IsUnselectable(BTL_POKEPARAM bpp, WazaNo waza, BTLV_STRPARAM strParam)
        {
            if ((int)waza != GIGATON_HAMMER && (int)waza != BLOOD_MOON)
                return false;
            if (bpp.GetPrevWazaID() != waza)
                return false;
            if (strParam != null)
            {
                BTLV_STRPARAM.Setup(strParam, BtlStrType.BTL_STRTYPE_SET, BattleText.TwiceInARow);
                BTLV_STRPARAM.AddArg(strParam, (int)waza);
            }
            Probe("twiceinarow_blocked");
            return true;
        }

        // ---- Raging Bull (Paldean Tauros: Fighting / Fire / Water by form; breaks screens as Brick Break) ----

        static EventHandlerTable[] s_RagingBull;
        public static EventHandlerTable[] ADD_RagingBull()
        {
            if (s_RagingBull != null)
                return s_RagingBull;
            var brick = W.ADD_Kawarawari();
            s_RagingBull = new EventHandlerTable[brick.Length + 1];
            System.Array.Copy(brick, s_RagingBull, brick.Length);
            s_RagingBull[brick.Length] = new EventHandlerTable(EventID.WAZA_PARAM, handler_RagingBull_Type);
            return s_RagingBull;
        }
        static void handler_RagingBull_Type(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID)
                return;
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            // (Violet's handler reads the species a transformed user has taken, as Ivy Cudgel's does)
            if (bpp.GetHenshinMonsNo() != MONS_TAUROS)
                return;
            PokeType type;
            switch (bpp.GetFormNo())
            {
                case 1: type = PokeType.KAKUTOU; break;   // Combat Breed
                case 2: type = PokeType.HONOO; break;     // Blaze Breed
                case 3: type = PokeType.MIZU; break;      // Aqua Breed
                default: return;
            }
            Common.RewriteEventVar(args, EventVar.Label.WAZA_TYPE, (int)type);
            Probe("ragingbull_" + type);
        }

        // ---- Ivy Cudgel: Ogerpon's mask sets the type (Teal Grass, Wellspring Water, Hearthflame Fire, Cornerstone Rock) ----

        static EventHandlerTable[] s_IvyCudgel;
        public static EventHandlerTable[] ADD_IvyCudgel() => s_IvyCudgel ?? (s_IvyCudgel = new[] {
            new EventHandlerTable(EventID.WAZA_PARAM, handler_IvyCudgel_Type) });
        static void handler_IvyCudgel_Type(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID)
                return;
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            if (bpp.GetHenshinMonsNo() != MONS_OGERPON)
                return;
            PokeType[] byMask = { PokeType.KUSA, PokeType.MIZU, PokeType.HONOO, PokeType.IWA };   // forms 0-3, Terastal 4-7
            PokeType type = byMask[bpp.GetFormNo() % 4];
            Common.RewriteEventVar(args, EventVar.Label.WAZA_TYPE, (int)type);
            Probe("ivycudgel_" + type);
        }

        // ---- Stone Axe / Ceaseless Edge: a hit leaves Stealth Rock / a layer of Spikes on the target's side, also when a
        // substitute took it (Violet's event, Rapid Spin's in BDSP) ----

        static EventHandlerTable[] s_StoneAxe, s_CeaselessEdge;
        public static EventHandlerTable[] ADD_StoneAxe() => s_StoneAxe ?? (s_StoneAxe = new[] {
            new EventHandlerTable(EventID.WAZADMG_SIDE_AFTER, handler_StoneAxe) });
        public static EventHandlerTable[] ADD_CeaselessEdge() => s_CeaselessEdge ?? (s_CeaselessEdge = new[] {
            new EventHandlerTable(EventID.WAZADMG_SIDE_AFTER, handler_CeaselessEdge) });
        static void handler_StoneAxe(in EventHandlerArgs args, byte pokeID) => hazardAfterHit(args, pokeID, BtlSideEffect.BTL_SIDEEFF_STEALTHROCK, BTL_STRID_STD.StealthRock, "stoneaxe");
        static void handler_CeaselessEdge(in EventHandlerArgs args, byte pokeID) => hazardAfterHit(args, pokeID, BtlSideEffect.BTL_SIDEEFF_MAKIBISI, BTL_STRID_STD.Makibisi, "ceaselessedge");
        static void hazardAfterHit(in EventHandlerArgs args, byte pokeID, BtlSideEffect eff, ushort strID, string probe)
        {
            if (!IsAtk(args, pokeID) || Common.GetPokeParam(args, pokeID).IsDead())
                return;
            if (Common.GetWorkValue(args, 0) != 0)   // once per use (multi-target / per-hit calls)
                return;
            Common.SetWorkValue(args, 0, 1);
            if (W.common_SideEffectStdMsg(args, pokeID, Common.PokeIDtoOpponentSide(args, pokeID), eff, SICKCONT.MakePermanent(pokeID), strID))
                Probe(probe + "_hazard");
        }

        // ---- Jungle Healing and Lunar Blessing: the user and its allies on the field recover 1/4 of their max HP and are cured ----

        static EventHandlerTable[] s_LunarBlessing;
        public static EventHandlerTable[] ADD_LunarBlessing() => s_LunarBlessing ?? (s_LunarBlessing = new[] {
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA, handler_LunarBlessing),
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA_NO_TARGET, handler_LunarBlessing) });
        static void handler_LunarBlessing(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetWorkValue(args, 0) != 0)
                return;
            Common.SetWorkValue(args, 0, 1);
            bool any = false;
            byte[] ids = new byte[6];
            var exPos = new ExPokePos(ExPokePos.ExPosType.AREA_MYTEAM, Common.GetExistFrontPokePos(args, pokeID));
            byte n = Common.ExpandExistPokeID(args, exPos, ids);
            for (int i = 0; i < n; i++)
            {
                BTL_POKEPARAM t = Common.GetPokeParam(args, ids[i]);
                if (t.IsDead())
                    continue;
                if (!t.IsHPFull())
                {
                    var rec = new Section_RecoverHP.Description();
                    rec.userPokeID = pokeID;
                    rec.targetPokeID = ids[i];
                    rec.recoverHP = (ushort)calc.QuotMaxHP(t, 4, true);
                    rec.successMessage.Setup(BtlStrType.BTL_STRTYPE_SET, BTL_STRID_SET.HP_Recover);
                    rec.successMessage.AddArg(ids[i]);
                    any |= Common.RecoverHP(args, rec);
                }
                any |= cureStatus(args, pokeID, ids[i]);
            }
            if (any)
            {
                Common.RewriteEventVar(args, EventVar.Label.SUCCESS_FLAG, TRUE);
                Probe("lunarblessing");
            }
        }
        static bool cureStatus(in EventHandlerArgs args, byte pokeID, byte target)
        {
            if (Common.GetPokeParam(args, target).GetPokeSick() == Pml.PokePara.Sick.NONE)
                return false;
            var cure = new Section_CureSick.Description();
            cure.pokeID = pokeID;
            cure.sick = WazaSickEx.POKEFULL;
            cure.targetPokeID[0] = target;
            cure.targetPokeCount = 1;
            Common.CureSick(args, cure);
            return true;
        }

        // ---- Take Heart: Sp. Atk / Sp. Def +1 (data) and the user's status condition is cured ----

        static EventHandlerTable[] s_TakeHeart;
        public static EventHandlerTable[] ADD_TakeHeart() => s_TakeHeart ?? (s_TakeHeart = new[] {
            new EventHandlerTable(EventID.WAZA_EXECUTE_DONE, handler_TakeHeart) });
        // (Violet's event: the cure does not wait for a stat to rise, so it also works with both at their maximum)
        static void handler_TakeHeart(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID)
                return;
            if (cureStatus(args, pokeID, pokeID))
                Probe("takeheart_cure");
        }

        // ---- Ice Spinner: a hit ends the terrain ----

        static EventHandlerTable[] s_IceSpinner;
        public static EventHandlerTable[] ADD_IceSpinner() => s_IceSpinner ?? (s_IceSpinner = new[] {
            new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_L1, handler_IceSpinner) });    // (a substitute's hits too)
        static void handler_IceSpinner(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetPokeParam(args, pokeID).IsDead())
                return;
            if (!Common.CheckFieldEffect(args, EffectType.EFF_GROUND))
                return;
            var desc = new Section_FromEvent_FieldEffect_Remove.Description();
            desc.effect = EffectType.EFF_GROUND;
            if (Common.RemoveFieldEffect(args, desc))
                Probe("icespinner_terrain");
        }

        // ---- Steel Roller: fails without a terrain; a hit (a substitute's too) ends the terrain, even when the user faints from
        // it. Neither the shipped game nor Luminescent has a handler, so it was plain damage that left the terrain up (Lustre
        // fix, Sword / Shield and Scarlet / Violet rule). ----

        static EventHandlerTable[] s_SteelRoller;
        public static EventHandlerTable[] ADD_SteelRoller() => s_SteelRoller ?? (s_SteelRoller = new[] {
            new EventHandlerTable(EventID.WAZA_EXECUTE_CHECK_2ND, handler_SteelRoller_ExeCheck),
            new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_L1, handler_SteelRoller) });
        static void handler_SteelRoller_ExeCheck(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID)
                return;
            if (!Common.CheckFieldEffect(args, EffectType.EFF_GROUND))
            {
                Common.RewriteEventVar_FAIL_CAUSE(args, WazaFailCause.OTHER);
                Probe("steelroller_failed");
            }
        }
        static void handler_SteelRoller(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || !Common.CheckFieldEffect(args, EffectType.EFF_GROUND))
                return;
            var desc = new Section_FromEvent_FieldEffect_Remove.Description();
            desc.effect = EffectType.EFF_GROUND;
            if (Common.RemoveFieldEffect(args, desc))
                Probe("steelroller_terrain");
        }

        // ---- Fillet Away: Attack / Sp. Atk / Speed +2 (data) for half the user's max HP (fails at or below half) ----

        static EventHandlerTable[] s_FilletAway;
        public static EventHandlerTable[] ADD_FilletAway() => s_FilletAway ?? (s_FilletAway = new[] {
            new EventHandlerTable(EventID.WAZA_EXECUTE_CHECK_3RD, handler_FilletAway_CheckExe),
            new EventHandlerTable(EventID.WAZA_RANKEFF_FIXED, handler_FilletAway_Cost) });
        static void handler_FilletAway_CheckExe(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID)
                return;
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            if ((uint)bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_HP) <= calc.QuotMaxHP(bpp, 2, true))
                Common.RewriteEventVar_FAIL_CAUSE(args, WazaFailCause.OTHER);
        }
        static void handler_FilletAway_Cost(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetWorkValue(args, 0) != 0)
                return;
            Common.SetWorkValue(args, 0, 1);
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            var desc = new Section_FromEvent_ShiftHP.Description();
            desc.pokeID = pokeID;
            desc.targetPokeCount = 1;
            desc.targetPokeID[0] = pokeID;
            desc.volume[0] = -(int)calc.QuotMaxHP(bpp, 2, true);
            desc.damageCause = DamageCause.OTHER;
            Common.ShiftHP(args, desc);
            Probe("filletaway_cost");
        }

        // ---- Tidy Up: Spikes, Toxic Spikes, Stealth Rock and Sticky Web leave both sides, Attack / Speed +1,
        // and every substitute on the field goes too ----

        static EventHandlerTable[] s_TidyUp;
        public static EventHandlerTable[] ADD_TidyUp() => s_TidyUp ?? (s_TidyUp = new[] {
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA, handler_TidyUp),
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA_NO_TARGET, handler_TidyUp) });
        static void handler_TidyUp(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetWorkValue(args, 0) != 0)
                return;
            Common.SetWorkValue(args, 0, 1);
            bool any = false;
            foreach (byte id in FrontPokemon(args, pokeID))
            {
                BTL_POKEPARAM doll = Common.GetPokeParam(args, id);
                if (!doll.MIGAWARI_IsExist())
                    continue;
                args.pSectionContainer.GetSection_Migawari_Delete().Execute(new Section_Migawari_Delete.Result(),
                    new Section_Migawari_Delete.Description { poke = doll });
                any = true;
            }
            BtlSideEffect[] hazards = { BtlSideEffect.BTL_SIDEEFF_MAKIBISI, BtlSideEffect.BTL_SIDEEFF_DOKUBISI,
                BtlSideEffect.BTL_SIDEEFF_STEALTHROCK, BtlSideEffect.BTL_SIDEEFF_NEBANEBANET };
            foreach (BtlSide side in new[] { Common.PokeIDtoSide(args, pokeID), Common.PokeIDtoOpponentSide(args, pokeID) })
            {
                var rm = new Section_SideEffect_Remove.Description();
                rm.pokeID = pokeID;
                rm.side = side;
                calc.BITFLG_Construction(rm.flags);
                foreach (var h in hazards)
                    calc.BITFLG_Set(rm.flags, (byte)h);
                any |= Common.RemoveSideEffect(args, rm);
            }
            if (any)
                BattleText.Say(args, pokeID, BattleText.TidyUp);
            foreach (var rt in new[] { WazaRankEffect.ATTACK, WazaRankEffect.AGILITY })
            {
                var rank = new Section_FromEvent_RankEffect.Description();
                rank.pokeID = pokeID;
                rank.targetPokeCount = 1;
                rank.targetPokeID[0] = pokeID;
                rank.rankType = rt;
                rank.rankVolume = 1;
                rank.isSpFailMessageDisplay = true;
                rank.byWazaEffect = true;
                any |= Common.RankEffect(args, rank);
            }
            if (!any)       // (nothing to clear and both stats at their maximum: it fails)
                return;
            Common.RewriteEventVar(args, EventVar.Label.SUCCESS_FLAG, TRUE);
            Probe("tidyup");
        }

        // ---- Dragon Cheer: the user's allies get critical hits more easily, by one stage, a Dragon type by two. No effect on one
        // that already has such a boost (Focus Energy's included) ----

        static EventHandlerTable[] s_DragonCheer;
        public static EventHandlerTable[] ADD_DragonCheer() => s_DragonCheer ?? (s_DragonCheer = new[] {
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA, handler_DragonCheer),
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA_NO_TARGET, handler_DragonCheer) });
        static void handler_DragonCheer(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetWorkValue(args, 0) != 0)
                return;
            Common.SetWorkValue(args, 0, 1);
            byte[] ids = new byte[6];
            var exPos = new ExPokePos(ExPokePos.ExPosType.AREA_FRIENDS, Common.GetExistFrontPokePos(args, pokeID));
            byte n = Common.ExpandExistPokeID(args, exPos, ids);
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                BTL_POKEPARAM t = Common.GetPokeParam(args, ids[i]);
                if (ids[i] == pokeID || t.IsDead() || t.GetCriticalRank() != 0)
                    continue;
                // (the engine's own critical-hit stage: it prints Focus Energy's line and reaches every client)
                var rank = new Section_FromEvent_RankEffect.Description();
                rank.pokeID = pokeID;
                rank.targetPokeCount = 1;
                rank.targetPokeID[0] = ids[i];
                rank.rankType = WazaRankEffect.CRITICAL_RATIO;
                rank.rankVolume = (sbyte)(t.IsMatchType((byte)PokeType.DRAGON) ? 2 : 1);
                rank.byWazaEffect = true;
                rank.isMigawariThrew = true;
                any |= Common.RankEffect(args, rank);
            }
            if (any)
            {
                Common.RewriteEventVar(args, EventVar.Label.SUCCESS_FLAG, TRUE);
                Probe("dragoncheer");
            }
        }

        // ---- Upper Hand: only if the target readies a priority move this turn (as Sucker Punch's check); flinch is data ----

        static EventHandlerTable[] s_UpperHand;
        public static EventHandlerTable[] ADD_UpperHand() => s_UpperHand ?? (s_UpperHand = new[] {
            new EventHandlerTable(EventID.WAZA_EXECUTE_CHECK_3RD, handler_UpperHand) });
        static void handler_UpperHand(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID)
                return;
            if (Common.GetEventVar(args, EventVar.Label.TARGET_POKECNT) != 0)
            {
                byte target = (byte)Common.GetEventVar(args, EventVar.Label.POKEID_TARGET1);
                if (W.handler_Fuiuti_CheckSuccess(args, target))
                {
                    PokeAction action = Common.SearchByPokeID(args, target, true, true);
                    // the queued action's own priority: Gale Wings, Triage and Grassy Glide count (Violet reads the same field)
                    if (action != null && ActPri.ToWazaOrgPri(action.priority) > 0)
                    {
                        Probe("upperhand_hit");
                        return;
                    }
                }
            }
            Common.RewriteEventVar_FAIL_CAUSE(args, WazaFailCause.OTHER);
            Probe("upperhand_fail");
        }
        // ---- marks: Gen 9 conditions as sticky factors on the affected Pokemon ----

        static bool HasMark(in EventHandlerArgs args, byte pokeID, ushort mark)
        {
            var c = args.pEventSystem.GetFactorContainer();
            for (var f = c.SeekFactor(EventFactorType.WAZA, pokeID); f != null; f = c.GetNextFactor(f, false))
                if (f.GetSubID() == mark)
                    return true;
            return false;
        }
        static EventFactor AttachMark(in EventHandlerArgs args, byte pokeID, ushort mark, EventHandlerTable[] table, int work0 = 0)
        {
            if (HasMark(args, pokeID, mark))
                return null;
            EventFactor f = args.pEventSystem.AddFactor(EventFactorType.WAZA, mark, EventPriority.WAZA, 0, pokeID, table, (byte)table.Length);
            f?.SetWorkValue(WORKIDX_STICK, 1);
            f?.SetWorkValue(0, work0);
            return f;
        }

        /// <summary>Transform (Section_FromEvent_Hensin, m210) clears the user's move handlers, the marks among them. The marks are
        /// conditions, which Transform does not cure: they are put back with their state.</summary>
        public static void KeepMarks(ServerCommandPutter commands, byte pokeID)
        {
            var events = commands.m_pExecutor.m_pEventSystem;
            var container = events.GetFactorContainer();
            var kept = new List<(ushort mark, EventHandlerTable[] table, int[] work)>();
            for (var f = container.SeekFactor(EventFactorType.WAZA, pokeID); f != null; f = container.GetNextFactor(f, false))
                if (f.GetSubID() is MARK_SALT_CURE or MARK_SYRUP_BOMB or MARK_GLAIVE_RUSH or MARK_CHARGE)
                    kept.Add((f.GetSubID(), f.GetHandlerTable(), (int[])f.GetWork().Clone()));
            commands.RemoveForceAllWazaHandler(pokeID);
            foreach (var (mark, table, work) in kept)
            {
                var f = events.AddFactor(EventFactorType.WAZA, mark, EventPriority.WAZA, 0, pokeID, table, (byte)table.Length);
                for (byte i = 0; f != null && i < work.Length; i++)
                    f.SetWorkValue(i, work[i]);
                Probe("mark_kept");
            }
        }

        // Every Pokemon on the field, the user's side first.
        internal static IEnumerable<byte> FrontPokemon(EventHandlerArgs args, byte pokeID)
        {
            var ids = new byte[6];
            byte n = Common.ExpandExistPokeID(args, new ExPokePos(ExPokePos.ExPosType.FULL_ALL, Common.GetExistFrontPokePos(args, pokeID)), ids);
            for (int i = 0; i < n; i++)
                yield return ids[i];
        }

        // ---- the charge of Electromorphosis and Wind Power: double power for the holder's Electric moves until it has used one.
        // BDSP's Charge doubles from its own handler, never from the flag it sets, so the abilities bring their own. ----

        static EventHandlerTable[] s_ChargeMark;
        internal static void AttachCharge(in EventHandlerArgs args, byte pokeID) => AttachMark(args, pokeID, MARK_CHARGE,
            s_ChargeMark ?? (s_ChargeMark = new[] {
                new EventHandlerTable(EventID.WAZA_POWER, handler_Charge_Power),
                new EventHandlerTable(EventID.WAZA_EXE_DECIDE, handler_Charge_Used),
                new EventHandlerTable(EventID.WAZASEQ_END, handler_Charge_End) }));
        static void handler_Charge_Power(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetEventVar(args, EventVar.Label.WAZA_TYPE) != (int)PokeType.DENKI)
                return;
            if (!HasMark(args, pokeID, (ushort)WazaNo.ZYUUDEN))     // the move Charge is up too: one doubling, its own
                Common.MulEventVar(args, EventVar.Label.WAZA_POWER_RATIO, 0x2000);
            Probe("charge_double");
        }
        // The move goes ahead: an Electric one, by its type in battle (Tera Blast, Electrify), uses the charge up when it is over.
        static void handler_Charge_Used(in EventHandlerArgs args, byte pokeID)
        {
            if (IsAtk(args, pokeID) && Common.GetEventVar(args, EventVar.Label.WAZA_TYPE) == (int)PokeType.DENKI
                && Common.GetEventVar(args, EventVar.Label.WAZAID) != (int)WazaNo.ZYUUDEN)
                Common.SetWorkValue(args, 0, 1);
        }
        static void handler_Charge_End(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID || Common.GetWorkValue(args, 0) == 0)
                return;
            var flag = new Section_FromEvent_ResetContFlag.Description { pokeID = pokeID, flag = ContFlag.CONTFLG_JUDEN };
            Common.ResetContFlag(args, flag);
            Common.RemoveFactor(args);
        }

        public static bool RareSyrup(BTL_POKEPARAM user)=>user!=null &&
            PcPlatform.PcMegaSequence.RareSyrup(user.GetHenshinMonsNo(),user.GetSrcDataConst()?.IsRare()==true);

        // The turn scenes use only DEF. Resolve the marked Pokemon again
        // after any switches. The facing slot provides the host camera axis,
        // never the syrup color or a new attack. Keep presentation-only
        // commands out of the link stream and the ordinary no-effects path.
        static Section_FromEvent_PlayWazaEffect.Description ResidualScene(in EventHandlerArgs args,byte target,int move,bool rare=false)
        {
            if (args.pMainModule.GetCommMode()!=BtlCommMode.BTL_COMM_NONE || !args.pMainModule.IsWazaEffectEnable() ||
                args.pMainModule.GetRule() is not (BtlRule.BTL_RULE_SINGLE or BtlRule.BTL_RULE_DOUBLE) ||
                !PcPlatform.PcMegaSequence.HasResidualMove(move,rare)) return null;
            var pos=args.pBattleEnv.GetPosPoke().GetPokeExistPos(target);
            if (pos==BtlPokePos.POS_NULL) return null;
            var facing=Common.GetFacedPokePos(args,pos);
            if (facing==BtlPokePos.POS_NULL) return null;
            byte opposite=Common.GetExistPokeID(args,facing);
            if (opposite==PokeID.INVALID || Common.GetPokeParam(args,opposite).IsDead()) return null;
            return new Section_FromEvent_PlayWazaEffect.Description {
                atkPos=facing,defPos=pos,waza=(WazaNo)move,wazaType=WazaDataSystem.GetType((WazaNo)move),
                turnType=(BtlvWazaEffect_TurnType)(rare ? 2 : 1)
            };
        }

        // ---- Salt Cure: the target takes 1/8 of its max HP every turn end (1/4 if Water or Steel) while it stays in ----

        static EventHandlerTable[] s_SaltCure, s_SaltCureMark;
        public static EventHandlerTable[] ADD_SaltCure() => s_SaltCure ?? (s_SaltCure = new[] {
            new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_REAL, handler_SaltCure_Hit) });
        static EventHandlerTable[] SaltCureMark() => s_SaltCureMark ?? (s_SaltCureMark = new[] {
            new EventHandlerTable(EventID.TURNCHECK_END, handler_SaltCure_Turn) });
        // (both marks are the move's additional effect in Violet - a condition at 100% - so Shield Dust keeps them off)
        static void handler_SaltCure_Hit(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetEventVar(args, EventVar.Label.RINPUNGUARD_FLG) != 0)
                return;
            // (the damage-end events name the hit Pokemon POKEID_TARGET1..n - POKEID_DEF is not set there)
            int n = Common.GetEventVar(args, EventVar.Label.TARGET_POKECNT);
            for (int i = 0; i < n; i++)
            {
                byte target = (byte)Common.GetEventVar(args, (EventVar.Label)((int)EventVar.Label.POKEID_TARGET1 + i));
                if (target == pokeID || Common.GetPokeParam(args, target).IsDead())
                    continue;
                if (AttachMark(args, target, MARK_SALT_CURE, SaltCureMark(), 0) != null)
                    BattleText.Say(args, target, BattleText.SaltCure);
                Probe("saltcure_mark");
            }
        }
        static void handler_SaltCure_Turn(in EventHandlerArgs args, byte pokeID)
        {
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            if (bpp.IsDead())
            {
                Common.RemoveFactor(args);
                return;
            }
            if (!IsTurnOf(args, pokeID))
                return;
            uint denom = bpp.IsMatchType((byte)PokeType.MIZU) || bpp.IsMatchType((byte)PokeType.HAGANE) ? 4u : 8u;
            // Magic Guard: the battle's own question before any damage that is not a move's
            var may = new Section_SimpleDamage_CheckEnable.Result();
            args.pSectionContainer.GetSection_SimpleDamage_CheckEnable().Execute(may, new Section_SimpleDamage_CheckEnable.Description {
                poke = bpp, damage = calc.QuotMaxHP(bpp, denom, true), damageCause = DamageCause.OTHER });
            if (!may.isEnable)
                return;
            var d = new Section_FromEvent_ShiftHP.Description();
            d.pokeID = pokeID;
            d.targetPokeCount = 1;
            d.targetPokeID[0] = pokeID;
            d.volume[0] = -(int)calc.QuotMaxHP(bpp, denom, true);
            d.damageCause = DamageCause.OTHER;
            // ShiftHP queues the real HP change. The scene's frame 81
            // GaugeDamage replaces only the generic SimpleHP presentation.
            var scene=ResidualScene(args,pokeID,SALT_CURE);
            d.isEffectDisable=scene!=null;
            // Berries react to the lower HP after the scene and the line that show it.
            d.isItemReactionDisable=true;
            if (Common.ShiftHP(args,d))
            {
                if (scene!=null) Common.PlayWazaEffect(args,scene);
                // BDSP's own line for a move that goes on hurting ("... is hurt by Bind!"): it is there in every language.
                BattleText.Say(args,pokeID,BTL_STRID_SET.Bind,SALT_CURE);
                Common.CheckItemReaction(args,new Section_CheckItemReaction.Description {
                    pokeID=pokeID,reactionType=(byte)ItemReactionBit.BTL_ITEMREACTION_HP });
            }
            Probe("saltcure_damage");
        }

        // ---- Syrup Bomb: the target's Speed -1 at each of the next 3 turn ends while it stays in ----

        static EventHandlerTable[] s_SyrupBomb, s_SyrupBombMark;
        public static EventHandlerTable[] ADD_SyrupBomb() => s_SyrupBomb ?? (s_SyrupBomb = new[] {
            new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_REAL, handler_SyrupBomb_Hit) });
        static EventHandlerTable[] SyrupBombMark() => s_SyrupBombMark ?? (s_SyrupBombMark = new[] {
            new EventHandlerTable(EventID.TURNCHECK_END, handler_SyrupBomb_Turn),
            new EventHandlerTable(EventID.NOTIFY_DEAD, handler_SyrupBomb_UserGone) });
        // The syrup is tied to the Pokemon that used the move (the row's condition lasts "with that Pokemon, for turns"). BDSP
        // sends this event for any Pokemon that leaves the field, fainted or not, where it cures such conditions.
        static void handler_SyrupBomb_UserGone(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != Common.GetWorkValue(args, 2))
                return;
            Common.RemoveFactor(args);
            Probe("syrupbomb_user_gone");
        }
        static void handler_SyrupBomb_Hit(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetEventVar(args, EventVar.Label.RINPUNGUARD_FLG) != 0)
                return;
            // (the damage-end events name the hit Pokemon POKEID_TARGET1..n - POKEID_DEF is not set there)
            int n = Common.GetEventVar(args, EventVar.Label.TARGET_POKECNT);
            for (int i = 0; i < n; i++)
            {
                byte target = (byte)Common.GetEventVar(args, (EventVar.Label)((int)EventVar.Label.POKEID_TARGET1 + i));
                if (target == pokeID || Common.GetPokeParam(args, target).IsDead())
                    continue;
                var f = AttachMark(args, target, MARK_SYRUP_BOMB, SyrupBombMark(), 3);
                f?.SetWorkValue(1, RareSyrup(Common.GetPokeParam(args,pokeID)) ? 1 : 0);
                f?.SetWorkValue(2, pokeID);
                if (f != null)
                    BattleText.Say(args, target, BattleText.SyrupBomb);
                Probe("syrupbomb_mark");
            }
        }
        static void handler_SyrupBomb_Turn(in EventHandlerArgs args, byte pokeID)
        {
            int left = Common.GetWorkValue(args, 0);
            if (Common.GetPokeParam(args, pokeID).IsDead() || left <= 0)
            {
                Common.RemoveFactor(args);
                return;
            }
            if (!IsTurnOf(args, pokeID))
                return;
            var scene=ResidualScene(args,pokeID,SYRUP_BOMB,Common.GetWorkValue(args,1)!=0);
            if (scene!=null) Common.PlayWazaEffect(args,scene);
            var r = new Section_FromEvent_RankEffect.Description();
            r.pokeID = pokeID;
            r.targetPokeCount = 1;
            r.targetPokeID[0] = pokeID;
            r.rankType = WazaRankEffect.AGILITY;
            r.rankVolume = -1;
            r.isSpFailMessageDisplay = true;
            Common.RankEffect(args, r);
            Common.SetWorkValue(args, 0, left - 1);
            Probe("syrupbomb_speed");
            if (left - 1 <= 0)
                Common.RemoveFactor(args);
        }

        // ---- Glaive Rush: until the user's next action, moves against it never miss and deal double damage ----

        static EventHandlerTable[] s_GlaiveRush, s_GlaiveRushMark;
        public static EventHandlerTable[] ADD_GlaiveRush() => s_GlaiveRush ?? (s_GlaiveRush = new[] {
            new EventHandlerTable(EventID.DAMAGEPROC_END, handler_GlaiveRush_Used) });
        static EventHandlerTable[] GlaiveRushMark() => s_GlaiveRushMark ?? (s_GlaiveRushMark = new[] {
            new EventHandlerTable(EventID.SKIP_AVOID_CHECK, handler_GlaiveRush_SkipAvoid),
            new EventHandlerTable(EventID.WAZA_DMG_PROC3, handler_GlaiveRush_Double),
            new EventHandlerTable(EventID.ACTPROC_START, handler_GlaiveRush_End) });
        static void handler_GlaiveRush_Used(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetPokeParam(args, pokeID).IsDead())
                return;
            AttachMark(args, pokeID, MARK_GLAIVE_RUSH, GlaiveRushMark(), 0);
            Probe("glaiverush_mark");
        }
        static void handler_GlaiveRush_SkipAvoid(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_DEF) == pokeID)
                Common.RewriteEventVar(args, EventVar.Label.GEN_FLAG, TRUE);
        }
        static void handler_GlaiveRush_Double(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_DEF) != pokeID || IsAtk(args, pokeID))
                return;
            Common.MulEventVar(args, EventVar.Label.RATIO, 0x2000);
            Probe("glaiverush_double");
        }
        static void handler_GlaiveRush_End(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) == pokeID)
                Common.RemoveFactor(args);
        }

        // ---- Chilly Reception: snow (BDSP's snow-type weather) for 5 turns (8 with Icy Rock), then the user switches out
        // if a party member can come in (the row's category is "other" - gen9_data DATA_FIX - so this handler runs) ----

        static EventHandlerTable[] s_ChillyReception;
        public static EventHandlerTable[] ADD_ChillyReception() => s_ChillyReception ?? (s_ChillyReception = new[] {
            new EventHandlerTable(EventID.WAZASEQ_START, (in EventHandlerArgs args, byte pokeID) => {
                if (IsAtk(args, pokeID)) BattleText.Say(args, pokeID, BattleText.ChillyReception); }),
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA, handler_ChillyReception),
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA_NO_TARGET, handler_ChillyReception) });
        static void handler_ChillyReception(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetWorkValue(args, 0) != 0)
                return;
            Common.SetWorkValue(args, 0, 1);
            var w = new Section_FromEvent_ChangeWeather.Description();
            w.userPokeID = pokeID;
            w.weather = BtlWeather.BTL_WEATHER_SNOW;
            w.turn = 5;
            if (Common.GetPokeParam(args, pokeID).GetItem() == (ushort)ItemNo.TUMETAIIWA && Common.CheckItemUsable(args, pokeID))
            {
                w.turnUpCount = (byte)calc.ITEM_GetParam((ushort)ItemNo.TUMETAIIWA, Pml.Item.ItemData.PrmID.ATTACK);
                w.turn = (byte)(5 + w.turnUpCount);
            }
            bool weather = Common.ChangeWeather(args, w);
            bool change = false;
            if (Common.CheckChangeEnablePokeExist(args, pokeID))
            {
                var m = new Section_FromEvent_MemberChange.Description();
                m.outPokeID = pokeID;
                m.isInterruptDisable = true;
                change = Common.MemberChange(args, m);
            }
            if (weather || change)
            {
                Common.RewriteEventVar(args, EventVar.Label.SUCCESS_FLAG, TRUE);
                Probe("chillyreception");
            }
        }

        // ---- Revival Blessing: a fainted party member comes back with half its max HP. The player (or the AI) picks it after the
        // move, as in Scarlet / Violet (RevivalChoice); where that stop cannot be had, the first fainted member comes back at once ----

        static EventHandlerTable[] s_RevivalBlessing;
        public static EventHandlerTable[] ADD_RevivalBlessing() => s_RevivalBlessing ?? (s_RevivalBlessing = new[] {
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA, handler_RevivalBlessing),
            new EventHandlerTable(EventID.UNCATEGORIZE_WAZA_NO_TARGET, handler_RevivalBlessing) });
        static void handler_RevivalBlessing(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetWorkValue(args, 0) != 0)
                return;
            Common.SetWorkValue(args, 0, 1);
            BTL_PARTY party = Common.GetPartyData(args, pokeID);
            byte first = RevivalChoice.FirstFainted(party);
            if (first == RevivalChoice.NOBODY)
                return;
            if (!RevivalChoice.Request(args, pokeID))
                Common.Relive(args, RevivalChoice.Description(party.GetMemberData(first)));
            Common.RewriteEventVar(args, EventVar.Label.SUCCESS_FLAG, TRUE);
            Probe("revivalblessing");
        }
    }
}
#endif
