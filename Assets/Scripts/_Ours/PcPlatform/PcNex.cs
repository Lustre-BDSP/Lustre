#if !SWITCH
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PcPlatform
{
    /// <summary>
    /// The PC's answers for the game-server plugin ("NEX"): those of a console that never has a network. The plugin itself
    /// can be set up; connecting to a server always fails. Nothing here opens a socket.
    /// </summary>
    public static class PcNex
    {
        /// <summary>The answer to every question about the connection.</summary>
        public static readonly global::nn.Result ResultNotConnected = new global::nn.Result(306, 102);

        // Guards everything below except the terminate flag: the game calls from the main thread and from workers.
        private static readonly object sync = new object();

        private static bool pluginReady;

        // The only work that ever produces a result is the NEX set-up, and it always fails the same way.
        // So the id is all there is to remember about a result.
        private static readonly List<uint> queued = new List<uint>();
        private static readonly List<uint> fetched = new List<uint>();

        // The block the last UpdateAsyncResult handed to the game: a header with its results right behind it.
        private static IntPtr handedOut;

        private static volatile bool terminateImmediately;

        #region Plugin

        /// <summary>Sets the plugin up. A second call changes nothing.</summary>
        public static bool InitializeNexPlugin(uint pluginMemSize)
        {
            lock (sync)
            {
                // Nothing can be queued or fetched here: only a plugin that is set up collects results,
                // and FinalizeNexPlugin clears them.
                pluginReady = true;
                return true;
            }
        }

        /// <summary>Shuts the plugin down and drops all results, with the memory the game was given.</summary>
        public static bool FinalizeNexPlugin()
        {
            lock (sync)
            {
                pluginReady = false;
                queued.Clear();
                fetched.Clear();
                FreeHandedOut();
                return true;
            }
        }

        /// <summary>Threads are not bound to cores on the PC; only says whether the plugin is set up.</summary>
        public static bool SetThreadCoreNo(int coreNo) => IsPluginReady();

        /// <summary>Only the value 1 switches the flag on.</summary>
        public static void SetTerminateImmediately(uint terminate) => terminateImmediately = terminate == 1;

        public static bool GetTerminateImmediately() => terminateImmediately;

        /// <summary>No jobs ever wait.</summary>
        public static uint Dispatch(uint dispatchTimeout, uint dispatchFlags) => 0;

        public static uint GetReadyJobsSize() => 0;

        public static void DispatchAll()
        {
        }

        public static void DumpMemory()
        {
        }

        #endregion

        #region Connection

        public static bool IsInitializedNex() => false;

        public static bool IsNetworkConnected() => false;

        public static global::nn.Result IsConnected(IntPtr pNgsFacade) => ResultNotConnected;

        public static ulong GetPrincipalID(IntPtr pNgsFacade) => 0;

        /// <summary>Fails at once: there is no network.</summary>
        public static bool InitializeNex(int threadMode) => false;

        /// <summary>Accepts the request; its failure is fetched later with <see cref="UpdateAsyncResult"/>.</summary>
        public static bool InitializeNexAsync(uint asyncId, int threadMode)
        {
            lock (sync)
            {
                if (!pluginReady)
                    return false;

                queued.Add(asyncId);
            }

            PcConfig.Log("[NEX] no network: set-up " + asyncId + " fails");
            return true;
        }

        public static bool FinalizeNex() => false;

        public static bool FinalizeNexAsync(uint asyncId) => false;

        #endregion

        #region Results

        /// <summary>
        /// Hands all queued results to the game, which asks every frame. The memory stays valid until the next call or
        /// until the plugin is shut down; the game copies what it needs and never frees it.
        /// </summary>
        /// <returns>False while the plugin is not set up. The argument only changes if there are results.</returns>
        public static bool UpdateAsyncResult(ref IntPtr pAsyncResult)
        {
            lock (sync)
            {
                if (!pluginReady)
                    return false;

                FreeHandedOut();
                if (queued.Count == 0)
                    return true;

                handedOut = ResultMemory.Write(queued);
                fetched.AddRange(queued);
                queued.Clear();
                pAsyncResult = handedOut;
                return true;
            }
        }

        /// <summary>
        /// The game is done with a result: forgets one with this id, a fetched one before a queued one.
        /// Memory already handed out stays valid.
        /// </summary>
        public static void InitAsyncResultByAsyncId(uint asyncId)
        {
            lock (sync)
            {
                if (!fetched.Remove(asyncId))
                    queued.Remove(asyncId);
            }
        }

        /// <summary>There are never events, so the argument stays as it is.</summary>
        public static bool GetNotificationEvent(ref IntPtr pNotificationEvent) => IsPluginReady();

        #endregion

        #region Server functions

        /// <summary>Every server function of the plugin ends here and fails.</summary>
        public static bool ServiceCall(string api, IntPtr pNgsFacade) => false;

        /// <inheritdoc cref="ServiceCall(string, IntPtr)"/>
        public static bool ServiceCall(string api) => false;

        /// <summary>
        /// Re-sorts a ranking that came from a server. Without the plugin the game gets its "success" (0);
        /// with it the call makes no sense, as there can be no such ranking.
        /// </summary>
        public static int RankingLocalUpdate(string api)
        {
            if (IsPluginReady())
                throw Unsupported.Api(api);

            return 0;
        }

        /// <summary>
        /// Releases the memory of a server answer. No server ever answered, so an address given here is not ours:
        /// it is logged and never freed.
        /// </summary>
        public static void FreeServiceResult(string api, IntPtr p)
        {
            if (p != IntPtr.Zero)
                PcConfig.Log("[NEX] " + api + ": not a server answer, left alone: 0x" + p.ToInt64().ToString("X"));
        }

        #endregion

        #region Unique ids

        /// <summary>The top 16 bits of an id must be the checksum of its lower 48 bits.</summary>
        public static bool IsValidNexUniqueId(ulong nexUniqueId) => nexUniqueId >> 48 == ChecksumOfLow48Bits(nexUniqueId);

        /// <summary>CRC-16/CCITT-FALSE over the lower six bytes, lowest byte first.</summary>
        private static uint ChecksumOfLow48Bits(ulong value)
        {
            uint crc = 0xFFFF;
            for (int shift = 0; shift < 48; shift += 8)
            {
                crc ^= (uint)(value >> shift & 0xFF) << 8;
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc & 0x8000) != 0 ? (crc << 1 ^ 0x1021) & 0xFFFF : crc << 1;
            }

            return crc;
        }

        #endregion

        private static bool IsPluginReady()
        {
            lock (sync)
                return pluginReady;
        }

        /// <summary>Call with <see cref="sync"/> held.</summary>
        private static void FreeHandedOut()
        {
            Marshal.FreeHGlobal(handedOut); // does nothing for zero
            handedOut = IntPtr.Zero;
        }

        /// <summary>The unmanaged layout in which the game reads results (64-bit, little-endian).</summary>
        private static class ResultMemory
        {
            private const int HeaderSize = 0x10;
            private const int HeaderCount = 0x00;
            private const int HeaderFirstResult = 0x08;

            private const int ResultSize = 0x30;
            private const int ResultAsyncId = 0x08;
            private const int ResultKind = 0x0C;
            private const int ResultErrorCode = 0x1C;

            private const int KindNexSetUp = 90;

            // The top bit alone tells the game that the work failed. The console result and the other codes stay 0.
            private const int ErrorCodeFailed = unchecked((int)0x80000000);

            /// <summary>Writes a header and one failed set-up per id into one new block, which the caller must free.</summary>
            public static IntPtr Write(List<uint> asyncIds)
            {
                int size = HeaderSize + asyncIds.Count * ResultSize;
                IntPtr header = Marshal.AllocHGlobal(size);
                Marshal.Copy(new byte[size], 0, header, size); // all fields not written below are 0

                IntPtr result = header + HeaderSize;
                Marshal.WriteInt32(header, HeaderCount, asyncIds.Count);
                Marshal.WriteIntPtr(header, HeaderFirstResult, result);

                foreach (uint asyncId in asyncIds)
                {
                    Marshal.WriteInt32(result, ResultAsyncId, unchecked((int)asyncId));
                    Marshal.WriteInt32(result, ResultKind, KindNexSetUp);
                    Marshal.WriteInt32(result, ResultErrorCode, ErrorCodeFailed);
                    result += ResultSize;
                }

                return header;
            }
        }
    }
}
#endif
