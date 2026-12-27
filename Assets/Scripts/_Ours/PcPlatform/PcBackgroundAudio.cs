#if !SWITCH
// PC platform layer: what the sound does while the game window is not in front. NOT shipped code (the Switch has no such state).
// Backported from uDPRE 0.5.0 ("The game no longer stops its sound engine when its window is not in front"), PcBackgroundAudio
// in its 0.5.15 player, behaviour reproduced as read from that build.
//
// Wwise's AkSoundEngineController suspends the sound engine at focus loss with RenderDuringFocusLoss = false (this project's
// setting): the engine stops while the game itself keeps running (runInBackground). settings.ini `background_audio`:
//   0 = stopped (as shipped: Wwise's own suspend stays in force; this component is not installed)
//   1 = silent, still running (default on PC; also for a missing or invalid value): the engine renders but outputs nothing
//       (phones / tablets default to 0: Wwise suspends at pause and resumes after - see Install)
//   2 = playing: the sound goes on
// Once per focus loss, after Wwise's suspend, the engine is woken and - for 1 - suspended again with in_bRenderAnyway = true.
// Wwise wakes it at focus return as before.
//
// settings.ini `mute=1` (or --set mute=1): no sound at all - Wwise's main output at volume 0 once the engine is up, Unity's
// own audio too. The engine keeps running (the tests' audio probes still see what plays). The playtest scripts set it for
// their headless runs.
using UnityEngine;

namespace PcPlatform
{
    public class PcBackgroundAudio : MonoBehaviour
    {
        static int _mode;
        static bool _mute;
        static ulong _output;
        bool _handled, _muted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            _output = 0;
            int value = 0;
            string text = PcSettingsIni.Get("background_audio");
            // phones and tablets: as shipped (0) unless set - Wwise suspends at pause (app in the background) and resumes after; a
            // focus loss there is the notification shade or a system dialog, and must not silence the game (2026-11-28, Pixel 9)
            _mode = text != null && int.TryParse(text.Trim(), out value) && (uint)value <= 2u ? value : (Application.isMobilePlatform ? 0 : 1);
            PcConfig.Log("audio out of focus: " + (_mode == 0 ? "stopped (as shipped)" : _mode == 1 ? "silent, still running" : "playing"));
            string mute = PcSettingsIni.Get("mute");
            _mute = mute != null && (mute.Trim() == "1" || mute.Trim().Equals("true", System.StringComparison.OrdinalIgnoreCase));
            if (_mode == 0 && !_mute)
                return;
            var go = new GameObject("PcBackgroundAudio");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            go.AddComponent<PcBackgroundAudio>();
        }

        /// <summary>Wwise's own suspend stays in force while the window is not in front (background_audio=0): the engine stands
        /// still then.</summary>
        public static bool StopsWhenUnfocused => _mode == 0;

        /// <summary>The sound goes on while the window is not in front (background_audio=2).</summary>
        public static bool PlaysWhenUnfocused => _mode == 2;

        /// <summary>Wwise's main output was replaced (PcWwiseOutput's recovery): mute=1 again on the new one.</summary>
        public static void OutputReplaced(ulong replacement)
        {
            _output = replacement;
            if (_mute && AkSoundEngine.IsInitialized())
                AkSoundEngine.SetOutputVolume(_output, 0f);
        }

        void LateUpdate()
        {
            if (_mute && !_muted && AkSoundEngine.IsInitialized())
            {
                _muted = true;
                AkSoundEngine.SetOutputVolume(_output, 0f);
                AudioListener.volume = 0f;
                PcConfig.Log("audio: muted (mute=1)");
            }
            if (_mode == 0)
                return;
            if (Application.isFocused)
            {
                // focus back: wake the engine ourselves. Wwise's controller does it on Windows / macOS / Linux, but compiles its
                // OnApplicationFocus out on Android (#if !UNITY_ANDROID) - the sound stayed suspended there for good (Pixel 9)
                if (_handled && AkSoundEngine.IsInitialized())
                    AkSoundEngine.WakeupFromSuspend();
                _handled = false;
                return;
            }
            if (_handled || !AkSoundEngine.IsInitialized())
                return;
            _handled = true;
            AkSoundEngine.WakeupFromSuspend();
            if (_mode == 1)
                AkSoundEngine.Suspend(true);
            AkSoundEngine.RenderAudio();
        }
    }
}
#endif
