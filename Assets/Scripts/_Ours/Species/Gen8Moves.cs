#if !SWITCH
// National Dex mod: the Sword/Shield expansion moves (#797-826) BDSP has rows for but no battle handler. Our own
// (2026-12-22), written from the behaviour of Sword/Shield's and Scarlet/Violet's handlers for the same moves; where the two
// games agree nothing is said, and they agree on every rule here (Violet's newer numbers, such as Grassy Glide's 55 power, are
// in the imported rows). Moves whose handler is another move's in Violet simply take BDSP's one. Steel Beam (796), Steel Roller,
// Misty Explosion, Corrosive Gas and Jungle Healing are in Gen9Moves; Surging Strikes needs nothing beyond its row (three hits,
// always critical). Registered only with the National Dex layer: without it BDSP's own (plain) moves stay as they are.
using System;
using Dpr.Battle.Logic;
using Pml;
using Pml.WazaData;
using EventHandlerTable = Dpr.Battle.Logic.EventFactor.EventHandlerTable;
using EventHandlerArgs = Dpr.Battle.Logic.EventFactor.EventHandlerArgs;
using W = Dpr.Battle.Logic.Handler.Waza;

namespace NatDex
{
    public static class Gen8Moves
    {
        const int TRUE = 1;
        public const int EXPANDING_FORCE = 797, SCALE_SHOT = 799, METEOR_BEAM = 800, SHELL_SIDE_ARM = 801, GRASSY_GLIDE = 803,
            RISING_VOLTAGE = 804, TERRAIN_PULSE = 805, BURNING_JEALOUSY = 807, LASH_OUT = 808, POLTERGEIST = 809, COACHING = 811,
            FLIP_TURN = 812, TRIPLE_AXEL = 813, SCORCHING_SANDS = 815, THUNDER_CAGE = 819, DRAGON_ENERGY = 820, EERIE_SPELL = 826;

        internal static bool Enabled => PcPlatform.PcMods.HasModFile("NatDex/natdex.json");

        internal static void Register(Action<int, W.HandlerGetFunc> add)
        {
            if (!Enabled)
                return;
            add(EXPANDING_FORCE, () => s_ExpandingForce);
            add(SCALE_SHOT, () => s_ScaleShot);
            add(METEOR_BEAM, () => s_MeteorBeam);
            add(RISING_VOLTAGE, () => s_RisingVoltage);
            add(TERRAIN_PULSE, () => s_TerrainPulse);
            add(BURNING_JEALOUSY, () => IfRoseThisTurn);
            add(LASH_OUT, () => s_LashOut);
            add(POLTERGEIST, () => s_Poltergeist);
            add(COACHING, () => s_Coaching);
            add(FLIP_TURN, W.ADD_TonboGaeri);           // = U-turn
            add(TRIPLE_AXEL, () => s_TripleAxel);
            add(SCORCHING_SANDS, W.ADD_Nettou);         // thaws the target (= Scald)
            add(THUNDER_CAGE, () => s_ThunderCage);
            add(DRAGON_ENERGY, W.ADD_Funka);            // power by the user's HP (= Eruption)
            add(EERIE_SPELL, () => s_EerieSpell);
            // Shell Side Arm (its category needs the target) and Grassy Glide (its priority is read before any move's handler
            // is in place) are the hooks of m210: ShellSideArm and Priority below.
        }

        static void Probe(string name) => PcPlatform.PcTest.Probe("gen8_" + name);
        static bool IsAtk(in EventHandlerArgs args, byte pokeID) => Common.GetEventVar(args, EventVar.Label.POKEID_ATK) == pokeID;
        static byte Target(in EventHandlerArgs args, int i) =>
            (byte)Common.GetEventVar(args, (EventVar.Label)((int)EventVar.Label.POKEID_TARGET1 + i));

        // On the ground and not away on a two-turn move: the terrain reaches it.
        static bool OnTerrain(in EventHandlerArgs args, byte pokeID, BtlGround ground)
        {
            if (Common.GetGround(args) != ground)
                return false;
            var bpp = Common.GetPokeParam(args, pokeID);
            return !bpp.IsWazaHide() && !Common.CheckFloating(args, new Section_CheckFloating.Description { target = bpp, isIncludeHikouType = true });
        }

        static void Rank(in EventHandlerArgs args, byte pokeID, WazaRankEffect stat, sbyte volume) =>
            Common.RankEffect(args, RankSelf(pokeID, stat, volume));
        static Section_FromEvent_RankEffect.Description RankSelf(byte pokeID, WazaRankEffect stat, sbyte volume)
        {
            var d = new Section_FromEvent_RankEffect.Description {
                pokeID = pokeID, targetPokeCount = 1, rankType = stat, rankVolume = volume, isSpFailMessageDisplay = true, byWazaEffect = true };
            d.targetPokeID[0] = pokeID;
            return d;
        }

        // ---- Expanding Force: a user on Psychic Terrain hits every opponent, for 1.5x ----

        static readonly EventHandlerTable[] s_ExpandingForce = {
            new EventHandlerTable(EventID.WAZA_PARAM, handler_ExpandingForce_Target),
            new EventHandlerTable(EventID.WAZA_POWER, handler_ExpandingForce_Power) };
        static void handler_ExpandingForce_Target(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID || !OnTerrain(args, pokeID, BtlGround.BTL_GROUND_PHYCHO))
                return;
            Common.RewriteEventVar(args, EventVar.Label.TARGET_TYPE, (int)WazaTarget.TARGET_ENEMY_ALL);
            Probe("expandingforce_spread");
        }
        static void handler_ExpandingForce_Power(in EventHandlerArgs args, byte pokeID)
        {
            if (IsAtk(args, pokeID) && OnTerrain(args, pokeID, BtlGround.BTL_GROUND_PHYCHO))
                Common.MulEventVar(args, EventVar.Label.WAZA_POWER_RATIO, 0x1800);
        }

        // ---- Scale Shot: after the last hit, Defense -1 and Speed +1 (a substitute's hits count) ----

        static readonly EventHandlerTable[] s_ScaleShot = { new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_L1, handler_ScaleShot) };
        static void handler_ScaleShot(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID))
                return;
            Rank(args, pokeID, WazaRankEffect.DEFENCE, -1);
            Rank(args, pokeID, WazaRankEffect.AGILITY, 1);
            Probe("scaleshot");
        }

        // ---- Meteor Beam: the charging turn raises Sp. Atk (also when a Power Herb skips the wait) ----

        static readonly EventHandlerTable[] s_MeteorBeam = { new EventHandlerTable(EventID.TAME_START_FIXED, handler_MeteorBeam) };
        static void handler_MeteorBeam(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID))
                return;
            var line = new Section_FromEvent_Message.Description { pokeID = pokeID };
            line.message.Setup(BtlStrType.BTL_STRTYPE_SET, (ushort)BattleText.MeteorBeam);
            line.message.AddArg(pokeID);
            Common.Message(args, line);
            Rank(args, pokeID, WazaRankEffect.SP_ATTACK, 1);
            Probe("meteorbeam_charge");
        }

        // ---- Rising Voltage: double power on a target that stands on Electric Terrain ----

        static readonly EventHandlerTable[] s_RisingVoltage = { new EventHandlerTable(EventID.WAZA_POWER_BASE, handler_RisingVoltage) };
        static void handler_RisingVoltage(in EventHandlerArgs args, byte pokeID)
        {
            if (IsAtk(args, pokeID) && OnTerrain(args, (byte)Common.GetEventVar(args, EventVar.Label.POKEID_DEF), BtlGround.BTL_GROUND_ELEKI))
                Common.MulWazaBasePower(args, 2);
        }

        // ---- Terrain Pulse: takes the terrain's type and doubles, for a user standing on it ----

        static readonly EventHandlerTable[] s_TerrainPulse = {
            new EventHandlerTable(EventID.WAZA_PARAM, handler_TerrainPulse_Type),
            new EventHandlerTable(EventID.WAZA_POWER_BASE, handler_TerrainPulse_Power) };
        static void handler_TerrainPulse_Type(in EventHandlerArgs args, byte pokeID)
        {
            var ground = Common.GetGround(args);
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID || !OnTerrain(args, pokeID, ground))
                return;
            var type = ground switch {
                BtlGround.BTL_GROUND_GRASS => PokeType.KUSA, BtlGround.BTL_GROUND_MIST => PokeType.FAIRY,
                BtlGround.BTL_GROUND_ELEKI => PokeType.DENKI, BtlGround.BTL_GROUND_PHYCHO => PokeType.ESPER, _ => PokeType.NULL };
            if (type != PokeType.NULL)
                Common.RewriteEventVar(args, EventVar.Label.WAZA_TYPE, (int)type);
        }
        static void handler_TerrainPulse_Power(in EventHandlerArgs args, byte pokeID)
        {
            var ground = Common.GetGround(args);
            if (IsAtk(args, pokeID) && ground != BtlGround.BTL_GROUND_NONE && OnTerrain(args, pokeID, ground))
                Common.MulWazaBasePower(args, 2);
        }

        // ---- Burning Jealousy, and Alluring Voice with the same table: the move's condition only for a target one of whose
        // stats rose earlier this turn. Read before the first hit lands, so what the hit itself triggers does not count. ----

        internal static readonly EventHandlerTable[] IfRoseThisTurn = {
            new EventHandlerTable(EventID.DAMAGEPROC_START, handler_IfRose_Start),
            new EventHandlerTable(EventID.ADD_SICK, handler_IfRose) };
        static void handler_IfRose_Start(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID))
                return;
            int rose = 0;
            int n = Common.GetEventVar(args, EventVar.Label.TARGET_POKECNT);
            for (int i = 0; i < n; i++)
            {
                byte target = Target(args, i);
                if (Common.GetPokeParam(args, target).TURNFLAG_Get(BTL_POKEPARAM.TurnFlag.TURNFLG_RANK_UP))
                    rose |= 1 << target;
            }
            Common.SetWorkValue(args, 0, rose);
        }
        static void handler_IfRose(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID))
                return;
            bool rose = (Common.GetWorkValue(args, 0) >> Common.GetEventVar(args, EventVar.Label.POKEID_DEF) & 1) != 0;
            if (!rose)
                Common.RewriteEventVar(args, EventVar.Label.FAIL_FLAG, TRUE);
            Probe("statrose_" + (rose ? "yes" : "no"));
        }

        /// <summary>ServerCommandPutter.RankEffect (m210): a stat change that landed. BDSP has the two turn flags and mirrors them to
        /// every client, but nothing in it sets them. (A critical-hit boost is not a stat.)</summary>
        internal static void StatChanged(ServerCommandPutter commands, BTL_POKEPARAM target, WazaRankEffect stat, int volume)
        {
            if (stat == WazaRankEffect.CRITICAL_RATIO || volume == 0 || !Enabled)
                return;
            var flag = volume > 0 ? BTL_POKEPARAM.TurnFlag.TURNFLG_RANK_UP : BTL_POKEPARAM.TurnFlag.TURNFLG_RANK_DOWN;
            if (!target.TURNFLAG_Get(flag))
                commands.SetTurnFlag(target, flag);
        }

        // ---- Lash Out: double power when the user's stats were lowered this turn ----

        static readonly EventHandlerTable[] s_LashOut = { new EventHandlerTable(EventID.WAZA_POWER, handler_LashOut) };
        static void handler_LashOut(in EventHandlerArgs args, byte pokeID)
        {
            if (IsAtk(args, pokeID) && Common.GetPokeParam(args, pokeID).TURNFLAG_Get(BTL_POKEPARAM.TurnFlag.TURNFLG_RANK_DOWN))
                Common.MulEventVar(args, EventVar.Label.WAZA_POWER_RATIO, 0x2000);
        }

        // ---- Poltergeist: names the target's held item; fails when it holds none ----

        static readonly EventHandlerTable[] s_Poltergeist = {
            new EventHandlerTable(EventID.WAZA_EXECUTE_CHECK_3RD, handler_Poltergeist_Check),
            new EventHandlerTable(EventID.DAMAGEPROC_START, handler_Poltergeist_Line) };
        static void handler_Poltergeist_Check(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID || Common.GetEventVar(args, EventVar.Label.TARGET_POKECNT) == 0
                || Common.GetPokeParam(args, Target(args, 0)).GetItem() != 0)
                return;
            Common.RewriteEventVar_FAIL_CAUSE(args, WazaFailCause.OTHER);
            Probe("poltergeist_noitem");
        }
        static void handler_Poltergeist_Line(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetEventVar(args, EventVar.Label.TARGET_POKECNT) == 0 || !BattleText.Has(BattleText.Poltergeist))
                return;
            byte target = Target(args, 0);
            var line = new Section_FromEvent_Message.Description { pokeID = pokeID };
            line.message.Setup(BtlStrType.BTL_STRTYPE_SET, (ushort)BattleText.Poltergeist);
            line.message.AddArg(target);
            line.message.AddArg(Common.GetPokeParam(args, target).GetItem());
            Common.Message(args, line);
        }

        // ---- Coaching: the allies' Attack and Defense, never the user's (the row's target is the whole side), so it fails alone ----

        static readonly EventHandlerTable[] s_Coaching = {
            new EventHandlerTable(EventID.GET_RANKEFF_VALUE, handler_Coaching),
            new EventHandlerTable(EventID.CHECK_POKE_HIDE, handler_Coaching_Hide) };
        static void handler_Coaching(in EventHandlerArgs args, byte pokeID)
        {
            if (IsAtk(args, pokeID) && Common.GetEventVar(args, EventVar.Label.POKEID_DEF) == pokeID)
                Common.RewriteEventVar(args, EventVar.Label.STATUS_TYPE, (int)WazaRankEffect.NONE);
        }
        static void handler_Coaching_Hide(in EventHandlerArgs args, byte pokeID)
        {
            if (IsAtk(args, pokeID))
                Common.RewriteEventVar(args, EventVar.Label.MSG_FLAG, 0);
        }

        // ---- Triple Axel: 20, then 40, then 60; each hit checks accuracy ----

        static readonly EventHandlerTable[] s_TripleAxel = {
            new EventHandlerTable(EventID.WAZA_POWER_BASE, handler_TripleAxel_Power),
            new EventHandlerTable(EventID.WAZA_HIT_COUNT, W.handler_TripleKick_HitCount),
            new EventHandlerTable(EventID.WAZA_DMG_PROC_END, handler_TripleAxel_Next) };
        static void handler_TripleAxel_Power(in EventHandlerArgs args, byte pokeID)
        {
            if (IsAtk(args, pokeID))
                Common.RewriteEventVar(args, EventVar.Label.WAZA_POWER,
                    (int)WAZADATA.GetPower((WazaNo)Common.GetSubID(args)) * (Common.GetWorkValue(args, 0) + 1));
        }
        static void handler_TripleAxel_Next(in EventHandlerArgs args, byte pokeID)
        {
            if (IsAtk(args, pokeID))
                Common.SetWorkValue(args, 0, Common.GetWorkValue(args, 0) + 1);
        }

        // ---- Thunder Cage: traps as Whirlpool does (the row carries the condition), under its own line ----

        static readonly EventHandlerTable[] s_ThunderCage = {
            new EventHandlerTable(EventID.ADD_SICK, W.handler_Makituku),
            new EventHandlerTable(EventID.WAZASICK_STR, handler_ThunderCage_Str) };
        static void handler_ThunderCage_Str(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetEventVar(args, EventVar.Label.SICKID) != (int)WazaSick.WAZASICK_BIND)
                return;
            var line = (StrParam)Common.GetEventVarAddress(args, EventVar.Label.WORK_ADRS);
            line.Setup(BtlStrType.BTL_STRTYPE_SET, (ushort)BattleText.ThunderCage);
            line.AddArg(Common.GetEventVar(args, EventVar.Label.POKEID_DEF));
            line.AddArg(pokeID);
        }

        // ---- Eerie Spell: takes 3 PP from the move the target used last (an additional effect: Shield Dust and the user's
        // Sheer Force stop it) ----

        static readonly EventHandlerTable[] s_EerieSpell = { new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_REAL, handler_EerieSpell) };
        static void handler_EerieSpell(in EventHandlerArgs args, byte pokeID)
        {
            if (!IsAtk(args, pokeID) || Common.GetEventVar(args, EventVar.Label.RINPUNGUARD_FLG) != 0
                || Common.GetEventVar(args, EventVar.Label.TIKARAZUKU_FLG) != 0)
                return;
            byte target = Target(args, 0);
            var bpp = Common.GetPokeParam(args, target);
            var last = bpp.GetPrevOrgWazaID();
            byte slot = bpp.WAZA_SearchIdx(last);
            if (slot == BattleDefConst.PTL_WAZA_MAX)
                return;
            int volume = Math.Min(3, (int)bpp.WAZA_GetPP(slot));
            if (volume == 0)
                return;
            var cut = new Section_FromEvent_DecrementPP.Description { pokeID = target, wazaIdx = slot, volume = (byte)volume };
            cut.successMessage.Setup(BtlStrType.BTL_STRTYPE_SET, BTL_STRID_SET.Urami);
            cut.successMessage.AddArg(target);
            cut.successMessage.AddArg((int)last);
            cut.successMessage.AddArg(volume);
            if (Common.DecrementPP(args, cut))
                Probe("eeriespell_pp");
        }

        // ---- Shell Side Arm: physical, with contact, when that would do more to its target; an even estimate is a coin flip ----

        /// <summary>Section_WazaExec.Execute (m210, entry): the targets are known here and nothing has read the move's category yet.
        /// (Sword/Shield and Violet have an event at this point; BDSP has none.)</summary>
        internal static void ShellSideArm(BTL_POKEPARAM attacker, WazaParam move, PokeSet targets)
        {
            if (move == null || (int)move.wazaID != SHELL_SIDE_ARM || attacker == null || targets == null || targets.GetCount() == 0 || !Enabled)
                return;
            var target = targets.Get(0);
            int level = attacker.GetValue(BTL_POKEPARAM.ValueID.BPP_LEVEL), power = (int)WAZADATA.GetPower(move.wazaID);
            uint Estimate(BTL_POKEPARAM.ValueID attack, BTL_POKEPARAM.ValueID guard) =>
                calc.DamageBase((ushort)power, (ushort)attacker.GetValue(attack), (byte)level, (ushort)target.GetValue(guard));
            uint special = Estimate(BTL_POKEPARAM.ValueID.BPP_SP_ATTACK, BTL_POKEPARAM.ValueID.BPP_SP_DEFENCE);
            uint physical = Estimate(BTL_POKEPARAM.ValueID.BPP_ATTACK, BTL_POKEPARAM.ValueID.BPP_DEFENCE);
            if (physical < special || physical == special && calc.GetRand(2) != 0)
                return;
            move.damageType = WazaDamageType.PHYSIC;
            move.touchFlag = true;
            Probe("shellsidearm_physical");
        }

        // ---- Grassy Glide: +1 priority for a user on Grassy Terrain ----

        /// <summary>EventLauncher.Event_GetWazaPriority (m210, exit; the value is the move's priority + 7). BDSP asks for it before the
        /// move's own handler is registered, so no handler of ours could answer.</summary>
        internal static byte Priority(EventLauncher events, BTL_POKEPARAM user, WazaNo move, byte value)
        {
            if ((int)move != GRASSY_GLIDE || user == null || !Enabled)
                return value;
            var field = events.m_pBattleEnv.GetFieldStatus();
            bool grounded = field.CheckEffect(EffectType.EFF_JURYOKU) || !events.Event_CheckFloating(user, true);
            return field.GetGround() == (byte)BtlGround.BTL_GROUND_GRASS && grounded && !user.IsWazaHide() ? (byte)(value + 1) : value;
        }
    }
}
#endif
