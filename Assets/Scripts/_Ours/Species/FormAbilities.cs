#if !SWITCH
// The abilities that change their Pokemon's form in battle, and the form changes that come with a move or a held item. Written
// for Lustre after reading what the newest game with each one does: Violet's handlers for Zen Mode, Shields Down,
// Schooling, Disguise, Power Construct, Gulp Missile, Ice Face, Hunger Switch and Relic Song, Shield's for Stance Change (Violet has
// the ability's row and no handler) and for the crowned forms and Xerneas. BDSP keeps the engine side of all of them (the
// events, the lines, the lists of what cannot be copied, swapped, suppressed or kept by a transformed Pokemon) and lost the handlers.
//
// Every change goes through Section_FromEvent_FormChange, as Forecast's does: a transformed or fainted Pokemon keeps its form, both
// machines of a link battle work it out alike, and the battle's end gives the party its own form back.
//
// Departures: BDSP has no animation of its own for any of them, so all show its general form change; Gulp Missile's catch in Surf
// shows when the move is over (Violet shows it inside the move); the trainer AI sees the damage a hit would do behind Disguise and
// Ice Face (Shield's own simulation gives 0, and such an opponent would never be attacked).
using System.Runtime.CompilerServices;
using Dpr.Battle.Logic;
using Pml;
using Pml.PokePara;
using Pml.WazaData;
using EventHandlerTable = Dpr.Battle.Logic.EventFactor.EventHandlerTable;
using EventHandlerArgs = Dpr.Battle.Logic.EventFactor.EventHandlerArgs;
using T = Dpr.Battle.Logic.Handler.Tokusei;

namespace NatDex
{
    public static class FormAbilities
    {
        internal const int ZEN_MODE = 161, STANCE_CHANGE = 176, SHIELDS_DOWN = 197, SCHOOLING = 208, DISGUISE = 209, POWER_CONSTRUCT = 211,
            GULP_MISSILE = 241, ICE_FACE = 248, HUNGER_SWITCH = 258;
        const int DARMANITAN = 555, AEGISLASH = 681, MINIOR = 774, WISHIWASHI = 746, MIMIKYU = 778, ZYGARDE = 718, CRAMORANT = 845,
            EISCUE = 875, MORPEKO = 877, MELOETTA = 648, XERNEAS = 716, ZACIAN = 888, ZAMAZENTA = 889, GENESECT = 649, SILVALLY = 773;
        const int SURF = 57, DIVE = 291, IRON_HEAD = 442, KINGS_SHIELD = 588, BEHEMOTH_BLADE = 781, BEHEMOTH_BASH = 782;
        const int RUSTED_SWORD = 1103, RUSTED_SHIELD = 1104;
        const int TRUE = 1;

        static void Probe(string name) => PcPlatform.PcTest.Probe(name);

        // ---- shared ----

        /// <summary>The Pokemon when it is that species, itself (not transformed) and standing; null otherwise.</summary>
        static BTL_POKEPARAM Is(in EventHandlerArgs args, byte pokeID, int species)
        {
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            return bpp != null && bpp.GetMonsNo() == species && !bpp.HENSIN_Check() ? bpp : null;
        }
        static int Hp(BTL_POKEPARAM bpp) => bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_HP);
        static bool HalfOrLess(BTL_POKEPARAM bpp) => Hp(bpp) <= (int)calc.QuotMaxHP(bpp, 2, true);

        static Section_FromEvent_FormChange.Description To(byte pokeID, int form, bool window, bool keep = false) =>
            new Section_FromEvent_FormChange.Description { pokeID = pokeID, formNo = (byte)form, isDisplayTokuseiWindow = window, isDontResetFormByOut = keep };
        static Section_FromEvent_FormChange.Description Set(this Section_FromEvent_FormChange.Description d, int line)
        {
            d.successMessage.Setup(BtlStrType.BTL_STRTYPE_SET, (ushort)line);
            d.successMessage.AddArg(d.pokeID);
            return d;
        }
        static Section_FromEvent_FormChange.Description Std(this Section_FromEvent_FormChange.Description d, int line)
        {
            d.successMessage.Setup(BtlStrType.BTL_STRTYPE_STD, (ushort)line);
            return d;
        }
        static void Change(in EventHandlerArgs args, Section_FromEvent_FormChange.Description d, string name)
        {
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, d.pokeID);
            if (Common.FormChange(args, d) && bpp.GetFormNo() == d.formNo)
                Probe("form_" + name + "_" + d.formNo);
        }
        static void Say(in EventHandlerArgs args, byte pokeID, int stdLine)
        {
            var d = new Section_FromEvent_Message.Description { pokeID = pokeID };
            d.message.Setup(BtlStrType.BTL_STRTYPE_STD, (ushort)stdLine);
            Common.Message(args, d);
        }

        // the battle that is played, not the AI's look ahead (it has an environment of its own)
        static bool Played(in EventHandlerArgs args) => ReferenceEquals(args.pBattleEnv, args.pMainModule.m_battleEnvForServer);

        static void SelfDisabled(in EventHandlerArgs args, byte pokeID, EventFactor.EventHandler act)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) == pokeID) act(args, pokeID);
        }

        // ---- Zen Mode: at the turn's end at half the HP or less; back above it, or when the ability goes ----

        static EventHandlerTable[] s_zen;
        public static EventHandlerTable[] ADD_ZenMode(ref EventPriority prio) => s_zen ?? (s_zen = new[] {
            new EventHandlerTable(EventID.TURNCHECK_DONE, Zen),
            new EventHandlerTable(EventID.TOKUSEI_DISABLE, ZenOff),
            new EventHandlerTable(EventID.CHANGE_TOKUSEI_BEFORE, ZenOff) });
        static void Zen(in EventHandlerArgs args, byte pokeID)
        {
            BTL_POKEPARAM bpp = Is(args, pokeID, DARMANITAN);
            if (bpp == null) return;
            bool on = HalfOrLess(bpp);
            int form = bpp.GetFormNo() & ~1 | (on ? 1 : 0);        // (Unova 0 / 1, Galar 2 / 3)
            if (form != bpp.GetFormNo())
                Change(args, To(pokeID, form, true).Std(on ? BTL_STRID_STD.DarumaOn : BTL_STRID_STD.DarumaOff), "zen");
        }
        static void ZenOff(in EventHandlerArgs args, byte pokeID)
        {
            BTL_POKEPARAM bpp = Common.GetEventVar(args, EventVar.Label.POKEID) == pokeID ? Is(args, pokeID, DARMANITAN) : null;
            if (bpp != null && (bpp.GetFormNo() & 1) != 0)
                Change(args, To(pokeID, bpp.GetFormNo() & ~1, false).Std(BTL_STRID_STD.DarumaOff), "zen");
        }

        // ---- Stance Change (as in Shield): before the move is announced, Blade for an attack, Shield for King's Shield ----

        static EventHandlerTable[] s_stance;
        public static EventHandlerTable[] ADD_StanceChange(ref EventPriority prio) => s_stance ?? (s_stance = new[] {
            new EventHandlerTable(EventID.WAZA_CALL_DECIDE, Stance) });
        static void Stance(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_ATK) != pokeID) return;
            BTL_POKEPARAM bpp = Is(args, pokeID, AEGISLASH);
            if (bpp == null) return;
            int move = Common.GetEventVar(args, EventVar.Label.WAZAID);
            int form = move == KINGS_SHIELD ? 0 : WAZADATA.IsDamage((WazaNo)move) ? 1 : bpp.GetFormNo();
            if (form != bpp.GetFormNo())
                Change(args, To(pokeID, form, true).Std(form == 0 ? BTL_STRID_STD.BattleSwitch_Shield : BTL_STRID_STD.BattleSwitch_Sord), "stance");
        }

        // ---- Shields Down: the shell (forms 0-6) above half the HP, that colour's core (7-13) at half or less; on entry and at the
        // turn's end. The shell takes no status condition and no drowsiness, its own Rest included; neither form dozes off when it does
        // not obey (CHECK_INEMURI: Violet asks no more than whose it is) ----

        static EventHandlerTable[] s_shields;
        public static EventHandlerTable[] ADD_ShieldsDown(ref EventPriority prio) => s_shields ?? (s_shields = new[] {
            new EventHandlerTable(EventID.MEMBER_IN_EVO, ShieldsIn),
            new EventHandlerTable(EventID.TURNCHECK_DONE, Shields),
            new EventHandlerTable(EventID.ADDSICK_CHECKFAIL, ShieldsSick),
            new EventHandlerTable(EventID.ADDSICK_FAILED, T.handler_AddSickFailCommon),
            new EventHandlerTable(EventID.CHECK_INEMURI, T.handler_Fumin_InemuriCheck) });
        static void ShieldsIn(in EventHandlerArgs args, byte pokeID) => SelfDisabled(args, pokeID, Shields);
        static void Shields(in EventHandlerArgs args, byte pokeID)
        {
            BTL_POKEPARAM bpp = Is(args, pokeID, MINIOR);
            if (bpp == null) return;
            bool core = HalfOrLess(bpp);
            int form = bpp.GetFormNo() % 7 + (core ? 7 : 0);
            if (form != bpp.GetFormNo())
                Change(args, To(pokeID, form, true).Std(core ? BTL_STRID_STD.LimitShieldOff : BTL_STRID_STD.LimitShieldOn), "shields");
        }
        static void ShieldsSick(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_DEF) != pokeID) return;
            BTL_POKEPARAM bpp = Is(args, pokeID, MINIOR);
            if (bpp == null || bpp.GetFormNo() >= 7) return;
            var sick = (WazaSick)Common.GetEventVar(args, EventVar.Label.SICKID);
            if (!calc.IsBasicSickID(sick) && sick != WazaSick.WAZASICK_AKUBI) return;
            if (!Common.RewriteEventVar(args, EventVar.Label.FAIL_FLAG, TRUE)) return;
            Common.SetWorkValue(args, 0, 1);
            Probe("form_shields_guard");
        }

        // ---- Schooling: from level 20 on a school above a quarter of the HP; on entry and at the turn's end ----

        static EventHandlerTable[] s_school;
        public static EventHandlerTable[] ADD_Schooling(ref EventPriority prio) => s_school ?? (s_school = new[] {
            new EventHandlerTable(EventID.MEMBER_IN_EVO, SchoolIn),
            new EventHandlerTable(EventID.TURNCHECK_DONE, School),
            new EventHandlerTable(EventID.TOKUSEI_DISABLE, SchoolOff),
            new EventHandlerTable(EventID.CHANGE_TOKUSEI_BEFORE, SchoolOff) });
        static void SchoolIn(in EventHandlerArgs args, byte pokeID) => SelfDisabled(args, pokeID, School);
        static void School(in EventHandlerArgs args, byte pokeID)
        {
            BTL_POKEPARAM bpp = Is(args, pokeID, WISHIWASHI);
            if (bpp == null) return;
            int form = bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_LEVEL) >= 20 && Hp(bpp) > (int)calc.QuotMaxHP_Zero(bpp, 4, true) ? 1 : 0;
            if (form != bpp.GetFormNo())
                Change(args, To(pokeID, form, true).Set(form == 1 ? BTL_STRID_SET.Gyogun_On : BTL_STRID_SET.Gyogun_Off), "school");
        }
        static void SchoolOff(in EventHandlerArgs args, byte pokeID)
        {
            BTL_POKEPARAM bpp = Common.GetEventVar(args, EventVar.Label.POKEID) == pokeID ? Is(args, pokeID, WISHIWASHI) : null;
            if (bpp != null && bpp.GetFormNo() == 1)
                Change(args, To(pokeID, 0, false).Set(BTL_STRID_SET.Gyogun_Off), "school");
        }

        // ---- Power Construct: the 10% (2) and 50% (3) Zygarde with this ability turn Complete (4) at half the HP or less, for the
        // rest of the battle; the maximum HP grows and the HP with it (BTL_POKEPARAM.correctMaxHP) ----

        static EventHandlerTable[] s_construct;
        public static EventHandlerTable[] ADD_PowerConstruct(ref EventPriority prio) => s_construct ?? (s_construct = new[] {
            new EventHandlerTable(EventID.TURNCHECK_DONE, Construct) });
        static void Construct(in EventHandlerArgs args, byte pokeID)
        {
            BTL_POKEPARAM bpp = Is(args, pokeID, ZYGARDE);
            if (bpp == null || bpp.IsDead() || bpp.GetFormNo() == 4 || !HalfOrLess(bpp)) return;
            Say(args, pokeID, BTL_STRID_STD.SwarmChange);
            Change(args, To(pokeID, 4, true, keep: true).Set(BTL_STRID_SET.SwarmChange), "construct");
        }

        // ---- Disguise and Ice Face: the hit does no damage, its other effects stay, and the form breaks after it. A substitute
        // takes the hit instead; Mold Breaker passes them (tables.IsMatchKatayaburiTarget). Hits by confusion count as well. ----

        static EventHandlerTable[] s_disguise;
        public static EventHandlerTable[] ADD_Disguise(ref EventPriority prio) => s_disguise ?? (s_disguise = new[] {
            new EventHandlerTable(EventID.ICHIGEKI_GUARD, DisguiseIchigeki),
            new EventHandlerTable(EventID.WAZA_DMG_PROC2, DisguiseDamage),
            new EventHandlerTable(EventID.WAZA_DMG_REACTION_L3, DisguiseBreak),
            new EventHandlerTable(EventID.FIX_CONF_DAMAGE, DisguiseConfusion),
            new EventHandlerTable(EventID.CONF_DAMAGE_REACTION, DisguiseBreakConfusion),
            new EventHandlerTable(EventID.WAZASEQ_END, Forget) });

        static void Forget(in EventHandlerArgs args, byte pokeID) => Common.SetWorkValue(args, 0, 0);

        static bool Whole(in EventHandlerArgs args, byte pokeID, int species) => Is(args, pokeID, species) is { } bpp && bpp.GetFormNo() == 0;

        /// <summary>No damage from this hit, and a note for the reaction after it.</summary>
        static void Take(in EventHandlerArgs args, byte pokeID, int species, EventVar.Label owner, EventVar.Label result)
        {
            if (Common.GetEventVar(args, owner) != pokeID || !Played(args) || !Whole(args, pokeID, species)) return;
            Common.RewriteEventVar(args, result, TRUE);
            Common.SetWorkValue(args, 0, 1);
        }
        static bool Substitute(in EventHandlerArgs args) => Common.GetEventVar(args, EventVar.Label.MIGAWARI_FLAG) != 0;
        static bool Physical(in EventHandlerArgs args) => Common.GetEventVar(args, EventVar.Label.DAMAGE_TYPE) == (int)WazaDamageType.PHYSIC;

        static void DisguiseIchigeki(in EventHandlerArgs args, byte pokeID) =>
            Take(args, pokeID, MIMIKYU, EventVar.Label.POKEID_DEF, EventVar.Label.GEN_FLAG);
        static void DisguiseDamage(in EventHandlerArgs args, byte pokeID)
        {
            if (!Substitute(args)) Take(args, pokeID, MIMIKYU, EventVar.Label.POKEID_DEF, EventVar.Label.ZERO_DAMAGE_FLAG);
        }
        static void DisguiseConfusion(in EventHandlerArgs args, byte pokeID) =>
            Take(args, pokeID, MIMIKYU, EventVar.Label.POKEID, EventVar.Label.ZERO_DAMAGE_FLAG);
        static void DisguiseBreak(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_DEF) == pokeID && !Substitute(args))
                Bust(args, pokeID, (byte)Common.GetEventVar(args, EventVar.Label.POKEID_ATK), DamageCause.WAZA);
        }
        static void DisguiseBreakConfusion(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_DEF) == pokeID)
                Bust(args, pokeID, pokeID, DamageCause.KONRAN);
        }
        // the decoy's line, the busted form (kept for the battle) and an eighth of the maximum HP (since Sword/Shield)
        static void Bust(in EventHandlerArgs args, byte pokeID, byte by, DamageCause cause)
        {
            if (Common.GetWorkValue(args, 0) == 0 || !Whole(args, pokeID, MIMIKYU)) return;
            Common.SetWorkValue(args, 0, 0);
            Common.TokuseiWindow_In(args, pokeID);
            Say(args, pokeID, BTL_STRID_STD.Bakenokawa);
            Change(args, To(pokeID, 1, false, keep: true).Set(BTL_STRID_SET.Bakenokawa), "disguise");
            Common.Damage(args, new Section_FromEvent_Damage.Description { pokeID = pokeID, targetPokeID = pokeID, damageCause = cause,
                damageCausePokeID = by, disableDeadProcess = true, damage = (ushort)calc.QuotMaxHP(Common.GetPokeParam(args, pokeID), 8, true) });
            Common.TokuseiWindow_Out(args, pokeID);
        }

        static EventHandlerTable[] s_ice;
        public static EventHandlerTable[] ADD_IceFace(ref EventPriority prio) => s_ice ?? (s_ice = new[] {
            new EventHandlerTable(EventID.MEMBER_IN, (in EventHandlerArgs args, byte pokeID) => {
                if (Common.GetEventVar(args, EventVar.Label.POKEID) == pokeID) Common.SetWorkValue(args, 1, 1); }),
            new EventHandlerTable(EventID.MEMBER_IN_COMP, (in EventHandlerArgs args, byte pokeID) => {
                if (Common.GetWorkValue(args, 1) == 0) return;
                Common.SetWorkValue(args, 1, 0);
                Freeze(args, pokeID); }),
            new EventHandlerTable(EventID.WEATHER_CHANGE_AFTER, Freeze),
            new EventHandlerTable(EventID.ICHIGEKI_GUARD, (in EventHandlerArgs args, byte pokeID) => {
                if (Physical(args)) Take(args, pokeID, EISCUE, EventVar.Label.POKEID_DEF, EventVar.Label.GEN_FLAG); }),
            new EventHandlerTable(EventID.WAZA_DMG_PROC2, (in EventHandlerArgs args, byte pokeID) => {
                if (Physical(args) && !Substitute(args)) Take(args, pokeID, EISCUE, EventVar.Label.POKEID_DEF, EventVar.Label.ZERO_DAMAGE_FLAG); }),
            new EventHandlerTable(EventID.WAZA_DMG_REACTION_L3, (in EventHandlerArgs args, byte pokeID) => {
                if (Common.GetEventVar(args, EventVar.Label.POKEID_DEF) == pokeID && !Substitute(args)) Melt(args, pokeID); }),
            new EventHandlerTable(EventID.FIX_CONF_DAMAGE, (in EventHandlerArgs args, byte pokeID) =>
                Take(args, pokeID, EISCUE, EventVar.Label.POKEID, EventVar.Label.ZERO_DAMAGE_FLAG)),
            new EventHandlerTable(EventID.CONF_DAMAGE_REACTION, (in EventHandlerArgs args, byte pokeID) => {
                if (Common.GetEventVar(args, EventVar.Label.POKEID_DEF) == pokeID) Melt(args, pokeID); }),
            new EventHandlerTable(EventID.WAZASEQ_END, Forget) });
        static void Melt(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetWorkValue(args, 0) == 0) return;
            Common.SetWorkValue(args, 0, 0);
            if (Whole(args, pokeID, EISCUE))
                Change(args, To(pokeID, 1, true, keep: true).Set(BTL_STRID_SET.ChangeForm), "iceface");
        }
        // Hail or snow (one weather in BDSP) as it enters or as the weather starts brings the face back
        static void Freeze(in EventHandlerArgs args, byte pokeID)
        {
            BTL_POKEPARAM bpp = Is(args, pokeID, EISCUE);
            if (bpp != null && bpp.GetFormNo() != 0 && Common.GetWeather(args) == BtlWeather.BTL_WEATHER_SNOW)
                Change(args, To(pokeID, 0, true, keep: true).Set(BTL_STRID_SET.ChangeForm), "iceface");
        }

        // ---- Gulp Missile: Surf and Dive catch an Arrokuda (1) above half the HP, a Pikachu (2) at half or less. The next hit makes
        // it spit: a quarter of the attacker's HP, and its Defense falls or it is paralyzed. Even when the hit knocks it out. ----

        static EventHandlerTable[] s_gulp;
        public static EventHandlerTable[] ADD_GulpMissile(ref EventPriority prio) => s_gulp ?? (s_gulp = new[] {
            new EventHandlerTable(EventID.WAZA_EXE_DECIDE, (in EventHandlerArgs args, byte pokeID) => Catch(args, pokeID, DIVE)),
            new EventHandlerTable(EventID.DAMAGEPROC_START, (in EventHandlerArgs args, byte pokeID) => Catch(args, pokeID, SURF)),
            new EventHandlerTable(EventID.WAZA_EXECUTE_DONE, Caught),
            new EventHandlerTable(EventID.WAZA_DMG_REACTION, Spit) });
        static void Catch(in EventHandlerArgs args, byte pokeID, int move)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_ATK) != pokeID || Common.GetEventVar(args, EventVar.Label.WAZAID) != move) return;
            BTL_POKEPARAM bpp = Is(args, pokeID, CRAMORANT);
            if (bpp == null || bpp.GetFormNo() != 0) return;
            var d = To(pokeID, HalfOrLess(bpp) ? 2 : 1, false);
            d.isDisplayChangeEffect = move == DIVE;             // (before it goes under; Surf's when the wave is through)
            Change(args, d, "gulp");
            if (move == SURF) Common.SetWorkValue(args, 0, 1);
        }
        static void Caught(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID || Common.GetWorkValue(args, 0) == 0) return;
            Common.SetWorkValue(args, 0, 0);
            BTL_POKEPARAM bpp = Is(args, pokeID, CRAMORANT);
            if (bpp != null && !bpp.IsDead() && bpp.GetFormNo() != 0)
                args.pSectionContainer.GetSection_FromEvent_FormChange().m_pServerCmdPutter.Act_ChangeForm(pokeID);
        }
        static void Spit(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_DEF) != pokeID || Substitute(args)) return;
            BTL_POKEPARAM bpp = Is(args, pokeID, CRAMORANT);
            int prey = bpp != null ? bpp.GetFormNo() : 0;
            if (prey == 0 || bpp.IsWazaHide()) return;
            byte by = (byte)Common.GetEventVar(args, EventVar.Label.POKEID_ATK);
            BTL_POKEPARAM attacker = Common.GetPokeParam(args, by);
            if (attacker.IsDead() || !Common.IsExistPoke(args, by)) return;
            var d = To(pokeID, 0, false);
            d.isEnableInCaseOfDead = true;
            Change(args, d, "gulp");
            Common.Damage(args, new Section_FromEvent_Damage.Description { pokeID = pokeID, targetPokeID = by, damageCausePokeID = pokeID,
                disableDeadProcess = true, damage = (ushort)calc.QuotMaxHP(attacker, 4, true) });
            if (prey == 1)
            {
                var rank = new Section_FromEvent_RankEffect.Description { pokeID = pokeID, targetPokeCount = 1,
                    rankType = WazaRankEffect.DEFENCE, rankVolume = -1, isMigawariThrew = true };
                rank.targetPokeID[0] = by;
                Common.RankEffect(args, rank);
            }
            else
                Common.AddSick(args, new Section_AddSick.Description { pokeID = pokeID, targetPokeID = by, sickID = WazaSick.WAZASICK_MAHI,
                    sickCont = calc.MakeDefaultPokeSickCont(Sick.MAHI, pokeID) });
            Probe("form_gulp_spit_" + prey);
        }

        // ---- Hunger Switch: the other mode at the end of every turn (without a word); a Terastallized one keeps its mode ----

        static EventHandlerTable[] s_hunger;
        public static EventHandlerTable[] ADD_HungerSwitch(ref EventPriority prio) => s_hunger ?? (s_hunger = new[] {
            new EventHandlerTable(EventID.TURNCHECK_DONE, Hunger) });
        static void Hunger(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID) return;
            BTL_POKEPARAM bpp = Is(args, pokeID, MORPEKO);
            if (bpp != null && !TeraCommands.IsTerastallized(bpp))
                Change(args, To(pokeID, bpp.GetFormNo() == 0 ? 1 : 0, false), "hunger");
        }

        // ---- Relic Song: Meloetta's other form after a hit, until it leaves. BDSP's handler is empty; this replaces it (m217) ----

        internal static void RelicSong(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_ATK) != pokeID) return;
            BTL_POKEPARAM bpp = Is(args, pokeID, MELOETTA);
            if (bpp != null)
                Change(args, To(pokeID, bpp.GetFormNo() == 0 ? 1 : 0, false).Set(BTL_STRID_SET.ChangeForm), "relic");
        }

        // ---- forms a Pokemon has in battle only, from its first moment there (as in Shield, on the battle's copies of the parties):
        // Xerneas' Active Mode, Zacian with the Rusted Sword, Zamazenta with the Rusted Shield, whose Iron Head becomes Behemoth Blade
        // or Behemoth Bash. The battle starts from that form, so switching and fainting keep it; its end gives the party's
        // Pokemon its own form and move back. ----

        class Entry { public ushort form; public int slot = -1; public byte pp, battlePp; }
        static readonly ConditionalWeakTable<BTL_POKEPARAM, Entry> s_entries = new ConditionalWeakTable<BTL_POKEPARAM, Entry>();
        static (PokemonParam src, Entry entry)? s_setup;

        static bool BattleForm(PokemonParam p) => p.GetFormNo() == 0 && (int)p.GetMonsNo() switch {
            XERNEAS => true, ZACIAN => p.GetItem() == RUSTED_SWORD, ZAMAZENTA => p.GetItem() == RUSTED_SHIELD, _ => false };

        /// <summary>The move this Pokemon has in a battle instead of this one (SetupStart), else the same.</summary>
        public static int BattleMove(PokemonParam p, int move) =>
            move == IRON_HEAD && (int)p.GetMonsNo() is ZACIAN or ZAMAZENTA && BattleForm(p) && HasForm((int)p.GetMonsNo()) ? Signature(p) : move;

        /// <summary>BTL_POKEPARAM.Setup: the battler is made from its battle form (m217). The given Pokemon is put back right after.</summary>
        internal static void SetupStart(BTL_POKEPARAM bpp, PokemonParam src)
        {
            s_setup = null;
            s_entries.Remove(bpp);      // (battlers are used again by later battles)
            if (src == null || !BattleForm(src) || !HasForm((int)src.GetMonsNo())) return;
            var entry = new Entry { form = src.GetFormNo() };
            src.ChangeFormNo(1);
            if ((int)src.GetMonsNo() != XERNEAS)
                for (byte i = 0; i < 4; i++)
                    if ((int)src.GetWazaNo(i) == IRON_HEAD)
                    {
                        entry.slot = i;
                        entry.pp = (byte)src.GetWazaPP(i);
                        Replace(src, i, Signature(src), entry.pp);
                        entry.battlePp = (byte)src.GetWazaPP(i);
                        break;
                    }
            s_setup = (src, entry);
        }
        static int Signature(PokemonParam p) => (int)p.GetMonsNo() == ZACIAN ? BEHEMOTH_BLADE : BEHEMOTH_BASH;
        static bool HasForm(int species) => calc.PERSONAL_GetParam(species, 0, Pml.Personal.ParamID.FORM_MAX) > 1;

        internal static void SetupEnd(BTL_POKEPARAM bpp)
        {
            if (s_setup == null) return;
            var (src, entry) = s_setup.Value;
            s_setup = null;
            Restore(src, entry, entry.battlePp);
            s_entries.Add(bpp, entry);
            Probe("form_entry_" + (int)src.GetMonsNo());
        }
        static void Restore(PokemonParam p, Entry entry, int ppLeft)
        {
            p.ChangeFormNo(entry.form);
            if (entry.slot < 0 || (int)p.GetWazaNo((byte)entry.slot) != Signature(p)) return;
            // (what the battle used up, or an Ether gave back)
            Replace(p, (byte)entry.slot, IRON_HEAD, System.Math.Max(0, entry.pp + ppLeft - entry.battlePp));
        }
        static void Replace(PokemonParam p, byte slot, int move, int pp)
        {
            byte ups = (byte)p.GetWazaPPUpCount(slot);
            p.SetWaza(slot, (WazaNo)move);
            p.SetWazaPPUpCount(slot, ups);
            p.SetWazaPP(slot, (byte)pp);        // (at most the move's own maximum)
        }

        /// <summary>BTL_POKEPARAM.ReflectToPP, after it: what goes back to the party.</summary>
        internal static void Reflect(BTL_POKEPARAM bpp)
        {
            if (!s_entries.TryGetValue(bpp, out var entry)) return;
            PokemonParam p = bpp.GetSrcData();
            Restore(p, entry, entry.slot < 0 ? 0 : (int)p.GetWazaPP((byte)entry.slot));
        }

        /// <summary>Silvally's type is its memory's: Soak and its like do nothing to it, as to Arceus (as in Shield; BDSP's list has only Arceus).</summary>
        internal static bool FixedType(int species) => species == SILVALLY;

        /// <summary>Items that cannot be taken from, given to or swapped with a species because they make its form (as in Shield).</summary>
        internal static bool BoundItem(int species, int item) => species switch {
            GENESECT => item is >= 116 and <= 119,
            SILVALLY => item is >= 904 and <= 920,
            ZACIAN => item == RUSTED_SWORD,
            ZAMAZENTA => item == RUSTED_SHIELD,
            _ => FormChanges.Bound(species, item) };
    }
}
#endif
