#if !SWITCH
// The bar above the move list that shows what the Pokemon may do besides its move (MegaUi): the sign of R, the name of what is chosen, and a
// symbol for each option. Our own (2026-12-25). It is made at run time from the list's own graphics - the frame of a Normal move, dark while
// nothing is chosen, light like a move when something is - and the symbols come from the player's games (the National Dex import,
// NatDex/icons/gimmick_*.png); without them the word stands alone. It hangs on the list, so it fades in and out with it.
using System.Collections.Generic;
using Dpr.Battle.View.UI;
using PcPlatform;
using UnityEngine;
using UnityEngine.UI;

namespace Mega
{
    internal sealed class GimmickBar
    {
        // ---- the arrangement, in the list's units (1280 x 720; a move is 418 x 76)
        const float Above = 4f;                         // the gap over the topmost move
        const float KeyCentre = 39f, KeySize = 44f, KeyLift = 1f;       // where a move has the sign of its type
        const float TextLeft = 81f, TextGap = 8f, TextMin = 13f;
        const float IconsRight = 14f, Cell = 54f;       // a symbol's place: as wide as a finger needs, over the bar's whole height
        const float IconSize = 40f, ChosenSize = 46f, RingSize = 56f;
        const float InfoGap = 4f;                       // under the "Move Info" box, when four moves leave the bar only its place
        static readonly Color Dark = new Color(0.27f, 0.27f, 0.30f, 0.86f), DarkHover = new Color(0.42f, 0.42f, 0.46f, 0.92f);
        static readonly Color Light = Color.white, LightHover = new Color(1f, 0.97f, 0.88f, 1f);
        static readonly Color Cap = new Color(0.545f, 0.545f, 0.545f, 1f);              // the frame's own grey round the type's sign
        static readonly Color Unlit = new Color(1f, 1f, 1f, 0.55f), Hovered = new Color(1f, 1f, 1f, 0.95f);
        static readonly Color Words = new Color(1f, 1f, 1f, 0.95f), WordsDim = new Color(1f, 1f, 1f, 0.45f);

        sealed class Symbol { public RectTransform cell; public Image icon, ring; public Sprite on, off; }

        readonly BUIWazaList list;
        readonly RectTransform root;
        readonly Image frame, cap;
        readonly TMPro.TextMeshProUGUI text;
        readonly List<Symbol> symbols = new List<Symbol>();
        int shown;
        Color dark;                                     // the text's colour on a light bar: the moves' own
        float infoY = float.NaN;                        // where the game has its "Move Info" box

        internal bool Alive(BUIWazaList of) => root != null && list == of;
        internal bool Visible => root != null && root.gameObject.activeInHierarchy;

        internal static GimmickBar Make(BUIWazaList list)
        {
            var buttons = list._wazaButtons;
            return buttons == null || buttons.Length == 0 || buttons[0] == null || buttons[0]._text == null
                || list._wazaTypeSprites == null || list._wazaTypeSprites.Length == 0 ? null : new GimmickBar(list, buttons[0]);
        }

        GimmickBar(BUIWazaList list, BUIWazaButton move)
        {
            this.list = list;
            var box = (RectTransform)move.transform;
            root = Child("LustreGimmickBar", box.parent);
            root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;          // (the moves' column would make room for it)
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, 0f);
            root.sizeDelta = box.rect.size;
            frame = root.gameObject.AddComponent<Image>();
            frame.sprite = list._wazaTypeSprites[0];
            frame.type = Image.Type.Sliced;
            frame.pixelsPerUnitMultiplier = move._backgroundImage != null ? move._backgroundImage.pixelsPerUnitMultiplier : 1f;
            frame.raycastTarget = false;

            cap = Picture("Cap", root, Disc, 46f);
            Put(cap.rectTransform, 0f, KeyCentre, KeyLift);
            // (a box of its own round the sign: a click on it is R itself, PcMouseHover.KeyguideAt, which also takes a sign's small group)
            var keyBox = Child("Key", root);
            keyBox.sizeDelta = new Vector2(KeySize, KeySize);
            Put(keyBox, 0f, KeyCentre, KeyLift);
            var key = Picture("Sign", keyBox, null, KeySize);
            key.sprite = global::Dpr.UI.UIManager.Instance != null
                ? global::Dpr.UI.UIManager.Instance.GetAtlasSprite(global::SpriteAtlasID.SHAREDUI, "cmn_ico_txt_keyguide_01_05") : null;
            key.enabled = key.sprite != null;           // (PcButtonPrompts puts the sign of the device in use there)

            var line = Child("Text", root);
            line.anchorMin = Vector2.zero;
            line.anchorMax = Vector2.one;
            text = line.gameObject.AddComponent<TMPro.TextMeshProUGUI>();
            text.font = move._text.font;
            text.fontSharedMaterial = move._text.fontSharedMaterial;
            text.fontSizeMax = move._text.fontSize;
            text.fontSizeMin = TextMin;
            text.enableAutoSizing = true;
            text.alignment = TMPro.TextAlignmentOptions.Left;
            text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            text.overflowMode = TMPro.TextOverflowModes.Ellipsis;
            text.richText = false;
            text.raycastTarget = false;
            dark = list._wazaTextColor;
        }

        /// <summary>The options of the Pokemon whose list opens. A symbol's pictures are read once and kept (NatDexIcons).</summary>
        internal void Open(IReadOnlyList<string> pictures)
        {
            shown = 0;
            foreach (string name in pictures)
            {
                var on = Load(name, out var off);
                if (shown == symbols.Count) symbols.Add(MakeSymbol());
                var s = symbols[shown++];
                s.on = on;
                s.off = off;
                s.icon.enabled = on != null;
            }
            // (no picture at all: the word has the whole bar)
            bool any = false;
            for (int i = 0; i < shown; i++) any |= symbols[i].on != null;
            for (int i = 0; i < symbols.Count; i++)
            {
                bool there = any && i < shown;
                symbols[i].cell.gameObject.SetActive(there);
                if (there) Put(symbols[i].cell, 1f, -(IconsRight + Cell * (shown - i - 0.5f)), KeyLift);
            }
            if (!any) shown = 0;
            text.rectTransform.offsetMin = new Vector2(TextLeft, 4f);
            text.rectTransform.offsetMax = new Vector2(-(IconsRight + Cell * shown + TextGap), 0f);
            Place();
            root.gameObject.SetActive(true);
        }

        internal void Close()
        {
            if (root != null) root.gameObject.SetActive(false);
            Info(0f);
        }

        /// <summary>The bar as it is now: the word, the chosen option (-1: none), whether the move under the cursor can take it, the pointer on
        /// the bar and on which symbol (-1: none).</summary>
        internal void Show(string word, int chosen, bool possible, bool hover, int hovered)
        {
            bool lit = chosen >= 0;
            var tint = lit ? hover ? LightHover : Light : hover ? DarkHover : Dark;
            if (lit && !possible) tint = Color.Lerp(tint, Dark, 0.45f);
            frame.color = tint;
            // (whole, over the Normal type's sign; where the frame lets the battle through, a little lighter than its grey)
            float through = (1f - tint.a) * 0.5f;
            cap.color = Cap * new Color(tint.r, tint.g, tint.b, 1f) + new Color(through, through, through, 0f);
            if (text.text != word)
            {
                var fonts = global::Dpr.Message.FontManager.Instance;
                if (fonts != null) fonts.GetFontAssetInfo()?.AddCharacters(word);
                text.text = word;
            }
            text.color = lit ? new Color(dark.r, dark.g, dark.b, possible ? 1f : 0.55f) : possible ? Words : WordsDim;
            for (int i = 0; i < shown; i++)
            {
                var s = symbols[i];
                bool on = i == chosen;
                // (the games' unlit symbols are white, for a dark place: on the light bar the coloured one, dimmed)
                bool dimmed = lit || s.off == null;
                s.icon.sprite = on || dimmed ? s.on : s.off;
                s.icon.color = on ? possible ? Color.white : Unlit : i == hovered ? Hovered : dimmed ? Unlit : new Color(1f, 1f, 1f, 0.8f);
                float size = on ? ChosenSize : IconSize;
                s.icon.rectTransform.sizeDelta = new Vector2(size, size);
                s.ring.enabled = on;
            }
        }

        internal bool Over(Vector2 point) => Visible && PcMouseHover.OverPoint(root, point);

        /// <summary>The symbol at a point, -1: none.</summary>
        internal int SymbolAt(Vector2 point)
        {
            for (int i = 0; i < shown; i++)
                if (PcMouseHover.OverPoint(symbols[i].cell, point)) return i;
            return -1;
        }

        /// <summary>For tests: the middle of the bar's word (-1) or of a symbol on the screen.</summary>
        internal Vector2 Centre(int symbol) => PcMouseHover.CentreOf(symbol >= 0 && symbol < shown ? symbols[symbol].cell : (Component)text);

        // over the topmost move, whose column grows from the bottom; four moves reach up to the "Move Info" box, which then stands on the bar
        void Place()
        {
            var group = root.parent.GetComponent<VerticalLayoutGroup>();
            float y = group != null ? group.padding.bottom : 0f;
            foreach (var move in list._wazaButtons)
                if (move != null && move.gameObject.activeSelf)
                    y += ((RectTransform)move.transform).rect.height + (group != null ? group.spacing : 0f);
            root.anchoredPosition = new Vector2(0f, y + Above);
            Info(y + Above + root.rect.height + InfoGap);
        }

        void Info(float over)
        {
            if (list == null || list._wazaDescriptionButton == null) return;
            var box = (RectTransform)list._wazaDescriptionButton.transform;
            var at = box.anchoredPosition;
            if (float.IsNaN(infoY)) infoY = at.y;
            float y = Mathf.Max(infoY, over + box.rect.height * box.pivot.y);
            if (Mathf.Approximately(at.y, y)) return;
            box.anchoredPosition = new Vector2(at.x, y);
            // (touch: the hint in its place, PcTouchControls.MakeHint, made where the box stood)
            var hint = box.parent.Find("PcHoldHint");
            if (hint != null)
            {
                var p = hint.localPosition;
                hint.localPosition = new Vector3(p.x, box.localPosition.y + (0.5f - box.pivot.y) * box.rect.height, p.z);
            }
        }

        // ---- the parts

        Symbol MakeSymbol()
        {
            var cell = Child("Symbol", root);
            cell.sizeDelta = new Vector2(Cell, root.rect.height);
            var s = new Symbol { cell = cell, ring = Picture("Ring", cell, Ring, RingSize), icon = Picture("Icon", cell, null, IconSize) };
            s.icon.preserveAspect = true;
            return s;
        }

        static RectTransform Child(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        static Image Picture(string name, RectTransform parent, Sprite sprite, float size)
        {
            var rt = Child(name, parent);
            rt.sizeDelta = new Vector2(size, size);
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        // by its centre, from the bar's left (0) or right (1) end
        static void Put(RectTransform rt, float side, float x, float y)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(side, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
        }

        // "tera_type_09|tera": the first there is ("item:779": the item's own picture), with its unlit picture when the game has one
        static Sprite Load(string names, out Sprite off)
        {
            foreach (string name in names.Split('|'))
            {
                Sprite on = null;
                off = null;
                if (name.StartsWith("item:"))           // (as the Bag shows it: it answers at once)
                    global::Dpr.Item.ItemInfo.LoadItemIcon(int.Parse(name.Substring(5)), sprite => on = sprite);
                else
                {
                    on = global::NatDexIcons.Get("gimmick_" + name);
                    off = name == "ultra" ? null : global::NatDexIcons.Get("gimmick_" + name + "_off");  // (that one is black: nothing to see on the dark bar)
                }
                if (on == null) continue;
                return on;
            }
            off = null;
            return null;
        }

        static Sprite s_disc, s_ring;
        static Sprite Disc => s_disc != null ? s_disc : s_disc = Draw("LustreDisc", d => new Color(1f, 1f, 1f, Mathf.Clamp01(63f - d)));
        // a light ring with a thin dark edge on both sides, so that it shows on the dark bar and on the light one
        static Sprite Ring => s_ring != null ? s_ring : s_ring = Draw("LustreRing", d =>
        {
            float band = 4.5f - Mathf.Abs(d - 57f), edge = 6.5f - Mathf.Abs(d - 57f);
            var c = Color.Lerp(new Color(0.25f, 0.22f, 0.12f), new Color(1f, 0.93f, 0.62f), Mathf.Clamp01(band));
            c.a = Mathf.Clamp01(edge);
            return c;
        });

        static Sprite Draw(string name, System.Func<float, Color> at)
        {
            const int n = 128;
            var pixels = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    pixels[y * n + x] = at(new Vector2(x - 63.5f, y - 63.5f).magnitude);
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixels(pixels);
            tex.Apply(true, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
#endif
