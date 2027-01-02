#if !SWITCH
// Multiplayer team battles: what belongs to one person while the battle runs. (MpTeamBattle: how the battle works.)
//
// The game's battle knows one player per machine, and its server asks "is this mine?" to decide who gets experience, whose badges
// make a Pokemon obey, whose Pokedex helps a ball and whose bag an item leaves. Here one machine works the battle out for several people: for the
// steps where that question matters it stands in the place of the person concerned (Enter / Leave around the step) - by what that
// person's Side said - so the game's own rules answer it for everybody. Nothing changes hands outside such a step.
using System;
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Pml;
using Pml.PokePara;

namespace Udpr.Multiplayer
{
    public static partial class MpTeamBattle
    {
        // ------------------------------------------------------------------ in somebody's place (the leader's machine)

        struct Place { public byte Client; public MyStatus Status; public byte Follow, Capture, Exp; public bool Reduce; public MpTeamSide Before; }
        static readonly Stack<Place> places = new Stack<Place>();
        /// <summary>The person whose place the battle's server stands in now; null: this machine's own.</summary>
        static MpTeamSide subject;

        static void Enter(MainModule main, int client)
        {
            Main = main;
            var bsp = main.m_setupParam;
            places.Push(new Place { Client = main.m_myClientID, Status = main.m_playerStatus, Follow = bsp.maxFollowPokeLevel, Capture = bsp.captureLevelCap,
                Exp = bsp.expLevelCap, Reduce = bsp.reduceHighLevelCaptureRate, Before = subject });
            int person = PersonOf(client);
            if (person < 0 || client == main.m_myClientID) return;                   // (a foe's step: as it is)
            if (person == fight.Me) { subject = null; Own(main); return; }
            var side = fight.Sides[person];
            subject = side;
            main.m_myClientID = (byte)client;
            main.m_playerStatus = bsp.playerStatus[client];
            bsp.maxFollowPokeLevel = side.FollowLevel; bsp.captureLevelCap = side.CaptureCap; bsp.expLevelCap = side.ExpCap; bsp.reduceHighLevelCaptureRate = side.ReduceHighLevel;
        }

        // (back to this machine's own values inside another's step: they are the oldest on the stack)
        static void Own(MainModule main) { Place first = default; foreach (var p in places) first = p; Put(main, first); }

        static void Put(MainModule main, Place p)
        {
            var bsp = main.m_setupParam;
            main.m_myClientID = p.Client; main.m_playerStatus = p.Status;
            bsp.maxFollowPokeLevel = p.Follow; bsp.captureLevelCap = p.Capture; bsp.expLevelCap = p.Exp; bsp.reduceHighLevelCaptureRate = p.Reduce;
        }

        static void LeavePlace(MainModule main)
        {
            if (places.Count == 0) return;
            var p = places.Pop();
            Put(main, p);
            subject = p.Before;
        }

        /// <summary>The running battle, from the step that last asked.</summary>
        static MainModule Main;

        static bool Works => step == Step.Battle && fight != null && fight.Leader;

        /// <summary>A step for one Pokemon (an item used, a move tried, running away): before ...</summary>
        internal static void StepBegins(Section section, BTL_POKEPARAM poke)
        {
            if (Works) Enter(section.GetMainModule(), poke == null ? -1 : MainModule.PokeIDtoClientID(poke.GetID()));
        }

        /// <summary>... and after.</summary>
        internal static void StepEnds(Section section) { if (Works) LeavePlace(section.GetMainModule()); }

        internal static bool Caught(int species, ref bool result) { if (subject == null) return false; result = subject.HasCaught(species); return true; }
        internal static bool CaughtCount(ref uint result) { if (subject == null) return false; result = subject.DexCaught; return true; }
        internal static bool Charm(ushort item, ref bool result)
        {
            if (subject == null || item != (ushort)ItemNo.HOKAKUOMAMORI) return false;
            result = subject.CatchCharm;
            return true;
        }
        /// <summary>The save's own counters (records, Pokedex) are this player's: nothing of another's step goes there.</summary>
        internal static bool NotMine => subject != null;

        /// <summary>The level cap of the "level cap" option: this player's (own; -1: none), or that of the person whose step it is.</summary>
        public static int BadgeCap(int own) => subject == null ? own : subject.BadgeCap == 0 ? -1 : subject.BadgeCap;
        /// <summary>The cap of a Nuzlocke run of the person whose step it is. False: it is this player's.</summary>
        public static bool RunCap(out int cap) { cap = subject?.RunCap ?? 0; return subject != null; }

        /// <summary>"Every ball catches" of a Nuzlocke run: that of the person who throws.</summary>
        public static bool SureCatch(bool own) => subject == null ? own : subject.SureCatch;

        /// <summary>The whole party gets experience: the option of the person whose Pokemon get it.</summary>
        public static bool ExpShare(bool own) => subject == null ? own : subject.ExpShare;

        /// <summary>A person's Key Stone (Z-Power Ring), as it came with their side: every machine answers alike.</summary>
        public static bool Gear(byte client, bool zRing)
        {
            int p = PersonOf(client);
            return p < 0 || (zRing ? fight.Sides[p].ZRing : fight.Sides[p].KeyStone);
        }

        /// <summary>Terastallization in this battle: somebody chose it, and everybody's game has the files to show it.</summary>
        public static bool Tera => step == Step.Battle && MpTeamData.TeraFor(fight.Sides);

        /// <summary>The person whose game keeps the others from it (-1: nobody, or nobody chose it).</summary>
        public static int TeraLacking => step == Step.Battle && Array.Exists(fight.Sides, s => s.Tera != 0) ? Array.FindIndex(fight.Sides, s => !s.TeraFiles) : -1;

        /// <summary>A person's choice of it, as it came with their side (0: off, or not a person).</summary>
        public static int TeraOf(byte client) => PersonOf(client) is var p && p >= 0 ? fight.Sides[p].Tera : 0;

        /// <summary>The battle on the machine that only shows it (null: not shown yet).</summary>
        internal static MainModule Shown => OnlyShows ? Main : null;

        // ------------------------------------------------------------------ experience

        static readonly List<byte> fallen = new List<byte>();
        static bool sharing;

        /// <summary>Section_CheckExpGet, before: who fell since the last time.</summary>
        internal static void ExpBegins(Section section)
        {
            if (!Works || sharing) return;
            fallen.Clear();
            musicPut = false;
            Main = section.GetMainModule();
            if (IsRaid) return;                                                      // (copies fight in a raid: nothing they learn is kept)
            var dead = section.GetBattleEnv().GetDeadRec();
            byte n = dead.GetCount(0);
            for (byte i = 0; i < n; i++) if (!dead.GetExpCheckedFlag(0, i)) fallen.Add(i);
        }

        /// <summary>... after: the game gave the experience to one person's Pokemon; the same step again for each of the others.</summary>
        internal static void ExpEnds(Section_CheckExpGet section, Section_CheckExpGet.Result result, in Section_CheckExpGet.Description description)
        {
            if (!Works || sharing || fallen.Count == 0) return;
            sharing = true;
            try
            {
                var main = section.GetMainModule();
                int had = main.m_myClientID;
                var turn = section.GetBattleEnv().GetDeadRec().m_data.turnRecord[0];
                for (int i = 0; i < fight.People.Count; i++)
                {
                    if (ClientOf(i) == had) continue;
                    foreach (byte f in fallen) turn.fExpChecked[f] = false;
                    var r = new Section_CheckExpGet.Result();
                    Enter(main, ClientOf(i));
                    try { section.Execute(r, in description); }
                    finally { LeavePlace(main); }
                    result.isExpGet |= r.isExpGet;
                }
            }
            finally { sharing = false; }
        }

        static bool musicPut;
        /// <summary>The victory music starts once, not once a person.</summary>
        internal static bool MusicPlays() { if (step != Step.Battle) return false; bool had = musicPut; musicPut = true; return had; }

        /// <summary>BTL_CLIENT, the experience screen: nothing to show when none of this player's Pokemon got any (it was a partner's).</summary>
        internal static bool NoExpHere(BTL_CLIENT client)
        {
            if (step != Step.Battle) return false;
            Doubles(client.m_mainModule, client.m_pBattleEnv);
            foreach (var p in client.m_viewExpGetDesc.pokeDesc)
                if (p.exp != 0 || p.effort_hp != 0 || p.effort_pow != 0 || p.effort_def != 0 || p.effort_sp_pow != 0 || p.effort_sp_def != 0 || p.effort_agi != 0) return false;
            return true;
        }

        /// <summary>BTL_CLIENT.updatePokeParamByLevelUp, after: the machine that works the battle out has to know the moves learnt here.</summary>
        internal static void LevelledUp(BTL_CLIENT client, in BattleViewBase.ExpGetResult result)
        {
            if (!OnlyShows) return;
            var party = client.getPokeCon().GetPartyData(client.m_myID);
            for (byte i = 0; i < party.GetMemberCount(); i++)
            {
                if (!result.isLevelUpOccurred[i]) continue;
                var p = party.GetMemberData(i).GetSrcData();
                var moves = new ushort[4];
                for (byte m = 0; m < 4; m++) moves[m] = (ushort)p.GetWazaNo(m);
                MpTeam.Learnt((byte)(party.GetMemberData(i).GetID() - MainModule.GetClientBasePokeID(client.m_myID)), moves);
            }
        }

        /// <summary>(the leader) ... and there: only moves the Pokemon has, or learns by its level.</summary>
        internal static void OnLearnt(int person, byte member, ushort[] moves)
        {
            var main = Main;
            if (!Works || main == null || person <= 0 || person >= fight.People.Count) return;
            byte id = (byte)(MainModule.GetClientBasePokeID((byte)ClientOf(person)) + member);
            var server = main.m_battleEnvForServer.GetPokeCon().GetPokeParam(id);
            var shown = main.m_battleEnvForClient.GetPokeCon().GetPokeParam(id);
            if (server == null || shown == null) return;
            var p = server.GetSrcData();
            var learns = Pml.Personal.PersonalSystem.GetWazaOboeData(p.GetMonsNo(), p.GetFormNo());
            int level = Math.Max((int)p.GetLevel(), server.GetValue(BTL_POKEPARAM.ValueID.BPP_LEVEL));
            bool changed = false;
            for (int i = 0; i < 4; i++)
            {
                if (moves[i] == (ushort)p.GetWazaNo((byte)i)) continue;
                bool may = moves[i] != 0 && p.HaveWaza((WazaNo)moves[i]);
                for (int k = 0; !may && moves[i] != 0 && learns != null && k + 1 < learns.ar.Length; k += 2) may = learns.ar[k] <= level && learns.ar[k + 1] == moves[i];
                if (!may) { Log("a learnt move refused: " + moves[i] + " for " + p.GetMonsNo()); return; }
                changed = true;
            }
            if (!changed) return;
            for (byte i = 0; i < 4; i++)
                if (moves[i] != (ushort)p.GetWazaNo(i)) { p.SetWaza(i, (WazaNo)moves[i]); shown.GetSrcData().SetWaza(i, (WazaNo)moves[i]); }
            shown.ReflectByPP();
            shown.WAZA_Copy(server);
            Log("learnt moves of person " + person + ", Pokemon " + member);
        }

        // ------------------------------------------------------------------ items

        static readonly Dictionary<ushort, int> reserved = new Dictionary<ushort, int>();
        static ushort raidBall;                       // (a raid) the ball this player threw at the end

        /// <summary>MainModule.DecrementPlayerItem: true = answered here. On the leader's machine another's item leaves that person's bag; on that
        /// person's machine what they chose to use is remembered, as nothing else can be taken from the bag later.</summary>
        internal static bool TakeItem(MainModule main, byte client, ushort item, ref bool result)
        {
            if (step != Step.Battle) return false;
            if (subject != null)
            {
                result = calc.ITEM_GetParam(item, Pml.Item.ItemData.PrmID.USE_SPEND) != 1;
                if (result) MpTeam.Used(PersonOf(client), item);
                return true;
            }
            if (IsRaid) { if (client == main.m_myClientID) raidBall = item; return false; }          // (the ball of the catch: every machine takes its own player's)
            if (OnlyShows) reserved[item] = reserved.TryGetValue(item, out int n) ? n + 1 : 1;
            return false;
        }

        internal static void OnUsed(ushort item)
        {
            if (!OnlyShows || !reserved.TryGetValue(item, out int n) || n < 1) { Log("used item " + item + ": not chosen here"); return; }
            reserved[item] = n - 1;
            ItemWork.SubItem(item, 1);
        }

        // ------------------------------------------------------------------ catching

        /// <summary>The wild Pokemon a ball of this client goes to: the one opposite, or the other when that one is down. Null: none.</summary>
        static BTL_POKEPARAM Opposite(MainModule main, BattleEnv env, int client)
        {
            BTL_POKEPARAM other = null;
            int first = 1 + 2 * (Math.Max(0, PersonOf(client)) % 2);
            var front = new FrontPokeAccessor(main, env);
            while (front.GetNext(out BTL_POKEPARAM p))
            {
                int c = MainModule.PokeIDtoClientID(p.GetID());
                if (PersonOf(c) >= 0 || !p.IsFightEnable()) continue;
                if (c == first) return p;
                other = other ?? p;
            }
            return other;
        }

        internal static BTL_POKEPARAM BallTarget(BTL_CLIENT client, BTL_POKEPARAM game) =>
            step == Step.Battle && !IsRaid ? Opposite(client.m_mainModule, client.m_pBattleEnv, client.m_myID) : game;

        internal static bool BallTargetHides(BTL_CLIENT client, bool game)
        {
            if (step != Step.Battle || IsRaid || client.m_mainModule.GetCompetitor(true) != BtlCompetitor.BTL_COMPETITOR_WILD) return game;
            var p = Opposite(client.m_mainModule, client.m_pBattleEnv, client.m_myID);
            return p != null && p.IsWazaHide();
        }

        internal static BTL_POKEPARAM BallTarget(Section section, ref BtlPokePos pos, BTL_POKEPARAM user, BTL_POKEPARAM game)
        {
            if (!Works || IsRaid || user == null) return game;
            var p = Opposite(section.GetMainModule(), section.GetBattleEnv(), MainModule.PokeIDtoClientID(user.GetID()));
            if (p == null) return game;
            pos = section.GetMainModule().PokeIDtoPokePos(section.GetBattleEnv().GetPokeCon(), p.GetID());
            return p;
        }

        /// <summary>BTL_CLIENT.scProc_ACT_BallThrow, done: a Pokemon this player's ball caught is kept for after the battle (each player's own
        /// machine does it: it needs no message, and a lost link later does not lose it).</summary>
        internal static void BallThrown(BTL_CLIENT client, int[] args, bool done)
        {
            if (step != Step.Battle || !done || args[3] == 0) return;
            var main = client.m_mainModule;
            if (client.m_myID != main.m_myClientID) return;
            var user = client.getPokeCon().GetFrontPokeDataConst((BtlPokePos)args[0]);
            var target = client.getPokeCon().GetFrontPokeDataConst((BtlPokePos)args[1]);
            int person = user == null || target == null ? -1 : PersonOf(MainModule.PokeIDtoClientID(user.GetID()));
            if (person < 0) return;
            target.SetCaptureBallID((ushort)args[6]);
            target.ReflectToPP(true);
            catches[person].Add(new PokemonParam(target.GetSrcData()));
            Log("person " + person + " caught " + (MonsNo)target.GetMonsNo());
            if (person != Me) return;
            Cheats.TrainerCaptureCheat.Store(main.m_setupParam, target);
            main.RECORDDATA_Inc(DPData.RECORD_ID.RECID_CAPTURE_POKE);
        }

        static readonly List<PokemonParam>[] catches = { new List<PokemonParam>(), new List<PokemonParam>(), new List<PokemonParam>(), new List<PokemonParam>() };
        /// <summary>What a person caught in this battle (as they saw it).</summary>
        public static List<PokemonParam> OwnCatches => step == Step.Battle ? catches[Me] : new List<PokemonParam>();
        public static List<PokemonParam> OthersCatches
        {
            get { var l = new List<PokemonParam>(); if (step == Step.Battle) for (int i = 0; i < catches.Length; i++) if (i != Me) l.AddRange(catches[i]); return l; }
        }

        /// <summary>No room for one more (what was caught in this battle counts).</summary>
        internal static bool NoRoom(BTL_CLIENT client) => step == Step.Battle && !Cheats.TrainerCaptureCheat.HasCapacity(client.m_mainModule.m_setupParam);

        // ------------------------------------------------------------------ friendship and money

        /// <summary>MainModule.IsFriendshipActive: for every person's Pokemon, not only the first one's.</summary>
        internal static bool Friendship(MainModule main, BTL_POKEPARAM p, bool game)
        {
            if (game || step != Step.Battle || Lumi.LumiMode.On || PersonOf(MainModule.PokeIDtoClientID(p.GetID())) <= 0) return game;
            return !p.IsGMode();
        }

        /// <summary>calc.CalcWinMoney: a Trainer whose party was dealt out pays once, as for the whole party; nothing for one this player had beaten before.</summary>
        internal static uint Prize(BATTLE_SETUP_PARAM bsp, uint game)
        {
            if (step != Step.Battle || fight?.Spec == null || fight.Spec.Kind != MpTeam.FightKind.Trainer) return game;
            uint Of(int c) => !fight.Leader && TrainerWork.GetWinFlag(bsp.tr_data[c].GetTrainerID()) ? 0 : calc.calcWinMoney_Sub(in bsp.tr_data[c], in bsp.party[c]);
            if (fight.Spec.Trainer1 != fight.Spec.Trainer2) return Of(1) + Of(3);
            return Of(bsp.party[1].GetMemberCount() > bsp.party[3].GetMemberCount() ? 1 : 3);
        }

        /// <summary>calc.CalcLoseMoney looks at party 0: on this machine that is the leader's.</summary>
        internal static uint Lost(BATTLE_SETUP_PARAM bsp, uint game)
        {
            if (!OnlyShows) return game;
            uint level = 0;
            var party = bsp.party[ClientOf(Me)];
            for (uint i = 0; i < party.GetMemberCount(); i++) level = Math.Max(level, party.GetMemberPointerConst(i).GetLevel());
            return calc.CalcPenaltyMoney(level);
        }

        /// <summary>On a machine that only shows the battle: an Amulet Coin (Luck Incense) of this player's own Pokemon doubles their prize money. (The game
        /// notes it where the battle is worked out, for that machine's player.)</summary>
        static void Doubles(MainModule main, BattleEnv env)
        {
            if (!OnlyShows) return;
            var front = new FrontPokeAccessor(main, env);
            while (front.GetNext(out BTL_POKEPARAM p))
                if (MainModule.PokeIDtoClientID(p.GetID()) == ClientOf(Me) && (p.GetItem() == (ushort)ItemNo.OMAMORIKOBAN || p.GetItem() == (ushort)ItemNo.KOUUNNOOKOU))
                    main.SetMoneyDblUp(MoneyDblUpCause.MONEY_DBLUP_STD);
        }

        static void ForgetTurns() { Main = null; musicPut = false; foreach (var c in catches) c.Clear(); places.Clear(); subject = null; fallen.Clear(); sharing = false; reserved.Clear(); raidBall = 0; }
    }
}
#endif
