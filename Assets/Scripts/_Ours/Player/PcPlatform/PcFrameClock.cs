#if !SWITCH
// PC platform layer: frame rates above the shipped 30 fps.
//
// The Switch game runs at 30 fps: Sequencer sets Application.targetFrameRate = 30 and the shipped QualitySettings vSyncCount is 2.
// Game code then treats "one Update" as "1/30 s" in three ways, each converted under `#if PC_UNLOCKED_FPS` (Scripting Define
// Symbols, Standalone) with the shipped line kept in the `#else` branch - delete the symbol and every game file compiles as shipped:
//   1. frame <-> second conversions through Application.targetFrameRate      -> PcFrameClock.LogicRate (30)
//   2. UIManager.Fps() = 60 / vSyncCount (= 30 shipped) as a speed unit      -> PcFrameClock.LogicRate
//   3. per-Update steps: counters (x++), waits (for n: yield return null), fixed per-frame motion (pos += 0.1f)
//        integer counters / frame waits  -> PcFrameClock.Ticks  (whole 30 Hz ticks elapsed this frame: 0, 1, 2 ...)
//        continuous float motion         -> PcFrameClock.Frames (fractional 30 Hz frames this frame = deltaTime * 30)
// With Time.captureFramerate = 30 (the play driver's comparison runs) deltaTime is exactly 1/30, Frames = Ticks = 1 every frame and
// the game behaves exactly as shipped.
//
// The cap (PcFrameRate): <user folder>/settings.ini, line `fps=<n>`; 0 or missing = uncapped (the default),
// 30 = the shipped pace. A play-driver run with Time.captureFramerate set (every comparison run: play_capfps.txt = 30) runs at
// that pace; scripted runs without play_capfps.txt use the cap, so high-fps behaviour can be tested by script.
using System.Collections;
using System.IO;
using UnityEngine;

namespace PcPlatform
{
    public static class PcFrameClock
    {
        // The shipped logic rate: one shipped Update = 1/30 s.
        public const int LogicRate = 30;

        // Fractional 30 Hz frames elapsed this rendered frame (deltaTime is already clamped by Time.maximumDeltaTime, as every
        // deltaTime-based game system sees it).
        // Under Time.captureFramerate (comparison runs) the value is the exact ratio, so captureFramerate = 30 gives exactly 1.0 and every
        // `x * Frames` conversion is bit-identical to the shipped `x` (deltaTime * 30 would be 0.99999994).
        public static float Frames
        {
            get
            {
                int capture = Time.captureFramerate;
                if (capture > 0)
                    return capture == LogicRate ? 1f : (float)LogicRate / capture;
                return Time.deltaTime * LogicRate;
            }
        }

        // 30 Hz frames in a deltaTime the caller was HANDED (a view system's OnUpdate(deltaTime) argument). Loops that simulate
        // frames inside one rendered frame pass 1/30, so each call is one frame. Within 1e-4 of 1 it returns exactly 1, so the
        // captureFramerate-30 deltaTime (0.0333333 -> 0.99999994) behaves as the shipped `+ 1`.
        public static float FramesOf(float deltaTime)
        {
            float f = deltaTime * LogicRate;
            return f > 0.9999f && f < 1.0001f ? 1f : f;
        }

        static int tickFrame = -1;
        static int ticks;
        static float accumulator;

        // Whole 30 Hz ticks elapsed this rendered frame, from one accumulator shared by every caller, so all counters of a frame
        // agree. The small epsilon makes 30 fps (deltaTime 0.0333333 -> 0.99999994 frames) give exactly 1 tick per frame.
        public static int Ticks
        {
            get
            {
                if (tickFrame != Time.frameCount)
                {
                    tickFrame = Time.frameCount;
                    accumulator += Frames;
                    ticks = Mathf.FloorToInt(accumulator + 0.001f);
                    accumulator -= ticks;
                    if (accumulator < 0f)
                        accumulator = 0f;
                }
                return ticks;
            }
        }

        // How far this rendered frame is into the next 30 Hz tick (0..1): for drawing between two per-tick states.
        public static float TickFraction
        {
            get { int unused = Ticks; return Mathf.Clamp01(accumulator); }
        }
    }

    // Applies the frame-rate cap. Runs before every other script (order -32000), every frame, because the game's Sequencer writes
    // Application.targetFrameRate = 30 during startup.
    [DefaultExecutionOrder(-32000)]
    public class PcFrameRate : MonoBehaviour
    {
        // 0 = uncapped.
        public static int Cap { get; private set; }
        public static string SettingsPath { get { return PcPaths.Settings; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            Cap = ReadCap();
#if UNITY_ANDROID && !UNITY_EDITOR && PC_UNLOCKED_FPS
            PcAndroid.RequestRefreshRate(Cap);
#endif
            VSync = ReadVSync();
            var go = new GameObject("PcFrameRate");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            go.AddComponent<PcFrameRate>();
#if PC_UNLOCKED_FPS
#if !UNITY_EDITOR && UNITY_STANDALONE_WIN
            timeBeginPeriod(1);   // 1 ms Sleep granularity for the limiter (Windows default 15.6 ms); reset by Windows at process exit
#endif
            PcConfig.Log("frame rate: " + (Cap > 0 ? Cap + " fps" : "uncapped") + " (" + SettingsPath + ", fps=<n>, 0 = uncapped, 30 = shipped)");
#else
            PcConfig.Log("frame rate: shipped 30 fps (PC_UNLOCKED_FPS not defined)");
#endif
        }

        // Options > Frame Rate (PcDisplayOptions). 0 = uncapped; Update() applies it from the next frame.
        public static void SetCap(int cap, bool save)
        {
            Cap = Mathf.Max(0, cap);
#if UNITY_ANDROID && !UNITY_EDITOR && PC_UNLOCKED_FPS
            PcAndroid.RequestRefreshRate(Cap);
#endif
            PcConfig.Log("frame rate: " + (Cap > 0 ? Cap + " fps" : "uncapped") + (save ? " (saved to settings.ini)" : ""));
            if (save)
                PcSettingsIni.Set(null, "fps=" + Cap);
        }

        /// <summary>(PcGameSpeed) The game steps a second fast-forward needs for the speed it is set to, 0 while it does not run. The game is
        /// made for steps of 1/30 s and no step is made longer, so it takes more of them: where the screen's V-Sync or the cap leaves fewer
        /// frames than that, several steps are computed for one picture (OnDemandRendering) and the pictures stay at the rate the player
        /// chose. Not on phones: their screen sets the pace.</summary>
        public static int Fast { get; set; }

        /// <summary>The effective cap under Unity's mobile refresh-divisor pacing at the currently active display mode.</summary>
        [UnityEngine.Scripting.Preserve]
        public static float MobileLimit(int cap, int refresh)
        {
            return cap <= 0 || cap >= refresh ? refresh : (float)refresh / Mathf.CeilToInt((float)refresh / cap);
        }

        // a phone: 60 until the player chooses otherwise (its screen may do 120, its battery and heat may not)
        static int FirstCap => PcTarget.Phone ? 60 : 0;

        static int ReadCap()
        {
            try
            {
                if (!File.Exists(SettingsPath))
                {
                    File.WriteAllText(SettingsPath, "# PC frame-rate cap: fps=0 uncapped, fps=30 the shipped pace, any other value = that cap\nfps=" + FirstCap + "\n");
                    return FirstCap;
                }
                foreach (var raw in PcSettingsIni.Lines())
                {
                    var line = raw.Trim();
                    if (line.StartsWith("fps="))
                    {
                        int v;
                        if (int.TryParse(line.Substring(4).Trim(), out v) && v >= 0)
                            return v;
                    }
                }
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] settings.ini: " + e.Message);
            }
            return FirstCap;
        }

        // V-Sync (without it the screen tears, clearly so in the opening video), settings.ini `vsync=1|0`,
        // default ON. Pacing used to run with vSyncCount 0 = frames swapped mid-scan = tearing (worst in exclusive full screen and on
        // panning video); the shipped game paces by vSync (vSyncCount 2). Options > V-Sync (PcDisplayOptions) sets it.
        public static bool VSync { get; private set; }

        public static void SetVSync(bool on, bool save)
        {
            VSync = on;
            PcConfig.Log("V-Sync: " + (on ? "on" : "off") + (save ? " (saved to settings.ini)" : ""));
            if (save)
                PcSettingsIni.Set("# vsync: 1 = on (no tearing; the frame rate follows the monitor), 0 = off", "vsync=" + (on ? 1 : 0));
        }

        static bool ReadVSync()
        {
            string v = PcSettingsIni.Get("vsync");
            return v == null || v.Trim() != "0";
        }

        // V-Sync on: a cap the refresh rate divides (30 on 60 Hz, 60 on 120 / 240 Hz) becomes that whole swap interval (Unity allows
        // 1..4) = exact, tear-free pacing; any other cap swaps every refresh and the limiter holds the cap. Unlimited = every refresh.
        // (Rounding every cap to the nearest interval would give 144 for 120 on 144 Hz, 72 for 60, and 60 for 30 on 240 Hz.)
        static int SyncInterval(int cap, int refresh)
        {
            if (cap <= 0 || cap >= refresh)
                return 1;
            for (int n = 2; n <= 4; n++)
                if (Mathf.Abs((float)refresh / n - cap) <= 1f)
                    return n;
            return 1;
        }

        public static int Refresh()
        {
            int refresh = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
            return refresh > 0 ? refresh : 60;
        }

#if PC_UNLOCKED_FPS
#if !UNITY_EDITOR && UNITY_STANDALONE_WIN
        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        static extern uint timeBeginPeriod(uint period);
#endif

        int loggedTarget = int.MinValue, loggedVSync = int.MinValue, loggedLimit = int.MinValue;
        int target, vsync, limit;
        static float Pictures => Mathf.Min(Cap > 0 ? Cap : float.MaxValue, VSync ? Refresh() : float.MaxValue);      // a second, at most

        void Update()
        {
            int every = 1;
            if (Time.captureFramerate > 0)
            {
                target = PcFrameClock.LogicRate;   // play-driver runs: the exact shipped pace
                vsync = 0;
                limit = 0;
            }
            else if (Fast > 0 && !Application.isMobilePlatform && Fast * .95f > Pictures)
            {
                target = Fast;
                vsync = 0;
                limit = 0;
                every = Mathf.CeilToInt(Fast * .95f / Pictures);
            }
            else if (VSync && !Application.isMobilePlatform)       // (phones swap with the screen anyway and know no vSyncCount; without a target they run at 30)
            {
                target = -1;
                vsync = SyncInterval(Cap, Refresh());
                limit = Cap;
            }
            else
            {
                target = Cap > 0 ? Cap : Application.isMobilePlatform ? Refresh() : -1;   // no V-Sync: Unity's own targetFrameRate limiter
                vsync = 0;
                limit = 0;
            }
            if (Application.targetFrameRate != target)
                Application.targetFrameRate = target;
            // (The editor ignores vSyncCount.) UIManager.Fps() no longer reads it under PC_UNLOCKED_FPS.
            if (QualitySettings.vSyncCount != vsync)
                QualitySettings.vSyncCount = vsync;
            if (UnityEngine.Rendering.OnDemandRendering.renderFrameInterval != every)
                UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = every;
            if (target != loggedTarget || vsync != loggedVSync || limit != loggedLimit)
            {
                loggedTarget = target;
                loggedVSync = vsync;
                loggedLimit = limit;
                PcConfig.Log(string.Format("frame pacing: vSyncCount {0}, targetFrameRate {1}, limiter {2} (monitor {3} Hz, cap {4}, V-Sync {5})",
                    vsync, target, limit > 0 ? limit.ToString() : "off", Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value),
                    Cap > 0 ? Cap.ToString() : "unlimited", VSync ? "on" : "off") + (every > 1 ? ", one picture for " + every + " steps" : ""));
                measureFrom = Now + 1.0;   // let the change settle, then measure
                measureFrames = 0;
            }
        }

        // V-Sync is not a cap (seen: a cap of 180 fps with V-Sync on ran at 319 fps). A driver set to "V-Sync off" (or a display path that
        // ignores the swap interval) leaves vSyncCount without effect, and Unity ignores targetFrameRate while vSyncCount > 0 - so
        // nothing limited the rate. With V-Sync on and a cap, this limiter waits at the end of the frame (before Present) until the
        // frame's deadline. 0.5 % slack: when V-Sync works at an exact interval the swap paces the frames and the limiter never waits.
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        static double Now { get { return clock.Elapsed.TotalSeconds; } }
        double deadline;

        IEnumerator Start()
        {
            var endOfFrame = new WaitForEndOfFrame();
            while (true)
            {
                yield return endOfFrame;
                Limit();
                Measure();
            }
        }

        void Limit()
        {
            if (limit <= 0)
            {
                deadline = 0;
                return;
            }
            double period = 1.0 / (limit * 1.005);
            double now = Now;
            if (deadline == 0 || now > deadline + period)
                deadline = now;   // first frame or a hitch: start over, no catch-up burst
            else
            {
                while (now < deadline)
                {
                    double left = deadline - now;
                    System.Threading.Thread.Sleep(left > 0.002 ? (int)((left - 0.0015) * 1000) : 0);
                    now = Now;
                }
            }
            deadline += period;
        }

        // the rate the screen really got, logged once ~1 s after every pacing change (over 2 s), so a player's Player.log shows it.
        double measureFrom = -1, measureStart;
        int measureFrames;

        void Measure()
        {
            if (measureFrom < 0)
                return;
            double now = Now;
            if (now < measureFrom)
                return;
            if (measureFrames++ == 0)
            {
                measureStart = now;
                return;
            }
            if (now - measureStart < 2.0)
                return;
            double fps = (measureFrames - 1) / (now - measureStart);
            measureFrom = -1;
            int refresh = Refresh();
            string note = vsync > 0 && fps > refresh / (double)vsync * 1.1
                ? " - V-SYNC NOT HONOURED (driver / display override)" + (limit > 0 ? "; the limiter holds the cap" : "; nothing caps Unlimited")
                : "";
            PcConfig.Log("frame pacing measured: " + fps.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " fps" + note);
        }
#endif
    }
}
#endif
