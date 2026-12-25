#if !SWITCH
// PC platform layer: the Pia middleware's Unity plugin layer (PiaPlugin* natives and their glue, statically linked in main). Without a multiplayer session it emulates a console with no
// network (Internet / LAN start-ups fail) but WITH its local-wireless radio and nobody in range (2026-12-03, see "Solo
// local" below). What the native glue establishes and this file reproduces:
//   - every glue call first reads the framework instance and, for transport / session / sync / clone /
//     reckoning, the protocol or session object behind it; while that is null it returns its "no instance" value:
//     Result 0x10C08 (ResultInvalidState, ShouldNotUse, ProgrammingError), false / 0 / -1.0f, no out writes.
//   - the instance exists from a successful InitializeFramework (pia::framework::Initialize) until FinalizeAll;
//     a second InitializeFramework fails with 0x10C02 (ResultAlreadyInitialized) and the glue then runs
//     FinalizeAll.
//   - the protocols and the session only come into being as the join process climbs past NetworkStartedUp, which needs a
//     network: on the emulated console an Internet / LAN ChangeStateAsync(NetworkStartedUp) starts and its async completes
//     with a failure, so everything above stays at the "no instance" values for the whole run (Local: "Solo local" below).
// pia Result -> PiaPlugin.Result: resultValue = the raw value, viewerType = (value >> 10) & 7,
// handlingType = (value >> 13) & 0x1F, innerErrorCode = the ErrorCode carried by the result (none for these values).
//
// Link play (docs/MULTIPLAYER_SECURITY.md). While an
// MpSession runs (hosting or joined) when the join process starts, the climb succeeds and the game's Pia sessions become
// MpRooms rooms inside that session - what uDPRE 0.5.15 did on its own LAN layer (PcLan, PcPia). Mapping:
//   - a Pia session = an MpRooms room; the session host = the room's owner (MpRooms.IAmOwner, no host migration: the
//     owner leaving ends the room); station index and constant id = the room's (assigned by the MpSession host, the constant
//     id random per room); the Link Code (session user password, or the matchmake keyword) = the room's code, checked by
//     the MpSession host and never sent in the clear.
//   - async processes: Create / Join / Browse / Open / Close / Update and join-random (browse, join the first fitting room,
//     else create) run as MpRooms operations and complete in Pump; each has a time-out, so the game's AsyncWait never hangs
//     on a silent host.
//   - session events: the difference between the stations the game was last told about and the room's stations now. Every
//     station - this one too - joins when a room is entered and leaves when it is left (uDPRE
//     reports this station's join as well): the game keeps its station table
//     (IlcaNetTransport.ValidityConstantID) only through these events.
//   - transport: Reliable / Unreliable send and receive per (kind, port) through MpRooms (the host relays and stamps the
//     sender). A received packet reaches the game's buffer only if it fits and its sender is a station the game can index;
//     anything else is dropped, never left at the head of a queue (uDPRE kept an oversize packet there: BufferShortage on
//     that port for good). "Unreliable" is delivered by NGO's unreliable channel; a packet over IlcaNetPacket.UserDataMaxUn
//     (the game never sends one) is dropped.
//   - indexes handed to the game are always stations of the current room below the transport's stationNumMax (the game's
//     player limit, <= 16): a station the host places outside that range is not shown, and this station there = room lost.
// Threads: the game calls Dispatch / GetAsyncProcessState / CheckDispatchError / GetSessionEventList / FinalizeAll and the
// INLpia natives from its own worker threads too (IlcaNetSession.UpdateDispatchWorkerTh, ..ThSuspend,
// GameState_PiaFrameworkFinalizeWorkerTh). MpRooms (NGO) is main-thread only, so every MpRooms call happens on the main
// thread - in Pump (a PlayerLoop entry each frame, and every main-thread call into this file) and in the transport natives
// (the game's managers call them from Update); everything else reads this file's snapshot under one lock.
// Game-provided buffers (IntPtr + size) are read and written only through the bridge helpers at the end, with explicit
// bounds; the unmanaged lists handed to the game (events, status, constant ids) live until 8 later lists were made.
// Without a running MpSession an Internet / LAN climb fails as before and every native keeps its "no instance" value.
//
// Solo local (2026-12-03). A Switch always has its radio: local matching with nobody around starts the network, browses,
// finds no session, creates its own and waits - the game's own flows then run their "nobody came" paths (a contest's
// recruitment count-down ends in "search again?", the Union Room / Colosseum / Underground are entered alone). Before, a
// Local climb without an MpSession failed with WifiOff (the console of the play test had its radio off), so these features
// stopped with an error the Switch never shows. Now a Local climb without an MpSession links to a PRIVATE room on this
// machine: the same link-play path as above, with SoloRoom (below) in place of MpRooms - one station (this one, the owner),
// a browse that finds nothing, a join that finds no room, no transport peer. Nothing touches the network: no socket, no
// MpSession / NGO, nothing visible on the LAN (docs/MULTIPLAYER_SECURITY.md rule 1); only an MpSession the player started
// makes the game's sessions reach other machines. A solo link lasts until the join process unwinds to NotInitialized.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Udpr.Multiplayer;
using UnityEngine.LowLevel;

namespace PcPlatform
{
    public static class PcPia
    {
        public const uint ResultSuccess = 0;
        public const uint ResultAlreadyInitialized = 0x10C02;       // 68610
        public const uint ResultInvalidArgument = 0x10C07;          // 68615
        public const uint ResultInvalidState = 0x10C08;             // 68616
        public const uint ResultNotInitialized = 0x10C0C;           // 68620
        public const uint ResultNetworkConnectionIsLost = 0xC406;   // 50182: ShouldUse, ShutdownNetwork
        public const uint ResultWifiOff = 0xC420;                   // 50208: ShouldUse, ShutdownNetwork
        // link play (PiaPlugin.ResultValue; the handling / viewer types follow from the value bits, as on the console)
        public const uint ResultNoData = 0x2C09;                    // 11273: Ignorable
        public const uint ResultNotInCommunication = 0x2C27;        // 11303: Ignorable
        public const uint ResultBufferIsFull = 0x4C0D;              // 19469: Retry
        public const uint ResultJoinRequestDenied = 0x6838;         // 26680: Cleanup
        public const uint ResultTimeout = 0x6C0E;                   // 27662: Cleanup
        public const uint ResultSessionIsNotFound = 0x6C4B;         // 27723: Cleanup
        public const uint ResultMatchmakeSessionIsFull = 0x6C4C;    // 27724: Cleanup
        public const uint ResultSessionUserPasswordUnmatch = 0x6C51; // 27729: Cleanup
        public const uint ResultSessionIsClosed = 0x6C53;           // 27731: Cleanup
        public const uint ResultSessionConnectionIsLostByHost = 0x8C78; // 35960: CleanupWithLeave (as in uDPRE)

        public static PiaPlugin.Result Make(uint value)
        {
            return new PiaPlugin.Result((PiaPlugin.ResultValue)value, 0, (PiaPlugin.ViewerType)((value >> 10) & 7), (PiaPlugin.HandlingType)((value >> 13) & 0x1F));
        }

        public static PiaPlugin.Result Success { get { return Make(ResultSuccess); } }
        public static PiaPlugin.Result InvalidState { get { return Make(ResultInvalidState); } }
        public static PiaPlugin.Result InvalidArgument { get { return Make(ResultInvalidArgument); } }

        static void Log(string s) => UnityEngine.Debug.Log("[PcPia] " + s);

        // ---- framework state ------------------------------------------------------------------------------------------------
        static bool initialized;                 // the framework instance exists
        static PiaPlugin.NetworkType networkType; // stored by InitializeFramework
        static PiaPlugin.State joinState;
        static PiaPlugin.AsyncProcessId asyncId;
        static uint asyncResult;
        static bool asyncDone = true;             // (link play: an MpRooms operation still running)
        static bool joinRandomRegistered;         // RegisterJoinRandom(Joint)SessionSetting

        // ---- link play state (all under `gate`) -----------------------------------------------------------------------------
        static readonly object gate = new object();
        static int mainThreadId = -1;
        static bool linked;                       // the join process climbed on a running MpSession (or solo)
        static bool solo;                         // linked to this machine's private room (SoloRoom), not MpRooms
        static bool everLinked;                   // (Pump stays idle in a run that never used one)
        static bool liveCached;                   // MpSession hosting / joined, as of the last main-thread look
        static bool wantLeave;                    // leave MpRooms' room at the next main-thread pump
        static bool roomLost;                     // the room ended under us (the game learns it from CheckDispatchError)
        static uint dispatchError;
        static int stationLimit = MpProtocol.MaxPlayers; // RegisterInitializeTransportSetting.stationNumMax (2..16)
        static int browsedListMax;                // RegisterInitializeSessionSetting.browsedSessionPropertyListNum (0 = none)
        static byte myLanguage;                   // RegisterStartupSessionSetting: player 0's name language
        const int FixedRttMs = 50;                // (no ping in MpRooms: a small fixed value for every other station)
        const double OpTimeoutSeconds = 12;       // (uDPRE: 10 s join time-out; browse windows are shorter)

        // the room as the game sees it (refreshed on the main thread)
        struct StationView { public int Index; public ulong Cid; public string Name; }
        static readonly List<StationView> stations = new List<StationView>();
        static bool inRoom;
        static uint roomId;
        static MpRooms.Spec roomSpec;
        static ulong meCid, ownerCid;
        static int refreshedFrame = -1;
        static readonly Dictionary<ulong, int> reported = new Dictionary<ulong, int>();   // stations the game was told about
        static readonly HashSet<ulong> retired = new HashSet<ulong>();                   // constant ids of stations gone
        static readonly List<MpRooms.RoomInfo> browsedRooms = new List<MpRooms.RoomInfo>();
        static string browseCode;                 // the keyword of the last browse: the code for a join without a password

        // join-random (RegisterJoinRandom(Joint)SessionSetting)
        static MpRooms.Spec randomSpec;
        static string randomCode;
        static Filter randomFilter;

        // the MpRooms operation behind the running async process (or a kick)
        enum OpKind { Create, Browse, Join, RandomBrowse, RandomJoin, RandomCreate, Update, Kick }
        sealed class Pending
        {
            public OpKind Kind;
            public bool Started;
            public long Since;
            public PiaPlugin.AsyncProcessId Async;
            public MpRooms.Spec Spec;
            public string Code;
            public uint RoomId;
            public ulong Cid;
            public Filter Filter;
            public List<MpRooms.RoomInfo> Candidates;
            public int Next;
        }
        static Pending pending;
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

        sealed class Filter
        {
            public ushort GameMode;
            public ushort Min, Max;                       // the room's player limit in [Min, Max] (0 = no bound)
            public bool OpenedOnly, VacantOnly, ExcludeCode;
            public bool[] AttrSet = new bool[MpRooms.MaxAttributes];
            public uint[] AttrMin = new uint[MpRooms.MaxAttributes], AttrMax = new uint[MpRooms.MaxAttributes];
            public string Code;                           // a keyword: only rooms with a code
            public int ResultMax;                         // 0 = no bound
        }

        public static bool Initialized { get { return initialized; } }

        static bool OnMain { get { return mainThreadId == Thread.CurrentThread.ManagedThreadId; } }
        static bool SessionReady { get { return initialized && linked && joinState >= PiaPlugin.State.SessionStartedUp; } }   // uDPRE "LAN + state>3"
        static bool SessionLayer { get { return initialized && linked && joinState >= PiaPlugin.State.SessionInitialized; } } // uDPRE Inl*: state>2

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void CaptureMainThread()
        {
            mainThreadId = Thread.CurrentThread.ManagedThreadId;
        }

        static bool SessionLive()
        {
            var s = MpSession.Current;
            return s != null && (s.State == MpSession.Phase.Hosting || s.State == MpSession.Phase.Joined);
        }

        public static PiaPlugin.Result InitializeFramework(PiaPlugin.InitializeFrameworkSettingNative setting)
        {
            if (initialized)
            {
                // pia::framework::Initialize: heap already set up -> 0x10C02; the glue's failure path runs FinalizeAll
                FinalizeAll();
                return Make(ResultAlreadyInitialized);
            }
            lock (gate)
            {
                initialized = true;
                networkType = (PiaPlugin.NetworkType)setting.networkType;
                joinState = PiaPlugin.State.NotInitialized;
                asyncId = PiaPlugin.AsyncProcessId.Nothing;
                asyncResult = ResultSuccess;
                asyncDone = true;
                joinRandomRegistered = false;
                ResetLink();
                if (mainThreadId < 0)
                    mainThreadId = Thread.CurrentThread.ManagedThreadId;
            }
            Log("InitializeFramework (network type " + networkType + ")");
            return Success;
        }

        public static void FinalizeAll()
        {
            // framework finalize, event buffer / heaps freed (uDPRE: leaves its session)
            lock (gate)
            {
                Descend(PiaPlugin.State.NotInitialized);
                foreach (var cid in reported.Keys) Retire(cid);
                reported.Clear();
                initialized = false;
                joinState = PiaPlugin.State.NotInitialized;
                asyncId = PiaPlugin.AsyncProcessId.Nothing;
                asyncResult = ResultSuccess;
                asyncDone = true;
                joinRandomRegistered = false;
                randomSpec = null; randomCode = null; randomFilter = null;
                FreeNativeAll();
            }
        }

        public static void FinalizeNetwork()
        {
            // unwinds the join process from its state (1..5) to 0; nothing without an instance
            lock (gate)
            {
                if (initialized)
                    Descend(PiaPlugin.State.NotInitialized);
            }
        }

        /// <summary>Takes a setting the PC does not need. It is checked for null but not stored.</summary>
        public static PiaPlugin.Result Register(object setting)
        {
            if (setting == null)
                return InvalidArgument;

            lock (gate)
                return initialized ? Success : InvalidState;
        }

        public static PiaPlugin.Result RegisterTransport(PiaPlugin.InitializeTransportSetting setting)
        {
            PiaPlugin.Result r = Register(setting);
            if (r.IsSuccess())
                lock (gate) stationLimit = setting.stationNumMax >= 2 && setting.stationNumMax <= MpProtocol.MaxPlayers ? setting.stationNumMax : MpProtocol.MaxPlayers;
            return r;
        }

        public static PiaPlugin.Result RegisterSession(PiaPlugin.InitializeSessionSetting setting)
        {
            // as in uDPRE: the number of browsed sessions kept
            PiaPlugin.Result r = Register(setting);
            if (r.IsSuccess())
                lock (gate) browsedListMax = setting.browsedSessionPropertyListNum;
            return r;
        }

        public static PiaPlugin.Result RegisterStartupSession(PiaPlugin.PlayerInfoNative[] playerInfo, int infoNum)
        {
            // (the wrapper did the console's checks) player 0's name language, given to every station's name (uDPRE kept it
            // per station from its join frame; MpRooms carries names only)
            if (playerInfo != null && playerInfo.Length > 0 && infoNum > 0)
                lock (gate) myLanguage = playerInfo[0].nameStringLanguage;
            return Success;
        }

        public static PiaPlugin.Result RegisterJoinRandom(PiaPluginSession.CreateSessionSettingNative setting, PiaPluginSession.SessionSearchCriteriaNative[] criteria)
        {
            // both arguments are checked before the instance. As in uDPRE the create setting and
            // criteria[0] are converted now - the game frees their native memory right after.
            if (setting == null || criteria == null)
                return InvalidArgument;
            if (!initialized)
                return InvalidState;
            lock (gate)
            {
                string code;
                randomSpec = SpecOf(setting, out code);
                randomCode = code;
                randomFilter = criteria.Length > 0 ? FilterOf(criteria[0]) : new Filter { GameMode = randomSpec.GameMode, OpenedOnly = true, VacantOnly = true };
                if (randomFilter.Code == null)
                    randomFilter.Code = code;
                joinRandomRegistered = true;
            }
            return Success;
        }

        /// <summary>Withdraws a setting. As none is stored, it only needs the library to be set up.</summary>
        public static PiaPlugin.Result Unregister()
        {
            lock (gate)
                return initialized ? Success : InvalidState;
        }

        /// <summary>Withdraws the setting for joining a random session.</summary>
        public static PiaPlugin.Result UnregisterJoinRandom()
        {
            lock (gate)
            {
                if (!initialized)
                    return InvalidState;

                joinRandomRegistered = false;
                return Success;
            }
        }

        // ---- join process ----------------------------------------------------------------------------------------------------
        public static PiaPlugin.Result ChangeStateAsync(PiaPlugin.State state)
        {
            lock (gate)
            {
                if (!initialized)
                    return InvalidState;
                if (state == PiaPlugin.State.SessionJoined && !joinRandomRegistered)
                    return InvalidArgument;
                if (OnMain)
                    liveCached = SessionLive();
                if (!linked && state > joinState && joinState == PiaPlugin.State.NotInitialized
                    && (liveCached || networkType == PiaPlugin.NetworkType.Local))
                {
                    linked = true;
                    solo = !liveCached;
                    everLinked = true;
                    Log(solo ? "join process on a private local session (no multiplayer session: this station alone, nothing leaves this machine)"
                             : "join process on the multiplayer session (network type " + networkType + ")");
                    if (OnMain)
                        InstallPump();
                }
                if (!linked)
                {
                    asyncId = PiaPlugin.AsyncProcessId.ChangeState;
                    asyncDone = true;
                    if (state <= joinState)
                    {
                        // cleanup / leave transitions only tear down
                        joinState = state;
                        asyncResult = ResultSuccess;
                    }
                    else
                    {
                        // climbing an Internet / LAN join process needs the network: its start-up fails (nifm never grants it)
                        asyncResult = NetworkStartupFailure();
                        Log("network start-up fails: result 0x" + asyncResult.ToString("X") + " (network type " + networkType
                            + ", no multiplayer session; the game's error path follows)");
                    }
                    return Success;
                }

                // link play: one async process at a time (uDPRE: busy -> 0x10C08)
                if (!asyncDone || (pending != null && pending.Async != PiaPlugin.AsyncProcessId.Nothing))
                    return InvalidState;
                if (state > PiaPlugin.State.SessionJoined)
                    return InvalidArgument;           // joint sessions / browse matchmake: never asked for
                asyncId = PiaPlugin.AsyncProcessId.ChangeState;
                if (state <= joinState)
                {
                    Descend(state);
                    asyncResult = ResultSuccess;
                    asyncDone = true;
                    if (OnMain) Pump();
                    return Success;
                }
                if (!solo && !liveCached)
                {
                    asyncResult = ResultNetworkConnectionIsLost;    // the multiplayer session ended under the join process
                    asyncDone = true;
                    return Success;
                }
                if (state == PiaPlugin.State.SessionJoined)
                {
                    // join-random (as in uDPRE): browse; join the first fitting room;
                    // else create one with the registered setting
                    if (joinState < PiaPlugin.State.SessionStartedUp)
                        joinState = PiaPlugin.State.SessionStartedUp;
                    Start(new Pending { Kind = OpKind.RandomBrowse, Async = PiaPlugin.AsyncProcessId.ChangeState, Spec = randomSpec, Code = randomCode, Filter = randomFilter });
                    return Success;
                }
                joinState = state;                    // network start-up, log-in, session start-up: nothing to wait for
                asyncResult = ResultSuccess;
                asyncDone = true;
                return Success;
            }
        }

        static uint NetworkStartupFailure()
        {
            // TODO(pc): the exact pia result of a failed network start-up is decided deep in pia (its internet or
            // local-wireless start-up); an internet / LAN one reports a lost connection (ShouldUse + ShutdownNetwork).
            // A Local climb no longer gets here (solo local); WifiOff stays for a Local climb that somehow does (a console
            // with its radio off). Neither carries an error code (innerErrorCode 0): see PcErr.ShowError(ErrorCode).
            return networkType == PiaPlugin.NetworkType.Local ? ResultWifiOff : ResultNetworkConnectionIsLost;
        }

        public static PiaPlugin.Result HandleErrorAsync(PiaPlugin.Result result)
        {
            // the error's handling type picks the state to fall back to
            lock (gate)
            {
                if (!initialized)
                    return InvalidState;
                PiaPlugin.State target = ConvertHandlingTypeToState(result.handlingType);
                if (linked)
                {
                    // as in uDPRE: Descend (leaves the session) + the dispatch error cleared
                    Descend(target);
                    dispatchError = 0;
                }
                else if (joinState > target)
                {
                    joinState = target;
                }
                asyncId = PiaPlugin.AsyncProcessId.HandleError;
                asyncResult = ResultSuccess;
                asyncDone = true;
            }
            if (OnMain) Pump();
            return Success;
        }

        /// <summary>The join state to fall back to after an error that asks for this handling.</summary>
        public static PiaPlugin.State ConvertHandlingTypeToState(PiaPlugin.HandlingType handlingType)
        {
            // HandleErrorAsync calls this with the lock held; the same thread may take it again.
            lock (gate)
            {
                if (!initialized)
                    return PiaPlugin.State.NotInitialized;
            }

            switch (handlingType)
            {
                case PiaPlugin.HandlingType.Cleanup:
                case PiaPlugin.HandlingType.CleanupWithLeave:
                    return PiaPlugin.State.SessionCleanedUp;
                case PiaPlugin.HandlingType.LogoutWithLeave:
                    return PiaPlugin.State.LoggedOut;
                default:
                    return PiaPlugin.State.NotInitialized;
            }
        }

        /// <summary>How far joining has come.</summary>
        public static PiaPlugin.State GetJoinProcessState()
        {
            lock (gate)
                return initialized ? joinState : PiaPlugin.State.NotInitialized;
        }

        /// <summary>The kind of work started last.</summary>
        public static PiaPlugin.AsyncProcessId GetAsyncProcessId()
        {
            lock (gate)
                return initialized ? asyncId : PiaPlugin.AsyncProcessId.Nothing;
        }

        /// <summary>
        /// How the work <paramref name="id"/> stands. The game asks every frame, from any thread, until it is completed.
        /// </summary>
        public static PiaPlugin.AsyncState GetAsyncProcessState(PiaPlugin.AsyncProcessId id)
        {
            // Move the work on first, so that work finishing now is reported now. Pump must not be called under the lock.
            if (OnMain)
                Pump();

            lock (gate)
            {
                if (!initialized)
                    return MakeAsyncState(false, ResultInvalidState);
                if (id != asyncId)
                    return MakeAsyncState(false, ResultInvalidArgument);

                return asyncDone ? MakeAsyncState(true, asyncResult) : MakeAsyncState(false, ResultSuccess);
            }
        }

        public static PiaPlugin.Result CheckDispatchError()
        {
            // Success without an instance; offline the framework records no dispatch error. Link play: the room
            // ended under us (as in uDPRE) until HandleErrorAsync clears it.
            lock (gate)
                return initialized && dispatchError != 0 ? Make(dispatchError) : Success;
        }

        public static void Dispatch()
        {
            // Runs on the main thread (as in uDPRE). From the game's worker threads: nothing to do here,
            // the PlayerLoop pump keeps going on the main thread.
            if (OnMain) Pump();
        }

        // AsyncState.result has a private setter (the console's native writes the struct); set it through reflection.
        static readonly PropertyInfo asyncStateResult = typeof(PiaPlugin.AsyncState).GetProperty("result");

        static PiaPlugin.AsyncState MakeAsyncState(bool completed, uint value)
        {
            object boxed = new PiaPlugin.AsyncState { isCompleted = completed };
            asyncStateResult.SetValue(boxed, Make(value), null);
            return (PiaPlugin.AsyncState)boxed;
        }

        /// <summary>The answer of functions the PC does not offer.</summary>
        public static PiaPlugin.Result NoSession() => InvalidState;

        /// <summary>Always fails: there is no transport analyser on the PC, so it counts as not initialized.</summary>
        public static PiaPlugin.Result UpdateTransportAnalyzer()
        {
            lock (gate)
                return initialized ? Make(ResultNotInitialized) : InvalidState;
        }

        // ---- session (PiaPluginSession) -------------------------------------------------------------------------------------

        public static PiaPlugin.Result CreateSession(PiaPluginSession.CreateSessionSettingNative setting)
        {
            // as in uDPRE: null -> 0x10C07; needs the session layer and no session, else 0x10C08
            if (setting == null)
                return InvalidArgument;
            lock (gate)
            {
                if (!SessionReady || inRoom || !Idle)
                    return InvalidState;
                string code;
                var spec = SpecOf(setting, out code);
                Start(new Pending { Kind = OpKind.Create, Async = PiaPlugin.AsyncProcessId.CreateSession, Spec = spec, Code = code });
                return Success;
            }
        }

        internal static PiaPlugin.Result JoinSession(PiaPluginSession.JoinSessionSettingNative setting)
        {
            // as in uDPRE: the index must be one of the browsed sessions, else 0x10C07
            if (setting == null)
                return InvalidArgument;
            lock (gate)
            {
                if (!SessionReady || inRoom || !Idle)
                    return InvalidState;
                MpRooms.RoomInfo target = null;
                if (setting.sessionId != 0)
                    target = browsedRooms.Find(r => r.Id == setting.sessionId);
                if (target == null && setting.selectJoinSessionNum < (uint)browsedRooms.Count)
                    target = browsedRooms[(int)setting.selectJoinSessionNum];
                if (target == null)
                    return InvalidArgument;
                string code = LinkCodeOf(ReadGameUtf8(setting.pSessionUserPassword, MaxCodeBytes)) ?? browseCode;
                Start(new Pending { Kind = OpKind.Join, Async = PiaPlugin.AsyncProcessId.JoinSession, RoomId = target.Id, Code = code });
                return Success;
            }
        }

        public static PiaPlugin.Result BrowseSession(PiaPluginSession.SessionSearchCriteriaNative criteria)
        {
            // as in uDPRE: needs the session layer, not in a session, no async running
            lock (gate)
            {
                if (!SessionReady || inRoom || !Idle)
                    return InvalidState;
                Start(new Pending { Kind = OpKind.Browse, Async = PiaPlugin.AsyncProcessId.BrowseSession, Filter = FilterOf(criteria) });
                return Success;
            }
        }

        /// <summary>Open (true) / Close (false): the owner's room accepts joins or not (as in uDPRE).</summary>
        public static PiaPlugin.Result OpenSession(bool open)
        {
            lock (gate)
            {
                if (!OwnerReady)
                    return InvalidState;
                var spec = CopySpec(roomSpec);
                spec.Open = open;
                Start(new Pending { Kind = OpKind.Update, Async = open ? PiaPlugin.AsyncProcessId.OpenSession : PiaPlugin.AsyncProcessId.CloseSession, Spec = spec });
                return Success;
            }
        }

        /// <summary>UpdateSessionSettingAsync / UpdateAndOpenSessionAsync (as in uDPRE).</summary>
        internal static PiaPlugin.Result UpdateSession(PiaPluginSession.UpdateSessionSettingNative setting, bool andOpen)
        {
            if (setting == null)
                return InvalidArgument;
            lock (gate)
            {
                if (!OwnerReady)
                    return InvalidState;
                var spec = CopySpec(roomSpec);
                uint m = setting.setCondMask;          // UpdateSessionSetting.CondMask: 0 appData, 2 min, 3 max, 10 attributes
                if ((m & 1u) != 0)
                    spec.AppData = ReadGameBytes(setting.pApplicationData, Clamp(setting.applicationDataSize, 0, MpRooms.MaxAppData));
                int max = (m & (1u << 3)) != 0 ? Clamp(setting.participantNumMax, 2, Math.Min(MpProtocol.MaxPlayers, stationLimit)) : spec.MaxPlayers;
                int min = (m & (1u << 2)) != 0 ? setting.participantNumMin : spec.MinPlayers;
                spec.MaxPlayers = (ushort)Math.Max(max, stations.Count);
                spec.MinPlayers = (ushort)Clamp(min, 1, spec.MaxPlayers);
                if ((m & (1u << 10)) != 0)
                    spec.Attributes = ReadAttributes(setting.pAttributeArray, setting.attributeNum, spec.Attributes);
                if (andOpen)
                    spec.Open = true;
                // (a new session password is not taken: the room keeps the code it was made with)
                Start(new Pending { Kind = OpKind.Update, Async = andOpen ? PiaPlugin.AsyncProcessId.UpdateAndOpenSession : PiaPlugin.AsyncProcessId.UpdateSessionSetting, Spec = spec });
                return Success;
            }
        }

        public static PiaPlugin.Result KickoutStation(ulong constantId)
        {
            // as in uDPRE: host only (0x10C08), unknown station 0x10C07
            lock (gate)
            {
                if (!SessionReady)
                    return InvalidState;
                if (!OwnerReady)
                    return InvalidState;
                if (constantId == meCid || IndexOf(constantId) < 0)
                    return InvalidArgument;
                Start(new Pending { Kind = OpKind.Kick, Async = PiaPlugin.AsyncProcessId.Nothing, Cid = constantId });
                return Success;
            }
        }

        public static PiaPlugin.Result RequestSessionProperty()
        {
            // as in uDPRE: the property is local; completed at once
            lock (gate)
            {
                if (!SessionReady || !inRoom || roomLost || !Idle)
                    return InvalidState;
                asyncId = PiaPlugin.AsyncProcessId.RequestSessionProperty;
                asyncResult = ResultSuccess;
                asyncDone = true;
                return Success;
            }
        }

        internal static PiaPluginSession.SessionPropertyNative GetSessionProperty()
        {
            lock (gate)
            {
                if (!SessionReady || !inRoom || roomSpec == null)
                    return default(PiaPluginSession.SessionPropertyNative);
                return PropertyOf(roomId, roomSpec, stations.Count, ownerCid);
            }
        }

        public static uint GetBrowsedSessionPropertyListSize()
        {
            lock (gate)
                return SessionReady ? (uint)browsedRooms.Count : 0;
        }

        internal static PiaPluginSession.SessionPropertyNative GetBrowsedSessionProperty(uint listIndex)
        {
            lock (gate)
            {
                if (!SessionReady || listIndex >= (uint)browsedRooms.Count)
                    return default(PiaPluginSession.SessionPropertyNative);
                var r = browsedRooms[(int)listIndex];
                return PropertyOf(r.Id, r.Spec, r.Players, r.OwnerConstantId);
            }
        }

        public static PiaPlugin.Result GetConstantIdList(out IntPtr list, out int length)
        {
            // as in uDPRE: an unmanaged ulong[] of every station's constant id
            list = IntPtr.Zero; length = 0;
            lock (gate)
            {
                if (!SessionReady || !inRoom)
                    return InvalidState;
                if (stations.Count == 0)
                    return Success;
                var ids = new long[stations.Count];
                for (int i = 0; i < ids.Length; i++) ids[i] = unchecked((long)stations[i].Cid);
                var g = NewNativeGroup();
                list = AllocNative(g, ids.Length * 8);
                Marshal.Copy(ids, 0, list, ids.Length);
                length = ids.Length;
                return Success;
            }
        }

        public static bool IsHost()
        {
            lock (gate)
                return SessionReady && inRoom && !roomLost && meCid != 0 && meCid == ownerCid;
        }

        public static uint GetSessionOpenStatus()
        {
            // as in uDPRE: 1 open, 2 closed, 0 without a session
            lock (gate)
            {
                if (!SessionReady || !inRoom || roomLost || roomSpec == null)
                    return 0;
                return roomSpec.Open ? 1u : 2u;
            }
        }

        public static int GetRtt(ulong constantId)
        {
            lock (gate)
            {
                if (!SessionReady || !inRoom || IndexOf(constantId) < 0)
                    return -1;
                return constantId == meCid ? 0 : FixedRttMs;
            }
        }

        // SessionStatusNative / StationInfoNative carry private setters (the console's native fills them): set through
        // reflection on the boxed struct, as for AsyncState.result.
        internal static PiaPlugin.Result GetSessionStatus(ref PiaPluginSession.SessionStatusNative status)
        {
            // a missing session is reported as 0x10C0C (in uDPRE too)
            lock (gate)
            {
                if (!SessionReady)
                    return Make(ResultNotInitialized);
                object boxed = default(PiaPluginSession.SessionStatusNative);
                int n = inRoom ? stations.Count : 0;
                SetProp(boxed, "sessionId", inRoom ? roomId : 0u);
                SetProp(boxed, "stationNum", (ushort)n);
                SetProp(boxed, "playerNum", (ushort)n);
                SetProp(boxed, "hostConstantId", inRoom ? ownerCid : 0UL);
                SetProp(boxed, "localConstantId", inRoom ? meCid : 0UL);
                SetProp(boxed, "status", roomLost ? PiaPluginSession.Status.DisconnectedSession : inRoom ? PiaPluginSession.Status.ConnectedSession : PiaPluginSession.Status.NotConnected);
                SetProp(boxed, "disconnectReason", roomLost ? PiaPluginSession.DisconnectReason.OperationOfOther : PiaPluginSession.DisconnectReason.UnknownReason);
                if (n > 0)
                {
                    var g = NewNativeGroup();
                    int stationSize = Marshal.SizeOf(typeof(PiaPluginSession.StationInfoNative));
                    int playerSize = Marshal.SizeOf(typeof(PiaPlugin.PlayerInfoNative));
                    IntPtr list = AllocNative(g, stationSize * n);
                    for (int i = 0; i < n; i++)
                    {
                        var s = stations[i];
                        byte[] name = Encoding.UTF8.GetBytes(s.Name ?? "");
                        IntPtr pName = AllocNative(g, name.Length + 1);
                        Marshal.Copy(name, 0, pName, name.Length);
                        Marshal.WriteByte(pName, name.Length, 0);
                        var player = new PiaPlugin.PlayerInfoNative { nameStringLanguage = myLanguage, playerName = pName, playerNameSize = name.Length };
                        IntPtr pPlayer = AllocNative(g, playerSize);
                        Marshal.StructureToPtr(player, pPlayer, false);
                        object station = default(PiaPluginSession.StationInfoNative);
                        SetProp(station, "constantId", s.Cid);
                        SetProp(station, "stationIndex", s.Index);
                        SetProp(station, "playerNum", (ushort)1);
                        SetProp(station, "pStationInfoArray", pPlayer);
                        SetProp(station, "rtt", s.Cid == meCid ? 0 : FixedRttMs);
                        Marshal.StructureToPtr(station, IntPtr.Add(list, i * stationSize), false);
                    }
                    SetProp(boxed, "pStationInfoList", list);
                }
                status = (PiaPluginSession.SessionStatusNative)boxed;
                return Success;
            }
        }

        // ---- session events (PiaPlugin.GetSessionEventList) ------------------------------------------------------------------

        static readonly List<PiaPluginSession.SessionEvent> eventScratch = new List<PiaPluginSession.SessionEvent>();

        public static PiaPlugin.SessionEventListNative GetSessionEventList()
        {
            // as in uDPRE: the events since the last call, marshalled into an unmanaged array
            if (OnMain) Pump();
            lock (gate)
            {
                if (!initialized)
                    return default(PiaPlugin.SessionEventListNative);
                eventScratch.Clear();
                // leaves first (a station gone, or its index changed), then joins - in index order
                var gone = new List<KeyValuePair<ulong, int>>();
                foreach (var kv in reported)
                {
                    int now = inRoom ? IndexOf(kv.Key) : -1;
                    if (now != kv.Value) gone.Add(kv);
                }
                gone.Sort((a, b) => a.Value.CompareTo(b.Value));
                foreach (var kv in gone)
                {
                    reported.Remove(kv.Key);
                    Retire(kv.Key);
                    eventScratch.Add(new PiaPluginSession.SessionEvent { eventType = PiaPluginSession.EventType.EventLeave, constantId = kv.Key, stationIndex = kv.Value });
                }
                if (inRoom)
                {
                    foreach (var s in stations)       // (sorted by index)
                    {
                        if (reported.ContainsKey(s.Cid)) continue;
                        reported[s.Cid] = s.Index;
                        eventScratch.Add(new PiaPluginSession.SessionEvent { eventType = PiaPluginSession.EventType.EventJoin, constantId = s.Cid, stationIndex = s.Index });
                    }
                }
                if (eventScratch.Count == 0)
                    return default(PiaPlugin.SessionEventListNative);
                foreach (var ev in eventScratch)
                    Log("event to the game: station " + ev.stationIndex + (ev.eventType == PiaPluginSession.EventType.EventJoin ? " joined" : " left")
                        + (ev.constantId == meCid ? " (this station)" : ""));

                int size = Marshal.SizeOf(typeof(PiaPluginSession.SessionEvent));
                var g = NewNativeGroup();
                IntPtr array = AllocNative(g, size * eventScratch.Count);
                for (int i = 0; i < eventScratch.Count; i++)
                    Marshal.StructureToPtr(eventScratch[i], IntPtr.Add(array, i * size), false);
                object boxed = default(PiaPlugin.SessionEventListNative);
                SetProp(boxed, "pSessionEventArray", array);
                SetProp(boxed, "sessionEventNum", eventScratch.Count);
                return (PiaPlugin.SessionEventListNative)boxed;
            }
        }

        // ---- transport (PiaPluginTransport.Unreliable / Reliable) ------------------------------------------------------------

        static readonly byte[] sendScratch = new byte[MpRooms.MaxPayload];
        static byte[] recvScratch = new byte[MpRooms.MaxPayload];
        static readonly Dictionary<ushort, KeyValuePair<byte[], ulong>> heldReliable = new Dictionary<ushort, KeyValuePair<byte[], ulong>>();
        static int droppedIn;

        public static uint SendUnreliableDataSizeMax()
        {
            // as in uDPRE: 1024 with a session layer, else 0
            lock (gate)
                return SessionReady ? (uint)MpRooms.MaxPayload : 0;
        }

        /// <summary>Send (as in uDPRE): to one station (destConstantId) or to all others (toAll).</summary>
        public static PiaPlugin.Result TransportSend(bool reliable, ushort port, bool toAll, ulong destConstantId, IntPtr pData, uint dataSize)
        {
            lock (gate)
            {
                if (!SessionReady)
                    return InvalidState;
                if ((!toAll && destConstantId == 0) || dataSize > MpRooms.MaxPayload || (dataSize > 0 && pData == IntPtr.Zero))
                    return InvalidArgument;
                if (!OnMain)
                    return Make(ResultNotInCommunication);
                RefreshIfStale();
                if (!inRoom || roomLost)
                    return Make(ResultNotInCommunication);
                int to = -1;
                if (!toAll)
                {
                    to = destConstantId == meCid ? -1 : IndexOf(destConstantId);
                    if (to < 0)
                        return retired.Contains(destConstantId) ? Success : InvalidArgument;   // (a station gone: dropped)
                }
                if (solo)
                    return Success;                   // (a private room has no other station: nothing to deliver, nothing sent)
                ReadGameBytes(pData, sendScratch, (int)dataSize);
                if (!MpRooms.Send(reliable, port, to, sendScratch, 0, (int)dataSize))
                    return reliable ? Make(ResultBufferIsFull) : Success;   // (unreliable: lost, as on a network)
                return Success;
            }
        }

        /// <summary>ReadySend (as in uDPRE): can a packet go to this station now?</summary>
        public static PiaPlugin.Result ReliableReadySend(ulong destConstantId, uint dataSize)
        {
            lock (gate)
            {
                if (!SessionReady)
                    return InvalidState;
                if (dataSize > MpRooms.MaxPayload)
                    return InvalidArgument;
                if (OnMain) RefreshIfStale();
                if (!inRoom || roomLost)
                    return Make(ResultNotInCommunication);
                if (destConstantId == meCid || IndexOf(destConstantId) < 0)
                    return retired.Contains(destConstantId) ? Success : InvalidArgument;
                return Success;
            }
        }

        /// <summary>ReadyReceive (as in uDPRE): a reliable packet for this port is waiting. The packet
        /// is taken from MpRooms now (checked like any other) and held for the Receive that follows.</summary>
        public static PiaPlugin.Result ReliableReadyReceive(ushort port)
        {
            lock (gate)
            {
                if (!SessionReady)
                    return InvalidState;
                if (!OnMain)
                    return Make(ResultNoData);
                if (heldReliable.TryGetValue(port, out var held))
                {
                    // (its sender may have left since: then it is dropped and the next packet looked for)
                    RefreshIfStale();
                    if (IndexOf(held.Value) >= 0)
                        return Success;
                    heldReliable.Remove(port);
                    Drop("a held packet's station left");
                }
                if (!Fetch(true, port, MpRooms.MaxPayload, out int len, out ulong src))
                    return Make(ResultNoData);
                var copy = new byte[len];
                Buffer.BlockCopy(recvScratch, 0, copy, 0, len);
                heldReliable[port] = new KeyValuePair<byte[], ulong>(copy, src);
                return Success;
            }
        }

        /// <summary>Receive (as in uDPRE): the next packet for (kind, port) into the game's buffer -
        /// never more than recvBufSize bytes; a packet that does not fit is dropped, not left at the head.</summary>
        public static PiaPlugin.Result TransportReceive(bool reliable, ushort port, out ulong srcConstantId, IntPtr pRecvBuf, out uint recvDataSize, uint recvBufSize)
        {
            srcConstantId = 0; recvDataSize = 0;
            lock (gate)
            {
                if (!SessionReady)
                    return InvalidState;
                if (pRecvBuf == IntPtr.Zero)
                    return InvalidArgument;
                if (!OnMain)
                    return Make(ResultNoData);
                int cap = (int)Math.Min(recvBufSize, (uint)MpRooms.MaxPayload);
                if (reliable && heldReliable.TryGetValue(port, out var held))
                {
                    heldReliable.Remove(port);
                    RefreshIfStale();
                    if (held.Key.Length <= cap && IndexOf(held.Value) >= 0)
                    {
                        WriteGameBytes(pRecvBuf, recvBufSize, held.Key, held.Key.Length);
                        srcConstantId = held.Value;
                        recvDataSize = (uint)held.Key.Length;
                        return Success;
                    }
                    Drop("a held packet no longer fits or its station left");
                }
                if (!Fetch(reliable, port, cap, out int len, out ulong src))
                    return Make(ResultNoData);
                WriteGameBytes(pRecvBuf, recvBufSize, recvScratch, len);
                srcConstantId = src;
                recvDataSize = (uint)len;
                return Success;
            }
        }

        // the next acceptable packet for (kind, port) into recvScratch (at most cap bytes; MpRooms drops larger ones)
        static bool Fetch(bool reliable, ushort port, int cap, out int len, out ulong src)
        {
            len = 0; src = 0;
            RefreshIfStale();
            if (!inRoom || roomLost || solo)
                return false;                         // (solo: nobody to receive from)
            if (recvScratch.Length != cap)
                recvScratch = new byte[cap];
            for (int guard = 0; guard < 1024; guard++)
            {
                if (!MpRooms.Receive(reliable, port, recvScratch, out len, out src))
                    return false;
                if (IndexOf(src) < 0)
                {
                    Refresh();
                    if (IndexOf(src) < 0) { Drop("a packet from a station not in the room"); continue; }
                }
                if (src == meCid) { Drop("a packet stamped with this station"); continue; }
                if (!reliable && len > INL1.IlcaNetPacket.UserDataMaxUn) { Drop("an unreliable packet of " + len + " bytes"); continue; }
                return true;
            }
            return false;
        }

        static void Drop(string why)
        {
            droppedIn++;
            if (droppedIn == 1 || droppedIn % 50 == 0)
                Log("dropped " + why + " (" + droppedIn + ")");
        }

        // ---- INL1.IlcaNetNative.INLpia* (as in uDPRE: the session layer, else the "no session" values) -----------------

        public static int InlStatus()
        {
            // pia Status: 1 ConnectedSession, 4 DisconnectedSession, 0 NotConnected
            lock (gate)
            {
                if (!SessionLayer) return -1;
                if (roomLost) return (int)PiaPluginSession.Status.DisconnectedSession;
                return inRoom ? (int)PiaPluginSession.Status.ConnectedSession : (int)PiaPluginSession.Status.NotConnected;
            }
        }

        public static int InlSessionId()
        {
            lock (gate)
                return !SessionLayer ? -1 : inRoom ? unchecked((int)roomId) : 0;
        }

        public static int InlIsHost()
        {
            lock (gate)
                return !SessionLayer ? -1 : inRoom && !roomLost && meCid != 0 && meCid == ownerCid ? 1 : 0;
        }

        public static int InlHostStationIndex()
        {
            lock (gate)
                return SessionLayer && inRoom ? IndexOf(ownerCid) : -1;
        }

        public static int InlThisStationIndex()
        {
            lock (gate)
                return SessionLayer && inRoom ? IndexOf(meCid) : -1;
        }

        public static ulong InlHostConstantId()
        {
            lock (gate)
                return SessionLayer && inRoom ? ownerCid : 0;
        }

        public static ulong InlThisConstantId()
        {
            lock (gate)
                return SessionLayer && inRoom ? meCid : 0;
        }

        /// <summary>A station's index (IlcaNetTransport.Recv turns a packet's sender into PacketReader.FromStationIndex with
        /// this). Unknown -> -1 like "no session" (never uDPRE's -2); Receive only hands out senders that are stations.</summary>
        public static int InlStationIndex(ulong constantId)
        {
            lock (gate)
                return SessionLayer && inRoom ? IndexOf(constantId) : -1;
        }

        public static ulong InlConstantId(uint index)
        {
            lock (gate)
            {
                if (SessionLayer && inRoom)
                    foreach (var s in stations)
                        if (s.Index == index) return s.Cid;
                return unchecked((ulong)-1L);
            }
        }

        public static int InlStationNum()
        {
            lock (gate)
                return !SessionLayer ? -1 : inRoom ? stations.Count : 0;
        }

        public static int InlPlayerInfo(ulong constantId, byte[] name, ref byte lang, ref uint nameBytes)
        {
            // as in uDPRE: the name as UTF-8, cut to name.Length - 1 bytes, NUL-terminated; the size with the
            // NUL (IlcaNetSession.NetGamerNameGet copies nameBytes - 1 bytes out of `name`)
            lock (gate)
            {
                if (!SessionLayer || !inRoom || name == null || name.Length == 0)
                    return -1;
                int at = stations.FindIndex(s => s.Cid == constantId);
                if (at < 0)
                    return -1;
                byte[] utf8 = Encoding.UTF8.GetBytes(stations[at].Name ?? "");
                int n = Utf8Fit(utf8, name.Length - 1);
                Buffer.BlockCopy(utf8, 0, name, 0, n);
                name[n] = 0;
                nameBytes = (uint)(n + 1);
                lang = myLanguage;
                return 0;
            }
        }

        public static int InlConstantIdArray(ulong[] ids)
        {
            // every station's constant id in index order, zero-terminated when there is room
            lock (gate)
            {
                if (!SessionLayer || ids == null)
                    return -1;
                int n = 0;
                if (inRoom)
                    foreach (var s in stations)
                        if (n < ids.Length) ids[n++] = s.Cid;
                if (n < ids.Length) ids[n] = 0;
                return n;
            }
        }

        public static int InlRttArray(int[] rtt, int maxStation)
        {
            // as in uDPRE: -1 everywhere, then each station's RTT at its index; returns the largest
            lock (gate)
            {
                if (!SessionLayer || rtt == null)
                    return -1;
                int n = Math.Min(rtt.Length, Math.Max(0, maxStation));
                for (int i = 0; i < n; i++) rtt[i] = -1;
                int max = -1;
                if (inRoom)
                    foreach (var s in stations)
                    {
                        if (s.Index >= n) continue;
                        int v = s.Cid == meCid ? 0 : FixedRttMs;
                        rtt[s.Index] = v;
                        if (v > max) max = v;
                    }
                return max;
            }
        }

        public static int InlTurnByIndex(uint index)
        {
            // as in uDPRE: 0 for a station (no TURN relay here); unknown -> -1
            lock (gate)
            {
                if (!SessionLayer || !inRoom) return -1;
                foreach (var s in stations) if (s.Index == index) return 0;
                return -1;
            }
        }

        public static int InlTurnByConstantId(ulong constantId)
        {
            lock (gate)
                return SessionLayer && inRoom && IndexOf(constantId) >= 0 ? 0 : -1;
        }

        // ---- the pump: every MpRooms operation, on the main thread ------------------------------------------------------------

        struct PumpLoop { }      // (the PlayerLoop entry's marker type)

        static void InstallPump()
        {
            // a PlayerLoop entry at the end of Update: operations progress and rooms are left even while the game only polls
            // from its worker threads (GS_*WaitWorker) or has finalized the framework there
            try
            {
                PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
                if (loop.subSystemList == null)
                    return;
                for (int i = 0; i < loop.subSystemList.Length; i++)
                {
                    if (loop.subSystemList[i].type != typeof(UnityEngine.PlayerLoop.Update))
                        continue;
                    PlayerLoopSystem update = loop.subSystemList[i];
                    PlayerLoopSystem[] subs = update.subSystemList ?? Array.Empty<PlayerLoopSystem>();
                    foreach (var s in subs)
                        if (s.type == typeof(PumpLoop)) return;
                    var list = new List<PlayerLoopSystem>(subs);
                    list.Add(new PlayerLoopSystem { type = typeof(PumpLoop), updateDelegate = Pump });
                    update.subSystemList = list.ToArray();
                    loop.subSystemList[i] = update;
                    PlayerLoop.SetPlayerLoop(loop);
                    return;
                }
            }
            catch (Exception e)
            {
                Log("could not add the pump to the player loop: " + e.GetType().Name);
            }
        }

        /// <summary>Main thread: start / progress the MpRooms operation, leave a room no longer wanted, refresh the room as
        /// the game sees it, notice a room that ended under us.</summary>
        public static void Pump()
        {
            if (!OnMain || !everLinked)
                return;
            lock (gate)
            {
                try
                {
                    if (!initialized && !wantLeave && !MpRooms.InRoom && !SoloRoom.InRoom)
                        return;                       // (idle after the framework was finalized)
                    liveCached = SessionLive();
                    if (!solo)
                        MpRooms.TakeEvents();         // (the events are the station differences, see GetSessionEventList)
                    if (SoloRoom.InRoom && (!solo || !WantRoom()))
                    {
                        Log("leaving the private room " + SoloRoom.RoomId);
                        SoloRoom.Leave();
                    }
                    if (MpRooms.InRoom && (solo || wantLeave || !WantRoom()))
                    {
                        Log("leaving room " + MpRooms.RoomId);
                        bool busy = MpRooms.OpState == MpRooms.Op.Busy;
                        MpRooms.Leave();                  // (sets MpRooms' OpState to Done: a running operation starts again)
                        if (busy && pending != null && pending.Started && !solo)
                            pending.Started = false;
                    }
                    wantLeave = false;
                    Refresh();
                    Progress();
                    Refresh();
                    DetectLost();
                }
                catch (Exception e)
                {
                    Log("pump: " + e.GetType().Name + " " + e.Message);
                }
            }
        }

        static bool Idle { get { return pending == null && asyncDone; } }
        static bool OwnerReady { get { return SessionReady && inRoom && !roomLost && Idle && roomSpec != null && meCid != 0 && meCid == ownerCid; } }

        static bool WantRoom()
        {
            if (!initialized || !linked) return false;
            if (pending != null && (pending.Kind == OpKind.Create || pending.Kind == OpKind.Join || pending.Kind == OpKind.RandomJoin || pending.Kind == OpKind.RandomCreate))
                return true;
            return joinState >= PiaPlugin.State.SessionJoined && !roomLost;
        }

        static void Start(Pending p)
        {
            pending = p;
            if (p.Async != PiaPlugin.AsyncProcessId.Nothing)
            {
                asyncId = p.Async;
                asyncResult = ResultSuccess;
                asyncDone = false;
            }
            if (OnMain) Pump();
        }

        static void Finish(uint result)
        {
            var p = pending;
            pending = null;
            if (p == null) return;
            if (result != ResultSuccess)
                Log(p.Kind + " failed: 0x" + result.ToString("X"));
            if (p.Async != PiaPlugin.AsyncProcessId.Nothing && asyncId == p.Async && !asyncDone)
            {
                asyncResult = result;
                asyncDone = true;
            }
        }

        static void Progress()
        {
            for (int guard = 0; guard < 8 && pending != null; guard++)
            {
                var p = pending;
                if (!p.Started)
                {
                    p.Started = true;
                    p.Since = clock.ElapsedMilliseconds;
                    StartRooms(p);
                }
                switch (solo ? SoloRoom.OpState : MpRooms.OpState)
                {
                    case MpRooms.Op.Busy:
                        if (clock.ElapsedMilliseconds - p.Since > OpTimeoutSeconds * 1000)
                        {
                            Log(p.Kind + ": no answer from the session host");
                            Finish(ResultTimeout);
                        }
                        return;
                    case MpRooms.Op.Done:
                        OnDone(p);
                        break;
                    default:
                        OnFailed(p, solo ? SoloRoom.OpResult : MpRooms.OpResult);
                        break;
                }
                if (pending == p && p.Started)
                    return;                           // (waiting for MpRooms)
            }
        }

        static void StartRooms(Pending p)
        {
            if (solo)
            {
                SoloRoom.Start(p.Kind, p.Spec);
                return;
            }
            switch (p.Kind)
            {
                case OpKind.Create:
                case OpKind.RandomCreate:
                    Log("creating a room (mode " + p.Spec.GameMode + ", " + p.Spec.MinPlayers + "-" + p.Spec.MaxPlayers + (p.Code != null ? ", with a code" : "") + ")");
                    MpRooms.Create(p.Spec, p.Code);
                    break;
                case OpKind.Join:
                case OpKind.RandomJoin:
                    Log("joining room " + p.RoomId);
                    MpRooms.Join(p.RoomId, p.Code);
                    break;
                case OpKind.Browse:
                case OpKind.RandomBrowse:
                    MpRooms.Browse(p.Filter.GameMode, ExactAttributes(p.Filter));
                    break;
                case OpKind.Update:
                    MpRooms.Update(p.Spec);
                    break;
                case OpKind.Kick:
                    MpRooms.Kick(p.Cid);
                    break;
            }
        }

        static void OnDone(Pending p)
        {
            switch (p.Kind)
            {
                case OpKind.Browse:
                    BrowsedFrom(p.Filter, browsedRooms);
                    browseCode = p.Filter.Code;
                    Log("browsed " + browsedRooms.Count + " room(s)");
                    Finish(ResultSuccess);
                    break;
                case OpKind.RandomBrowse:
                {
                    var found = new List<MpRooms.RoomInfo>();
                    // (the random join's own tests come before the result cap: a closed room listed first does not take the slot)
                    BrowsedFrom(p.Filter, found, r => r.Spec.Open && r.Players < r.Spec.MaxPlayers && r.Spec.HasLinkCode == (p.Code != null));
                    p.Candidates = found;
                    p.Next = 0;
                    NextRandom(p);
                    break;
                }
                case OpKind.Create:
                case OpKind.Join:
                case OpKind.RandomJoin:
                case OpKind.RandomCreate:
                    Refresh();
                    if (inRoom)
                    {
                        joinState = PiaPlugin.State.SessionJoined;
                        roomLost = false;
                        dispatchError = 0;
                        Log("in room " + roomId + " as station " + IndexOf(meCid) + " of " + stations.Count + (meCid == ownerCid ? " (host)" : ""));
                        Finish(ResultSuccess);
                    }
                    else
                    {
                        Finish(ResultJoinRequestDenied);      // (done without a usable room: an index outside the game's range)
                    }
                    break;
                default:
                    Finish(ResultSuccess);
                    break;
            }
        }

        static void OnFailed(Pending p, string why)
        {
            if (p.Kind == OpKind.RandomJoin && (why == "full" || why == "closed" || why == "gone" || why == "code"))
            {
                NextRandom(p);                        // (another candidate, else create)
                return;
            }
            Finish(MapFailure(why));
        }

        static void NextRandom(Pending p)
        {
            if (p.Candidates != null && p.Next < p.Candidates.Count)
            {
                p.Kind = OpKind.RandomJoin;
                p.RoomId = p.Candidates[p.Next++].Id;
            }
            else
            {
                p.Kind = OpKind.RandomCreate;
            }
            p.Started = false;
        }

        static uint MapFailure(string why)
        {
            switch (why)
            {
                case "full": return ResultMatchmakeSessionIsFull;
                case "closed": return ResultSessionIsClosed;
                case "code": return ResultSessionUserPasswordUnmatch;
                case "gone": return ResultSessionIsNotFound;
                case "session": return ResultNetworkConnectionIsLost;
                default: return ResultJoinRequestDenied;        // refused, limit, invalid, busy
            }
        }

        /// <summary>The room ended under us (its owner left, we were removed, or our index is unusable) or the multiplayer
        /// session itself ended: a dispatch error until HandleErrorAsync (as in uDPRE: 0x8C78 for a lost host).</summary>
        static void DetectLost()
        {
            if (!initialized || !linked)
                return;
            bool joining = pending != null && (pending.Kind == OpKind.Create || pending.Kind == OpKind.Join || pending.Kind == OpKind.RandomJoin || pending.Kind == OpKind.RandomCreate);
            if (!roomLost && joinState >= PiaPlugin.State.SessionJoined && !inRoom && !joining)
            {
                roomLost = true;
                dispatchError = liveCached || solo ? ResultSessionConnectionIsLostByHost : ResultNetworkConnectionIsLost;
                Log("the room ended (" + (solo ? "the private room is gone" : liveCached ? "closed by the session host" : "the multiplayer session ended") + ")");
                if (pending != null)
                    Finish(dispatchError);
            }
            if (!solo && !liveCached && dispatchError == 0)
            {
                // (ShutdownNetwork: the game unwinds to 0, which unlinks; Pia reports a lost network the same way)
                dispatchError = ResultNetworkConnectionIsLost;
                Log("the multiplayer session ended");
                if (pending != null)
                    Finish(dispatchError);
            }
        }

        /// <summary>Leave the room (when dropping below SessionJoined) and unwind the join state (as in uDPRE).</summary>
        static void Descend(PiaPlugin.State target)
        {
            if (target < PiaPlugin.State.SessionJoined)
            {
                if (pending != null)
                {
                    Log(pending.Kind + " cancelled");
                    var p = pending;
                    pending = null;
                    if (p.Async != PiaPlugin.AsyncProcessId.Nothing && asyncId == p.Async)
                    {
                        // (Ours: uDPRE reports success for the cut operation - a create that made no usable room read as done.
                        // Not in communication: a failure whose handling type is Ignorable, so no error screen on the way down)
                        asyncResult = ResultNotInCommunication;
                        asyncDone = true;
                    }
                }
                roomLost = false;
                dispatchError = 0;
                if (linked && solo)
                    SoloRoom.Leave();                 // (this machine only: left at once, from any thread)
                else if (linked)
                    wantLeave = true;
                ClearRoom();
                browsedRooms.Clear();
                browseCode = null;
            }
            if (target < joinState)
                joinState = target;
            if (target == PiaPlugin.State.NotInitialized)
            {
                linked = false;
                solo = false;
            }
            if (OnMain) Pump();
        }

        static void ResetLink()
        {
            if (solo) SoloRoom.Leave();
            linked = false;
            solo = false;
            roomLost = false;
            dispatchError = 0;
            pending = null;
            ClearRoom();
            reported.Clear();
            browsedRooms.Clear();
            browseCode = null;
            randomSpec = null; randomCode = null; randomFilter = null;
            stationLimit = MpProtocol.MaxPlayers;
            browsedListMax = 0;
        }

        static void ClearRoom()
        {
            inRoom = false;
            roomId = 0;
            roomSpec = null;
            meCid = ownerCid = 0;
            stations.Clear();
            heldReliable.Clear();
        }

        static void RefreshIfStale()
        {
            if (UnityEngine.Time.frameCount != refreshedFrame)
                Refresh();
        }

        /// <summary>Main thread: the room as the game may see it - only while one is wanted, only stations whose index the
        /// game can use (below the transport's stationNumMax), this station and the owner among them.</summary>
        static void Refresh()
        {
            refreshedFrame = UnityEngine.Time.frameCount;
            var me = solo ? SoloRoom.Me : MpRooms.Me;
            var owner = solo ? SoloRoom.Owner : MpRooms.Owner;
            bool there = solo ? SoloRoom.InRoom : MpRooms.InRoom;
            uint id = solo ? SoloRoom.RoomId : MpRooms.RoomId;
            bool usable = WantRoom() && there && me != null && owner != null
                          && me.Index >= 0 && me.Index < stationLimit && owner.Index >= 0 && owner.Index < stationLimit;
            if (!usable)
            {
                if (inRoom && there && WantRoom())
                    Log("room " + id + ": this station or the host is outside the game's " + stationLimit + " stations");
                ClearRoom();
                return;
            }
            if (inRoom && id != roomId)
                heldReliable.Clear();
            inRoom = true;
            roomId = id;
            roomSpec = solo ? SoloRoom.RoomSpec : MpRooms.RoomSpec;
            meCid = me.ConstantId;
            ownerCid = owner.ConstantId;
            stations.Clear();
            foreach (var s in solo ? SoloRoom.Stations : MpRooms.Stations)
                if (s != null && s.Index >= 0 && s.Index < stationLimit)
                    stations.Add(new StationView { Index = s.Index, Cid = s.ConstantId, Name = s.Name });
            stations.Sort((a, b) => a.Index.CompareTo(b.Index));
        }

        static int IndexOf(ulong cid)
        {
            if (cid == 0) return -1;
            foreach (var s in stations)
                if (s.Cid == cid) return s.Index;
            return -1;
        }

        static void Retire(ulong cid)
        {
            if (retired.Count >= 256) retired.Clear();
            retired.Add(cid);
        }

        // ---- solo local: this machine's private room ---------------------------------------------------------------------------

        /// <summary>The private room of a Local join process without an MpSession: MpRooms' operations answered at once on
        /// this machine - one station (this one, the owner, a random constant id per room), a browse that finds nobody (no
        /// one in range), a join that finds no room, an update / open / close kept in the room's spec, a kick with nobody to
        /// kick. No network, no MpSession, nothing sent or received. Used only under PcPia's gate.</summary>
        static class SoloRoom
        {
            static MpRooms.Station me;
            static MpRooms.Spec spec;
            static uint id;
            static readonly List<MpRooms.Station> list = new List<MpRooms.Station>();

            public static MpRooms.Op OpState { get; private set; }
            public static string OpResult { get; private set; }
            public static bool InRoom => me != null;
            public static uint RoomId => me != null ? id : 0;
            public static MpRooms.Spec RoomSpec => me != null ? spec : null;
            public static IReadOnlyList<MpRooms.Station> Stations => list;
            public static MpRooms.Station Me => me;
            public static MpRooms.Station Owner => me;

            public static void Start(OpKind kind, MpRooms.Spec s)
            {
                OpResult = null;
                OpState = MpRooms.Op.Done;
                switch (kind)
                {
                    case OpKind.Create:
                    case OpKind.RandomCreate:
                        list.Clear();
                        spec = s != null ? CopySpec(s) : new MpRooms.Spec();
                        id = (uint)(Random64() >> 33) | 1u;
                        me = new MpRooms.Station { Index = 0, ConstantId = Random64() | 1UL, Name = OwnName(), Slot = 0 };
                        list.Add(me);
                        Log("private room " + id + " (mode " + spec.GameMode + ", up to " + spec.MaxPlayers + "): this station alone");
                        break;
                    case OpKind.Browse:
                    case OpKind.RandomBrowse:
                        break;                            // (nobody in range: BrowsedFrom lists nothing while solo)
                    case OpKind.Join:
                    case OpKind.RandomJoin:
                        Fail("gone");
                        break;
                    case OpKind.Update:
                        if (me == null || s == null) Fail("invalid");
                        else spec = CopySpec(s);
                        break;
                    default:                              // Kick: no other station
                        Fail("invalid");
                        break;
                }
            }

            public static void Leave()
            {
                me = null;
                spec = null;
                id = 0;
                list.Clear();
                OpState = MpRooms.Op.Done;
            }

            static void Fail(string why)
            {
                OpState = MpRooms.Op.Failed;
                OpResult = why;
            }

            static ulong Random64()
            {
                var b = new byte[8];
                using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
                return BitConverter.ToUInt64(b, 0);
            }

            // this player's name, as the console's Pia reports its own station (MpRooms cleans every station name the same way)
            static string OwnName()
            {
                try { return MpText.Clean(PlayerWork.userName ?? "", MpText.MaxName); }
                catch (Exception) { return ""; }
            }
        }

        // ---- the game's settings -> MpRooms ---------------------------------------------------------------------------------

        const int MaxCodeBytes = 32 * 4 + 1;      // a keyword of up to 32 characters (SessionMatchmakeKeywordLength), UTF-8

        /// <summary>The room's code from a session user password (<= 8 characters) or a matchmake keyword (<= 32): longer than
        /// MpRooms.MaxLinkCode -> 8 characters of its SHA-256, the same on every game.</summary>
        static string LinkCodeOf(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            if (s.Length <= MpRooms.MaxLinkCode) return s;
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(s))).Substring(0, MpRooms.MaxLinkCode);
        }

        // the private keyword pointers (no getter; uDPRE read the setting's private fields by reflection too)
        static readonly FieldInfo createKeyword = typeof(PiaPluginSession.CreateSessionSettingNative).GetField("pMmatchmakeKeyword", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo searchKeyword = typeof(PiaPluginSession.SessionSearchCriteriaNative).GetField("pMmatchmakeKeyword", BindingFlags.Instance | BindingFlags.NonPublic);

        static IntPtr PrivatePtr(FieldInfo f, object o)
        {
            try { return f != null && o != null ? (IntPtr)f.GetValue(o) : IntPtr.Zero; }
            catch (Exception) { return IntPtr.Zero; }
        }

        /// <summary>CreateSessionSettingNative -> MpRooms.Spec (as in uDPRE). CondMask: 0 game mode, 1 min,
        /// 2 max, 3 application data, 4 open, 12 password, 13 keyword, 14 attributes.</summary>
        static MpRooms.Spec SpecOf(PiaPluginSession.CreateSessionSettingNative s, out string code)
        {
            uint m = s.setCondMask;
            var spec = new MpRooms.Spec();
            spec.GameMode = s.gameMode;
            int max = (m & (1u << 2)) != 0 ? s.participantNumMax : stationLimit;
            max = Clamp(max, 2, Math.Min(MpProtocol.MaxPlayers, stationLimit));
            int min = (m & (1u << 1)) != 0 ? s.participantNumMin : 2;
            spec.MaxPlayers = (ushort)max;
            spec.MinPlayers = (ushort)Clamp(min, 1, max);
            spec.Open = (m & (1u << 4)) == 0 || s.isOpenSession;
            spec.AppData = ReadGameBytes(s.pApplicationData, Clamp(s.applicationDataSize, 0, MpRooms.MaxAppData));
            if ((m & (1u << 14)) != 0)
                spec.Attributes = ReadAttributes(s.pAttributeArray, s.attributeNum, null);
            string password = (m & (1u << 12)) != 0 ? ReadGameUtf8(s.pSessionUserPassword, MaxCodeBytes) : null;
            string keyword = (m & (1u << 13)) != 0 ? ReadGameUtf8(PrivatePtr(createKeyword, s), MaxCodeBytes) : null;
            code = LinkCodeOf(!string.IsNullOrEmpty(password) ? password : keyword);
            spec.HasLinkCode = code != null;
            return spec;
        }

        /// <summary>SessionSearchCriteriaNative -> a filter (as in uDPRE): game mode, player limits, opened /
        /// vacant only, attribute ranges, without passwords, the keyword, the result size.</summary>
        static Filter FilterOf(PiaPluginSession.SessionSearchCriteriaNative c)
        {
            var f = new Filter
            {
                GameMode = c.gameMode,
                Min = c.participantNumMin,
                Max = c.participantNumMax,
                OpenedOnly = c.isOpenedOnly,
                VacantOnly = c.isVacantOnly,
                ExcludeCode = c.isExcludeUserPasswordSet,
                ResultMax = c.resultSize > 0 && c.resultSize < int.MaxValue ? (int)c.resultSize : 0,
            };
            if (c.pAttributeRangeArray != IntPtr.Zero && c.attributeRangeNum > 0)
            {
                int n = Math.Min(c.attributeRangeNum, 16);
                uint[] v = ReadGameUInts(c.pAttributeRangeArray, n * 3);     // AttributeRange {index, min, max}
                for (int i = 0; i < n; i++)
                {
                    uint index = v[i * 3];
                    if (index >= MpRooms.MaxAttributes) continue;
                    f.AttrSet[index] = true;
                    f.AttrMin[index] = v[i * 3 + 1];
                    f.AttrMax[index] = v[i * 3 + 2];
                }
            }
            object boxed = c;
            f.Code = LinkCodeOf(ReadGameUtf8(PrivatePtr(searchKeyword, boxed), MaxCodeBytes));
            return f;
        }

        // the attributes MpRooms can filter on itself (an exact value); ranges are checked here (BrowsedFrom)
        static uint[] ExactAttributes(Filter f)
        {
            var a = new uint[MpRooms.MaxAttributes];
            for (int i = 0; i < a.Length; i++)
                if (f.AttrSet[i] && f.AttrMin[i] == f.AttrMax[i]) a[i] = f.AttrMin[i];
            return a;
        }

        // (eligible: a further test a room must pass before it counts against the result cap - random join's open, vacant rooms)
        static void BrowsedFrom(Filter f, List<MpRooms.RoomInfo> into, Predicate<MpRooms.RoomInfo> eligible = null)
        {
            into.Clear();
            if (solo)
                return;                               // (a private room browses nothing: nobody in range)
            int limit = MpRooms.MaxRoomsListed;
            if (f.ResultMax > 0) limit = Math.Min(limit, f.ResultMax);
            if (browsedListMax > 0) limit = Math.Min(limit, browsedListMax);
            foreach (var r in MpRooms.Browsed)
            {
                if (into.Count >= limit) break;
                if (r == null || r.Spec == null || r.Spec.GameMode != f.GameMode) continue;
                if (f.OpenedOnly && !r.Spec.Open) continue;
                if (f.VacantOnly && r.Players >= r.Spec.MaxPlayers) continue;
                if (f.Min > 0 && r.Spec.MaxPlayers < f.Min) continue;
                if (f.Max > 0 && r.Spec.MaxPlayers > f.Max) continue;
                if (f.Code != null ? !r.Spec.HasLinkCode : f.ExcludeCode && r.Spec.HasLinkCode) continue;
                bool ok = true;
                for (int i = 0; i < MpRooms.MaxAttributes && ok; i++)
                {
                    if (!f.AttrSet[i]) continue;
                    uint v = r.Spec.Attributes != null && i < r.Spec.Attributes.Length ? r.Spec.Attributes[i] : 0;
                    ok = v >= f.AttrMin[i] && v <= f.AttrMax[i];
                }
                if (ok && (eligible == null || eligible(r))) into.Add(r);
            }
        }

        // {index, value} pairs (CreateSessionSetting.Attribute / UpdateSessionSetting.Attribute) -> attribute values by index
        static uint[] ReadAttributes(IntPtr p, int count, uint[] start)
        {
            var a = new uint[MpRooms.MaxAttributes];
            if (start != null) Array.Copy(start, a, Math.Min(start.Length, a.Length));
            if (p == IntPtr.Zero || count <= 0) return a;
            int n = Math.Min(count, 16);
            uint[] v = ReadGameUInts(p, n * 2);
            for (int i = 0; i < n; i++)
                if (v[i * 2] < MpRooms.MaxAttributes) a[v[i * 2]] = v[i * 2 + 1];
            return a;
        }

        static MpRooms.Spec CopySpec(MpRooms.Spec s)
        {
            return new MpRooms.Spec
            {
                GameMode = s.GameMode,
                MinPlayers = s.MinPlayers,
                MaxPlayers = s.MaxPlayers,
                Open = s.Open,
                Attributes = s.Attributes != null ? (uint[])s.Attributes.Clone() : Array.Empty<uint>(),
                AppData = s.AppData != null ? (byte[])s.AppData.Clone() : Array.Empty<byte>(),
                HasLinkCode = s.HasLinkCode,
            };
        }

        static PiaPluginSession.SessionPropertyNative PropertyOf(uint id, MpRooms.Spec spec, int players, ulong owner)
        {
            // (as in uDPRE) applicationData is the 512-byte array SessionProperty copies
            // applicationDataSize bytes from
            var p = new PiaPluginSession.SessionPropertyNative();
            p.gameMode = spec.GameMode;
            p.sessionId = id;
            p.currentParticipantNum = (ushort)Clamp(players, 0, spec.MaxPlayers);
            p.participantNumMin = spec.MinPlayers;
            p.participantNumMax = spec.MaxPlayers;
            p.isOpened = spec.Open;
            p.isRestrictedByUserPassword = spec.HasLinkCode;
            p.applicationData = new byte[MpRooms.MaxAppData];
            int n = spec.AppData != null ? Math.Min(spec.AppData.Length, p.applicationData.Length) : 0;
            if (n > 0) Buffer.BlockCopy(spec.AppData, 0, p.applicationData, 0, n);
            p.applicationDataSize = (uint)n;
            p.targetConstantId = owner;
            return p;
        }

        static int Clamp(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }

        // the longest prefix of a UTF-8 string within max bytes that does not cut a character
        static int Utf8Fit(byte[] s, int max)
        {
            if (max <= 0) return 0;
            if (s.Length <= max) return s.Length;
            int n = max;
            while (n > 0 && (s[n] & 0xC0) == 0x80) n--;
            return n;
        }

        static void SetProp(object boxed, string name, object value)
        {
            PropertyInfo p = boxed.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null) p.SetValue(boxed, value, null);
        }

        // ---- the bridge: game-provided memory (IntPtr + size), explicit bounds, nothing else uses Marshal -------------------

        static byte[] ReadGameBytes(IntPtr p, int n)
        {
            if (p == IntPtr.Zero || n <= 0) return Array.Empty<byte>();
            var b = new byte[n];
            Marshal.Copy(p, b, 0, n);
            return b;
        }

        static void ReadGameBytes(IntPtr p, byte[] into, int n)
        {
            if (p == IntPtr.Zero || n <= 0) return;
            if (n > into.Length) throw new ArgumentOutOfRangeException(nameof(n));
            Marshal.Copy(p, into, 0, n);
        }

        static uint[] ReadGameUInts(IntPtr p, int n)
        {
            var v = new uint[Math.Max(0, n)];
            if (p == IntPtr.Zero || n <= 0) return v;
            var i32 = new int[n];
            Marshal.Copy(p, i32, 0, n);
            for (int i = 0; i < n; i++) v[i] = unchecked((uint)i32[i]);
            return v;
        }

        // a NUL-terminated UTF-8 string written by UnmanagedMemoryManager.WriteUtf8, read up to maxBytes
        static string ReadGameUtf8(IntPtr p, int maxBytes)
        {
            if (p == IntPtr.Zero) return null;
            var b = new List<byte>();
            for (int i = 0; i < maxBytes; i++)
            {
                byte c = Marshal.ReadByte(p, i);
                if (c == 0) break;
                b.Add(c);
            }
            return Encoding.UTF8.GetString(b.ToArray());
        }

        /// <summary>Copy into the game's buffer: never more than its size.</summary>
        static void WriteGameBytes(IntPtr dst, uint dstSize, byte[] src, int len)
        {
            if (len < 0 || len > src.Length || (uint)len > dstSize) throw new ArgumentOutOfRangeException(nameof(len));
            if (len > 0) Marshal.Copy(src, 0, dst, len);
        }

        // unmanaged lists handed to the game: a group per call, freed once 8 newer groups exist (the game reads a list right
        // after the call returns, possibly on another thread)
        static readonly Queue<List<IntPtr>> nativeGroups = new Queue<List<IntPtr>>();

        static List<IntPtr> NewNativeGroup()
        {
            var g = new List<IntPtr>();
            nativeGroups.Enqueue(g);
            while (nativeGroups.Count > 8)
                foreach (var p in nativeGroups.Dequeue()) Marshal.FreeHGlobal(p);
            return g;
        }

        static IntPtr AllocNative(List<IntPtr> group, int bytes)
        {
            IntPtr p = Marshal.AllocHGlobal(Math.Max(1, bytes));
            group.Add(p);
            return p;
        }

        static void FreeNativeAll()
        {
            while (nativeGroups.Count > 0)
                foreach (var p in nativeGroups.Dequeue()) Marshal.FreeHGlobal(p);
        }
    }
}
#endif
