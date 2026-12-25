#if !SWITCH
// PC platform layer: button prompts that follow the device in use - Switch, Xbox, PlayStation or keyboard.
// The default is the original: the Switch's letters.
//
// The game's key guides ("A Confirm  B Back") and the screens that draw their own key icons always show the Switch's letters: the
// SharedUI icons cmn_ico_txt_keyguide_01_01..08 (A B X Y R + L RS), the battle's X / Y plates (btl_pl_ico_keyguide_01_01/02), the
// box's X / Y (box_ico_txt_box_subkey_01_02/01), the Grand Underground's L (GMS_ico_keyguide_l) and the field tips' B
// (fld_key_tips_01). Options > Controls > Button Prompts (settings.ini button_prompts=switch|auto|xbox|playstation|keyboard):
//   Switch       the game's own icons (default); a button bound to another pad control (Options > Controller Buttons) shows that one
//   Auto         follows the last input: a key or a mouse button -> keyboard, a pad -> its kind (SDL / XInput: Xbox, PlayStation,
//                Nintendo; a pad that does not say: Xbox), touch -> the game's own icons (tapping a key guide presses it)
//   Xbox / PlayStation / Keyboard   always that
// Every icon shows the control the Switch button is BOUND to (PcBindings): with the default positional pad layout the Switch's A
// (right face button) is Xbox B / PlayStation circle; with "Xbox Labels" it is Xbox A / cross; the keyboard shows the bound key.
//
// The art is ours, drawn here in the game's own icon style (grey #6C6C6C -> #646464 body over a #484848 lip, near-white symbols;
// the box's light circles with blue letters; the battle plates' blue) - no other game's button art. Shapes and symbols (PlayStation's
// cross / circle / square / triangle, shoulders, +, -, menu lines, d-pad) are drawn into textures; letters and key names are text in
// the game's font (TextMeshPro over the icon).
//
// How: an icon is found when its Image is rebuilt (UGUI's graphic rebuild queue, read at Canvas.preWillRenderCanvases - every Image
// is queued when it is enabled or its sprite changes), so a screen's first frame already shows the right icon, with no per-frame
// search. A plain icon gets a sprite of ours with the original's name, size, pivot and border (PcMouseHover still knows it by name);
// a plate keeps its sprite and gets a patch of ours over its button. Style or binding changes re-draw every icon seen.
// PcTest step: prompts <switch|auto|xbox|playstation|keyboard> [device keyboard|xbox|playstation|nintendo|touch].
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    public static class PcButtonPrompts
    {
        // ---- the option --------------------------------------------------------------------------------------------------------

        /// <summary>Options row order: Auto / Switch / Xbox / PlayStation / Keyboard (Switch = the default, the game's own icons).</summary>
        public enum Style { Auto = 0, Switch = 1, Xbox = 2, PlayStation = 3, Keyboard = 4 }
        static readonly string[] StyleKeys = { "auto", "switch", "xbox", "playstation", "keyboard" };

        // what an icon is drawn as now
        enum Kind { Original, Nintendo, Xbox, PlayStation, Keyboard }

        static int style = -1;

        public static Style Current
        {
            get
            {
                if (style < 0)
                {
                    style = (int)Style.Switch;
                    string v = PcSettingsIni.Get("button_prompts");
                    if (!string.IsNullOrEmpty(v))
                    {
                        int i = Array.IndexOf(StyleKeys, v.Trim().ToLowerInvariant());
                        if (i >= 0)
                            style = i;
                        else if (v.Trim().Equals("ps", StringComparison.OrdinalIgnoreCase))
                            style = (int)Style.PlayStation;
                    }
                    if (style != (int)Style.Switch)
                        UnityEngine.Debug.Log("[PcPlatform] button prompts: " + (Style)style + " (settings.ini button_prompts)");
                }
                return (Style)style;
            }
        }

        /// <summary>In effect from the next frame; saved when `save` (Options > Controls).</summary>
        public static void Set(Style s, bool save)
        {
            style = (int)s;
            if (save)
                PcSettingsIni.Set("# button prompts: switch (the game's icons) / auto / xbox / playstation / keyboard (Options > Controls)",
                    "button_prompts=" + StyleKeys[(int)s]);
            UnityEngine.Debug.Log("[PcPlatform] button prompts: " + s + (save ? " (saved)" : ""));
        }

        // ---- the device in use (Auto) ------------------------------------------------------------------------------------------

        enum Device { None, Keyboard, Pad, Touch }
        static Device device;
        static PcPadFamily testFamily;
        static bool testDevice;
        static bool prevKeyboard, prevStick;
        static int prevControls;

        /// <summary>PcHid, every sample of the physical keyboard / pads: a key or pad control newly held makes it the device in use.
        /// `controls`: the pads' controls held (bits), each new one counts even while another stays held; `stick`: a stick pushed
        /// past half.</summary>
        internal static void NoteInput(bool keyboard, int controls, bool stick)
        {
            if (testDevice)
                return;
            if (keyboard && !prevKeyboard)
                device = Device.Keyboard;
            if ((controls & ~prevControls) != 0 || (stick && !prevStick))
                device = Device.Pad;
            prevKeyboard = keyboard;
            prevControls = controls;
            prevStick = stick;
            if (PcMouseButtons.Down(0) || PcMouseButtons.Down(1))
                device = Device.Keyboard;           // (a mouse click: a desktop's keyboard and mouse)
        }

        static PcPadFamily Family
        {
            get
            {
                if (testDevice)
                    return testFamily;
                var f = PcPadRaw.LastFamily;
                if (f == PcPadFamily.Unknown)
                    f = PcSdlPad.ConnectedFamily;
                return f;
            }
        }

        static Kind Effective()
        {
            var s = Current;
            switch (s)
            {
                case Style.Switch: return Kind.Nintendo;
                case Style.Xbox: return Kind.Xbox;
                case Style.PlayStation: return Kind.PlayStation;
                case Style.Keyboard: return Kind.Keyboard;
            }
            // Auto
            if (testDevice ? device == Device.Touch : PcTouchControls.TouchDriven)
                return Kind.Original;                   // (touch: the game's icons; a tap on a key guide presses its button)
            Device d = device;
            if (d == Device.None)
                d = Family != PcPadFamily.Unknown ? Device.Pad : (Application.isMobilePlatform ? Device.Touch : Device.Keyboard);
            switch (d)
            {
                case Device.Keyboard: return Kind.Keyboard;
                case Device.Touch: return Kind.Original;
            }
            switch (Family)
            {
                case PcPadFamily.PlayStation: return Kind.PlayStation;
                case PcPadFamily.Nintendo: return Kind.Nintendo;
                default: return Kind.Xbox;              // (Xbox, and pads that do not say: most PC pads are laid out as one)
            }
        }

        /// <summary>PcTest: a style for this run (not saved) and, for Auto, the device in use.</summary>
        public static string Test(string styleName, string deviceName)
        {
            int i = Array.IndexOf(StyleKeys, (styleName ?? "").ToLowerInvariant());
            if (i < 0)
                return "unknown style " + styleName;
            style = i;
            if (!string.IsNullOrEmpty(deviceName))
            {
                testDevice = true;
                switch (deviceName.ToLowerInvariant())
                {
                    case "keyboard": device = Device.Keyboard; break;
                    case "touch": device = Device.Touch; break;
                    case "xbox": device = Device.Pad; testFamily = PcPadFamily.Xbox; break;
                    case "playstation": case "ps": device = Device.Pad; testFamily = PcPadFamily.PlayStation; break;
                    case "nintendo": case "switch": device = Device.Pad; testFamily = PcPadFamily.Nintendo; break;
                    case "pad": device = Device.Pad; testFamily = PcPadFamily.Unknown; break;
                    default: return "unknown device " + deviceName;
                }
            }
            return "style " + (Style)style + (testDevice ? ", device " + device + (device == Device.Pad ? " " + testFamily : "") : "") + " -> " + Effective();
        }

        // ---- the icons ---------------------------------------------------------------------------------------------------------

        enum Ctx { Dark, Light, Plate, DarkOnPlate, Flat, Teal }

        // a key icon of the game: its sprite name, the Switch button it shows, how it is drawn, the button's region (sprite rect pixels,
        // origin bottom left; for a dark key the lip is its bottom 2 pixels)
        sealed class Target
        {
            public string name;
            public PcAction action;
            public Ctx ctx;
            public Vector2 rectSize;
            public Rect region;
            public bool swap;           // true: the Image gets a sprite of ours; false: a patch of ours over the plate's button
            public Rect patch;          // (patch) the area the patch covers (hides the original button)
        }

        static readonly Dictionary<string, Target> targets = new Dictionary<string, Target>();

        static void AddTarget(string name, PcAction a, Ctx ctx, float w, float h, Rect region, bool swap, Rect patch = default)
        {
            targets[name] = new Target { name = name, action = a, ctx = ctx, rectSize = new Vector2(w, h), region = region, swap = swap, patch = patch };
        }

        static PcButtonPrompts()
        {
            // SharedUI key guides: 32 x 32, a 26 x 28 key (body + lip) in the middle
            var key = Rect.MinMaxRect(3f, 2f, 29f, 30f);
            AddTarget("cmn_ico_txt_keyguide_01_01", PcAction.A, Ctx.Dark, 32f, 32f, key, true);
            AddTarget("cmn_ico_txt_keyguide_01_02", PcAction.B, Ctx.Dark, 32f, 32f, key, true);
            AddTarget("cmn_ico_txt_keyguide_01_03", PcAction.X, Ctx.Dark, 32f, 32f, key, true);
            AddTarget("cmn_ico_txt_keyguide_01_04", PcAction.Y, Ctx.Dark, 32f, 32f, key, true);
            AddTarget("cmn_ico_txt_keyguide_01_05", PcAction.R, Ctx.Dark, 32f, 32f, key, true);
            AddTarget("cmn_ico_txt_keyguide_01_06", PcAction.Plus, Ctx.Dark, 32f, 32f, key, true);
            AddTarget("cmn_ico_txt_keyguide_01_07", PcAction.L, Ctx.Dark, 32f, 32f, key, true);
            AddTarget("cmn_ico_txt_keyguide_01_08", PcAction.RStickPress, Ctx.Dark, 32f, 32f, key, true);
            AddTarget("GMS_ico_keyguide_l", PcAction.L, Ctx.Dark, 32f, 32f, key, true);
            // the box's X / Y: a light 32 x 32 circle in 36 x 36, blue letter
            AddTarget("box_ico_txt_box_subkey_01_02", PcAction.X, Ctx.Light, 36f, 36f, Rect.MinMaxRect(2f, 2f, 34f, 34f), true);
            AddTarget("box_ico_txt_box_subkey_01_01", PcAction.Y, Ctx.Light, 36f, 36f, Rect.MinMaxRect(2f, 2f, 34f, 34f), true);
            // the battle's X / Y plates (59 x 42, sliced, left border 43): the blue square of the letter
            AddTarget("btl_pl_ico_keyguide_01_01", PcAction.X, Ctx.Plate, 59f, 42f, Rect.MinMaxRect(7f, 7f, 37f, 35f), false, Rect.MinMaxRect(7f, 7f, 37f, 35f));
            AddTarget("btl_pl_ico_keyguide_01_02", PcAction.Y, Ctx.Plate, 59f, 42f, Rect.MinMaxRect(7f, 7f, 37f, 35f), false, Rect.MinMaxRect(7f, 7f, 37f, 35f));
            // the field tips' B (92 x 64, sliced left 60 / right 28): a dark key on the light plate
            // the Ball Capsule screen: a flat dark + (54 x 54) and a teal R shoulder (36 x 36)
            AddTarget("cup_ico_subguide_01_01", PcAction.Plus, Ctx.Flat, 54f, 54f, Rect.MinMaxRect(11f, 11f, 43f, 43f), true);
            AddTarget("cup_ico_guide_01_01", PcAction.R, Ctx.Teal, 36f, 36f, Rect.MinMaxRect(5f, 4f, 33f, 32f), true);
            AddTarget("fld_key_tips_01", PcAction.B, Ctx.DarkOnPlate, 92f, 64f, Rect.MinMaxRect(26f, 16f, 54f, 44f), false, Rect.MinMaxRect(24f, 14f, 56f, 46f));
        }

        // what one icon shows: shape + drawn symbol + text
        enum Shape { Circle, ShoulderL, ShoulderR, Keycap, None }
        enum Glyph { None, Cross, Ring, Square, Triangle, Plus, Minus, Menu, View, Create, Stick, DpadUp, DpadDown, DpadLeft, DpadRight }

        struct Look
        {
            public Shape shape;
            public Glyph glyph;
            public string text;
            public string Key => shape + "/" + glyph;
        }

        static readonly PadControl[] DefaultPad = PcBindings.DefaultPad;

        const string Unbound = "-";                     // an action with no key / button (PcBindings.KeyName's "-")

        static bool LookFor(Target t, Kind kind, out Look look)
        {
            look = new Look { shape = Shape.Circle, glyph = Glyph.None };
            var b = PcBindings.Live;
            int a = (int)t.action;
            if (kind == Kind.Keyboard)
            {
                KeyCode k = b.keys[a, 0] != KeyCode.None ? b.keys[a, 0] : b.keys[a, 1];
                if (k == KeyCode.None && PcTouchControls.TouchDriven)
                    return false;                       // (no key, touch: the game's icon - a tap on the guide still presses it)
                look.shape = Shape.Keycap;
                look.text = k == KeyCode.None ? Unbound : KeyText(k);
                return true;
            }
            PadControl c = b.pad[a];
            if (kind == Kind.Nintendo && c == DefaultPad[a])
                return false;                           // (the Switch's own button where it always was: the game's icon)
            if (c == PadControl.None)
            {
                if (PcTouchControls.TouchDriven)
                    return false;
                look.text = Unbound;                    // (no button for it on this device: not the game's icon, which would mislead)
                return true;
            }
            switch (c)
            {
                case PadControl.A: case PadControl.B: case PadControl.X: case PadControl.Y:
                    if (kind == Kind.PlayStation)
                        look.glyph = c == PadControl.A ? Glyph.Cross : c == PadControl.B ? Glyph.Ring : c == PadControl.X ? Glyph.Square : Glyph.Triangle;
                    else if (kind == Kind.Xbox)
                        look.text = c.ToString();
                    else    // Nintendo: south B, east A, west Y, north X
                        look.text = c == PadControl.A ? "B" : c == PadControl.B ? "A" : c == PadControl.X ? "Y" : "X";
                    break;
                case PadControl.LB: case PadControl.LT:
                case PadControl.RB: case PadControl.RT:
                {
                    bool left = c == PadControl.LB || c == PadControl.LT, trigger = c == PadControl.LT || c == PadControl.RT;
                    look.shape = left ? Shape.ShoulderL : Shape.ShoulderR;
                    look.text = kind == Kind.PlayStation ? (left ? "L" : "R") + (trigger ? "2" : "1")
                        : kind == Kind.Xbox ? (left ? "L" : "R") + (trigger ? "T" : "B")
                        : (trigger ? "Z" : "") + (left ? "L" : "R");
                    break;
                }
                case PadControl.Start:
                    look.glyph = kind == Kind.Nintendo ? Glyph.Plus : Glyph.Menu;      // (Xbox Menu, PlayStation Options: three lines)
                    break;
                case PadControl.Back:
                    look.glyph = kind == Kind.Nintendo ? Glyph.Minus : kind == Kind.Xbox ? Glyph.View : Glyph.Create;
                    break;
                case PadControl.LS: case PadControl.RS:
                    look.glyph = Glyph.Stick;
                    look.text = kind == Kind.PlayStation ? (c == PadControl.LS ? "L3" : "R3") : (c == PadControl.LS ? "L" : "R");
                    break;
                case PadControl.DpadUp: look.glyph = Glyph.DpadUp; break;
                case PadControl.DpadDown: look.glyph = Glyph.DpadDown; break;
                case PadControl.DpadLeft: look.glyph = Glyph.DpadLeft; break;
                case PadControl.DpadRight: look.glyph = Glyph.DpadRight; break;
                default: return false;
            }
            return true;
        }

        // the bound key's name on a key cap: short (PcBindings.KeyName), one line
        static string KeyText(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.Space: return "Space";
                case KeyCode.Escape: return "Esc";
                case KeyCode.Mouse0: return "LMB";
                case KeyCode.Mouse1: return "RMB";
                case KeyCode.Mouse2: return "MMB";
                case KeyCode.LeftShift: return "Shift";
                case KeyCode.RightShift: return "RShift";
                case KeyCode.LeftControl: return "Ctrl";
                case KeyCode.RightControl: return "RCtrl";
                case KeyCode.LeftAlt: return "Alt";
                case KeyCode.RightAlt: return "AltGr";
                case KeyCode.UpArrow: return "↑";
                case KeyCode.DownArrow: return "↓";
                case KeyCode.LeftArrow: return "←";
                case KeyCode.RightArrow: return "→";
            }
            string n = PcBindings.KeyName(k);
            return n.StartsWith("Num ") ? "N" + n.Substring(4) : n;
        }

        // ---- the icons seen ----------------------------------------------------------------------------------------------------

        sealed class Entry
        {
            public Image image;
            public Target target;
            public Sprite original;                 // the game's sprite (restored for the Original look)
            public Sprite shown;                    // what this code last put on the Image (ours, or the original)
            public GameObject child;                // our label / patch (child of the Image)
            public Image patch;
            public TMPro.TextMeshProUGUI label;
            public int version = -1;
            public bool active;                     // a look of ours is shown
        }

        static readonly Dictionary<Image, Entry> entries = new Dictionary<Image, Entry>();
        static readonly List<Entry> entryList = new List<Entry>();
        static readonly Dictionary<Sprite, Target> spriteTarget = new Dictionary<Sprite, Target>();   // the game's sprites, by object
        static readonly HashSet<Sprite> notTarget = new HashSet<Sprite>();
        static readonly Dictionary<Sprite, Entry> ours = new Dictionary<Sprite, Entry>();             // our sprites -> (any) entry
        static readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>();
        static readonly Dictionary<Sprite, Sprite> ourOriginal = new Dictionary<Sprite, Sprite>();
        static int version;                         // + 1 when the look of the icons changes (style, device, bindings)
        static Kind lastKind = (Kind)(-1);
        static int bindingHash;
        static bool lastTouch;                      // (touch use: an unbound action shows the game's icon then, '-' otherwise)
        static IList<ICanvasElement> rebuildQueue;
        static bool queueTried;
        static int lastScanFrame = -1000;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            Canvas.preWillRenderCanvases += BeforeCanvases;
        }

        static IList<ICanvasElement> Queue()
        {
            if (!queueTried)
            {
                queueTried = true;
                try
                {
                    var f = typeof(CanvasUpdateRegistry).GetField("m_GraphicRebuildQueue", BindingFlags.NonPublic | BindingFlags.Instance);
                    rebuildQueue = f != null ? f.GetValue(CanvasUpdateRegistry.instance) as IList<ICanvasElement> : null;
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("[PcPlatform] button prompts: no graphic rebuild queue (" + e.Message + ") - searching every 15 frames");
                }
                if (rebuildQueue == null)
                    UnityEngine.Debug.LogWarning("[PcPlatform] button prompts: UGUI's graphic rebuild queue not found - searching every 15 frames");
            }
            return rebuildQueue;
        }

        static readonly List<Image> found = new List<Image>();

        static void BeforeCanvases()
        {
            try
            {
                Kind kind = Effective();
                int bh = BindingHash();
                bool touch = PcTouchControls.TouchDriven;
                bool changed = kind != lastKind || bh != bindingHash || touch != lastTouch;
                if (changed)
                {
                    lastTouch = touch;
                    if (lastKind != (Kind)(-1) || kind != Kind.Original)
                        UnityEngine.Debug.Log("[PcPlatform] button prompts: " + kind + " (style " + Current + ")");
                    lastKind = kind;
                    bindingHash = bh;
                    version++;
                }
                var queue = Queue();
                found.Clear();
                if (queue != null)
                {
                    for (int i = 0; i < queue.Count; i++)
                        if (queue[i] is Image img && img != null)
                            found.Add(img);
                }
                if ((queue == null && Time.frameCount - lastScanFrame >= 15) || (changed && kind != Kind.Original && Time.frameCount - lastScanFrame >= 1))
                {
                    lastScanFrame = Time.frameCount;      // (a change of look: icons not rebuilt since they were last seen are found too)
                    foreach (var img in UnityEngine.Object.FindObjectsByType<Image>(FindObjectsInactive.Exclude))
                        found.Add(img);
                }
                foreach (var img in found)
                    Inspect(img, kind);
                found.Clear();
                // every icon seen: re-drawn on a change; its label / patch shown only while its Image draws
                for (int i = entryList.Count - 1; i >= 0; i--)
                {
                    var e = entryList[i];
                    if (e.image == null)
                    {
                        entryList.RemoveAt(i);
                        continue;
                    }
                    var now = e.image.sprite;
                    if (e.version != version && (now == null || now == e.original || ours.ContainsKey(now)))
                        Apply(e, kind);                 // (not over a sprite the game put there since: Inspect takes it up if it comes back)
                    Follow(e);
                }
                if (entries.Count > entryList.Count + 64)
                {
                    var dead = new List<Image>();
                    foreach (var k in entries.Keys)
                        if (k == null)
                            dead.Add(k);
                    foreach (var k in dead)
                        entries.Remove(k);
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] button prompts: " + e);
            }
        }

        static int BindingHash()
        {
            var b = PcBindings.Live;
            int h = 17;
            for (int a = 0; a < 12; a++)
                h = h * 31 + (int)b.pad[a] * 7 + (int)b.keys[a, 0] * 131 + (int)b.keys[a, 1];
            return h;
        }

        // an Image being rebuilt: a key icon of the game (or one of ours) is tracked and drawn for the current look
        static void Inspect(Image img, Kind kind)
        {
            var sprite = img.sprite;
            if (sprite == null)
                return;
            Entry e;
            if (ours.ContainsKey(sprite))
            {
                if (entries.TryGetValue(img, out e) && e.version != version)
                    Apply(e, kind);
                return;
            }
            if (notTarget.Contains(sprite))
            {
                if (entries.TryGetValue(img, out e) && e.active)
                    Off(e);                              // (the game put another sprite there)
                return;
            }
            if (!spriteTarget.TryGetValue(sprite, out var t))
            {
                string n = sprite.name;
                if (n.EndsWith("(Clone)", StringComparison.Ordinal))
                    n = n.Substring(0, n.Length - 7).TrimEnd();    // (a sprite from a SpriteAtlas: GetSprite hands out named clones)
                if (!targets.TryGetValue(n, out t))
                {
                    notTarget.Add(sprite);
                    if (notTarget.Count > 8192)
                        notTarget.Clear();
                    if (entries.TryGetValue(img, out e) && e.active)
                        Off(e);
                    return;
                }
                spriteTarget[sprite] = t;
            }
            if (!entries.TryGetValue(img, out e))
            {
                e = new Entry { image = img, target = t };
                entries[img] = e;
                entryList.Add(e);
            }
            if (e.original != sprite || e.target != t)
            {
                e.original = sprite;                    // (the game's sprite, set again or another key)
                e.target = t;
                e.version = -1;
            }
            if (e.shown != sprite || e.version != version)
                Apply(e, kind);
        }

        static void Apply(Entry e, Kind kind)
        {
            e.version = version;
            if (kind == Kind.Original || !LookFor(e.target, kind, out var look) || !FontReady())
            {
                if (!FontReady() && kind != Kind.Original)
                    e.version = -1;                     // (no font yet: tried again next frame)
                Off(e);
                return;
            }
            var t = e.target;
            Color textColour = t.ctx == Ctx.Light ? LightSymbol : Symbol;
            if (t.swap)
            {
                var s = OurSprite(e.original, t, look);
                if (e.image.sprite != s)
                    e.image.sprite = s;
                e.shown = s;
                EnsureChild(e, false);
                Place(e.child.GetComponent<RectTransform>(), e.image, t, LabelArea(t, look));
            }
            else
            {
                if (e.image.sprite != e.original)
                    e.image.sprite = e.original;
                e.shown = e.original;
                EnsureChild(e, true);
                e.patch.sprite = PatchSprite(t, look);
                Place(e.child.GetComponent<RectTransform>(), e.image, t, t.patch);
                // the label inside the patch: the key's area within the patch
                var lr = (RectTransform)e.label.transform;
                Rect area = LabelArea(t, look);
                lr.anchorMin = new Vector2((area.xMin - t.patch.xMin) / t.patch.width, (area.yMin - t.patch.yMin) / t.patch.height);
                lr.anchorMax = new Vector2((area.xMax - t.patch.xMin) / t.patch.width, (area.yMax - t.patch.yMin) / t.patch.height);
                lr.offsetMin = lr.offsetMax = Vector2.zero;
            }
            SetLabel(e, look, textColour);
            e.active = true;
            Follow(e);
        }

        static void Off(Entry e)
        {
            e.active = false;
            if (e.image != null && e.original != null && e.image.sprite != e.original && (e.image.sprite == null || ours.ContainsKey(e.image.sprite)))
                e.image.sprite = e.original;
            if (e.image != null)
                e.shown = e.image.sprite;
            if (e.child != null && e.child.activeSelf)
                e.child.SetActive(false);
        }

        // our label / patch draws only while the Image does, with its alpha
        static void Follow(Entry e)
        {
            if (e.child == null)
                return;
            bool on = e.active && e.image.enabled && e.image.sprite == e.shown;
            if (e.child.activeSelf != on)
                e.child.SetActive(on);
            if (!on)
                return;
            float a = e.image.color.a;
            if (e.patch != null && e.patch.color.a != a)
                e.patch.color = new Color(1f, 1f, 1f, a);
            if (e.label != null && e.label.enabled && Mathf.Abs(e.label.alpha - a) > 0.001f)
                e.label.alpha = a;
        }

        // ---- the child: label (and patch) ---------------------------------------------------------------------------------------

        const string ChildName = "PcPrompt";

        static void EnsureChild(Entry e, bool patch)
        {
            if (e.child != null && (e.patch != null) == patch)
                return;
            if (e.child != null)
                UnityEngine.Object.Destroy(e.child);
            var go = new GameObject(ChildName, typeof(RectTransform));
            go.layer = e.image.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(e.image.transform, false);
            rt.SetAsLastSibling();
            go.AddComponent<LayoutElement>().ignoreLayout = true;     // (an Image with a layout group: ours stays out of it)
            Transform labelParent = rt;
            e.patch = null;
            if (patch)
            {
                var img = go.AddComponent<Image>();
                img.raycastTarget = false;
                e.patch = img;
            }
            var lgo = new GameObject("Label", typeof(RectTransform));
            lgo.layer = go.layer;
            var lrt = (RectTransform)lgo.transform;
            lrt.SetParent(labelParent, false);
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = lrt.offsetMax = Vector2.zero;
            var t = lgo.AddComponent<TMPro.TextMeshProUGUI>();
            t.font = font;
            t.fontSharedMaterial = LabelMaterial();
            t.richText = false;
            t.raycastTarget = false;
            t.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            t.overflowMode = TMPro.TextOverflowModes.Overflow;
            t.alignment = TMPro.TextAlignmentOptions.Center;
            t.fontStyle = TMPro.FontStyles.Bold;
            t.enableAutoSizing = true;
            t.margin = Vector4.zero;
            e.label = t;
            e.child = go;
        }

        static void SetLabel(Entry e, Look look, Color colour)
        {
            var t = e.label;
            if (string.IsNullOrEmpty(look.text))
            {
                if (t.enabled)
                    t.enabled = false;
                return;
            }
            if (!t.enabled)
                t.enabled = true;
            if (t.font != font && font != null)
            {
                t.font = font;
                t.fontSharedMaterial = LabelMaterial();
            }
            fontInfo?.AddCharacters(look.text);
            // the key's height in UI units -> the largest size; long key names shrink to fit
            var area = LabelArea(e.target, look);
            float units = area.height / Mathf.Max(1f, PixelsPerUnit(e.image, e.target));
            bool stick = look.glyph == Glyph.Stick;
            t.fontSizeMax = units * (stick ? 0.44f : look.text.Length > 1 ? 0.58f : 0.74f);
            t.fontSizeMin = units * 0.2f;
            t.color = colour;
            t.text = look.text;
        }

        // the part of the region the text sits in: a dark key without its lip; a stick symbol's centre
        static Rect LabelArea(Target t, Look look)
        {
            Rect r = t.region;
            if (t.ctx == Ctx.Dark || t.ctx == Ctx.DarkOnPlate)
                r = Rect.MinMaxRect(r.xMin, r.yMin + Lip, r.xMax, r.yMax);
            if (look.shape == Shape.ShoulderL || look.shape == Shape.ShoulderR)
                r = Rect.MinMaxRect(r.xMin + 1f, r.yMin, r.xMax - 1f, r.yMax - 1f);
            if (look.glyph == Glyph.Stick)
            {
                Vector2 c = r.center;
                float s = Mathf.Min(r.width, r.height) * 0.6f;
                r = new Rect(c.x - s * 0.5f, c.y - s * 0.5f, s, s);
            }
            return r;
        }

        // sprite pixels per UI unit of the Image (a sliced plate keeps its border's pixel size; a simple icon is scaled to its rect)
        static float PixelsPerUnit(Image img, Target t)
        {
            if (img.type == Image.Type.Sliced || img.type == Image.Type.Tiled)
                return Mathf.Max(0.01f, img.pixelsPerUnit * img.pixelsPerUnitMultiplier);
            var size = img.rectTransform.rect.size;
            return Mathf.Max(0.01f, Mathf.Min(t.rectSize.x / Mathf.Max(1f, size.x), t.rectSize.y / Mathf.Max(1f, size.y)));
        }

        // the child's rect over `area` (sprite rect pixels) of the Image: proportional for a simple icon; for a sliced plate, fixed from
        // the side whose border holds the area (the border keeps its pixel size)
        static void Place(RectTransform rt, Image img, Target t, Rect area)
        {
            var sprite = img.sprite;
            Vector4 border = sprite != null ? sprite.border : Vector4.zero;   // left, bottom, right, top
            bool sliced = img.type == Image.Type.Sliced && border != Vector4.zero;
            Vector2 aMin, aMax, oMin, oMax;
            if (sliced && border.x > 0f && area.xMax <= border.x + 0.5f)
            {
                float u = 1f / Mathf.Max(0.01f, img.pixelsPerUnit * img.pixelsPerUnitMultiplier);
                aMin = new Vector2(0f, 0f);
                aMax = new Vector2(0f, 0f);
                oMin = new Vector2(area.xMin * u, 0f);
                oMax = new Vector2(area.xMax * u, 0f);
                if (border.y > 0f && border.w > 0f)
                {
                    aMax.y = 1f;
                    oMin.y = area.yMin * u;
                    oMax.y = -(t.rectSize.y - area.yMax) * u;
                }
                else
                {
                    aMin.y = area.yMin / t.rectSize.y;
                    aMax.y = area.yMax / t.rectSize.y;
                }
            }
            else
            {
                Rect fit = new Rect(0f, 0f, 1f, 1f);
                if (img.preserveAspect && img.type == Image.Type.Simple)
                {
                    var size = img.rectTransform.rect.size;
                    float ra = t.rectSize.x / t.rectSize.y, rr = size.x / Mathf.Max(1f, size.y);
                    if (rr > ra) { float w = ra / rr; fit = new Rect((1f - w) * 0.5f, 0f, w, 1f); }
                    else if (rr < ra) { float h = rr / ra; fit = new Rect(0f, (1f - h) * 0.5f, 1f, h); }
                }
                aMin = new Vector2(fit.x + fit.width * area.xMin / t.rectSize.x, fit.y + fit.height * area.yMin / t.rectSize.y);
                aMax = new Vector2(fit.x + fit.width * area.xMax / t.rectSize.x, fit.y + fit.height * area.yMax / t.rectSize.y);
                oMin = oMax = Vector2.zero;
            }
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.offsetMin = oMin;
            rt.offsetMax = oMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
        }

        // ---- the font ------------------------------------------------------------------------------------------------------------

        static TMPro.TMP_FontAsset font;
        static global::Dpr.Message.FontAssetInfo fontInfo;
        static Material labelMaterial;
        static TMPro.TMP_FontAsset labelMaterialFont;

        static bool FontReady()
        {
            var fm = global::Dpr.Message.FontManager.Instance;
            var f = fm != null ? fm.GetFontAsset() : null;
            if (f == null)
                return font != null;
            if (f != font)
            {
                font = f;
                fontInfo = fm.GetFontAssetInfo();
            }
            return true;
        }

        // the game's font material with a plain white face (the vertex colour then gives the colour; its own face colour is dark)
        static Material LabelMaterial()
        {
            if (font == null)
                return null;
            if (labelMaterial != null && labelMaterialFont == font)
                return labelMaterial;
            labelMaterialFont = font;
            labelMaterial = new Material(font.material) { name = "PcPromptLabel" };
            if (labelMaterial.HasProperty(TMPro.ShaderUtilities.ID_FaceColor))
                labelMaterial.SetColor(TMPro.ShaderUtilities.ID_FaceColor, Color.white);
            if (labelMaterial.HasProperty(TMPro.ShaderUtilities.ID_OutlineWidth))
                labelMaterial.SetFloat(TMPro.ShaderUtilities.ID_OutlineWidth, 0f);
            labelMaterial.DisableKeyword("OUTLINE_ON");
            labelMaterial.DisableKeyword("UNDERLAY_ON");
            labelMaterial.DisableKeyword("UNDERLAY_INNER");
            return labelMaterial;
        }

        // ---- the art (ours, in the game's icon style) -----------------------------------------------------------------------------

        static readonly Color BodyTop = new Color32(0x6E, 0x6E, 0x6E, 0xFF), BodyBottom = new Color32(0x63, 0x63, 0x63, 0xFF),
            LipColour = new Color32(0x48, 0x48, 0x48, 0xFF), Symbol = new Color32(0xF5, 0xF5, 0xF5, 0xFF),
            LightBody = new Color32(0xEB, 0xEB, 0xEB, 0xFF), LightSymbol = new Color32(0x28, 0x6B, 0xA1, 0xFF),
            PlateBlue = new Color32(0x5B, 0x91, 0xD5, 0xFF), TipsPlate = new Color32(0xEF, 0xF0, 0xEF, 0xFF),
            FlatBody = new Color32(0x5F, 0x60, 0x61, 0xFF), TealBody = new Color32(0x4F, 0xBD, 0xBD, 0xFF);
        const float Lip = 2f;        // sprite pixels of the darker edge under a dark key
        const int Res = 4;           // texture pixels per sprite pixel (sharp at 4K: 3 screen pixels per sprite pixel)

        // the replacement sprite: the original's rect, pivot, border, pixels per unit and name; our key drawn in the region
        static Sprite OurSprite(Sprite original, Target t, Look look)
        {
            string key = original.GetHashCode() + "|" + look.Key + "|" + t.ctx;
            if (spriteCache.TryGetValue(key, out var s) && s != null)
                return s;
            int w = Mathf.RoundToInt(t.rectSize.x) * Res, h = Mathf.RoundToInt(t.rectSize.y) * Res;
            var px = new Color[w * h];
            DrawKey(px, w, h, t, look, Vector2.zero);
            var tex = Finish(px, w, h, "PcPrompt_" + original.name);
            Vector2 pivot = original.rect.width > 0f ? original.pivot / original.rect.size : new Vector2(0.5f, 0.5f);
            s = Sprite.Create(tex, new Rect(0f, 0f, w, h), pivot, original.pixelsPerUnit * Res * (original.rect.width > 0f ? t.rectSize.x / original.rect.width : 1f),
                0, SpriteMeshType.FullRect, original.border * Res);
            s.name = original.name;                         // (PcMouseHover.KeyguideAt finds key icons by name)
            spriteCache[key] = s;
            ours[s] = null;
            return s;
        }

        // the patch over a plate's button: the plate's colour over the old button, our key on it
        static Sprite PatchSprite(Target t, Look look)
        {
            string key = "patch|" + t.name + "|" + look.Key;
            if (spriteCache.TryGetValue(key, out var s) && s != null)
                return s;
            int w = Mathf.RoundToInt(t.patch.width) * Res, h = Mathf.RoundToInt(t.patch.height) * Res;
            var px = new Color[w * h];
            Color back = t.ctx == Ctx.Plate ? PlateBlue : TipsPlate;
            for (int i = 0; i < px.Length; i++)
                px[i] = back;
            DrawKey(px, w, h, t, look, t.patch.min);
            var tex = Finish(px, w, h, "PcPromptPatch_" + t.name);
            s = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f * Res, 0, SpriteMeshType.FullRect);
            s.name = "PcPromptPatch";
            spriteCache[key] = s;
            ours[s] = null;
            return s;
        }

        static Texture2D Finish(Color[] px, int w, int h, string name)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, false) { name = name };
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.SetPixels(px);
            tex.Apply(true, true);                          // (mip maps: small at 720p; no CPU copy kept)
            return tex;
        }

        // our key into px (w x h texture pixels; `origin` = the texture's bottom left in sprite rect pixels)
        static void DrawKey(Color[] px, int w, int h, Target t, Look look, Vector2 origin)
        {
            Rect r = t.region;
            bool dark = t.ctx == Ctx.Dark || t.ctx == Ctx.DarkOnPlate;
            Color symbol = t.ctx == Ctx.Light ? LightSymbol : Symbol;
            // in sprite pixels: body = region minus the lip at the bottom (dark keys)
            float x0 = r.xMin, x1 = r.xMax, y0 = r.yMin, y1 = r.yMax;
            float by0 = dark ? y0 + Lip : y0;
            float cx = (x0 + x1) * 0.5f, cy = (by0 + y1) * 0.5f, rad = Mathf.Min(x1 - x0, y1 - by0) * 0.5f;
            for (int py = 0; py < h; py++)
            {
                for (int pxx = 0; pxx < w; pxx++)
                {
                    // the pixel centre in sprite pixels; distances below are in sprite pixels, coverage over one texture pixel
                    float x = origin.x + (pxx + 0.5f) / Res, y = origin.y + (py + 0.5f) / Res;
                    const float aa = 1f / Res;
                    Color c = px[py * w + pxx];
                    if (t.ctx != Ctx.Plate && look.shape != Shape.None)
                    {
                        // the lip (dark keys): the shape moved down by its height, under the body
                        float dBody = ShapeDistance(look.shape, x, y, x0, by0, x1, y1, cx, cy, rad);
                        if (dark)
                        {
                            float dLip = ShapeDistance(look.shape, x, y + Lip, x0, by0, x1, y1, cx, cy, rad);
                            c = Over(c, LipColour, Cover(dLip, aa));
                        }
                        Color body = dark ? Color.Lerp(BodyBottom, BodyTop, Mathf.Clamp01((y - by0) / Mathf.Max(1f, y1 - by0)))
                            : t.ctx == Ctx.Flat ? FlatBody : t.ctx == Ctx.Teal ? TealBody : LightBody;
                        c = Over(c, body, Cover(dBody, aa));
                    }
                    if (t.ctx == Ctx.Plate && look.shape == Shape.Keycap)
                    {
                        // a key on the battle's plate: the key cap's outline in the symbol's colour (the plate has no key of its own)
                        float dk = Mathf.Abs(ShapeDistance(Shape.Keycap, x, y, x0 + 1f, y0 + 1f, x1 - 1f, y1 - 1f, cx, cy, rad)) - 0.6f;
                        c = Over(c, symbol, Cover(dk, aa));
                    }
                    float g = GlyphDistance(look.glyph, x - cx, y - cy, rad);
                    if (g < 1f)
                        c = Over(c, symbol, Cover(g, aa));
                    px[py * w + pxx] = c;
                }
            }
        }

        static float Cover(float d, float aa) { return Mathf.Clamp01(0.5f - d / aa); }

        static Color Over(Color dst, Color src, float a)
        {
            if (a <= 0f)
                return dst;
            float sa = src.a * a, oa = sa + dst.a * (1f - sa);
            if (oa <= 0f)
                return new Color(0f, 0f, 0f, 0f);
            Color o = (src * sa + dst * dst.a * (1f - sa)) / oa;
            o.a = oa;
            return o;
        }

        static float ShapeDistance(Shape s, float x, float y, float x0, float y0, float x1, float y1, float cx, float cy, float rad)
        {
            switch (s)
            {
                case Shape.Circle:
                    return new Vector2(x - cx, y - cy).magnitude - rad;
                case Shape.ShoulderL:
                    return RoundBox(x, y, x0, y0, x1, y1, 10f, 1.5f, 1.5f, 1.5f);
                case Shape.ShoulderR:
                    return RoundBox(x, y, x0, y0, x1, y1, 1.5f, 10f, 1.5f, 1.5f);
                case Shape.Keycap:
                    return RoundBox(x, y, x0, y0, x1, y1, 4.5f, 4.5f, 4.5f, 4.5f);
            }
            return 1e6f;
        }

        // signed distance to a box with a corner radius each (top left, top right, bottom left, bottom right)
        static float RoundBox(float x, float y, float x0, float y0, float x1, float y1, float tl, float tr, float bl, float br)
        {
            float cx = (x0 + x1) * 0.5f, cy = (y0 + y1) * 0.5f, hx = (x1 - x0) * 0.5f, hy = (y1 - y0) * 0.5f;
            float px = x - cx, py = y - cy;
            float r = px < 0f ? (py > 0f ? tl : bl) : (py > 0f ? tr : br);
            float qx = Mathf.Abs(px) - hx + r, qy = Mathf.Abs(py) - hy + r;
            return Mathf.Min(Mathf.Max(qx, qy), 0f) + new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude - r;
        }

        static float Box(float x, float y, float hx, float hy)
        {
            float qx = Mathf.Abs(x) - hx, qy = Mathf.Abs(y) - hy;
            return Mathf.Min(Mathf.Max(qx, qy), 0f) + new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
        }

        static float Segment(float x, float y, float ax, float ay, float bx, float by)
        {
            var p = new Vector2(x - ax, y - ay);
            var ab = new Vector2(bx - ax, by - ay);
            float tt = Mathf.Clamp01(Vector2.Dot(p, ab) / ab.sqrMagnitude);
            return (p - ab * tt).magnitude;
        }

        // the symbol's signed distance (sprite pixels) around the key's centre; `rad` = the key's half size
        static float GlyphDistance(Glyph g, float x, float y, float rad)
        {
            float th = rad * 0.17f;                     // stroke width (PlayStation's symbols, rings)
            switch (g)
            {
                case Glyph.None:
                    return 1e6f;
                case Glyph.Cross:
                {
                    float s = rad * 0.46f;
                    return Mathf.Min(Segment(x, y, -s, -s, s, s), Segment(x, y, -s, s, s, -s)) - th * 0.5f;
                }
                case Glyph.Ring:
                    return Mathf.Abs(new Vector2(x, y).magnitude - rad * 0.5f) - th * 0.5f;
                case Glyph.Square:
                    return Mathf.Abs(Box(x, y, rad * 0.44f, rad * 0.44f)) - th * 0.5f;
                case Glyph.Triangle:
                {
                    // an upward triangle's outline, centroid at the centre
                    float s = rad * 0.62f;
                    Vector2 a = new Vector2(0f, s), b = new Vector2(-s * 0.866f, -s * 0.5f), c = new Vector2(s * 0.866f, -s * 0.5f);
                    float d = Mathf.Min(Segment(x, y, a.x, a.y, b.x, b.y), Mathf.Min(Segment(x, y, b.x, b.y, c.x, c.y), Segment(x, y, c.x, c.y, a.x, a.y)));
                    return d - th * 0.5f;
                }
                case Glyph.Plus:
                {
                    float l = rad * 0.5f, t = rad * 0.13f;
                    return Mathf.Min(Box(x, y, l, t), Box(x, y, t, l));
                }
                case Glyph.Minus:
                    return Box(x, y, rad * 0.5f, rad * 0.13f);
                case Glyph.Menu:
                {
                    float l = rad * 0.46f, t = rad * 0.08f, gap = rad * 0.3f;
                    return Mathf.Min(Box(x, y - gap, l, t), Mathf.Min(Box(x, y, l, t), Box(x, y + gap, l, t)));
                }
                case Glyph.View:
                {
                    // two overlapping window outlines (the Xbox View button's idea, drawn plainly)
                    float s = rad * 0.3f, o = rad * 0.13f, tt = rad * 0.07f;
                    float back = Mathf.Abs(Box(x - o, y - o, s, s * 0.8f)) - tt;
                    float front = Box(x + o, y + o, s, s * 0.8f);
                    return Mathf.Min(Mathf.Max(back, -front + tt), Mathf.Abs(front) - tt);
                }
                case Glyph.Create:
                {
                    // three short upright strokes (PlayStation's Create / Share button, drawn plainly)
                    float l = rad * 0.3f, t = rad * 0.07f, gap = rad * 0.26f;
                    return Mathf.Min(Box(x - gap, y, t, l), Mathf.Min(Box(x, y, t, l), Box(x + gap, y, t, l)));
                }
                case Glyph.Stick:
                    return Mathf.Abs(new Vector2(x, y).magnitude - rad * 0.74f) - rad * 0.06f;
                case Glyph.DpadUp:
                case Glyph.DpadDown:
                case Glyph.DpadLeft:
                case Glyph.DpadRight:
                {
                    float arm = rad * 0.62f, half = rad * 0.2f;
                    float outline = Mathf.Abs(Mathf.Min(Box(x, y, arm, half), Box(x, y, half, arm))) - rad * 0.05f;
                    Vector2 dir = g == Glyph.DpadUp ? Vector2.up : g == Glyph.DpadDown ? Vector2.down : g == Glyph.DpadLeft ? Vector2.left : Vector2.right;
                    Vector2 c = dir * (arm * 0.55f);
                    float fill = dir.x == 0f ? Box(x - c.x, y - c.y, half, arm * 0.45f) : Box(x - c.x, y - c.y, arm * 0.45f, half);
                    return Mathf.Min(outline, fill);
                }
            }
            return 1e6f;
        }

        /// <summary>PcTest: how many key icons are drawn ours / in total.</summary>
        public static string Summary()
        {
            int on = 0, total = 0;
            foreach (var e in entryList)
                if (e.image != null && e.image.isActiveAndEnabled)
                {
                    total++;
                    if (e.active)
                        on++;
                }
            return "look " + lastKind + " (style " + Current + "), key icons shown " + total + ", drawn by us " + on;
        }
    }
}
#endif
