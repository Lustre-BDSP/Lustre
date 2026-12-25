// Clean-room implementation of NexAssets.Common.GetNgsInfo / ExecAfterLogin / CoreInitCB, written only from
// the clean-room batch 10 spec and its interface.

namespace NexAssets
{
    public partial class Common
    {
        /// <summary>Returns a copy of the NGS info held in the static init parameters (no validation).</summary>
        public static global::NexAssets.Common.NP_NGSINFO GetNgsInfo()
        {
            return s_NexInitParam.ngsInfo;
        }

        /// <summary>Runs a service request now, or parks it until the automatic NEX init / NGS login finishes, or fails it.</summary>
        protected global::NexAssets.Common.ASYNCSTATE ExecAfterLogin(global::NexAssets.Common.CORE_ARG coreArg)
        {
            // Reset before anything else (observable ordering).
            s_AutoLoginState = global::NexAssets.Common.ASYNCSTATE.NONE;
            s_AutoLoginResult = new global::NexPlugin.AsyncResult();

            // coreArg and its func are not guarded (shipped).
            if (!s_NexInitParam.autoLogin
                || (coreArg.pNgsFacade != global::System.IntPtr.Zero
                    && global::NexPlugin.NgsFacade.IsConnected(coreArg.pNgsFacade).IsSuccess()))
            {
                return coreArg.func(null, coreArg);
            }

            uint asyncId = 0;
            s_AutoLoginState = InitializeNexsInf(ref asyncId);

            if (s_AutoLoginState == global::NexAssets.Common.ASYNCSTATE.NGS_LOGIN_START
                || s_AutoLoginState == global::NexAssets.Common.ASYNCSTATE.INIT_NEX_START)
            {
                // Parked: CoreInitCB / CoreLoginCB find it later by this id.
                coreArg.asyncId = asyncId;
                s_CoreArgList.Add(coreArg);
                return s_AutoLoginState;
            }

            if (IsAsyncStateError(s_AutoLoginState))
            {
                s_AutoLoginResult.errorCode = 0x80000000u;
                s_CoreArgList.Remove(coreArg);
                coreArg.func(s_AutoLoginResult, coreArg); // return value ignored
                return s_AutoLoginState; // as it is after the invocation
            }

            return coreArg.func(null, coreArg);
        }

        /// <summary>Completion callback of the automatic NEX init: starts the NGS login for the parked request, or fails it.</summary>
        private void CoreInitCB(global::NexPlugin.AsyncResult asyncResult)
        {
            s_AutoLoginResult = asyncResult;
            if (asyncResult.IsFailure())
            {
                s_AutoLoginState = global::NexAssets.Common.ASYNCSTATE.INIT_NEX_ERROR;
            }

            global::NexAssets.Common.CORE_ARG coreArg = s_CoreArgList.Find(arg => arg.asyncId == asyncResult.asyncId);
            if (coreArg == null)
            {
                return;
            }

            // (Shipped has a debug log line here that prints nothing.)

            if (s_AutoLoginState != global::NexAssets.Common.ASYNCSTATE.INIT_NEX_ERROR)
            {
                // The request now carries the login's id.
                s_AutoLoginState = NGSLoginInf(ref coreArg.asyncId);
                if (s_AutoLoginState == global::NexAssets.Common.ASYNCSTATE.NGS_LOGIN_START)
                {
                    return; // stays parked; CoreLoginCB finishes it
                }

                s_AutoLoginResult.errorCode = 0x80000000u;
            }

            s_CoreArgList.Remove(coreArg);
            coreArg.func(s_AutoLoginResult, coreArg); // return value ignored
        }
    }
}
