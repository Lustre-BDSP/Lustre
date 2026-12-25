#if !SWITCH
// PC platform layer: Quit Game as an item of the X menu.
//
// The X menu (Dpr.UI.XMenuTop) gets one more item after the game's own: a clone
// of the Options item with a power symbol drawn here in the style of the game's menu icons (a white glyph on the item's body,
// its long shadow down to the right), on a slate body, named Quit Game. A asks "Quit the game?" (yes / no, XMenuTop) and yes
// quits (Application.Quit; PcExitGuard holds it while a save is written). It never takes part in the item order the game
// saves (Y swaps, PlayerWork.topMenu), and is not offered on iOS, where an app never quits itself. The game's grid has four
// columns and two rows (eight items); with nine shown it takes five columns, narrower and centred, so they stay in the window.
// Multiplayer (its settings are kept out of the Options window's own pages): a second such item before Quit Game - two people on a teal body - opening the Options
// window in its multiplayer mode (PcMultiplayerOptions). Ten items: five columns, two rows.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    public static class PcXMenuQuit
    {
        public const string ItemName = "PcQuit";
        public const string MultiplayerName = "PcMultiplayer";

        public static bool Offered => Application.platform != RuntimePlatform.IPhonePlayer;

        /// <summary>The X menu's columns now (the game's 4; 5 with nine items).</summary>
        public static int Columns { get; private set; } = 4;

        // the item's body: a slate grey of the game's flat colours (the others: red Pokémon, yellow Bag, purple Options ...)
        static readonly Color Body = new Color32(0x6E, 0x78, 0x8C, 0xFF);
        static readonly Color MultiplayerBody = new Color32(0x2F, 0x9A, 0xA0, 0xFF);

        public static bool Is(XMenuTopItem item) => item != null && item.name == ItemName;

        public static bool IsMultiplayer(XMenuTopItem item) => item != null && item.name == MultiplayerName;

        /// <summary>The X menu opens again after the Multiplayer window: Multiplayer selected (XMenuTop).</summary>
        public static bool ReturnToMultiplayer;

        /// <summary>One of the PC's items (not the game's: never in its saved order or selection).</summary>
        public static bool IsPc(XMenuTopItem item) => Is(item) || IsMultiplayer(item);

        public static string MultiplayerLabel => Upper(PcStartMenuWords.W("Multiplayer"));

        public static string Label => Upper(PcStartMenuWords.W("Quit Game"));

        public static string Question => PcStartMenuWords.W("Quit the game? Progress since your last save will be lost.");

        // the menu's names are in capitals where the language has them (POKÉMON, BAG, OPTIONS)
        static string Upper(string s) => s.ToUpper(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>The Quit Game item under the X menu's items (made once per window), last; then the grid's columns for the
        /// items shown. Null where it is not offered.</summary>
        public static XMenuTopItem Setup(RectTransform itemRoot, List<XMenuTopItem> initItems, GridLayoutGroup grid)
        {
            XMenuTopItem item = null;
            // Multiplayer, then Quit Game
            var mp = Clone(itemRoot, initItems, MultiplayerName, out bool madeMp);
            if (madeMp) Look(mp, MultiplayerGlyph, MultiplayerBody, MultiplayerLabel, ref mpIcon, ref mpShadow);
            mp.transform.SetAsLastSibling();
            mp.Setup(Dpr.UI.XMenuTop.ItemType.PcMultiplayer, true, false, true);
            if (Offered)
            {
                item = Clone(itemRoot, initItems, ItemName, out bool made);
                if (made) Look(item, Glyph, Body, Label, ref icon, ref shadow);
                item.transform.SetAsLastSibling();
                item.Setup(Dpr.UI.XMenuTop.ItemType.PcQuit, true, false, true);
            }
            int shown = 0;
            for (int i = 0; i < itemRoot.childCount; i++)
                if (itemRoot.GetChild(i).gameObject.activeSelf)
                    shown++;
            Layout(grid, itemRoot, shown);
            return item;
        }

        static XMenuTopItem Clone(RectTransform itemRoot, List<XMenuTopItem> initItems, string name, out bool made)
        {
            var t = itemRoot.Find(name);
            made = t == null;
            if (t != null) return t.GetComponent<XMenuTopItem>();
            var src = initItems[(int)Dpr.UI.XMenuTop.ItemType.Setting];
            var go = Object.Instantiate(src.gameObject, itemRoot, false);
            go.name = name;
            return go.GetComponent<XMenuTopItem>();
        }

        static void Look(XMenuTopItem item, System.Func<float, float, float> glyph, Color Body, string label, ref Sprite iconCache, ref Sprite shadowCache)
        {
            var ic = Icon(glyph, ref iconCache);
            item.PcSetLook(ic, ic, Shadow(glyph, ref shadowCache), label);
            // (the body: the item's own picture, its colour made slate - a white body where the item carries one)
            var body = item.transform.Find("Root/BaseImage")?.GetComponent<Image>();
            if (body != null)
            {
                Sprite white = null;
                foreach (var img in item.GetComponentsInChildren<Image>(true))
                    if (img.sprite != null && img.sprite.name.StartsWith("menu_bt_01_body_00")) { white = img.sprite; break; }
                if (white != null) body.sprite = white;
                body.color = white != null ? Body : Color.Lerp(Body, Color.white, 0.35f);
            }
            var newIcon = item.transform.Find("Root/NewInfoObject");
            if (newIcon != null) newIcon.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ the grid

        static bool saved;
        static Vector2 cell;
        static GridLayoutGroup.Constraint constraint;
        static int constraintCount;
        static int padLeft;
        static float bgWidth;
        const float Wider = 120f;               // the window's frame with five columns (narrower, the outer
                                                // items were over the frame's blue inner edge)

        static void Layout(GridLayoutGroup grid, RectTransform itemRoot, int shown)
        {
            if (grid == null) return;
            if (!saved)
            {
                saved = true;
                cell = grid.cellSize;
                constraint = grid.constraint;
                constraintCount = grid.constraintCount;
                padLeft = grid.padding.left;
                UnityEngine.Debug.Log("[PcXMenuQuit] grid: cell " + grid.cellSize + " spacing " + grid.spacing + " padding " + grid.padding.left + "/" + grid.padding.right
                    + " constraint " + grid.constraint + " " + grid.constraintCount + " start " + grid.startAxis + " align " + grid.childAlignment
                    + " root " + itemRoot.rect.size);
            }
            Columns = shown > 8 ? 5 : 4;
            // the window's frame (Window/Main/Bgs/BG, stretched across Main): wider by Wider with five columns, both sides
            var bg = itemRoot.parent != null ? itemRoot.parent.Find("Bgs/BG") as RectTransform : null;
            if (bg != null)
            {
                if (bgWidth == 0f) bgWidth = bg.sizeDelta.x;
                bg.sizeDelta = new Vector2(bgWidth + (Columns == 5 ? Wider : 0f), bg.sizeDelta.y);
            }
            if (Columns == 4)
            {
                grid.cellSize = cell;
                grid.constraint = constraint;
                grid.constraintCount = constraintCount;
                grid.padding.left = padLeft;
                return;
            }
            // five centred in the widened window (its frame 82..1198 of 1280, the blue inner edge ~48 deep; the four columns' cells
            // start at 212): a step of 192, the items' 170-wide pictures centred in their cells (171..1109) - about 40 clear of the
            // blue edge, as the game's four columns are
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 5;
            grid.cellSize = new Vector2(192f - grid.spacing.x, cell.y);
            grid.padding.left = padLeft - 52;
        }

        // ------------------------------------------------------------------ the icon: a power symbol

        const int N = 120;                  // the menu icons' size (IconImage 120 x 120)
        static Sprite icon, shadow, mpIcon, mpShadow;

        // two people side by side, the front one larger (a head and rounded shoulders each)
        static float MultiplayerGlyph(float x, float y)
        {
            float a = 0f;
            foreach (var (cx, cy, k) in new[] { (44f, 40f, 0.85f), (72f, 34f, 1f) })
            {
                float headR = 15f * k, bodyR = 30f * k;
                float hx = cx, hy = cy + 48f * k;             // the head above the shoulders (y up)
                a = Mathf.Max(a, Mathf.Clamp01(headR + 0.5f - Mathf.Sqrt((x - hx) * (x - hx) + (y - hy) * (y - hy))));
                // shoulders: the top half of a circle, cut flat at the bottom
                if (y >= cy - 2f)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - (cy - 4f)) * (y - (cy - 4f)));
                    a = Mathf.Max(a, Mathf.Clamp01(bodyR + 0.5f - d) * Mathf.Clamp01(y - (cy - 2f) + 0.5f));
                }
            }
            // a thin gap between the front person and the one behind
            return a;
        }

        // the glyph's coverage at (x, y), 0..1: a ring open at the top and a bar down into it, round ends
        static float Glyph(float x, float y)
        {
            const float cx = 60f, cy = 58f, r = 33f, half = 6.5f;
            float dx = x - cx, dy = y - cy;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = 0f;
            // the ring, but not within 42 degrees of straight up
            float ang = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;     // 0 = up
            if (Mathf.Abs(ang) > 42f) a = Mathf.Max(a, Mathf.Clamp01(half + 0.5f - Mathf.Abs(d - r)));
            // the ring's ends, round
            for (int s = -1; s <= 1; s += 2)
            {
                float ea = 42f * s * Mathf.Deg2Rad;
                float ex = cx + r * Mathf.Sin(ea), ey = cy + r * Mathf.Cos(ea);
                a = Mathf.Max(a, Mathf.Clamp01(half + 0.5f - Mathf.Sqrt((x - ex) * (x - ex) + (y - ey) * (y - ey))));
            }
            // the bar: from the centre up past the ring, round ends
            float by0 = cy + 2f, by1 = cy + r + 7f;
            float qy = Mathf.Clamp(y, by0, by1);
            float bd = Mathf.Sqrt((x - cx) * (x - cx) + (y - qy) * (y - qy));
            a = Mathf.Max(a, Mathf.Clamp01(half + 0.5f - bd));
            return a;
        }

        static Sprite Icon(System.Func<float, float, float> Glyph, ref Sprite icon)
        {
            if (icon != null) return icon;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "PcQuitIcon" };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float a = Glyph(x + 0.5f, y + 0.5f);
                    // white, a touch of the body's blue toward the bottom right (the game's icons' soft shading)
                    float shade = Mathf.Clamp01((x - y) / (float)N * 0.6f + 0.15f) * 0.12f;
                    px[y * N + x] = new Color(1f - shade * 0.9f, 1f - shade * 0.7f, 1f - shade * 0.3f, a);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return icon = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        }

        // the long shadow (Image_icon_shadow: 114 x 108, its lower left 23 right / 4 below the icon's): the glyph swept down to the
        // right, a dark see-through grey
        static Sprite Shadow(System.Func<float, float, float> Glyph, ref Sprite shadow)
        {
            if (shadow != null) return shadow;
            const int W = 114, H = 108, OffX = 23, OffY = -4, Reach = 70;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "PcQuitShadow" };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float ix = x + OffX + 0.5f, iy = y + OffY + 0.5f, a = 0f;
                    for (int d = 0; d <= Reach && a < 1f; d += 1)
                        a = Mathf.Max(a, Glyph(ix - d, iy + d));
                    px[y * W + x] = new Color(0f, 0f, 0.05f, a * 0.16f);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return shadow = Sprite.Create(t, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
#endif
