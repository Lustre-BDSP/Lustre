// Clean-room implementation (batch 10, c3) of four methods of INL1.IlcaNetBase, written only from
// the clean-room batch 10 spec and its interface.

namespace INL1
{
    public partial class IlcaNetBase
    {
        // First half of the Pia bring-up: framework, Internet (NEX) setting, network start-up, then PlatformInitialize2.
        protected static global::PiaPlugin.Result PlatformInitialize()
        {
            // Persists in the shared setting; PlatformInitialize2 copies it into the transport setting.
            netSetting.isAnalysisResultPrintEnabled = false;

            global::PiaPlugin.InitializeFrameworkSetting frameworkSetting = new global::PiaPlugin.InitializeFrameworkSetting();
            frameworkSetting.piaBufferSize = 0x9600000u;
            frameworkSetting.networkType = (global::PiaPlugin.NetworkType)(int)netSetting.networkType;
            global::PiaPlugin.Result result = global::PiaPlugin.InitializeFramework(frameworkSetting);
            if (result.IsFailure())
            {
                return result;
            }

            // Registered whatever the session network type is (shipped).
            global::PiaPlugin.InitializeInternetSetting internetSetting = new global::PiaPlugin.InitializeInternetSetting();
            internetSetting.emergencyMemorySize = 0x100000u;
            internetSetting.totalMemorySize = internetSetting.emergencyMemorySize + 0x100000u;
            // Lustre departure: gameId and accessKey are left at the constructor defaults.
            internetSetting.userHandle = netSetting.userHandle;
            internetSetting.nexVersionMajor = NexVersionMajor;
            internetSetting.nexVersionMinor = NexVersionMinor;
            internetSetting.nexVersionMicro = NexVersionMicro;
            result = global::PiaPlugin.RegisterInitializeInternetSetting(internetSetting);
            if (result.IsFailure())
            {
                return result;
            }

            global::PiaPlugin.StartupNetworkSetting startupNetworkSetting = new global::PiaPlugin.StartupNetworkSetting();
            startupNetworkSetting.isAutoInitializeNetworkInterface = true;
            result = global::PiaPlugin.RegisterStartupNetworkSetting(startupNetworkSetting);
            if (result.IsFailure())
            {
                return result;
            }

            return PlatformInitialize2();
        }

        // Second half: local, transport, session settings and the session start-up setting with the AES-128 key.
        protected static global::PiaPlugin.Result PlatformInitialize2()
        {
            global::PiaPlugin.InitializeLocalSetting localSetting = new global::PiaPlugin.InitializeLocalSetting();
            localSetting.localCommunicationVersion = LocalCommunicationVersionNumber;
            global::PiaPlugin.Result result = global::PiaPlugin.RegisterInitializeLocalSetting(localSetting);
            if (result.IsFailure())
            {
                return result;
            }

            global::PiaPlugin.InitializeTransportSetting transportSetting = new global::PiaPlugin.InitializeTransportSetting();
            transportSetting.stationNumMax = netSetting.stationNumMax;
            transportSetting.isAnalysisResultPrintEnabled = netSetting.isAnalysisResultPrintEnabled;
            transportSetting.measurementInterval = netSetting.measurementInterval;
            transportSetting.sendProtocolBufferNumPerStation = netSetting.sendProtocolBufferNumPerStation;
            transportSetting.receiveProtocolBufferNumPerStation = netSetting.receiveProtocolBufferNumPerStation;
            transportSetting.sendThreadBufferNumPerStation = netSetting.sendThreadBufferNumPerStation;
            transportSetting.receiveThreadBufferNumPerStation = netSetting.receiveThreadBufferNumPerStation;
            transportSetting.unreliableProtocolNum = netSetting.unreliableProtocolNum;
            transportSetting.reliableProtocolNum = netSetting.reliableProtocolNum;
            transportSetting.broadcastReliableProtocolNum = netSetting.broadcastReliableProtocolNum;
            transportSetting.streamBroadcastReliableProtocolNum = netSetting.streamBroadcastReliableProtocolNum;
            result = global::PiaPlugin.RegisterInitializeTransportSetting(transportSetting);
            if (result.IsFailure())
            {
                return result;
            }

            global::PiaPlugin.InitializeSessionSetting sessionSetting = new global::PiaPlugin.InitializeSessionSetting();
            // Signed int compared with the ushort station maximum.
            if (netSetting.networkType == global::INL1.IlcaNetSessionNetworkType.Internet
                && netSetting.networkTopologyRelayMeshNum <= netSetting.stationNumMax)
            {
                sessionSetting.networkTopology = global::PiaPluginSession.NetworkTopology.RelayMesh;
            }
            else
            {
                sessionSetting.networkTopology = global::PiaPluginSession.NetworkTopology.FullMesh;
            }
            sessionSetting.browsedSessionPropertyListNum = netSetting.browsedSessionPropertyListNum;
            result = global::PiaPlugin.RegisterInitializeSessionSetting(sessionSetting);
            if (result.IsFailure())
            {
                return result;
            }

            global::PiaPlugin.PlayerInfo[] playerInfo = new global::PiaPlugin.PlayerInfo[1];
            global::PiaPlugin.PlayerInfo player = new global::PiaPlugin.PlayerInfo();
            player.nameStringLanguage = netSetting.nameStringLanguage;
            player.playerId = netSetting.playerId;
            player.playerName = netSetting.playerName;
            playerInfo[0] = player;

            global::PiaPlugin.StartupSessionSetting startupSessionSetting = new global::PiaPlugin.StartupSessionSetting();
            startupSessionSetting.relayRouteNumMax = netSetting.relayRouteNumMax;
            startupSessionSetting.relayRouteRttMax = netSetting.relayRouteRttMax;
            startupSessionSetting.isEachPlayerCountedAsParticipant = false;
            startupSessionSetting.isAutoInitializeLdn = netSetting.isAutoInitializeLdn;
            startupSessionSetting.silenceTimeMax = netSetting.silenceTimeMax;
            startupSessionSetting.keepAliveSendingInterval = netSetting.keepAliveSendingInterval;
            startupSessionSetting.updateMeshSendingInterval = netSetting.updateMeshSendingInterval;

            // Session key: seed at the start, then four version bytes (no size guard, shipped).
            byte[] keyData = new byte[global::PiaPlugin.GetCryptoKeySize()];
            global::System.Array.Copy(netSetting.cryptoKeyDataSeed, keyData, netSetting.cryptoKeyDataSeed.Length);
            int version = LocalCommunicationVersionNumber;
            keyData[1] = (byte)(version >> 8);
            keyData[3] = (byte)(version >> 4);
            keyData[7] = (byte)(version >> 1);
            keyData[12] = (byte)version;

            // Shipped quirk: the PinnedKey is held only here; the pin lasts until it is finalised.
            global::INL1.IlcaNetBase.PinnedKey pinnedKey = new global::INL1.IlcaNetBase.PinnedKey(keyData);
            startupSessionSetting.cryptoSetting.mode = global::PiaPlugin.CryptoSetting.Mode.Aes128;
            startupSessionSetting.cryptoSetting.pKeyData = pinnedKey.GetKeyDataPtr();

            return global::PiaPlugin.RegisterStartupSessionSetting(startupSessionSetting, playerInfo);
        }

        // Shows the system application-error viewer, synchronously or on a background thread.
        public static bool ErrorViewerOriginal(uint code, string dialog, string screen, string lang)
        {
            if (isErrorViewerDispCancel)
            {
                return false;
            }
            // A null lang throws here (no check, shipped).
            if (lang.Length >= 8)
            {
                return false;
            }
#if !SWITCH
            // Ours: the viewer is reserved atomically before its arguments are saved or a worker
            // starts, so a second request can no longer overwrite the saved arguments of one still waiting for its worker.
            lock (ErrorViewerGate)
            {
                if (isErrorViewerDispNow)
                {
                    return false;
                }
                isErrorViewerDispNow = true;
            }

            if (isErrorViewerAsync)
            {
                svcode = code;
                svdialog = dialog;
                svscreen = screen;
                svlang = lang;
                try
                {
                    global::System.Threading.Thread thread =
                        new global::System.Threading.Thread(new global::System.Threading.ThreadStart(DisplayErrorAppletWorkerThread));
                    thread.IsBackground = true;
                    thread.Priority = global::System.Threading.ThreadPriority.Lowest;
                    thread.Start();
                }
                catch
                {
                    isErrorViewerDispNow = false;
                    throw;
                }
            }
            else
            {
                try
                {
                    global::INL1.IlcaNetNative.ShowApplicationError(code, dialog, screen, lang);
                }
                finally
                {
                    isErrorViewerDispNow = false;
                }
            }
            return true;
#else
            // Not atomic with the flag set below (shipped).
            if (isErrorViewerDispNow)
            {
                return false;
            }

            if (isErrorViewerAsync)
            {
                svcode = code;
                svdialog = dialog;
                svscreen = screen;
                svlang = lang;
                global::System.Threading.Thread thread =
                    new global::System.Threading.Thread(new global::System.Threading.ThreadStart(DisplayErrorAppletWorkerThread));
                thread.IsBackground = true;
                thread.Priority = global::System.Threading.ThreadPriority.Lowest;
                thread.Start();
            }
            else
            {
                isErrorViewerDispNow = true;
                global::INL1.IlcaNetNative.ShowApplicationError(code, dialog, screen, lang);
                isErrorViewerDispNow = false;
            }
            return true;
#endif
        }

#if !SWITCH
        // Ours: guards the viewer reservation (isErrorViewerDispNow) of ErrorViewerOriginal.
        private static readonly object ErrorViewerGate = new object();
#endif

        // Background-thread body started by ErrorViewerOriginal in asynchronous mode.
        private static void DisplayErrorAppletWorkerThread()
        {
#if !SWITCH
            // Ours: ErrorViewerOriginal already reserved the viewer for this worker; it shows the saved request and releases it.
            try
            {
                global::INL1.IlcaNetNative.ShowApplicationError(svcode, svdialog, svscreen, svlang);
            }
            finally
            {
                isErrorViewerDispNow = false;
            }
#else
            if (isErrorViewerDispNow)
            {
                return;
            }
            isErrorViewerDispNow = true;
            // Shipped race: the saved values are read now and may have been overwritten by a later call.
            global::INL1.IlcaNetNative.ShowApplicationError(svcode, svdialog, svscreen, svlang);
            isErrorViewerDispNow = false;
#endif
        }
    }
}
