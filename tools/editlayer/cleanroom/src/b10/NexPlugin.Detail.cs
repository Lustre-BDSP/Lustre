// Clean-room implementation of NexPlugin.Detail.AsyncResultCallback and NexPlugin.Detail.ExchangePtrToStruct<T>, written only
// from the clean-room batch 10 spec, NexPlugin.Detail.ExchangePtrToStruct.spec.md and
// its interface. CopyStruct<T> is NOT written here (host keeps its body).

namespace NexPlugin
{
    internal static partial class Detail
    {
        public static void AsyncResultCallback(ref global::System.Collections.Generic.List<global::NexPlugin.Detail.AsyncResultInt> AsyncResultList)
        {
            // No null check: a null list fails on the Count read (shipped).
            if (AsyncResultList.Count < 1)
            {
                return;
            }

            // Normal List<T> enumerator: a callback that changes the list makes the next step throw (shipped).
            foreach (global::NexPlugin.Detail.AsyncResultInt res in AsyncResultList)
            {
                if (global::System.Enum.IsDefined(typeof(global::NexPlugin.AsyncResultNum), res.asyncNum))
                {
                    if (s_NexAsyncCall.ContainsKey(res.asyncId))
                    {
                        object callback = s_NexAsyncCall[res.asyncId];
                        // Registration removed FIRST, then every area sees the result in this fixed order.
                        s_NexAsyncCall.Remove(res.asyncId);
                        global::NexPlugin.Detail.Common.Callback(res, callback);
                        global::NexPlugin.Detail.NgsFacade.Callback(res, callback);
                        global::NexPlugin.Detail.DataStore.Callback(res, callback);
                        global::NexPlugin.Detail.Ranking.Callback(res, callback);
                        global::NexPlugin.Detail.Ranking2.Callback(res, callback);
                        global::NexPlugin.Detail.Subscriber.Callback(res, callback);
                        global::NexPlugin.Detail.Utility.Callback(res, callback);
                        global::NexPlugin.Detail.SmartDeviceVoiceChat.Callback(res, callback);
                    }
                    global::NexPlugin.Detail.Common.InitAsyncResultByAsyncId(res.asyncId);
                }
                else
                {
                    // Undeclared number: drop any pending registration (no error when none), no area callback.
                    // (Shipped's debug log here is compiled out - nothing written for it.)
                    s_NexAsyncCall.Remove(res.asyncId);
                    global::NexPlugin.Detail.Common.InitAsyncResultByAsyncId(res.asyncId);
                }
            }
        }

        public static T ExchangePtrToStruct<T>(global::System.IntPtr src)
        {
            // src zero gives null: null for a reference T, NullReferenceException on the unbox for a value T (shipped).
            return (T)global::System.Runtime.InteropServices.Marshal.PtrToStructure(src, typeof(T));
        }
    }
}
