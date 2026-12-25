#if !SWITCH
// PC platform layer: black bands around a window's full-screen backdrop on a screen that is not 16:9.
//
// Many of the game's windows hide the field behind an opaque 1280x720 backdrop - the whole Switch screen (the Union Room menu's
// NetBG/BG, the bag's background). The field keeps rendering behind it, and while some of these windows are open it is drawn
// under their own lighting (the Union Room menu's model-view light: a washed-out white and yellow field). On a 16:9 screen the
// backdrop covers all of it. On a taller screen (4:3, 16:10: PcSafeArea keeps the width-matched layout, the backdrop is a band in
// the middle) or a wider one (21:9: the UI sits in a 16:9 area in the middle) the field showed above / below or beside the
// backdrop - the "yellow / white noise" in the bands (2026-12-03, 1600x1200 Union Room Y menu).
//
// So while an open UIManager window shows such a backdrop, the rest of the screen is black: a canvas of ours just below the window's
// canvas (sortingOrder - 1) - under everything the window draws after its backdrop (its header, its key guide), over the field and
// over the windows below it, all of which the backdrop hides on the Switch. A backdrop here: an Image / RawImage at least 1280x720
// UI units, opaque by colour and CanvasGroup alpha, covering the Switch's screen (1280x720 units in the middle of the UI's area),
// whose texture area is opaque (measured once per texture area on the GPU: a frame or a border with a see-through middle is not a
// backdrop). A full-screen fill (the X menu's stretched blurred capture) needs no bands; a 16:9 screen never gets any.
// The backdrop's own decorations are clipped to it meanwhile (Clip: they reached past the Switch's screen edge into the bands).
// LUSTRE_LETTERBOX_TRACE=1 logs every candidate looked at and why it was or was not taken.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace PcPlatform
{
    public static class PcLetterbox
    {
        static Canvas canvas;
        static readonly RectTransform[] bands = new RectTransform[4];
        static Graphic backdrop;                    // the backdrop the bands are under now
        static int searchedFrame = -100;
        static readonly List<Graphic> scratch = new List<Graphic>();
        static readonly Vector3[] corners = new Vector3[4];
        static readonly bool Trace = PcEnvironment.Get("LETTERBOX_TRACE") == "1";
        static readonly HashSet<Graphic> traced = new HashSet<Graphic>();

        // opacity of a texture area: Opaque / NotOpaque, Measuring while its GPU readback runs
        const int Measuring = 2, Opaque = 1, NotOpaque = 0;
        static readonly Dictionary<(Texture, Rect), int> opacity = new Dictionary<(Texture, Rect), int>();
        static readonly Dictionary<(Texture, Rect), float> failedUntil = new Dictionary<(Texture, Rect), float>();   // (a failed readback: retried after)
        const float RetryAfter = 5f;
        static readonly Dictionary<RawImage, Rect> rawUv = new Dictionary<RawImage, Rect>();    // (each RawImage's uvRect when last seen)
        static readonly HashSet<RawImage> scrolling = new HashSet<RawImage>();                  // (its uvRect changed: measured whole)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            var go = new GameObject("PcLetterbox");
            go.hideFlags = HideFlags.HideInHierarchy;
            Object.DontDestroyOnLoad(go);
            canvas = go.AddComponent<Canvas>();         // no scaler: 1 unit = 1 screen pixel
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.enabled = false;
            for (int i = 0; i < bands.Length; i++)
            {
                var band = new GameObject("Band" + i, typeof(RectTransform));
                band.transform.SetParent(go.transform, false);
                var image = band.AddComponent<Image>();
                image.color = Color.black;
                image.raycastTarget = false;
                var rt = (RectTransform)band.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
                bands[i] = rt;
            }
            Canvas.willRenderCanvases += Place;
        }

        // before the canvases render, every frame: the bands follow the backdrop (open / close animations, a resolution change)
        static void Place()
        {
            if (canvas == null)
                return;
            Rect screen = new Rect(0f, 0f, Screen.width, Screen.height);
            Rect r = default;
            int order = 0, layer = 0;
            bool keep = SwitchScreen(out var sw) && backdrop != null && Qualifies(backdrop, sw, out r, out order, out layer);
            if (!keep || Time.frameCount - searchedFrame >= 4)
            {
                searchedFrame = Time.frameCount;
                var found = Search(sw, ref r, ref order, ref layer);
                if (found != backdrop)
                {
                    UnityEngine.Debug.Log(found != null
                        ? "[PcPlatform] letterbox: black bands around " + PathOf(found) + " (screen " + Screen.width + "x" + Screen.height
                            + ", backdrop " + Rect.MinMaxRect(Mathf.Round(r.xMin), Mathf.Round(r.yMin), Mathf.Round(r.xMax), Mathf.Round(r.yMax))
                            + ", below sorting order " + order + ")"
                        : "[PcPlatform] letterbox: off");
                    backdrop = found;
                    Clip(found);
                }
            }
            if (backdrop == null)
            {
                if (canvas.enabled)
                    canvas.enabled = false;
                return;
            }
            r = Rect.MinMaxRect(Mathf.Max(r.xMin, 0f), Mathf.Max(r.yMin, 0f), Mathf.Min(r.xMax, screen.xMax), Mathf.Min(r.yMax, screen.yMax));
            Set(0, 0f, r.yMax, screen.width, screen.height - r.yMax);           // above
            Set(1, 0f, 0f, screen.width, r.yMin);                               // below
            Set(2, 0f, r.yMin, r.xMin, r.height);                               // left
            Set(3, r.xMax, r.yMin, screen.width - r.xMax, r.height);            // right
            if (canvas.sortingLayerID != layer)
                canvas.sortingLayerID = layer;
            if (canvas.sortingOrder != order - 1)
                canvas.sortingOrder = order - 1;
            if (!canvas.enabled)
                canvas.enabled = true;
        }

        // The backdrop's own decorations (the Union Room menu's rings and Poke Balls, children of NetBG/BG) reach past it; the Switch's
        // screen edge cut them off there, over the bands they hung out into the black. While it is the backdrop a RectMask2D of ours
        // on it clips them to it (not when it already masks its children). The game made them non-maskable (maskable false), so they
        // are made maskable for that time; all of it is undone when the bands go.
        static RectMask2D clip;
        static readonly List<MaskableGraphic> unmaskable = new List<MaskableGraphic>();

        static void Clip(Graphic g)
        {
            if (clip != null && (g == null || clip.gameObject != g.gameObject))
            {
                Object.Destroy(clip);
                clip = null;
            }
            if (clip == null)
            {
                foreach (var m in unmaskable)
                    if (m != null)
                    {
                        m.maskable = false;
                        m.RecalculateClipping();            // (the setter alone keeps a RectMask2D's clip)
                    }
                unmaskable.Clear();
            }
            if (g == null || clip != null || g.GetComponent<RectMask2D>() != null || g.GetComponent<Mask>() != null)
                return;
            clip = g.gameObject.AddComponent<RectMask2D>();
            foreach (var m in g.GetComponentsInChildren<MaskableGraphic>(true))
                if (m != g && !m.maskable)
                {
                    m.maskable = true;
                    m.RecalculateClipping();
                    unmaskable.Add(m);
                }
        }

        static void Set(int i, float x, float y, float w, float h)
        {
            var rt = bands[i];
            var pos = new Vector2(x, y);
            var size = new Vector2(Mathf.Max(w, 0f), Mathf.Max(h, 0f));
            if (rt.anchoredPosition != pos)
                rt.anchoredPosition = pos;
            if (rt.sizeDelta != size)
                rt.sizeDelta = size;
        }

        // the Switch's 1280x720 screen in screen pixels: 1280x720 UI units in the middle of the UI's area (PcSafeArea.SwitchRect); false when
        // it is the whole screen (a 16:9 screen: nothing outside it to hide)
        static bool SwitchScreen(out Rect sw)
        {
            sw = PcSafeArea.SwitchRect;                          // (also in the full-width UI area: the 1280x720 middle of it)
            return sw.xMin > 0.5f || sw.yMin > 0.5f || sw.xMax < Screen.width - 0.5f || sw.yMax < Screen.height - 0.5f;
        }

        // drawn over (or level with) the other in render order: the sorting layer's place first, then the order within it
        static bool Above(int layer, int order, int otherLayer, int otherOrder)
        {
            int v = SortingLayer.GetLayerValueFromID(layer), ov = SortingLayer.GetLayerValueFromID(otherLayer);
            return v != ov ? v > ov : order >= otherOrder;
        }

        // the backdrop of the topmost open UIManager window that has one
        static Graphic Search(Rect sw, ref Rect rect, ref int order, ref int layer)
        {
            if (!SwitchScreen(out sw) || !Dpr.UI.UIManager.isInstantiated)
                return null;
            var main = Dpr.UI.UIManager.GetGameObject().transform.Find("Main");
            if (main == null)
                return null;
            Graphic best = null;
            foreach (Transform holder in main)                   // Main/<Actives, ...>/<window>
                foreach (Transform window in holder)
                {
                    if (!window.gameObject.activeInHierarchy)
                        continue;
                    window.GetComponentsInChildren(false, scratch);
                    foreach (var g in scratch)
                        if (Qualifies(g, sw, out var r, out int o, out int l) && (best == null || Above(l, o, layer, order)))
                        {
                            best = g;
                            rect = r;
                            order = o;
                            layer = l;
                        }
                }
            scratch.Clear();
            if (opacity.Count > 256)
            {
                var dead = new List<(Texture, Rect)>();
                foreach (var pair in opacity)
                    if (pair.Key.Item1 == null)
                        dead.Add(pair.Key);
                foreach (var key in dead)
                    opacity.Remove(key);
                failedUntil.Clear();
            }
            if (rawUv.Count > 256)
            {
                rawUv.Clear();
                scrolling.RemoveWhere(x => x == null);
            }
            if (traced.Count > 1024)
                traced.Clear();
            return best;
        }

        static bool Qualifies(Graphic g, Rect sw, out Rect screenRect, out int order, out int layer)
        {
            screenRect = default;
            order = layer = 0;
            if (g == null || !g.isActiveAndEnabled || !(g is Image || g is RawImage))
                return false;
            var size = g.rectTransform.rect.size;
            if (size.x < 1279f || size.y < 719f)
                return false;                                   // (smaller than the Switch's screen)
            string why = Reject(g, sw, out screenRect);
            if (Trace && traced.Add(g))
                UnityEngine.Debug.Log("[PcPlatform] letterbox candidate " + PathOf(g) + " " + g.GetType().Name + " tex "
                    + (g.mainTexture != null ? g.mainTexture.name + " " + g.mainTexture.width + "x" + g.mainTexture.height + " " + g.mainTexture.graphicsFormat : "-")
                    + " material " + (g.material != null && g.material.shader != null ? g.material.shader.name : "-")
                    + " screen " + screenRect + ": " + (why ?? "backdrop"));
            if (why != null)
                return false;
            var c = g.canvas;
            if (!c.isRootCanvas && !c.overrideSorting)
                c = c.rootCanvas;
            order = c.sortingOrder;
            layer = c.sortingLayerID;
            return true;
        }

        // null = a backdrop; else why not
        static string Reject(Graphic g, Rect sw, out Rect screenRect)
        {
            screenRect = default;
            var c = g.canvas;
            if (c == null || c.rootCanvas.renderMode == RenderMode.WorldSpace)
                return "no screen canvas";
            if (g.color.a * g.canvasRenderer.GetInheritedAlpha() < 0.99f)
                return "see-through (alpha " + g.color.a + " x " + g.canvasRenderer.GetInheritedAlpha() + ")";
            if (g is Image im)
            {
                if (im.type == Image.Type.Filled && im.fillAmount < 0.999f)
                    return "partly filled";
                if ((im.type == Image.Type.Sliced || im.type == Image.Type.Tiled) && !im.fillCenter)
                    return "no centre";
            }
            g.rectTransform.GetWorldCorners(corners);
            var root = c.rootCanvas;
            Camera cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
            foreach (var corner in corners)
            {
                var p = RectTransformUtility.WorldToScreenPoint(cam, corner);
                lo = Vector2.Min(lo, p);
                hi = Vector2.Max(hi, p);
            }
            screenRect = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            if (lo.x > sw.xMin + 1f || lo.y > sw.yMin + 1f || hi.x < sw.xMax - 1f || hi.y < sw.yMax - 1f)
                return "does not cover the Switch's screen " + sw;
            if (lo.x <= 0.5f && lo.y <= 0.5f && hi.x >= Screen.width - 0.5f && hi.y >= Screen.height - 0.5f)
                return "covers the whole screen (no bands needed)";
            switch (Opacity(g))
            {
                case Opaque: return null;
                case Measuring: return "texture opacity being measured";
                default: return "texture not opaque";
            }
        }

        // the opacity of the graphic's texture area (Opaque / NotOpaque / Measuring)
        static int Opacity(Graphic g)
        {
            Texture tex;
            Rect uv = new Rect(0f, 0f, 1f, 1f);
            if (g is RawImage raw)
            {
                tex = raw.texture;
                // the area it shows (a fixed uvRect inside the texture); a uvRect that changes (scrolls) is measured whole instead,
                // so its moving area does not queue a readback every frame
                var u = raw.uvRect;
                if (rawUv.TryGetValue(raw, out var was) && was != u)
                    scrolling.Add(raw);
                rawUv[raw] = u;
                if (!scrolling.Contains(raw) && u.xMin >= 0f && u.yMin >= 0f && u.xMax <= 1f && u.yMax <= 1f && u.width > 0f && u.height > 0f)
                    uv = u;
            }
            else
            {
                var sprite = ((Image)g).overrideSprite;         // (the sprite it draws: overrideSprite when set, else sprite)
                if (sprite == null)
                    return Opaque;                              // a plain colour
                tex = sprite.texture;
                if (tex == null || tex.width <= 0 || tex.height <= 0)
                    return NotOpaque;
                Rect tr;
                try { tr = sprite.textureRect; }
                catch (System.Exception) { return NotOpaque; }  // (a tightly packed sprite: no rectangle to measure)
                uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);
            }
            if (tex == null)
                return Opaque;                                  // (RawImage without a texture: white)
            if (!(tex is Texture2D))
                return NotOpaque;                               // a camera's picture: its alpha is whatever the camera left there
            var key = (tex, uv);
            if (opacity.TryGetValue(key, out int state))
                return state;
            if (failedUntil.TryGetValue(key, out float until))
            {
                if (Time.unscaledTime < until)
                    return NotOpaque;
                failedUntil.Remove(key);
            }
            Measure(tex, uv, key);
            return opacity[key];
        }

        // the texture area drawn into a small render texture and read back: opaque when nearly all of it (rounded corners aside)
        // has alpha 1
        static void Measure(Texture tex, Rect uv, (Texture, Rect) key)
        {
            if (!SystemInfo.supportsAsyncGPUReadback)
            {
                opacity[key] = NotOpaque;
                return;
            }
            opacity[key] = Measuring;
            int w = Mathf.Clamp(Mathf.CeilToInt(32f / Mathf.Max(uv.width, 1f / 4096f)), 32, Mathf.Max(32, Mathf.Min(2048, tex.width)));
            int h = Mathf.Clamp(Mathf.CeilToInt(32f / Mathf.Max(uv.height, 1f / 4096f)), 32, Mathf.Max(32, Mathf.Min(2048, tex.height)));
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var active = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = active;                      // (Blit leaves rt active; this runs just before the canvases draw)
            // a pixel in from the area's edges: bilinear filtering mixes in the atlas's padding there
            int x0 = Mathf.Clamp(Mathf.FloorToInt(uv.xMin * w) + 1, 0, w - 1), x1 = Mathf.Clamp(Mathf.CeilToInt(uv.xMax * w) - 1, x0 + 1, w);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(uv.yMin * h) + 1, 0, h - 1), y1 = Mathf.Clamp(Mathf.CeilToInt(uv.yMax * h) - 1, y0 + 1, h);
            string name = tex.name;
            AsyncGPUReadback.Request(rt, 0, x0, x1 - x0, y0, y1 - y0, 0, 1, TextureFormat.RGBA32, req =>
            {
                RenderTexture.ReleaseTemporary(rt);
                int result = NotOpaque;
                string what = "readback failed";
                if (!req.hasError)
                {
                    var data = req.GetData<byte>();
                    int n = 0, solid = 0;
                    for (int i = 3; i < data.Length; i += 4, n++)
                        if (data[i] >= 243)
                            solid++;
                    result = n > 0 && solid >= n * 0.97f ? Opaque : NotOpaque;
                    what = solid + " of " + n + " samples opaque";
                }
                if (req.hasError)
                {
                    opacity.Remove(key);                        // (nothing measured: tried again after a while, not cached)
                    failedUntil[key] = Time.unscaledTime + RetryAfter;
                }
                else
                    opacity[key] = result;
                UnityEngine.Debug.Log("[PcPlatform] letterbox: texture " + name + " area " + uv + ": " + what + " -> "
                    + (result == Opaque ? "opaque" : "not opaque"));
            });
        }

        static string PathOf(Graphic g)
        {
            var root = g.canvas != null ? g.canvas.rootCanvas.transform : null;
            string path = g.name;
            for (var p = g.transform.parent; p != null && p != (root != null ? root.parent : null); p = p.parent)
                path = p.name + "/" + path;
            return path;
        }
    }
}
#endif
