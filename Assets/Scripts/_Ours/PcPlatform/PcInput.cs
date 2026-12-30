#if !SWITCH
// PC platform layer: scripted controller input for automated editor play runs.
// The editor play driver (Assets/Editor/BdspAudit/BdspPlay.cs) loads a script with SetScript before Play mode starts; PcHid ORs the
// current step into the Pro Controller state every frame. Times are game-frame seconds (Time.unscaledTime: real seconds, or exactly
// 1/N per frame when the play driver sets Time.captureFramerate = N). One script drives BOTH sides of a comparison: a line
// starting with `ed:` is editor-only (the prefix is removed), one starting with `ryu:` is for the reference emulator's BdspAuto
// runner only (skipped here).
//
// Script, one command per line ('#' starts a comment):
//   wait <seconds>                         nothing pressed for that long
//   press <buttons> [<hold seconds=0.1>]   press, hold, release, then a 0.15 s gap; <buttons> = A, A+B, Down ... (NpadButton names)
//   hold <buttons> <seconds>               press and hold, no gap
//   stick <L|R> <x> <y> <seconds>          tilt a stick (-1..1, y up), then centre
//   waitscene <text> [<timeout s=120>]     wait until a loaded scene's path contains <text> (logs a timeout and goes on)
//   repeat <n> <buttons> [<gap s=0.4>]     press n times, <gap> apart (text advance). Directly before `waitscene <text>` (the
//                                          tests' "repeat 3 A 3 / waitscene Field" through the title) it stops pressing once that
//                                          scene has loaded, unless the scene was already loaded when it began: uncapped (fps=0,
//                                          ff 4) the field loaded before the third press, which talked to the NPC in front of the
//                                          player and left that talk waiting for a key (2026-12-19)
//   log <text>                             Debug.Log a marker into the play log
//   shot <name>                            ScreenCapture.CaptureScreenshot(<name>.png) into the driver's folder. The capture happens at the END
//                                          of the frame: instant steps after it (probe, the start of a press, swkbd) run in the same frame
//                                          and their effect can already be in the picture - put a `wait` after a shot that must freeze a state
//   shotin <seconds> <name> [<n> <gap s>]  schedule a shot (or n shots <gap> apart: <name>_00, _01 ...) <seconds> from now and go
//                                          on at once - for pictures while a `hold` or `stick` runs (walking)
//   mouse <x> <y>                          the scripted mouse pointer to (x, y) pixels from the game window's top left (PcMouseUi)
//   click <L|R> [<x> <y>]                  (move there, then) press the mouse button for 0.1 s, release, 0.15 s
//   mousebutton <L|R> <down|up>            press / release a mouse button and go on
//   wheel <notches>                        the mouse wheel (+ up, - down)
//   touch <id> <down|move|up> [<x> <y>]    a scripted finger (PcTouchControls) goes down / moves / lifts, and go on
//   tap <x> <y>                            a finger down at (x, y) for 0.1 s, then lifted, 0.15 s
//   swipe <x0> <y0> <x1> <y1> <seconds>    a finger down at (x0, y0), moved to (x1, y1) over the time, lifted, 0.1 s
//   gpucapture <name>                      RenderDoc capture of the next frame into <driver's folder>/<name>_frame<N>.rdc (PcRenderDoc;
//                                          only when the player was started under RenderDoc - renderdoccmd capture ...)
//   probe <GameObject name>                editor only: BdspUiProbe.Dump (Assets/Editor/BdspProbe) writes the object's UI layout;
//   probe ui:<path substring>              ... every active object on matching paths: Image / sprite / CanvasRenderer / TMP text / Animator
//   probe audio                            ... every Wwise object's playing IDs and play positions
//   swkbd <text ...>                       queue the next software-keyboard answer (PcSwkbd; the rest of the line, spaces kept)
//   swkbdcancel                            queue a canceled software keyboard
//   swkbdshow                              the next software keyboard is shown on the screen as for a player, for fingers and keys
//   clipboard <text ...>                   put the text into the clipboard, as if copied elsewhere
//   ...and the test commands of PcTest (state waits, route walking, PASS / FAIL checks, cheats, ff, quit) - see PcTest.cs
using System;
using System.Collections.Generic;
using System.Globalization;
using nn.hid;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PcPlatform
{
    public static class PcInput
    {
        class Step
        {
            public string op;
            public NpadButton buttons;
            public float seconds, x, y, gap, x2, y2;
            public int count;
            public bool right;
            public string text;
            public PcTest.Run run;     // a PcTest command (state waits, walking, checks, cheats)
            public string untilScene;  // repeat: the next step's waitscene text (stop pressing once it has loaded)
            public bool untilArmed;    // repeat: that scene was not loaded when the step began
        }

        static readonly List<Step> steps = new List<Step>();
        static int index;
        static float stepStart = -1f;
        static string shotFolder = "";

        // Android and iOS: Unity puts every screenshot under Application.persistentDataPath (an absolute folder too - it failed
        // with "Failed to store screen shot", 2026-11-29): the bare name there (Android: Android/data/<id>/files, adb-readable)
        static string ShotPath(string name) =>
            Application.isMobilePlatform ? name + ".png" : System.IO.Path.Combine(shotFolder, name + ".png");
        public static string ShotFolder => shotFolder;
        /// <summary>A screenshot named like the script's shot steps (test commands: PcTest seqshots).</summary>
        public static void Shot(string name) => ScreenCapture.CaptureScreenshot(ShotPath(name));

        public static bool Active { get { return index < steps.Count; } }

        // True for the rest of the session once a script with steps was loaded: PcHid then ignores the physical keyboard / pad.
        public static bool Scripted { get; private set; }

        // Player builds: `-pcinput <script file>` on the command line loads a script at start (benchmarks, headless tests on any
        // platform - no window focus or OS input injection needed); `shot` captures go next to the script.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void LoadFromCommandLine()
        {
            // (Android: no command line - PcArgs adds args.txt's lines)
            var args = UnityEngine.Application.platform == UnityEngine.RuntimePlatform.Android ? PcArgs.AllArgs : Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] != "-pcinput")
                    continue;
                try
                {
                    SetScript(System.IO.File.ReadAllText(args[i + 1]), System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(args[i + 1])));
                    // test logs: no stack trace under plain Log / Warning lines (they were ~3/4 of a scripted run's log - the
                    // hitch lines' 9-frame traces); errors and exceptions keep theirs. -logtraces keeps them all.
                    if (Array.IndexOf(args, "-logtraces") < 0)
                    {
                        Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
                        Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
                    }
                    PcConfig.Log("input script: " + args[i + 1] + " (" + steps.Count + " steps; keyboard and pads ignored)");
                }
                catch (Exception e)
                {
                    PcConfig.Log("input script " + args[i + 1] + ": " + e.Message);
                }
                return;
            }
        }

        // Called by the editor play driver (reflection) before Play mode; `folder` receives the `shot` captures.
        public static void SetScript(string text, string folder)
        {
            steps.Clear();
            index = 0;
            stepStart = -1f;
            shotFolder = folder ?? "";
            var lines = (text ?? "").Split('\n');
            for (int n = 0; n < lines.Length; n++)
            {
                string line = lines[n];
                int hash = line.IndexOf('#');
                if (hash >= 0)
                    line = line.Substring(0, hash);
                line = line.Trim();
                if (line.StartsWith("ryu:", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (line.StartsWith("ed:", StringComparison.OrdinalIgnoreCase))
                    line = line.Substring(3);
                var t = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (t.Length == 0)
                    continue;
                var s = new Step { op = t[0].ToLowerInvariant() };
                try
                {
                    switch (s.op)
                    {
                        case "wait": s.seconds = D(t[1]); break;
                        case "press": s.buttons = B(t[1]); s.seconds = t.Length > 2 ? D(t[2]) : 0.1f; break;
                        case "hold": s.buttons = B(t[1]); s.seconds = D(t[2]); break;
                        case "stick": s.right = t[1].ToUpperInvariant() == "R"; s.x = F(t[2]); s.y = F(t[3]); s.seconds = D(t[4]); break;
                        case "waitscene": s.text = t[1]; s.seconds = t.Length > 2 ? D(t[2]) : 120f; break;
                        case "repeat": s.count = int.Parse(t[1], CultureInfo.InvariantCulture); s.buttons = B(t[2]); s.gap = t.Length > 3 ? D(t[3]) : 0.4f; break;
                        case "log": s.text = line.Trim().Substring(3).Trim(); break;
                        case "shot": s.text = t[1]; break;
                        case "shotin": s.seconds = D(t[1]); s.text = t[2]; s.count = t.Length > 3 ? int.Parse(t[3], CultureInfo.InvariantCulture) : 1;
                            s.gap = t.Length > 4 ? D(t[4]) : 0.1f; break;
                        case "gpucapture": s.text = t[1]; break;
                        case "mouse": s.x = F(t[1]); s.y = F(t[2]); break;
                        case "click": s.right = t[1].ToUpperInvariant() == "R"; s.x = t.Length > 3 ? F(t[2]) : float.NaN; s.y = t.Length > 3 ? F(t[3]) : float.NaN; break;
                        case "mousebutton": s.right = t[1].ToUpperInvariant() == "R"; s.count = t[2].ToLowerInvariant() == "down" ? 1 : 0; break;
                        case "wheel": s.count = int.Parse(t[1], CultureInfo.InvariantCulture); break;
                        case "touch": s.count = int.Parse(t[1], CultureInfo.InvariantCulture); s.text = t[2].ToLowerInvariant();
                            s.x = t.Length > 4 ? F(t[3]) : float.NaN; s.y = t.Length > 4 ? F(t[4]) : float.NaN; break;
                        case "tap": s.x = F(t[1]); s.y = F(t[2]); break;
                        case "swipe": s.x = F(t[1]); s.y = F(t[2]); s.x2 = F(t[3]); s.y2 = F(t[4]); s.seconds = D(t[5]); break;
                        case "probe": s.text = t[1]; break;
                        case "swkbd": s.text = line.Trim().Substring(5).Trim(); break;
                        case "swkbdcancel": s.text = null; break;
                        case "swkbdshow": break;
                        case "clipboard": s.text = line.Trim().Substring(9).Trim(); break;
                        case "relaunched":
                            // the start menu starts the player again with the same script: that run goes on after this line
                            if (PcArgs.Has("--relaunched")) steps.Clear();
                            continue;
                        default:
                            if (!PcTest.Knows(s.op))
                                throw new FormatException("unknown command");
                            s.run = PcTest.Parse(t);
                            break;
                    }
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogError("[PcInput] script line " + (n + 1) + " '" + lines[n].Trim() + "': " + e.Message);
                    continue;
                }
                if (s.op == "waitscene" && steps.Count > 0 && steps[steps.Count - 1].op == "repeat")
                    steps[steps.Count - 1].untilScene = s.text;
                steps.Add(s);
            }
            Scripted = steps.Count > 0;
            PcConfig.Log("input script: " + steps.Count + " steps");
        }

        static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

        // a duration: finite (NaN or Infinity never ends a wait - the line is refused instead; positions keep NaN for "none")
        static float D(string s)
        {
            float v = F(s);
            if (float.IsNaN(v) || float.IsInfinity(v))
                throw new FormatException("not a finite duration: " + s);
            return v;
        }

        static NpadButton B(string s)
        {
            NpadButton b = NpadButton.None;
            foreach (var part in s.Split('+'))
                b |= (NpadButton)Enum.Parse(typeof(NpadButton), part, true);
            return b;
        }

        static readonly List<(float at, string name)> scheduledShots = new List<(float at, string name)>();

        // Called once per sampled frame by PcHid.
        public static void Apply(ref NpadButton buttons, ref int lx, ref int ly, ref int rx, ref int ry)
        {
            // Game-frame clock: unscaledTime follows Time.captureFramerate when the play driver sets it, so steps land on the
            // same frames every run; without it, it tracks real time like realtimeSinceStartup did.
            float now = Time.unscaledTime;
            PcTest.RecordFrame();
            for (int i = scheduledShots.Count - 1; i >= 0; i--)
                if (now >= scheduledShots[i].at)
                {
                    ScreenCapture.CaptureScreenshot(ShotPath(scheduledShots[i].name));
                    scheduledShots.RemoveAt(i);
                }
            while (index < steps.Count)
            {
                var s = steps[index];
                if (stepStart < 0f)
                {
                    stepStart = now;
                    if (s.op == "log")
                        UnityEngine.Debug.Log("[PcInput] " + s.text);
                    else if (s.op == "shot")
                        ScreenCapture.CaptureScreenshot(ShotPath(s.text));
                    else if (s.op == "mouse")
                        PcMouseUi.ScriptMove(s.x, s.y);
                    else if (s.op == "click")
                    {
                        if (!float.IsNaN(s.x))
                            PcMouseUi.ScriptMove(s.x, s.y);
                        PcMouseUi.ScriptButton(s.right, true);
                    }
                    else if (s.op == "mousebutton")
                        PcMouseUi.ScriptButton(s.right, s.count == 1);
                    else if (s.op == "wheel")
                        PcMouseUi.ScriptWheel(s.count);
                    else if (s.op == "touch")
                        PcTouchControls.ScriptTouch(s.count, s.text, s.x, s.y);
                    else if (s.op == "tap")
                        PcTouchControls.ScriptTouch(9, "down", s.x, s.y);
                    else if (s.op == "swipe")
                    {
                        s.count = 0;                                     // (0 moving, 1 end point sent, 2 lifted)
                        PcTouchControls.ScriptTouch(8, "down", s.x, s.y);
                    }
                    else if (s.op == "shotin")
                        for (int i = 0; i < s.count; i++)
                            scheduledShots.Add((now + s.seconds + i * s.gap, s.count > 1 ? s.text + "_" + i.ToString("00") : s.text));
                    else if (s.op == "gpucapture")
                        PcRenderDoc.Capture(System.IO.Path.Combine(shotFolder, s.text));
                    else if (s.op == "probe")
                        Probe(s.text);
                    else if (s.op == "swkbd" || s.op == "swkbdcancel")
                        PcSwkbd.Enqueue(s.text);
                    else if (s.op == "swkbdshow")
                        PcSwkbd.ShowNext = true;
                    else if (s.op == "clipboard")
                        GUIUtility.systemCopyBuffer = s.text;
                    else if (s.op == "repeat")
                        s.untilArmed = s.untilScene != null && !SceneLoaded(s.untilScene);
                }
                float t = now - stepStart;
                bool done;
                switch (s.op)
                {
                    case "wait":
                        done = t >= s.seconds;
                        break;
                    case "press":
                        if (t < s.seconds)
                            buttons |= s.buttons;
                        done = t >= s.seconds + 0.15f;
                        break;
                    case "hold":
                        if (t < s.seconds)
                            buttons |= s.buttons;
                        done = t >= s.seconds;
                        break;
                    case "stick":
                        if (t < s.seconds)
                        {
                            int x = (int)(Mathf.Clamp(s.x, -1f, 1f) * 32767f), y = (int)(Mathf.Clamp(s.y, -1f, 1f) * 32767f);
                            if (s.right) { rx += x; ry += y; } else { lx += x; ly += y; }
                        }
                        done = t >= s.seconds;
                        break;
                    case "waitscene":
                        done = SceneLoaded(s.text);
                        if (!done && t >= s.seconds)
                        {
                            UnityEngine.Debug.LogWarning("[PcInput] waitscene '" + s.text + "' timed out after " + s.seconds + " s");
                            done = true;
                        }
                        break;
                    case "gpucapture":
                        done = t >= 0.1f;
                        break;
                    case "shotin":
                    case "mouse":
                    case "mousebutton":
                    case "wheel":
                        done = true;
                        break;
                    case "click":
                        if (t >= 0.1f)
                            PcMouseUi.ScriptButton(s.right, false);
                        done = t >= 0.25f;
                        break;
                    case "touch":
                        done = true;
                        break;
                    case "tap":
                        if (t >= 0.1f)
                            PcTouchControls.ScriptTouch(9, "up", 0f, 0f);
                        done = t >= 0.25f;
                        break;
                    case "swipe":
                    {
                        float along = s.seconds > 0f ? Mathf.Clamp01(t / s.seconds) : 1f;
                        // the end point is sent on the first sample at or past the duration (count 1), the finger lifted on a later one
                        if (s.count == 0)
                        {
                            PcTouchControls.ScriptTouch(8, "move", Mathf.Lerp(s.x, s.x2, along), Mathf.Lerp(s.y, s.y2, along));
                            if (t >= s.seconds) s.count = 1;
                        }
                        else if (s.count == 1)
                        {
                            PcTouchControls.ScriptTouch(8, "up", 0f, 0f);
                            s.count = 2;
                        }
                        done = s.count == 2 && t >= s.seconds + 0.1f;
                        break;
                    }
                    case "shot":
                        // hold 0.1 s - an editor ScreenCapture in the same frame as the next step's input (e.g. X opening the menu)
                        // left the menu's message window drawn under the blur for the rest of the run
                        done = t >= 0.1f;
                        break;
                    case "repeat":
                        float period = 0.1f + s.gap;
                        int k = (int)(t / period);
                        if (s.untilArmed && SceneLoaded(s.untilScene))
                        {
                            UnityEngine.Debug.Log("[PcInput] repeat: '" + s.untilScene + "' loaded with " + Math.Min(k + 1, s.count) + " of "
                                + s.count + " presses begun (" + t.ToString("0.00", CultureInfo.InvariantCulture) + " s): no more presses");
                            done = true;
                            break;
                        }
                        if (k < s.count && t - k * period < 0.1f)
                            buttons |= s.buttons;
                        done = t >= s.count * period;
                        break;
                    default:
                        done = s.run == null || PcTest.Step(s.run, t, ref buttons, ref lx, ref ly);
                        break;
                }
                if (!done)
                    return;
                index++;
                stepStart = -1f;
                if (index == steps.Count)
                    UnityEngine.Debug.Log("[PcInput] script finished");
            }
        }

        // The editor tooling's UI dump, found by reflection (Assembly-CSharp-Editor); absent in a player build.
        static void Probe(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType("BdspUiProbe");
                if (t == null)
                    continue;
                t.GetMethod("Dump").Invoke(null, new object[] { name, shotFolder });
                return;
            }
            UnityEngine.Debug.LogWarning("[PcInput] probe: BdspUiProbe not found");
        }

        static bool SceneLoaded(string text)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var sc = SceneManager.GetSceneAt(i);
                if (sc.isLoaded && sc.path.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }
    }
}
#endif
