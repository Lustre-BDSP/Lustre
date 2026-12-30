#if !SWITCH
// Multiplayer on Android: hearing LAN sessions (docs/MULTIPLAYER_SECURITY.md rule 1).
//
// Android drops broadcast / multicast packets to apps unless the app holds a Wi-Fi multicast lock (WifiManager.MulticastLock;
// manifest permission CHANGE_WIFI_MULTICAST_STATE - the Android build's manifest has to name it, with INTERNET and
// ACCESS_WIFI_STATE). The LAN list takes the lock while it is open (MpBeaconBrowser) and gives it back when it closes, so the
// device listens only while the player looks for sessions. Several browsers may be open at once: each Acquire is matched by one
// Release, and the lock is given back when the last one ends. Elsewhere this does nothing. The lock itself is taken by the player's own
// assembly (PcWifiLock): this file is compiled once for all systems.

namespace Udpr.Multiplayer
{
    public static class MpAndroidLan
    {
        static int users;           // acquisitions not yet released

        /// <summary>One more user of the lock (each must call Release once).</summary>
        public static void Acquire()
        {
            users++;
            PcPlatform.PcWifiLock.Hold(true);
        }

        /// <summary>One user done; the lock is given back with the last one.</summary>
        public static void Release()
        {
            if (users > 0) users--;
            if (users == 0) PcPlatform.PcWifiLock.Hold(false);
        }
    }
}
#endif
