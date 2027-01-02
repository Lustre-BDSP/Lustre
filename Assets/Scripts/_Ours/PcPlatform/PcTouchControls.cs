#if !SWITCH
// PC platform layer: touch controls for phones (and PC touch screens).
//
// Every finger on the screen is owned by one thing, decided when it goes down:
//  - an on-screen button (drawn here) - held while the finger stays down;
//  - in free field control, the floating stick: a finger going down in the left part of the screen centres the stick there;
//  - else the POINTER finger, which acts on the game directly:
//      menus / battles / messages: the finger selects what it is over (the mouse hover hooks, PcMouseHover), lifting it is A
//        (a tap decides what it touched) - on a key-guide item ("B Back", "Y Sort", "R Save") that item's button; swiping
//        moves the cursor one step per swipe length, like the D-pad (no A then) - in a battle's own screens a swipe is B; in a
//        window with pages (Options - PcOptionsPages.Swipeable; the start menu, Music, Multiplayer - PcMenuScreen.SwipesFrom) a sideways swipe turns the page (R / L, once a
//        swipe; values change by tapping them or their arrows);
//      the field: a tap walks there (PcMouseWalk), holding follows the finger; on the Pokétch it is the Pokétch's touch;
//  - with the Field Camera option on Free: two fingers going down together turn (drag) / zoom (pinch) the camera; a quick
//    two-finger tap twice resets it (PcFieldOrbit).
//    The game's own touch readers (the Pokétch, the fossil dig, the badge case - PcMouseTouch) see only the pointer finger.
// A short tap in the stick's area (no drag) is a pointer tap, so the field can be tapped anywhere.
// The FIELD has on-screen controls: stick (left), A / B / X / Y (bottom right), ZL L (top left), ZR R
// (right edge, under the small Pokétch), - + (top centre; any control over the shown Pokétch is hidden and gives way to it), all
// see-through. Menus and messages have none: everything there is tapped as the mouse clicks it. Sizes follow the
// window height (designed at 1080p).
// The ☰ key, in the field and in battles, drops down what a computer has on keys: fast-forward, the next song, photo mode (battles, its
// option on), the soft reset (its option on; asked twice, it loses what is not saved) - a session's actions have their place there too.
// PHOTO MODE (PcPhotoMode): one finger turns, two zoom and raise or lower, a shutter key and a way out; neither is in the picture.
// MINIMAL field mode (settings.ini touch_field=minimal; the drop-down's "Tap Controls" switches to it, its
// "Gamepad" back): no stick and no A B X Y in the field - a tap walks / talks / reads / surfs (PcMouseWalk), a drag anywhere is an
// invisible stick, and two keys in the game's own style sit at the top left: ☰ drops down a small menu in the game's window style
// (Menu = X, Pokétch = R, Run on / off, Stick on / off - the floating stick as in the gamepad, saved as touch_min_stick - Y, L,
// ZL, ZR, −, what is above, Gamepad) and a star key presses + (the registered items). Like the gamepad, they show only in free field control:
// not in a dialogue, a cutscene (any script), a fade between areas, a window or a battle - where a tap is A (it moves dialogue on).
// The controls show from the first touch and hide on pad / keyboard / mouse input. settings.ini touch_controls=auto (default)
// / on (always shown) / off. Scripted test runs drive virtual fingers: `touch <id> down|move|up [x y]`, `tap <x> <y>` (PcInput).
using System.Collections.Generic;
using nn.hid;
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    public class PcTouchControls : MonoBehaviour
    {
        enum Mode { Auto, On, Off }
        static Mode mode;
        static bool minimalField;       // settings.ini touch_field=minimal
        static bool panelOpen;          // the ☰ drop-down is open
        static int panelCtx;            // over the field (0) or a battle (2)
        static bool resetAsked;         // its soft reset was tapped once
        static int panelOpening;        // counts its openings: a finger acts only on the opening it went down on
        static bool runToggle;          // minimal: walks and drags run (B held)
        static bool minimalStick;       // minimal: the floating stick too (settings.ini touch_min_stick=1; the drop-down's Stick)
        static bool StickOn => !minimalField || minimalStick;
        // (not with Running "Always", PcQolOptions: there B held walks)
        public static bool RunOn => Enabled && minimalField && runToggle && !PcQolOptions.AlwaysRun;
        static NpadButton pulseBit;     // a key pressed from the drop-down, held until pulseUntil
        static float pulseUntil;
        static PcTouchControls instance;

        public static bool Enabled => mode != Mode.Off;

        // touch is the input in use (shown controls, the pointer is the finger)
        static bool touchInUse;
        static bool otherInputSeen;     // a pad, keyboard or mouse was used since the start
        public static bool PointerActive => Enabled && touchInUse;

        /// <summary>Touch drives the menus: a finger was the last input - or, on a phone / tablet, nothing else has been used
        /// yet. The start menu hides its selection cursor then (not on touch; the mouse, pads and keyboards
        /// keep it).</summary>
        public static bool TouchDriven => Enabled && (touchInUse || PcTarget.Phone && !otherInputSeen);
        internal static bool Shown => Enabled && (mode == Mode.On || touchInUse) && !PcPhotoMode.Capturing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            string v = (PcSettingsIni.Get("touch_controls") ?? "auto").Trim().ToLowerInvariant();
            mode = v == "on" || v == "1" ? Mode.On : v == "off" || v == "0" ? Mode.Off : Mode.Auto;
            minimalField = (PcSettingsIni.Get("touch_field") ?? "").Trim().ToLowerInvariant() == "minimal";
            minimalStick = (PcSettingsIni.Get("touch_min_stick") ?? "").Trim() == "1";
            PcConfig.Log("touch controls: " + mode.ToString().ToLowerInvariant() + " (settings.ini touch_controls=auto / on / off)");
            if (mode == Mode.Off)
                return;
            // (a phone's touches would also move Unity's mouse and click with it)
            Input.simulateMouseWithTouches = false;
            var go = new GameObject("PcTouchControls");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PcTouchControls>();
        }

        // ================================================================== fingers
        enum Owner { None, Button, Stick, Pointer, Panel, Camera, Photo }

        class Finger
        {
            public int id;
            public Vector2 pos, start, last;
            public float startTime;
            public TouchPhase phase;
            public bool seen;               // still on the screen this frame
            public bool canceled;           // ended by the system (TouchPhase.Canceled), not lifted: no release action
            public int panelGen;            // Owner.Panel: the drop-down's opening it went down on
            public Owner owner;
            public int button = -1;         // Owner.Button: the index in the layout
            public bool field;              // went down in free field control
            public int ctx;                 // the controls it went down on: 0 the field, 1 menus, 2 battles, 3 photo mode
            public bool overPoketch;
            public bool gesture;            // a swipe (menus): no A when lifted
            public bool holding;            // the field: held long enough to follow
            public bool dragStick;          // minimal field: dragged - an invisible stick from where it went down
            public bool longPress;          // a battle: held still - a tooltip (the move list's info), no A, no swipe
            public bool paged;              // a window with pages: this swipe turned the page already
            public float maxTravel;
            public Vector2 stickOrigin;
        }

        static readonly Dictionary<int, Finger> fingers = new Dictionary<int, Finger>();
        static readonly List<int> scratch = new List<int>();
        static int gatheredFrame = -1;
        static Vector3 lastMouse = new Vector3(float.NaN, 0f, 0f);

        // scripted fingers (PcInput): id -> position (Unity pixels); ended ones are dropped after a frame
        static readonly Dictionary<int, Vector2> scriptFingers = new Dictionary<int, Vector2>();

        internal static void ScriptTouch(int id, string action, float x, float y)
        {
            var p = new Vector2(x, Screen.height - 1 - y);
            switch (action)
            {
                case "down":
                case "move":
                    if (!scriptFingers.ContainsKey(id)) { scriptPut = p; scriptPutFrame = Time.frameCount; }
                    scriptFingers[id] = p;
                    break;
                case "up":
                    scriptFingers.Remove(id);
                    break;
            }
        }

        static Vector2 scriptPut;
        static int scriptPutFrame = -9;

        /// <summary>For a page that reads the fingers itself (PcTextInput): one was put down just now (the system's, or a test script's).</summary>
        internal static bool PutDown(out Vector2 at)
        {
            at = default;
            if (PcInput.Scripted)
            {
                if (Time.frameCount - scriptPutFrame > 1) return false;      // (the script's step may run before or after the page in a frame: told once)
                scriptPutFrame = -9;
                at = scriptPut;
                return true;
            }
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase != TouchPhase.Began) continue;
                at = t.position;
                return true;
            }
            return false;
        }

        /// <summary>A finger rests on it.</summary>
        internal static bool RestsOn(System.Func<Vector2, bool> here)
        {
            if (PcInput.Scripted)
            {
                foreach (var at in scriptFingers.Values) if (here(at)) return true;
                return false;
            }
            for (int i = 0; i < Input.touchCount; i++) if (here(Input.GetTouch(i).position)) return true;
            return false;
        }

        // (PcMouseUi.ScriptMove / a physical mouse) the mouse is the pointer again
        internal static void MouseUsed() { touchInUse = false; otherInputSeen = true; }

        static float S => Mathf.Max(Screen.height, 1) / 1080f;

        static void Gather()
        {
            if (gatheredFrame == Time.frameCount)
                return;
            gatheredFrame = Time.frameCount;
            // fingers that ended last frame are gone
            scratch.Clear();
            foreach (var kv in fingers)
                if (kv.Value.phase == TouchPhase.Ended)
                    scratch.Add(kv.Key);
            foreach (int id in scratch)
                fingers.Remove(id);
            foreach (var f in fingers.Values)
                f.seen = false;

            if (PcInput.Scripted)
            {
                foreach (var kv in scriptFingers)
                    See(kv.Key, kv.Value);
            }
            else
            {
                for (int i = 0; i < Input.touchCount; i++)
                {
                    var t = Input.GetTouch(i);
                    if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                    {
                        // a tracked finger's lift at its own last position (the sample before kept for the delta); a cancel ends
                        // it without what lifting would do
                        if (fingers.TryGetValue(t.fingerId, out var lf) && lf.phase != TouchPhase.Ended)
                        {
                            lf.seen = true;
                            lf.last = lf.pos;
                            lf.pos = t.position;
                            lf.maxTravel = Mathf.Max(lf.maxTravel, (lf.pos - lf.start).magnitude);
                            End(lf, t.phase == TouchPhase.Canceled, true);
                        }
                        continue;
                    }
                    See(t.fingerId, t.position);
                }
                // the physical mouse moved (no fingers): the mouse is the pointer
                Vector3 m = Input.mousePosition;
                if (!float.IsNaN(lastMouse.x) && Input.touchCount == 0 && (m - lastMouse).sqrMagnitude > 4f)
                {
                    touchInUse = false;
                    otherInputSeen = true;
                }
                lastMouse = m;
            }
            foreach (var f in fingers.Values)
                if (!f.seen && f.phase != TouchPhase.Ended)
                    End(f);
        }

        static void See(int id, Vector2 pos)
        {
            if (fingers.TryGetValue(id, out var f) && f.phase != TouchPhase.Ended)
            {
                f.seen = true;
                f.last = f.pos;
                f.pos = pos;
                f.phase = (pos - f.last).sqrMagnitude > 0.01f ? TouchPhase.Moved : TouchPhase.Stationary;
                f.maxTravel = Mathf.Max(f.maxTravel, (pos - f.start).magnitude);
                return;
            }
            f = new Finger { id = id, pos = pos, start = pos, last = pos, startTime = Time.unscaledTime, phase = TouchPhase.Began, seen = true };
            fingers[id] = f;
            touchInUse = true;
            Assign(f);
        }

        static void End(Finger f, bool canceled = false, bool keepLast = false)
        {
            f.phase = TouchPhase.Ended;
            f.canceled = canceled;
            if (!keepLast)
                f.last = f.pos;
            if (PcInput.Scripted)
                UnityEngine.Debug.Log("[PcPlatform] touch: finger " + f.id + (canceled ? " canceled, " : " up, ") + f.owner + ", travel " + f.maxTravel.ToString("0") + " px, "
                    + (Time.unscaledTime - f.startTime).ToString("0.00") + " s");
            if (canceled)
                return;                       // (the system took the finger: nothing it was over acts)
            // a finger in the stick's area that never left its spot: a pointer tap there (up to a second: frame hitches and slow
            // fingers - a test run's 0.1 s tap measured 0.55 s)
            if (f.owner == Owner.Camera)
                CameraFingerUp(f);
            else if (f.owner == Owner.Stick && f.maxTravel < 14f * S && Time.unscaledTime - f.startTime < 1f)
                Tap(f.pos);
            else if (f.owner == Owner.Button)
            {
                // the drop-down key / the mode switch act when lifted on them
                var layout = LayoutOf(f.ctx);
                if (f.button < layout.Count && layout[f.button].action != 0 && Hit(layout[f.button], f.pos))
                    Act(layout[f.button].action);
            }
            else if (f.owner == Owner.Panel)
            {
                // (the drop-down it went down on: closed since - another finger's row - or opened again, it does nothing)
                if (!panelOpen || f.panelGen != panelOpening)
                    return;
                int row = PanelRowAt(f.pos);
                if (row >= 0 && row == f.button)
                    Row(row);
                else if (row == -1 && f.button == -1)
                    ClosePanel();             // a tap outside the drop-down closes it
            }
            else if (f.owner == Owner.Pointer)
            {
                if (f.field)
                {
                    if (!f.holding && !f.overPoketch && !f.dragStick)
                        Tap(f.pos);
                }
                else if (!f.gesture && !f.longPress && !PcMouseUi.Stirring)    // (stirring: the finger stirs, lifting it is no A)
                    Tap(f.pos);
            }
        }

        static bool FieldNow => PcMouseUi.FieldControl;
        // 0 the field, 1 menus / messages, 2 the battle's own screens (its buttons are tapped; a swipe is B) - its
        // bag and party are menus (a window is open) - 3 photo mode
        static int CtxNow
        {
            get
            {
                int ctx = 1;
                if (PcPhotoMode.Active)
                    ctx = 3;
                else if (FieldNow && !PcDigPage.Open)          // (the digging page counts as the field for the game: the pad would lie over its tools)
                    ctx = 0;
                else if (PlayerWork.isBattling)
                {
                    // the battle's lists (bag, party, summary) are menus; any other window in a battle is the battle's own
                    var w = PcMouseUi.CurrentWindow;
                    ctx = w is global::Dpr.UI.UIBag || w is global::Dpr.UI.PokemonBattleWindow || w is global::Dpr.UI.PokemonStatusWindow ? 1 : 2;
                }
                if (ctx != loggedCtx && PcInput.Scripted)
                {
                    loggedCtx = ctx;
                    var w = PcMouseUi.CurrentWindow;
                    UnityEngine.Debug.Log("[PcPlatform] touch controls: " + (ctx == 0 ? "field" : ctx == 2 ? "battle" : ctx == 3 ? "photo" : "menu") + " (window " + (w != null ? w.GetType().Name : "none") + ")");
                }
                return ctx;
            }
        }
        static int loggedCtx = -1;

        static void Assign(Finger f)
        {
            f.ctx = CtxNow;
            f.field = f.ctx == 0;
            if (panelOpen)
            {
                if (f.ctx == panelCtx)
                {
                    // the open drop-down takes every finger: a row, or (outside) closing it
                    f.owner = Owner.Panel;
                    f.button = PanelRowAt(f.pos);
                    f.panelGen = panelOpening;
                    return;
                }
                ClosePanel();
            }
            var layout = LayoutOf(f.ctx);
            // (where two hit areas overlap - they are drawn larger than the keys - the key whose centre is nearest)
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < layout.Count; i++)
                if (Hit(layout[i], f.pos) && !(f.field && OverPoketch(layout[i].center)))
                {
                    float d = (f.pos - layout[i].center).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = i; }
                }
            if (best >= 0)
            {
                f.owner = Owner.Button;
                f.button = best;
                return;
            }
            if (f.ctx == 3)
            {
                f.owner = Owner.Photo;
                return;
            }
            // the Field Camera option's free camera (PcFieldOrbit): two fingers that go down together (the second within 0.3 s
            // of the first, which has not moved yet) turn it (drag) and zoom it (pinch); a quick two-finger tap twice = back to
            // the original angle. One finger stays as it was; a finger already walking (the stick, a held pointer) keeps walking
            // and a second finger is the pointer then.
            if (f.field && PcFieldOrbit.TouchCamera)
            {
                if (AnyCamera())
                {
                    f.owner = Owner.None;                  // (a third finger: nothing)
                    return;
                }
                var first = YoungFieldFinger(f);
                if (first != null)
                {
                    first.owner = Owner.Camera;
                    f.owner = Owner.Camera;
                    camPairStart = Mathf.Min(first.startTime, f.startTime);
                    camPairSet = false;
                    Log("two fingers: the camera");
                    return;
                }
            }
            if (f.field && StickOn && f.pos.x < Screen.width * 0.42f && f.pos.y < Screen.height * 0.8f && !AnyStick())
            {
                f.owner = Owner.Stick;
                f.stickOrigin = f.pos;
                return;
            }
            if (Pointer() == null)
            {
                f.owner = Owner.Pointer;
                f.overPoketch = f.field && global::Dpr.UI.PoketchWindow.Instance != null && global::Dpr.UI.PoketchWindow.Instance.PcContainsScreenPoint(f.pos);
                if (f.field)
                    pointerPos = f.pos;      // (menus, battles: no hover while a finger is down - only its tap selects)
            }
        }

        // (the field) the Pokétch is shown there: its controls give way to it
        static Rect loggedPoketch;
        internal static bool OverPoketch(Vector2 p)
        {
            var w = global::Dpr.UI.PoketchWindow.Instance;
            if (w == null)
                return false;
            if (PcInput.Scripted)
            {
                Rect r = w.PcScreenRect();
                if (r != loggedPoketch)
                {
                    loggedPoketch = r;
                    UnityEngine.Debug.Log("[PcPlatform] touch controls: the Pokétch at " + r);
                    if (r.height > 300f)
                        global::Dpr.UI.PoketchWindow._pcLog = true;
                }
            }
            return w.PcContainsScreenPoint(p);
        }

        static bool AnyStick()
        {
            foreach (var f in fingers.Values)
                if (f.owner == Owner.Stick && f.phase != TouchPhase.Ended)
                    return true;
            return false;
        }

        static bool AnyCamera()
        {
            foreach (var f in fingers.Values)
                if (f.owner == Owner.Camera && f.phase != TouchPhase.Ended)
                    return true;
            return false;
        }

        // the one other finger down in the field that could be the first of a two-finger gesture: on the stick or the pointer,
        // down for less than 0.3 s, not moved, not walking yet
        static Finger YoungFieldFinger(Finger self)
        {
            Finger found = null;
            foreach (var f in fingers.Values)
            {
                if (f == self || f.phase == TouchPhase.Ended)
                    continue;
                if (found != null)
                    return null;
                found = f;
            }
            if (found == null || !found.field || found.overPoketch || found.holding || found.dragStick
                || (found.owner != Owner.Stick && found.owner != Owner.Pointer)
                || Time.unscaledTime - found.startTime > 0.3f || found.maxTravel > 24f * S)
                return null;
            return found;
        }

        // the two camera fingers: their middle and spread last sample; a quick two-finger tap (for the double tap)
        static float camPairStart, lastCamTap = -10f;
        static bool camPairSet;
        static Vector2 camMid;
        static float camSpread;

        static void CameraFingers()
        {
            Finger a = null, b = null;
            foreach (var f in fingers.Values)
                if (f.owner == Owner.Camera && f.phase != TouchPhase.Ended)
                {
                    if (a == null) a = f; else if (b == null) b = f;
                }
            if (a == null || b == null)
            {
                camPairSet = false;
                return;
            }
            Vector2 mid = (a.pos + b.pos) * 0.5f;
            float spread = Mathf.Max((a.pos - b.pos).magnitude, 1f);
            if (camPairSet)
                PcFieldOrbit.TouchGesture((mid.x - camMid.x) / S, spread / camSpread);
            camMid = mid;
            camSpread = spread;
            camPairSet = true;
        }

        // photo mode: one finger turns the view, two bring it closer or farther (pinch) and raise or lower it (drag)
        static void PhotoFingers()
        {
            Finger a = null, b = null;
            foreach (var f in fingers.Values)
                if (f.owner == Owner.Photo && f.phase != TouchPhase.Ended)
                {
                    if (a == null) a = f; else if (b == null) b = f;
                }
            if (a == null)
                return;
            if (b == null)
            {
                Vector2 d = a.pos - a.last;
                PcPhotoMode.Orbit(d.x * PhotoTurn / S, -d.y * PhotoTurn / S, 1f);
                return;
            }
            float before = Mathf.Max((a.last - b.last).magnitude, 1f), now = Mathf.Max((a.pos - b.pos).magnitude, 1f);
            PcPhotoMode.Orbit(0f, 0f, before / now);
            PcPhotoMode.Raise(-((a.pos.y + b.pos.y) - (a.last.y + b.last.y)) * 0.5f / Screen.height);
        }

        static void CameraFingerUp(Finger f)
        {
            foreach (var o in fingers.Values)
                if (o != f && o.owner == Owner.Camera && o.phase != TouchPhase.Ended)
                    return;                                // (the other finger is still down)
            bool quick = Time.unscaledTime - camPairStart < 0.35f;
            bool still = true;
            foreach (var o in fingers.Values)
                if (o.owner == Owner.Camera && o.maxTravel > 20f * S)
                    still = false;
            if (quick && still)
            {
                if (Time.unscaledTime - lastCamTap < 0.5f)
                {
                    PcFieldOrbit.ResetAngle();
                    lastCamTap = -10f;
                    Log("two-finger double tap: the camera back to the original angle");
                }
                else
                    lastCamTap = Time.unscaledTime;
            }
        }

        static Finger Pointer()
        {
            foreach (var f in fingers.Values)
                if (f.owner == Owner.Pointer)
                    return f;
            return null;
        }

        // ================================================================== the pointer (PcMouseUi reads it as its mouse)
        static Vector2 pointerPos;
        // a tap: the left button for 0.08 s at the tap's position (in time, as a pad's quick press: some of the game's screens
        // sample their input less often than every frame, and a few frames' click - 2 ms each in a test run - went unseen)
        static float clickUntil;
        public static Vector2 PointerPos => pointerPos;
        public static bool PointerLeft
        {
            get
            {
                if (Time.unscaledTime < clickUntil)
                    return true;
                var p = Pointer();
                return p != null && p.holding && p.phase != TouchPhase.Ended;
            }
        }

        static void Tap(Vector2 pos)
        {
            Log("tap at " + pos + " frame " + Time.frameCount + " ctx " + CtxNow);
            pointerPos = pos;
            clickUntil = Time.unscaledTime + 0.08f;
        }

        // the pointer finger as a Touch for the game's own touch readers (PcMouseTouch)
        public static bool GameTouch(out Touch touch)
        {
            Gather();
            touch = default;
            var p = Pointer();
            if (p == null)
                return false;
            touch = new Touch
            {
                fingerId = 0,
                position = p.pos,
                rawPosition = p.pos,
                deltaPosition = p.phase == TouchPhase.Began ? Vector2.zero : p.pos - p.last,
                deltaTime = Time.unscaledDeltaTime,
                tapCount = 1,
                phase = p.phase == TouchPhase.Ended && p.canceled ? TouchPhase.Canceled : p.phase,
                type = TouchType.Direct,
                pressure = 1f,
                maximumPossiblePressure = 1f,
            };
            return true;
        }

        const float LongPressTime = 0.4f;

        // ---- the hint for the long press, in place of the battle's Move Info box: "Tap & Hold: <the game's Move Info>", white text
        // with a black outline in the game's font on a translucent black rounded backing - not a button
        static readonly Dictionary<int, string> HoldWords = new Dictionary<int, string>
        {
            { 1, "長押し" }, { 2, "Tap & Hold" }, { 3, "Appui long" }, { 4, "Tieni premuto" }, { 5, "Gedrückt halten" },
            { 7, "Mantén pulsado" }, { 8, "길게 누르기" }, { 9, "长按" }, { 10, "長按" },
        };

        static Sprite hintBacking;
        // a rounded rectangle (white, tinted by the Image), sliced so its corners keep their size
        internal static Sprite HintBacking
        {
            get
            {
                if (hintBacking != null)
                    return hintBacking;
                int n = 64;
                float r = 20f;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, false);
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float a = Mathf.Clamp01(0.5f - RoundRect(x + 0.5f, y + 0.5f, n, n, r, 0f));
                        px[y * n + x] = new Color(1f, 1f, 1f, a);
                    }
                tex.SetPixels32(px);
                tex.Apply(false, false);
                hintBacking = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                    new Vector4(r + 2f, r + 2f, r + 2f, r + 2f));
                hintBacking.name = "pc_hint_backing";
                return hintBacking;
            }
        }

        // the hint in the place of the given box (a sibling, so hiding the box leaves it), its right end where the box's is
        public static GameObject MakeHint(RectTransform box, string moveInfo)
        {
            if (box == null || box.parent == null)
                return null;
            string text = (HoldWords.TryGetValue(Lang, out var w) ? w : HoldWords[2]) + ": " + moveInfo;
            Vector2 size = box.rect.size;
            float fontSize = size.y * 0.5f, padX = size.y * 0.35f;

            var go = new GameObject("PcHoldHint", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(box.parent, false);
            rt.anchorMin = box.anchorMin;
            rt.anchorMax = box.anchorMax;
            rt.pivot = new Vector2(1f, 0.5f);
            rt.localPosition = box.localPosition + new Vector3((1f - box.pivot.x) * size.x, (0.5f - box.pivot.y) * size.y, 0f);

            // the backing: translucent black
            var bg = go.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = HintBacking;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = 64f / Mathf.Max(size.y, 1f);    // (corners about a third of its height)
            bg.color = new Color(0f, 0f, 0f, 0.55f);
            bg.raycastTarget = false;

            var tgo = new GameObject("Text", typeof(RectTransform));
            var trt = (RectTransform)tgo.transform;
            trt.SetParent(rt, false);
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(padX, 0f);
            trt.offsetMax = new Vector2(-padX, 0f);
            var t = tgo.AddComponent<TMPro.TextMeshProUGUI>();
            var font = GameFont();
            if (font != null)
            {
                t.font = font;
                var info = global::Dpr.Message.FontManager.Instance.GetFontAssetInfo();
                info?.AddCharacters(text);
            }
            t.text = text;
            t.fontSize = fontSize;
            t.color = Color.white;
            t.alignment = TMPro.TextAlignmentOptions.Center;
            t.richText = false;
            t.raycastTarget = false;
            t.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            t.overflowMode = TMPro.TextOverflowModes.Overflow;
            // white face, black outline: on the text's own material (the game's font material tints the face - its UI text is
            // mostly dark - so the vertex colour alone came out dark); a distance-field outline also eats into the letters, so
            // the face is widened to stay white
            var m = t.fontMaterial;
            if (m != null)
            {
                if (m.HasProperty(TMPro.ShaderUtilities.ID_FaceColor))
                    m.SetColor(TMPro.ShaderUtilities.ID_FaceColor, Color.white);
                if (m.HasProperty(TMPro.ShaderUtilities.ID_OutlineColor))
                    m.SetColor(TMPro.ShaderUtilities.ID_OutlineColor, Color.black);
                if (m.HasProperty(TMPro.ShaderUtilities.ID_OutlineWidth))
                    m.SetFloat(TMPro.ShaderUtilities.ID_OutlineWidth, 0.25f);
                if (m.HasProperty(TMPro.ShaderUtilities.ID_FaceDilate))
                    m.SetFloat(TMPro.ShaderUtilities.ID_FaceDilate, 0.4f);
                m.EnableKeyword(TMPro.ShaderUtilities.Keyword_Outline);
            }
            // the backing fits the words
            float width = t.GetPreferredValues(text).x + padX * 2f;
            rt.sizeDelta = new Vector2(width, size.y * 0.9f);

            // (the box's right end lies partly off screen: the hint's right edge just inside it)
            var canvas = box.GetComponentInParent<Canvas>();
            if (canvas != null)
            {
                var root = canvas.rootCanvas;
                Camera cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
                var corners = new Vector3[4];
                box.GetWorldCorners(corners);
                float left = RectTransformUtility.WorldToScreenPoint(cam, corners[0]).x, right = RectTransformUtility.WorldToScreenPoint(cam, corners[2]).x;
                float limit = PcSafeArea.SafeRect.xMax - 16f * S;
                if (right > limit && right > left)
                    rt.localPosition -= new Vector3((right - limit) * size.x / (right - left), 0f, 0f);
            }
            return go;
        }

        // a finger held still in a battle (BUIWazaList shows the move's info while it is)
        public static bool LongPress
        {
            get
            {
                Gather();
                var p = Pointer();
                return p != null && p.longPress && p.phase != TouchPhase.Ended;
            }
        }

        // the pointer finger is down there (Poffin stirring: PcMouseUi.Stir)
        public static bool PointerHeld(out Vector2 pos)
        {
            Gather();
            var p = Pointer();
            pos = p != null ? p.pos : Vector2.zero;
            return p != null && p.phase != TouchPhase.Ended;
        }

        // any finger at all (fingers on the controls are not the game's touches)
        public static bool AnyFinger { get { Gather(); return fingers.Count > 0; } }

        // ================================================================== per pad sample (PcHid.Sample, before PcMouseUi)
        static readonly Queue<NpadButton> taps = new Queue<NpadButton>();
        static bool tapGap;
        static int swipeStepFrame = -10;

        /// <summary>The D-pad step pressed now is a swipe's (this frame or the one before: the menus read the pad after it is
        /// sampled). The start menu's swipe cycles only the entries with a card.</summary>
        public static bool SwipeStepping => Time.frameCount - swipeStepFrame <= 1;

        public static void Apply(ref NpadButton buttons, ref int lx, ref int ly)
        {
            if (!Enabled)
                return;
            Gather();
            // pad / keyboard input with no finger down: touch is not in use
            if (fingers.Count == 0 && (buttons != NpadButton.None || Mathf.Abs(lx) > 8000 || Mathf.Abs(ly) > 8000))
            {
                touchInUse = false;
                otherInputSeen = true;
            }

            float s = S;
            CameraFingers();
            PhotoFingers();
            bool fieldNow = FieldNow;
            foreach (var f in fingers.Values)
            {
                if (f.phase == TouchPhase.Ended)
                    continue;
                if (f.owner == Owner.Button && f.ctx == 0 && !fieldNow)
                {
                    // a field button held while the field lost control (another finger opened the menu): it stops here, and
                    // pressing it again takes a new touch
                    f.owner = Owner.None;
                    continue;
                }
                switch (f.owner)
                {
                    case Owner.Button:
                    {
                        var layout = LayoutOf(f.ctx);
                        if (f.button < layout.Count && layout[f.button].action == 0)
                            buttons |= layout[f.button].bit;
                        break;
                    }
                    case Owner.Stick:
                    {
                        float radius = StickRadius * s;
                        Vector2 d = f.pos - f.stickOrigin;
                        if (d.magnitude > radius)
                        {
                            // the base follows a finger that goes past its rim
                            f.stickOrigin = f.pos - d.normalized * radius;
                            d = f.pos - f.stickOrigin;
                        }
                        Vector2 v = d / radius;
                        if (v.magnitude > 0.15f)
                        {
                            lx += (int)(Mathf.Clamp(v.x, -1f, 1f) * 32767f);
                            ly += (int)(Mathf.Clamp(v.y, -1f, 1f) * 32767f);
                        }
                        break;
                    }
                    case Owner.Pointer:
                        if (f.field)
                        {
                            // minimal: a drag is an invisible stick from where the finger went down (ice, boulders, ledges, slopes:
                            // the route search does not walk those)
                            if (minimalField && !f.overPoketch && !f.holding && !f.dragStick && f.maxTravel > DragStart * s)
                            {
                                f.dragStick = true;
                                f.stickOrigin = f.start;
                            }
                            if (f.dragStick)
                            {
                                float radius = StickRadius * s;
                                Vector2 d = f.pos - f.stickOrigin;
                                if (d.magnitude > radius)
                                {
                                    f.stickOrigin = f.pos - d.normalized * radius;
                                    d = f.pos - f.stickOrigin;
                                }
                                Vector2 v = d / radius;
                                if (v.magnitude > 0.15f)
                                {
                                    lx += (int)(Mathf.Clamp(v.x, -1f, 1f) * 32767f);
                                    ly += (int)(Mathf.Clamp(v.y, -1f, 1f) * 32767f);
                                    if (RunOn)
                                        buttons |= NpadButton.B;
                                }
                                break;
                            }
                            if (!f.overPoketch && !f.holding && Time.unscaledTime - f.startTime > 0.25f)
                                f.holding = true;          // held: follow the finger (PcMouseWalk)
                            pointerPos = f.pos;
                        }
                        else
                        {
                            // a swipe: one D-pad step per swipe length along its main axis; the hover stays where it was
                            float step = SwipeStep * s;
                            Vector2 d = f.pos - f.start;
                            // a battle: a finger held still is a long press (BUIWazaList's tooltip)
                            if (f.ctx == 2 && !f.gesture && !f.longPress && f.maxTravel < 14f * s && Time.unscaledTime - f.startTime > LongPressTime)
                            {
                                f.longPress = true;
                                Log("long press");
                            }
                            if (!f.gesture && !f.longPress && d.magnitude > SwipeStart * s && !PcMouseUi.Stirring)
                            {
                                f.gesture = true;
                                f.stickOrigin = f.start;   // (the swipe's last step point)
                                // the battle (no controls, every button tappable): a swipe is B - back from the moves, out of a list
                                if (f.ctx == 2)
                                    taps.Enqueue(NpadButton.B);
                            }
                            if (f.gesture && f.ctx != 2)
                            {
                                Vector2 r = f.pos - f.stickOrigin;
                                if (Mathf.Abs(r.x) >= step || Mathf.Abs(r.y) >= step)
                                {
                                    bool horizontal = Mathf.Abs(r.x) > Mathf.Abs(r.y);
                                    bool pages = horizontal && (PcOptionsPages.Swipeable || PcMenuScreen.SwipesFrom(f.start));
                                    if (horizontal && !f.paged && !pages)
                                        Log("swipe sideways: not a paged window (" + PcOptionsPages.SwipeWhy + ")");
                                    if (pages)
                                    {
                                        // a window with pages: right to left = the next page (R), left to right = the one before (L)
                                        if (!f.paged)
                                        {
                                            f.paged = true;
                                            taps.Enqueue(r.x < 0 ? NpadButton.R : NpadButton.L);
                                            Log("swipe sideways: page " + (r.x < 0 ? "R" : "L"));
                                        }
                                        f.stickOrigin = f.pos;
                                        continue;
                                    }
                                    if (horizontal && PcMouseHover.ChoosingPlace)
                                    {
                                        // three balls in a row, and round again: a long swipe's second step passed over the one meant
                                        if (!f.paged)
                                        {
                                            f.paged = true;
                                            taps.Enqueue(r.x > 0 ? NpadButton.Right : NpadButton.Left);
                                        }
                                        f.stickOrigin = f.pos;
                                        continue;
                                    }
                                    float along = horizontal ? r.x : r.y;
                                    int n = (int)(Mathf.Abs(along) / step);
                                    // (a list under the finger goes with it)
                                    if (!horizontal && PcMouseHover.HandleScroll(f.start, along > 0 ? n : -n)) { f.stickOrigin.y += Mathf.Sign(along) * n * step; continue; }
                                    var dir = horizontal ? (along > 0 ? NpadButton.Right : NpadButton.Left) : (along > 0 ? NpadButton.Up : NpadButton.Down);
                                    for (int i = 0; i < n && taps.Count < 8; i++)
                                        taps.Enqueue(dir);
                                    if (horizontal) f.stickOrigin.x += Mathf.Sign(along) * n * step;
                                    else f.stickOrigin.y += Mathf.Sign(along) * n * step;
                                }
                            }
                            else if (f.longPress)
                                pointerPos = f.pos;      // (a battle's long press: the move under the finger, for its info)
                        }
                        break;
                }
            }
            // a key from the drop-down: held for a moment (0.12 s), as a pad's quick press
            if (Time.unscaledTime < pulseUntil)
                buttons |= pulseBit;
            // queued D-pad steps: pressed one sample, released one sample
            if (tapGap)
                tapGap = false;
            else if (taps.Count > 0)
            {
                var t = taps.Dequeue();
                buttons |= t;
                tapGap = true;
                if ((t & (NpadButton.Up | NpadButton.Down | NpadButton.Left | NpadButton.Right)) != 0) swipeStepFrame = Time.frameCount;
            }
        }

        // ================================================================== the drop-down
        enum RowKind { Key, Run, Stick, Gamepad, Simple, FastForward, NextSong, Photo, SoftReset }

        struct PanelRow
        {
            public string label;            // (English: the log; shown: RowText(row))
            public RowKind kind;
            public NpadButton bit;
            public string key;              // the key mark drawn beside it
        }

        static readonly PanelRow[] MinimalRows =
        {
            new PanelRow { label = "Menu", kind = RowKind.Key, bit = NpadButton.X, key = "X" },
            new PanelRow { label = "Pok\u00e9tch", kind = RowKind.Key, bit = NpadButton.R, key = "R" },
            new PanelRow { label = "Run", kind = RowKind.Run, bit = NpadButton.B, key = "B" },
            new PanelRow { label = "Stick", kind = RowKind.Stick, key = "" },
            new PanelRow { label = "Y Button", kind = RowKind.Key, bit = NpadButton.Y, key = "Y" },
            new PanelRow { label = "L Button", kind = RowKind.Key, bit = NpadButton.L, key = "L" },
            new PanelRow { label = "ZL Button", kind = RowKind.Key, bit = NpadButton.ZL, key = "ZL" },
            new PanelRow { label = "ZR Button", kind = RowKind.Key, bit = NpadButton.ZR, key = "ZR" },
            new PanelRow { label = "\u2212 Button", kind = RowKind.Key, bit = NpadButton.Minus, key = "\u2212" },
        };

        static readonly List<PanelRow> rows = new List<PanelRow>();     // of the open drop-down

        // What it offers now. Two columns of eight fit (MakePanel): a session's actions go before the fast-forward.
        static void MakeRows()
        {
            void Add(RowKind kind, string label) => rows.Add(new PanelRow { kind = kind, label = label, key = "" });
            rows.Clear();
            bool field = panelCtx == 0;
            if (field && minimalField)
                rows.AddRange(MinimalRows);
            if (!field && PcPhotoMode.Enabled)
                Add(RowKind.Photo, "Photo Mode");
            Add(RowKind.FastForward, "Fast-Forward");
            if (PcMusicPlayer.CanNext)
                Add(RowKind.NextSong, "Next Song");
            if (PcQolOptions.SoftReset)
                Add(RowKind.SoftReset, "Soft Reset");
            if (field)
                Add(minimalField ? RowKind.Gamepad : RowKind.Simple, minimalField ? "Gamepad" : "Tap Controls");
        }

        // ---- the drop-down's words in the game's language (MessageManager.UserLanguageID). Menu and the Pokétch's name are the
        // game's own (its adventure notebook's chapter titles DLP_adventure_note_003_00 / 007_00: Pokémontre, PokéKron, Poké Reloj,
        // 宝可表 ...); the rest are this port's.
        enum Word { Menu, Poketch, Run, Stick, Button, Gamepad, On, Off, Simple, FastForward, NextSong, Photo, SoftReset, Sure, Needs60 }

        static readonly Dictionary<int, string[]> Words = new Dictionary<int, string[]>
        {
            // Menu, Pokétch, Run, Stick, "{0} Button", Gamepad, On, Off, Tap Controls, Fast-Forward, Next Song, Photo Mode, Soft Reset, Sure?, needs 60 FPS (the row Frame Rate's own words)
            { 1, new[] { "メニュー", "ポケッチ", "ダッシュ", "スティック", "{0}ボタン", "ゲームパッド", "オン", "オフ", "タップ操作", "早送り", "次の曲", "フォトモード", "ソフトリセット", "リセットする？", "60 FPSが必要" } },
            { 2, new[] { "Menu", "Pokétch", "Run", "Stick", "{0} Button", "Gamepad", "On", "Off", "Tap Controls", "Fast-Forward", "Next Song", "Photo Mode", "Soft Reset", "Reset now?", "needs 60 FPS" } },
            { 3, new[] { "Menu", "Pokémontre", "Courir", "Stick", "Bouton {0}", "Manette", "Oui", "Non", "Contrôle tactile", "Avance rapide", "Morceau suivant", "Mode photo", "Réinitialiser", "Réinitialiser ?", "60 FPS requis" } },
            { 4, new[] { "Menu", "PokéKron", "Corsa", "Levetta", "Pulsante {0}", "Controller", "Sì", "No", "Comandi a tocco", "Avanti veloce", "Brano successivo", "Modalità foto", "Reset rapido", "Resettare?", "servono 60 FPS" } },
            { 5, new[] { "Menü", "Pokétch", "Rennen", "Stick", "{0}-Knopf", "Controller", "An", "Aus", "Tippsteuerung", "Schnelllauf", "Nächstes Lied", "Fotomodus", "Soft-Reset", "Neu starten?", "braucht 60 FPS" } },
            { 7, new[] { "Menú", "Poké Reloj", "Correr", "Palanca", "Botón {0}", "Mando", "Sí", "No", "Control táctil", "Avance rápido", "Canción siguiente", "Modo foto", "Reinicio rápido", "¿Reiniciar?", "requiere 60 FPS" } },
            { 8, new[] { "메뉴", "포켓치", "달리기", "스틱", "{0} 버튼", "게임패드", "켜기", "끄기", "탭 조작", "빨리 감기", "다음 곡", "포토 모드", "소프트 리셋", "리셋할까요?", "60 FPS 필요" } },
            { 9, new[] { "菜单", "宝可表", "奔跑", "摇杆", "{0}键", "手柄", "开", "关", "点触操作", "快进", "下一首", "拍照模式", "软重置", "确定重置？", "需要60 FPS" } },
            { 10, new[] { "選單", "寶可錶", "奔跑", "搖桿", "{0}鍵", "手把", "開", "關", "點觸操作", "快轉", "下一首", "拍照模式", "軟重置", "確定重置？", "需要60 FPS" } },
        };

        static int Lang
        {
            get
            {
                var mm = global::Dpr.Message.MessageManager.Instance;
                return mm != null ? (int)mm.UserLanguageID : 2;
            }
        }

        static string W(Word w)
        {
            if (!Words.TryGetValue(Lang, out var t))
                t = Words[2];
            return t[(int)w];
        }

        static string RowText(PanelRow row)
        {
            switch (row.kind)
            {
                case RowKind.Run: return W(Word.Run) + ": " + W(runToggle ? Word.On : Word.Off);
                case RowKind.Stick: return W(Word.Stick) + ": " + W(minimalStick ? Word.On : Word.Off);
                case RowKind.Gamepad: return W(Word.Gamepad);
                case RowKind.Simple: return W(Word.Simple);
                case RowKind.FastForward: return W(Word.FastForward) + ": " + (PcGameSpeed.Enabled && !PcGameSpeed.HasRoom ? W(Word.Needs60) : W(PcGameSpeed.On ? Word.On : Word.Off));
                case RowKind.NextSong: return W(Word.NextSong);
                case RowKind.Photo: return W(Word.Photo);
                case RowKind.SoftReset: return W(resetAsked ? Word.Sure : Word.SoftReset);
            }
            if (row.bit == NpadButton.X)
                return W(Word.Menu);
            if (row.bit == NpadButton.R)
                return W(Word.Poketch);
            return string.Format(W(Word.Button), row.key);
        }

        static Rect panelRect;
        static readonly List<Rect> rowRects = new List<Rect>();

        static int PanelRowAt(Vector2 p)
        {
            Layout();
            for (int i = 0; i < rowRects.Count; i++)
                if (rowRects[i].Contains(p))
                    return i;
            return panelRect.Contains(p) ? -2 : -1;   // -2: on the drop-down between rows (no closing)
        }

        static void Act(int action)
        {
            if (action == 2)
            {
                panelOpen = !panelOpen;
                resetAsked = false;
                if (panelOpen)
                {
                    panelOpening++;
                    panelCtx = CtxNow;
                    MakePanel();
                    if (instance != null)
                        instance.DropPanel();     // drawn anew
                }
                Log("drop-down " + (panelOpen ? "opened" : "closed"));
            }
            else if (action == 3)
            {
                if (PcPhotoMode.Active)                  // (another finger can have left photo mode meanwhile)
                    PcPhotoMode.Capture(null);
            }
            else if (action == 4)
                PcPhotoMode.Exit();
        }

        static void Row(int row)
        {
            var r = rows[row];
            Log("drop-down: " + r.label);
            if (r.kind == RowKind.SoftReset && !resetAsked)
            {
                resetAsked = true;                       // (the row asks: what is not saved would be lost)
                return;
            }
            ClosePanel();
            switch (r.kind)
            {
                case RowKind.Key:
                    // (Luminescent field buttons, PcQolOptions: the Pokétch is on + then)
                    pulseBit = r.bit == NpadButton.R && PcQolOptions.LumiButtons ? NpadButton.Plus : r.bit;
                    pulseUntil = Time.unscaledTime + 0.12f;
                    break;
                case RowKind.Run:
                    runToggle = !runToggle;
                    Log("run " + (runToggle ? "on" : "off"));
                    break;
                case RowKind.Stick:
                    minimalStick = !minimalStick;
                    PcSettingsIni.Set("touch controls, minimal field: the floating stick too (1) or not (0)", "touch_min_stick=" + (minimalStick ? "1" : "0"));
                    Log("stick " + (minimalStick ? "on" : "off"));
                    break;
                case RowKind.Gamepad:
                    SetMinimal(false);
                    break;
                case RowKind.Simple:
                    SetMinimal(true);
                    break;
                case RowKind.FastForward:
                    if (PcGameSpeed.HasRoom || PcGameSpeed.On)
                        PcGameSpeed.Toggle();
                    break;
                case RowKind.NextSong:
                    PcMusicPlayer.Next();
                    break;
                case RowKind.Photo:
                    PcPhotoMode.Enter();
                    break;
                case RowKind.SoftReset:
                    PcSoftReset.Request();
                    break;
            }
        }

        static void ClosePanel()
        {
            panelOpen = false;
            resetAsked = false;
        }

        // the field mode, saved to settings.ini
        static void SetMinimal(bool on)
        {
            minimalField = on;
            panelOpen = false;
            PcSettingsIni.Set("touch controls in the field: full (the gamepad) or minimal (taps, drags, two keys)", "touch_field=" + (on ? "minimal" : "full"));
            if (instance != null)
                instance.builtFor = Vector2Int.zero;     // drawn again
            Log("field controls: " + (on ? "minimal" : "full gamepad"));
        }

        static void Log(string what)
        {
            if (PcInput.Scripted)
                UnityEngine.Debug.Log("[PcPlatform] touch controls: " + what);
        }

        // ================================================================== layout
        struct Control
        {
            public string label;
            public NpadButton bit;
            public Vector2 center;          // Unity pixels
            public Vector2 size;            // pixels; a circle when x == y
            public int action;              // 0 a pad button (bit), 2 the drop-down, 3 / 4 photo mode: a photo / the way out
        }

        const float StickRadius = 120f, SwipeStart = 36f, SwipeStep = 90f, DragStart = 30f;
        const float PhotoTurn = 0.22f;      // degrees a pixel of a 1080p screen

        static List<Control> fieldLayout = new List<Control>(), uiLayout = new List<Control>();
        static Rect layoutFor;

        static List<Control> battleLayout = new List<Control>();
        static List<Control> minimalLayout = new List<Control>();
        static List<Control> photoLayout = new List<Control>();
        static List<Control> FieldLayout { get { Layout(); return minimalField ? minimalLayout : fieldLayout; } }
        static List<Control> UiLayout { get { Layout(); return uiLayout; } }
        static List<Control> BattleLayout { get { Layout(); return battleLayout; } }
        static List<Control> PhotoLayout { get { Layout(); return photoLayout; } }
        static List<Control> LayoutOf(int ctx) { return ctx == 0 ? FieldLayout : ctx == 2 ? BattleLayout : ctx == 3 ? PhotoLayout : UiLayout; }

        static void Layout()
        {
            // inside the safe area (PcSafeArea.SafeRect: clear of notches and camera holes), laid out in its own coordinates
            var safe = PcSafeArea.SafeRect;
            if (safe == layoutFor)
                return;
            layoutFor = safe;
            float s = S, w = safe.width, h = safe.height;
            fieldLayout.Clear();
            uiLayout.Clear();
            battleLayout.Clear();
            minimalLayout.Clear();
            photoLayout.Clear();
            // the field: A / B / X / Y around a centre at the bottom right
            Vector2 c = new Vector2(w - 250f * s, 270f * s);
            float o = 108f * s, r = 124f * s;
            fieldLayout.Add(new Control { label = "A", bit = NpadButton.A, center = c + new Vector2(o, 0f), size = new Vector2(r, r) });
            fieldLayout.Add(new Control { label = "B", bit = NpadButton.B, center = c + new Vector2(0f, -o), size = new Vector2(r, r) });
            fieldLayout.Add(new Control { label = "X", bit = NpadButton.X, center = c + new Vector2(0f, o), size = new Vector2(r, r) });
            fieldLayout.Add(new Control { label = "Y", bit = NpadButton.Y, center = c + new Vector2(-o, 0f), size = new Vector2(r, r) });
            // shoulders in the top corners, - + at the top centre; the top row smaller in a narrow window (a portrait one), so the
            // switch, - and + stay clear of ZL and L (as wide as a 16:9 screen it is as before)
            float st = Mathf.Min(s, w / 1188f);
            Vector2 pill = new Vector2(150f * st, 76f * st);
            float top = h - 62f * s;
            fieldLayout.Add(new Control { label = "ZL", bit = NpadButton.ZL, center = new Vector2(100f * st, top), size = pill });
            fieldLayout.Add(new Control { label = "L", bit = NpadButton.L, center = new Vector2(270f * st, top), size = pill });
            // (R / ZR down the right edge: the small Pokétch takes the top right corner)
            Vector2 pillR = new Vector2(150f * s, 76f * s);
            fieldLayout.Add(new Control { label = "ZR", bit = NpadButton.ZR, center = new Vector2(w - 100f * s, h - 420f * s), size = pillR });
            fieldLayout.Add(new Control { label = "R", bit = NpadButton.R, center = new Vector2(w - 100f * s, h - 510f * s), size = pillR });
            Vector2 small = new Vector2(78f * st, 78f * st);
            fieldLayout.Add(new Control { label = "−", bit = NpadButton.Minus, center = new Vector2(w * 0.5f - 70f * st, top), size = small });
            fieldLayout.Add(new Control { label = "+", bit = NpadButton.Plus, center = new Vector2(w * 0.5f + 70f * st, top), size = small });
            // the drop-down (see-through like the rest of the gamepad)
            fieldLayout.Add(new Control { label = "\u2630", center = new Vector2(w * 0.5f - 170f * st, top), size = small, action = 2 });

            // the minimal field: the drop-down key and the + key (the registered items), in the game's own style, at the top left
            Vector2 key = new Vector2(96f * s, 96f * s);
            minimalLayout.Add(new Control { label = "\u2630", center = new Vector2(78f * s, h - 74f * s), size = key, action = 2 });
            minimalLayout.Add(new Control { label = "+", bit = NpadButton.Plus, center = new Vector2(190f * s, h - 74f * s), size = key });

            // battles: only the drop-down's key (the game's own buttons are tapped)
            battleLayout.Add(new Control { label = "\u2630", center = new Vector2(62f * s, h - 62f * s), size = new Vector2(88f * s, 88f * s), action = 2 });

            // photo mode: the shutter under the right thumb, the way out at the top left
            photoLayout.Add(new Control { label = "", center = new Vector2(w - 130f * s, h * 0.5f), size = new Vector2(168f * s, 168f * s), action = 3 });
            photoLayout.Add(new Control { label = "\u00d7", center = new Vector2(78f * s, h - 74f * s), size = new Vector2(108f * s, 108f * s), action = 4 });

            // menus / messages: no controls (taps act directly, the key guide's items press their buttons)

            Vector2 o0 = safe.min;
            foreach (var list in new[] { fieldLayout, uiLayout, battleLayout, minimalLayout, photoLayout })
                for (int i = 0; i < list.Count; i++)
                {
                    var c0 = list[i];
                    c0.center += o0;
                    list[i] = c0;
                }
            if (panelOpen)
                MakePanel();
        }

        // the drop-down under its key: up to five rows below each other, more in two columns; a row is as high as a finger needs where it fits
        static void MakePanel()
        {
            MakeRows();
            var safe = PcSafeArea.SafeRect;
            float s = S, padTop = 26f * s, padSide = 24f * s, edge = 24f * s, top = safe.yMax - (panelCtx == 2 ? 118f : 136f) * s;
            int columns = rows.Count > 5 ? 2 : 1, deep = (rows.Count + columns - 1) / columns;
            float rowH = Mathf.Min(108f * s, (top - safe.yMin - edge - padTop * 2f) / deep);
            float rowW = Mathf.Min(470f * s, (safe.width - edge * 2f - padSide * 2f) / columns);
            var size = new Vector2(rowW * columns + padSide * 2f, rowH * deep + padTop * 2f);
            float x = safe.xMin + edge;
            if (panelCtx == 0 && !minimalField)            // (the gamepad's key is at the top centre)
                x = Mathf.Clamp(safe.center.x - size.x * 0.5f, x, safe.xMax - edge - size.x);
            panelRect = new Rect(x, top - size.y, size.x, size.y);
            rowRects.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                rowRects.Add(new Rect(panelRect.x + padSide + rowW * (i / deep), panelRect.yMax - padTop - rowH * (i % deep + 1), rowW, rowH));
                Log("row " + rows[i].label + " at " + rowRects[i].center);
            }
        }

        static bool Hit(Control c, Vector2 p)
        {
            // a little larger than drawn: fingers are blunt
            Vector2 half = c.size * 0.5f + new Vector2(10f, 10f) * S;
            if (Mathf.Approximately(c.size.x, c.size.y))
                return (p - c.center).sqrMagnitude <= half.x * half.x;
            return Mathf.Abs(p.x - c.center.x) <= half.x && Mathf.Abs(p.y - c.center.y) <= half.y;
        }

        // ================================================================== drawing
        GameObject root;
        readonly List<RawImage> fieldImages = new List<RawImage>(), uiImages = new List<RawImage>(), battleImages = new List<RawImage>(), photoImages = new List<RawImage>();
        RawImage stickBase, stickKnob;
        Texture2D circleTex, pillTex, ringTex, knobTex, menuSeeTex, shutterTex, gameMenuTex, gamePlusTex, gameKeyTex, gameWideKeyTex;
        GameObject panelRoot;
        readonly List<UnityEngine.UI.Image> rowHighlights = new List<UnityEngine.UI.Image>();
        readonly List<TMPro.TextMeshProUGUI> rowLabels = new List<TMPro.TextMeshProUGUI>();
        bool panelBuilt;
        int builtLang;
        Font font;
        Vector2Int builtFor;
        Rect builtSafe;                     // (a rotation or a new safe area rebuilds the drawing too)

        static readonly Color Idle = new Color(1f, 1f, 1f, 0.78f), IdleBar = new Color(1f, 1f, 1f, 0.6f), Pressed = new Color(0.62f, 0.82f, 1f, 1f);
        static readonly Color GamePressed = new Color(0.62f, 0.77f, 1f, 1f);     // the game's selection blue

        void LateUpdate()
        {
            Gather();
            bool show = Shown;
            if (!show)
            {
                if (root != null && root.activeSelf)
                    root.SetActive(false);
                return;
            }
            if (root == null || builtFor != new Vector2Int(Screen.width, Screen.height) || builtSafe != PcSafeArea.SafeRect)
                Build();
            if (!root.activeSelf)
                root.SetActive(true);
            int ctx = CtxNow;
            bool field = ctx == 0;
            Show(fieldImages, FieldLayout, ctx == 0, 0);
            Show(uiImages, UiLayout, ctx == 1, 1);
            Show(battleImages, BattleLayout, ctx == 2, 2);
            Show(photoImages, PhotoLayout, ctx == 3, 3);
            // the stick: where a finger holds it, else a faint hint where it usually is
            Finger stick = null;
            foreach (var f in fingers.Values)
                if (f.owner == Owner.Stick && f.phase != TouchPhase.Ended)
                    stick = f;
            bool stickShown = field && StickOn;
            stickBase.gameObject.SetActive(stickShown);
            stickKnob.gameObject.SetActive(stickShown);
            if (stickShown)
            {
                float s = S;
                Vector2 origin = stick != null ? stick.stickOrigin : new Vector2(260f * s, 270f * s);
                Vector2 knob = stick != null ? stick.pos : origin;
                Place(stickBase, origin, new Vector2(StickRadius * 2f * s, StickRadius * 2f * s));
                Place(stickKnob, knob, new Vector2(110f * s, 110f * s));
                stickBase.color = new Color(1f, 1f, 1f, stick != null ? 0.85f : 0.4f);
                stickKnob.color = new Color(1f, 1f, 1f, stick != null ? 0.9f : 0.45f);
            }
            // the drop-down
            if (panelOpen && ctx != panelCtx)
                ClosePanel();
            bool panelShown = panelOpen;
            if (panelShown && panelBuilt && builtLang != Lang)
                DropPanel();                          // (the language changed: the words again)
            if (panelShown && !panelBuilt)
                BuildPanel();
            if (panelRoot != null)
            {
                if (panelRoot.activeSelf != panelShown)
                    panelRoot.SetActive(panelShown);
                if (panelShown)
                {
                    for (int i = 0; i < rowHighlights.Count; i++)
                    {
                        bool down = false;
                        foreach (var f in fingers.Values)
                            if (f.owner == Owner.Panel && f.button == i && f.phase != TouchPhase.Ended && PanelRowAt(f.pos) == i)
                                down = true;
                        rowHighlights[i].enabled = down;
                    }
                    for (int i = 0; i < rowLabels.Count && i < rows.Count; i++)
                        rowLabels[i].text = RowText(rows[i]);
                }
            }
        }

        void DropPanel()
        {
            if (panelRoot != null)
                Destroy(panelRoot);
            panelRoot = null;
            rowHighlights.Clear();
            rowLabels.Clear();
            panelBuilt = false;
        }

        /// <summary>The canvas of these controls (photo mode hides every other one).</summary>
        internal static bool Owns(Canvas canvas) => instance != null && instance.root != null && canvas.gameObject == instance.root;

        void Show(List<RawImage> images, List<Control> layout, bool active, int ctx)
        {
            bool field = ctx == 0;
            for (int i = 0; i < images.Count; i++)
            {
                var img = images[i];
                bool on = active && !(field && OverPoketch(layout[i].center));
                img.gameObject.SetActive(on);
                if (!on)
                    continue;
                bool pressed = false;
                foreach (var f in fingers.Values)
                    if (f.owner == Owner.Button && f.button == i && f.ctx == ctx && f.phase != TouchPhase.Ended)
                        pressed = true;
                // (fainter in a battle)
                img.color = field && minimalField ? (pressed ? GamePressed : Color.white) : pressed ? Pressed : field || ctx == 3 ? Idle : IdleBar;
            }
        }

        static void Place(RawImage img, Vector2 center, Vector2 size)
        {
            var rt = img.rectTransform;
            rt.anchoredPosition = center;
            rt.sizeDelta = size;
        }

        void Build()
        {
            builtFor = new Vector2Int(Screen.width, Screen.height);
            builtSafe = PcSafeArea.SafeRect;
            if (root != null)
                Destroy(root);
            fieldImages.Clear();
            uiImages.Clear();
            battleImages.Clear();
            photoImages.Clear();
            if (circleTex == null)
            {
                circleTex = MakeShape(128, 128, 0.5f, 0.07f, 0.34f);
                pillTex = MakeShape(192, 96, 0.5f, 0.09f, 0.34f);
                ringTex = MakeShape(192, 192, 0.5f, 0.035f, 0.14f);
                knobTex = MakeShape(96, 96, 0.5f, 0.0f, 0.62f, true);
                menuSeeTex = MakeShape(128, 128, 0.5f, 0.07f, 0.34f, false, Glyph.Menu);
                shutterTex = MakeShutter(192);
                gameMenuTex = MakeKey(160, 160, 0.5f, Glyph.Menu);
                gamePlusTex = MakeKey(160, 160, 0.5f, Glyph.Star);     // (+ = the registered items: a star, as the drop-down's menu is bars)
                gameKeyTex = MakeKey(96, 96, 0.5f, Glyph.None);
                gameWideKeyTex = MakeKey(144, 96, 0.3f, Glyph.None);
            }
            DropPanel();
            if (font == null)
            {
                try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { font = null; }
                if (font == null)
                    try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { font = null; }
            }
            root = new GameObject("PcTouchControlsCanvas");
            root.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(root);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32760;        // under the mouse cursor (32767)
            stickBase = Image(root.transform, "StickBase", ringTex);
            stickKnob = Image(root.transform, "StickKnob", knobTex);
            foreach (var c in FieldLayout)
                fieldImages.Add(Button(c));
            foreach (var c in UiLayout)
                uiImages.Add(Button(c));
            foreach (var c in BattleLayout)
                battleImages.Add(Button(c));
            foreach (var c in PhotoLayout)
                photoImages.Add(Button(c));
        }

        RawImage Button(Control c)
        {
            bool circle = Mathf.Approximately(c.size.x, c.size.y);
            bool minimalKey = minimalLayout.Contains(c);
            Texture tex = minimalKey ? (c.action == 2 ? gameMenuTex : gamePlusTex) : c.action == 2 ? menuSeeTex : c.action == 3 ? shutterTex : circle ? circleTex : pillTex;
            var img = Image(root.transform, "Button " + c.label, tex);
            Place(img, c.center, c.size);
            if (minimalKey || c.action == 2 || c.action == 3)
                return img;                     // (the symbol is drawn in the key)
            var go = new GameObject("Label");
            go.transform.SetParent(img.transform, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.text = c.label;
            text.fontSize = Mathf.RoundToInt(c.size.y * 0.46f);
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.color = new Color(1f, 1f, 1f, 0.95f);
            text.raycastTarget = false;
            var rt = text.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            return img;
        }

        static RawImage Image(Transform parent, string name, Texture tex)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<RawImage>();
            img.texture = tex;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            return img;
        }

        // a camera's shutter: a white ring around a white disc
        static Texture2D MakeShutter(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            float half = n * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = new Vector2(x + 0.5f - half, y + 0.5f - half).magnitude;
                    float whole = Mathf.Clamp01(half - 0.5f - d), ring = whole * Mathf.Clamp01(d - half * 0.88f), disc = Mathf.Clamp01(half * 0.76f - d);
                    float white = Mathf.Max(ring, disc);
                    px[y * n + x] = Color.Lerp(new Color(0.07f, 0.09f, 0.16f, 0.4f * whole), new Color(1f, 1f, 1f, 0.95f), white);
                }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        // a rounded shape (a circle when w == h, else a pill): a dark translucent body (fillAlpha) inside a white rim (rim: its
        // width as a fraction of the height); solid = a light body (the stick's knob)
        static Texture2D MakeShape(int w, int h, float roundness, float rim, float fillAlpha, bool solid = false, Glyph glyph = Glyph.None)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[w * h];
            float r = h * roundness;                // corner radius = half the height
            float rimPx = Mathf.Max(rim * h, 0f);
            Color body = solid ? new Color(0.92f, 0.95f, 1f, fillAlpha) : new Color(0.07f, 0.09f, 0.16f, fillAlpha);
            Color edge = new Color(1f, 1f, 1f, 0.85f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    // signed distance to the rounded rectangle's edge (negative inside), in pixels
                    float px0 = x + 0.5f, py0 = y + 0.5f;
                    float cx = Mathf.Clamp(px0, r, w - r), cy = Mathf.Clamp(py0, r, h - r);
                    float d = new Vector2(px0 - cx, py0 - cy).magnitude - (r - 1f);
                    float outer = Mathf.Clamp01(0.5f - d);
                    float inner = rimPx > 0f ? Mathf.Clamp01(0.5f - (d + rimPx)) : outer;
                    Color c = Color.Lerp(edge, body, outer > 0f ? inner / outer : 0f);
                    c.a = solid ? body.a * outer : Mathf.Lerp(edge.a, body.a, outer > 0f ? inner / outer : 0f) * outer;
                    if (glyph != Glyph.None)
                    {
                        float g = GlyphCover(glyph, px0 - w * 0.5f, py0 - h * 0.5f, h);
                        c = Color.Lerp(c, new Color(1f, 1f, 1f, 0.95f * outer), g);
                    }
                    px[y * w + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        // ---- the game's own style (the minimal field's keys and drop-down)
        // The keys copy the game's key-guide icons (SharedUI cmn_ico_txt_keyguide_01_*: grey #707070 -> #626262, a darker bottom
        // edge #484848, a near-white #F5F5F5 symbol), drawn at full size (the shipped ones are 30 x 32 px). The drop-down is the
        // game's own window and selection bar (cmn_wd_context_01_01, cmn_bt_context_01_body) and key icons (SharedSpriteID.KEY_*),
        // its text in the game's font (FontManager).
        static readonly Color KeyTop = new Color32(0x70, 0x70, 0x70, 0xFF), KeyBottom = new Color32(0x62, 0x62, 0x62, 0xFF),
            KeyEdge = new Color32(0x48, 0x48, 0x48, 0xFF), Symbol = new Color32(0xF5, 0xF5, 0xF5, 0xFF),
            MenuText = new Color32(0x33, 0x33, 0x33, 0xFF);

        enum Glyph { None, Plus, Minus, Menu, Star }

        // how much of a pixel at (x, y) from the centre a drawn symbol covers (h: the key's height)
        static float GlyphCover(Glyph glyph, float x, float y, float h)
        {
            float longBar = h * 0.46f, thick = h * 0.12f;
            float hBar = Mathf.Max(Mathf.Abs(x) - longBar * 0.5f, Mathf.Abs(y) - thick * 0.5f);
            float d;
            switch (glyph)
            {
                case Glyph.Plus:
                    d = Mathf.Min(hBar, Mathf.Max(Mathf.Abs(x) - thick * 0.5f, Mathf.Abs(y) - longBar * 0.5f));
                    break;
                case Glyph.Minus:
                    d = hBar;
                    break;
                case Glyph.Menu:
                {
                    float gap = h * 0.15f, t = h * 0.085f, len = h * 0.44f;
                    d = float.MaxValue;
                    for (int k = -1; k <= 1; k++)
                        d = Mathf.Min(d, Mathf.Max(Mathf.Abs(x) - len * 0.5f, Mathf.Abs(y - k * gap) - t * 0.5f));
                    break;
                }
                case Glyph.Star:
                    d = StarDistance(x, y, h * 0.32f, h * 0.32f * 0.42f);
                    break;
                default:
                    return 0f;
            }
            return Mathf.Clamp01(0.5f - d);
        }

        // signed distance (negative inside) to a five-point star centred at the origin, one point straight up (y up)
        static float StarDistance(float x, float y, float outer, float inner)
        {
            var p = new Vector2(x, y);
            float best = float.MaxValue;
            bool inside = false;
            Vector2 prev = StarPoint(9, outer, inner);
            for (int i = 0; i < 10; i++)
            {
                Vector2 a = prev, b = StarPoint(i, outer, inner);
                prev = b;
                Vector2 ab = b - a, ap = p - a;
                float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, (ap - ab * t).sqrMagnitude);
                if ((a.y > p.y) != (b.y > p.y) && p.x < a.x + (p.y - a.y) * (b.x - a.x) / (b.y - a.y))
                    inside = !inside;
            }
            float dist = Mathf.Sqrt(best);
            return inside ? -dist : dist;
        }

        static Vector2 StarPoint(int i, float outer, float inner)
        {
            float r = (i & 1) == 0 ? outer : inner;
            float a = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
            return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
        }

        // signed distance (pixels, negative inside) to a rounded rectangle w x h, corner radius r, raised by dy
        static float RoundRect(float x, float y, float w, float h, float r, float dy)
        {
            float cx = Mathf.Clamp(x, r, w - r), cy = Mathf.Clamp(y, r + dy, h - r + dy);
            return new Vector2(x - cx, y - cy).magnitude - r;
        }

        // a key in the game's style: the grey body (lighter at the top) over its darker bottom edge, and a drawn symbol
        static Texture2D MakeKey(int w, int h, float roundness, Glyph glyph)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[w * h];
            float pad = 2f, bw = w - 2f * pad, bh = h - 2f * pad;
            float r = bh * roundness, bevel = bh * 0.06f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float fx = x + 0.5f - pad, fy = y + 0.5f - pad;          // y up (texture row 0 is the bottom)
                    float aOuter = Mathf.Clamp01(0.5f - RoundRect(fx, fy, bw, bh, r, 0f));
                    float aBody = Mathf.Clamp01(0.5f - RoundRect(fx, fy, bw, bh - bevel, Mathf.Min(r, (bh - bevel) * 0.5f), bevel));
                    Color c = Color.Lerp(KeyEdge, Color.Lerp(KeyBottom, KeyTop, Mathf.Clamp01(fy / bh)), aOuter > 0f ? aBody / aOuter : 0f);
                    c = Color.Lerp(c, Symbol, GlyphCover(glyph, fx - bw * 0.5f, fy - (bh + bevel) * 0.5f, bh));
                    c.a = aOuter;
                    px[y * w + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        static TMPro.TMP_FontAsset GameFont()
        {
            var fm = global::Dpr.Message.FontManager.Instance;
            return fm != null ? fm.GetFontAsset() : null;
        }

        static RectTransform At(Transform parent, string name, Rect r)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = r.position;
            rt.sizeDelta = r.size;
            return rt;
        }

        TMPro.TextMeshProUGUI GameText(Transform parent, Rect r, string text, float size, Color color, TMPro.TextAlignmentOptions align)
        {
            var t = At(parent, "Text", r).gameObject.AddComponent<TMPro.TextMeshProUGUI>();
            var font = GameFont();
            if (font != null)
                t.font = font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.richText = false;
            t.raycastTarget = false;
            t.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            t.overflowMode = TMPro.TextOverflowModes.Overflow;
            return t;
        }

        // the drop-down: the game's window, a row per entry with its key and name, the game's selection bar under a pressed row
        void BuildPanel()
        {
            panelBuilt = true;
            builtLang = Lang;
            // (the game's dynamic font gets the words' characters first: Japanese, Korean, Chinese)
            var fmInfo = global::Dpr.Message.FontManager.Instance != null ? global::Dpr.Message.FontManager.Instance.GetFontAssetInfo() : null;
            if (fmInfo != null)
            {
                var all = new System.Text.StringBuilder();
                foreach (var t in Words.Values)
                    if (t == (Words.TryGetValue(Lang, out var cur) ? cur : Words[2]))
                        foreach (var w in t)
                            all.Append(w);
                all.Append("0123456789XYLRBZ\u2212: ");
                fmInfo.AddCharacters(all.ToString());
            }
            Layout();
            float s = S;
            var whole = At(root.transform, "Panel", new Rect(0f, 0f, Screen.width, Screen.height));
            panelRoot = whole.gameObject;
            var ui = global::Dpr.UI.UIManager.Instance;
            Sprite win = null, bar = null;
            if (ui != null)
            {
                try { win = ui.GetAtlasSprite(SpriteAtlasID.SHAREDUI, "cmn_wd_context_01_01"); } catch { win = null; }
                try { bar = ui.GetAtlasSprite(SpriteAtlasID.SHAREDUI, "cmn_bt_context_01_body"); } catch { bar = null; }
            }
            var bg = At(whole, "Window", panelRect).gameObject.AddComponent<UnityEngine.UI.Image>();
            bg.raycastTarget = false;
            if (win != null)
            {
                bg.sprite = win;
                bg.type = UnityEngine.UI.Image.Type.Sliced;
                bg.pixelsPerUnitMultiplier = 1f / Mathf.Max(s, 0.1f);   // (the borders at the game's UI scale)
            }
            else
                bg.color = new Color32(0xFA, 0xFA, 0xFA, 0xFF);
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                Rect rr = rowRects[i];
                var hl = At(whole, "Highlight", rr).gameObject.AddComponent<UnityEngine.UI.Image>();
                hl.raycastTarget = false;
                if (bar != null)
                {
                    hl.sprite = bar;
                    hl.type = UnityEngine.UI.Image.Type.Sliced;
                    hl.pixelsPerUnitMultiplier = 1f / Mathf.Max(s, 0.1f);
                }
                else
                    hl.color = new Color32(0x95, 0xBB, 0xF7, 0xFF);
                hl.enabled = false;
                rowHighlights.Add(hl);
                // the key: the game's own icon where it has one, else a key drawn in its style with the name on it
                float icon = 48f * s;
                var iconRect = new Rect(rr.x + 14f * s, rr.y + (rr.height - icon) * 0.5f, icon, icon);
                Sprite keySprite = null;
                if (ui != null && row.key.Length > 0)
                {
                    SharedSpriteID id = row.key == "X" ? SharedSpriteID.KEY_X : row.key == "R" ? SharedSpriteID.KEY_R : row.key == "B" ? SharedSpriteID.KEY_B
                        : row.key == "Y" ? SharedSpriteID.KEY_Y : row.key == "L" ? SharedSpriteID.KEY_L : (SharedSpriteID)(-1);
                    if ((int)id >= 0)
                        try { keySprite = ui.GetSharedSprite(id); } catch { keySprite = null; }
                }
                if (keySprite != null)
                {
                    var ki = At(whole, "Key", iconRect).gameObject.AddComponent<UnityEngine.UI.Image>();
                    ki.sprite = keySprite;
                    ki.preserveAspect = true;
                    ki.raycastTarget = false;
                }
                else if (row.key.Length > 0)
                {
                    bool wide = row.key.Length > 1;
                    var kr = wide ? new Rect(iconRect.x - 6f * s, iconRect.y, icon + 12f * s, icon) : iconRect;
                    var key = At(whole, "Key", kr).gameObject.AddComponent<RawImage>();
                    key.texture = wide ? gameWideKeyTex : gameKeyTex;
                    key.raycastTarget = false;
                    GameText(key.transform, new Rect(0f, kr.height * 0.05f, kr.width, kr.height), row.key, kr.height * 0.5f, Symbol,
                        TMPro.TextAlignmentOptions.Center).fontStyle = TMPro.FontStyles.Bold;
                }
                float text = row.key.Length > 0 || rows.Exists(o => o.key.Length > 0) ? 80f * s : 24f * s;
                var label = GameText(whole, new Rect(rr.x + text, rr.y, rr.width - text - 10f * s, rr.height), RowText(row), 40f * s, MenuText,
                    TMPro.TextAlignmentOptions.Left);
                label.enableAutoSizing = true;              // (a long word gets smaller)
                label.fontSizeMax = 40f * s;
                label.fontSizeMin = 24f * s;
                rowLabels.Add(label);
            }
        }
    }
}
#endif
