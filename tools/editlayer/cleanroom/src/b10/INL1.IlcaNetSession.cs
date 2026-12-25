// Static fields with their first values (declared here, not in the host part), the static constructor and some methods of the session.

namespace INL1
{
    public partial class IlcaNetSession : global::INL1.IlcaNetBase
    {
        // ---- Static field initialisers (declaration order of the .cctor spec) ----
        private static global::INL1.IlcaNetSessionSetting sampleset = new global::INL1.IlcaNetSessionSetting();
        private static global::INL1.IlcaNetSessionState netSessionState = global::INL1.IlcaNetSessionState.SS_NoInit;
        private static global::INL1.IlcaNetSession.GameState netGameState = global::INL1.IlcaNetSession.GameState.GS_None;
        private static global::INL1.IlcaNetSession.GameState netNextGameState = global::INL1.IlcaNetSession.GameState.GS_None;
        private static global::PiaPlugin.AsyncProcessId netAsyncProcessId = global::PiaPlugin.AsyncProcessId.ChangeState;
        private static global::INL1.IlcaNetSession.GameAsync netGameState_Game_AsyncWait = global::INL1.IlcaNetSession.GameAsync.NoWork;
        private static global::INL1.IlcaNetSessionOpenStatus netSessionOpenCloseStatus = global::INL1.IlcaNetSessionOpenStatus.WaitingJob;
        private static global::INL1.IlcaNetSessionOpenStatus netSessionOpenCloseStatusTarget = global::INL1.IlcaNetSessionOpenStatus.WaitingJob;
        private static bool isCompletedSessionOpenCloseStatus = true;
        public static global::INL1.IlcaNetGamer[] NetGamer = new global::INL1.IlcaNetGamer[maxNetGamer];
        public static global::INL1.IlcaNetGamer[] NetGamer2 = new global::INL1.IlcaNetGamer[maxNetGamer];
        private static byte[] gamerNameConvBuff = new byte[1024];
        private static global::PiaPlugin.Result lastErrorResult = default(global::PiaPlugin.Result);
        private static bool isNetworkFinalRequest = false;
        private static bool isSessionLeaveRequest = false;
        private static global::INL1.IlcaNetSessionState sessionLeaveRequestState = global::INL1.IlcaNetSessionState.SS_GamingLeave;
        private static bool isLogoutFinalizeAsyncMoving = false;
        private static bool isErrorHandleMoving = false;
        private static bool isCrash = false;
        private static byte[] gameFront_r_no = new byte[2];
        private static ushort[] gameFront_cnt = new ushort[2];
        private static uint localRandomSessionList_counter = 114514u;
        private static ushort localSessionRandomValue = 0;
        private static bool checkSessionStateNowOnStageInConnected = false;
        private static ushort autoRetryRandomMatchmakeCounter = 0;
        private static global::INL1.IlcaNetSession.IlcaNetSessionFinalCallback finalRequestCallbackfunc = null;
        private static bool isSystemCallBackReady = false;
        private static global::INL1.IlcaNetSession.IlcaNetSessionEventCallback sessionEventCallbackfunc = null;
        private static bool isSessionEventCallbackFuncReady = false;
        private static global::INL1.IlcaNetSessionCallbackMode sessionEventCallbackFuncDelayMode = global::INL1.IlcaNetSessionCallbackMode.Safty;
        private static int sessionEventCallbackQueueCount = 0;
        private static global::PiaPluginSession.SessionEvent[] sessionEventCallbackEventQueue =
            new global::PiaPluginSession.SessionEvent[sessionEventCallbackQueueSize];
        private static global::PiaPluginSession.JoinSessionSetting sjSsetting = new global::PiaPluginSession.JoinSessionSetting();
        private static global::PiaPluginSession.UpdateSessionSetting suaSetting = new global::PiaPluginSession.UpdateSessionSetting();
        private static global::INL1.IlcaNetSession.UserSessionOpenCloseAsyncCompleteCallback openCloseCallback = null;
        private static bool DangerousEmergencyErrorRequest = false;
        private static ulong debugCount = 0;
        private static bool updateDispatchWorkerdispatchSuspendGoing = false;
        private static bool updateDispatchWorkerdispatchSuspendFinish = false;
        public static global::System.Collections.Generic.List<global::PiaPluginSession.SessionEvent> sessionEventListSuspendDispatch =
            new global::System.Collections.Generic.List<global::PiaPluginSession.SessionEvent>();
        private static global::PiaPluginSession.CreateSessionSetting.Attribute[] createAttribute =
            new global::PiaPluginSession.CreateSessionSetting.Attribute[global::INL1.IlcaNetSessionSetting.attributeMax];
        private static global::System.Collections.Generic.List<global::PiaPluginSession.CreateSessionSetting.Attribute> createAttributeList =
            new global::System.Collections.Generic.List<global::PiaPluginSession.CreateSessionSetting.Attribute>();
        private static global::PiaPluginSession.SessionSearchCriteria[] sessionSearchCriteriaList =
            new global::PiaPluginSession.SessionSearchCriteria[1];
        private static global::PiaPluginSession.SessionSearchCriteria.AttributeRange[] searchAttributeRange =
            new global::PiaPluginSession.SessionSearchCriteria.AttributeRange[global::INL1.IlcaNetSessionSetting.attributeMax];
        private static global::System.Collections.Generic.List<global::PiaPluginSession.SessionSearchCriteria.AttributeRange> searchAttributeRangeList =
            new global::System.Collections.Generic.List<global::PiaPluginSession.SessionSearchCriteria.AttributeRange>();
        private static global::System.Collections.Generic.List<global::PiaPluginSession.SessionProperty> getproListAikotoba =
            new global::System.Collections.Generic.List<global::PiaPluginSession.SessionProperty>();
        private static global::System.Collections.Generic.List<global::INL1.IlcaNetSession.getProListMod> getproListIndex =
            new global::System.Collections.Generic.List<global::INL1.IlcaNetSession.getProListMod>();
        private static bool isErrorHandleNexInitialize = false;

        // ---- Static constructor body (runs after the initialisers) ----
        static IlcaNetSession()
        {
            if (NetStation == null)
            {
                NetStation = new global::INL1.IlcaNetStation();
            }

            // Both gamer arrays filled index by index, interleaved. Shipped quirk: the index set-up happens only for empty
            // slots (always the case here).
            for (int i = 0; i < maxNetGamer; i++)
            {
                if (NetGamer[i] == null)
                {
                    NetGamer[i] = new global::INL1.IlcaNetGamer();
                    NetGamer[i].LocalIndexSet(i, 0);
                    NetGamer[i].GlobalIndexSet(0);
                }
                if (NetGamer2[i] == null)
                {
                    NetGamer2[i] = new global::INL1.IlcaNetGamer();
                    NetGamer2[i].LocalIndexSet(i, maxNetGamer);
                    NetGamer2[i].GlobalIndexSet(1);
                }
            }

            for (int i = 0; i < global::INL1.IlcaNetSessionSetting.attributeMax; i++)
            {
                global::PiaPluginSession.CreateSessionSetting.Attribute attribute = new global::PiaPluginSession.CreateSessionSetting.Attribute();
                createAttribute[i] = attribute;
                createAttributeList.Add(attribute);
            }

            for (int i = 0; i < global::INL1.IlcaNetSessionSetting.attributeMax; i++)
            {
                global::PiaPluginSession.SessionSearchCriteria.AttributeRange range = new global::PiaPluginSession.SessionSearchCriteria.AttributeRange();
                searchAttributeRange[i] = range;
                range.index = (uint)i;
                searchAttributeRangeList.Add(range);
            }

            leaveEvent = new global::PiaPluginSession.SessionEvent();
            leaveEvent.eventType = global::PiaPluginSession.EventType.EventLeave;
        }

        // Delivers session events (queued ones first), or queues them while delivery is not allowed.
        private static void CallBackExtension(global::System.Collections.Generic.List<global::PiaPluginSession.SessionEvent> sessionEventList, bool first)
        {
            if (first && sessionEventCallbackQueueCount > 0 && CallbackEventQueueCheck())
            {
                // Count re-read each step: events queued by a callback during the drain are delivered too.
                for (int i = 0; i < sessionEventCallbackQueueCount; i++)
                {
                    CallBackExtensionCore(sessionEventCallbackEventQueue[i], i, null);
                    sessionEventCallbackEventQueue[i] = null;
                }
                sessionEventCallbackQueueCount = 0;
            }

            if (sessionEventList.Count == 0)
            {
                return;
            }

            if (first && CallbackEventQueueCheck())
            {
                for (int i = 0; i < sessionEventList.Count; i++)
                {
                    CallBackExtensionCore(sessionEventList[i], i, null);
                }
            }
            else
            {
                CallbackEventQueueCore(in sessionEventList);
            }
        }

        // Appends events to the 128-slot delay queue; overflow raises the emergency error.
        private static void CallbackEventQueueCore(in global::System.Collections.Generic.List<global::PiaPluginSession.SessionEvent> sessionEventList)
        {
#if !SWITCH
            // Ours: only an empty list returns early; a non-empty list reaching an already full queue
            // goes through the capacity check below and raises the overflow emergency instead of dropping its events silently.
            if (sessionEventList.Count == 0)
            {
                return;
            }
#else
            if (sessionEventCallbackQueueCount >= sessionEventCallbackQueueSize || sessionEventList.Count == 0)
            {
                return;
            }
#endif

            int start = sessionEventCallbackQueueCount;
            for (int k = 0; k < sessionEventList.Count; k++)
            {
                if (sessionEventCallbackQueueCount >= sessionEventCallbackQueueSize)
                {
                    // Same emergency error DangerousEmergencyCall raises; the remaining events are dropped.
                    EmergencyCall(new global::PiaPlugin.Result(
                        global::PiaPlugin.ResultValue.ResultSessionUserPasswordUnmatch, 23060336u,
                        global::PiaPlugin.ViewerType.ShouldNotUse, global::PiaPlugin.HandlingType.Cleanup));
                    return;
                }
                sessionEventCallbackEventQueue[start + k] = sessionEventList[k];
                sessionEventCallbackQueueCount++;
            }
        }

        // Developer's aid: makes the next session update run into an error.
        // An unknown level does nothing.
        public static void DangerousEmergencyError(int level)
        {
            // A request that is still waiting is not replaced, and without a network there is nothing to disturb.
            if (DangerousEmergencyErrorRequest
                || global::PiaPlugin.GetJoinProcessState() < global::PiaPlugin.State.NetworkStartedUp)
            {
                return;
            }

            switch (level)
            {
                // A fault of the session alone, which the player does not see.
                case 0:
                    RequestError(new global::PiaPlugin.Result(
                        global::PiaPlugin.ResultValue.ResultSessionUserPasswordUnmatch,
                        23060336,
                        global::PiaPlugin.ViewerType.ShouldNotUse,
                        global::PiaPlugin.HandlingType.Cleanup));
                    break;

                // The connection broke.
                case 1:
                    RequestNetworkLoss(global::PiaPlugin.ResultValue.ResultNetworkConnectionIsLost, 26180006);
                    break;

                // The console went to sleep.
                case 2:
                    RequestNetworkLoss(global::PiaPlugin.ResultValue.ResultSleep, 26180314);
                    break;
            }
        }

        // The whole network is gone, and the player is told so.
        private static void RequestNetworkLoss(global::PiaPlugin.ResultValue cause, uint errorCode)
        {
            RequestError(new global::PiaPlugin.Result(
                cause,
                errorCode,
                global::PiaPlugin.ViewerType.ShouldUse,
                global::PiaPlugin.HandlingType.ShutdownNetwork));
        }

        // Leaves an error for the next session update.
        private static void RequestError(global::PiaPlugin.Result error)
        {
            DangerousEmergencyErrorRequestResult = error;
            DangerousEmergencyErrorRequest = true;
        }

        public static global::PiaPlugin.Result ErrorResultGetForFamily()
        {
            return lastErrorResult;
        }

        private static bool IsAllNetworkAsyncCompleted()
        {
            return global::PiaPlugin.GetAsyncProcessState(global::PiaPlugin.GetAsyncProcessId()).isCompleted;
        }

        // GS_AsyncWait step: move to the prepared next state once the awaited Pia process has finished.
        private static void GameState_AsyncWaitCore()
        {
            global::PiaPlugin.AsyncState state = global::PiaPlugin.GetAsyncProcessState(netAsyncProcessId);
            if (!state.isCompleted)
            {
                return;
            }

            global::PiaPlugin.Result result = state.result;
            if (!result.IsFailure())
            {
                GameStateChangeSet(netNextGameState);
                return;
            }

            switch (netAsyncProcessId)
            {
                case global::PiaPlugin.AsyncProcessId.ChangeState:
                    if (netNextGameState == global::INL1.IlcaNetSession.GameState.GS_JoinProcessRandom
                        || netNextGameState == global::INL1.IlcaNetSession.GameState.GS_PiaFrameworkFinalize)
                    {
                        GameStateChangeSet(netNextGameState);
                    }
                    else
                    {
                        HandleError(result);
                    }
                    break;

                case global::PiaPlugin.AsyncProcessId.CreateSession:
                case global::PiaPlugin.AsyncProcessId.JoinSession:
                    // The join-process state examines the result itself.
                    GameStateChangeSet(netNextGameState);
                    break;

                case global::PiaPlugin.AsyncProcessId.BrowseSession:
                    if (AutoRetryCheck(result))
                    {
                        SystemCallBackFinal();
                        CleanupRecoveryToLoggedIn();
                    }
                    else
                    {
                        HandleError(result);
                    }
                    break;

                default:
                    HandleError(result);
                    break;
            }
        }

        // Last step of session error handling: "gaming error" or crash / framework shutdown, then the viewer when allowed.
        private static void GameState_ErrorHandling(bool direct = false)
        {
            // Sampled before the state change.
            bool viewerCancel = isErrorViewerDispCancel;

            bool toError;
            if (direct)
            {
                toError = !isLogoutFinalizeAsyncMoving
                          && global::PiaPlugin.GetJoinProcessState() > global::PiaPlugin.State.NetworkStartedUp;
            }
            else
            {
                global::PiaPlugin.AsyncState state = global::PiaPlugin.GetAsyncProcessState(global::PiaPlugin.AsyncProcessId.HandleError);
                if (!state.isCompleted || isLogoutFinalizeAsyncMoving)
                {
                    toError = false;
                }
                else if (state.result.IsFailure()
                         || global::PiaPlugin.GetJoinProcessState() <= global::PiaPlugin.State.NetworkStartedUp)
                {
                    toError = false;
                }
                else
                {
                    toError = true;
                }
            }

            if (toError)
            {
                GameState_ErrorHandlingCoreToError();
            }
            else
            {
                GameState_ErrorHandlingCoreToCrash();
            }

            isErrorHandleMoving = false;
            LastErrorViewerAppletSet(false);

            if (!viewerCancel)
            {
                GameState_ErrorHandlingCoreViewer(lastErrorResult);
            }
        }

        // Decides how a session goes on once the work for creating or joining it is over:
        // into the game, another try, or an error.
        private static void GameState_JoinProcessAll()
        {
            var processId = global::PiaPlugin.GetAsyncProcessId();
            bool isJoinWork = processId is global::PiaPlugin.AsyncProcessId.ChangeState
                or global::PiaPlugin.AsyncProcessId.CreateSession
                or global::PiaPlugin.AsyncProcessId.JoinSession;
            if (!isJoinWork)
            {
                DangerousEmergencyCall();
                return;
            }

            // The stored result means nothing until the work is completed.
            var process = global::PiaPlugin.GetAsyncProcessState(processId);
            var result = process.isCompleted ? process.result : global::PiaPlugin.ProgrammingErrorResult;

            if (result.IsSuccess())
            {
                if (LocalRandomMatchCheck())
                {
                    ToGameFrontBeforeLocalRandom();
                }
                else
                {
                    ToGameFront();
                }
            }
            // Asking counts the try, so this is the only place that asks.
            else if (!AutoRetryCheck(result) || !TryAgainAfter(result.resultValue))
            {
                HandleError(result);
            }
        }

        // Starts another try if one can help against this failure; false when it cannot.
        private static bool TryAgainAfter(global::PiaPlugin.ResultValue failure)
        {
            switch (failure)
            {
                // The room is gone or cannot be reached.
                case global::PiaPlugin.ResultValue.ResultSessionIsClosed:
                case global::PiaPlugin.ResultValue.ResultSessionIsNotFound:
                case global::PiaPlugin.ResultValue.ResultTimeout:
                case global::PiaPlugin.ResultValue.ResultStationConnectionFailed:
                case global::PiaPlugin.ResultValue.ResultJoinRequestDenied:
                case global::PiaPlugin.ResultValue.ResultLocalCommunicationInvalidState:
                    SearchAnew();
                    return true;

                // The room is there but does not take us; local random play has others in its list.
                case global::PiaPlugin.ResultValue.ResultHostIsNotFriend:
                case global::PiaPlugin.ResultValue.ResultMatchmakeSessionIsFull:
                case global::PiaPlugin.ResultValue.ResultSessionWrongState:
                case global::PiaPlugin.ResultValue.ResultSessionUserPasswordUnmatch:
                case global::PiaPlugin.ResultValue.ResultSessionSystemPasswordUnmatch:
                    if (LocalRandomMatchCheck())
                    {
                        PickNextFoundRoom();
                    }
                    else
                    {
                        SearchAnew();
                    }
                    return true;

                default:
                    return false;
            }
        }

        // Leaves the failed session and goes back to where a search starts.
        private static void SearchAnew()
        {
            SystemCallBackInit();
            CleanupRecoveryToLoggedIn();
        }

        // The rooms found earlier are still good: choose another one of them.
        private static void PickNextFoundRoom()
        {
            // The reset switches event delivery off, the next room needs it on.
            SystemCallBackInit();
            isSystemCallBackReady = true;
            autoRetryRandomMatchmakeCounter = 0;
            GameStateChangeSet(GameState.GS_BrowseSessionAfter_LocalRandom);
        }
    }
}
