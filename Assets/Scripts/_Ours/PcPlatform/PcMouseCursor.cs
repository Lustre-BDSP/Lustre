#if !SWITCH
// PC platform layer: the mouse cursor. NOT shipped code (the Switch game has no pointer).
//
// A pointer arrow in the game's look (white, dark navy outline, soft shadow), drawn by code at a size that follows the window
// height (32 px at 1080p), shown while the mouse is in use and hidden as soon as a pad or the keyboard is (a click or a move of
// the mouse brings it back). settings.ini mouse_cursor:
//   game      (default) the arrow as the system's hardware cursor (no lag: the desktop / gamescope draws it)
//   software  the arrow drawn by the game on a top-most canvas (for a desktop whose cursor misbehaves; it lags by a frame)
//   system    the system's own cursor, never hidden (the port before this)
// A scripted test run (-pcinput) always draws it in software at its virtual mouse, so screenshots show it. Mobile platforms
// (phones, tablets) have no cursor at all; on PC it also hides while the touch controls are in use (PcTouchControls).
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    public class PcMouseCursor : MonoBehaviour
    {
        enum Mode { Game, Software, System }

        static Mode mode;
        static bool shown = true;
        static PcMouseCursor instance;

        Texture2D tex;
        Vector2 hotspot;
        int texHeight;          // the window height the texture was made for
        bool hardwareSet;
        GameObject swRoot;
        RawImage swImage;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            // phones and tablets: touch only, no cursor at all
            if (Application.isMobilePlatform)
            {
                PcConfig.Log("mouse cursor: none (a mobile platform)");
                return;
            }
            string v = (PcSettingsIni.Get("mouse_cursor") ?? "game").Trim().ToLowerInvariant();
            mode = v == "software" ? Mode.Software : v == "system" ? Mode.System : Mode.Game;
            PcConfig.Log("mouse cursor: " + mode.ToString().ToLowerInvariant() + " (settings.ini mouse_cursor=game / software / system)");
            // (system: the component still exists, idle in ordinary play - a test script, known only later, draws the software one)
            var go = new GameObject("PcMouseCursor");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PcMouseCursor>();
        }

        // (PcMouseUi.Apply, per pad sample, before the mouse adds its buttons) the mouse was used: show; else a pad / the keyboard
        // was: hide - but only once the mouse has been still for a moment. Held keys count as input on every sample and mouse
        // movement does not arrive on every one, so walking with WASD while moving the mouse flipped the cursor on and off many
        // times a second, each flip a call into the desktop's cursor (the game hitched).
        const float HideAfterMouseStill = 0.75f;
        static float lastMouse = -10f;

        internal static void Note(bool mouseActivity, bool otherInput)
        {
            bool was = shown;
            float now = Time.unscaledTime;
            if (mouseActivity)
            {
                shown = true;
                lastMouse = now;
            }
            else if (otherInput && now - lastMouse >= HideAfterMouseStill)
                shown = false;
            if (was != shown && PcInput.Scripted)
                UnityEngine.Debug.Log("[PcPlatform] mouse cursor: " + (shown ? "shown (the mouse moved)" : "hidden (pad / keyboard input)"));
        }

        public static bool Shown => shown;

        bool SoftwareNow => mode == Mode.Software || PcInput.Scripted;

        void LateUpdate()
        {
            if (mode == Mode.System && !PcInput.Scripted)
                return;                                         // (the desktop's own cursor, untouched)
            int h = Mathf.Max(Screen.height, 1);
            if (tex == null || h != texHeight)
                Make(h);
            if (SoftwareNow)
            {
                if (hardwareSet)
                {
                    Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                    hardwareSet = false;
                }
                Cursor.visible = false;
                DrawSoftware();
            }
            else
            {
                if (swRoot != null)
                    swRoot.SetActive(false);
                if (!hardwareSet)
                {
                    Cursor.SetCursor(tex, hotspot, CursorMode.Auto);
                    hardwareSet = true;
                }
                if (Cursor.visible != shown)
                    Cursor.visible = shown;
            }
        }

        void OnApplicationFocus(bool focus)
        {
            // (some desktops reset the cursor image when the window comes back)
            if (focus)
                hardwareSet = false;
        }

        void DrawSoftware()
        {
            if (swRoot == null)
            {
                swRoot = new GameObject("PcMouseCursorCanvas");
                swRoot.hideFlags = HideFlags.HideInHierarchy;
                DontDestroyOnLoad(swRoot);
                var canvas = swRoot.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 32767;
                var go = new GameObject("Arrow");
                go.transform.SetParent(swRoot.transform, false);
                swImage = go.AddComponent<RawImage>();
                swImage.raycastTarget = false;
                var rt = swImage.rectTransform;
                rt.anchorMin = rt.anchorMax = Vector2.zero;
            }
            Vector2 p = PcMouseUi.Position;
            bool inside = p.x >= 0f && p.y >= 0f && p.x < Screen.width && p.y < Screen.height;
            swRoot.SetActive(shown && inside);
            if (!swRoot.activeSelf)
                return;
            var r = swImage.rectTransform;
            if (swImage.texture != tex)
            {
                swImage.texture = tex;
                r.sizeDelta = new Vector2(tex.width, tex.height);
                r.pivot = new Vector2(hotspot.x / tex.width, 1f - hotspot.y / tex.height);
            }
            // (the canvas is in screen pixels: no scaler)
            float k = swRoot.transform.lossyScale.x > 0f ? 1f / swRoot.transform.lossyScale.x : 1f;
            r.anchoredPosition = new Vector2(Mathf.Round(p.x), Mathf.Round(p.y)) * k;
        }

        // ---- the arrow, drawn as a signed distance to a polygon (units: the tip at 0,0, y down, about 12 x 19)
        static readonly Vector2[] Arrow =
        {
            new Vector2(0f, 0f), new Vector2(0f, 16.2f), new Vector2(3.9f, 12.6f), new Vector2(6.6f, 18.7f),
            new Vector2(9.3f, 17.5f), new Vector2(6.6f, 11.6f), new Vector2(11.7f, 11.6f),
        };
        const float Outline = 1.35f;                   // the navy rim, outside the white body (units)
        static readonly Vector2 ShadowOffset = new Vector2(1.1f, 1.6f);
        const float ShadowSoft = 1.6f;
        static readonly Color Fill = new Color(0.98f, 0.98f, 0.99f, 1f);
        static readonly Color Rim = new Color(0.12f, 0.15f, 0.25f, 1f);

        void Make(int screenHeight)
        {
            texHeight = screenHeight;
            int size = Mathf.Clamp(Mathf.RoundToInt(32f * screenHeight / 1080f), 24, 128);
            float units = 22f;                          // the arrow plus rim and shadow fit in 22 x 22 units
            float s = size / units;                     // pixels per unit
            float pad = Outline + 0.3f;                 // the tip's distance from the corner
            if (tex != null)
                Destroy(tex);
            tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // texture row 0 is the bottom; the arrow's y runs down from the top
                    Vector2 u = new Vector2((x + 0.5f) / s - pad, (size - 1 - y + 0.5f) / s - pad);
                    float d = SignedDistance(u);
                    float outer = Cover(d - Outline, s), inner = Cover(d, s);
                    float sd = SignedDistance(u - ShadowOffset) - Outline;
                    float shadow = 0.38f * Mathf.Clamp01(1f - Mathf.Max(sd, 0f) / ShadowSoft);
                    Color c = outer > 0f ? Color.Lerp(Rim, Fill, inner / outer) : Rim;
                    // the arrow over its shadow
                    float a = outer + shadow * (1f - outer);
                    Color rgb = a > 0f ? (c * outer + Color.black * shadow * (1f - outer)) / a : Color.clear;
                    rgb.a = a;
                    px[y * size + x] = rgb;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);                    // (stays readable: Cursor.SetCursor reads it)
            hotspot = new Vector2(Mathf.Round(pad * s), Mathf.Round(pad * s));
            hardwareSet = false;
            if (swImage != null)
                swImage.texture = null;                 // (re-sized at the next draw)
        }

        // coverage of a pixel by the region d < 0 (d in units, s pixels per unit): one pixel of anti-aliasing
        static float Cover(float d, float s) { return Mathf.Clamp01(0.5f - d * s); }

        static float SignedDistance(Vector2 p)
        {
            float best = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = Arrow.Length - 1; i < Arrow.Length; j = i++)
            {
                Vector2 a = Arrow[j], b = Arrow[i];
                Vector2 ab = b - a, ap = p - a;
                float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, (ap - ab * t).sqrMagnitude);
                if ((a.y > p.y) != (b.y > p.y) && p.x < a.x + (p.y - a.y) * (b.x - a.x) / (b.y - a.y))
                    inside = !inside;
            }
            float dist = Mathf.Sqrt(best);
            return inside ? -dist : dist;
        }
    }
}
#endif
