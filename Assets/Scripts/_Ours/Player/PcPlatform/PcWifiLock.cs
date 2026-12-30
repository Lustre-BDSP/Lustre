#if !SWITCH
// PC platform layer: Android's Wi-Fi multicast lock (WifiManager.MulticastLock; manifest permission CHANGE_WIFI_MULTICAST_STATE). Without it
// Android drops broadcast packets to apps, and the LAN list hears no session (Udpr.Multiplayer.MpAndroidLan, which counts its users). It is here
// because the game side is compiled once for all systems: only the player's own assembly can call Android.
using UnityEngine;

namespace PcPlatform
{
    public static class PcWifiLock
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject held;
#endif

        /// <summary>Takes the lock or gives it back; elsewhere than on Android this does nothing. Main thread.</summary>
        public static void Hold(bool on)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (on == (held != null)) return;
            if (!on)
            {
                try { held.Call("release"); } catch (System.Exception) { }
                held.Dispose();
                held = null;
                Debug.Log("[PcWifiLock] multicast lock released");
                return;
            }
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
                Debug.Log("[PcWifiLock] multicast lock held (LAN list open)");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[PcWifiLock] no multicast lock (LAN sessions may not be heard): " + e.Message);
                held = null;
            }
#endif
        }
    }
}
#endif
