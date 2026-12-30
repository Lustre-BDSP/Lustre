#if !SWITCH
// PC platform layer: the start menu's Characters tab: who wears each of the protagonists' outfits (PcCharacters; Dechibified Platinum's Character Replacement App, in the player). NOT shipped code.
//   left: the outfits, each with who wears it; right: that one as a turning model (PcCharacterPreview), beside it the characters of a pack by their portraits (the packs' own icons, or the outfits
//   themselves). It takes effect when the game starts again: Start does that.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcStartScreen
    {
        static readonly Rect Stage = new Rect(461f, 61f, 258f, 452f);
        int outfit, pack;                                   // (pack: 0 the outfits, 1.. a pack)
        readonly Lines faces = new Lines { Prefix = "c ", Columns = 4, Rows = 3, Area = Window, Bar = new Rect(1234f, 128f, 7f, 376f) };
        RawImage model;
        GroundShadow shadow;
        string modelOf, wordsOf;

        List<PcCharacters.Outfit> outfits;
        List<PcCharacters.Outfit> Outfits => outfits ??= PcCharacters.Outfits();

        // who is chosen from: (id, name, portrait's file or null)
        List<(string id, string name, string face)> Cast()
        {
            var l = new List<(string, string, string)>();
            var packs = PcCharacters.Packs();
            if (pack == 0 || pack > packs.Count) foreach (var o in Outfits) l.Add((o.Field, PcCharacters.Called(o), null));
            else foreach (var c in packs[pack - 1].Chars) l.Add((c.Id, c.Name, c.Icon("tex_b", 0) ?? c.Icon("tex", 0)));
            return l;
        }

        string NameOf(string who)
        {
            var o = Outfits.Find(x => string.Equals(x.Field, who, StringComparison.OrdinalIgnoreCase));
            return o != null ? PcCharacters.Called(o) : PcCharacters.NameOf(who);
        }

        static string FaceOf(string who)
        {
            var c = who != null && who.IndexOf('/') >= 0 ? PcCharacters.FindPackChar(who) : null;
            return c == null ? null : c.Icon("tex_b", 0) ?? c.Icon("tex", 0);
        }

        void CharactersPage()
        {
            const float High = 33f;
            outfit = Mathf.Clamp(outfit, 0, Math.Max(0, Outfits.Count - 1));
            LeftList(Outfits.Count, 17);
            foreach (int i in left.Shown())
            {
                int k = i;
                bool open = i == outfit;
                var o = Outfits[i];
                string who = PcCharacters.In(o.Field);
                bool other = !string.Equals(who, o.Field, StringComparison.OrdinalIgnoreCase);
                var r = LeftRow(i, open, High);
                Portrait(new Rect(r.x + 7f, r.y + 3f, 27f, 27f), other ? FaceOf(who) : null, 6f);
                string name = other ? NameOf(who) : null;
                float free = other ? Mathf.Clamp(name.Length * 8.4f + 24f, 60f, 170f) : 8f;
                d.Say(new Rect(r.x + 44f, r.y, r.width - 50f - free, r.height), PcCharacters.Called(o), 18.5f, open ? Ink : Look.Ink);
                if (other) d.Pill(new Rect(r.xMax - free - 2f, r.y + 6f, free - 4f, 21f), name, Look.Tile);
                Add(new Spot { Key = left.Prefix + i, At = r, Group = 0, Home = open, Enter = () => { if (outfit != k) { outfit = k; note = null; } }, A = () => Go("c 0"), Says = "Choose" });
            }
            Listed(left);
            if (Outfits.Count == 0) return;
            var slot = Outfits[outfit];
            string now = PcCharacters.In(slot.Field);
            d.Sheet(Window);
            // the stage
            d.Grade(Stage, Round, Hex(0xCFEAF8), Hex(0x9DE4D4), 9f);
            d.Turned(new Rect(Stage.x + 8f, Stage.yMax - 34f, 24f, 24f), Glyph("turn"), new Color(1f, 1f, 1f, 0.95f), 0f);
            var back = d.Turned(new Rect(Stage.xMax - 32f, Stage.yMax - 34f, 24f, 24f), Glyph("turn"), new Color(1f, 1f, 1f, 0.95f), 0f);
            back.transform.localScale = new Vector3(-1f, 1f, 1f);
            // whom to choose from
            var packs = PcCharacters.Packs();
            pack = Mathf.Clamp(pack, 0, packs.Count);
            var cast = Cast();
            var bar = new Rect(731f, Bar.y, Bar.xMax - 731f, Bar.height);
            d.Gold(bar);
            d.Icon("people", bar.x + 13f, bar.y + 10f, 26f, Hex(0x3A2C00));
            Selector(new Rect(bar.x + 48f, bar.y + 6f, bar.width - 110f, 34f), pack == 0 ? W("Outfits") : packs[pack - 1].Name, "pack", by => { pack = (pack + by + packs.Count + 1) % (packs.Count + 1); faces.First = 0; });
            d.Say(new Rect(bar.xMax - 58f, bar.y, 48f, bar.height), cast.Count.ToString(), 17f, Hex(0x6D5400), TMPro.TextAlignmentOptions.MidlineRight);
            faces.Count = cast.Count;
            faces.Clamp();
            foreach (int i in faces.Shown())
            {
                var (id, name, face) = cast[i];
                int at = i - faces.First * 4;
                var r = new Rect(bar.x + at % 4 * 124f, 128f + at / 4 * 127f, 114f, 116f);
                bool worn = string.Equals(id, now, StringComparison.OrdinalIgnoreCase);
                d.Pic(r, Round, Hex(0xB9CBE4), 10f);
                Portrait(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 26f), face, 8f, true);
                d.Pic(new Rect(r.x + 2f, r.yMax - 27f, r.width - 4f, 25f), Round, Color.white, 7f);
                d.Say(new Rect(r.x + 5f, r.yMax - 27f, r.width - 10f, 25f), name, 15.5f, Ink, TMPro.TextAlignmentOptions.Center, false, 0.55f);
                if (worn) d.Tick(r.xMax - 27f, r.y + 5f, 22f, true);
                Add(new Spot { Key = "c " + i, At = r, Group = 1, Home = worn, Says = "Use", A = () => Wear(slot, id) });
            }
            Listed(faces);
            // whom the cursor is on
            string on = Lit(cast) ?? now;
            wordsOf = on;
            bool wears = string.Equals(on, now, StringComparison.OrdinalIgnoreCase), own = string.Equals(on, slot.Field, StringComparison.OrdinalIgnoreCase);
            string called = PcCharacters.Called(slot);
            Strip(NameOf(on), 24f);
            string words = wears && own ? W("\"{0}\" is worn as the game made it.", called) : wears ? W("You are {0} whenever you wear \"{1}\".", NameOf(on), called) : W("Use {0} in place of \"{1}\"?", NameOf(on), called);
            d.Say(new Rect(Box.x + 24f, Box.y + 42f, Box.width - 250f, 50f), note ?? words, 19f, Ink, TMPro.TextAlignmentOptions.TopLeft, true, 0.7f);
            d.Say(new Rect(Box.x + 24f, Box.y + 100f, Box.width - 250f, 24f), W("It shows from the next start of the game on."), 15f, Soft);
            bool tall = PcTarget.Phone;                         // (a finger needs more than a pointer)
            Button(new Rect(Box.xMax - 206f, Box.y + (tall ? 40f : 45f), 184f, tall ? 43f : 36f), W("Back to the original"), "original", MenuLayer.Tone.Light, string.Equals(now, slot.Field, StringComparison.OrdinalIgnoreCase) ? null : () => Wear(slot, slot.Field), null, 17f);
            Button(new Rect(Box.xMax - 206f, Box.y + (tall ? 90f : 91f), 184f, tall ? 43f : 34f), W(asked == "all" ? "Sure?" : "Reset all"), "all", asked == "all" ? MenuLayer.Tone.Red : MenuLayer.Tone.Light, PcCharacters.Any ? () => { if (Sure("all")) PcCharacters.Reset(); } : (Action)null, null, 17f);
        }

        string Lit(List<(string id, string name, string face)> cast) =>
            Cursor != null && Cursor.StartsWith(faces.Prefix, StringComparison.Ordinal) && int.TryParse(Cursor.Substring(faces.Prefix.Length), out int n) && n < cast.Count ? cast[n].id : null;

        // (a character is in one slot at a time: the two slots swap - PcCharacters.Put)
        void Wear(PcCharacters.Outfit slot, string who) { PcCharacters.Put(slot.Field, who); note = null; }

        // ---- the portraits: read one a frame, the last ones kept

        const int FacesKept = 60;
        static readonly Dictionary<string, Sprite> portraits = new Dictionary<string, Sprite>();
        static readonly List<string> portraitsUsed = new List<string>();
        readonly List<string> wanted = new List<string>();

        void Portrait(Rect r, string file, float radius, bool large = false)
        {
            d.Grade(r, Round, large ? Hex(0xE9F1FB) : Hex(0xFFF1E1), large ? Hex(0xCFDEF2) : Hex(0xFFE3C6), radius);
            float side = Mathf.Min(r.width, r.height);
            var at = new Rect(r.center.x - side / 2f, r.yMax - side, side, side);
            if (file != null && portraits.TryGetValue(file, out var s))
            {
                portraitsUsed.Remove(file);
                portraitsUsed.Add(file);
                if (s != null) { d.Pic(at, s, Color.white); return; }
            }
            else if (file != null && !wanted.Contains(file)) wanted.Add(file);
            if (file == null || portraits.ContainsKey(file)) d.Icon("person", at.x + side * 0.2f, at.y + side * 0.2f, side * 0.6f, large ? Hex(0x9DB2CF) : Look.Tile);
        }

        bool ReadPortrait()
        {
            if (wanted.Count == 0) return false;
            string file = wanted[0];
            wanted.RemoveAt(0);
            Sprite s = null;
            try
            {
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = "PcPortrait", wrapMode = TextureWrapMode.Clamp };
                if (t.LoadImage(File.ReadAllBytes(file), true)) s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                else UnityEngine.Object.Destroy(t);
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[PcStartMenu] portrait " + file + ": " + e.Message); }
            portraits[file] = s;
            portraitsUsed.Add(file);
            while (portraitsUsed.Count > FacesKept)
            {
                if (portraits.TryGetValue(portraitsUsed[0], out var old) && old != null) { UnityEngine.Object.Destroy(old.texture); UnityEngine.Object.Destroy(old); }
                portraits.Remove(portraitsUsed[0]);
                portraitsUsed.RemoveAt(0);
            }
            return true;
        }

        // ---- the model

        bool turning;
        bool wasPressed;
        float turnFrom;

        void ShowModel(string who)
        {
            if (model == null)
            {
                // (the picture is 2 : 3, from the stage's top over its lower edge; its sides beyond the stage are left out)
                const float High = 466f, Wide = High * 2f / 3f;
                float part = (Stage.width - 4f) / Wide;
                var place = new Rect(Stage.x + 2f, Stage.y + 2f, Stage.width - 4f, High);
                shadow = Put<GroundShadow>("Shadow", place);
                shadow.color = Hex(0x12454F, 0.62f);
                shadow.Part = part;
                model = Put<RawImage>("Character", place);
                model.uvRect = new Rect((1f - part) / 2f, 0f, part, 1f);
            }
            if (modelOf != who) { modelOf = who; PcCharacterPreview.Show(who); }
            model.texture = PcCharacterPreview.Texture;
            model.enabled = shadow.enabled = model.texture != null;
            shadow.SetVerticesDirty();                              // (it turns with the model)
        }

        T Put<T>(string name, Rect at) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(Root, false);
            var r = (RectTransform)go.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
            r.sizeDelta = at.size;
            r.anchoredPosition = new Vector2(at.x, -at.y);
            var g = go.AddComponent<T>();
            g.raycastTarget = false;
            return g;
        }

        // the soft shadow on the ground the model stands on, in the picture's own perspective
        sealed class GroundShadow : Graphic
        {
            public float Part = 1f;                                 // how much of the picture's width is shown
            const int Rings = 8, Around = 32;

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                if (PcCharacterPreview.Texture == null) return;
                var r = rectTransform.rect;
                for (int i = 0; i <= Rings; i++)
                    for (int k = 0; k < Around; k++)
                    {
                        float far = (float)i / Rings, a = k * Mathf.PI * 2f / Around, edge = Mathf.Clamp01((far - 0.15f) / 0.85f), dark = 1f - edge * edge * (3f - 2f * edge);
                        var p = PcCharacterPreview.OnGround(Mathf.Cos(a) * far, Mathf.Sin(a) * far);
                        var c = color;
                        c.a *= dark;
                        vh.AddVert(new Vector3(r.x + Mathf.Clamp01((p.x - 0.5f) / Part + 0.5f) * r.width, r.y + p.y * r.height), c, Vector2.zero);
                    }
                for (int i = 0; i < Rings; i++)
                    for (int k = 0; k < Around; k++)
                    {
                        int a = i * Around + k, b = i * Around + (k + 1) % Around;
                        vh.AddTriangle(a, a + Around, b + Around);
                        vh.AddTriangle(a, b + Around, b);
                    }
            }
        }

        void HideModel()
        {
            if (model == null) return;
            PcCharacterPreview.Hide();
            UnityEngine.Object.Destroy(model.gameObject);
            UnityEngine.Object.Destroy(shadow.gameObject);
            model = null;
            modelOf = null;
        }

        protected override void Y()
        {
            if (Here_ == Part.Characters) { Se(AK.EVENTS.UI_COMMON_SELECT); PcCharacterPreview.AutoTurn = !PcCharacterPreview.AutoTurn; }
            else if (Here_ == Part.Options) NextGame();
        }

        protected override bool Turns(Vector2 p) => Here_ == Part.Characters && Stage.Contains(p);

        bool CharactersFrame()
        {
            if (Outfits.Count == 0) return false;
            string who = Lit(Cast()) ?? PcCharacters.In(Outfits[outfit].Field);
            ShowModel(who);
            if (ReadPortrait() || who != wordsOf) Draw();
            // turned by hand: the right stick, or a drag with the mouse or a finger
            float stick = GameController.analogStickR.x;
            if (Mathf.Abs(stick) > 0.05f) PcCharacterPreview.Turn(-stick * 180f * Time.unscaledDeltaTime);
            bool down = PcMouseUi.Enabled && PcMouseUi.Left, pressed = down && !wasPressed;
            wasPressed = down;
            if (!down) { turning = false; return false; }
            if (!OnPage(PcMouseUi.Position, out var p)) return turning;
            if (pressed && Stage.Contains(p)) { turning = true; turnFrom = p.x; }
            if (!turning) return false;
            // (the stage's width a half turn; the camera faces the model, so right on the screen is its -x)
            PcCharacterPreview.Turn(-(p.x - turnFrom) / Stage.width * 180f);
            turnFrom = p.x;
            return true;
        }
    }
}
#endif
