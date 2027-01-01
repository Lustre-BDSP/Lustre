// The Play-mode boot driver, editor-only PC tooling - not game code.
//   BdspPlay.Run (-executeMethod): opens Assets/Scenes/level0.unity (the boot scene), enters Play mode, records every log message
//       (type, text, stack for errors / exceptions / asserts) to ../work/s32/play_<time>_log.txt, samples the loaded scenes every 5 s,
//       saves Game-view screenshots, leaves Play mode after ../work/s32/play_seconds.txt seconds (default 120) and quits.
//       Summary -> ../work/s32/play_<time>.txt (counts, the first unique errors with their first stack, scene timeline,
//       AssetManager / UnityEditorProxy "not found" lines).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class BdspPlay
{
    const string Phase = "bdsp_play_phase", Stamp = "bdsp_play_stamp", T0 = "bdsp_play_t0", WorkDir = "bdsp_play_work";
    static readonly object gate = new object();
    static double nextSample, nextShot;
    static int shots, lastSampleFrame;
    const string Duration = "bdsp_play_duration";

    // Output folder: ../work/<session>/, the session read from ../work/play_session.txt, default s32.
    // Resolved once when Run starts and kept for the whole run (across domain reloads), so a session file changed mid-run cannot
    // split one run's log, screenshots and summary over two folders.
    static string Work()
    {
        var kept = SessionState.GetString(WorkDir, "");
        if (kept != "") { Directory.CreateDirectory(kept); return kept; }
        return ResolveWork();
    }

    static string ResolveWork()
    {
        // the automated setup passes its work folder in BDSP_SETUP_WORK (output then goes to <work>/play)
        var setup = Environment.GetEnvironmentVariable("BDSP_SETUP_WORK");
        if (!string.IsNullOrEmpty(setup)) { var sd = Path.Combine(setup, "play"); Directory.CreateDirectory(sd); return sd; }
        string session = "s32";
        var f = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "work", "play_session.txt"));
        if (File.Exists(f) && File.ReadAllText(f).Trim().Length > 0) session = File.ReadAllText(f).Trim();
        var d = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "work", session)); Directory.CreateDirectory(d); return d;
    }
    static string Base() => Path.Combine(Work(), "play_" + SessionState.GetString(Stamp, "x"));
    static double Now() => EditorApplication.timeSinceStartup;

    static BdspPlay()
    {
        EditorApplication.update += Tick;
        if (SessionState.GetString(Phase, "") != "")
        {
            CacheLogState();
            Application.logMessageReceivedThreaded += OnLog;
        }
    }

    // Unity 7's CoreCLR editor keeps static state between Play sessions (no domain reload). Environment for testing that in an editor
    // that still reloads: BDSP_PLAY_RUNS=N plays N times in one editor session (one log + summary per run), BDSP_PLAY_NO_DOMAIN_RELOAD=1
    // enters Play mode without a domain reload for this run (the project's Enter Play Mode setting is restored at the end).
    const string RunsLeft = "bdsp_play_runs_left", OldOptions = "bdsp_play_old_options";

    // The menu asks to save modified scenes first (Cancel leaves the scene and the Play mode options as they are); the
    // -executeMethod entry point below stays non-interactive.
    [MenuItem("BDSP/Play/Boot from level0 (timed)")]
    static void RunFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        Run();
    }

    public static void Run()
    {
        SessionState.SetString(WorkDir, ResolveWork());
        int runs;
        if (!int.TryParse(Environment.GetEnvironmentVariable("BDSP_PLAY_RUNS") ?? "", out runs) || runs < 1)
            runs = 1;
        SessionState.SetInt(RunsLeft, runs);
        if (Environment.GetEnvironmentVariable("BDSP_PLAY_NO_DOMAIN_RELOAD") == "1")
        {
            SessionState.SetString(OldOptions, (EditorSettings.enterPlayModeOptionsEnabled ? "1" : "0") + "," + (int)EditorSettings.enterPlayModeOptions);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            Debug.Log("[BdspPlay] Play mode without domain reload, " + runs + " run(s)");
        }
        EditorSceneManager.OpenScene("Assets/Scenes/level0.unity", OpenSceneMode.Single);
        SetGameViewResolution();
        StartRun();
    }

    static void StartRun()
    {
        SessionState.SetString(Stamp, DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        File.WriteAllText(Base() + "_log.txt", "BDSP play log, unity " + Application.unityVersion + ", run " + SessionState.GetInt(RunsLeft, 1) + " from the end\n");
        shots = 0;
        SessionState.SetString(Phase, "enter");
        CacheLogState();
        Application.logMessageReceivedThreaded += OnLog;
        EditorApplication.EnterPlaymode();
    }

    // OnLog runs on any thread and also while Unity deserializes an asset (a warning raised during Resources.Load), where
    // SessionState / editor-time calls throw "not allowed to be called during serialization" - and that exception surfaced inside the
    // game's own Resources.Load. So the handler uses only values cached on the main thread (CacheLogState) plus a Stopwatch.
    static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    static volatile string logPath;
    static double playOffset = double.NaN;   // play time = clock seconds + playOffset; NaN = Play not entered yet

    static void CacheLogState()
    {
        logPath = Base() + "_log.txt";
        var t0 = SessionState.GetFloat(T0, 0f);
        playOffset = t0 > 0 ? Now() - t0 - clock.Elapsed.TotalSeconds : double.NaN;
    }

    static void OnLog(string condition, string stackTrace, LogType type)
    {
        try
        {
            var path = logPath;
            if (path == null)
                return;
            double off = playOffset;
            var sb = new StringBuilder();
            sb.Append(string.Format("[{0,7:F2}] {1}: {2}\n", double.IsNaN(off) ? 0f : (float)(clock.Elapsed.TotalSeconds + off), type, condition));
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                sb.Append("    " + (stackTrace ?? "").Replace("\n", "\n    ").TrimEnd() + "\n");
            lock (gate) File.AppendAllText(path, sb.ToString());
        }
        catch (Exception)
        {
            // never let the recorder throw into the code that logged
        }
    }

    static void Tick()
    {
        var phase = SessionState.GetString(Phase, "");
        if (phase == "") return;
        if (phase == "enter" && EditorApplication.isPlaying)
        {
            SessionState.SetFloat(T0, (float)Now());
            CacheLogState();
            SessionState.SetString(Phase, "play");
            float playSeconds = PlaySeconds();
            SessionState.SetFloat(Duration, playSeconds);
            nextSample = Now() + Math.Min(5, playSeconds / 2);
            nextShot = Now() + 10;
            // ../work/<session>/play_capfps.txt = N -> Time.captureFramerate = N (the game's 30): every frame then
            // advances game time by exactly 1/N s whatever the editor's real speed, so a script lands on the same frames run after run.
            var cf = Path.Combine(Work(), "play_capfps.txt");
            int capfps;
            if (File.Exists(cf) && int.TryParse(File.ReadAllText(cf).Trim(), out capfps) && capfps > 0)
            {
                Time.captureFramerate = capfps;
                Debug.Log("[BdspPlay] Time.captureFramerate = " + capfps);
            }
            PinClock();
            LoadInputScript();
            Sample();
        }
        else if (phase == "play" && EditorApplication.isPlaying)
        {
            double now = Now();
            bool finished = now - SessionState.GetFloat(T0, (float)now) >= SessionState.GetFloat(Duration, 120);
            if (!finished && now >= nextSample && Time.frameCount > lastSampleFrame)
            {
                nextSample = now + 5;
                Sample();
            }
            if (now >= nextShot && shots < 60) { nextShot = now + 10; ScreenCapture.CaptureScreenshot(Base() + "_shot" + (shots++).ToString("00") + ".png"); }
            if (finished)
            {
                Sample();
                SessionState.SetString(Phase, "exit");
                EditorApplication.ExitPlaymode();
            }
        }
        else if (phase == "play" && !EditorApplication.isPlayingOrWillChangePlaymode)
        {
            // Play mode ended before the timer (stopped by hand, or by the game): a cancelled run, not a result
            SessionState.SetString(Phase, "");
            Application.logMessageReceivedThreaded -= OnLog;
            RestoreOptions();
            Debug.LogWarning("[BdspPlay] Play mode ended before the timer - run cancelled, no summary written");
            if (Unattended())
                EditorApplication.Exit(1);
        }
        else if (phase == "exit" && !EditorApplication.isPlayingOrWillChangePlaymode)
        {
            SessionState.SetString(Phase, "");
            Application.logMessageReceivedThreaded -= OnLog;
            try
            {
                Summarize();
            }
            catch (Exception e)
            {
                Debug.LogError("[BdspPlay] summary not written: " + e);
                RestoreOptions();
                EditorApplication.Exit(1);
                return;
            }
            int left = SessionState.GetInt(RunsLeft, 1) - 1;
            SessionState.SetInt(RunsLeft, left);
            if (left > 0)
            {
                StartRun();
                return;
            }
            RestoreOptions();
            EditorApplication.Exit(0);
        }
    }

    // the project's Enter Play Mode setting, as it was before BDSP_PLAY_NO_DOMAIN_RELOAD changed it
    static void RestoreOptions()
    {
        var old = SessionState.GetString(OldOptions, "");
        if (old == "")
            return;
        var parts = old.Split(',');
        EditorSettings.enterPlayModeOptionsEnabled = parts[0] == "1";
        EditorSettings.enterPlayModeOptions = (EnterPlayModeOptions)int.Parse(parts[1]);
        SessionState.EraseString(OldOptions);
    }

    // started by -executeMethod (the setup's verify stage, a batch run) rather than from the menu: nobody is there to see a cancel
    static bool Unattended() => Application.isBatchMode || Array.IndexOf(Environment.GetCommandLineArgs(), "-executeMethod") >= 0;

    // ../work/<session>/play_resolution.txt = "WxH" selects a fixed-resolution Game view size (added once as
    // "BDSP WxH"), so the game renders - and ScreenCapture captures - at exactly the reference emulator's output size. BDSP presents
    // 1280x720 docked on Ryubing at scale 1. Internal editor API, reached by reflection (2019.4 GameViewSizes).
    static void SetGameViewResolution()
    {
        var f = Path.Combine(Work(), "play_resolution.txt");
        if (!File.Exists(f)) return;
        var parts = File.ReadAllText(f).Trim().ToLowerInvariant().Split('x');
        int w, h;
        if (parts.Length != 2 || !int.TryParse(parts[0], out w) || !int.TryParse(parts[1], out h))
        {
            Debug.LogWarning("[BdspPlay] play_resolution.txt: expected WxH");
            return;
        }
        try
        {
            var asm = typeof(Editor).Assembly;
            var sizesType = asm.GetType("UnityEditor.GameViewSizes");
            var instance = typeof(ScriptableSingleton<>).MakeGenericType(sizesType).GetProperty("instance").GetValue(null, null);
            var groupType = sizesType.GetProperty("currentGroupType").GetValue(instance, null);
            var group = sizesType.GetMethod("GetGroup").Invoke(instance, new[] { groupType });
            var getTexts = group.GetType().GetMethod("GetDisplayTexts");
            string label = "BDSP " + w + "x" + h;
            int index = Array.FindIndex((string[])getTexts.Invoke(group, null), s => s.Contains(label));
            if (index < 0)
            {
                var sizeType = asm.GetType("UnityEditor.GameViewSize");
                var kindType = asm.GetType("UnityEditor.GameViewSizeType");
                var size = sizeType.GetConstructor(new[] { kindType, typeof(int), typeof(int), typeof(string) })
                    .Invoke(new object[] { Enum.Parse(kindType, "FixedResolution"), w, h, label });
                group.GetType().GetMethod("AddCustomSize").Invoke(group, new[] { size });
                index = Array.FindIndex((string[])getTexts.Invoke(group, null), s => s.Contains(label));
            }
            var gameViewType = asm.GetType("UnityEditor.GameView");
            var gameView = EditorWindow.GetWindow(gameViewType);
            gameViewType.GetProperty("selectedSizeIndex", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                .SetValue(gameView, index, null);
            Debug.Log("[BdspPlay] Game view size " + label + " (index " + index + ")");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[BdspPlay] could not set the Game view size: " + e);
        }
    }

    // ../work/<session>/play_clock.txt = "HH:MM[:SS]" pins the field's time of day. GameManager.elapsedTimeOfDay =
    // (timeScale * (nowTime.Ticks % day) + tickOffset) % day (shipped) drives the lighting period / blend
    // (currentPeriodOfDayEx), EnvironmentController's minute clock and the wall clocks (FieldEventClockEntity); nowTime is
    // DateTime.Now, so two runs minutes apart - or across 04:00 / 10:00 / 17:00 / 20:00 - render differently. timeScale = 0 +
    // tickOffset = T freezes it at T (the shipped statics the debug Viewer also drives). Tooling only: no game code changes.
    static void PinClock()
    {
        var f = Path.Combine(Work(), "play_clock.txt");
        if (!File.Exists(f)) return;
        TimeSpan t;
        if (!TimeSpan.TryParse(File.ReadAllText(f).Trim(), System.Globalization.CultureInfo.InvariantCulture, out t))
        {
            Debug.LogWarning("[BdspPlay] play_clock.txt: not a time");
            return;
        }
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            var gm = asm.GetType("GameManager");
            if (gm == null || gm.GetProperty("tickOffset") == null) continue;
            gm.GetProperty("timeScale").SetValue(null, 0L);
            gm.GetProperty("tickOffset").SetValue(null, t.Ticks);
            Debug.Log("[BdspPlay] time of day pinned at " + t + " (GameManager.timeScale 0, tickOffset " + t.Ticks + ")");
            return;
        }
        Debug.LogWarning("[BdspPlay] GameManager not found - clock not pinned");
    }

    // ../work/<session>/play_input.txt -> PcPlatform.PcInput.SetScript (Assembly-CSharp, reached by reflection: this asmdef
    // references nothing). Loaded after Play mode starts (the domain reload on entering Play mode clears statics set before it).
    static void LoadInputScript()
    {
        var f = Path.Combine(Work(), "play_input.txt");
        if (!File.Exists(f)) return;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = asm.GetType("PcPlatform.PcInput");
            if (t == null) continue;
            t.GetMethod("SetScript").Invoke(null, new object[] { File.ReadAllText(f), Work() });
            Debug.Log("[BdspPlay] input script loaded: " + f);
            return;
        }
        Debug.LogWarning("[BdspPlay] PcPlatform.PcInput not found - input script not loaded");
    }

    static float PlaySeconds()
    {
        var file = Path.Combine(Work(), "play_seconds.txt");
        return File.Exists(file) && float.TryParse(File.ReadAllText(file).Trim(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float seconds) && seconds > 0 && !float.IsInfinity(seconds)
            ? seconds : 120;
    }

    static void Sample()
    {
        lastSampleFrame = Time.frameCount;
        var sb = new StringBuilder("SAMPLE frame " + Time.frameCount + " scenes:");
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var s = SceneManager.GetSceneAt(i);
            sb.Append(string.Format(" [{0}{1} loaded={2} roots={3}]", s.path, s == SceneManager.GetActiveScene() ? " ACTIVE" : "", s.isLoaded, s.isLoaded ? s.rootCount : 0));
        }
        Debug.Log("[BdspPlay] " + sb);
    }

    static void Summarize()
    {
        string[] lines;
        lock (gate) lines = File.ReadAllLines(Base() + "_log.txt");
        var entries = new List<KeyValuePair<string, string>>(); // (type+message, first stack line block)
        int errors = 0, exceptions = 0, warnings = 0, logs = 0;
        var firstStack = new Dictionary<string, string>(); var counts = new Dictionary<string, int>(); var order = new List<string>();
        for (int i = 0; i < lines.Length; i++)
        {
            var l = lines[i];
            if (!l.StartsWith("[")) continue;
            int c = l.IndexOf("] "); if (c < 0) continue;
            var rest = l.Substring(c + 2);
            if (rest.StartsWith("Error: ")) errors++; else if (rest.StartsWith("Exception: ")) exceptions++; else if (rest.StartsWith("Warning: ")) warnings++; else logs++;
            if (rest.StartsWith("Error: ") || rest.StartsWith("Exception: ") || rest.StartsWith("Assert: "))
            {
                var key = rest.Length > 300 ? rest.Substring(0, 300) : rest;
                if (!counts.ContainsKey(key)) { counts[key] = 0; order.Add(key); var st = new StringBuilder(); for (int j = i + 1; j < lines.Length && j < i + 13 && lines[j].StartsWith("    "); j++) st.AppendLine(lines[j]); firstStack[key] = st.ToString(); }
                counts[key]++;
            }
        }
        var sb = new StringBuilder();
        sb.AppendLine("BDSP play summary " + SessionState.GetString(Stamp, "") + " unity " + Application.unityVersion);
        sb.AppendLine(string.Format("messages: log {0}, warning {1}, error {2}, exception {3}; unique errors/exceptions {4}", logs, warnings, errors, exceptions, order.Count));
        sb.AppendLine("\nscene samples:");
        foreach (var l in lines.Where(x => x.Contains("[BdspPlay] SAMPLE"))) sb.AppendLine("  " + l.Substring(l.IndexOf("SAMPLE")));
        sb.AppendLine("\nnot-found lines (AssetManager / proxy / scenes):");
        foreach (var l in lines.Where(x => x.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0 || x.Contains("[UnityEditorProxy]") || x.Contains("Don't match")).Take(200)) sb.AppendLine("  " + l);
        sb.AppendLine("\nunique errors / exceptions (count, first stack):");
        foreach (var k in order.Take(80)) { sb.AppendLine(string.Format("  x{0} {1}", counts[k], k)); sb.Append(firstStack[k]); }
        sb.AppendLine("BDSP_PLAY_DONE");
        File.WriteAllText(Base() + ".txt", sb.ToString());
        Debug.Log("BDSP_PLAY_DONE");
    }
}
