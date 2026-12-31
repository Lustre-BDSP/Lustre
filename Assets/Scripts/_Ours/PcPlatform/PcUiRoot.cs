#if !SWITCH
// PC platform layer: keep the UIManager window roots at the screen centre (the Pokédex model view off by (320, 180)).
//
// UIManager.prefab's Main / Transition / BlurBg are plain RectTransforms (no Canvas) authored at world (640, 360) = the centre of the
// Switch's 1280x720 screen. Every UI window is its own Screen Space Overlay canvas: UIManager.CreateUIWindow parents it under
// Main/Actives with localPosition 0, so the window sits at (640, 360) until Unity's next canvas update re-centres it at
// (Screen.width / 2, Screen.height / 2). Windows that read world positions while they open (UIZukan.Initialize ->
// ZukanDescriptionPanel.SetHidePositions(ModelViewPosition.position, InfoButtonPosition.position), then DOMove to them) keep the stale
// value. On the Switch both centres are (640, 360), so the shipped game never shows it; at 1920x1080 the Pokédex model view landed
// (320, 180) px down-left (measured). Pinning the roots to the real screen centre makes the
// opening frame's world positions equal to the ones Unity settles on, as on the Switch.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    [DefaultExecutionOrder(-32000)]
    public class PcUiRoot : MonoBehaviour
    {
        static readonly string[] Roots = { "Main", "Transition", "BlurBg" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            var go = new GameObject("PcUiRoot");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            go.AddComponent<PcUiRoot>();
            Canvas.willRenderCanvases += ScaleConstantPixelCanvases;
        }

        // The title logo, "Press the A Button" and the staff roll were at 1/3 size at 3840x2160: a root canvas drawn to the SCREEN
        // with a Constant Pixel Size scaler keeps 1 UI unit = 1 pixel, i.e. it was laid out for the 1280x720 Switch (Title.unity
        // Canvas, Field.unity Canvas x2 + CaptureCanvas, SecretBaseController, UgFieldManager, DigFossilController, UNION_BattleRuleWindow,
        // RankingBoard ...). Scale them like UIManager's main canvas (ScaleWithScreenSize 1280x720, match
        // width): scaleFactor = shipped x Screen.width / 1280 (identity at 1280x720). Run before the canvases render, every frame, so a
        // canvas created this frame is scaled before its first frame and a resolution change applies at once. Camera canvases drawn into
        // a render texture are PcRenderScale's (same shipped-value record, ShippedScale).
        static readonly Dictionary<CanvasScaler, float> shippedScale = new Dictionary<CanvasScaler, float>();
        static int scaledFrame = -1;

        // the scaler's shipped scaleFactor, recorded the first time any PC code touches it
        public static float ShippedScale(CanvasScaler scaler)
        {
            float shipped;
            if (!shippedScale.TryGetValue(scaler, out shipped))
            {
                if (shippedScale.Count > 512)
                {
                    var dead = new List<CanvasScaler>();
                    foreach (var key in shippedScale.Keys)
                        if (key == null)
                            dead.Add(key);
                    foreach (var key in dead)
                        shippedScale.Remove(key);
                }
                shipped = scaler.scaleFactor;
                shippedScale[scaler] = shipped;
            }
            return shipped;
        }

        // the safe area (PcSafeArea): every root canvas's direct children mapped into the UI's area, as if the canvas held a safe-area
        // panel - without re-parenting anything the game finds by path. Their shipped anchors are kept here; a full-screen fill (a
        // plain stretched Graphic with no children: the fader, a backdrop) keeps the whole screen. Anchors the game sets itself later
        // are taken as its new values.
        sealed class Mapped { public Vector2 min, max, appliedMin, appliedMax, size, pos; public bool fill, screen, frame, hud; public int version; public Transform root; }
        static readonly Dictionary<RectTransform, Mapped> mapped = new Dictionary<RectTransform, Mapped>();
        static int mappedVersion = -1;
        static readonly Vector2 Ui720 = new Vector2(1280f, 720f);

        static bool Stretched(RectTransform rt)
        {
            return rt.anchorMin == Vector2.zero && rt.anchorMax == Vector2.one && rt.offsetMin.sqrMagnitude < 1f && rt.offsetMax.sqrMagnitude < 1f;
        }

        // a full-screen layer: stretched, and so is everything in it, each one a Graphic (a backdrop, the fader, the X menu's blurred
        // capture in a holder); UIManager's Transition and BlurBg roots always (screen transitions and the blur cover the screen)
        static bool IsFill(RectTransform rt, Transform canvasRoot)
        {
            if ((rt.name == "Transition" || rt.name == "BlurBg") && Dpr.UI.UIManager.isInstantiated &&
                canvasRoot.IsChildOf(Dpr.UI.UIManager.GetGameObject().transform))
                return true;
            if (!Stretched(rt))
                return false;
            bool any = rt.GetComponent<Graphic>() != null;
            foreach (var t in rt.GetComponentsInChildren<RectTransform>(true))
            {
                if (t == rt)
                    continue;
                if (!Stretched(t) || t.GetComponent<Graphic>() == null)
                    return false;
                any = true;
            }
            return any;
        }

        // the Switch's whole screen: a direct child, centred, 1280x720 units, one Graphic with no children (Canvas/Bg: the X menu's
        // blurred capture of the screen - squeezed into the 16:9 band beside the sharp field otherwise). A rendered view the game placed
        // off the centre is a picture at a place in its window, not the screen (the Poffin Case's Poffin: DemoSceneManager's picture at
        // (-452, 34), Demo_ModelViewer.ImageOffset), and keeps that place. Only a rendered view: the fossil dig's falling curtain is
        // parked at (0, 750) and its fade at (-640, -360), and both cover the screen.
        static bool IsScreenSized(RectTransform rt)
        {
            if (rt.anchorMin != Half || rt.anchorMax != Half || rt.childCount != 0
                || Mathf.Abs(rt.rect.width - 1280f) >= 1f || Mathf.Abs(rt.rect.height - 720f) >= 1f)
                return false;
            var graphic = rt.GetComponent<Graphic>();
            return graphic != null && !(graphic is RawImage view && view.texture is RenderTexture && rt.anchoredPosition.sqrMagnitude >= 1f);
        }

        // A window's holder: a plain RectTransform (no Graphic) centred on the canvas, 1280x720 units - the Switch's screen - with the
        // window in it. The game parks parts of a window just outside it (the box's detail panel waits right of the screen, sliding
        // in); the Switch's screen edge hid them, a screen wider than 16:9 showed them in the band beside the UI (21:9: the box's
        // panel frame at the right edge). The holder clips its window to itself (a RectMask2D), as the Switch's screen did - what this
        // layer stretches past it on purpose (the strips reaching the screen's edges, wide model views) is made non-maskable while it
        // is stretched. A departure from the shipped look only where the shipped game could not show anything.
        // (Full-width UI area, PcSafeArea.FullWidth: what is anchored to a canvas's sides moves to the screen's sides; windows keep
        // their Switch-screen holders, centred.)
        static readonly Vector2 Half = new Vector2(0.5f, 0.5f);

        static bool IsFrame(RectTransform rt)
        {
            return rt.anchorMin == Half && rt.anchorMax == Half && rt.childCount > 0 && rt.GetComponent<Graphic>() == null
                && Mathf.Abs(rt.rect.width - 1280f) < 1f && Mathf.Abs(rt.rect.height - 720f) < 1f;
        }

        static void ClipToSwitchScreen(RectTransform rt)
        {
            if (rt.GetComponent<RectMask2D>() != null || rt.GetComponent<Mask>() != null)
                return;
            rt.gameObject.AddComponent<RectMask2D>();
        }

        static void Apply(RectTransform rt, Mapped m, Vector2 a0, Vector2 a1)
        {
            if (m.hud)
            {
                // a HUD's holder (a canvas of its own, not a UIManager window: the battle's menus over the 3D view) in the full-width UI
                // area: as wide as the area, so what the game anchored to its sides reaches the screen's sides (the battle's commands and
                // moves to the right, with their backdrop); a window keeps its Switch-screen holder (its pictures and code-placed parts
                // are laid out for 1280 units)
                bool wide = PcSafeArea.FullWidth;
                Vector2 hMin = wide ? a0 : a0 + Vector2.Scale(m.min, a1 - a0), hMax = wide ? a1 : a0 + Vector2.Scale(m.max, a1 - a0);
                Vector2 size = wide ? Vector2.zero : m.size, pos = wide ? Vector2.zero : m.pos;
                if (rt.anchorMin != hMin) rt.anchorMin = hMin;
                if (rt.anchorMax != hMax) rt.anchorMax = hMax;
                if (rt.sizeDelta != size) rt.sizeDelta = size;
                if (rt.anchoredPosition != pos) rt.anchoredPosition = pos;
                m.appliedMin = hMin;
                m.appliedMax = hMax;
                return;
            }
            if (m.screen)
            {
                if (rt.anchorMin != Vector2.zero) rt.anchorMin = Vector2.zero;
                if (rt.anchorMax != Vector2.one) rt.anchorMax = Vector2.one;
                if (rt.sizeDelta != Vector2.zero) rt.sizeDelta = Vector2.zero;
                if (rt.anchoredPosition != Vector2.zero) rt.anchoredPosition = Vector2.zero;
                m.appliedMin = Vector2.zero;
                m.appliedMax = Vector2.one;
                return;
            }
            Vector2 min = m.min, max = m.max;
            if (!m.fill)
            {
                min = a0 + Vector2.Scale(m.min, a1 - a0);
                max = a0 + Vector2.Scale(m.max, a1 - a0);
            }
            if (rt.anchorMin != min) rt.anchorMin = min;
            if (rt.anchorMax != max) rt.anchorMax = max;
            m.appliedMin = min;
            m.appliedMax = max;
        }

        static void MapChildren(Transform root, bool all, Vector2 a0, Vector2 a1)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                var rt = root.GetChild(i) as RectTransform;
                if (rt == null)
                    continue;
                if (!mapped.TryGetValue(rt, out var m))
                {
                    mapped[rt] = m = new Mapped { min = rt.anchorMin, max = rt.anchorMax, fill = IsFill(rt, root), screen = IsScreenSized(rt),
                        frame = IsFrame(rt), size = rt.sizeDelta, pos = rt.anchoredPosition };
                    m.hud = m.frame && !(Dpr.UI.UIManager.isInstantiated && root.IsChildOf(Dpr.UI.UIManager.GetGameObject().transform));
                    if (m.frame)
                        ClipToSwitchScreen(rt);
                    Apply(rt, m, a0, a1);
                }
                else if (rt.anchorMin != m.appliedMin || rt.anchorMax != m.appliedMax)
                {
                    m.min = rt.anchorMin;                  // the game moved it: its new shipped value
                    m.max = rt.anchorMax;
                    Apply(rt, m, a0, a1);
                }
                else if (all || m.version != PcSafeArea.Version)
                    Apply(rt, m, a0, a1);           // (an area change while its canvas was hidden: applied when it shows again)
                m.version = PcSafeArea.Version;
                m.root = root;
            }
        }

        // What leaves its canvas for a place inside a window gets its shipped anchors back and is forgotten. The game parks the arrow of
        // a list of choices (and the cursors of the shops, the ribbons, the moves) right under the window's canvas while it opens, then
        // puts it into a row: with the mapped anchor it stood at the side band's share of the row's width instead of the row's left
        // edge, further over the words the wider the row was. In the same frame, before the canvases render. (A holder or a screen
        // layer never leaves its canvas; one that does stays as it is.)
        static readonly List<RectTransform> gone = new List<RectTransform>();
        internal static System.Action<RectTransform> Left;      // (PcTest: which ones)

        static void ReturnAnchors()
        {
            foreach (var pair in mapped)
                if (pair.Key == null || !(pair.Value.hud || pair.Value.screen || pair.Value.frame) && pair.Key.parent != pair.Value.root)
                    gone.Add(pair.Key);
            foreach (var rt in gone)
            {
                var m = mapped[rt];
                mapped.Remove(rt);
                if (rt != null && rt.anchorMin == m.appliedMin && rt.anchorMax == m.appliedMax && (m.appliedMin != m.min || m.appliedMax != m.max))
                {
                    rt.anchorMin = m.min;
                    rt.anchorMax = m.max;
                    Left?.Invoke(rt);
                }
            }
            gone.Clear();
        }

        // strips that span the whole 1280-unit UI inside the game's windows (headers, the key guide's bar) reach the screen's edges
        // instead of stopping at the 16:9 band; the open windows are looked at every 10 frames (a key guide arrives after its window)
        // and at once when the area changes. Nothing to do when the UI area is the whole width.
        // Images only: a RawImage shows a render texture of the game's 16:9 camera (the model views), widening it would stretch it.
        // A plain see-through veil over the Switch's whole screen (behind "Communication was interrupted.") darkens all of the screen.
        sealed class Strip { public Vector2 offMin, offMax, size, pos; public bool stretch, maskable, veil; public Image before; }
        static readonly Dictionary<RectTransform, Strip> strips = new Dictionary<RectTransform, Strip>();

        static bool IsVeil(Image img, RectTransform rt)
        {
            return (img.sprite == null || img.sprite.name == "cmn_pl_plane_01")      // (the game's plain white 8x8 tile)
                && img.color.a > 0f && img.color.a < 1f && rt.childCount == 0
                && Mathf.Abs(rt.rect.width - 1280f) <= 1f && Mathf.Abs(rt.rect.height - 720f) <= 1f;
        }

        static void Bleed(Transform window, float left, float right, float down, float up)
        {
            foreach (var img in window.GetComponentsInChildren<Image>(true))
            {
                var rt = img.rectTransform;
                if (!strips.TryGetValue(rt, out var st))
                {
                    bool stretch = rt.anchorMin.x == 0f && rt.anchorMax.x == 1f;
                    bool centred = rt.anchorMin.x == 0.5f && rt.anchorMax.x == 0.5f;
                    bool veil = IsVeil(img, rt);
                    if (!veil && (!(stretch || centred) || Mathf.Abs(rt.rect.width - 1280f) > 1f || rt.rect.height > 200f))
                        continue;
                    strips[rt] = st = new Strip { offMin = rt.offsetMin, offMax = rt.offsetMax, size = rt.sizeDelta, pos = rt.anchoredPosition, stretch = stretch,
                        maskable = img.maskable, veil = veil, before = veil ? null : Before(img) };
                }
                bool wide = left >= 0.5f || right >= 0.5f || (st.veil && (down >= 0.5f || up >= 0.5f));
                if (img.maskable != (st.maskable && !wide))
                {
                    img.maskable = st.maskable && !wide;          // (out of its window holder's clip while it reaches past it)
                    img.RecalculateClipping();                     // (the setter alone keeps a RectMask2D's clip)
                }
                if (st.before != null)
                {
                    // (whole tiles, so that its stitches go on in the strip's own; the last one ends past the screen's edge)
                    float tile = Mathf.Max(1f, st.before.sprite.rect.width / st.before.pixelsPerUnit), span = Mathf.Ceil(left / tile) * tile;
                    if (st.before.rectTransform.sizeDelta.x != span)
                        st.before.rectTransform.sizeDelta = new Vector2(span, 0f);
                }
                if (st.veil)
                {
                    Vector2 low = st.offMin - new Vector2(left, down), high = st.offMax + new Vector2(right, up);
                    if (rt.offsetMin != low) rt.offsetMin = low;
                    if (rt.offsetMax != high) rt.offsetMax = high;
                }
                else if (st.stretch)
                {
                    float x0 = st.offMin.x - (st.before != null ? 0f : left), x1 = st.offMax.x + right;
                    if (rt.offsetMin.x != x0) rt.offsetMin = new Vector2(x0, rt.offsetMin.y);
                    if (rt.offsetMax.x != x1) rt.offsetMax = new Vector2(x1, rt.offsetMax.y);
                }
                else
                {
                    float l = st.before != null ? 0f : left, w = st.size.x + l + right, x = st.pos.x + (right - l) * 0.5f;
                    if (rt.sizeDelta.x != w) rt.sizeDelta = new Vector2(w, rt.sizeDelta.y);
                    if (rt.anchoredPosition.x != x) rt.anchoredPosition = new Vector2(x, rt.anchoredPosition.y);
                }
            }
        }

        // A header whose left end has a shape of its own (the round bulge under the Explorer Kit's helmet): that end stays where it is, with
        // what stands on it, and the plain middle of its picture goes on from there to the screen's edge. Null for every other strip.
        static Image Before(Image img)
        {
            var sprite = img.overrideSprite;
            if (sprite == null || (img.type != Image.Type.Sliced && img.type != Image.Type.Tiled) || sprite.border.x < 40f || sprite.packed && sprite.packingMode == SpritePackingMode.Tight)
                return null;
            if (!middles.TryGetValue(sprite, out var middle) || middle == null)
            {
                Rect area = sprite.textureRect;
                area.xMin += sprite.border.x;
                area.xMax -= sprite.border.z;
                if (area.width < 1f)
                    return null;
                middles[sprite] = middle = Sprite.Create(sprite.texture, area, new Vector2(0.5f, 0.5f), sprite.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            }
            var go = new GameObject("PcStripBefore", typeof(RectTransform));
            go.layer = img.gameObject.layer;
            var more = go.AddComponent<Image>();
            more.raycastTarget = more.maskable = false;
            more.sprite = middle;
            more.type = Image.Type.Tiled;
            more.pixelsPerUnitMultiplier = img.pixelsPerUnitMultiplier;
            more.material = img.material;
            more.color = img.color;
            var rt = more.rectTransform;
            rt.SetParent(img.transform, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = rt.sizeDelta = Vector2.zero;
            return more;
        }

        static readonly Dictionary<Sprite, Sprite> middles = new Dictionary<Sprite, Sprite>();

        // a full-size model view (a 1280x720 RawImage) whose texture UIModelViewController made wider than 16:9 (the view reaches the
        // screen's edges): the RawImage widens with it - every frame, so the wider texture never shows squeezed
        static readonly List<RawImage> rawScratch = new List<RawImage>();

        static void WidenViews(Transform window, float left, float right)
        {
            window.GetComponentsInChildren(true, rawScratch);
            foreach (var raw in rawScratch)
            {
                var tex = raw.texture;
                var rt = raw.rectTransform;
                if (tex == null || tex.height <= 0)
                    continue;
                bool known = strips.TryGetValue(rt, out var st);
                if (!known)
                {
                    bool stretch = rt.anchorMin.x == 0f && rt.anchorMax.x == 1f;
                    bool centred = rt.anchorMin.x == 0.5f && rt.anchorMax.x == 0.5f;
                    if (!(stretch || centred) || Mathf.Abs(rt.rect.width - 1280f) > 1f || Mathf.Abs(rt.rect.height - 720f) > 1f)
                        continue;
                    if ((float)tex.width / tex.height < 16f / 9f + 0.01f)
                        continue;                                  // (a 16:9 texture: nothing to widen)
                    strips[rt] = st = new Strip { offMin = rt.offsetMin, offMax = rt.offsetMax, size = rt.sizeDelta, pos = rt.anchoredPosition, stretch = stretch,
                        maskable = raw.maskable };
                }
                float wantL = left, wantR = right;
                if ((float)tex.width / tex.height < 16f / 9f + 0.01f)
                    wantL = wantR = 0f;                            // (the same RawImage showing a 16:9 texture again)
                bool wideView = wantL >= 0.5f || wantR >= 0.5f;
                if (raw.maskable != (st.maskable && !wideView))
                {
                    raw.maskable = st.maskable && !wideView;       // (out of its window holder's clip while it reaches past it)
                    raw.RecalculateClipping();
                }
                if (st.stretch)
                {
                    float x0 = st.offMin.x - wantL, x1 = st.offMax.x + wantR;
                    if (rt.offsetMin.x != x0) rt.offsetMin = new Vector2(x0, rt.offsetMin.y);
                    if (rt.offsetMax.x != x1) rt.offsetMax = new Vector2(x1, rt.offsetMax.y);
                }
                else
                {
                    float w = st.size.x + wantL + wantR, x = st.pos.x + (wantR - wantL) * 0.5f;
                    if (rt.sizeDelta.x != w) rt.sizeDelta = new Vector2(w, rt.sizeDelta.y);
                    if (rt.anchoredPosition.x != x) rt.anchoredPosition = new Vector2(x, rt.anchoredPosition.y);
                }
            }
            rawScratch.Clear();
        }

        // every widened strip back to its shipped size, forgotten (a strip 1280 units wide in the 16:9 area is wider than that in the
        // full-width one, and the other way round: they are found again)
        static void Unbleed()
        {
            foreach (var pair in strips)
            {
                var rt = pair.Key;
                var st = pair.Value;
                if (rt == null)
                    continue;
                if (st.before != null)
                    Destroy(st.before.gameObject);
                var mg = rt.GetComponent<MaskableGraphic>();
                if (mg != null && mg.maskable != st.maskable)
                {
                    mg.maskable = st.maskable;
                    mg.RecalculateClipping();
                }
                if (st.veil)
                {
                    rt.offsetMin = st.offMin;
                    rt.offsetMax = st.offMax;
                }
                else if (st.stretch)
                {
                    rt.offsetMin = new Vector2(st.offMin.x, rt.offsetMin.y);
                    rt.offsetMax = new Vector2(st.offMax.x, rt.offsetMax.y);
                }
                else
                {
                    rt.sizeDelta = new Vector2(st.size.x, rt.sizeDelta.y);
                    rt.anchoredPosition = new Vector2(st.pos.x, rt.anchoredPosition.y);
                }
            }
            strips.Clear();
        }

        // The Exp. Points after a battle: a panel that hangs on the screen's left edge over the battle's view, not a page. It goes to the edge
        // of a wider screen, its Pokemon as far as nothing covers them (a phone's camera), its picture all the way. By their anchors: the
        // window's animation moves their positions. (The holder's clip, the Switch's screen, opens to that side.)
        static void ToTheEdge(Transform window, float left)
        {
            var holder = window.Find("Window") as RectTransform;
            var back = holder != null ? holder.Find("BG") as RectTransform : null;
            var content = holder != null ? holder.Find("Content") as RectTransform : null;
            if (back == null || content == null)
                return;
            float clear = Mathf.Clamp(left - Mathf.Max(0f, PcSafeArea.SafeRect.xMin) / PcSafeArea.Scale, 0f, left), x = -clear / 1280f;
            if (back.anchorMin.x != x)
            {
                back.anchorMin = new Vector2(x, back.anchorMin.y);
                back.anchorMax = new Vector2(x, back.anchorMax.y);
                content.anchorMin = new Vector2(x, content.anchorMin.y);
                content.anchorMax = new Vector2(x, content.anchorMax.y);
            }
            // (what is left beside it under the camera: the picture, pivot at its left, is that much wider to the left)
            float under = left - clear;
            if (back.pivot.x != under / (LevelUpWidth + under))
            {
                back.sizeDelta = new Vector2(LevelUpWidth + under, back.sizeDelta.y);
                back.pivot = new Vector2(under / (LevelUpWidth + under), back.pivot.y);
            }
            var clip = holder.GetComponent<RectMask2D>();
            if (clip != null && clip.padding.x != -left)
                clip.padding = new Vector4(-left, 0f, 0f, 0f);
        }

        const float LevelUpWidth = 492f;                           // (its picture's)

        static void BleedWindows(bool all)
        {
            if (!Dpr.UI.UIManager.isInstantiated)
                return;
            var main = Dpr.UI.UIManager.GetGameObject().transform.Find("Main");
            if (main == null)
                return;
            // from the Switch's screen (SwitchRect) to the screen's edges: the 16:9 UI area's bands, or in the full-width UI area the
            // sides beyond the 1280 units a centred strip spans (a strip stretched across a root's full-width child already reaches them)
            var sw = PcSafeArea.SwitchRect;
            float k = PcSafeArea.Scale, left = Mathf.Max(0f, sw.xMin) / k, right = Mathf.Max(0f, Screen.width - sw.xMax) / k;
            float down = Mathf.Max(0f, sw.yMin) / k, up = Mathf.Max(0f, Screen.height - sw.yMax) / k;
            if (all && strips.Count > 0)
                Unbleed();                                         // (the UI area changed: every strip measured again from its shipped size)
            if (left < 0.5f && right < 0.5f && down < 0.5f && up < 0.5f && strips.Count == 0)
                return;                                            // (16:9 and nothing widened before)
            foreach (Transform holder in main)
                foreach (Transform window in holder)
                    if (window.gameObject.activeInHierarchy)
                    {
                        WidenViews(window, left, right);
                        if (window.GetComponent<Dpr.UI.UILevelUp>() != null)
                            ToTheEdge(window, left);
                    }
            if (!all && Time.frameCount % 10 != 0)
                return;
            if (strips.Count > 4096)
            {
                var dead = new List<RectTransform>();
                foreach (var key in strips.Keys) if (key == null) dead.Add(key);
                foreach (var key in dead) strips.Remove(key);
            }
            foreach (Transform holder in main)                 // Main/<Actives, ...>/<window>
                foreach (Transform window in holder)
                    if (window.gameObject.activeInHierarchy)
                        Bleed(window, left, right, down, up);
            if (baseGuide != null && baseGuide.gameObject.activeInHierarchy)
                Bleed(baseGuide, left, right, down, up);
        }

        static Transform baseGuide;                               // (the Secret Base's button hints: a canvas of its own, PcSecretBasePage)

        static void ScaleConstantPixelCanvases()
        {
            if (Time.frameCount == scaledFrame)
                return;
            scaledFrame = Time.frameCount;

            // screen pixels per UI unit = the UI's area width / 1280 (Screen.width / 1280 on a 16:9 screen without insets)
            float k = PcSafeArea.Scale;
            bool remapAll = PcSafeArea.Version != mappedVersion;
            mappedVersion = PcSafeArea.Version;
            Vector2 a0 = PcSafeArea.Min01, a1 = PcSafeArea.Max01;
            // FindObjectsByType unsorted: FindObjectsOfType sorts every result by instance id - with the search itself about 5% of
            // the main thread's busy time in the 2026-11-21 stack samples, every frame; the order does not matter here
            foreach (var scaler in FindObjectsByType<CanvasScaler>(FindObjectsInactive.Exclude))
            {
                // UIManager's main canvas (Scale With Screen Size 1280x720, match width) and the other 1280x720 ones: the same
                // single scale, so the UI keeps its 16:9 shape inside the UI's area (shipped scale 1)
                bool ui720 = scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize && scaler.referenceResolution == Ui720;
                if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ConstantPixelSize && !ui720)
                    continue;
                var canvas = scaler.GetComponent<Canvas>();
                if (canvas == null || !canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace)
                    continue;
                if (canvas.renderMode == RenderMode.ScreenSpaceCamera)
                {
                    var cam = canvas.worldCamera;
                    if (cam == null || cam.targetTexture != null)
                        continue;
                }
                if (ui720)
                {
                    shippedScale[scaler] = 1f;
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                }
                float want = ShippedScale(scaler) * k;
                if (scaler.scaleFactor != want)
                {
                    scaler.scaleFactor = want;
                    canvas.scaleFactor = want;   // now, not at the scaler's next Update
                }
                MapChildren(canvas.transform, remapAll, a0, a1);
                if (PcSecretBasePage.Owns(canvas))
                {
                    PcSecretBasePage.Keep(canvas);
                    if (canvas.name == "KeyGuideRoot")
                        baseGuide = canvas.transform;
                }
            }
            if (remapAll || mapped.Count > 4096 || a0 != Vector2.zero || a1 != Vector2.one)
                ReturnAnchors();                                // (a 16:9 screen's mapped anchors are the shipped ones)
            BleedWindows(remapAll);
        }

        // Before every other script's Update (execution order -32000), so a window created this frame already sees the pinned roots.
        void Update()
        {
            // isInstantiated / GetGameObject, not Instance: the Instance getter enables the component and searches when it is missing.
            if (!Dpr.UI.UIManager.isInstantiated)
                return;
            var ui = PcSafeArea.UiRect;                      // the UI's area (PcSafeArea): the screen centre on a 16:9 screen
            var centre = new Vector3(ui.center.x, ui.center.y, 0f);
            var t = Dpr.UI.UIManager.GetGameObject().transform;
            foreach (var name in Roots)
            {
                var root = t.Find(name);
                if (root == null)
                    continue;
                var p = root.position;
                if (p.x != centre.x || p.y != centre.y)
                    root.position = new Vector3(centre.x, centre.y, p.z);
            }
        }

        // (Without it the box screen's party icon sat on the "Lv." text at 3840x2160.) World pixels per UI unit for `c`'s canvas.
        // On the Switch the UI is 1280x720 = 1 UI unit per world pixel, and shipped code adds UI-unit quantities (offset constants,
        // localPosition, rect sizes) straight to Screen Space Overlay WORLD positions (BoxItem.Select:
        // transform.position.x + _root.localPosition.x). Above 720p those offsets come out 1 / scale too small; multiply them by this
        // (1 at 1280x720, 3 at 3840x2160). World-minus-world deltas need nothing.
        // Read from the root canvas TRANSFORM (= its scaleFactor once applied), so it always agrees with the world positions read in the
        // same frame, also on a window's opening frame.
        public static float UnitScale(Component c)
        {
            var canvas = c != null ? c.GetComponentInParent<Canvas>() : null;
            if (canvas == null)
                return 1f;
            float s = canvas.rootCanvas.transform.lossyScale.x;
            return s > 0f ? s : canvas.rootCanvas.scaleFactor;
        }
    }
}
#endif
