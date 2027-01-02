#if !SWITCH
// Raids with other players: somebody goes away in the middle, or does not answer any more. (MpTeamBattle: how the battle works.)
// docs/MULTIPLAYER_SECURITY.md "Raids".
//
// The game made a computer-run client for every person of a raid ("dummy client") and the step that puts it in the place of one who left, and never called
// it. Here it is called: the machine that works the battle out takes that client, hands it the request that is still open, and the raid goes on. Nobody needs
// a message for it: every machine sees the station leave the room. If it is the starter who left there is no battle any more: the link is lost for everybody.
//
// Three waits, so that nobody holds the others up:
//   a choice       ChoiceTime, then the game chooses a move for that turn. Twice in a row, and it does so after AwayTime until something is pressed again.
//   an answer      everybody else is ready and nothing has come from a machine for AnswerTime: the starter takes it out of the room.
//   the next step  nothing has come from the starter's machine for StepTime: the link counts as lost.
using System;
using Dpr.Battle.Logic;
using Dpr.NetworkUtils;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static partial class MpTeamBattle
    {
        internal const int ChoiceTime = 59;                                          // (at 60 the game would announce "60 seconds left" at the start of every turn)
        const int AwayTime = 5;
        const float AnswerTime = 90f, StepTime = 240f;

        static readonly bool[] left = new bool[NatDex.RaidSpec.Places];
        /// <summary>This person of the raid went away: the computer plays for them.</summary>
        public static bool HasLeft(int client) => IsRaid && step == Step.Battle && client >= 0 && client < left.Length && left[client];

        static void ForgetLeft() { Array.Clear(left, 0, left.Length); since = -1f; asked = 0; missed = 0; forced = won = false; }

        // ------------------------------------------------------------------ who goes

        /// <summary>Net.Client.OnSessionEvent (entry_skip): one of the people of a raid left the room. True: the raid goes on without them.</summary>
        internal static bool Left(Dpr.Battle.Logic.Net.Client net, SessionEventData e) =>
            step == Step.Battle && IsRaid && e.eventType == SessionEventType.Leave_OtherPlayer && Without(net, e.stationIndex);

        /// <summary>Net.Client.OnReceivePacket_Signal (entry_skip): "I leave the battle" is about the one who says it.</summary>
        internal static bool Signal(Dpr.Battle.Logic.Net.Client net, byte what, int station) =>
            step == Step.Battle && IsRaid && what == 2 && Without(net, station);

        static bool Without(Dpr.Battle.Logic.Net.Client net, int station)
        {
            var stations = net.m_pSetupParam?.stations;
            int c = stations == null || station < 0 ? -1 : Array.IndexOf(stations, station);
            if (c < 0) return true;                                                  // (known already)
            // (without the starter there is no battle, and before everybody has found each other there is none yet)
            if (c == 0 || c == ClientOf(Me) || PersonOf(c) < 0 || !net.IsDeterminedServer()) return false;
            left[c] = true;
            stations[c] = -1;
            net.m_serverVesions.RemoveByStationIndex(station);
            net.m_uPtrClientCommand[c].Initialize();
            net.sendToClientReq[c].Clear();
            Log("person " + PersonOf(c) + " left, the raid goes on");
            PcPlatform.PcTest.Probe("raid_left_" + c);
            MpTeamField.Gone(fight.Sides[PersonOf(c)].Name);
            return true;
        }

        /// <summary>A packet of the battle from another station than the one it speaks for.</summary>
        internal static bool Foreign(Dpr.Battle.Logic.Net.Client net, int client, int station)
        {
            if (step != Step.Battle) return false;
            var stations = net.m_pSetupParam?.stations;
            if (stations != null && client >= 0 && client < stations.Length && stations[client] == station) return false;
            if (foreign++ < 5) Log("a packet for client " + client + " from station " + station + ": dropped");
            return true;
        }
        static int foreign;

        // ------------------------------------------------------------------ on the machine that works the battle out

        static float since = -1f; static long asked;          // the wait for an answer: since when, and which one by whom

        /// <summary>MainModule.watchRemoteClientCommunication (entry), before every step of the battle's server.</summary>
        internal static void WatchClients(MainModule main)
        {
            if (!Works || !IsRaid) return;
            Main = main;
            for (int i = 1; i < fight.People.Count; i++)
                if (left[ClientOf(i)] && main.m_dummyClient[ClientOf(i)] != null) TakeOver(main, ClientOf(i));
            Away(main);

            // who has not answered while everybody else has
            var net = main.m_iPtrNetClient;
            long open = 0;
            for (int i = 0; i < fight.People.Count; i++)
                if (!left[ClientOf(i)] && !Answered(net, ClientOf(i))) open |= 1L << i;
            long now = ((long)Dpr.Battle.Logic.Net.Client.s_battleCmdSeqNo << 8) | open;
            if (open == 0 || (open & 1) != 0 || now != asked) { asked = now; since = Time.realtimeSinceStartup; return; }
            if (Time.realtimeSinceStartup - since < AnswerTime) return;
            since += 5f;                                                             // (asked again if the room is busy)
            for (int i = 1; i < fight.People.Count; i++)
            {
                if ((open & 1L << i) == 0) continue;
                int station = main.m_setupParam.stations[ClientOf(i)];
                foreach (var s in MpRooms.Stations)
                    if (s.Index == station) { Log("no answer from person " + i + ": out of the room"); MpRooms.Kick(s.ConstantId); return; }
            }
        }

        static bool Answered(Dpr.Battle.Logic.Net.Client net, int client)
        {
            var work = net.m_uPtrClientCommand[client];
            return work.IsValid() && work.cmdSeqNo == Dpr.Battle.Logic.Net.Client.s_battleCmdSeqNo;
        }

        static void TakeOver(MainModule main, int client)
        {
            var before = main.m_server.m_clientData[client].adapter;
            main.launchDammyClient((BTL_CLIENT_ID)client);
            var now = main.m_client[client].GetAdapter();
            // what the server has asked and not been answered goes to the new one; an answer it already took stands
            now.m_sendData.CopyFrom(before.m_sendData);
            now.m_returnData.CopyFrom(before.m_returnData);
            now.m_processingRequest = before.m_processingRequest;
            bool open = before.m_state is Adapter.State.kCmdRecieved or Adapter.State.kWaitSendToClient or Adapter.State.kWaitRecvFromClient;
            now.m_state = open ? Adapter.State.kCmdRecieved : before.m_state;
            now.m_isRetDataPrepared = !open;
            main.m_server.AttachAdapter((BTL_CLIENT_ID)client, now);
            Log("the computer plays for client " + client + (open ? ", from the open request " + now.m_processingRequest : ""));
        }

        // ------------------------------------------------------------------ on the others

        /// <summary>MainModule.watchRemoteServerLoss, every step of a machine that only shows the battle.</summary>
        internal static void WatchServer(MainModule main)
        {
            if (step != Step.Battle || !IsRaid || !OnlyShows) return;
            Main = main;
            Away(main);
            var net = main.m_iPtrNetClient;
            var own = main.m_client[main.m_myClientID];
            long now = (long)net.m_uPtrServerCommand.cmdSeqNo;
            if (own == null || !own.IsWaitingAdapterCommand() || now != asked || since < 0f) { asked = now; since = Time.realtimeSinceStartup; return; }
            if (Time.realtimeSinceStartup - since < StepTime || net.HasErrorOccured()) return;
            Log("nothing from the starter for " + StepTime + " s");
            net.NotifyNetworkError(Dpr.Battle.Logic.Net.Client.ErrorKind.Timeout);
        }

        // ------------------------------------------------------------------ this player's own choice

        static int missed; static bool forced;

        // (the game sets m_fForceQuitSelAct when the time to choose is over, and takes it back when the next choice begins)
        static void Away(MainModule main)
        {
            var own = main.m_client[main.m_myClientID];
            if (own == null) return;
            if (own.m_fForceQuitSelAct && !forced && ++missed == 2) { own.m_cmdLimitTime = AwayTime; Log("two choices missed"); }
            forced = own.m_fForceQuitSelAct;
            if (missed == 0 || !Pressed) return;
            missed = 0;
            if (own.m_cmdLimitTime == AwayTime && !forced)
            {
                own.m_gameTimer.SetTime(GameTimer.TimerType.COMMAND, ChoiceTime);
                own.m_gameTimer.StartCountDown(GameTimer.TimerType.COMMAND, TimerControlLevel.CLIENT);
            }
            own.m_cmdLimitTime = ChoiceTime;
        }

        static bool Pressed => GameController.push != 0;                             // (the mouse and the touch buttons come through it too)

        // ------------------------------------------------------------------ the end

        static bool won;
        internal static bool WonSaid => won;             // (tests)
        /// <summary>The battle's server says the raid is won (RAID_CAPTURE_START).</summary>
        internal static void RaidWon() => won = step == Step.Battle;

        /// <summary>The link went after the starter's game had said "won": the catch is this player's, with the ball they chose or the first of the bag.</summary>
        static void WonAlready(MainModule main)
        {
            if (!IsRaid || !OnlyShows || !main.m_fCommError || !won) return;
            main.m_fCommError = false;
            if (raidBall == 0) main.DecrementPlayerItem(main.m_myClientID, (ushort)NatDex.RaidUi.Ball);
            var caught = new CaptureInfo();
            caught.SetCapturedPokePos(BtlPokePos.POS_RAID_BOSS);
            caught.SetCapturedClientID((BTL_CLIENT_ID)main.m_myClientID);
            main.NotifyBattleResult(BtlResult.BTL_RESULT_CAPTURE, ResultCause.RESULT_CAUSE_OTHER, true);
            main.NotifyCapturedInfo(caught);
            Log("the link was lost after the raid was won: the catch counts");
        }

        /// <summary>(tests) This machine goes on running and says nothing more.</summary>
        internal static bool TestStall()
        {
            if (step != Step.Battle || Main == null) return false;
            var own = Main.m_client[Main.m_myClientID];
            var goesOn = own.m_mainProc;
            var net = Main.m_iPtrNetClient;
            own.m_mainProc = () => net.HasErrorOccured() && goesOn();
            if (Leader) Main.m_server = null;
            return true;
        }
    }
}
#endif
