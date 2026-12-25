// Clean-room implementation of INL1.IlcaNetSession.UpdateDispatchWorkerTh(), written only
// from the clean-room batch 4 spec and its interface; UpdateDispatchWorkerThSuspend() was written again later.

namespace INL1
{
    public partial class IlcaNetSession
    {
        /// <summary>Worker thread: dispatches every 16 ms until the async Pia process completes, latching the first errors.</summary>
        private static void UpdateDispatchWorkerTh()
        {
            updateDispatchWorkerdispatchResultFlag = false;
            updateDispatchWorkerAsyncResultFlag = false;

            PiaPlugin.AsyncState state;
            do
            {
                System.Threading.Thread.Sleep(16);
                PiaPlugin.Dispatch();

                // Only the first failing dispatch result is kept.
                PiaPlugin.Result dispatchResult = PiaPlugin.CheckDispatchError();
                if (dispatchResult.IsFailure() && !updateDispatchWorkerdispatchResultFlag)
                {
                    updateDispatchWorkerdispatchResult = dispatchResult;
                    updateDispatchWorkerdispatchResultFlag = true;
                }

                state = PiaPlugin.GetAsyncProcessState(updateDispatchWorkerAsyncProcessId);
            }
            while (!state.isCompleted);

            PiaPlugin.Result asyncResult = state.result;
            if (asyncResult.IsFailure())
            {
                updateDispatchWorkerAsyncResult = asyncResult;
                updateDispatchWorkerAsyncResultFlag = true;
            }

            // Always, failure or not.
            IlcaNetServer.MainThreadDispatchControl(true);
        }

        // Body of the background thread that keeps the link session alive while the main thread
        // is too busy to serve the network. The main thread reads what was collected here once
        // the finish flag is up.
        private static void UpdateDispatchWorkerThSuspend()
        {
            const int pauseMilliseconds = 16;

            try
            {
                // An earlier use of the thread may have left an error behind.
                updateDispatchWorkerdispatchResultFlagSuspend = false;

                bool sessionAlive = true;
                while (IsSuspendDispatchWanted())
                {
                    global::System.Threading.Thread.Sleep(pauseMilliseconds);

                    // The end may have been asked for during the pause.
                    // After an error there is nothing left to do but wait for that.
                    if (sessionAlive && IsSuspendDispatchWanted())
                    {
                        sessionAlive = RunSuspendDispatchRound();
                    }
                }
            }
            finally
            {
                // The main thread may be spinning on this flag, so it is raised in every case,
                // and only after everything else is visible to the other processors.
                global::System.Threading.Thread.MemoryBarrier();
                updateDispatchWorkerdispatchSuspendFinish = true;
            }
        }

        // Reads the main thread's request afresh; the field is not volatile.
        private static bool IsSuspendDispatchWanted()
        {
            global::System.Threading.Thread.MemoryBarrier();
            return updateDispatchWorkerdispatchSuspendGoing;
        }

        // One round of network work. Returns false when the session has failed.
        private static bool RunSuspendDispatchRound()
        {
            global::PiaPlugin.Dispatch();
            global::PiaPlugin.Result result = global::PiaPlugin.CheckDispatchError();
            global::System.Collections.Generic.List<global::PiaPluginSession.SessionEvent> events =
                global::PiaPlugin.GetSessionEventList();

            bool failed = result.IsFailure();
            if (failed)
            {
                // The flag vouches for the result, so the result has to be visible first.
                updateDispatchWorkerdispatchResultSuspend = result;
                global::System.Threading.Thread.MemoryBarrier();
                updateDispatchWorkerdispatchResultFlagSuspend = true;
            }
            else
            {
                // The plugin reuses its list in the next round, so the entries are copied out.
                sessionEventListSuspendDispatch.AddRange(events);
            }

            // The station tables and the session status follow every round, failed or empty too.
            DispatchAftre(true, events);
            return !failed;
        }
    }
}
