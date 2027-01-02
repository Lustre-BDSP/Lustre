#if !SWITCH
// National Dex: the fight against a wild Terastallized Pokemon (TeraWild), after Scarlet and Violet: it stands in its crystal from the first moment, without a
// scene; while the crystal holds no ball catches it and no attack takes it below a quarter of its HP; at the end of a turn in which an attack brought it to that
// line, or that it ends there or below, the crystal breaks, and from then on it is an ordinary wild Pokemon that keeps its Tera type when caught.
// Every machine of a team battle puts the crystal on by itself (the type is in the Pokemon's own data). What the battle server decides reaches the others as
// commands the game has anyway: one permanent flag, an effect and a line of text.
using System;
using System.Runtime.CompilerServices;
using Dpr.Battle.Logic;
using PcPlatform;

namespace NatDex
{
    public static class TeraWildBattle
    {
        sealed class Wild { public int Type; public bool Reached; }      // Reached: an attack brought it down to the line this turn
        static readonly ConditionalWeakTable<BTL_POKEPARAM, Wild> s_wild = new();
        static readonly WeakReference<MainModule> s_battle = new(null);
        static int s_shards = -1;                           // the type of the one that was caught or beaten in this battle

        /// <summary>There is a wild Terastallized Pokemon in this battle, or was.</summary>
        internal static bool In(MainModule main) => main != null && s_battle.TryGetTarget(out var battle) && battle == main;
        internal static bool Is(BTL_POKEPARAM p) => p != null && s_wild.TryGetValue(p, out _);
        /// <summary>Its crystal still holds (on this copy of it).</summary>
        internal static bool Stands(BTL_POKEPARAM p) => Is(p) && !p.IsDead() && TeraCommands.ActiveType(p) >= 0;

        /// <summary>MainModule.setSrcPartyToBattleEnv (exit): a side's Pokemon are in one of the battle's two copies.</summary>
        public static void Joins(MainModule main, BattleEnv env, byte client)
        {
            var setup = main.m_setupParam;
            if (client == 0 && env == main.m_battleEnvForClient) { s_battle.SetTarget(null); s_shards = -1; }      // (a battle begins)
            if (setup == null || setup.competitor != BtlCompetitor.BTL_COMPETITOR_WILD || !TeraWild.On || RaidBattle.Is(main)
                || PokemonPosition.GetClientSide(main.m_rule, (BTL_CLIENT_ID)client) != BtlSide.BTL_SIDE_2ND) return;
            var party = env?.GetPokeCon()?.GetPartyData(client);
            for (byte i = 0; party != null && i < party.GetMemberCount(); i++)
            {
                var p = party.GetMemberData(i);
                int type = p == null ? -1 : TeraWild.Of(p.GetSrcData(), Udpr.Multiplayer.MpTeamBattle.InBattle);
                if (type < 0 || !TeraCommands.Stand(main, p, type)) continue;
                s_wild.Remove(p);
                s_wild.Add(p, new Wild { Type = type });
                s_battle.SetTarget(main);
                PcMegaSequence.PrewarmCrown(type, (int)p.GetHenshinMonsNo());
                PcTest.Probe("wild_tera_battle");
            }
        }

        // ---- the battle server's rules

        /// <summary>EventLauncher.Event_CheckKoraeru (entry), once for every hit: an attack stops at the line. Its own confusion, poison, weather, recoil, Perish
        /// Song and Destiny Bond do not.</summary>
        public static void Hit(BTL_POKEPARAM target, bool byMove, ref ushort damage)
        {
            if (!byMove || !Stands(target)) return;
            int hp = target.GetValue(BTL_POKEPARAM.ValueID.BPP_HP), max = target.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP), held = TeraWildRules.Held(hp, max, damage);
            // (it counts even if Leftovers lift it over the line again before the turn is over)
            if (hp - held <= TeraWildRules.Line(max) && s_wild.TryGetValue(target, out var wild)) wild.Reached = true;
            if (held == damage) return;
            damage = (ushort)held;
            PcTest.Probe("wild_tera_held");
        }

        /// <summary>Section_WazaExec_CheckWazaInvalid.checkNoEffect_Avoid_Ichigeki: the game's own refusal for a Pokemon that one-hit-KO moves do not work on.</summary>
        public static bool NoKnockOut(BTL_POKEPARAM target, bool game) => game || Stands(target);

        /// <summary>Section_TurnEnd.Execute (entry): after everything a turn's end does to HP.</summary>
        public static void TurnEnd(Section self)
        {
            var main = self.m_pMainModule;
            if (!In(main)) return;
            var front = new FrontPokeAccessor(main, self.m_pBattleEnv);
            while (front.GetNext(out BTL_POKEPARAM p))
            {
                if (!Stands(p) || !s_wild.TryGetValue(p, out var wild)
                    || !wild.Reached && p.GetValue(BTL_POKEPARAM.ValueID.BPP_HP) > TeraWildRules.Line(p.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP))) continue;
                var put = self.m_pServerCmdPutter;
                put.SetPermFlag(p, TeraCommands.Broken);
                put.EffectByPos(p, TeraWildLook.BreakEffect);
                put.Message_Set((ushort)RaidText.CrystalBroke, p.GetID());
                PcTest.Probe("wild_tera_broke");
            }
        }

        // ---- balls

        /// <summary>BTL_CLIENT.canUseBall (exit, m108): refused when it is chosen, so it costs neither the ball nor the turn.</summary>
        public static bool BallRefused(BTLV_STRPARAM why, BTL_POKEPARAM target)
        {
            if (!Stands(target)) return false;
            Nuzlocke.NzBattle.Refuse(why, RaidText.Word(RaidWords.CrystalHolds));
            PcTest.Probe("wild_tera_ball_refused");
            return true;
        }

        /// <summary>Section_UseItem_Core.useBall (m041): the machine that runs the battle looks again, for a ball another player's machine let through. The ball
        /// goes back to the bag.</summary>
        public static bool BallHeld(Section_UseItem_Core self, BTL_POKEPARAM user)
        {
            if (!In(self.m_pMainModule) || !Stands(self.decideBallTarget(out _, user))) return false;
            self.m_pServerCmdPutter.Message_Set((ushort)RaidText.CrystalHolds, 0);
            PcTest.Probe("wild_tera_ball_held");
            return true;
        }

        // ---- afterwards

        /// <summary>BTL_POKEPARAM.Clear_ForDead: it was beaten, by whatever.</summary>
        internal static void Fell(BTL_POKEPARAM p) { if (p != null && s_wild.TryGetValue(p, out var wild)) s_shards = wild.Type; }

        /// <summary>BTL_CLIENT.scProc_ACT_BallThrow, done (m261): somebody caught it.</summary>
        public static void Thrown(BTL_CLIENT client, int[] args, bool done)
        {
            if (done && args[3] != 0 && In(client.m_mainModule)) Fell(client.getPokeCon().GetFrontPokeDataConst((BtlPokePos)args[1]));
        }

        /// <summary>EncountTools.OnPostBattle (entry): the shards, each player's own machine for its player. Nothing after running away or a lost link.</summary>
        public static void AfterBattle(BATTLE_SETUP_PARAM setup)
        {
            int type = s_shards;
            s_shards = -1;
            s_battle.SetTarget(null);
            if (type >= 0 && setup != null && setup.result != BtlResult.BTL_RESULT_COMM_ERROR) TeraShards.WildWon(type);
        }
    }
}
#endif
