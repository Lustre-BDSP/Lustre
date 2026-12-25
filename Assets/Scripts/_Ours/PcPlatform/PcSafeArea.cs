#if !SWITCH
// PC platform layer: the part of the screen the UI uses - clear of notches, camera holes and rounded corners - and at most 16:9 wide.
// It holds for the game's own UI as well as for the overlays.
//
// The game's UI is laid out for the Switch's 1280x720 screen. UiRect = the OS safe area (Screen.safeArea) less settings.ini
// `safe_area = left,top,right,bottom` (pixels: a TV's overscan, or a notch simulated on a desktop), narrowed to 16:9 around its centre
// when it is wider: on a 20:9 phone or a 21:9 monitor the shipped layout sits whole in the middle instead of being cropped at the top
// and bottom (a width-matched 1280x720 canvas is only 576 units tall there). Taller screens keep the width-matched layout.
// Scale = UiRect.width / 1280 = screen pixels per UI unit, for every screen-space canvas and the UI's render textures; PcUiRoot maps the
// direct children of every root canvas into UiRect (full-screen fills - the fader, plain backdrops - keep the whole screen).
// On a 16:9 screen without insets UiRect is the screen and Scale = Screen.width / 1280, as before.
//
// UI area "Full width" (Options > Display, settings.ini ui_area=full; default 16:9 = the above): on a screen wider than 16:9 UiRect is
// the whole safe area and the 1280x720 layout is matched by HEIGHT (Scale = UiRect.height / 720): the canvases become wider than 1280
// units, whatever the game anchored to a side (the battle's boxes, the Pokétch, menu corners) moves out to that side of the screen,
// centred parts stay in the middle. SwitchRect = the Switch's own 1280x720 screen in the middle of UiRect (the same as UiRect at 16:9).
using UnityEngine;

namespace PcPlatform
{
    public static class PcSafeArea
    {
        static Rect rect, safe;
        static int frame = -1;
        static Vector4 insets;            // left, top, right, bottom in pixels (settings.ini safe_area)
        static bool insetsRead;
        public static int Version;        // + 1 whenever UiRect changes (PcUiRoot re-maps on it)
        static int fullWidth = -1;        // -1 = settings.ini not read yet

        /// <summary>UI area "Full width" (Options > Display): the UI uses the whole width of a screen wider than 16:9.</summary>
        public static bool FullWidth
        {
            get
            {
                if (fullWidth < 0)
                {
                    string v = PcSettingsIni.Get("ui_area");
                    v = v != null ? v.Trim() : "";
                    fullWidth = v.Equals("full", System.StringComparison.OrdinalIgnoreCase) || v == "1" ? 1 : 0;
                    if (fullWidth == 1)
                        UnityEngine.Debug.Log("[PcSafeArea] UI area: full width (settings.ini ui_area=full)");
                }
                return fullWidth == 1;
            }
        }

        /// <summary>Switches the UI area now (the canvases re-map on the next frame); not saved.</summary>
        public static void SetFullWidth(bool on)
        {
            if (FullWidth == on)
                return;
            fullWidth = on ? 1 : 0;
            frame = -1;
            UnityEngine.Debug.Log("[PcSafeArea] UI area: " + (on ? "full width" : "16:9"));
        }

        /// <summary>The UI's area in screen pixels (origin bottom left, as Screen.safeArea and RectTransform anchors).</summary>
        public static Rect UiRect
        {
            get
            {
                Refresh();
                return rect;
            }
        }

        /// <summary>The OS safe area less the safe_area insets, NOT narrowed to 16:9 (the touch controls use all of it).</summary>
        public static Rect SafeRect { get { Refresh(); return safe; } }

        static void Refresh()
        {
            if (Time.frameCount == frame)
                return;
            frame = Time.frameCount;
            var sr = ComputeSafe();
            var r = sr;
            if (!FullWidth && r.width > r.height * (16f / 9f) + 0.5f)
            {
                float uw = Mathf.Round(r.height * (16f / 9f));
                r = new Rect(Mathf.Round(r.center.x - uw * 0.5f), r.yMin, uw, r.height);
            }
            if (r != rect || sr != safe) { rect = r; safe = sr; Version++; }
        }

        /// <summary>Screen pixels per UI unit: the 1280x720 layout fitted into UiRect (= UiRect.width / 1280 unless the area is wider
        /// than 16:9, which only the full-width UI area allows).</summary>
        public static float Scale
        {
            get { var r = UiRect; return Mathf.Max(Mathf.Min(r.width / 1280f, r.height / 720f), 1f / 1280f); }
        }

        /// <summary>The Switch's 1280x720 screen in screen pixels: 1280x720 UI units in the middle of UiRect (UiRect itself on a 16:9
        /// area; narrower than UiRect in the full-width UI area, shorter on a taller screen).</summary>
        public static Rect SwitchRect
        {
            get
            {
                var r = UiRect;
                float k = Scale;
                return new Rect(r.center.x - 640f * k, r.center.y - 360f * k, 1280f * k, 720f * k);
            }
        }

        /// <summary>UiRect as fractions of the screen (anchor space).</summary>
        public static Vector2 Min01 => new Vector2(UiRect.xMin / Mathf.Max(Screen.width, 1), UiRect.yMin / Mathf.Max(Screen.height, 1));
        public static Vector2 Max01 => new Vector2(UiRect.xMax / Mathf.Max(Screen.width, 1), UiRect.yMax / Mathf.Max(Screen.height, 1));

        public static bool WholeScreen
        {
            get { var r = UiRect; return r.xMin <= 0f && r.yMin <= 0f && r.xMax >= Screen.width && r.yMax >= Screen.height; }
        }

        /// <summary>UI units between the Switch's screen (SwitchRect: the UI's area at 16:9) and the screen's left / right edge (what a
        /// full-screen element of 1280 units adds to reach them).</summary>
        public static float ExtraLeft => Mathf.Max(0f, SwitchRect.xMin) / Scale;
        public static float ExtraRight => Mathf.Max(0f, Screen.width - SwitchRect.xMax) / Scale;

        /// <summary>A point of the 1280x720 UI (origin bottom left) -> screen pixels (across: the Switch's screen in the middle of the UI's
        /// area; up: from the UI's area's bottom, as the width-matched layout of a taller screen has it).</summary>
        public static Vector2 UiPoint(Vector2 v) => new Vector2(SwitchRect.xMin, UiRect.yMin) + v * Scale;

        static Rect ComputeSafe()
        {
            float w = Mathf.Max(Screen.width, 1), h = Mathf.Max(Screen.height, 1);
            Rect s = Screen.safeArea;
            if (s.width < 1f || s.height < 1f) s = new Rect(0f, 0f, w, h);
            var ins = Insets();
            s = Rect.MinMaxRect(Mathf.Max(0f, s.xMin + ins.x), Mathf.Max(0f, s.yMin + ins.w), Mathf.Min(w, s.xMax - ins.z), Mathf.Min(h, s.yMax - ins.y));
            if (s.width < w * 0.25f || s.height < h * 0.25f) s = new Rect(0f, 0f, w, h);      // (nonsense insets: ignored)
            return new Rect(Mathf.Round(s.x), Mathf.Round(s.y), Mathf.Round(s.width), Mathf.Round(s.height));
        }

        static Vector4 Insets()
        {
            if (insetsRead) return insets;
            insetsRead = true;
            string v = PcSettingsIni.Get("safe_area");
            if (string.IsNullOrEmpty(v)) return insets;
            var p = v.Split(',');
            float[] f = new float[4];
            for (int i = 0; i < 4 && i < p.Length; i++)
                float.TryParse(p[i].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f[i]);
            insets = new Vector4(Mathf.Max(0f, f[0]), Mathf.Max(0f, f[1]), Mathf.Max(0f, f[2]), Mathf.Max(0f, f[3]));
            UnityEngine.Debug.Log("[PcSafeArea] settings.ini safe_area insets (left, top, right, bottom): " + insets);
            return insets;
        }
    }
}
#endif
