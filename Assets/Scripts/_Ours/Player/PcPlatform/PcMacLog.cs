#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
// PC platform layer: the Mac player's log and the reason of a failure on screen.
//
// logs/Lustre.log in the Lustre folder (~/Library/Logs where that cannot be written) gets every line of Unity's log. Sound: the player's
// AkSoundEngine library (native/ios_sound_on_mac) opens the real one and stays silent when it cannot; it tells its state here, and what
// switches it off and on again. Command+P (or F9) saves the picture with camera, scene and materials to screenshots/.
using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PcPlatform
{
    sealed class PcMacLog : MonoBehaviour
    {
        static StreamWriter file;
        static readonly object gate = new object();
        static string path, sound = "", problem;
        static int problems, times;
        static float problemAt = -1000;
        static volatile bool fresh;
        const float SoundSettled = 25, Shown = 20;

        [DllImport("AkSoundEngine")] static extern IntPtr lustre_sound_state();
        [DllImport("AkSoundEngine")] static extern void lustre_sound_settled();
        [DllImport("AkSoundEngine")] static extern IntPtr lustre_sound_log(int from);
        [DllImport("AkSoundEngine")] static extern IntPtr lustre_sound_output();

        // a run that does its work before the first scene and ends the process there: the log, but neither the sound (its library notes that a
        // start began until the sound has settled, so the next start would stay silent) nor the change into the copy with the game's code
        static bool Headless => PcArgs.Has("--prepare") || PcArgs.Has("--generate-only") || PcArgs.Has("--build-editlayer") || PcArgs.Has("--source-workspace");

        static bool begun;

        /// <summary>The log's file, open from here on. Such a run calls it first: it starts at the same moment as Open, in no set order.</summary>
        internal static void Begin()
        {
            if (begun) return;
            begun = true;
            foreach (var dir in new[] { PcPaths.Logs, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Logs") })
            {
                path = Path.Combine(dir, "Lustre.log");
                try { Directory.CreateDirectory(dir); file = new StreamWriter(path, false) { AutoFlush = true }; break; }
                catch (Exception) { }
            }
            Application.logMessageReceivedThreaded += Line;
            Debug.Log("[PcMacLog] arguments: " + string.Join(" ", Environment.GetCommandLineArgs()) + " | this log: " + path);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Open()
        {
            if (PcArgs.Has("--help")) return;                                 // (it writes nothing)
            Begin();
            if (Headless) return;
            try { sound = Marshal.PtrToStringUTF8(lustre_sound_state()) ?? ""; }
            catch (Exception e) { sound = "no sound library: " + e.GetType().Name + ": " + e.Message; }
            Debug.Log("[PcMacLog] " + SystemInfo.operatingSystem + " | " + SystemInfo.deviceModel + " | " + SystemInfo.processorType + " | " + SystemInfo.systemMemorySize +
                      " MB | " + SystemInfo.graphicsDeviceName + " | " + SystemInfo.graphicsDeviceVersion + " | " + RuntimeInformation.FrameworkDescription);
            Debug.Log("[PcMacLog] sound: " + sound);
            PcMacApp.GoOn();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Watch()
        {
            var o = new GameObject("Lustre Mac log") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(o);
            o.AddComponent<PcMacLog>();
        }

        static void Line(string text, string stack, LogType type)
        {
            bool bad = type == LogType.Exception || type == LogType.Error || type == LogType.Assert;
            lock (gate)
            {
                try { file?.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff ") + (bad ? "ERROR " : "") + text + (bad && !string.IsNullOrEmpty(stack) ? "\n" + stack.TrimEnd() : "")); }
                catch (Exception) { }
                if (!bad) return;
                // Unity's own TextMeshPro asks the game's text shader for a setting only Unity's newer one has, whenever a text needs a letter from
                // a second font (TMP_SubMeshUI). It goes on with 0, which is right; every system logs it.
                if (text.Contains("'TextMeshPro/Distance Field' doesn't have a float or range property '_CullMode'")) return;
                string shown = text.Length > 300 ? text.Substring(0, 300) + "..." : text;
                if (shown == problem) times++;
                else { times = 1; problems++; problem = shown; }
                fresh = true;
            }
        }

        bool settled;
        int soundRead, nextOutput = 10;

        // what each step of the sound answered, and now and then what reaches the output
        void SoundSteps()
        {
            try
            {
                string more = Marshal.PtrToStringUTF8(lustre_sound_log(soundRead));
                if (!string.IsNullOrEmpty(more))
                {
                    soundRead += System.Text.Encoding.UTF8.GetByteCount(more);
                    foreach (var l in more.TrimEnd().Split('\n')) Debug.Log("[sound] " + l);
                }
                if (Time.realtimeSinceStartup < nextOutput) return;
                nextOutput = nextOutput < 60 ? nextOutput * 2 : nextOutput + 120;
                Debug.Log("[sound] " + Marshal.PtrToStringUTF8(lustre_sound_output()));
            }
            catch (EntryPointNotFoundException) { nextOutput = int.MaxValue; }
        }

        // ---- pictures for a report: Command+P (or F9) saves the picture beside the log, and what is needed to see the same place elsewhere
        void Picture()
        {
            string dir = PcPaths.Screenshots, name = DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss");
            Directory.CreateDirectory(dir);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            var text = new System.Text.StringBuilder(name + "\n");
            foreach (var c in Camera.allCameras)
                text.AppendLine("camera " + c.name + " at " + c.transform.position.ToString("F3") + " turned " + c.transform.eulerAngles.ToString("F3") + " angle " + c.fieldOfView.ToString("F2") +
                                " near " + c.nearClipPlane + " far " + c.farClipPlane + " depth " + c.depth + " picture " + c.pixelWidth + "x" + c.pixelHeight);
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++) text.AppendLine("scene " + UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).name);
            var seen = new System.Collections.Generic.SortedSet<string>(StringComparer.Ordinal);
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
                if (r.isVisible)
                    foreach (var m in r.sharedMaterials)
                        if (m != null) seen.Add((m.shader != null ? m.shader.name : "no shader") + " | " + m.name + " | " + r.name + " at " + r.bounds.center.ToString("F1") + " | " + string.Join(" ", m.shaderKeywords));
            foreach (var l in seen) text.AppendLine(l);
            File.WriteAllText(Path.Combine(dir, name + ".txt"), text.ToString());
            Debug.Log("[picture] " + Path.Combine(dir, name + ".png"));
        }

        // ---- one of the game's shaders that divides by a whole number from its settings, drawn once into a small picture: does the number arrive?
        float nextCheck = 5;
        void WholeNumbers()
        {
            if (Time.realtimeSinceStartup < nextCheck) return;
            nextCheck = Time.realtimeSinceStartup + 5;
            Shader shader = null;
            foreach (var x in Resources.FindObjectsOfTypeAll<Shader>()) if (x.name == "Delphis/Map/LineUVScroll") shader = x;
            if (shader == null) return;                                       // (the game's shaders are not loaded yet)
            nextCheck = float.PositiveInfinity;
            var target = RenderTexture.GetTemporary(8, 8, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var picture = new Texture2D(8, 8, TextureFormat.RGBAFloat, false, true);
            var material = new Material(shader);
            var before = RenderTexture.active;
            try
            {
                Graphics.Blit(Texture2D.whiteTexture, target, material);
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, 8, 8), 0, 0);
                int bad = 0;
                foreach (var c in picture.GetPixels()) if (!float.IsFinite(c.r + c.g + c.b + c.a)) bad++;
                var middle = picture.GetPixel(4, 4);
                if (bad > 0) Debug.LogError("[shader check] whole numbers in shader settings do NOT arrive: " + bad + " of 64 pixels are no number");
                else Debug.Log("[shader check] whole numbers in shader settings arrive (" + middle.ToString("F3") + ")");
                // the television switched off, as the game does it: a division by 0, which has to come out black
                material.SetFloat("_BlinkCycle", 0);
                Graphics.Blit(Texture2D.whiteTexture, target, material);
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, 8, 8), 0, 0);
                Debug.Log("[shader check] a colour that is no number comes out as " + picture.GetPixel(4, 4).ToString("F3"));
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(target);
                Destroy(picture);
                Destroy(material);
            }
        }

        void Update()
        {
            try
            {
                WholeNumbers();
                if (Input.GetKeyDown(KeyCode.F9) || Input.GetKeyDown(KeyCode.P) && (Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand))) Picture();
            }
            catch (Exception e) { Debug.LogWarning("[PcMacLog] " + e.GetType().Name + ": " + e.Message); }
            if (nextOutput != int.MaxValue) SoundSteps();
            if (fresh) { fresh = false; problemAt = Time.realtimeSinceStartup; }
            if (settled || Time.realtimeSinceStartup < SoundSettled) return;
            settled = true;
            try { lustre_sound_settled(); }
            catch (Exception) { }
        }

        /// <summary>This start's sound did not fail: before the player starts itself again, whose sound would else count as failed.</summary>
        internal static void EndLog()
        {
            try { lustre_sound_settled(); }
            catch (Exception) { }
        }

        void OnApplicationQuit()
        {
            try { lustre_sound_settled(); }
            catch (Exception) { }
        }

        GUIStyle style;
        void OnGUI()
        {
            float now = Time.realtimeSinceStartup;
            bool soundOff = now < Shown && sound.StartsWith("silent", StringComparison.Ordinal), error = now - problemAt < Shown;
            if (!soundOff && !error) return;
            if (style == null) style = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
            style.fontSize = Math.Max(12, Screen.height / 55);
            string text = (error ? "Problem " + problems + (times > 1 ? " (" + times + " times)" : "") + ": " + problem + "\n(all of it in " + path + ")" : "") + (error && soundOff ? "\n" : "") + (soundOff ? "Sound is " + sound : "");
            float w = Screen.width * .96f, h = style.CalcHeight(new GUIContent(text), w - 16) + 8;
            var box = new Rect(Screen.width * .02f, Screen.height - h - 8, w, h);
            GUI.color = new Color(0, 0, 0, .75f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(box.x + 8, box.y + 4, box.width - 16, box.height - 8), text, style);
        }
    }
}
#endif
