#if !SWITCH
// Raids: the rules during the battle, on the machine that runs the battle server. Our own; the numbers are RaidTable's.
// The engine's own raid parts stay in use where they fit: the return after fainting (Section_TurnEnd), the boss's several moves a turn, the shield's gauge,
// the catch. Replaced, after Violet: when the shield comes up and what it lets through, the boss's scripted extra actions, cheers to choose from at any turn.
// The charge (attacks of one's own that hit) stands for what a trainer can use against the shield: full, it allows the own Terastal; for a Pokemon that
// cannot Terastallize in this battle (the option is off, it holds another gimmick's item, or has done it already) it is full focus, and its attacks get
// through the shield better by themselves. So a raid is as winnable without any gimmick, and taking charge away hurts the same either way.
// What the other machines of a link battle need to know travels in counters the engine sends anyway and BDSP never uses in a raid:
//   faints: PermCounter.DEAD of the four; cheers used: ClientCounter.MEMBER_CHANGE_COUNT; attacks that hit (the charge): PermCounter 3 (Gigantamax
//   Meowth's coin counter); charge drained: SideCounter.G_USE_COUNT of the boss's side; turns: BATTLE_TURN_COUNT; the shield: the gauge itself.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Dpr.Battle.Logic;
using Pml;
using Pml.WazaData;

namespace NatDex
{
    public static class RaidRules
    {
        const BTL_POKEPARAM.PermCounter Hits = (BTL_POKEPARAM.PermCounter)3;
        public const int NoCheer = 3;

        sealed class State
        {
            public bool Started, ShieldRaised;
            public uint ShieldLeft, ShieldFull;         // damage it still takes
            public int ExtrasDone;                      // a bit each
            public readonly int[] Cheer = { NoCheer, NoCheer, NoCheer, NoCheer };
            public ulong Turn;
        }
        static readonly ConditionalWeakTable<MainModule, State> s_states = new();
        static State Of(MainModule main) => s_states.GetValue(main, _ => new State());
        static bool On(Section self) => RaidBattle.Is(self.m_pMainModule) && RaidBattle.Boss != null;
        static BTL_POKEPARAM TheBoss(BattleEnv env) => env.GetPokeCon().GetFrontPokeDataConst(BtlPokePos.POS_RAID_BOSS);
        static IEnumerable<BTL_POKEPARAM> Team(BattleEnv env, bool alive = true)
        {
            for (byte c = 0; c < 4; c++)
            {
                var party = env.GetPokeCon().GetPartyData(c);
                if (party == null || party.GetMemberCount() == 0) continue;
                var bpp = party.GetMemberData(0);
                if (bpp != null && !(alive && bpp.IsDead())) yield return bpp;
            }
        }

        // ---- what everybody can read ----
        public static int Faints(BattleEnv env)
        {
            int n = 0;
            foreach (var bpp in Team(env, false)) n += (int)bpp.PERMCOUNTER_Get(BTL_POKEPARAM.PermCounter.DEAD);
            return n;
        }
        /// <summary>The faints that cost turns: those of the people's Pokemon. A computer partner's costs that partner its turn out, nothing else.</summary>
        static int CostlyFaints(BattleEnv env)
        {
            int n = 0;
            for (int c = 0; c < Sharers; c++)
            {
                var party = env.GetPokeCon().GetPartyData((byte)c);
                if (party != null && party.GetMemberCount() > 0) n += (int)party.GetMemberData(0).PERMCOUNTER_Get(BTL_POKEPARAM.PermCounter.DEAD);
            }
            return n;
        }
        static int Sharers => Math.Max(RaidBattle.People, RaidBattle.CountAs);
        static RaidTable.Rules Rules => RaidBattle.Boss?.Rules ?? RaidTable.Normal;
        public static int TurnsLeft(BattleEnv env) => Math.Max(0, Rules.Turns
            - (int)env.GetBattleCounter().Get(BattleCounter.UniqueCounter.BATTLE_TURN_COUNT) 
            - (Rules.FaintCost * CostlyFaints(env) + Sharers - 1) / Sharers);     // (shared: four people faint four times as often as one)
        public static int CheersLeft(BattleEnv env, byte client) => Math.Max(0, RaidTable.Cheers
            - (int)env.GetBattleCounter().Get(BattleCounter.ClientCounter.MEMBER_CHANGE_COUNT, (BTL_CLIENT_ID)client));
        public static int Charge(BattleEnv env, BTL_POKEPARAM bpp) => bpp == null ? 0 : Math.Clamp((int)bpp.PERMCOUNTER_Get(Hits)
            - RaidTable.DrainCost * (int)env.GetBattleCounter().Get(BattleCounter.SideCounter.G_USE_COUNT, BtlSide.BTL_SIDE_2ND), 0, RaidTable.FullCharge);
        /// <summary>The charge of this Pokemon is for its Terastal; false: for focus.</summary>
        public static bool ForTera(MainModule main, BattleEnv env, BTL_POKEPARAM bpp) => bpp != null && TeraCommands.RaidCan(main, env.GetPokeCon(), bpp);

        /// <summary>TeraCommands.Eligible: outside raids always; in a raid once the charge is full.</summary>
        public static bool Charged(MainModule main, BTL_POKEPARAM user) => !RaidBattle.Is(main)
            || Charge(Udpr.Multiplayer.MpTeamBattle.OnlyShows ? main.m_battleEnvForClient : main.m_battleEnvForServer ?? main.m_battleEnvForClient, user) >= RaidTable.FullCharge;

        /// <summary>BTL_POKEPARAM.SetRaidBoss (exit): a boss of Shield is Dynamaxed from here on (HP, Max Moves, what the computer players think of it). Ours
        /// is not. And the engine's copy of the boss's numbers puts the shield's size where the frequency of its Max Moves belongs.</summary>
        public static void NoGiant(BTL_POKEPARAM boss)
        {
            if (RaidBattle.Boss == null) return;
            var core = boss.m_coreParam;
            core.gParam.isGMode = false;
            core.raidBossParam.m_desc.gWazaFrequency = 0;
            core.hpMax = boss.getBasePower(Pml.PokePara.PowerID.HP, false, true);
            core.hp = core.hpMax;
        }

        // ---- the end by turns ----

        /// <summary>SectionUtil.CheckShowdown (entry_skip): the boss is down, or no turn is left. Everybody out at once is no end.</summary>
        public static bool Over(MainModule main, BattleEnv env, out bool over)
        {
            over = false;
            if (!RaidBattle.Is(main) || RaidBattle.Boss == null) return false;
            over = TheBoss(env).IsDead();
            return true;
        }

        /// <summary>Section_TurnEnd.Execute (entry / exit): the engine ends a raid after its tenth turn. It reads the turn counter for that, so it sees a
        /// number of ours there meanwhile: past its limit when the last turn is used up, below it otherwise.</summary>
        public static void TurnEndStart(Section self)
        {
            if (!On(self)) return;
            var env = self.m_pBattleEnv;
            var counts = env.GetBattleCounter().m_uniqueCount;
            Of(self.m_pMainModule).Turn = counts[0];
            bool last = TurnsLeft(env) <= 1 && !TheBoss(env).IsDead();
            env.GetRaidBattleStatus().m_allDeadCount = 0;               // (the engine's own four faints do not count)
            counts[0] = last ? 9999u : 0u;
            Moves(self);
        }
        // How many moves the boss has next turn. The engine asks its raid numbers when the boss chooses, on whichever machine plays it.
        static void Moves(Section self)
        {
            var main = self.m_pMainModule;
            var boss = TheBoss(self.m_pBattleEnv);
            var rules = Rules;
            int hp = 100 * boss.GetValue(BTL_POKEPARAM.ValueID.BPP_HP) / Math.Max(1, boss.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP));
            int next = (int)Of(main).Turn + 1;
            bool twice = hp < rules.TwiceAlwaysBelow || rules.TwiceEvery > 0 && hp < rules.TwiceBelow && next % rules.TwiceEvery == 0;
            foreach (var env in new[] { main.m_battleEnvForServer, main.m_battleEnvForClient })
                if (env?.GetPokeCon().GetPokeParam(boss.GetID()) is { } copy) copy.m_coreParam.raidBossParam.m_desc.actNum = (byte)(twice ? 2 : 1);
            if (twice) PcPlatform.PcTest.Probe("raid_twice");
        }
        public static void TurnEndDone(Section self)
        {
            if (!On(self)) return;
            self.m_pBattleEnv.GetBattleCounter().m_uniqueCount[0] = Of(self.m_pMainModule).Turn + 1;
        }
        /// <summary>Section_CheckPokeDead.Execute (exit): a fourth faint would end the raid in the engine.</summary>
        public static void AfterFaint(Section self)
        {
            if (On(self)) self.m_pBattleEnv.GetRaidBattleStatus().m_allDeadCount = 0;
        }

        // ---- the shield ----

        /// <summary>How much of this attack gets through the shield, in percent: by what the attacker uses (RaidTable).</summary>
        static int Rate(Section self, BTL_POKEPARAM attacker, WazaParam move)
        {
            int tera = TeraCommands.ActiveType(attacker);
            if (tera >= 0) return tera == move.wazaType ? RaidTable.ShieldDamageTera : RaidTable.ShieldDamageOther;
            if (Mega.UltraZMove.IsZMove(move.wazaID)) return RaidTable.ShieldDamageZ;
            if (Mega.MegaTable.IsGimmickForm(attacker.GetMonsNo(), attacker.GetFormNo(), true)) return RaidTable.ShieldDamageMega;
            var env = self.m_pBattleEnv;
            return Charge(env, attacker) >= RaidTable.FullCharge && !ForTera(self.m_pMainModule, env, attacker) ? RaidTable.ShieldDamageFocus : RaidTable.ShieldDamage;
        }

        /// <summary>Section_CalcDamage.Execute (exit): the engine lets a tenth through an active shield; our rates instead.</summary>
        public static void Damage(Section self, Section_CalcDamage.Result result, in Section_CalcDamage.Description description)
        {
            if (!On(self)) return;
            var boss = TheBoss(self.m_pBattleEnv);
            if (description.attacker.IsRaidBoss() || !boss.GetRaidBossParam().GetGWallConst().IsActive()) return;
            int rate = Rate(self, description.attacker, description.wazaParam);
            PcPlatform.PcTest.Probe("raid_through_" + rate);
            foreach (var record in result.calcResult.record)
                if (record.pokeID == boss.GetID())
                    record.damage = (ushort)Math.Min(record.damage * rate / 10, boss.GetValue(BTL_POKEPARAM.ValueID.BPP_HP));
        }

        /// <summary>Section_RaidBoss_UpdateGWall.Execute (entry_skip), after each attack that did damage: the attacker's Tera charge, and the shield loses
        /// what got through; the gauge shows it in pieces.</summary>
        public static bool Hit(Section self, Section_RaidBoss_UpdateGWall.Result result, in Section_RaidBoss_UpdateGWall.Description description)
        {
            if (!On(self)) return false;
            result.gWallUpdateResult.isBroken = false;
            var attacker = description.attacker;
            var boss = TheBoss(self.m_pBattleEnv);
            if (attacker == null || attacker.IsRaidBoss() || !description.damagedPokeSet.GetDamage(boss, out uint damage) || damage == 0) return true;
            var put = self.m_pServerCmdPutter;
            if (attacker.PERMCOUNTER_Get(Hits) < 200) put.IncPokePermCounter(attacker.GetID(), Hits);
            var wall = boss.GetRaidBossParam().GetGWallConst();
            if (!wall.IsActive() || boss.IsDead()) return true;
            var state = Of(self.m_pMainModule);
            state.ShieldLeft = state.ShieldLeft > damage ? state.ShieldLeft - damage : 0;
            int pieces = (int)Math.Ceiling(state.ShieldLeft * (double)RaidTable.ShieldPieces / Math.Max(1u, state.ShieldFull));
            int less = wall.GetGaugeNow() - pieces;
            if (less > 0) put.SubGWallGauge(boss.GetID(), (byte)less);
            result.gWallUpdateResult.isBroken = state.ShieldLeft == 0;
            return true;
        }

        /// <summary>Section_RaidBoss_BreakGWall.Execute (entry_skip): Shield's barrier costs the boss an eighth of its HP; Violet's just ends.</summary>
        public static bool Break(Section self)
        {
            if (!On(self)) return false;
            var boss = TheBoss(self.m_pBattleEnv);
            self.m_pServerCmdPutter.BreakGWall(boss.GetID());
            self.m_pServerCmdPutter.EffectByPos(boss, (ushort)BtlEff.BTLEFF_GWALL_BREAK);
            Say(self, RaidText.ShieldDown, boss);
            PcPlatform.PcTest.Probe("raid_shield_broken");
            return true;
        }

        // ---- the boss's script ----

        /// <summary>Section_RaidBoss_Angry.Execute (entry_skip): the engine asks after the first entrance and after every action. First its Terastal, then
        /// the shield and the extra actions whose share of HP has been passed.</summary>
        public static bool Script(Section self)
        {
            if (!On(self)) return false;
            var state = Of(self.m_pMainModule);
            var env = self.m_pBattleEnv;
            var boss = TheBoss(env);
            var row = RaidBattle.Boss;
            if (!state.Started)
            {
                state.Started = true;
                if (row.TeraType >= 0) TeraCommands.StartBoss(self, boss, row.TeraType);
                return true;
            }
            if (boss.IsDead()) return true;
            uint max = (uint)boss.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP), hp = (uint)boss.GetValue(BTL_POKEPARAM.ValueID.BPP_HP);
            bool Below(int percent) => hp * 100ul <= max * (ulong)percent;
            var put = self.m_pServerCmdPutter;
            var rules = row.Rules;
            if (!state.ShieldRaised && rules.ShieldAt > 0 && Below(rules.ShieldAt))
            {
                state.ShieldRaised = true;
                state.ShieldLeft = state.ShieldFull = Math.Max(1u, max * (uint)rules.ShieldSize / 100u);
                put.RepairGWall(boss.GetID());
                put.Act_RaidBoss_GWallAppear(boss.GetID());
                Say(self, row.TeraType >= 0 ? RaidText.ShieldUp : RaidText.PlainShieldUp, boss);
                PcPlatform.PcTest.Probe("raid_shield_up");
            }
            for (int i = 0; i < rules.Extras.Length; i++)
            {
                var extra = rules.Extras[i];
                if ((state.ExtrasDone & 1 << i) != 0 || !Below(extra.Hp)) continue;
                state.ExtrasDone |= 1 << i;
                Run(self, boss, extra);
                PcPlatform.PcTest.Probe("raid_extra_" + extra.Act);
            }
            return true;
        }

        static void Run(Section self, BTL_POKEPARAM boss, in RaidTable.Extra extra)
        {
            var env = self.m_pBattleEnv;
            var all = self.m_pSectionContainer;
            switch (extra.Act)
            {
                case RaidTable.Act.ResetPlayers:
                {
                    Say(self, RaidText.ResetPlayers, boss);
                    var reset = new Section_FromEvent_RankReset.Description();
                    foreach (var bpp in Team(env)) reset.pokeID[reset.pokeCount++] = bpp.GetID();
                    if (reset.pokeCount != 0) all.GetSection_FromEvent_RankReset().Execute(new Section_FromEvent_RankReset.Result(), in reset);
                    break;
                }
                case RaidTable.Act.ResetBoss:
                {
                    Say(self, RaidText.ResetBoss, boss);
                    var ranks = new Section_RankFlat_Recover.Description { pokeID = boss.GetID() };
                    all.GetSection_RankFlat_Recover().Execute(new Section_RankFlat_Recover.Result(), in ranks);
                    var cure = new Section_CureSick.Description { pokeID = boss.GetID(), sick = WazaSickEx.POKEFULL_PLUS, targetPokeCount = 1, isStandardMessageDisable = true };
                    cure.targetPokeID[0] = boss.GetID();
                    all.GetSection_CureSick().Execute(new Section_CureSick.Result(), in cure);
                    break;
                }
                case RaidTable.Act.Drain:
                    Say(self, RaidBattle.Boss.TeraType >= 0 ? RaidText.DrainTera : RaidText.DrainFocus, boss);
                    self.m_pServerCmdPutter.IncBattleCount(BattleCounter.SideCounter.G_USE_COUNT, BtlSide.BTL_SIDE_2ND);
                    break;
                case RaidTable.Act.Move:
                {
                    Say(self, RaidText.ExtraMove, boss);
                    var move = (WazaNo)RaidBattle.Boss.ExtraMove;
                    var action = new PokeAction();
                    PokeAction.Clear(action);
                    action.bpp = boss;
                    action.clientID = (byte)BTL_CLIENT_ID.BTL_CLIENT_RAID_BOSS;
                    action.actionCategory = PokeActionCategory.Fight;
                    action.actionParam_Fight.waza = move;
                    action.actionParam_Fight.forbidGWaza = true;
                    action.actionParam_Fight.targetPos = calc.DecideWazaTargetAuto(self.m_pMainModule, env.GetPokeCon(), boss, move, false);
                    env.GetActionSerialNoManager().AssignSerialNo(action.actionDesc);
                    var order = new Section_CalcActionPriority.Description { pokeAction = action, dominantPriority = DominantPriority.RAIDBOSS_ANGRY_WAZA_ON_ANGRIED };
                    var priority = new Section_CalcActionPriority.Result();
                    all.GetSection_CalcActionPriority().Execute(priority, in order);
                    action.priority = priority.priority;
                    self.GetPokemonActionContainer().Add(in action);
                    break;
                }
            }
        }

        /// <summary>Shield's random extras (Section_RaidBoss_Reinforce, _ExtraAction_Add; entry_skip): not in a raid of ours.</summary>
        public static bool NoShieldExtras(Section self) => On(self);

        // ---- cheers ----

        /// <summary>Section_StoreActions, per client (from MegaBattle.OnStoreActions): the cheer each trainer chose, read by the host and checked there.</summary>
        public static void Store(MainModule main, SVCL_ACTION instructions, byte client)
        {
            if (!RaidBattle.Is(main) || client > 3) return;
            var chosen = Of(main).Cheer;
            chosen[client] = NoCheer;
            byte n = SVCL_ACTION.GetNumAction(instructions, client);
            for (byte i = 0; i < n; i++)
            {
                var p = SVCL_ACTION.Get(instructions, client, i);
                if (BTL_ACTION.GetAction(in p) == BtlAction.BTL_ACTION_CHEER) chosen[client] = p.gen_param <= 2 ? (int)p.gen_param : NoCheer;
            }
        }

        /// <summary>Section_Cheer.Execute (entry_skip): one of three effects for the whole team, a few times a raid.</summary>
        public static bool Cheer(Section self, in Section_Cheer.Description description)
        {
            if (!On(self)) return false;
            var env = self.m_pBattleEnv;
            byte client = (byte)description.cheerClientID;
            int kind = client < 4 ? Of(self.m_pMainModule).Cheer[client] : NoCheer;
            if (kind == NoCheer || CheersLeft(env, client) == 0) return true;               // (waiting, or a request the rules refuse)
            self.m_pServerCmdPutter.IncBattleCount(BattleCounter.ClientCounter.MEMBER_CHANGE_COUNT, (BTL_CLIENT_ID)client);
            var line = new StrParam();
            line.Setup(BtlStrType.BTL_STRTYPE_SET, (ushort)(RaidText.CheerAttack + kind));
            line.AddArg(client);
            self.m_pServerCmdPutter.Message(in line);
            var all = self.m_pSectionContainer;
            foreach (var bpp in Team(env))
            {
                if (kind == 2)
                {
                    var heal = new Section_RecoverHP.Description { userPokeID = PokeID.INVALID, targetPokeID = bpp.GetID(), isSkipFailCheckSP = true,
                        recoverHP = (ushort)(bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP) * RaidTable.CheerHealPercent / 100) };
                    all.GetSection_RecoverHP().Execute(new Section_RecoverHP.Result(), in heal);
                    if (bpp.GetPokeSick() != Pml.PokePara.Sick.NONE)
                    {
                        var cure = new Section_CureSick.Description { pokeID = PokeID.INVALID, sick = WazaSickEx.POKEFULL, targetPokeCount = 1 };
                        cure.targetPokeID[0] = bpp.GetID();
                        all.GetSection_CureSick().Execute(new Section_CureSick.Result(), in cure);
                    }
                    continue;
                }
                Rise(kind == 0 ? WazaRankEffect.ATTACK : WazaRankEffect.DEFENCE);
                Rise(kind == 0 ? WazaRankEffect.SP_ATTACK : WazaRankEffect.SP_DEFENCE);
                void Rise(WazaRankEffect stat)
                {
                    var up = new Section_RankEffect.Description { pTarget = bpp, atkPokeID = PokeID.INVALID, effect = stat, volume = RaidTable.CheerStages,
                        cause = RankEffectCause.CHEER, bMigawariThrew = true, fStdMsg = false, effectViewType = RankEffectViewType.DISABLE };
                    all.GetSection_RankEffect().Execute(new Section_RankEffect.Result(), in up);
                }
            }
            PcPlatform.PcTest.Probe("raid_cheer_" + kind);
            return true;
        }

        /// <summary>A computer partner's turn (BTL_CLIENT.buildActionParamFromAiResult_Fight, exit): a cheer when it is worth more than an attack. Heal when
        /// half of the team is low, defence while the shield is up and a partner is hurt, attack at the start and right after a reset.</summary>
        public static void PartnerAct(BTL_CLIENT self, ref BTL_ACTION_PARAM action, BTL_POKEPARAM user)
        {
            var main = self.m_mainModule;
            if (!RaidBattle.Is(main) || user == null || user.IsRaidBoss()) return;
            var env = self.m_pBattleEnv;
            byte client = self.m_myID;
            // (nothing but a move meant for a partner goes to one)
            var range = WAZADATA.GetWazaTarget((WazaNo)action.fight_waza);
            if (action.fight_targetPos < 4 && range != WazaTarget.TARGET_FRIEND_SELECT && range != WazaTarget.TARGET_FRIEND_USER_SELECT && range != WazaTarget.TARGET_USER)
                action.fight_targetPos = (byte)BtlPokePos.POS_RAID_BOSS;
            if (CheersLeft(env, client) == 0) return;
            int low = 0, alive = 0;
            foreach (var bpp in Team(env))
            {
                alive++;
                if (bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_HP) * 100 < bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP) * 45) low++;
            }
            // one trainer for each kind, so that three do not cheer alike in one turn; another steps in when the healer has none left
            int turn = (int)env.GetBattleCounter().Get(BattleCounter.UniqueCounter.BATTLE_TURN_COUNT);
            int kind = NoCheer;
            if (low >= 2 && client == Healer(env)) kind = 2;
            else if (turn % 4 == 0 && client == Attacker() && user.GetValue(BTL_POKEPARAM.ValueID.BPP_ATTACK_RANK) < 8) kind = 0;
            if (kind == NoCheer) return;
            BTL_ACTION.SetCheer(ref action);
            action.gen_param = (ulong)kind;
        }

        // ---- what would end a raid without a fight

        /// <summary>Waza.common_CalcFixDamageByDefenderHp (exit): Super Fang and its like take a share of the target's HP. A boss has many times its kind's
        /// HP; the share is of what it would have without that.</summary>
        public static ushort ShareOfHp(BTL_POKEPARAM target, ushort value) =>
            RaidBattle.Boss != null && target != null && target.IsRaidBoss() ? (ushort)Math.Max(1, value / Math.Max(1f, RaidBattle.Boss.HpFactor)) : value;

        /// <summary>Section_AddSickCheckFail.Execute (exit): Perish Song does not reach the boss.</summary>
        public static void NoPerish(Section self, Section_AddSickCheckFail.Result result, in Section_AddSickCheckFail.Description description)
        {
            if (description.sick == WazaSick.WAZASICK_HOROBINOUTA && description.target != null && description.target.IsRaidBoss() && On(self)) result.isFail = true;
        }

        /// <summary>Section_FromEvent_Kill.Execute (entry_skip): neither does Destiny Bond.</summary>
        public static bool NoBond(Section self, Section_FromEvent_Kill.Result result, in Section_FromEvent_Kill.Description description)
        {
            if (description.deadCause != DamageCause.MITIDURE || !On(self) || description.targetPokeID != TheBoss(self.m_pBattleEnv).GetID()) return false;
            result.isKilled = false;
            return true;
        }

        static int Attacker() { int c = 0; while (c < RaidSpec.Places && !RaidBattle.Computer(c)) c++; return c; }
        static int Healer(BattleEnv env)
        {
            for (int c = RaidSpec.Places - 1; c >= 0; c--)
                if (RaidBattle.Computer(c) && CheersLeft(env, (byte)c) > 0 && env.GetPokeCon().GetPartyData((byte)c).GetAliveMemberCount() > 0) return c;
            return -1;
        }

        static void Say(Section self, int line, BTL_POKEPARAM about)
        {
            var text = new StrParam();
            text.Setup(BtlStrType.BTL_STRTYPE_SET, (ushort)line);
            text.AddArg(about.GetID());
            self.m_pServerCmdPutter.Message(in text);
        }
    }
}
#endif
