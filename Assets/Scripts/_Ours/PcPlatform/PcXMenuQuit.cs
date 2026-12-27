#if !SWITCH
// PC platform layer: Quit Game as an item of the X menu.
//
// The X menu (Dpr.UI.XMenuTop) gets one more item after the game's own: a clone
// of the Options item with a power symbol drawn here in the style of the game's menu icons (a white glyph on the item's body,
// its long shadow down to the right), on a slate body, named Quit Game. A asks "Quit the game?" (yes / no, XMenuTop) and yes
// quits (Application.Quit; PcExitGuard holds it while a save is written). It never takes part in the item order the game
// saves (Y swaps, PlayerWork.topMenu), and is not offered on iOS, where an app never quits itself. The game's grid has four
// columns and two rows (eight items); with nine shown it takes five columns, narrower and centred, so they stay in the window.
// Multiplayer (its settings are kept out of the Options window's own pages): a second such item before Quit Game - two people on a teal body - opening
// its own menu (PcStartMenu.OpenMultiplayer). Ten items: five columns, two rows.
// Music: a third one between them - two notes on a pink body - with the start menu's Music pages (PcStartMenu.OpenMusic). With an eleventh
// item the grid has a third row: the window stays as it is and shows two, moving to the row of the selected item (Show), and a bar at its
// right edge tells that there is more (a click on it goes to the other end).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    public static class PcXMenuQuit
    {
        public const string ItemName = "PcQuit";
        public const string MultiplayerName = "PcMultiplayer";
        public const string MusicName = "PcMusic";
        /// <summary>Music's item type: past the game's own and PcQuit, PcMultiplayer (20, 21); never in PlayerWork.topMenu.</summary>
        public const Dpr.UI.XMenuTop.ItemType MusicType = (Dpr.UI.XMenuTop.ItemType)22;

        public static bool Offered => Application.platform != RuntimePlatform.IPhonePlayer;

        /// <summary>The X menu's columns now (the game's 4; 5 with nine items).</summary>
        public static int Columns { get; private set; } = 4;

        // the item's body: a slate grey of the game's flat colours (the others: red Pokémon, yellow Bag, purple Options ...)
        static readonly Color Body = new Color32(0x6E, 0x78, 0x8C, 0xFF);
        static readonly Color MultiplayerBody = new Color32(0x2F, 0x9A, 0xA0, 0xFF);
        static readonly Color MusicBody = new Color32(0xE0, 0x62, 0xA0, 0xFF);

        public static bool Is(XMenuTopItem item) => item != null && item.name == ItemName;

        public static bool IsMultiplayer(XMenuTopItem item) => item != null && item.name == MultiplayerName;

        /// <summary>The X menu opens again after a window of the PC's: that item (its name) is selected.</summary>
        public static string ReturnTo;

        /// <summary>Where the item to return to is, once; -1: the game's own selection.</summary>
        public static int Returned(List<XMenuTopItem> items)
        {
            string name = ReturnTo;
            ReturnTo = null;
            return name == null ? -1 : items.FindIndex(i => i.name == name);
        }

        /// <summary>One of the PC's items (not the game's: never in its saved order or selection).</summary>
        public static bool IsPc(XMenuTopItem item) => Is(item) || IsMultiplayer(item) || item != null && item.name == MusicName;

        public static string MultiplayerLabel => Upper(PcStartMenuWords.W("Multiplayer"));

        static string MusicLabel => Upper(PcStartMenuWords.W("Music"));

        public static string Label => Upper(PcStartMenuWords.W("Quit Game"));

        public static string Question => PcStartMenuWords.W("Quit the game? Progress since your last save will be lost.");

        // the menu's names are in capitals where the language has them (POKÉMON, BAG, OPTIONS)
        static string Upper(string s) => s.ToUpper(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>The Quit Game item under the X menu's items (made once per window), last; then the grid's columns for the
        /// items shown. Null where it is not offered.</summary>
        public static XMenuTopItem Setup(RectTransform itemRoot, List<XMenuTopItem> initItems, GridLayoutGroup grid)
        {
            XMenuTopItem item = null;
            // Multiplayer, Music, then Quit Game
            var mp = Clone(itemRoot, initItems, MultiplayerName, out bool madeMp);
            if (madeMp) Look(mp, MultiplayerGlyph, MultiplayerBody, MultiplayerLabel, ref mpIcon, ref mpShadow);
            mp.transform.SetAsLastSibling();
            mp.Setup(Dpr.UI.XMenuTop.ItemType.PcMultiplayer, true, false, true);
            var music = Clone(itemRoot, initItems, MusicName, out bool madeMusic);
            if (madeMusic) Look(music, MusicGlyph, MusicBody, MusicLabel, ref musicIcon, ref musicShadow);
            music.transform.SetAsLastSibling();
            music.Setup(MusicType, true, false, true);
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
                body.sprite = Bright(white != null ? white : body.sprite);
                body.color = Body;
            }
            var newIcon = item.transform.Find("Root/NewInfoObject");
            if (newIcon != null) newIcon.gameObject.SetActive(false);
        }

        static Sprite bright, brightOf;

        // the body of the item ours are made from has its own colour: tinted, ours came out darker than the game's beside them. The same picture without
        // colour and with its face as white as it goes (made once)
        static Sprite Bright(Sprite from)
        {
            if (brightOf == from && bright != null) return bright;
            brightOf = from;
            // (on a sheet without its empty edges: they are put back; UI sheets have whole rectangles, not turned)
            Rect r = from.textureRect;
            Vector2 edge = from.textureRectOffset;
            int w = Mathf.RoundToInt(from.rect.width), h = Mathf.RoundToInt(from.rect.height), pw = Mathf.RoundToInt(r.width), ph = Mathf.RoundToInt(r.height);
            var rt = RenderTexture.GetTemporary(pw, ph, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var before = RenderTexture.active;
            Graphics.Blit(from.texture, rt, new Vector2(r.width / from.texture.width, r.height / from.texture.height), new Vector2(r.x / from.texture.width, r.y / from.texture.height));
            RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "PcMenuBody" };
            t.SetPixels32(new Color32[w * h]);
            t.ReadPixels(new Rect(0, 0, pw, ph), Mathf.RoundToInt(edge.x), Mathf.RoundToInt(edge.y));
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(rt);
            var px = t.GetPixels32();
            var middle = px[h / 2 * w + w / 2];
            float up = 245f / Mathf.Max(1, Mathf.Max(middle.r, Mathf.Max(middle.g, middle.b)));
            for (int i = 0; i < px.Length; i++)
            {
                byte v = (byte)Mathf.Min(255f, Mathf.Max(px[i].r, Mathf.Max(px[i].g, px[i].b)) * up);
                px[i] = new Color32(v, v, v, px[i].a);
            }
            t.SetPixels32(px);
            t.Apply(false, true);
            UnityEngine.Debug.Log("[PcXMenuQuit] body " + from.name + " " + w + "x" + h + " (" + pw + "x" + ph + " at " + edge + "), its middle " + middle + " raised " + up.ToString("0.00"));
            return bright = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(from.pivot.x / w, from.pivot.y / h), from.pixelsPerUnit, 0, SpriteMeshType.FullRect, from.border);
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
            Rows(grid, itemRoot, shown);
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

        // ------------------------------------------------------------------ more rows than the window shows

        const int RowsShown = 2;
        const float BarX = 918f, BarWidth = 8f;         // right of the fifth column, left of the frame's blue edge
        static GridLayoutGroup rowGrid;                 // the open menu's, when it has more rows (else null)
        static RectTransform bar, thumb;
        static int rowCount, firstRow, jumpTo = -1;
        static float shownRow;                          // where the grid is on its way to firstRow

        // the grid itself moves, by its padding, under a mask of its own size: the items stay its children, as the game expects them
        static void Rows(GridLayoutGroup grid, RectTransform itemRoot, int shown)
        {
            rowCount = (shown + Columns - 1) / Columns;
            bool more = rowCount > RowsShown;
            rowGrid = more ? grid : null;
            firstRow = 0; shownRow = 0f; jumpTo = -1;
            grid.padding.top = 0;
            var mask = itemRoot.GetComponent<RectMask2D>();
            if (more && mask == null) mask = itemRoot.gameObject.AddComponent<RectMask2D>();
            if (mask != null)
            {
                mask.enabled = more;
                mask.padding = new Vector4(-200f, 6f, -200f, 0f);       // (five columns are wider than the grid; a row above ends at its names' last pixels)
            }
            var parent = itemRoot.parent.Find("Bgs");        // (the frame: it fades and moves with it)
            if (parent == null) parent = itemRoot.parent;
            var had = parent.Find("PcRowsBar") as RectTransform;
            if (had != null) had.gameObject.SetActive(more);
            if (!more) return;
            float height = RowsShown * cell.y + grid.spacing.y - 24f;
            bar = had;
            if (bar == null)
            {
                bar = Strip("PcRowsBar", parent, new Color(0.62f, 0.68f, 0.78f, 0.45f));
                bar.sizeDelta = new Vector2(BarWidth, height);
                Strip("Thumb", bar, new Color32(0x4A, 0x6F, 0xD0, 0xFF)).pivot = new Vector2(0.5f, 1f);
            }
            thumb = (RectTransform)bar.GetChild(0);
            thumb.sizeDelta = new Vector2(BarWidth, height * RowsShown / rowCount);
            var r = itemRoot.rect;
            bar.position = itemRoot.TransformPoint(r.xMin + BarX, r.yMax - (RowsShown * cell.y + grid.spacing.y) / 2f, 0f);
            Place();
        }

        static RectTransform Strip(string name, Transform parent, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var i = go.AddComponent<Image>();
            i.color = colour;
            i.raycastTarget = false;
            return (RectTransform)go.transform;
        }

        static void Place()
        {
            rowGrid.padding.top = -Mathf.RoundToInt(shownRow * (rowGrid.cellSize.y + rowGrid.spacing.y));
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)rowGrid.transform);
            float free = bar.rect.height - thumb.rect.height;
            thumb.anchorMin = thumb.anchorMax = new Vector2(0.5f, 1f);
            thumb.anchoredPosition = new Vector2(0f, -free * shownRow / (rowCount - RowsShown));
        }

        /// <summary>Every frame of the X menu (and once before it opens, at once): the selected item's row is moved into the window. The item a
        /// click on the bar asks for, else -1.</summary>
        public static int Show(object menu, int selected, bool atOnce = false)
        {
            if (rowGrid == null) return -1;
            firstRow = Mathf.Clamp(firstRow, selected / Columns - RowsShown + 1, selected / Columns);
            if (shownRow != firstRow)
            {
                shownRow = atOnce ? firstRow : Mathf.MoveTowards(shownRow, firstRow, Time.unscaledDeltaTime * 8f);
                Place();
            }
            PcMouseHover.SetClickHandler(menu, BarClicked);
            int to = jumpTo;
            jumpTo = -1;
            return to;
        }

        static readonly System.Func<Vector2, bool> BarClicked = point =>
        {
            if (rowGrid == null || !PcMouseHover.OverPointGrown(bar, point, 3f, 1f)) return false;
            jumpTo = firstRow == 0 ? (rowCount - 1) * Columns : 0;
            return true;
        };

        // ------------------------------------------------------------------ the icon: a power symbol

        const int N = 120;                  // the menu icons' size (IconImage 120 x 120)
        static Sprite icon, shadow, mpIcon, mpShadow, musicIcon, musicShadow;

        // two notes under one beam
        static float MusicGlyph(float x, float y)
        {
            float a = 0f;
            foreach (var (cx, cy) in new[] { (36f, 31f), (78f, 39f) })
            {
                // the head: an oval, leaning up to the right; the stem from its right side to the beam
                float dx = x - cx, dy = y - cy, u = dx * 0.94f + dy * 0.34f, v = dy * 0.94f - dx * 0.34f;
                float d = Mathf.Sqrt(u * u / (15.5f * 15.5f) + v * v / (11.5f * 11.5f));
                a = Mathf.Max(a, Mathf.Clamp01((1f - d) * 11.5f + 0.5f));
                a = Mathf.Max(a, Mathf.Clamp01(3.5f - Mathf.Abs(x - (cx + 11.5f)) + 0.5f) * Mathf.Clamp01(y - cy + 0.5f) * Mathf.Clamp01(cy + 58f - y + 0.5f));
            }
            // the beam between the stems' tops, rising with the heads
            float top = 89f + (x - 47.5f) * 8f / 42f;
            return Mathf.Max(a, Mathf.Clamp01(x - 44f + 0.5f) * Mathf.Clamp01(93f - x + 0.5f) * Mathf.Clamp01(top - y + 0.5f) * Mathf.Clamp01(y - (top - 15f) + 0.5f));
        }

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
