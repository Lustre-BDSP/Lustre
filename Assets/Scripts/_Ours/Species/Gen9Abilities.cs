#if !SWITCH
// National Dex mod: the Gen 9 abilities (#268-310) for the battle engine. Written for Lustre from
// the ability descriptions and the existing BDSP handlers; several (among them Orichalcum Pulse, Hadron Engine, Zero to Hero and Costar) were
// later checked against or corrected from what Scarlet / Violet's own handlers do, and the Tera abilities were written with those handlers read.
// Luminescent's own unused Gen 9 handlers (Lumi/Abilities.cs) were checked: Zero to Hero and Mycelium Might's
// ability-ignore part are reused; its Purifying Salt / Toxic Debris / Mycelium Might priority read as wrong and are redone.
// Add-only and dormant: the Tokusei table gains entries for ability ids only the National Dex mod's data gives a Pokemon
// (Luminescent's and the vanilla data end at 267).
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Pml;
using Pml.WazaData;
using EventHandlerTable = Dpr.Battle.Logic.EventFactor.EventHandlerTable;
using EventHandlerArgs = Dpr.Battle.Logic.EventFactor.EventHandlerArgs;
using T = Dpr.Battle.Logic.Handler.Tokusei;

namespace NatDex
{
    public static class Gen9Abilities
    {
        const int TRUE = 1;
        public const int LINGERING_AROMA = 268, SEED_SOWER = 269, THERMAL_EXCHANGE = 270, ANGER_SHELL = 271, PURIFYING_SALT = 272,
            WELL_BAKED_BODY = 273, WIND_RIDER = 274, GUARD_DOG = 275, ROCKY_PAYLOAD = 276, WIND_POWER = 277, ZERO_TO_HERO = 278,
            COMMANDER = 279, ELECTROMORPHOSIS = 280, PROTOSYNTHESIS = 281, QUARK_DRIVE = 282, GOOD_AS_GOLD = 283,
            VESSEL_OF_RUIN = 284, SWORD_OF_RUIN = 285, TABLETS_OF_RUIN = 286, BEADS_OF_RUIN = 287, ORICHALCUM_PULSE = 288,
            HADRON_ENGINE = 289, OPPORTUNIST = 290, CUD_CHEW = 291, SHARPNESS = 292, SUPREME_OVERLORD = 293, COSTAR = 294,
            TOXIC_DEBRIS = 295, ARMOR_TAIL = 296, EARTH_EATER = 297, MYCELIUM_MIGHT = 298, HOSPITALITY = 299, MINDS_EYE = 300,
            ASPECT_TEAL = 301, ASPECT_HEARTHFLAME = 302, ASPECT_WELLSPRING = 303, ASPECT_CORNERSTONE = 304,
            TOXIC_CHAIN = 305, SUPERSWEET_SYRUP = 306, TERA_SHIFT = 307, TERA_SHELL = 308, TERAFORM_ZERO = 309, POISON_PUPPETEER = 310,
            CHILLING_NEIGH = 264, GRIM_NEIGH = 265, AS_ONE_ICE = 266, AS_ONE_SHADOW = 267;      // (Sword/Shield's, without a handler in BDSP)
        const int MONS_TERAPAGOS = 1024, MONS_PECHARUNT = 1025;

        // wind moves (Gen 9's wind flag; Violet's move rows carry no field for it that BDSP's table has)
        static readonly HashSet<int> WIND = new HashSet<int> { 16, 18, 59, 177, 196, 201, 239, 257, 314, 366, 542, 572, 584, 831, 846, 847, 848 };
        // slicing moves (Gen 9's slicing flag)
        static readonly HashSet<int> SLICING = new HashSet<int> { 15, 75, 163, 210, 314, 332, 348, 400, 403, 404, 427, 440, 533, 534,
            548, 669, 781, 830, 845, 860, 869, 875, 891, 895, 910, 911 };

        public static bool IsWindMove(int waza) => WIND.Contains(waza);
        public static bool IsSlicingMove(int waza) => SLICING.Contains(waza);

        class State { public bool syrupDone, heroSaid; public object battle; }   // battle: POKECON's BTL_POKEPARAMs are reused by later battles (as in Gen9Moves)
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BTL_POKEPARAM, State> s_state =
            new System.Runtime.CompilerServices.ConditionalWeakTable<BTL_POKEPARAM, State>();

        static State Of(in EventHandlerArgs args, byte pokeID)
        {
            State st = s_state.GetOrCreateValue(Common.GetPokeParam(args, pokeID));
            if (!ReferenceEquals(st.battle, args.pMainModule))
            {
                st.battle = args.pMainModule;
                st.syrupDone = st.heroSaid = false;
            }
            return st;
        }

        // ---- the table: Tokusei.NatDex_GrowFuncTable appends these ----

        public static List<KeyValuePair<int, T.HandlerGetFunc>> Table()
        {
            var t = new List<KeyValuePair<int, T.HandlerGetFunc>>();
            void Add(int no, T.HandlerGetFunc fn) => t.Add(new KeyValuePair<int, T.HandlerGetFunc>(no, fn));
            Add(LINGERING_AROMA, ADD_LingeringAroma);
            Add(SEED_SOWER, ADD_SeedSower);
            Add(THERMAL_EXCHANGE, ADD_ThermalExchange);
            Add(ANGER_SHELL, ADD_AngerShell);
            Add(PURIFYING_SALT, ADD_PurifyingSalt);
            Add(WELL_BAKED_BODY, ADD_WellBakedBody);
            Add(WIND_RIDER, ADD_WindRider);
            Add(GUARD_DOG, ADD_GuardDog);
            Add(ROCKY_PAYLOAD, ADD_RockyPayload);
            Add(WIND_POWER, ADD_WindPower);
            Add(ZERO_TO_HERO, ADD_ZeroToHero);
            Add(ELECTROMORPHOSIS, ADD_Electromorphosis);
            Add(PROTOSYNTHESIS, ADD_Protosynthesis);
            Add(QUARK_DRIVE, ADD_QuarkDrive);
            Add(GOOD_AS_GOLD, ADD_GoodAsGold);
            Add(VESSEL_OF_RUIN, ADD_VesselOfRuin);
            Add(SWORD_OF_RUIN, ADD_SwordOfRuin);
            Add(TABLETS_OF_RUIN, ADD_TabletsOfRuin);
            Add(BEADS_OF_RUIN, ADD_BeadsOfRuin);
            Add(ORICHALCUM_PULSE, ADD_OrichalcumPulse);
            Add(HADRON_ENGINE, ADD_HadronEngine);
            Add(SHARPNESS, ADD_Sharpness);
            Add(SUPREME_OVERLORD, ADD_SupremeOverlord);
            Add(TOXIC_DEBRIS, ADD_ToxicDebris);
            Add(ARMOR_TAIL, T.ADD_Zyoounoigen);                      // = Queenly Majesty / Dazzling
            Add(EARTH_EATER, ADD_EarthEater);
            Add(MYCELIUM_MIGHT, ADD_MyceliumMight);
            Add(HOSPITALITY, ADD_Hospitality);
            Add(MINDS_EYE, ADD_MindsEye);
            Add(TOXIC_CHAIN, ADD_ToxicChain);
            Add(SUPERSWEET_SYRUP, ADD_SupersweetSyrup);
            Add(OPPORTUNIST, ADD_Opportunist);
            Add(COSTAR, ADD_Costar);
            Add(COMMANDER, CommanderPair.Handlers);
            Add(210, global::Mega.BattleBond.Handlers);
            Add(FormAbilities.ZEN_MODE, FormAbilities.ADD_ZenMode);
            Add(FormAbilities.STANCE_CHANGE, FormAbilities.ADD_StanceChange);
            Add(FormAbilities.SHIELDS_DOWN, FormAbilities.ADD_ShieldsDown);
            Add(FormAbilities.SCHOOLING, FormAbilities.ADD_Schooling);
            Add(FormAbilities.DISGUISE, FormAbilities.ADD_Disguise);
            Add(FormAbilities.POWER_CONSTRUCT, FormAbilities.ADD_PowerConstruct);
            Add(FormAbilities.GULP_MISSILE, FormAbilities.ADD_GulpMissile);
            Add(FormAbilities.ICE_FACE, FormAbilities.ADD_IceFace);
            Add(FormAbilities.HUNGER_SWITCH, FormAbilities.ADD_HungerSwitch);
            Add(35, Illuminate);
            Add(ASPECT_TEAL, ADD_EmbodyAspect);
            Add(ASPECT_WELLSPRING, ADD_EmbodyAspect);
            Add(ASPECT_HEARTHFLAME, ADD_EmbodyAspect);
            Add(ASPECT_CORNERSTONE, ADD_EmbodyAspect);
            Add(TERA_SHIFT, ADD_TeraShift);
            Add(TERA_SHELL, ADD_TeraShell);
            // Teraform Zero (309) has no handler: TeraCommands.Start runs it (Gen9Abilities.TeraformZero)
            Add(CUD_CHEW, ADD_CudChew);
            Add(POISON_PUPPETEER, ADD_PoisonPuppeteer);
            Add(CHILLING_NEIGH, ADD_ChillingNeigh);
            Add(GRIM_NEIGH, ADD_GrimNeigh);
            Add(AS_ONE_ICE, ADD_AsOneIce);
            Add(AS_ONE_SHADOW, ADD_AsOneShadow);
            return t;
        }

        // Read the Match setting at event time. The registry survives changes of save and mode.
        static EventHandlerTable[] illuminate;
        public static bool IlluminateOn => PcPlatform.PcGameOptions.On("mega.illuminate");
        static EventHandlerTable[] Illuminate(ref EventPriority prio)
        {
            if (illuminate != null) return illuminate;
            var keenEye = T.ADD_Surudoime(ref prio);
            return illuminate = System.Array.ConvertAll(keenEye, row =>
                new EventHandlerTable(row.eventID, (in EventHandlerArgs args, byte id) =>
                {
                    if (IlluminateOn)
                        row.eventHandler(in args, id);
                }));
        }

        static void Probe(string name) => PcPlatform.PcTest.Probe("gen9ab_" + name);
        static bool IsDef(in EventHandlerArgs args, byte pokeID) => Common.GetEventVar(args, EventVar.Label.POKEID_DEF) == pokeID;
        static bool IsAtk(in EventHandlerArgs args, byte pokeID) => Common.GetEventVar(args, EventVar.Label.POKEID_ATK) == pokeID;
        static EventHandlerTable[] Concat(EventHandlerTable[] a, params EventHandlerTable[] b)
        {
            var r = new EventHandlerTable[a.Length + b.Length];
            System.Array.Copy(a, r, a.Length);
            System.Array.Copy(b, 0, r, a.Length, b.Length);
            return r;
        }
        static void RankSelf(in EventHandlerArgs args, byte pokeID, WazaRankEffect type, sbyte volume, bool window = true)
        {
            var d = new Section_FromEvent_RankEffect.Description();
            d.pokeID = pokeID;
            d.targetPokeCount = 1;
            d.targetPokeID[0] = pokeID;
            d.rankType = type;
            d.rankVolume = volume;
            d.isDisplayTokuseiWindow = window;
            d.isSpFailMessageDisplay = true;
            Common.RankEffect(args, d);
        }
        // the holder was hit by a damaging move (not through a substitute), battle not decided
        static bool WasHit(in EventHandlerArgs args, byte pokeID)
        {
            return !Common.CheckShowDown(args) && IsDef(args, pokeID) && Common.GetEventVar(args, EventVar.Label.MIGAWARI_FLAG) == 0;
        }
        // an immunity (as common_TypeNoEffect), by any rule
        static bool NoEffect(in EventHandlerArgs args, byte pokeID, System.Func<int, bool> moveMatches, bool boostsPass = true)
        {
            if (!IsDef(args, pokeID) || IsAtk(args, pokeID))
                return false;
            int waza = Common.GetEventVar(args, EventVar.Label.WAZAID);
            if (!moveMatches(waza) || boostsPass && Common.CheckSimpleEffectOnlyAdvantage((WazaNo)waza))
                return false;
            return Common.RewriteEventVar(args, EventVar.Label.NOEFFECT_FLAG, TRUE);
        }
        static void SetCharge(in EventHandlerArgs args, byte pokeID, int byMove)
        {
            if (Common.GetPokeParam(args, pokeID).IsDead())
                return;
            Gen9Moves.AttachCharge(args, pokeID);       // (the doubling; the flag is only for the AI and the checks that read it)
            Common.TokuseiWindow_In(args, pokeID);
            var flag = new Section_FromEvent_SetContFlag.Description();
            flag.pokeID = pokeID;
            flag.flag = ContFlag.CONTFLG_JUDEN;
            Common.SetContFlag(args, flag);
            BattleText.Say(args, pokeID, BattleText.WindCharge, byMove);
            Common.TokuseiWindow_Out(args, pokeID);
        }

        // ---- Lingering Aroma: whoever touches the holder gets this ability ----

        static EventHandlerTable[] lingeringAromaRows;

        public static EventHandlerTable[] ADD_LingeringAroma(ref EventPriority prio)
        {
            return lingeringAromaRows ??= new[]
            {
                new EventHandlerTable(EventID.WAZA_DMG_REACTION, LingeringAroma_Spread),
            };
        }

        static void LingeringAroma_Spread(in EventHandlerArgs args, byte pokeID)
        {
            if (!WasHit(args, pokeID)) return;
            if (Common.GetEventVar(args, EventVar.Label.WAZA_TOUCH_FLAG) == 0) return;

            byte attacker = (byte)Common.GetEventVar(args, EventVar.Label.POKEID_ATK);
            if (Common.GetPokeParam(args, attacker).GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI) == LINGERING_AROMA) return;

            var change = new Section_FromEvent_ChangeTokusei.Description();
            change.userPokeID = pokeID;
            change.targetPokeID = attacker;
            change.tokuseiID = (TokuseiNo)LINGERING_AROMA;
            change.cause = TokuseiChangeCause.TOKUSEI_CHANGE_CAUSE_MIIRA;
            change.isDisplayTokuseiWindow = !Common.IsFriendPokeID(args, pokeID, attacker);
            BattleText.Setup(change.successMessage, BattleText.LingeringAroma, attacker, LINGERING_AROMA);
            if (Common.ChangeTokusei(args, change)) Probe("lingeringaroma");
        }

        // ---- Seed Sower: hit -> Grassy Terrain ----

        static EventHandlerTable[] s_SeedSower;
        public static EventHandlerTable[] ADD_SeedSower(ref EventPriority prio) => s_SeedSower ?? (s_SeedSower = new[] {
            new EventHandlerTable(EventID.WAZA_DMG_REACTION, handler_SeedSower) });
        static void handler_SeedSower(in EventHandlerArgs args, byte pokeID)
        {
            if (!WasHit(args, pokeID) || Common.GetGround(args) == BtlGround.BTL_GROUND_GRASS)
                return;
            Common.TokuseiWindow_In(args, pokeID);
            var d = new Section_FieldEffect_Add.Description();
            d.pokeID = pokeID;
            d.effect = EffectType.EFF_GROUND;
            d.ground = BtlGround.BTL_GROUND_GRASS;
            d.cont = SICKCONT.MakeTurn(pokeID, 5);
            if (Common.AddFieldEffect(args, d))
                Probe("seedsower");
            Common.TokuseiWindow_Out(args, pokeID);
        }

        // ---- Thermal Exchange: a Fire hit raises Attack; cannot be burned (Water Veil's burn guard) ----

        static EventHandlerTable[] s_ThermalExchange;
        public static EventHandlerTable[] ADD_ThermalExchange(ref EventPriority prio)
        {
            if (s_ThermalExchange != null)
                return s_ThermalExchange;
            EventPriority p = prio;
            return s_ThermalExchange = Concat(T.ADD_MizuNoBale(ref p), new EventHandlerTable(EventID.WAZA_DMG_REACTION, handler_ThermalExchange));
        }
        static void handler_ThermalExchange(in EventHandlerArgs args, byte pokeID)
        {
            if (!WasHit(args, pokeID) || Common.GetEventVar(args, EventVar.Label.WAZA_TYPE) != (int)PokeType.HONOO)
                return;
            RankSelf(args, pokeID, WazaRankEffect.ATTACK, 1);
            Probe("thermalexchange");
        }

        // ---- Anger Shell: a hit taking HP to half or below: Atk / Sp. Atk / Speed +1, Def / Sp. Def -1 (as Berserk) ----

        static EventHandlerTable[] s_AngerShell;
        public static EventHandlerTable[] ADD_AngerShell(ref EventPriority prio) => s_AngerShell ?? (s_AngerShell = new[] {
            new EventHandlerTable(EventID.DAMAGEPROC_START, T.handler_Gyakuzyou_DamegeProcStart),
            new EventHandlerTable(EventID.ICHIGEKI_CHECK, T.handler_Gyakuzyou_IchigekiCheck),
            new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_REAL, handler_AngerShell) });
        static void handler_AngerShell(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.CheckShowDown(args) || !T.common_CheckTarget(args, pokeID) || Common.GetWorkValue(args, 0) != 1)
                return;
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            if ((uint)bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_HP) > calc.QuotMaxHP_Zero(bpp, 2, false))
                return;
            Common.TokuseiWindow_In(args, pokeID);
            RankSelf(args, pokeID, WazaRankEffect.DEFENCE, -1, false);
            RankSelf(args, pokeID, WazaRankEffect.SP_DEFENCE, -1, false);
            RankSelf(args, pokeID, WazaRankEffect.ATTACK, 1, false);
            RankSelf(args, pokeID, WazaRankEffect.SP_ATTACK, 1, false);
            RankSelf(args, pokeID, WazaRankEffect.AGILITY, 1, false);
            Common.TokuseiWindow_Out(args, pokeID);
            Common.SetWorkValue(args, 0, 0);
            Probe("angershell");
        }

        // ---- Purifying Salt: no status conditions; Ghost moves hit it with half the attacking stat ----

        static EventHandlerTable[] s_PurifyingSalt;
        public static EventHandlerTable[] ADD_PurifyingSalt(ref EventPriority prio) => s_PurifyingSalt ?? (s_PurifyingSalt = new[] {
            new EventHandlerTable(EventID.ATTACKER_POWER, handler_PurifyingSalt_Ghost),
            new EventHandlerTable(EventID.ADDSICK_CHECKFAIL, handler_PurifyingSalt_Sick),
            new EventHandlerTable(EventID.CHECK_INEMURI, Lumi.Abilities.handler_PurifyingSalt_InemuriCheck) });
        static void handler_PurifyingSalt_Ghost(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsDef(args, pokeID) || Common.GetEventVar(args, EventVar.Label.WAZA_TYPE) != (int)PokeType.GHOST)
                return;
            Common.MulEventVar(args, EventVar.Label.RATIO, 0x800);
            Probe("purifyingsalt_ghost");
        }
        static void handler_PurifyingSalt_Sick(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsDef(args, pokeID))
                return;
            int sick = Common.GetEventVar(args, EventVar.Label.SICKID);
            if (sick < (int)WazaSick.WAZASICK_MAHI || sick > (int)WazaSick.WAZASICK_DOKU)
                if (sick != (int)WazaSick.WAZASICK_AKUBI)
                    return;
            if (Common.RewriteEventVar(args, EventVar.Label.FAIL_FLAG, TRUE))
                Probe("purifyingsalt_guard");
        }

        // ---- Well-Baked Body: Fire moves do nothing; Defense +2 instead (as Sap Sipper) ----

        static EventHandlerTable[] s_WellBakedBody;
        public static EventHandlerTable[] ADD_WellBakedBody(ref EventPriority prio) => s_WellBakedBody ?? (s_WellBakedBody = new[] {
            new EventHandlerTable(EventID.NOEFFECT_CHECK_TOKUSEI, handler_WellBakedBody) });
        static void handler_WellBakedBody(in EventHandlerArgs args, byte pokeID)
        {
            if (!T.common_TypeNoEffect(args, pokeID, (byte)PokeType.HONOO))
                return;
            T.common_TypeNoEffect_Rankup(args, pokeID, WazaRankEffect.DEFENCE, 2);
            Common.RewriteEventVar(args, EventVar.Label.MESSAGE_DISPLAYED, TRUE);
            Probe("wellbakedbody");
        }

        // ---- Earth Eater: Ground moves heal 1/4 instead (as Water Absorb) ----

        static EventHandlerTable[] s_EarthEater;
        public static EventHandlerTable[] ADD_EarthEater(ref EventPriority prio) => s_EarthEater ?? (s_EarthEater = new[] {
            new EventHandlerTable(EventID.NOEFFECT_CHECK_TOKUSEI, handler_EarthEater) });
        static void handler_EarthEater(in EventHandlerArgs args, byte pokeID)
        {
            if (!T.common_TypeNoEffect(args, pokeID, (byte)PokeType.JIMEN))
                return;
            T.common_TypeRecoverHP(args, pokeID, 4);
            Probe("eartheater");
        }

        // ---- Wind Rider: wind moves do nothing; Attack +1 instead, and when Tailwind blows on its side ----

        static EventHandlerTable[] s_WindRider;
        public static EventHandlerTable[] ADD_WindRider(ref EventPriority prio) => s_WindRider ?? (s_WindRider = new[] {
            new EventHandlerTable(EventID.NOEFFECT_CHECK_TOKUSEI, handler_WindRider),
            new EventHandlerTable(EventID.MEMBER_IN, handler_WindRider_In),
            new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, handler_WindRider_In),
            new EventHandlerTable(TailwindBlows, handler_WindRider_Tailwind) });

        // Tailwind on the holder's side. Violet has an event for a side effect that has just begun; BDSP has none, so Tailwind's
        // start (Section_SideEffect_Add, m210) sends this one of ours, with the side in SIDE. No engine handler has the id.
        const EventID TailwindBlows = (EventID)1000;
        public static void SideEffectStarted(EventLauncher launcher, BtlSide side, BtlSideEffect effect)
        {
            if (effect != BtlSideEffect.BTL_SIDEEFF_OIKAZE)
                return;
            var events = launcher.m_pEventSystem;
            events.EVENTVAR_Push();
            events.EVENTVAR_SetConstValue(EventVar.Label.SIDE, (int)side);
            events.CallEvent(TailwindBlows);
            events.EVENTVAR_Pop();
        }
        static bool OwnSide(in EventHandlerArgs args, byte pokeID) =>
            Common.GetEventVar(args, EventVar.Label.SIDE) == (int)Common.PokeIDtoSide(args, pokeID);
        static void handler_WindRider_Tailwind(in EventHandlerArgs args, byte pokeID)
        {
            if (!OwnSide(args, pokeID))
                return;
            RankSelf(args, pokeID, WazaRankEffect.ATTACK, 1);
            Probe("windrider_tailwind");
        }
        static void handler_WindRider_In(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID
                || !Dpr.Battle.Logic.Handler.Side.IsExist(args.pEventSystem, Common.PokeIDtoSide(args, pokeID), BtlSideEffect.BTL_SIDEEFF_OIKAZE))
                return;
            RankSelf(args, pokeID, WazaRankEffect.ATTACK, 1);
            Probe("windrider_tailwind");
        }
        static void handler_WindRider(in EventHandlerArgs args, byte pokeID)
        {
            if (!NoEffect(args, pokeID, IsWindMove))
                return;
            T.common_TypeNoEffect_Rankup(args, pokeID, WazaRankEffect.ATTACK, 1);
            Common.RewriteEventVar(args, EventVar.Label.MESSAGE_DISPLAYED, TRUE);
            Probe("windrider");
        }

        // ---- Wind Power / Electromorphosis: hit by a wind move (or its side's Tailwind) / any move -> charged: the next Electric
        // move x2 (Gen9Moves.AttachCharge) ----

        static EventHandlerTable[] s_WindPower, s_Electromorphosis;
        public static EventHandlerTable[] ADD_WindPower(ref EventPriority prio) => s_WindPower ?? (s_WindPower = new[] {
            new EventHandlerTable(EventID.WAZA_DMG_REACTION, handler_WindPower),
            new EventHandlerTable(TailwindBlows, handler_WindPower_Tailwind) });
        static void handler_WindPower_Tailwind(in EventHandlerArgs args, byte pokeID)
        {
            if (!OwnSide(args, pokeID))
                return;
            SetCharge(args, pokeID, (int)WazaNo.OIKAZE);
            Probe("windpower");
        }
        public static EventHandlerTable[] ADD_Electromorphosis(ref EventPriority prio) => s_Electromorphosis ?? (s_Electromorphosis = new[] {
            new EventHandlerTable(EventID.WAZA_DMG_REACTION, handler_Electromorphosis) });
        static void handler_WindPower(in EventHandlerArgs args, byte pokeID)
        {
            if (!WasHit(args, pokeID) || IsAtk(args, pokeID) || !IsWindMove(Common.GetEventVar(args, EventVar.Label.WAZAID)))
                return;
            SetCharge(args, pokeID, Common.GetEventVar(args, EventVar.Label.WAZAID));
            Probe("windpower");
        }
        static void handler_Electromorphosis(in EventHandlerArgs args, byte pokeID)
        {
            if (!WasHit(args, pokeID) || IsAtk(args, pokeID))
                return;
            SetCharge(args, pokeID, Common.GetEventVar(args, EventVar.Label.WAZAID));
            Probe("electromorphosis");
        }

        // ---- Guard Dog: Intimidate raises its Attack instead; cannot be forced out (Suction Cups) ----

        static EventHandlerTable[] s_GuardDog;
        public static EventHandlerTable[] ADD_GuardDog(ref EventPriority prio)
        {
            if (s_GuardDog != null)
                return s_GuardDog;
            EventPriority p = prio;
            return s_GuardDog = Concat(T.ADD_Kyuuban(ref p),
                new EventHandlerTable(EventID.RANKEFF_LAST_CHECK, handler_GuardDog_Check),
                new EventHandlerTable(EventID.RANKEFF_FAILED, handler_GuardDog_Failed));
        }
        const byte GUARDDOG_WORK = 3;
        static void handler_GuardDog_Check(in EventHandlerArgs args, byte pokeID) => T.common_IkakuNoEffect_RankEffectLastCheck(args, pokeID, GUARDDOG_WORK);
        static void handler_GuardDog_Failed(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID || Common.GetWorkValue(args, GUARDDOG_WORK) == 0)
                return;
            Common.SetWorkValue(args, GUARDDOG_WORK, 0);
            RankSelf(args, pokeID, WazaRankEffect.ATTACK, 1);
            Probe("guarddog");
        }

        // ---- Rocky Payload: Rock moves x1.5 (as Steelworker) / Sharpness: slicing moves x1.5 ----

        static EventHandlerTable[] s_RockyPayload, s_Sharpness;
        public static EventHandlerTable[] ADD_RockyPayload(ref EventPriority prio) => s_RockyPayload ?? (s_RockyPayload = new[] {
            new EventHandlerTable(EventID.ATTACKER_POWER, handler_RockyPayload) });
        static void handler_RockyPayload(in EventHandlerArgs args, byte pokeID)
        {
            if (IsAtk(args, pokeID) && Common.GetEventVar(args, EventVar.Label.WAZA_TYPE) == (int)PokeType.IWA)
            {
                Common.MulEventVar(args, EventVar.Label.RATIO, 0x1800);
                Probe("rockypayload");
            }
        }
        public static EventHandlerTable[] ADD_Sharpness(ref EventPriority prio) => s_Sharpness ?? (s_Sharpness = new[] {
            new EventHandlerTable(EventID.WAZA_POWER, handler_Sharpness) });
        static void handler_Sharpness(in EventHandlerArgs args, byte pokeID)
        {
            if (IsAtk(args, pokeID) && IsSlicingMove(Common.GetEventVar(args, EventVar.Label.WAZAID)))
            {
                Common.MulEventVar(args, EventVar.Label.WAZA_POWER_RATIO, 0x1800);
                Probe("sharpness");
            }
        }

        // ---- Protosynthesis (harsh sunlight) / Quark Drive (Electric Terrain): the highest stat x1.3, Speed x1.5
        // (Booster Energy is not an item this engine has) ----

        static EventHandlerTable[] s_Protosynthesis, s_QuarkDrive;
        public static EventHandlerTable[] ADD_Protosynthesis(ref EventPriority prio) => s_Protosynthesis ?? (s_Protosynthesis = ParadoxTable(
            new EventHandlerTable(EventID.WEATHER_CHANGE_AFTER, handler_Paradox_Check),
            new EventHandlerTable(EventID.NOTIFY_AIRLOCK, handler_Paradox_Check)));
        public static EventHandlerTable[] ADD_QuarkDrive(ref EventPriority prio) => s_QuarkDrive ?? (s_QuarkDrive = ParadoxTable(
            new EventHandlerTable(EventID.CHANGE_GROUND_AFTER, handler_Paradox_Check),
            new EventHandlerTable(TerrainEnds, handler_Paradox_Check)));
        // Violet sends its terrain event at the end of a terrain too. BDSP does not, so Section_FieldEffect_End (m214) sends this one of
        // ours. No engine handler has the id.
        const EventID TerrainEnds = (EventID)1001;
        public static void TerrainEnded(EventLauncher launcher)
        {
            var events = launcher.m_pEventSystem;
            events.EVENTVAR_Push();
            events.CallEvent(TerrainEnds);
            events.EVENTVAR_Pop();
        }
        static EventHandlerTable[] ParadoxTable(params EventHandlerTable[] changes) => Concat(new[] {
            new EventHandlerTable(EventID.MEMBER_IN_COMP, handler_Paradox_Check),
            new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, handler_Paradox_Check),
            new EventHandlerTable(EventID.ATTACKER_POWER, handler_Paradox_Atk),
            new EventHandlerTable(EventID.DEFENDER_GUARD, handler_Paradox_Def),
            new EventHandlerTable(EventID.CALC_AGILITY, handler_Paradox_Spe) }, changes);
        static bool ParadoxActive(in EventHandlerArgs args, byte pokeID)
        {
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            int ab = bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI);
            if (ab == PROTOSYNTHESIS)
                return calc.IsShineWeather(Common.GetLocalWeather(args, pokeID));
            if (ab == QUARK_DRIVE)
                return Common.GetGround(args) == BtlGround.BTL_GROUND_ELEKI;
            return false;
        }
        // The stat is chosen when the effect begins and stays until it ends, whatever the stat stages do meanwhile (Violet keeps it
        // in the ability's work). It is chosen where the weather, the terrain or the field's Pokemon change; there its beginning and
        // its end are announced.
        const byte PARADOX_WORK = 0;
        static void handler_Paradox_Check(in EventHandlerArgs args, byte pokeID) => ParadoxBoosted(args, pokeID, true);
        static BTL_POKEPARAM.ValueID ParadoxBoosted(in EventHandlerArgs args, byte pokeID, bool show = false)
        {
            if (!ParadoxActive(args, pokeID))
            {
                if (show && Common.GetWorkValue(args, PARADOX_WORK) != 0)
                {
                    Common.SetWorkValue(args, PARADOX_WORK, 0);
                    if (!Common.GetPokeParam(args, pokeID).IsDead() && Common.GetExistFrontPokePos(args, pokeID) != BtlPokePos.POS_NULL)
                    {
                        Common.TokuseiWindow_In(args, pokeID);
                        BattleText.Say(args, pokeID, Quark(args, pokeID) ? BattleText.TerrainBoostEnd : BattleText.SunBoostEnd);
                        Common.TokuseiWindow_Out(args, pokeID);
                        Probe("paradox_off");
                    }
                }
                return BTL_POKEPARAM.ValueID.BPP_VALUE_NULL;
            }
            if (Common.GetWorkValue(args, PARADOX_WORK) == 0)
            {
                var stat = ParadoxStat(Common.GetPokeParam(args, pokeID));
                // Not kept yet: those who enter are sorted by Speed before their entry's events, and a stat kept there silently
                // took the announcement away from a Pokemon that came into the sun or the terrain.
                if (!show) return stat;
                Common.SetWorkValue(args, PARADOX_WORK, (int)stat);
                Common.TokuseiWindow_In(args, pokeID);
                BattleText.Say(args, pokeID, Quark(args, pokeID) ? BattleText.TerrainBoost : BattleText.SunBoost);
                BattleText.Say(args, pokeID, BattleText.Heightened + System.Array.IndexOf(s_paradoxStats, stat));
                Common.TokuseiWindow_Out(args, pokeID);
                Probe("paradox_on");
            }
            return (BTL_POKEPARAM.ValueID)Common.GetWorkValue(args, PARADOX_WORK);
        }
        static bool Quark(in EventHandlerArgs args, byte pokeID) =>
            Common.GetPokeParam(args, pokeID).GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI) == QUARK_DRIVE;
        static readonly BTL_POKEPARAM.ValueID[] s_paradoxStats = { BTL_POKEPARAM.ValueID.BPP_ATTACK, BTL_POKEPARAM.ValueID.BPP_DEFENCE,
            BTL_POKEPARAM.ValueID.BPP_SP_ATTACK, BTL_POKEPARAM.ValueID.BPP_SP_DEFENCE, BTL_POKEPARAM.ValueID.BPP_AGILITY };
        // the highest of Attack / Defense / Sp. Atk / Sp. Def / Speed (stat stages included; ties go to the earlier one)
        static BTL_POKEPARAM.ValueID ParadoxStat(BTL_POKEPARAM bpp)
        {
            BTL_POKEPARAM.ValueID best = s_paradoxStats[0];
            int bv = -1;
            foreach (var id in s_paradoxStats)
            {
                int v = bpp.GetValue(id);
                if (v > bv) { bv = v; best = id; }
            }
            return best;
        }
        static void handler_Paradox_Atk(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID))
                return;
            var st = ParadoxBoosted(args, pokeID);
            int dt = Common.GetEventVar(args, EventVar.Label.DAMAGE_TYPE);
            if ((st == BTL_POKEPARAM.ValueID.BPP_ATTACK && dt == (int)WazaDamageType.PHYSIC) ||
                (st == BTL_POKEPARAM.ValueID.BPP_SP_ATTACK && dt == (int)WazaDamageType.SPECIAL))
            {
                Common.MulEventVar(args, EventVar.Label.RATIO, 5325);
                Probe("paradox_atk");
            }
        }
        static void handler_Paradox_Def(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsDef(args, pokeID))
                return;
            var st = ParadoxBoosted(args, pokeID);
            int dt = Common.GetEventVar(args, EventVar.Label.DAMAGE_TYPE);
            if ((st == BTL_POKEPARAM.ValueID.BPP_DEFENCE && dt == (int)WazaDamageType.PHYSIC) ||
                (st == BTL_POKEPARAM.ValueID.BPP_SP_DEFENCE && dt == (int)WazaDamageType.SPECIAL))
            {
                Common.MulEventVar(args, EventVar.Label.RATIO, 5325);
                Probe("paradox_def");
            }
        }
        static void handler_Paradox_Spe(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID)
                return;
            if (ParadoxBoosted(args, pokeID) == BTL_POKEPARAM.ValueID.BPP_AGILITY)
                Common.MulEventVar(args, EventVar.Label.RATIO, 0x1800);
        }

        // ---- Good as Gold: status moves of others do nothing to it ----

        static EventHandlerTable[] s_GoodAsGold;
        public static EventHandlerTable[] ADD_GoodAsGold(ref EventPriority prio) => s_GoodAsGold ?? (s_GoodAsGold = new[] {
            new EventHandlerTable(EventID.NOEFFECT_CHECK_TOKUSEI, handler_GoodAsGold) });
        static void handler_GoodAsGold(in EventHandlerArgs args, byte pokeID)
        {
            // (any status move of another Pokemon, an ally's Decorate or Coaching included)
            if (!NoEffect(args, pokeID, w => WAZADATA.GetDamageType((WazaNo)w) == WazaDamageType.NONE, boostsPass: false))
                return;
            var msg = new Section_FromEvent_Message.Description();
            msg.pokeID = pokeID;
            msg.isDisplayTokuseiWindow = true;
            msg.message.Setup(BtlStrType.BTL_STRTYPE_SET, BTL_STRID_SET.NoEffect);
            msg.message.AddArg(pokeID);
            Common.Message(args, msg);
            Common.RewriteEventVar(args, EventVar.Label.MESSAGE_DISPLAYED, TRUE);
            Probe("goodasgold");
        }

        // ---- the Ruin abilities: every OTHER Pokemon's stat x0.75 (Vessel Sp. Atk, Sword Defense, Tablets Attack, Beads
        // Sp. Def); a Pokemon with the same Ruin ability is not affected ----

        static EventHandlerTable[] s_VesselOfRuin, s_SwordOfRuin, s_TabletsOfRuin, s_BeadsOfRuin;
        public static EventHandlerTable[] ADD_VesselOfRuin(ref EventPriority prio) => s_VesselOfRuin ?? (s_VesselOfRuin = new[] {
            new EventHandlerTable(EventID.MEMBER_IN, handler_Ruin_In), new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, handler_Ruin_In),
            new EventHandlerTable(EventID.ATTACKER_POWER, handler_VesselOfRuin) });
        public static EventHandlerTable[] ADD_SwordOfRuin(ref EventPriority prio) => s_SwordOfRuin ?? (s_SwordOfRuin = new[] {
            new EventHandlerTable(EventID.MEMBER_IN, handler_Ruin_In), new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, handler_Ruin_In),
            new EventHandlerTable(EventID.DEFENDER_GUARD, handler_SwordOfRuin) });
        public static EventHandlerTable[] ADD_TabletsOfRuin(ref EventPriority prio) => s_TabletsOfRuin ?? (s_TabletsOfRuin = new[] {
            new EventHandlerTable(EventID.MEMBER_IN, handler_Ruin_In), new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, handler_Ruin_In),
            new EventHandlerTable(EventID.ATTACKER_POWER, handler_TabletsOfRuin) });
        public static EventHandlerTable[] ADD_BeadsOfRuin(ref EventPriority prio) => s_BeadsOfRuin ?? (s_BeadsOfRuin = new[] {
            new EventHandlerTable(EventID.MEMBER_IN, handler_Ruin_In), new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, handler_Ruin_In),
            new EventHandlerTable(EventID.DEFENDER_GUARD, handler_BeadsOfRuin) });
        static void handler_Ruin_In(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID)
                return;
            int line = Common.GetPokeParam(args, pokeID).GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI) switch {
                VESSEL_OF_RUIN => BattleText.VesselOfRuin, SWORD_OF_RUIN => BattleText.SwordOfRuin,
                TABLETS_OF_RUIN => BattleText.TabletsOfRuin, _ => BattleText.BeadsOfRuin };
            Common.TokuseiWindow_In(args, pokeID);
            BattleText.Say(args, pokeID, line);
            Common.TokuseiWindow_Out(args, pokeID);
        }
        static void ruin(in EventHandlerArgs args, byte pokeID, EventVar.Label who, WazaDamageType dt, int ability, string probe)
        {
            byte other = (byte)Common.GetEventVar(args, who);
            if (other == pokeID || Common.GetEventVar(args, EventVar.Label.DAMAGE_TYPE) != (int)dt)
                return;
            // One field-wide effect however many Pokemon have the ability (Violet keeps it as such), so one holder acts for all: the
            // one with the lowest number. It leaves a Pokemon with the same ability alone.
            foreach (byte id in Gen9Moves.FrontPokemon(args, pokeID))
            {
                BTL_POKEPARAM holder = Common.GetPokeParam(args, id);
                if (!holder.IsDead() && holder.GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI_EFFECTIVE) == ability && (id == other || id < pokeID))
                    return;
            }
            Common.MulEventVar(args, EventVar.Label.RATIO, 0xC00);
            Probe(probe);
        }
        static void handler_VesselOfRuin(in EventHandlerArgs args, byte pokeID) => ruin(args, pokeID, EventVar.Label.POKEID_ATK, WazaDamageType.SPECIAL, VESSEL_OF_RUIN, "vesselofruin");
        static void handler_TabletsOfRuin(in EventHandlerArgs args, byte pokeID) => ruin(args, pokeID, EventVar.Label.POKEID_ATK, WazaDamageType.PHYSIC, TABLETS_OF_RUIN, "tabletsofruin");
        static void handler_SwordOfRuin(in EventHandlerArgs args, byte pokeID) => ruin(args, pokeID, EventVar.Label.POKEID_DEF, WazaDamageType.PHYSIC, SWORD_OF_RUIN, "swordofruin");
        static void handler_BeadsOfRuin(in EventHandlerArgs args, byte pokeID) => ruin(args, pokeID, EventVar.Label.POKEID_DEF, WazaDamageType.SPECIAL, BEADS_OF_RUIN, "beadsofruin");

        // ---- Orichalcum Pulse: harsh sunlight on entry; physical moves x1.33 in it.
        //      Hadron Engine: Electric Terrain on entry; special moves x1.33 on it ----

        static EventHandlerTable[] s_OrichalcumPulse, s_HadronEngine;
        public static EventHandlerTable[] ADD_OrichalcumPulse(ref EventPriority prio) => s_OrichalcumPulse ?? (s_OrichalcumPulse = new[] {
            new EventHandlerTable(EventID.MEMBER_IN, handler_OrichalcumPulse_In),
            new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, handler_OrichalcumPulse_In),
            new EventHandlerTable(EventID.ATTACKER_POWER, handler_OrichalcumPulse) });
        public static EventHandlerTable[] ADD_HadronEngine(ref EventPriority prio) => s_HadronEngine ?? (s_HadronEngine = new[] {
            new EventHandlerTable(EventID.MEMBER_IN, handler_HadronEngine_In),
            new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, handler_HadronEngine_In),
            new EventHandlerTable(EventID.ATTACKER_POWER, handler_HadronEngine) });
        // Both announce themselves (as in Violet): one line when they bring the sun or the terrain, in place of its usual
        // one, another when it is there already. Without those texts they are Drought and Electric Surge, as is a sun they cannot
        // bring (a Primal weather's refusal).
        internal const ChangeWeatherCause OwnWeatherLine = (ChangeWeatherCause)100;
        static bool Announce(in EventHandlerArgs args, byte pokeID, bool there, int line)
        {
            if (!there || !BattleText.Has(line))
                return false;
            Common.TokuseiWindow_In(args, pokeID);
            BattleText.Say(args, pokeID, line);
            Common.TokuseiWindow_Out(args, pokeID);
            return true;
        }
        static void handler_OrichalcumPulse_In(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID
                || Announce(args, pokeID, calc.IsShineWeather(Common.GetWeather(args)), BattleText.SunPulseBasked))
                return;
            byte longer = 0;
            if (Common.GetPokeParam(args, pokeID).GetItem() == (ushort)ItemNo.ATUIIWA && Common.CheckItemUsable(args, pokeID))
                longer = (byte)calc.ITEM_GetParam((ushort)ItemNo.ATUIIWA, Pml.Item.ItemData.PrmID.ATTACK);
            var sections = args.pSectionContainer;
            var may = new Section_ChangeWeather_Check.Result();
            sections.GetSection_ChangeWeather_Check().Execute(may, new Section_ChangeWeather_Check.Description {
                weather = BtlWeather.BTL_WEATHER_SHINE, turn = (byte)(5 + longer) });
            if (may.result != ChangeWeatherResult.OK || !BattleText.Has(BattleText.SunPulse))
            {
                T.handler_Hideri(args, pokeID);
                return;
            }
            Common.TokuseiWindow_In(args, pokeID);
            BattleText.Say(args, pokeID, BattleText.SunPulse);
            sections.GetSection_ChangeWeather().Execute(new Section_ChangeWeather.Result(), new Section_ChangeWeather.Description {
                weather = BtlWeather.BTL_WEATHER_SHINE, turn = (byte)(5 + longer), turnUpCount = longer, causePokeID = pokeID, cause = OwnWeatherLine });
            Common.TokuseiWindow_Out(args, pokeID);
            Probe("orichalcumpulse_sun");
        }
        static void handler_HadronEngine_In(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID
                || Announce(args, pokeID, Common.GetGround(args) == BtlGround.BTL_GROUND_ELEKI, BattleText.TerrainEngineUsed))
                return;
            if (!BattleText.Has(BattleText.TerrainEngine))
            {
                T.handler_ElecMaker_MemberIn(args, pokeID);
                return;
            }
            var d = new Section_FieldEffect_Add.Description { pokeID = pokeID, effect = EffectType.EFF_GROUND, ground = BtlGround.BTL_GROUND_ELEKI,
                cont = SICKCONT.MakeTurn(pokeID, 5), isDisplayTokuseiWindow = true };
            BattleText.Setup(d.successMessage, BattleText.TerrainEngine, pokeID);
            if (Common.AddFieldEffect(args, d))
                Probe("hadronengine_terrain");
        }
        static void handler_OrichalcumPulse(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetEventVar(args, EventVar.Label.DAMAGE_TYPE) != (int)WazaDamageType.PHYSIC)
                return;
            if (!calc.IsShineWeather(Common.GetLocalWeather(args, pokeID)))
                return;
            Common.MulEventVar(args, EventVar.Label.RATIO, 5461);
            Probe("orichalcumpulse");
        }
        static void handler_HadronEngine(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetEventVar(args, EventVar.Label.DAMAGE_TYPE) != (int)WazaDamageType.SPECIAL)
                return;
            if (Common.GetGround(args) != BtlGround.BTL_GROUND_ELEKI)
                return;
            Common.MulEventVar(args, EventVar.Label.RATIO, 5461);
            Probe("hadronengine");
        }

        // ---- Supreme Overlord: +10% power per party member that had fainted when it came in (up to 5) ----

        static EventHandlerTable[] s_SupremeOverlord;
        public static EventHandlerTable[] ADD_SupremeOverlord(ref EventPriority prio) => s_SupremeOverlord ?? (s_SupremeOverlord = new[] {
            new EventHandlerTable(EventID.MEMBER_IN, handler_SupremeOverlord_In),
            new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, handler_SupremeOverlord_In),
            new EventHandlerTable(EventID.WAZA_POWER, handler_SupremeOverlord) });
        // Counted when it comes in (or gets the ability) and kept: an ally that faints later adds nothing until the next entry.
        static void handler_SupremeOverlord_In(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID)
                return;
            int dead = System.Math.Min(5, Gen9Moves.FaintCount(Common.GetPartyData(args, pokeID)));
            Common.SetWorkValue(args, 0, dead);
            if (dead == 0)
                return;
            Common.TokuseiWindow_In(args, pokeID);
            BattleText.Say(args, pokeID, BattleText.SupremeOverlord);
            Common.TokuseiWindow_Out(args, pokeID);
        }
        static void handler_SupremeOverlord(in EventHandlerArgs args, byte pokeID)
        {
            int dead = Common.GetWorkValue(args, 0);
            if (!IsAtk(args, pokeID) || dead == 0)
                return;
            Common.MulEventVar(args, EventVar.Label.WAZA_POWER_RATIO, (4096 * (10 + dead) + 5) / 10);
            Probe("supremeoverlord_" + dead);
        }

        // ---- Toxic Debris: hit by a physical move -> Toxic Spikes on the attacker's side ----

        static EventHandlerTable[] s_ToxicDebris;
        public static EventHandlerTable[] ADD_ToxicDebris(ref EventPriority prio) => s_ToxicDebris ?? (s_ToxicDebris = new[] {
            new EventHandlerTable(EventID.WAZA_DMG_REACTION, handler_ToxicDebris) });
        static void handler_ToxicDebris(in EventHandlerArgs args, byte pokeID)
        {
            if (!WasHit(args, pokeID) || Common.GetEventVar(args, EventVar.Label.DAMAGE_TYPE) != (int)WazaDamageType.PHYSIC)
                return;
            // Move helpers only accept the attacker. This hazard belongs to the defender,
            // even when an ally triggered it with a spread move.
            var side = Common.PokeIDtoOpponentSide(args, pokeID);
            const BtlSideEffect spikes = BtlSideEffect.BTL_SIDEEFF_DOKUBISI;
            if (args.pBattleEnv.GetSideEffectStatus(side, spikes).GetAddCount() >= 2)
                return;
            var hazard = new Section_SideEffect_Add.Description
            {
                side = side, effect = spikes, pokeID = pokeID, cont = SICKCONT.MakePermanent(pokeID),
                isReplaceSuccessMessageArgs0ByExpandSide = true
            };
            hazard.successMessage.Setup(BtlStrType.BTL_STRTYPE_STD, (ushort)BTL_STRID_STD.Dokubisi);
            hazard.successMessage.AddArg((int)side);
            Common.TokuseiWindow_In(args, pokeID);
            if (Common.AddSideEffect(args, hazard))
                Probe("toxicdebris");
            Common.TokuseiWindow_Out(args, pokeID);
        }

        // ---- Mycelium Might: its status moves go last in their priority bracket and ignore abilities ----

        static EventHandlerTable[] s_MyceliumMight;
        public static EventHandlerTable[] ADD_MyceliumMight(ref EventPriority prio) => s_MyceliumMight ?? (s_MyceliumMight = new[] {
            new EventHandlerTable(EventID.CHECK_SP_PRIORITY, handler_MyceliumMight_Priority),
            new EventHandlerTable(EventID.WAZASEQ_START, Lumi.Abilities.handler_MyceliumMight_Start),
            new EventHandlerTable(EventID.WAZASEQ_END, handler_MyceliumMight_End),
            new EventHandlerTable(EventID.TOKUSEI_DISABLE, handler_MyceliumMight_End) });
        // Both events name the Pokemon POKEID. (Luminescent's unused handler asks for POKEID_ATK, which neither sets: the skip check
        // stayed on after the first status move, and every ability Mold Breaker can ignore was off for the whole field.)
        static void handler_MyceliumMight_End(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID || Common.GetWorkValue(args, 0) == 0)
                return;
            Common.DetachSkipCheckHandler(args);
            Common.SetWorkValue(args, 0, 0);
            Probe("myceliummight_end");
        }
        static void handler_MyceliumMight_Priority(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.SP_PRIORITY) != (int)BtlSpecialPri.BTL_SPPRI_DEFAULT)
                return;
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID || Common.IsAllActDoneByPokeID(args, pokeID))
                return;
            PokeAction action = Common.SearchByPokeID(args, pokeID, true, true);
            if (action == null || WAZADATA.GetDamageType(PokeAction.GetWazaID(action)) != WazaDamageType.NONE)
                return;
            Common.RewriteEventVar(args, EventVar.Label.SP_PRIORITY, (int)BtlSpecialPri.BTL_SPPRI_LOW);
            Probe("myceliummight");
        }

        // ---- Zero to Hero: Palafin turns into its Hero Form as it leaves the field and stays so (Luminescent's unused handler, for
        // Palafin alone: any other holder would take ITS form 1 for good) ----

        const int MONS_PALAFIN = 964;
        static EventHandlerTable[] s_ZeroToHero;
        public static EventHandlerTable[] ADD_ZeroToHero(ref EventPriority prio) => s_ZeroToHero ?? (s_ZeroToHero = new[] {
            new EventHandlerTable(EventID.MEMBER_IN, handler_ZeroToHero_In),
            new EventHandlerTable(EventID.MEMBER_OUT_FIXED, handler_ZeroToHero) });
        // Back in its Hero Form for the first time: said once a battle (as in Violet).
        static void handler_ZeroToHero_In(in EventHandlerArgs args, byte pokeID)
        {
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID || bpp.GetMonsNo() != MONS_PALAFIN || bpp.GetFormNo() != 1
                || Of(args, pokeID).heroSaid)
                return;
            Of(args, pokeID).heroSaid = true;
            Common.TokuseiWindow_In(args, pokeID);
            BattleText.Say(args, pokeID, BattleText.ZeroToHero);
            Common.TokuseiWindow_Out(args, pokeID);
            Probe("zerotohero_said");
        }
        static void handler_ZeroToHero(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetPokeParam(args, pokeID).GetMonsNo() == MONS_PALAFIN)
                Lumi.Abilities.handler_ZeroToHero_MemberOutFixed(args, pokeID);
        }

        // ---- entry effects that need everybody in place (Hospitality, Costar): BDSP's "all are in" event names nobody, so the
        // holder notes its own entry first and acts at that event; an ability gained later acts at once ----

        static EventHandlerTable[] AfterEntry(EventFactor.EventHandler act) => new[] {
            new EventHandlerTable(EventID.MEMBER_IN, (in EventHandlerArgs args, byte pokeID) => {
                if (Common.GetEventVar(args, EventVar.Label.POKEID) == pokeID) Common.SetWorkValue(args, 0, 1); }),
            new EventHandlerTable(EventID.MEMBER_IN_COMP, (in EventHandlerArgs args, byte pokeID) => {
                if (Common.GetWorkValue(args, 0) == 0) return;
                Common.SetWorkValue(args, 0, 0);
                act(args, pokeID); }),
            new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, (in EventHandlerArgs args, byte pokeID) => {
                if (Common.GetEventVar(args, EventVar.Label.POKEID) == pokeID) act(args, pokeID); }) };

        // ---- Hospitality: on entry the allies on the field recover 1/4 of their max HP ----

        static EventHandlerTable[] s_Hospitality;
        public static EventHandlerTable[] ADD_Hospitality(ref EventPriority prio) => s_Hospitality ?? (s_Hospitality = AfterEntry(handler_Hospitality));
        static void handler_Hospitality(in EventHandlerArgs args, byte pokeID)
        {
            byte[] ids = new byte[6];
            var exPos = new ExPokePos(ExPokePos.ExPosType.AREA_FRIENDS, Common.GetExistFrontPokePos(args, pokeID));
            byte n = Common.ExpandExistPokeID(args, exPos, ids);
            for (int i = 0; i < n; i++)
            {
                BTL_POKEPARAM t = Common.GetPokeParam(args, ids[i]);
                if (ids[i] == pokeID || t.IsDead() || t.IsHPFull())
                    continue;
                var rec = new Section_RecoverHP.Description();
                rec.userPokeID = pokeID;
                rec.targetPokeID = ids[i];
                rec.recoverHP = (ushort)calc.QuotMaxHP(t, 4, true);
                rec.isDisplayTokuseiWindow = true;
                if (BattleText.Has(BattleText.Hospitality))
                    BattleText.Setup(rec.successMessage, BattleText.Hospitality, pokeID, ids[i]);
                else
                    BattleText.Setup(rec.successMessage, BTL_STRID_SET.HP_Recover, ids[i]);
                if (Common.RecoverHP(args, rec))
                    Probe("hospitality");
            }
        }

        // ---- Mind's Eye: Normal / Fighting moves hit Ghost types (Scrappy); its accuracy cannot drop and the target's
        // evasion is ignored (Keen Eye) ----

        static EventHandlerTable[] s_MindsEye;
        public static EventHandlerTable[] ADD_MindsEye(ref EventPriority prio)
        {
            if (s_MindsEye != null)
                return s_MindsEye;
            EventPriority p = prio;
            return s_MindsEye = Concat(T.ADD_Surudoime(ref p),
                new EventHandlerTable(EventID.CHECK_AFFINITY, T.handler_Kimottama),
                new EventHandlerTable(EventID.CHECK_AFFINITY_ONLY_ATTACKER, T.handler_Kimottama));
        }

        // ---- Toxic Chain: the holder's hits may badly poison ----

        const int ToxicChainPercent = 30;

        static EventHandlerTable[] toxicChainRows;

        public static EventHandlerTable[] ADD_ToxicChain(ref EventPriority prio)
        {
            prio = EventPriority.TOKUSEI_dokusyu;
            return toxicChainRows ??= new[]
            {
                new EventHandlerTable(EventID.WAZA_DMG_REACTION, ToxicChain_Poison),
            };
        }

        static void ToxicChain_Poison(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID)) return;
            if (Common.GetEventVar(args, EventVar.Label.MIGAWARI_FLAG) != 0) return;    // a Substitute took the hit
            if (Common.GetEventVar(args, EventVar.Label.RINPUNGUARD_FLG) != 0) return;  // safe from added effects
            if (!calc.IsOccurPer(ToxicChainPercent)) return;

            var poison = new Section_AddSick.Description();
            poison.pokeID = pokeID;
            poison.targetPokeID = (byte)Common.GetEventVar(args, EventVar.Label.POKEID_DEF);
            poison.sickID = WazaSick.WAZASICK_DOKU;
            poison.sickCont = SICKCONT.MakeMoudokuCont(pokeID); // makes it bad poison
            poison.isDisplayTokuseiWindow = true;
            if (Common.AddSick(args, poison)) Probe("toxicchain");
        }

        // ---- Cud Chew: a Berry its holder ate is eaten again at the end of the next turn (Violet: noted as the item is used, counted at
        // two turn ends; the second meal is not noted again). Leaving the field forgets it, as the handler's work does ----

        static EventHandlerTable[] s_CudChew;
        public static EventHandlerTable[] ADD_CudChew(ref EventPriority prio) => s_CudChew ?? (s_CudChew = new[] {
            new EventHandlerTable(EventID.AFTER_ITEMEQUIP, handler_CudChew_Ate),
            new EventHandlerTable(EventID.TURNCHECK_END, handler_CudChew_TurnEnd) });
        static void handler_CudChew_Ate(in EventHandlerArgs args, byte pokeID)
        {
            int item = Common.GetEventVar(args, EventVar.Label.ITEM);
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID || !Pml.Item.ItemData.IsNuts((ushort)item))
                return;
            Common.SetWorkValue(args, 0, 1);
            Common.SetWorkValue(args, 1, item);
        }
        static void handler_CudChew_TurnEnd(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID)
                return;
            int turns = Common.GetWorkValue(args, 0);
            if (turns == 1) Common.SetWorkValue(args, 0, 2);
            if (turns != 2 || Common.GetPokeParam(args, pokeID).IsDead())
                return;
            var d = new Section_FromEvent_UseItem_Force.Description();
            d.userPokeID = pokeID;
            d.targetPokeID = pokeID;
            d.itemID = (ushort)Common.GetWorkValue(args, 1);
            d.isAteKinomi = true;
            Common.TokuseiWindow_In(args, pokeID);
            Common.UseItem_Force(args, d);
            Common.TokuseiWindow_Out(args, pokeID);
            Common.SetWorkValue(args, 0, 0);        // (using it called handler_CudChew_Ate)
            Probe("cudchew");
        }

        // ---- Poison Puppeteer: what Pecharunt poisons with a move is confused as well ----

        static EventHandlerTable[] s_PoisonPuppeteer;
        public static EventHandlerTable[] ADD_PoisonPuppeteer(ref EventPriority prio) => s_PoisonPuppeteer ?? (s_PoisonPuppeteer = new[] {
            new EventHandlerTable(EventID.POKESICK_FIXED, handler_PoisonPuppeteer) });
        static void handler_PoisonPuppeteer(in EventHandlerArgs args, byte pokeID)
        {
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            int target = Common.GetEventVar(args, EventVar.Label.POKEID_DEF);
            if (!IsAtk(args, pokeID) || bpp.GetMonsNo() != MONS_PECHARUNT || bpp.HENSIN_Check()
                || Common.GetEventVar(args, EventVar.Label.SICKID) != (int)WazaSick.WAZASICK_DOKU || target == pokeID)
                return;
            var d = new Section_AddSick.Description();
            d.pokeID = pokeID;
            d.targetPokeID = (byte)target;
            d.sickID = WazaSick.WAZASICK_KONRAN;
            calc.MakeDefaultWazaSickCont(WazaSick.WAZASICK_KONRAN, bpp, out d.sickCont);
            d.isDisplayTokuseiWindow = true;
            if (Common.AddSick(args, d))
                Probe("poisonpuppeteer");
        }

        // ---- Chilling Neigh and Grim Neigh: Attack / Sp. Atk +1 for each battler its move knocked out (as Moxie) ----

        static EventHandlerTable[] s_ChillingNeigh, s_GrimNeigh, s_AsOneIce, s_AsOneShadow;
        public static EventHandlerTable[] ADD_ChillingNeigh(ref EventPriority prio) => s_ChillingNeigh ?? (s_ChillingNeigh = new[] {
            new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_REAL, (in EventHandlerArgs args, byte id) => Neigh(args, id, WazaRankEffect.ATTACK, 0)) });
        public static EventHandlerTable[] ADD_GrimNeigh(ref EventPriority prio) => s_GrimNeigh ?? (s_GrimNeigh = new[] {
            new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_REAL, (in EventHandlerArgs args, byte id) => Neigh(args, id, WazaRankEffect.SP_ATTACK, 0)) });
        static void Neigh(in EventHandlerArgs args, byte pokeID, WazaRankEffect stat, int partOf)
        {
            if (Common.CheckShowDown(args))
                return;
            int count = (int)Common.GetKillCount(args, pokeID);
            if (count == 0)
                return;
            var kind = stat == WazaRankEffect.ATTACK ? BTL_POKEPARAM.ValueID.BPP_ATTACK_RANK : BTL_POKEPARAM.ValueID.BPP_SP_ATTACK_RANK;
            bool own = partOf != 0 && Common.GetPokeParam(args, pokeID).IsRankEffectValid(kind, count);
            if (own) PanelIn(args, pokeID, partOf);
            RankSelf(args, pokeID, stat, (sbyte)count, partOf == 0);
            if (own) Common.TokuseiWindow_Out(args, pokeID);
            Probe("neigh");
        }

        // ---- As One (Calyrex riding): Unnerve and Chilling Neigh or Grim Neigh in one. Violet lets the ability stand for its two parts:
        // it says "... has two Abilities!" in its own panel, and each part then acts under the part's name ----

        public static EventHandlerTable[] ADD_AsOneIce(ref EventPriority prio) => s_AsOneIce ?? (s_AsOneIce = AsOne(WazaRankEffect.ATTACK, CHILLING_NEIGH));
        public static EventHandlerTable[] ADD_AsOneShadow(ref EventPriority prio) => s_AsOneShadow ?? (s_AsOneShadow = AsOne(WazaRankEffect.SP_ATTACK, GRIM_NEIGH));
        static EventHandlerTable[] AsOne(WazaRankEffect stat, int neigh) => new[] {
            new EventHandlerTable(EventID.MEMBER_IN_PREV2, handler_AsOne_In),
            new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, handler_AsOne_In),
            new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_REAL, (in EventHandlerArgs args, byte id) => Neigh(args, id, stat, neigh)) };
        static void handler_AsOne_In(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID || Common.GetWorkValue(args, 0) != 0)
                return;
            Common.SetWorkValue(args, 0, 1);
            Common.TokuseiWindow_In(args, pokeID);
            BattleText.Say(args, pokeID, BattleText.AsOne);
            Common.TokuseiWindow_Out(args, pokeID);
            AsOne_Unnerve(args, pokeID);
            Probe("asone");
        }
        // The second half: Unnerve, with its own name in the panel.
        static void AsOne_Unnerve(in EventHandlerArgs args, byte pokeID)
        {
            // The block on Berries comes first, so that nobody can eat one while the panel is shown.
            Common.AttachSkipCheckHandler(args, new EventFactor.SkipCheckHandler(T.handler_Kinchoukan_SkipCheck));

            PanelIn(args, pokeID, (int)TokuseiNo.KINTYOUKAN);
            var line = new Section_FromEvent_Message.Description();
            line.pokeID = pokeID;
            line.message.Setup(BtlStrType.BTL_STRTYPE_STD, BTL_STRID_STD.Kinchoukan);
            line.message.AddArg((int)Common.PokeIDtoOpponentSide(args, pokeID));
            Common.Message(args, line);
            Common.TokuseiWindow_Out(args, pokeID);
        }

        /// <summary>As One's holder has gone or fainted: the other side eats the Berries it was too nervous for (BDSP does this for Unnerve).</summary>
        public static void AsOneGone(Section section, BTL_POKEPARAM poke)
        {
            if (poke.GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI_EFFECTIVE) is not (AS_ONE_ICE or AS_ONE_SHADOW)
                || SectionUtil.CheckShowdown(section.m_pMainModule, section.m_pBattleEnv) && SectionUtil.CheckSkipBattleAfterShowdown(section.m_pMainModule))
                return;
            section.m_pSectionContainer.GetSection_KintyoukanMoved().Execute(new Section_KintyoukanMoved.Result(),
                new Section_KintyoukanMoved.Description { movedPoke = poke });
        }

        // The ability panel with another name than the holder's ability: the command carries a battler's number (0 to 31) in a byte, the
        // three bits above it say which of these it is (0: the holder's own). BTL_CLIENT.scProc_TOKWIN_In reads it (m215).
        static readonly int[] s_panels = { 0, (int)TokuseiNo.KINTYOUKAN, CHILLING_NEIGH, GRIM_NEIGH };
        static void PanelIn(in EventHandlerArgs args, byte pokeID, int ability)
        {
            var put = args.pSectionContainer.m_section_FromEvent_SetContFlag.m_pServerCmdPutter;
            put.m_pQueue.Put_Common(ServerCommand.TOKWIN_IN, new[] { pokeID | System.Array.IndexOf(s_panels, ability) << 5 });
        }
        public static bool PanelOther(BTL_CLIENT client, ref int seq, int[] args, out bool done)
        {
            done = false;
            int other = args[0] >> 5 & 7;
            if (other == 0 || other >= s_panels.Length) return false;
            byte pokeID = (byte)(args[0] & 31);
            BtlPokePos pos = client.m_mainModule.PokeIDtoPokePos(client.getPokeCon(), pokeID);
            if (seq == 0)
            {
                if (client.IsChapterSkipMode()) { done = true; return true; }
                global::Dpr.Battle.View.BattleViewCore.Instance.ViewSystem.CMD_TokWin_DispStartEx(pos, (TokuseiNo)s_panels[other]);
                seq++;
            }
            else done = client.m_viewCore.CMD_TokWin_DispWait(pos);
            return true;
        }

        // ---- Supersweet Syrup: lowers the opponents' evasion, once per battle ----

        static EventHandlerTable[] supersweetSyrupRows;

        public static EventHandlerTable[] ADD_SupersweetSyrup(ref EventPriority prio)
        {
            return supersweetSyrupRows ??= new[]
            {
                new EventHandlerTable(EventID.MEMBER_IN, SupersweetSyrup_Spread),
                new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, SupersweetSyrup_Spread),
            };
        }

        static void SupersweetSyrup_Spread(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID) return;
            if (Of(args, pokeID).syrupDone) return;

            var opponents = new byte[8];
            var place = Common.GetExistFrontPokePos(args, pokeID);
            int count = Common.ExpandExistPokeID(args, new ExPokePos(ExPokePos.ExPosType.AREA_ENEMY, place), opponents);
            if (count == 0) return; // nobody to smell it: keep it for a later entry

            Of(args, pokeID).syrupDone = true;
            Probe("supersweetsyrup");

            Common.TokuseiWindow_In(args, pokeID);
            BattleText.Say(args, pokeID, BattleText.SupersweetSyrup);

            var drop = new Section_FromEvent_RankEffect.Description();
            drop.pokeID = pokeID;
            drop.targetPokeCount = (byte)count;
            for (int i = 0; i < count; i++) drop.targetPokeID[i] = opponents[i];
            drop.rankType = WazaRankEffect.AVOID;
            drop.rankVolume = -1;
            drop.isMigawariThrew = false; // a Substitute keeps its owner safe
            drop.isSpFailMessageDisplay = true;
            Common.RankEffect(args, drop);

            Common.TokuseiWindow_Out(args, pokeID);
        }

        // ---- Opportunist: an opposing Pokemon's stat rises are copied (a copy is not copied again). Violet collects them as they
        // land and gives them to the holder when the action is over, when everybody has come in, or at the end of the turn ----

        static bool s_inOpportunist;
        static EventHandlerTable[] s_Opportunist;
        public static EventHandlerTable[] ADD_Opportunist(ref EventPriority prio) => s_Opportunist ?? (s_Opportunist = new[] {
            new EventHandlerTable(EventID.RANKEFF_FIXED, handler_Opportunist),
            new EventHandlerTable(EventID.ACTPROC_END, handler_Opportunist_Apply),
            new EventHandlerTable(EventID.MEMBER_IN_COMP, handler_Opportunist_Apply),
            new EventHandlerTable(EventID.TURNCHECK_DONE, handler_Opportunist_Apply) });
        static void handler_Opportunist(in EventHandlerArgs args, byte pokeID)
        {
            byte who = (byte)Common.GetEventVar(args, EventVar.Label.POKEID);
            int volume = Common.GetEventVar(args, EventVar.Label.VOLUME), stat = Common.GetEventVar(args, EventVar.Label.STATUS_TYPE);
            if (s_inOpportunist || volume <= 0 || stat < (int)WazaRankEffect.ATTACK || stat > (int)WazaRankEffect.AVOID
                || Common.IsFriendPokeID(args, pokeID, who))
                return;
            int rises = Common.GetWorkValue(args, 0), shift = (stat - 1) * 4;       // four bits a stat: 12 stages at most
            int sum = System.Math.Min(12, (rises >> shift & 15) + volume);
            Common.SetWorkValue(args, 0, rises & ~(15 << shift) | sum << shift);
        }
        static void handler_Opportunist_Apply(in EventHandlerArgs args, byte pokeID)
        {
            int rises = Common.GetWorkValue(args, 0);
            if (rises == 0)
                return;
            Common.SetWorkValue(args, 0, 0);
            if (Common.CheckShowDown(args) || Common.GetPokeParam(args, pokeID).IsDead())
                return;
            s_inOpportunist = true;
            try
            {
                for (int stat = 1; stat <= (int)WazaRankEffect.AVOID; stat++)
                    if ((rises >> (stat - 1) * 4 & 15) is var volume and not 0)
                        RankSelf(args, pokeID, (WazaRankEffect)stat, (sbyte)volume);
                Probe("opportunist");
            }
            finally { s_inOpportunist = false; }
        }

        // ---- Costar: copies the ally's stat changes on entry ----

        static EventHandlerTable[] costarRows;

        public static EventHandlerTable[] ADD_Costar(ref EventPriority prio)
        {
            return costarRows ??= AfterEntry(Costar_CopyAlly);
        }

        static void Costar_CopyAlly(in EventHandlerArgs args, byte pokeID)
        {
            if (!Costar_FindAlly(args, pokeID, out byte allyID)) return;
            var ally = Common.GetPokeParam(args, allyID);

            Common.TokuseiWindow_In(args, pokeID);

            var ranks = new Section_FromEvent_RankSet.Description();
            ranks.pokeID = pokeID;
            ranks.attack = Costar_Stage(ally, BTL_POKEPARAM.ValueID.BPP_ATTACK_RANK);
            ranks.defence = Costar_Stage(ally, BTL_POKEPARAM.ValueID.BPP_DEFENCE_RANK);
            ranks.sp_attack = Costar_Stage(ally, BTL_POKEPARAM.ValueID.BPP_SP_ATTACK_RANK);
            ranks.sp_defence = Costar_Stage(ally, BTL_POKEPARAM.ValueID.BPP_SP_DEFENCE_RANK);
            ranks.agility = Costar_Stage(ally, BTL_POKEPARAM.ValueID.BPP_AGILITY_RANK);
            ranks.hit_ratio = Costar_Stage(ally, BTL_POKEPARAM.ValueID.BPP_HIT_RATIO);
            ranks.avoid_ratio = Costar_Stage(ally, BTL_POKEPARAM.ValueID.BPP_AVOID_RATIO);
            ranks.critical_rank = ally.GetCriticalRankPure(); // Focus Energy is copied on its own below
            Common.RankSet(args, ranks);
            Costar_MatchFocusEnergy(args, pokeID, ally);

            BattleText.Say(args, pokeID, BTL_STRID_SET.JikoAnji, allyID);
            Common.TokuseiWindow_Out(args, pokeID);
            Probe("costar");
        }

        // The number type of the stage fields in the description.
        static byte Costar_Stage(BTL_POKEPARAM ally, BTL_POKEPARAM.ValueID stage)
        {
            return (byte)ally.GetValue(stage);
        }

        // Somebody else on the holder's side of the field.
        static bool Costar_FindAlly(in EventHandlerArgs args, byte pokeID, out byte allyID)
        {
            var side = new byte[8];
            var place = Common.GetExistFrontPokePos(args, pokeID);
            int count = Common.ExpandExistPokeID(args, new ExPokePos(ExPokePos.ExPosType.AREA_FRIENDS, place), side);
            for (int i = 0; i < count; i++)
            {
                if (side[i] == pokeID) continue;
                allyID = side[i];
                return true;
            }
            allyID = pokeID;
            return false;
        }

        // Afterwards the holder has Focus Energy exactly when the ally has it.
        static void Costar_MatchFocusEnergy(in EventHandlerArgs args, byte pokeID, BTL_POKEPARAM ally)
        {
            bool wanted = ally.CONTFLAG_Get(ContFlag.CONTFLG_KIAIDAME);
            if (Common.GetPokeParam(args, pokeID).CONTFLAG_Get(ContFlag.CONTFLG_KIAIDAME) == wanted) return;

            if (wanted)
            {
                var set = new Section_FromEvent_SetContFlag.Description();
                set.pokeID = pokeID;
                set.flag = ContFlag.CONTFLG_KIAIDAME;
                Common.SetContFlag(args, set);
            }
            else
            {
                var reset = new Section_FromEvent_ResetContFlag.Description();
                reset.pokeID = pokeID;
                reset.flag = ContFlag.CONTFLG_KIAIDAME;
                Common.ResetContFlag(args, reset);
            }
        }

        // Violet guards the recipient, species, exact active form
        // and a per-handler work flag. BDSP discards that factor on switch-out
        // and adds a fresh one on re-entry, so the next entry can boost again.
        static EventHandlerTable[] s_EmbodyAspect;
        static EventHandlerTable[] ADD_EmbodyAspect(ref EventPriority prio) => s_EmbodyAspect ??= new[] {
            new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, handler_EmbodyAspect),
            new EventHandlerTable(EventID.MEMBER_IN, handler_EmbodyAspect) };
        static void handler_EmbodyAspect(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args,EventVar.Label.POKEID)!=pokeID || Common.GetWorkValue(args,0)!=0) return;
            var bpp=Common.GetPokeParam(args,pokeID);
            if (bpp.GetMonsNo()!=1017 || bpp.HENSIN_Check() || !TeraCommands.IsTerastallized(bpp)) return;
            int rank=TeraBattle.AspectRank(bpp.GetFormNo(),bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI));
            if (rank==0) return;
            Common.SetWorkValue(args,0,1);
            int line=BattleText.MaskTeal+bpp.GetFormNo()%4;        // (forms 0-3, Terastal 4-7: Teal, Wellspring, Hearthflame, Cornerstone)
            if (BattleText.Has(line))
            {
                // one line for the mask and the stat, in place of "...'s Speed rose!"
                var d=new Section_FromEvent_RankEffect.Description { pokeID=pokeID,targetPokeCount=1,rankType=(WazaRankEffect)rank,rankVolume=1,
                    isDisplayTokuseiWindow=true,isSpFailMessageDisplay=true,isStandardMessageDisable=true };
                d.targetPokeID[0]=pokeID;
                BattleText.Setup(d.message,line,pokeID);
                Common.RankEffect(args,d);
            }
            else RankSelf(args,pokeID,(WazaRankEffect)rank,1);
            Probe("embody_aspect_"+bpp.GetFormNo());
        }

        // ---- Terapagos, checked against Violet's handlers
        // and its ability table (avalon/data/tokusei_array.bin): none of the three can be copied by Role Play, Receiver,
        // Entrainment's user or Trace, nor swapped; only Tera Shift can't be replaced (Worry Seed etc.); Tera Shell yields to
        // Mold Breaker (m188's tables). ----

        /// <summary>The new form's ability after an Ogerpon or Terapagos form change: the battle keeps the old one through BDSP's form
        /// change, the source PokemonParam has the new form's row (Violet: form 1 Tera Shell, form 2 Teraform Zero). Silent, as
        /// Mega's (MegaBattle.SwapAbility); a layer imported before these rows keeps its old ability.</summary>
        internal static void TakeFormAbility(Section section, BTL_POKEPARAM bpp)
        {
            int old = bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI);
            var src = bpp.GetSrcData();
            int next = src != null ? (int)src.GetTokuseiNo() : old;
            if (next == 0 || next == old)
                return;
            byte id = bpp.GetID();
            var ev = section.m_pEventLauncher;
            var put = section.m_pServerCmdPutter;
            ev.Event_ChangeTokuseiBefore(id, (TokuseiNo)old, (ushort)next);
            put.RemoveTokuseiHandler(id);
            put.ChangeTokusei(id, (TokuseiNo)next);
            put.AddTokuseiHandler(id);
            ev.Event_ChangeTokuseiAfter(id);
            var after = new Section_AfterTokuseiChanged_Item.Description();
            after.poke = bpp;
            after.prevTokusei = (TokuseiNo)old;
            after.nextTokusei = (TokuseiNo)next;
            section.m_pSectionContainer.GetSection_AfterTokuseiChanged_Item().Execute(new Section_AfterTokuseiChanged_Item.Result(), in after);
        }

        // Tera Shift: the Normal Form becomes the Terastal Form ("{0} transformed!" in the ability window), then takes that
        // form's ability. Violet runs it on MEMBER_IN_PREV1, the forced pass Neutralizing Gas starts on (so neither
        // Neutralizing Gas nor Gastro Acid stops it), without checking who entered, and again on CHANGE_TOKUSEI_AFTER for
        // itself. The form stays through switching; fainting and the battle's end restore it.
        static EventHandlerTable[] s_TeraShift;
        public static EventHandlerTable[] ADD_TeraShift(ref EventPriority prio)
        {
            prio = EventPriority.TOKUSEI_dokusyu;
            return s_TeraShift ?? (s_TeraShift = new[] {
                new EventHandlerTable(EventID.MEMBER_IN_PREV1, handler_TeraShift),
                new EventHandlerTable(EventID.CHANGE_TOKUSEI_AFTER, handler_TeraShift_Changed) });
        }
        static void handler_TeraShift_Changed(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) == pokeID)
                handler_TeraShift(args, pokeID);
        }
        static void handler_TeraShift(in EventHandlerArgs args, byte pokeID)
        {
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            if (bpp.GetMonsNo() != MONS_TERAPAGOS || bpp.GetFormNo() != 0 || bpp.HENSIN_Check())
                return;
            var d = new Section_FromEvent_FormChange.Description();
            d.pokeID = pokeID;
            d.formNo = 1;
            d.isDontResetFormByOut = true;
            d.isDisplayTokuseiWindow = true;
            d.successMessage.Setup(BtlStrType.BTL_STRTYPE_SET, BTL_STRID_SET.ChangeForm);
            d.successMessage.AddArg(pokeID);
            if (!Common.FormChange(args, d) || bpp.GetFormNo() != 1)
                return;
            TakeFormAbility(args.pSectionContainer.GetSection_FromEvent_FormChange(), bpp);
            Probe("terashift");
        }

        // Tera Shell: in the Terastal Form at full HP a damaging move (not Struggle) that would hit it neutrally or super
        // effectively is not very effective, and only then the line shows (Violet: affinity > 1/2 -> 1/2, the line from
        // the move's damage start; resisted moves are left alone and say nothing). The rewrite happens in
        // REWRITE_AFFINITY (no move there); ShellMove (the affinity section's exit, m196) undoes it for status
        // moves and Struggle and queues the line; ShellAnnounce (the move's own affinity pass, m196) shows it once per move,
        // so the battle simulator's checks never print it. BDSP takes a move's affinity once per target, so every hit of a
        // multi-hit move stays resisted.
        static EventHandlerTable[] s_TeraShell;
        public static EventHandlerTable[] ADD_TeraShell(ref EventPriority prio) => s_TeraShell ?? (s_TeraShell = new[] {
            new EventHandlerTable(EventID.REWRITE_AFFINITY, handler_TeraShell) });
        static (byte atk, byte def, int original)? s_shell;
        static readonly List<(byte atk, byte def)> s_shellLines = new List<(byte atk, byte def)>();
        static void handler_TeraShell(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_DEF) != pokeID)
                return;
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            int affinity = Common.GetEventVar(args, EventVar.Label.TYPEAFF);
            const int resisted = (int)Pml.Battle.TypeAffinity.AffinityID.TYPEAFF_1_2;
            if (bpp.GetMonsNo() != MONS_TERAPAGOS || bpp.GetFormNo() != 1 || !bpp.IsHPFull() || affinity <= resisted)
                return;
            // Violet sets its flag even when another handler already rewrote the value.
            Common.RewriteEventVar(args, EventVar.Label.TYPEAFF, resisted);
            s_shell = ((byte)Common.GetEventVar(args, EventVar.Label.POKEID_ATK), pokeID, affinity);
        }
        public static Pml.Battle.TypeAffinity.AffinityID ShellMove(BTL_POKEPARAM attacker, BTL_POKEPARAM defender, WazaParam move,
            Pml.Battle.TypeAffinity.AffinityID affinity)
        {
            var shell = s_shell;
            s_shell = null;
            if (shell == null || attacker == null || defender == null || shell.Value.atk != attacker.GetID() || shell.Value.def != defender.GetID())
                return affinity;
            if (move == null || move.damageType == WazaDamageType.NONE || move.wazaID == WazaNo.WARUAGAKI)
                return (Pml.Battle.TypeAffinity.AffinityID)shell.Value.original;
            s_shellLines.Add((shell.Value.atk, shell.Value.def));
            return affinity;
        }
        public static void ShellAnnounceStart() => s_shellLines.Clear();
        public static void ShellAnnounce(Section section, BTL_POKEPARAM attacker)
        {
            foreach (var (atk, def) in s_shellLines)
            {
                if (attacker == null || atk != attacker.GetID())
                    continue;
                var put = section.m_pServerCmdPutter;
                put.TokWin_In(def);
                var line = new StrParam();
                line.Setup(BtlStrType.BTL_STRTYPE_SET, (ushort)NatDex.BattleText.TeraShell);
                line.AddArg(def);
                line.AddArg(TERA_SHELL);
                put.Message(line);
                put.TokWin_Out(def);
                Probe("terashell");
            }
            s_shellLines.Clear();
        }

        // Teraform Zero: when Terapagos becomes its Stellar Form (TeraCommands.Start, after the cut; Violet fires its event
        // right after the form and ability change) it ends the weather and then the terrain inside its ability window.
        // Nothing to end: no window. Violet's event is an ordinary one, so Gastro Acid and Neutralizing Gas stop it, and
        // Transform does too. Each effect shows its usual end line: Teraform Zero has no line of its own. The one message
        // Violet passes (record 0x237 = btl_std WazaFail, the plain move-failed line) goes with the weather end only when no
        // terrain is up, as its failure text; ending the weather here cannot fail, so it has no case.
        internal static void TeraformZero(Section section, BTL_POKEPARAM bpp)
        {
            if (bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI) != TERAFORM_ZERO || bpp.CheckSick(WazaSick.WAZASICK_IEKI)
                || bpp.IsTokuseiDisabledByKagakuHenkaGas() || bpp.HENSIN_Check())
                return;
            var field = section.m_pBattleEnv.GetFieldStatus();
            bool weather = field.GetWeather() != BtlWeather.BTL_WEATHER_NONE, terrain = field.GetGround() != 0;
            if (!weather && !terrain)
                return;
            var put = section.m_pServerCmdPutter;
            put.TokWin_In(bpp);
            if (weather)
            {
                var w = new Section_FromEvent_ChangeWeather.Description();
                w.userPokeID = bpp.GetID();
                w.weather = BtlWeather.BTL_WEATHER_NONE;
                section.m_pSectionContainer.GetSection_FromEvent_ChangeWeather().Execute(new Section_FromEvent_ChangeWeather.Result(), in w);
            }
            if (terrain)
            {
                var g = new Section_FromEvent_FieldEffect_Remove.Description();
                g.effect = EffectType.EFF_GROUND;
                section.m_pSectionContainer.GetSection_FromEvent_FieldEffect_Remove().Execute(new Section_FromEvent_FieldEffect_Remove.Result(), in g);
            }
            put.TokWin_Out(bpp);
            Probe("teraformzero");
        }
    }
}
#endif
