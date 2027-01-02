#if !SWITCH
// PC platform layer: fast-forward.
// Backported from uDPRE (PcGameSpeed / PcGameSpeedBadge of its 0.5.15 player), reproduced as read from that build. Its LAN-session check is
// left out (this tree has no LAN play yet).
//
// The FastForward binding (PcBindings: Tab / left-stick click by default) toggles it (settings.ini ff_key=toggle, the default)
// or runs it while held (ff_key=hold); by touch the drop-down's row toggles it either way (PcTouchControls). While it runs, Time.timeScale = 1 / (average frame time x 30), clamped to 1 .. ff_speed
// (2 | 3 | 4 | 6 | 8, default 4): every frame advances the game by at most one 30 fps step, so the speed-up grows with the
// frame rate. Until 1.1.1 that was 2x on a 60 Hz screen whatever the setting; now the game takes as many steps as the speed needs and shows
// every second, third ... of them where the screen or the cap is slower (PcFrameRate.Fast). Only a slow processor stays below it. A ">> 4x" badge shows in the top-right corner.
// Contests, Poffin cooking, movies and the in-game keyboard keep normal speed (RequireNormalSpeed), and so does a capture frame
// rate (recordings).
using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    public class PcGameSpeed : MonoBehaviour
    {
        static readonly int[] Speeds = { 2, 3, 4, 6, 8 };
        static readonly int[] PhoneSpeeds = { 1, 2, 3, 4 };
        public const int DefaultSpeed = 4;
        public static bool Enabled => Speed > 1;
        public const bool DefaultToggle = true;
        const string IniComment = "# fast-forward: ff_speed = 2 | 3 | 4 | 6 | 8 (Android: 1 = off, 2 | 3 | 4); ff_key = toggle | hold (Options > Fast-Forward Speed / Key)";

        public static int Speed { get; private set; }
        public static bool ToggleMode { get; private set; }
        public static bool On { get; private set; }       // wanted (key toggled on / held)
        public static bool Active { get; private set; }   // running now
        public static float Scale { get; private set; }

        static int normalFrame = -10;
        static bool lastHeld;
        static bool touched;        // the touch controls' row, while the key is one to hold
        static bool scripted;       // a test script's `ff` request: on until `ff 1`, whatever the key mode
        static float avgDt;
        static float written = 1f;

        public static int[] SpeedOptions(int cap)
        {
            if (PcTarget.Android)
                return (int[])PhoneSpeeds.Clone();
            if (!PcTarget.Phone)
                return (int[])Speeds.Clone();
            return Array.FindAll(Speeds, speed => speed * PcFrameClock.LogicRate <= DisplayBudget(cap));
        }

        static int DisplayBudget(int cap)
        {
            int refresh = PcFrameRate.Refresh();
            return (cap > 0 ? Mathf.Min(cap, refresh) : refresh) + 1;   // (59.94 Hz counts as 60)
        }

        /// <summary>Whether the current cap and display can yield a useful mobile speed-up for the touch toggle.</summary>
        public static bool HasRoom => !PcTarget.Phone || (PcTarget.Android
            ? PcFrameRate.MobileLimit(PcFrameRate.Cap, PcFrameRate.Refresh()) >= 60f
            : DisplayBudget(PcFrameRate.Cap) >= 60);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            Speed = ReadSpeed();
            ToggleMode = ReadToggle();
            Scale = 1f;
            var go = new GameObject("PcGameSpeed");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            go.AddComponent<PcGameSpeed>();
            PcConfig.Log("fast-forward: " + Speed + "x, key " + (ToggleMode ? "toggles" : "held")
                + " (settings.ini ff_speed / ff_key; Options > Fast-Forward Speed / Key)");
        }

        static int ReadSpeed()
        {
            string v = PcSettingsIni.Get("ff_speed");
            if (v == null)
                return DefaultSpeed;
            v = v.Trim().TrimEnd('x', 'X');
            return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) && Allowed(s) ? s : DefaultSpeed;
        }

        static bool Allowed(int speed) => Array.IndexOf(PcTarget.Android ? PhoneSpeeds : Speeds, speed) >= 0;

        static bool ReadToggle()
        {
            string v = PcSettingsIni.Get("ff_key");
            return v == null || v.Trim().ToLowerInvariant() != "hold";
        }

        // Test scripts (PcTest `ff`): fast-forward at that speed (one of the accelerated speeds), or off for 1 or less.
        public static void ScriptSet(int speed)
        {
            if (speed <= 1)
            {
                On = scripted = false;
                return;
            }
            Speed = Array.IndexOf(Speeds, speed) >= 0 ? speed : Speeds[Speeds.Length - 1];
            On = scripted = true;
            PcConfig.Log("fast-forward (test script): " + Speed + "x");
        }

        /// <summary>On or off, from the touch controls.</summary>
        public static void Toggle()
        {
            if (!Enabled)
                return;
            if (ToggleMode)
                On = !On;
            else
                On = touched = !touched;
        }

        // Keeps the game at normal speed this frame and the next (a scene that must not run fast calls it every frame).
        public static void RequireNormalSpeed()
        {
            normalFrame = Time.frameCount;
        }

        public static void SetSpeed(int speed, bool save)
        {
            Speed = Allowed(speed) ? speed : DefaultSpeed;
            if (!Enabled)
                On = scripted = touched = false;
            PcConfig.Log("fast-forward speed: " + Speed + "x" + (save ? " (saved to settings.ini)" : ""));
            if (save)
                PcSettingsIni.Set(IniComment, "ff_speed=" + Speed);
        }

        public static void SetToggleMode(bool toggle, bool save)
        {
            ToggleMode = toggle;
            touched = false;
            PcConfig.Log("fast-forward key: " + (toggle ? "toggles" : "held") + (save ? " (saved to settings.ini)" : ""));
            if (save)
                PcSettingsIni.Set(IniComment, "ff_key=" + (toggle ? "toggle" : "hold"));
        }

        void Update()
        {
            bool held = Enabled && PcHid.FastForward;
            if (!ToggleMode)
                On = held || scripted || touched;
            else if (held && !lastHeld)
                On = !On;
            lastHeld = held;
            int capture = Time.captureFramerate;
            bool auto = Enabled && AutoWanted();
            if (auto != autoOn)
            {
                autoOn = auto;
                PcConfig.Log("fast-forward by itself (Options > Controls > Automatic fast-forward): " + (auto ? "on" : "off"));
            }
            bool active = (On || auto) && capture <= 0 && normalFrame < Time.frameCount - 1;
            if (active != Active)
                PcConfig.Log("fast-forward " + (active ? "on (" + Speed + "x)" : ((On || auto) && capture <= 0 ? "held at 1x" : "off")));
            Active = active;

            float dt = Time.unscaledDeltaTime;
            if (dt > 0f)
                avgDt = avgDt > 0f ? avgDt + (dt - avgDt) * 0.2f : dt;
            float scale = 1f;
            if (Active)
                scale = Mathf.Clamp(avgDt > 0f ? 1f / (avgDt * 30f) : Speed, 1f, Speed);
            if (PcPhotoMode.Active)
                written = float.NaN;    // photo mode owns the pause (timeScale 0); its exit restores a scale, rewritten next frame
            else if (scale != written)
            {
                Time.timeScale = scale;
                written = scale;
            }
            Scale = scale;
            Pace(now: Time.unscaledTime);
            PcGameSpeedBadge.Show((On || auto) && capture <= 0, Active ? scale : 1f);
        }

        // The frames it needs (a little over, so that the speed is reached and not nearly reached), and with automatic fast-forward some seconds
        // longer than it runs: a change of V-Sync can cost a moment, and that one goes on and off with every message.
        const float KeepPace = 3f;
        static float paceUntil, reportAt;
        static void Pace(float now)
        {
            if (Active) paceUntil = now + KeepPace;
            PcFrameRate.Fast = Active || now < paceUntil && PcQolOptions.AutoFastForward > 0 ? Speed * (PcFrameClock.LogicRate + 1) : 0;
            if (!Active) reportAt = now + 4f;
            else if (now >= reportAt && reportAt > 0f)
            {
                reportAt = 0f;
                PcConfig.Log("fast-forward reaches " + Scale.ToString("0.0", CultureInfo.InvariantCulture) + "x of " + Speed + "x");
            }
        }

        // Automatic fast-forward (PcQolOptions): on by itself in battles (1), and while a message shows (2) - never in
        // a link battle or a networked session's message (the other side runs at its own speed); contests, Poffin cooking and
        // movies still hold it at 1x (RequireNormalSpeed).
        static bool autoOn;
        static bool AutoWanted()
        {
            int mode = PcQolOptions.AutoFastForward;
            if (mode <= 0)
                return false;
            try
            {
                if (global::Dpr.NetworkUtils.NetworkManager.IsConnect)
                    return false;
                if (PlayerWork.isBattling)
                    return true;
                if (mode >= 2)
                {
                    // a script's message (the field's talks and scenes) - not a menu's description box, which is the same window.
                    // (isInstantiated first: Instance looks the manager up and, found nowhere, would not look again in this scene)
                    var ev = global::Dpr.EvScript.EvDataManager.Instanse;
                    return global::Dpr.MsgWindow.MsgWindowManager.isInstantiated && global::Dpr.MsgWindow.MsgWindowManager.IsOpen
                        && ev != null && ev.IsRunningEvent();
                }
            }
            catch (Exception)
            {
            }
            return false;
        }
    }

    // ">> 4x" in the top-right corner while fast-forward is on (uDPRE PcGameSpeedBadge).
    public static class PcGameSpeedBadge
    {
        static GameObject root;
        static Text label;
        static int shownTenths = -1;

        static void Build()
        {
            root = new GameObject("PcGameSpeedBadge");
            root.hideFlags = HideFlags.HideInHierarchy;
            UnityEngine.Object.DontDestroyOnLoad(root);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32767;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            var go = new GameObject("Text");
            go.transform.SetParent(root.transform, false);
            label = go.AddComponent<Text>();
            // (Unity 2022.2+: the built-in font is LegacyRuntime.ttf; Arial.ttf throws there - as PcTouchControls)
            Font font;
            try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch (ArgumentException) { font = null; }
            if (font == null)
                try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch (ArgumentException) { font = null; }
            label.font = font;
            label.fontSize = 40;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.UpperRight;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.color = new Color(1f, 1f, 1f, 0.92f);
            label.raycastTarget = false;
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.7f);
            shadow.effectDistance = new Vector2(2f, -2f);
            var rt = label.rectTransform;
            rt.pivot = rt.anchorMax = rt.anchorMin = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-28f, -20f);
            rt.sizeDelta = new Vector2(400f, 60f);
            root.SetActive(false);
        }

        public static void Show(bool visible, float scale)
        {
            if (root == null)
            {
                if (!visible)
                    return;
                Build();
            }
            if (root.activeSelf != visible)
                root.SetActive(visible);
            if (!visible)
                return;
            int tenths = Mathf.RoundToInt(scale * 10f);
            if (tenths == shownTenths)
                return;
            shownTenths = tenths;
            label.text = ">> " + (tenths % 10 == 0 ? (tenths / 10).ToString(CultureInfo.InvariantCulture)
                : (tenths / 10f).ToString("0.0", CultureInfo.InvariantCulture)) + "x";
        }
    }
}
#endif
