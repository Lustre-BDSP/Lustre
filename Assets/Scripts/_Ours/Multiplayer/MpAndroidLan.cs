#if !SWITCH
// Multiplayer on Android: hearing LAN sessions (docs/MULTIPLAYER_SECURITY.md rule 1).
//
// Android drops broadcast / multicast packets to apps unless the app holds a Wi-Fi multicast lock (WifiManager.MulticastLock;
// manifest permission CHANGE_WIFI_MULTICAST_STATE - the Android build's manifest has to name it, with INTERNET and
// ACCESS_WIFI_STATE). The LAN list takes the lock while it is open (MpBeaconBrowser) and gives it back when it closes, so the
// device listens only while the player looks for sessions. Several browsers may be open at once: each Acquire is matched by one
// Release, and the lock is given back when the last one ends. Elsewhere this does nothing.
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpAndroidLan
    {
        static int users;           // acquisitions not yet released
#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject held;
#endif

        /// <summary>One more user of the lock (each must call Release once).</summary>
        public static void Acquire()
        {
            users++;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (held != null) return;
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var app = activity.Call<AndroidJavaObject>("getApplicationContext"))
                using (var wifi = app.Call<AndroidJavaObject>("getSystemService", "wifi"))
                {
                    held = wifi.Call<AndroidJavaObject>("createMulticastLock", "lustre-lan");
                    held.Call("setReferenceCounted", false);
                    held.Call("acquire");
                }
                UnityEngine.Debug.Log("[MpAndroidLan] multicast lock held (LAN list open)");
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[MpAndroidLan] no multicast lock (LAN sessions may not be heard): " + e.Message);
                held = null;
            }
#endif
        }

        /// <summary>One user done; the lock is given back with the last one.</summary>
        public static void Release()
        {
            if (users > 0) users--;
            if (users > 0) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (held == null) return;
            try { held.Call("release"); } catch (System.Exception) { }
            held.Dispose();
            held = null;
            UnityEngine.Debug.Log("[MpAndroidLan] multicast lock released");
#endif
        }
    }
}
#endif
