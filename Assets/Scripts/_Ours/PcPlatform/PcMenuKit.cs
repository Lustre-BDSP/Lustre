#if !SWITCH
// PC platform layer: the pieces Lustre's own menus are drawn from (PcMenuScreen). NOT shipped code.
// Everything here is drawn by the player itself - frames, buttons, symbols (PcMenuGlyphs), the games' two-coloured squares, the record - in the look of the game's own windows. The game's
// pieces that go with them (its sky, font, red selection frame, key bar, arrows, the orange tick) come from the player's own game data while it runs.
using System;
using System.Collections.Generic;
using Dpr.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    /// <summary>A picture's colour from one edge to the other (over its own colour).</summary>
    public sealed class PcMenuGradient : BaseMeshEffect
    {
        Color from = Color.white, to = Color.white;
        bool across;

        public void Set(Color a, Color b, bool leftToRight)
        {
            if (from == a && to == b && across == leftToRight) return;
            from = a; to = b; across = leftToRight;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;
            var r = graphic.rectTransform.rect;
            var v = default(UIVertex);
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                float t = across ? Mathf.InverseLerp(r.xMin, r.xMax, v.position.x) : Mathf.InverseLerp(r.yMax, r.yMin, v.position.y);
                v.color = (Color)v.color * Color.Lerp(from, to, t);
                vh.SetUIVertex(v, i);
            }
        }
    }

    public static class PcMenuKit
    {
        public static Color Hex(uint rgb, float a = 1f) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);

        // ------------------------------------------------------------------ shapes, white, made once

        const int Corner = 40, Size = 96;                   // (a rounded rectangle's picture: its corners' radius, its side)
        static readonly Dictionary<string, Sprite> made = new Dictionary<string, Sprite>();

        // (a menu's pictures are the player's own objects: gone with a scene's clean-up, they are made again)
        static Sprite Make(string name, int w, int h, Func<float, float, Color> at, Vector4 border = default)
        {
            if (made.TryGetValue(name, out var s) && s != null && s.texture != null) return s;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "PcMenu " + name, hideFlags = HideFlags.DontUnloadUnusedAsset };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) px[y * w + x] = at(x + 0.5f, y + 0.5f);
            t.SetPixels32(px);
            t.Apply(false, true);
            s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            s.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return made[name] = s;
        }

        static Color White(float a) => new Color(1f, 1f, 1f, Mathf.Clamp01(a));

        // how far inside a rounded rectangle a point is (its edge 0)
        static float Inside(float x, float y, float w, float h, float r)
        {
            float qx = Mathf.Abs(x - w / 2f) - (w / 2f - r), qy = Mathf.Abs(y - h / 2f) - (h / 2f - r);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return r - outside - Mathf.Min(Mathf.Max(qx, qy), 0f);
        }

        static Vector4 Edges(float n) => new Vector4(n, n, n, n);

        /// <summary>A rounded rectangle; its radius on the screen is set with Radius.</summary>
        public static Sprite Round => Make("round", Size, Size, (x, y) => White(Inside(x, y, Size, Size, Corner) + 0.5f), Edges(Corner + 2));

        /// <summary>Rounded at its top corners only.</summary>
        public static Sprite Top => Make("top", Size, Size, (x, y) => White(Inside(x, y + Size / 2f, Size, Size * 1.5f, Corner) + 0.5f), new Vector4(Corner + 2, 2, Corner + 2, Corner + 2));

        /// <summary>A rounded rectangle's soft shadow: its edge a third of the way in.</summary>
        public static Sprite Soft => Make("soft", Size, Size, (x, y) => { float t = Mathf.Clamp01(Inside(x, y, Size, Size, Corner) / 28f); return White(t * t * (3f - 2f * t)); }, Edges(Corner + 2));

        /// <summary>Only the edge of a rounded rectangle, `part` of its radius thick.</summary>
        public static Sprite Ring(float part)
        {
            float thick = Corner * part;
            return Make("ring " + part.ToString("0.00"), Size, Size, (x, y) => { float d = Inside(x, y, Size, Size, Corner); return White(Mathf.Min(d + 0.5f, thick - d + 0.5f)); }, Edges(Corner + 2));
        }

        /// <summary>What a sliced shape's corners come to on the screen.</summary>
        public static void Radius(Image i, float radius) => i.pixelsPerUnitMultiplier = Corner / Mathf.Max(1f, radius);

        public static Sprite Disc => Make("disc", 96, 96, (x, y) => White(48f - new Vector2(x - 48f, y - 48f).magnitude + 0.5f));

        public static Sprite Circle => Make("circle", 96, 96, (x, y) => { float d = 47f - new Vector2(x - 48f, y - 48f).magnitude; return White(Mathf.Min(d + 0.5f, 9f - d + 0.5f)); });

        // the lower right half of a rounded square, for a game's second colour
        static Sprite Half => Make("half", Size, Size, (x, y) => White(Mathf.Min(Inside(x, y, Size, Size, 18f) + 0.5f, (x - y) * 0.7071f + 0.5f)));
        static Sprite Square => Make("square", Size, Size, (x, y) => White(Inside(x, y, Size, Size, 18f) + 0.5f));
        static Sprite SquareEdge => Make("square edge", Size, Size, (x, y) => { float d = Inside(x, y, Size, Size, 18f); return White(Mathf.Min(d + 0.5f, 5f - d + 0.5f)); });
        static Sprite DiscHalf => Make("disc half", Size, Size, (x, y) => White(Mathf.Min(48f - new Vector2(x - 48f, y - 48f).magnitude + 0.5f, (x - y) * 0.7071f + 0.5f)));

        /// <summary>A record: its grooves and the light on them.</summary>
        public static Sprite Record => Make("record", 256, 256, (x, y) =>
        {
            var p = new Vector2(x - 128f, y - 128f);
            float r = p.magnitude, groove = r > 52f && r < 122f ? 0.5f + 0.5f * Mathf.Sin(r * 1.35f) : 0f;
            float angle = Mathf.Repeat(Mathf.Atan2(p.y, p.x) / Mathf.PI + 0.7f, 1f), light = Mathf.Max(0f, 1f - Mathf.Abs(angle - 0.5f) * 9f);
            var c = Color.Lerp(new Color(0.145f, 0.157f, 0.18f), new Color(0.2f, 0.216f, 0.247f), groove);
            c = Color.Lerp(c, Color.white, light * 0.26f);
            c.a = Mathf.Clamp01(127f - r + 0.5f);
            return c;
        });

        /// <summary>The header's fine blue lines (repeated).</summary>
        public static Sprite Lines
        {
            get
            {
                var s = Make("lines", 4, 8, (x, y) => (int)y % 4 < 2 ? Hex(0x5594DD) : Hex(0x5B9BE3));
                s.texture.wrapMode = TextureWrapMode.Repeat;
                return s;
            }
        }

        // ------------------------------------------------------------------ symbols

        const int GlyphSide = 128, Fine = 4;

        /// <summary>One of our own symbols, filled from its outline (an inner outline is a hole).</summary>
        public static Sprite Glyph(string name)
        {
            if (made.TryGetValue("glyph " + name, out var s) && s != null && s.texture != null) return s;
            if (!PcMenuGlyphs.Shapes.TryGetValue(name, out string text)) return null;
            var lines = new List<(Vector2 a, Vector2 b)>();
            foreach (string shape in text.Split(';'))
            {
                var ps = new List<Vector2>();
                foreach (string p in shape.Split(' ')) { int c = p.IndexOf(','); ps.Add(new Vector2(int.Parse(p.Substring(0, c)), int.Parse(p.Substring(c + 1))) * (GlyphSide / 240f)); }
                for (int i = 0; i < ps.Count; i++) lines.Add((ps[i], ps[(i + 1) % ps.Count]));
            }
            var cover = new float[GlyphSide * GlyphSide];
            var cuts = new List<float>();
            for (int row = 0; row < GlyphSide * Fine; row++)
            {
                float y = (row + 0.5f) / Fine;
                cuts.Clear();
                foreach (var (a, b) in lines) if (a.y <= y != b.y <= y) cuts.Add(a.x + (y - a.y) / (b.y - a.y) * (b.x - a.x));
                cuts.Sort();
                int at = row / Fine * GlyphSide;
                for (int i = 0; i + 1 < cuts.Count; i += 2)
                    for (int x = Mathf.Max(0, (int)cuts[i]); x < GlyphSide && x < cuts[i + 1]; x++)
                        cover[at + x] += Mathf.Clamp01(Mathf.Min(cuts[i + 1], x + 1) - Mathf.Max(cuts[i], x)) / Fine;
            }
            return Make("glyph " + name, GlyphSide, GlyphSide, (x, y) => White(cover[(GlyphSide - 1 - (int)y) * GlyphSide + (int)x]));
        }

        /// <summary>One of the game's own pictures, or null where it has none of that name.</summary>
        public static Sprite Game(SpriteAtlasID atlas, string name)
        {
            string key = "game " + name;
            if (made.TryGetValue(key, out var s) && s != null) return s;
            try { s = UIManager.Instance != null ? UIManager.Instance.GetAtlasSprite(atlas, name) : null; }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[PcMenuKit] no picture " + name + ": " + e.Message); s = null; }
            if (s != null) made[key] = s;
            return s;
        }

        // ------------------------------------------------------------------ drawing

        /// <summary>What a menu draws in: called in the order things lie over each other, from the start each time; the pictures and texts are used again.</summary>
        public sealed class MenuLayer
        {
            public readonly RectTransform Root;
            readonly float left, top;
            readonly Func<Transform, UIText> newText;
            readonly List<Image> images = new List<Image>();
            readonly List<UIText> texts = new List<UIText>();
            int image, text, order;

            /// <summary>On the 1280 x 720 page, `area` of it (y down); clipped: nothing shows beside it.</summary>
            public MenuLayer(Transform parent, string name, Rect area, Func<Transform, UIText> newText, bool clipped = false)
            {
                this.newText = newText;
                left = area.x; top = area.y;
                var go = new GameObject(name, typeof(RectTransform));
                Root = (RectTransform)go.transform;
                Root.SetParent(parent, false);
                Put(Root, area);
                if (clipped) go.AddComponent<RectMask2D>();
            }

            static void Put(RectTransform t, Rect r)
            {
                t.anchorMin = t.anchorMax = t.pivot = new Vector2(0f, 1f);
                t.anchoredPosition = new Vector2(r.x, -r.y);
                t.sizeDelta = r.size;
            }

            public void Begin() { image = text = order = 0; }

            public void End()
            {
                for (int i = image; i < images.Count; i++) images[i].gameObject.SetActive(false);
                for (int i = text; i < texts.Count; i++) texts[i].gameObject.SetActive(false);
            }

            T Next<T>(T c, Rect r) where T : Component
            {
                var t = (RectTransform)c.transform;
                if (!c.gameObject.activeSelf) c.gameObject.SetActive(true);
                if (t.GetSiblingIndex() != order) t.SetSiblingIndex(order);
                order++;
                Put(t, new Rect(r.x - left, r.y - top, r.width, r.height));
                return c;
            }

            public Image Pic(Rect r, Sprite s, Color c, float radius = 0f)
            {
                if (image == images.Count)
                {
                    var go = new GameObject("Pic", typeof(RectTransform));
                    go.transform.SetParent(Root, false);
                    var made = go.AddComponent<Image>();
                    made.raycastTarget = false;
                    images.Add(made);
                }
                var i = Next(images[image++], r);
                i.transform.localRotation = Quaternion.identity;
                i.transform.localScale = Vector3.one;           // (it may have been a mirrored arrow before)
                i.sprite = s;
                i.color = c;
                i.type = radius > 0f ? Image.Type.Sliced : Image.Type.Simple;
                i.preserveAspect = false;
                if (radius > 0f) Radius(i, radius);
                if (i.TryGetComponent<PcMenuGradient>(out var g)) g.enabled = false;
                return i;
            }

            /// <summary>Turned around its middle.</summary>
            public Image Turned(Rect r, Sprite s, Color c, float degrees)
            {
                var i = Pic(r, s, c);
                var t = i.rectTransform;
                t.pivot = new Vector2(0.5f, 0.5f);
                t.anchoredPosition += new Vector2(r.width / 2f, -r.height / 2f);
                t.localRotation = Quaternion.Euler(0f, 0f, degrees);
                return i;
            }

            public Image Grade(Rect r, Sprite s, Color a, Color b, float radius = 0f, bool across = false)
            {
                var i = Pic(r, s, Color.white, radius);
                if (!i.TryGetComponent<PcMenuGradient>(out var g)) g = i.gameObject.AddComponent<PcMenuGradient>();
                g.enabled = true;
                g.Set(a, b, across);
                return i;
            }

            public Image Icon(string glyph, float x, float y, float side, Color c) => Pic(new Rect(x, y, side, side), Glyph(glyph), c);

            /// <summary>A line (or, with wrap, a paragraph) of text; too long: a little smaller, then "...".</summary>
            public UIText Say(Rect r, string s, float size, Color c, TMPro.TextAlignmentOptions align = TMPro.TextAlignmentOptions.MidlineLeft, bool wrap = false, float least = 0.72f)
            {
                if (text == texts.Count) texts.Add(newText(Root));
                var t = Next(texts[text++], r);
                t.enableAutoSizing = true;
                t.fontSizeMax = size;
                t.fontSizeMin = size * least;
#if UNITY_2023_2_OR_NEWER
                t.textWrappingMode = wrap ? TMPro.TextWrappingModes.Normal : TMPro.TextWrappingModes.NoWrap;
#else
                t.enableWordWrapping = wrap;
#endif
                t.overflowMode = TMPro.TextOverflowModes.Ellipsis;
                t.alignment = align;
                t.color = c;
                t.useMessage = false;
                if (t.text != (s ?? "")) t.text = s ?? "";
                return t;
            }

            // ---- whole pieces

            /// <summary>A window's dark edge with its shadow, and what fills it.</summary>
            public void Frame(Rect r, float radius, Color a, Color b)
            {
                Pic(new Rect(r.x - 6f, r.y - 3f, r.width + 12f, r.height + 14f), Soft, new Color(0.04f, 0.23f, 0.35f, 0.38f), radius + 6f);
                Pic(r, Round, Edge, radius);
                Grade(new Rect(r.x + 5f, r.y + 5f, r.width - 10f, r.height - 10f), Round, a, b, radius - 4f);
            }

            public static readonly Color Edge = Hex(0x4A4D52);

            /// <summary>The white window with its blue sides, as the X menu's.</summary>
            public void Sheet(Rect r)
            {
                Frame(r, 16f, Hex(0xF7F8F9), Hex(0xF7F8F9));
                float x = r.x + 9f, y = r.y + 15f, h = r.height - 30f;
                Grade(new Rect(x, y, 22f, h), null, Hex(0xA9C6EE), Hex(0xF7F8F9), 0f, true);
                Grade(new Rect(r.xMax - 9f - 22f, y, 22f, h), null, Hex(0xF7F8F9), Hex(0xA9C6EE), 0f, true);
                Pic(new Rect(r.x + 6f, r.y + 6f, r.width - 12f, r.height - 12f), Ring(0.25f), Hex(0x8FE6EC), 11f);
            }

            /// <summary>The gold bar over a list.</summary>
            public void Gold(Rect r)
            {
                Pic(new Rect(r.x, r.y + 2f, r.width, r.height), Round, Hex(0xB98F08), 9f);
                Grade(r, Round, Hex(0xF2CD35), Hex(0xE6B813), 9f);
            }

            public enum Tone { Blue, Light, Red, Off }

            /// <summary>A button with a symbol (or none) and its words.</summary>
            public void Button(Rect r, string words, Tone tone, string glyph = null, float size = 18f)
            {
                var (a, b, rim, under, ink) = tone switch
                {
                    Tone.Blue => (Hex(0x6D9AF0), Hex(0x5480E0), Hex(0x9CC0FF, 0.6f), Hex(0x3558B0), Color.white),
                    Tone.Red => (Hex(0xEF7D72), Hex(0xDC5348), Hex(0xFFC0B8, 0.6f), Hex(0xA8372E), Color.white),
                    Tone.Light => (Hex(0xF1F4F7), Hex(0xDDE3EA), Color.white, Hex(0xA9B3BE), Hex(0x33404E)),
                    _ => (Hex(0xE3E7EB), Hex(0xD6DCE2), Hex(0xFFFFFF, 0.5f), Hex(0xC2CAD2), Hex(0x9AA3AD)),
                };
                Pic(new Rect(r.x, r.y + 3f, r.width, r.height), Round, under, 8f);
                Grade(r, Round, a, b, 8f);
                Pic(r, Ring(0.25f), rim, 8f);
                float icon = glyph != null ? size : 0f;
                var t = Say(new Rect(r.x + 8f + (icon > 0f ? icon + 8f : 0f), r.y, r.width - 16f - (icon > 0f ? icon + 8f : 0f), r.height), words, size, ink, TMPro.TextAlignmentOptions.Center, false, 0.6f);
                if (glyph == null) return;
                float wide = Mathf.Min(t.preferredWidth, r.width - 24f - icon), x = r.x + 8f + icon + 8f + (r.width - 24f - icon - wide) / 2f - icon - 8f;
                Icon(glyph, Mathf.Max(r.x + 8f, x), r.y + (r.height - icon) / 2f, icon, ink);
            }

            /// <summary>A small coloured label.</summary>
            public void Pill(Rect r, string words, Color c, float size = 14f)
            {
                Pic(r, Round, c, r.height / 2f);
                Say(new Rect(r.x + 5f, r.y, r.width - 10f, r.height), words, size, Color.white, TMPro.TextAlignmentOptions.Center, false, 0.6f);
            }

            /// <summary>A list row's symbol on its coloured tile.</summary>
            public void Tile(string glyph, float x, float y, float side, Color c)
            {
                Pic(new Rect(x, y, side, side), Round, c, side * 0.24f);
                float g = side * 0.68f;
                Icon(glyph, x + (side - g) / 2f, y + (side - g) / 2f, g, Color.white);
            }

            /// <summary>A game: its two colours and letters on a square (or, on the record, a disc).</summary>
            public void Cover(PcMenuCovers.Cover c, float x, float y, float side, bool round = false)
            {
                var r = new Rect(x, y, side, side);
                Pic(r, round ? Disc : Square, c.A);
                Pic(r, round ? DiscHalf : Half, c.B);
                if (!round) Pic(r, SquareEdge, new Color(1f, 1f, 1f, 0.33f));
                if (c.Letters == null) { float g = side * 0.55f; Icon("note", x + (side - g) / 2f, y + (side - g) / 2f, g, Color.white); return; }
                float size = side * 0.4f;
                var t = new Rect(x + side * 0.06f, y, side * 0.88f, side);
                Say(new Rect(t.x, t.y + 1.2f, t.width, t.height), c.Letters, size, new Color(0f, 0f, 0f, 0.45f), TMPro.TextAlignmentOptions.Center, false, 0.5f);
                Say(t, c.Letters, size, Color.white, TMPro.TextAlignmentOptions.Center, false, 0.5f);
            }

            /// <summary>Chosen (the game's orange tick) or not.</summary>
            public void Tick(float x, float y, float side, bool on)
            {
                var r = new Rect(x, y, side, side);
                if (!on) { Pic(r, Circle, Hex(0xB9C2CC)); return; }
                var own = Game(SpriteAtlasID.COMMON, "bag_ico_clothes_01");
                if (own != null) { Pic(new Rect(x - side * 0.06f, y - side * 0.06f, side * 1.12f, side * 1.12f), own, Color.white).preserveAspect = true; return; }
                Pic(r, Disc, Hex(0xF5A623));
                Icon("check", x + side * 0.2f, y + side * 0.2f, side * 0.6f, Color.white);
            }

            /// <summary>One of the game's blue arrows; faint: there is nothing further that way.</summary>
            public void Arrow(Rect r, bool right, bool faint = false)
            {
                var own = Game(SpriteAtlasID.COMMON, right ? "cmn_ico_arrow_02_R" : "cmn_ico_arrow_02_L");
                var c = new Color(1f, 1f, 1f, faint ? 0.3f : 1f);
                if (own != null) { Pic(r, own, c).preserveAspect = true; return; }
                float side = Mathf.Min(r.width, r.height);
                Turned(new Rect(r.center.x - side / 2f, r.center.y - side / 2f, side, side), Glyph("play"), Hex(0x3F48C8, c.a), right ? 0f : 180f);
            }

            public void Gauge(Rect r, float part, Color a, Color b)
            {
                Pic(r, Round, Hex(0x555B64), r.height / 2f);
                float w = (r.width - 4f) * Mathf.Clamp01(part);
                if (w > r.height - 4f) Grade(new Rect(r.x + 2f, r.y + 2f, w, r.height - 4f), Round, a, b, r.height / 2f - 2f, true);
            }
        }
    }

    /// <summary>The games' squares: two colours of each game's own and letters, no logo and no picture of theirs.</summary>
    public static class PcMenuCovers
    {
        public readonly struct Cover
        {
            public readonly Color A, B;
            public readonly string Letters;                 // (null: a note)
            public Cover(uint a, uint b, string letters) { A = PcMenuKit.Hex(a); B = PcMenuKit.Hex(b); Letters = letters; }
        }

        static readonly Cover Own = new Cover(0xE86A9C, 0xB83A72, null), Mod = new Cover(0x4CAF6D, 0x2E7D4F, "Mod"), All = new Cover(0x5AA9E6, 0x7B5FD0, null);

        static readonly Dictionary<string, Cover> covers = new Dictionary<string, Cover>
        {
            { "dp", new Cover(0x5A93D8, 0xD98BB4, "DP") }, { "platinum", new Cover(0x8D97A5, 0x4D5666, "PT") }, { "hgss", new Cover(0xE2AB2C, 0xB9C2CC, "HG") },
            { "bw", new Cover(0x33363C, 0x9AA1A9, "BW") }, { "b2w2", new Cover(0x2C5A78, 0xB3473F, "B2") }, { "xy", new Cover(0x2F6FC0, 0xD0433C, "XY") },
            { "oras", new Cover(0xC9372E, 0x2D62B8, "OR") }, { "sm", new Cover(0xEF8F2B, 0x6B4FB0, "SM") }, { "usum", new Cover(0xD9622B, 0x4A3A9A, "US") },
            { "lgpe", new Cover(0xF0C93C, 0xB57A45, "LG") }, { "swsh", new Cover(0x2AA3DC, 0xD43A6D, "SW") },
            { PcMusic.OwnMusic.Id, new Cover(0x5AA9E6, 0xE79AC0, "BD") }, { "pla", new Cover(0x3E7C8C, 0xC9B277, "LA") }, { "sv", new Cover(0xD8372C, 0x7A3FB8, "SV") }, { "plza", new Cover(0x2FA36B, 0x2B4C8C, "ZA") },
            { "ranger1", new Cover(0xD9483B, 0xF0B33A, "R1") }, { "ranger2", new Cover(0x3D74C9, 0xE0A13A, "R2") }, { "ranger3", new Cover(0x3FA35C, 0xE8D05A, "R3") },
            { "pmdsky", new Cover(0x52A7D9, 0xE9C46A, "MD") }, { "psmd", new Cover(0x7A56B8, 0xF08FB0, "MD") },
        };

        /// <summary>Of a source of music: a game's id, the own files, a mod, null for all together.</summary>
        public static Cover Of(string id) => id == null ? All : id == PcMusic.MusicLibrary.OwnId ? Own : covers.TryGetValue(id, out var c) ? c : Mod;
    }
}
#endif
