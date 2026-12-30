#if !SWITCH
// PC platform layer: the log of a phone.
//
// An app on a phone has no console, and the system ends one that takes too much memory without a word. Lustre-log.txt in the app's folder gets every
// line of Unity's log and every five seconds the state: pictures per second, the time of the scripts, the renderer and the graphics card,
// memory used / left / at most, picture size, heat. The run before is kept as Lustre-log-before.txt. On iOS native/ios_app/LustrePhone.m opens the
// file, before Unity, and writes a crash into it; on Android native/android_app. Without such a native part (a PC in tests: LUSTRE_AS_PHONE=1) it is a
// plain file, without heat. What converting takes, stage by stage: PcStageLog.
using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PcPlatform
{
    [DefaultExecutionOrder(-32001)]
    public sealed class PcPhoneLog : MonoBehaviour
    {
        const float Every = 5;

        // ---- what differs between the systems
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void lustre_phone_log(string line);
        [DllImport("__Internal")] static extern void lustre_phone_state(string line);
        [DllImport("__Internal")] static extern void lustre_phone_watch();
        [DllImport("__Internal")] static extern long lustre_phone_memory(int what);
        [DllImport("__Internal")] static extern int lustre_phone_heat();
        [DllImport("__Internal")] static extern int lustre_phone_saving();
        static void OpenFile() => lustre_phone_watch();              // (the file is open; Unity has put its own crash handlers in place by now)
#elif UNITY_ANDROID && !UNITY_EDITOR
        [DllImport("lustre_phone")] static extern void lustre_phone_log(string line);
        [DllImport("lustre_phone")] static extern void lustre_phone_state(string line);
        [DllImport("lustre_phone")] static extern void lustre_phone_watch();
        [DllImport("lustre_phone")] static extern long lustre_phone_memory(int what);
        [DllImport("lustre_phone")] static extern int lustre_phone_heat();
        [DllImport("lustre_phone")] static extern int lustre_phone_saving();
        static void OpenFile() => lustre_phone_watch();              // (opened by LustreApp before Unity)
#else
        static StreamWriter file;
        static readonly object gate = new object();
        static void lustre_phone_log(string line) { lock (gate) file?.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff ") + line); }
        static void lustre_phone_state(string line) { }
        static long most;
        static long lustre_phone_memory(int what)
        {
            if (what == 1) return Math.Max(0, PcMemory.Available(true));
            if (what == 0) most = Math.Max(most, Math.Max(0, PcMemory.Now().Used));
            return what == 0 ? Math.Max(0, PcMemory.Now().Used) : most;
        }
        static int lustre_phone_heat() => 0;
        static int lustre_phone_saving() => 0;
        static void OpenFile()
        {
            string path = FilePath;
            if (File.Exists(path)) { File.Delete(Before); File.Move(path, Before); }
            file = new StreamWriter(path, false) { AutoFlush = true };
        }
#endif

        // ---- the same everywhere
        public static string FilePath => Path.Combine(PcPaths.UserDir, "Lustre-log.txt");
        static string Before => Path.Combine(PcPaths.UserDir, "Lustre-log-before.txt");
        static string MB(long bytes) => (bytes >> 20) + " MB";
        const string Away = "in the background from here on", Closed = "closed", Anew = "Lustre starts again, as asked", NotAnew = "Lustre did not start again", InFront = "in front; ";
        static bool open;

        /// <summary>Before Lustre ends itself to start again (PcProgram.Relaunch, PcAndroid.StartAnew), and when nothing came of it.</summary>
        internal static void StartsAnew(bool yes = true) { if (open) lustre_phone_log(yes ? Anew : NotAnew); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Open()
        {
            if (!PcTarget.Phone || open) return;
            try { OpenFile(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogWarning("[PcPhoneLog] " + e.Message); return; }
            open = true;
            Application.logMessageReceivedThreaded += Line;
            Application.lowMemory += () => lustre_phone_log("THE SYSTEM ASKS FOR MEMORY: " + State());
            Debug.Log("[PcPhoneLog] " + SystemInfo.deviceModel + " | " + SystemInfo.operatingSystem + " | " + SystemInfo.processorCount + " cores | " + SystemInfo.systemMemorySize + " MB | " +
                      SystemInfo.graphicsDeviceName + " | " + SystemInfo.graphicsDeviceVersion + " | this app may use " + MB(lustre_phone_memory(0) + lustre_phone_memory(1)));
            Last();
        }

        // how the run before ended, for a reader who has only this file
        static void Last()
        {
            try
            {
                if (!File.Exists(Before)) return;
                using var f = new FileStream(Before, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                f.Position = Math.Max(0, f.Length - 6000);
                var lines = new StreamReader(f).ReadToEnd().TrimEnd().Split('\n');
                string end = lines[lines.Length - 1];
                // (a few lines can still follow while the app is being ended for it)
                int anew = Array.FindLastIndex(lines, l => l.EndsWith(Anew));
                bool wanted = anew >= 0 && !Array.Exists(lines[anew..], l => l.EndsWith(NotAnew) || l.Contains(InFront));
                Debug.Log("[PcPhoneLog] " + (end.EndsWith(Closed) ? "the run before was closed" : !end.Contains("END OF THE CRASH") && wanted ? "the run before ended to start again" : end.EndsWith(Away) ? "the run before ended in the background"
                    : end.Contains("END OF THE CRASH") ? "THE RUN BEFORE CRASHED: see Lustre-log-before.txt"
                    : "THE RUN BEFORE ENDED WITHOUT CLOSING, perhaps for want of memory. Its last line: " + end));
            }
            catch (IOException) { }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Watch()
        {
            if (!open) return;
            var o = new GameObject("Lustre phone log") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(o);
            o.AddComponent<PcPhoneLog>();
            o.AddComponent<PcPhoneLogEnd>();
            SceneManager.sceneLoaded += (s, m) => lustre_phone_log("scene " + s.name);
            lustre_phone_log("start-up hooks done; " + State());
        }

        static void Line(string text, string stack, LogType type)
        {
            bool bad = type == LogType.Exception || type == LogType.Error || type == LogType.Assert;
            lustre_phone_log((bad ? "ERROR " : type == LogType.Warning ? "warning " : "") + text + (bad && !string.IsNullOrEmpty(stack) ? "\n" + stack.TrimEnd() : ""));
        }

        static readonly string[] Heat = { "normal", "warm", "HOT", "CRITICAL" };
        static readonly FrameTiming[] times = new FrameTiming[1];
        static double scripts, render, card, slowest;        // ms since the last state line, and the slowest picture
        static int pictures, timed;
        static float since;
        static long began;

        static string State()
        {
            int h = Mathf.Clamp(lustre_phone_heat(), 0, Heat.Length - 1);
            float seconds = Mathf.Max(0.001f, Time.realtimeSinceStartup - since);
            return (pictures > 0 ? (pictures / seconds).ToString("0") + " fps, slowest " + slowest.ToString("0") + " ms, scripts " + (scripts / pictures).ToString("0.0") + " ms, render thread " +
                                   (render / Math.Max(1, timed)).ToString("0.0") + " ms, graphics card " + (card / Math.Max(1, timed)).ToString("0.0") + " ms | " : "") +
                   "memory used " + MB(lustre_phone_memory(0)) + ", left " + MB(lustre_phone_memory(1)) + ", at most " + MB(lustre_phone_memory(2)) + " | picture " + Screen.width + "x" + Screen.height +
                   " | heat " + Heat[h] + (lustre_phone_saving() != 0 ? ", power saving" : "") + " | " + SceneManager.GetActiveScene().name;
        }

        int width, height, heat;
        Rect safe;
        float noted;

        void Update()
        {
            began = System.Diagnostics.Stopwatch.GetTimestamp();
            pictures++;
            slowest = Math.Max(slowest, Time.unscaledDeltaTime * 1000.0);
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, times) == 1) { timed++; render += times[0].cpuRenderThreadFrameTime; card += times[0].gpuFrameTime; }
            if (Screen.width != width || Screen.height != height || Screen.safeArea != safe)
            {
                width = Screen.width; height = Screen.height; safe = Screen.safeArea;
                var holes = new System.Text.StringBuilder();
                foreach (var r in Screen.cutouts) holes.Append(' ').Append(r);
                lustre_phone_log("screen " + width + "x" + height + ", " + Screen.orientation + ", safe area " + safe + ", cutouts" + (holes.Length > 0 ? holes.ToString() : " none") + ", " + Screen.dpi + " dpi");
            }
            float t = Time.realtimeSinceStartup;
            if (t - noted >= 1) { noted = t; lustre_phone_state(State()); }
            int h = lustre_phone_heat();
            if (t - since < Every && h == heat) return;
            heat = h;
            lustre_phone_log(State());
            Fresh(t);
        }

        static void Fresh(float t) { since = t; pictures = timed = 0; scripts = render = card = slowest = 0; }

        internal static void Ended() => scripts += (System.Diagnostics.Stopwatch.GetTimestamp() - began) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        void OnApplicationPause(bool paused)
        {
            if (!paused) lustre_phone_log(InFront + State());
            PcStageLog.InBackground(paused);
            if (paused) { lustre_phone_log(State()); lustre_phone_log(Away); }       // (Away last: Last() looks for it)
            Fresh(Time.realtimeSinceStartup);
        }

        void OnApplicationQuit() => lustre_phone_log(Closed);
    }

    /// <summary>The end of a picture's script work (PcPhoneLog runs first, this one last).</summary>
    [DefaultExecutionOrder(32000)]
    sealed class PcPhoneLogEnd : MonoBehaviour
    {
        void LateUpdate() => PcPhoneLog.Ended();
    }
}
#endif
