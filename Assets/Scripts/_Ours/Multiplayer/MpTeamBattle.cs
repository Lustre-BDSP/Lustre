#if !SWITCH
// Multiplayer team battles: the battle itself, on every machine of it. docs/MULTIPLAYER_SECURITY.md "Team battles"; backported from
// uDPRE's Team Up (PcTeamBattle), with one difference in the way it works, below.
//
// It is the game's own link battle with two people against two computer-run foes (BTL_MULTIMODE_PP_AA), but for a wild or Trainer
// battle: experience, the bag, catching, prize money and running work as in one's own battle. The people are clients 0 and 2 (ClientOf), the
// foes 1 and 3. The leader is client 0, which the game makes the server: their machine works the battle out.
//
// uDPRE lets the other machine work it out as well and compares; every value a person has of their own (badges, Pokedex, bag, friendship) must then be
// known on both sides, and the leader sends the results at the end. Here the other machines only show the battle (no check server, m260):
// what a person's Pokemon went through is what their own battle client was told by the battle's commands, and that is what is kept (Storing).
//
// A raid is the same with other numbers: the game's raid rule, up to four people as clients 0 to 3, computer partners in the places left, the boss client 4.
using System;
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Dpr.NetworkUtils;
using INL1;
using Pml;
using Pml.PokePara;
using SmartPoint.Components;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static partial class MpTeamBattle
    {
        public enum Step { None, Joining, Waiting, Loaded, Battle }
        const float RoomWait = 30f, RaidRoomWait = 60f;
        const int CommandLimit = 180;                  // seconds to choose: somebody who went away does not hold the others for ever

        static readonly int[] clients = { 0, 2 }, raiders = { 0, 1, 2, 3 };
        static int[] Clients => IsRaid ? raiders : clients;
        /// <summary>The fight being set up or fought is a raid.</summary>
        internal static bool IsRaid => fight != null && fight.Kind == MpTeam.FightKind.Raid;
        // (the game starts no raid over its own kind of local link, only over the other one; for this port's rooms the two are the same)
        static BtlCommMode Link => IsRaid ? BtlCommMode.BTL_COMM_WIFI : BtlCommMode.BTL_COMM_WIRELESS;
        /// <summary>The battle client of the i-th person (0: the leader).</summary>
        public static int ClientOf(int person) => Clients[person];
        /// <summary>The person a battle client is, or -1 (a foe).</summary>
        public static int PersonOf(int client) => fight == null ? -1 : Array.IndexOf(Clients, client) is var i && i < fight.People.Count ? i : -1;

        static Step step;
        static MpTeam.Fight fight;
        static SessionManager session;
        static BATTLE_SETUP_PARAM built;
        static bool roomStarted, readySent, failedIn;
        static float stepAt;
        static string lastResult = "";

        /// <summary>A team battle is being set up or fought.</summary>
        public static bool Active => step != Step.None;
        public static bool InBattle => step == Step.Battle;
        /// <summary>The foe is one Trainer, whose party was dealt out to both places.</summary>
        public static bool OneTrainer => step == Step.Battle && fight?.Spec != null && fight.Spec.Kind == MpTeam.FightKind.Trainer && fight.Spec.Trainer1 == fight.Spec.Trainer2;
        public static int Me => fight?.Me ?? 0;
        public static bool Leader => fight != null && fight.Leader;

        static void Log(string s) { UnityEngine.Debug.Log("[MpTeamBattle] " + s); }
        static void SetStep(Step s) { step = s; stepAt = Time.realtimeSinceStartup; }

        // ------------------------------------------------------------------ setting it up

        internal static void Start(MpTeam.Fight f)
        {
            if (step != Step.None) return;
            SmartPoint.AssetAssistant.Sequencer.update -= Update;
            SmartPoint.AssetAssistant.Sequencer.update += Update;
            fight = f;
            built = null;
            roomStarted = readySent = failedIn = false;
            SetStep(Step.Joining);
            if (f.Leader) StartRoom();
        }

        internal static void OnGo(MpTeam.Fight f) { if (f == fight && step == Step.Joining) StartRoom(); }

        // (as MpBattle.StartRoom, without the matching screens: the team is known)
        static void StartRoom()
        {
            if (roomStarted) return;
            roomStarted = true;
            try
            {
                session = new SessionManager();
                session.Init();
                session.OnReceiveData = _ => { };
                session.OnSessionEventCallback = OnSessionEvent;
                session.OnErrorSession = () => { Log("the room could not be made or joined"); failedIn = true; };
                var param = new Dpr.SubContents.MatchingParam();
                param.GameModeID = NetworkHelper.CreateBattleGameMode(MatchingType.Password, BattleModeID.Double, IlcaNetSessionNetworkType.Local);
                param.SessionMaxPlayerCount = (byte)fight.People.Count;
                param.netType = IlcaNetSessionNetworkType.Local;
                param.startMode = IlcaNetSessionGamingStartMode.Natural;
                param.password = fight.Code;
                session.StartSession(param);
            }
            catch (Exception e) { Log("room: " + e.GetType().Name + " " + e.Message); failedIn = true; }
        }

        // Whoever makes a room alone starts over every two seconds, three times, in case the others made one of their own meanwhile. The leader's
        // room is the only one here (the others look for it when it is up): no waiting.
        static void AloneIsRight()
        {
            var s = IlcaNetBase.netSetting;
            if (s == null) return;
            s.localRandomMatchmakeHostWaitTime = s.localRandomMatchmakeTimeUp = 0;
            s.localRandomMatchmakeHostWaitTimeMask = 0;
        }

        static void OnSessionEvent(SessionEventData e)
        {
            // (in the battle its own listener ends it as a link error; a raid goes on: MpRaidLeave)
            if (step == Step.Battle) return;
            if (e.eventType == SessionEventType.Leave_OtherPlayer || e.eventType == SessionEventType.GamingError || e.eventType == SessionEventType.Crash) failedIn = true;
        }

        static void Update(float dt)
        {
            try { Tick(); }
            catch (Exception e) { Log("update: " + e.GetType().Name + " " + e.Message); if (step != Step.None && step != Step.Battle) Fail(MpTeam.Why.Cancelled); }
        }

        static void Tick()
        {
            // (a step of the battle that threw half way through leaves nobody else's place behind)
            if (places.Count > 0 && Main != null) { Log("a step did not end"); while (places.Count > 0) LeavePlace(Main); }
            if (step == Step.None || step == Step.Battle) return;
            if (failedIn) { Fail(MpTeam.Why.Gone); return; }
            switch (step)
            {
                case Step.Joining:
                    if (fight.Leader && roomStarted) AloneIsRight();
                    if (roomStarted && NetworkManager.IsConnect && NetworkManager.SessionState == IlcaNetSessionState.SS_Gaming)
                    {
                        Log("in the room as station " + IlcaNetSession.ThisStationIndex());
                        if (fight.Leader && !readySent) { readySent = true; MpTeam.Ready(fight); }
                        SetStep(Step.Waiting);
                    }
                    else if (roomStarted && Time.realtimeSinceStartup - stepAt > Patience) Fail(MpTeam.Why.Timeout);
                    break;
                case Step.Waiting:
                    if (fight.Complete && NetworkManager.NowGamerNum >= fight.People.Count && Stations(out var stations))
                    {
                        built = Build(fight, stations);
                        SetStep(Step.Loaded);
                        MpTeam.Loaded(fight);
                    }
                    else if (Time.realtimeSinceStartup - stepAt > Patience)
                    {
                        Log("still missing: " + (fight.Spec == null ? "the foes " : "") + (fight.Complete ? "" : "a side ") + "in the room " + NetworkManager.NowGamerNum + " of " + fight.People.Count);
                        Fail(MpTeam.Why.Timeout);
                    }
                    break;
            }
        }

        static float Patience => IsRaid ? RaidRoomWait : RoomWait;

        // The room's station of every person: by the session slot the host gave the station, not by anything a player says.
        static bool Stations(out int[] stations)
        {
            stations = new int[fight.People.Count];
            for (int i = 0; i < stations.Length; i++)
            {
                stations[i] = -1;
                foreach (var s in MpRooms.Stations) if (s.Slot == fight.People[i]) stations[i] = s.Index;
                if (stations[i] < 0) return false;
            }
            return true;
        }

        static BATTLE_SETUP_PARAM Build(MpTeam.Fight f, int[] stations)
        {
            var spec = f.Spec;
            var place = new BTL_FIELD_SITUATION();
            Setup.BATTLE_SETUP_FIELD_SITUATION_Init(place);
            place.bgComponent.SetUpBgComponentData((ArenaID)spec.Arena);
            Dpr.EncountTools.SetWeather(place, (SYS_WEATHER)spec.Weather);

            var bsp = new BATTLE_SETUP_PARAM();
            PokeParty none = null;
            int me = ClientOf(f.Me);
            Setup.BATTLE_SETUP_Comm(bsp, in none, place, Link, (byte)me);
            bsp.rule = BtlRule.BTL_RULE_DOUBLE;
            bsp.multiMode = BtlMultiMode.BTL_MULTIMODE_PP_AA;
            bsp.competitor = spec.Kind == MpTeam.FightKind.Trainer ? BtlCompetitor.BTL_COMPETITOR_TRAINER : BtlCompetitor.BTL_COMPETITOR_WILD;
            for (int i = 0; i < bsp.stations.Length; i++) bsp.stations[i] = -1;

            // the people
            bool raid = spec.Kind == MpTeam.FightKind.Raid;
            var own = raid ? f.Sides[f.Me].ToParty() : PlayerWork.playerParty;
            Setup.player_balldeco(bsp, own);
            if (me != 0) (bsp.ballDecoDesc[0], bsp.ballDecoDesc[me]) = (bsp.ballDecoDesc[me], bsp.ballDecoDesc[0]);
            for (int i = 0; i < f.People.Count; i++)
            {
                int c = ClientOf(i);
                bsp.stations[c] = stations[i];
                bsp.playerStatus[c] = f.Sides[i].Status();
                bsp.party[c] = new PokeParty();
                bsp.party[c].CopyFrom(i == f.Me ? own : f.Sides[i].ToParty());
            }

            // the foes
            if (raid)
            {
                NatDex.RaidBattle.Fill(bsp, spec.Raid);
                // (a wild Pokemon that stands there, no balls during the battle: as alone)
                bsp.btl_status_flag |= (uint)(BTL_STATUS_FLAG.BTL_STATUS_FLAG_SYMBOL | BTL_STATUS_FLAG.BTL_STATUS_FLAG_CANT_USE_BALL);
            }
            else for (int i = 0; i < spec.Foes.Length; i++)
            {
                int c = 1 + 2 * i;
                if (spec.Kind == MpTeam.FightKind.Trainer) Setup.normalTrainer(bsp, (BTL_CLIENT_ID)c, (Dpr.Trainer.TrainerID)(i == 0 ? spec.Trainer1 : spec.Trainer2));
                bsp.party[c] = new PokeParty();
                foreach (var p in spec.Foes[i]) bsp.party[c].AddMember(p);
            }
            if (spec.Kind == MpTeam.FightKind.Trainer && spec.Trainer1 == spec.Trainer2)
            {
                // one Trainer as two: the party was dealt out in turn, so what belongs to its places goes the same way; the items are there once
                Deal(bsp.partyDesc[1].pokeDesc, bsp.partyDesc[3].pokeDesc);
                Deal(bsp.ballDecoDesc[1], bsp.ballDecoDesc[3]);
                for (int i = 0; i < BSP_TRAINER_DATA.USE_ITEM_MAX; i++) bsp.tr_data[3].mCore.use_item[i] = 0;
            }

            bsp.btlEffComponent.SetUpBattleEffectComponentData((BattleSetupEffectId)spec.Effect, (EffectBattleID)spec.EffectBattle, 0, f.Leader ? PlayerWork.battleSetupParam.btlEffComponent.soundEventName : raid ? Music(spec) : null);
            bsp.btl_status_flag |= spec.StatusFlags;
            if (!raid) bsp.wildPokeAiBitFlag = spec.WildAi;
            Setup.setBoxFull(bsp);
            Setup.BATTLE_PARAM_SetTimeLimit(bsp, 0, 0, (uint)(raid ? ChoiceTime : CommandLimit));

            Dpr.Battle.Logic.Net.Client.SetupNetworkCb();
            int At(int i) => i < stations.Length ? stations[i] : -1;
            Dpr.Battle.Logic.Net.Client.RegisterSetupStationIndices(At(0), At(1), At(2), At(3));
            return bsp;
        }

        // (some legendary Pokemon have music of their own; the game knows it by the Pokemon)
        static string Music(MpTeamSpec spec)
        {
            var arena = (ArenaID)spec.Arena;
            FieldManager.Instance.GetLegendPokeEncountInfo(spec.Raid.Found, out _, ref arena, out string bgm, out _);
            return bgm;
        }

        // (both arrays hold the same trainer's list a0 a1 a2 ...: the first keeps a0 a2 a4, the other a1 a3 a5)
        static void Deal<T>(T[] one, T[] two)
        {
            var a = (T[])one.Clone(); var b = (T[])two.Clone();
            int half = (a.Length + 1) / 2;
            for (int i = 0; i < a.Length; i++)
            {
                one[i] = i < half ? a[i * 2] : a[(i - half) * 2 + 1];
                two[i] = i < a.Length - half ? b[i * 2 + 1] : b[(i - (a.Length - half)) * 2];
            }
        }

        internal static void OnBegin(MpTeam.Fight f)
        {
            if (f != fight || step != Step.Loaded || built == null) return;
            var old = PlayerWork.battleSetupParam;
            PlayerWork.instance._battleSetupParam = built;
            old.Clear();
            built = null;
            ForgetTurns();
            ForgetLeft();
            SetStep(Step.Battle);
            Log("the battle starts: person " + f.Me + " of " + f.People.Count);
            if (IsRaid)
            {
                NatDex.RaidBattle.Take(f.Spec.Raid);
                NatDex.RaidBattle.Note(f.Spec.Raid, string.Join(", ", Array.ConvertAll(f.Sides, s => (int)s.Party[0].GetMonsNo() + " Lv " + s.Party[0].GetLevel())));
            }
            MpTeamField.Begin(f);
        }

        /// <summary>While the opening scene is chosen and its places are set, the battle passes for one without a link: the wild Pokemon stand there, or the foes'
        /// Trainers come in, and both people throw. (A link battle's opening shows two Trainers facing each other.)</summary>
        internal static void Opening(MainModule main, bool alone)
        {
            if (step != Step.Battle || main?.m_setupParam == null) return;
            Main = main;
            main.m_setupParam.commMode = alone ? BtlCommMode.BTL_COMM_NONE : Link;
        }

        // ------------------------------------------------------------------ the end

        static void Fail(MpTeam.Why why)
        {
            var f = fight;
            Log("failed at " + step + ": " + why);
            if (MpTeam.Current == f) MpTeam.Stop(why);
            MpTeamField.OnStopped(f, why);
        }

        internal static bool Battling(MpTeam.Fight f) => f == fight && step == Step.Battle;

        /// <summary>The fight is off before it began.</summary>
        internal static void Abort(MpTeam.Fight f)
        {
            if (f != fight || step == Step.None || step == Step.Battle) return;
            built?.Clear();
            built = null;
            Leave("stopped");
        }

        static void Leave(string result)
        {
            Dpr.Battle.Logic.Net.Client.ReleaseNetworkCb();
            try { session?.Destroy(); } catch (Exception e) { Log("session: " + e.GetType().Name); }
            try { NetworkManager.FinishSession(); } catch (Exception e) { Log("finish: " + e.GetType().Name); }
            session = null;
            ForgetTurns();
            fight = null;
            step = Step.None;
            lastResult = result;
            Log("left: " + result);
        }

        /// <summary>EvDataManager.UpdateStart: the field is back.</summary>
        public static void Returned()
        {
            if (step != Step.Battle) return;
            MpTeam.Done();
            Leave("battled, " + Outcome);
        }

        public static string LastResult => lastResult;
        public static string Describe() => "step " + step + " last " + lastResult;
    }
}
#endif
