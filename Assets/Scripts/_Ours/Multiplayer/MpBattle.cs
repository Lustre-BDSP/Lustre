#if !SWITCH
// Multiplayer stage 4: a link battle between two players in the overworld - this player's side (MpDeal carries the invite).
// docs/MULTIPLAYER_SECURITY.md "Stage 4 design".
//
// The game's own link battle runs it, as the Union Room starts one (UnionStateTransitionController.TransitionBattle): a Pia
// session for the two players, BattleMatchingManager in Union mode (rules, team, Pokemon choice, the battle, the result) and
// the game's battle - over a PRIVATE room (MpRooms) whose 8-digit code the session host made and gave to these two players
// only. The inviter makes the room first and tells the host when it is in (MpDeal.Ready); only then is the other told to join
// (two players making the room at once would end up in two rooms). Everything another player's game sends in the room is
// checked as in stage 2 (MpPeerData.BattleTeamEntry for the team, the battle's own bounds). After the battle the field calls
// ReturnBattle (EvDataManager, as for the Union Room and the Colosseum) and the result screen ends it; then the room is left.
// A room that cannot be made or joined, or the other player leaving, ends it with the game's own messages; this player's
// party, items and save are what the game's link battle leaves them (link battles change nothing that is kept).
using System;
using Dpr.BattleMatching;
using Dpr.NetworkUtils;
using INL1;
using SmartPoint.Components;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpBattle
    {
        public enum Step { None, Joining, Waiting, Matching, Battle, Leaving }

        const float JoinWait = 45f;                    // to make or join the room
        const float OtherWait = 45f;                   // for the other player to arrive in it

        static Step step;
        static MpDeal.Deal deal;
        static SessionManager session;
        static BattleMatchingManager matching;
        static int otherStation = -1;
        static bool readySent, sessionStarted, failedIn, fadingOut;
        static float stepAt, goneSince = -1f;
        const float GoneWait = 12f;                    // the room gone and the matching still open this long: closed by force
        static string lastResult = "", otherName = "?";

        public static Step Now => step;

        /// <summary>A Key Stone for this link battle (Mega.MegaBattle.TrainerMayMega): this player's (mine) as it went with the
        /// invite / yes, or the other player's as the host passed it on. False without a battle deal: a link battle this player
        /// did not start through MpDeal gives nobody a Key Stone - on both sides alike.</summary>
        public static bool KeyStoneOf(bool mine)
        {
            var d = deal;
            return d != null && d.Kind == MpDeal.Kind.Battle && (mine ? d.MyKeyStone : d.OtherKeyStone);
        }

        /// <summary>The same for the Z-Power Ring (Z-Moves and Ultra Burst).</summary>
        public static bool ZRingOf(bool mine)
        {
            var d = deal;
            return d != null && d.Kind == MpDeal.Kind.Battle && (mine ? d.MyZRing : d.OtherZRing);
        }
        public static string LastResult => lastResult;
        public static int Returns { get; private set; }        // battles back in the field this time (a rematch adds one)
        /// <summary>EvDataManager's after-battle return: this battle is the one coming back.</summary>
        public static bool IsBattle => step == Step.Battle && matching != null && matching.IsStateBattle;

        /// <summary>The matching's own screens are up (Tick sees the change into the battle a frame later than the matching does).</summary>
        static bool InMatching => step == Step.Matching && (matching == null || !matching.IsStateBattle);

        static void Log(string s) { UnityEngine.Debug.Log("[MpBattle] " + s); }

        internal static void Install()
        {
            MpDeal.Started -= OnStarted; MpDeal.Started += OnStarted;
            MpDeal.GoJoin -= OnGoJoin; MpDeal.GoJoin += OnGoJoin;
            MpDeal.Cancelled -= OnCancelled; MpDeal.Cancelled += OnCancelled;
            SmartPoint.AssetAssistant.Sequencer.update -= Update;
            SmartPoint.AssetAssistant.Sequencer.update += Update;
        }

        // ------------------------------------------------------------------ deal events

        static void OnStarted(MpDeal.Deal d)
        {
            if (d.Kind != MpDeal.Kind.Battle || step != Step.None) return;
            deal = d;
            otherName = MpWorld.NameOf(d.Other) ?? "?";
            otherStation = -1;
            readySent = sessionStarted = failedIn = fadingOut = false;
            goneSince = -1f;
            Returns = 0;
            lastResult = "";
            PlayerWork.isPlayerInputActive = false;
            SetStep(Step.Joining);
            Log("battle (" + d.Mode + ") with #" + d.Other + " (deal " + d.Id + ")" + (d.Inviter ? ": making the room" : ": waiting for the room"));
            if (d.Inviter) StartRoom();
        }

        static void OnGoJoin(MpDeal.Deal d)
        {
            if (d != deal || step != Step.Joining || sessionStarted) return;
            Log("the room is up: joining");
            StartRoom();
        }

        static void OnCancelled(MpDeal.Deal d, MpDeal.Reason r)
        {
            if (d != deal || step == Step.None) return;
            // (before the matching starts: end here; once it runs, the room tells the game the other left - its own message)
            if (step == Step.Joining || step == Step.Waiting) { Log("cancelled: " + r); Fail(MpDeal.ReasonText(r, Other)); }
        }

        /// <summary>The other player's name, as it was when the battle was agreed: they may have left the session since.</summary>
        static string Other => MpText.Plain(otherName);

        static void SetStep(Step s) { step = s; stepAt = Time.realtimeSinceStartup; }

        // ------------------------------------------------------------------ the room

        static BattleModeID ModeId => deal != null && deal.Mode == MpDeal.Mode.Double ? BattleModeID.Double : BattleModeID.Single;

        static void StartRoom()
        {
            if (sessionStarted || deal == null || deal.Code == null) return;
            sessionStarted = true;
            try
            {
                session = new SessionManager();
                session.Init();
                session.OnReceiveData = OnReceiveData;
                session.OnSessionEventCallback = OnSessionEvent;
                session.OnErrorSession = () => { Log("the room could not be made or joined"); failedIn = true; };
                var param = new Dpr.SubContents.MatchingParam();
                param.GameModeID = NetworkHelper.CreateBattleGameMode(MatchingType.Password, ModeId, IlcaNetSessionNetworkType.Local);
                param.SessionMaxPlayerCount = 2;
                param.netType = IlcaNetSessionNetworkType.Local;
                param.startMode = IlcaNetSessionGamingStartMode.Natural;
                param.password = deal.Code;
                session.StartSession(param);
                matching = new BattleMatchingManager();
                matching.Initialize(OnMatchingFinished);
            }
            catch (Exception e) { Log("room: " + e.GetType().Name + " " + e.Message); failedIn = true; }
        }

        static void OnReceiveData(INetData netData)
        {
            if (netData == null || matching == null) return;
            switch (netData.GetDataID)
            {
                // (the battle matching's messages - as UnionRoomManager.OnReceiveData routes them; the rest is not for us here)
                case var id when id == NetDataBattleMatchingJoin.DataID || id == NetDataBattleMatchingLeave.DataID
                    || id == NetDataBattleMatchingReady.DataID || id == NetDataBattleMatchingState.DataID
                    || id == NetDataBattleMatchingSelectTeam.DataID || id == NetDataBattleMatchingDecideTeam.DataID
                    || id == NetDataBattleMatchingSelectRuleMember.DataID || id == NetDataBattleMatchingDecideRuleMember.DataID
                    || id == NetDataBattleMatchingRule.DataID || id == NetDataBattleMatchingSelectPokemon.DataID
                    || id == NetDataBattleMatchingCancelPokemon.DataID || id == NetDataBattleMatchingResume.DataID
                    || id == NetDataBattleMatchingCountDown.DataID:
                    matching.ReceiveData(netData);
                    break;
            }
        }

        static void OnSessionEvent(SessionEventData e)
        {
            switch (e.eventType)
            {
                case SessionEventType.JoinIn_OtherPlayer:
                    if (otherStation < 0 && e.stationIndex >= 0 && e.stationIndex != IlcaNetSession.ThisStationIndex())
                    {
                        otherStation = e.stationIndex;
                        Log("the other player is station " + otherStation);
                    }
                    break;
                case SessionEventType.Leave_OtherPlayer:
                    Log("the other player left the room");
                    // (LeaveOther closes the matching's windows, which are gone once it went into the battle: there the battle's own
                    // listener, which comes after this one, ends it as a link error - ReturnBattle)
                    if (InMatching) matching?.LeaveOther(e.stationIndex);
                    else if (step == Step.Joining || step == Step.Waiting) failedIn = true;
                    break;
                case SessionEventType.GamingError:
                case SessionEventType.Crash:
                    Log("room error: " + e.eventType);
                    if (InMatching) matching?.OnError();
                    else if (step == Step.Joining || step == Step.Waiting) failedIn = true;
                    break;
            }
        }

        // ------------------------------------------------------------------ every frame

        static void Update(float dt)
        {
            try { Tick(); }
            catch (Exception e) { Log("update: " + e.GetType().Name + " " + e.Message); }
        }

        static void Tick()
        {
            if (step == Step.None) return;
            float waited = Time.realtimeSinceStartup - stepAt;
            switch (step)
            {
                case Step.Joining:
                    if (failedIn) { Fail(MpTalkWords.W("The battle could not be set up.")); return; }
                    if (sessionStarted && NetworkManager.IsConnect && NetworkManager.SessionState == IlcaNetSessionState.SS_Gaming)
                    {
                        Log("in the room as station " + IlcaNetSession.ThisStationIndex());
                        if (deal.Inviter && !readySent) { readySent = true; MpDeal.Ready(); }
                        SetStep(Step.Waiting);
                        return;
                    }
                    if (waited > JoinWait + (deal.Inviter ? 0f : MpDeal.AnswerWait)) Fail(MpTalkWords.W("The battle could not be set up."));
                    return;
                case Step.Waiting:
                    if (failedIn) { Fail(MpTalkWords.W("The battle could not be set up.")); return; }
                    if (otherStation >= 0 && NetworkManager.NowGamerNum >= 2)
                    {
                        if (!fadingOut) { fadingOut = true; Fader.FadeOut(0.3f); return; }
                        if (Fader.isBusy) return;
                        BeginMatching();
                        return;
                    }
                    if (waited > OtherWait) Fail(MpTalkWords.W("{0} did not arrive.", Other));
                    return;
                case Step.Matching:
                    // (the field gives the input back when its fade after the battle is over, whoever holds it by then: the player walked
                    // about behind the matching's messages. Leave gives it back)
                    if (PlayerWork.isPlayerInputActive) PlayerWork.isPlayerInputActive = false;
                    if (matching != null && matching.IsStateBattle) { SetStep(Step.Battle); goneSince = -1f; Log("the battle starts"); return; }
                    // (a room that ended under the matching - the other game quit or crashed - can leave its screen waiting for
                    // messages that never come: after GoneWait it is closed here)
                    bool gone = NetworkManager.IsDisconnected || NetworkManager.SessionState == IlcaNetSessionState.SS_Crash
                        || NetworkManager.SessionState == IlcaNetSessionState.SS_GamingError || NetworkManager.SessionState == IlcaNetSessionState.SS_NoInit;
                    if (!gone || PlayerWork.isBattling) { goneSince = -1f; return; }
                    if (goneSince < 0f) { goneSince = Time.realtimeSinceStartup; return; }
                    if (Time.realtimeSinceStartup - goneSince < GoneWait) return;
                    Log("the room is gone and the matching is still open: closing it");
                    try { if (Dpr.MsgWindow.MsgWindowManager.IsOpen) Dpr.MsgWindow.MsgWindowManager.CloseMsg(); matching?.PcForceFinish(); }
                    catch (Exception e) { Log("force close: " + e.GetType().Name); }
                    if (step != Step.None)
                    {
                        // (after a finished battle the other leaving is the normal end - their "Stop"; before one it is a lost link)
                        bool battled = Returns > 0;
                        Leave(battled ? "battled" : "link lost");
                        if (!battled) MpTalk.Tell(MpTalkWords.W("The link with {0} was lost.", Other));
                    }
                    return;
            }
        }

        static void BeginMatching()
        {
            // (as UnionStateTransitionController.TransitionBattle: the inviter's station leads the matching)
            int host = IlcaNetSession.HostStationIndex();
            UnionWork.nowTargetStationIndex = otherStation;
            UnionWork.SetBattleMode(ModeId);
            BattleMatchingWork.networkType = NetworkManager.NetworkParam.networkType;
            BattleMatchingWork.hostStationIndex = host;
            BattleMatchingWork.battleModeID = ModeId;
            BattleMatchingWork.isColiseum = false;
            BattleMatchingWork.coliseumTeam = 0;
            SetStep(Step.Matching);
            Log("matching (" + ModeId + ", lead station " + host + ")");
            matching.StartProcess();
        }

        /// <summary>EvDataManager, the field back after this battle (as UnionRoomManager.ReturnBattle).</summary>
        public static void ReturnBattle()
        {
            PlayerWork.isPlayerInputActive = false;
            Returns++;
            SetStep(Step.Matching);                                   // (its result screen, then perhaps a rematch)
            Log("back from the battle: " + BattleMatchingWork.battleResult);
            if (BattleMatchingWork.battleResult == Dpr.Battle.Logic.BtlResult.BTL_RESULT_COMM_ERROR)
            {
                matching.ReturnBattleError();
                Audio.AudioManager.Instance.SetBgmEvent(AK.EVENTS.BA_END, false);      // (as UnionRoomManager: no result screen comes to end the battle's music)
                Leave("link error");
                MpTalk.Tell(MpTalkWords.W("The link with {0} was lost.", Other));
                return;
            }
            matching.ReturnBattle();       // (its result screen; OnMatchingFinished when it closes)
        }

        static void OnMatchingFinished()
        {
            Log("matching finished" + (matching != null && matching.IsError ? " (error)" : ""));
            Leave(Returns > 0 ? "battled" : "ended");
        }

        // ------------------------------------------------------------------ the end

        static void Fail(string text)
        {
            Log("failed at " + step);
            if (deal != null && MpDeal.Current == deal) MpDeal.Cancel();
            Leave("failed");
            MpTalk.Tell(text);
        }

        static void Leave(string result)
        {
            if (step == Step.None) return;
            SetStep(Step.Leaving);
            try { session?.Destroy(); } catch (Exception e) { Log("session: " + e.GetType().Name); }
            try { NetworkManager.FinishSession(); } catch (Exception e) { Log("finish: " + e.GetType().Name); }
            session = null;
            matching = null;
            if (deal != null && MpDeal.Current == deal) MpDeal.Done();
            deal = null;
            otherStation = -1;
            lastResult = result;
            step = Step.None;
            if (Fader.fillPower > 0f && !Fader.isBusy) Fader.FadeIn(0.3f);
            PlayerWork.isPlayerInputActive = true;
            Log("left: " + result);
        }

        /// <summary>(PcTest) Answers the game's "battle again?" screen.</summary>
        public static void TestAnswerRematch(bool again) => matching?.PcAnswerResume(again);

        public static string Describe() => "step " + step + " other station " + otherStation + " last " + lastResult
            + (step != Step.None ? " session " + NetworkManager.SessionState + " gamers " + NetworkManager.NowGamerNum : "");
    }
}
#endif
