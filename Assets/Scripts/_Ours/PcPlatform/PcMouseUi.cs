#if !SWITCH
// PC platform layer: the mouse in menus, messages and battles. NOT shipped code (the Switch game has no pointer there).
//
// Outside free field control - a window open (UIManager's current window), a battle, a message or an event, the title screen -
// the mouse acts as pad buttons, so every menu reacts as it does to a pad: the left button is A (on a key-guide item - "B Back",
// "Y Sort" - that item's button) and the right button B (held
// while the mouse button is held), each wheel notch one Up / Down tap. In free field control the buttons do nothing here (the
// left button walks - PcMouseWalk, settings.ini mouse_walk=0 off - except over the Pokétch, where it is its touch screen;
// the right button is B, the run button); the wheel never walks.
// Hover - the pointer selecting what it is over - is per window (PcMouseHover adapters), only while the mouse moves, so pad and
// keyboard play is not disturbed. A click's A starts one sample after the press, so the hovered item is selected before A.
//
// settings.ini mouse_ui=0 turns it off. A scripted test run (-pcinput) ignores the physical mouse; its steps `mouse <x> <y>`,
// `click <L|R> [<x> <y>]`, `mousebutton <L|R> <down|up>` and `wheel <notches>` (PcInput) drive a virtual one (pixels from the top
// left of the game window).
using Dpr.UI;
using nn.hid;
using UnityEngine;

namespace PcPlatform
{
    public static class PcMouseUi
    {
        static int enabled = -1;

        public static bool Enabled
        {
            get
            {
                if (enabled < 0)
                {
                    string v = PcSettingsIni.Get("mouse_ui");
                    enabled = v != null && v.Trim() == "0" ? 0 : 1;
                    PcConfig.Log("mouse in menus and battles: " + (enabled == 1 ? "on" : "off") + " (settings.ini mouse_ui=0 / 1)");
                }
                return enabled == 1;
            }
        }

        // ---- the pointer: the physical mouse, or the scripted one in a test run
        static Vector2 scriptPos = new Vector2(-1f, -1f);
        static bool scriptLeft, scriptRight;
        static int scriptWheel;
        static Vector2 lastPos = new Vector2(float.NaN, float.NaN);

        // (tests: the physical mouse in a scripted run too, moved by a program outside that reads the steps in the log - PcTestSettings)
        internal static bool RealMouse;
        static bool Virtual => PcInput.Scripted && !RealMouse;

        // Unity screen pixels (origin bottom left)
        // (touch in use: the pointer finger of the touch controls - its taps are clicks, PcTouchControls)
        public static Vector2 Position => PcTouchControls.PointerActive ? PcTouchControls.PointerPos : Virtual ? scriptPos : (Vector2)Input.mousePosition;
        public static bool Left => PcTouchControls.PointerActive ? PcTouchControls.PointerLeft : Virtual ? scriptLeft : PcMouseButtons.Held(0);
        public static bool Right => !PcTouchControls.PointerActive && (Virtual ? scriptRight : PcMouseButtons.Held(1));
        // the pointer moved this frame (hover acts only then)
        public static bool Moved { get; private set; }

        // (PcInput's steps; x, y from the top left)
        internal static void ScriptMove(float x, float y)
        {
            PcTouchControls.MouseUsed();
            if (RealMouse) { UnityEngine.Debug.Log("[PcInput] realmouse move " + Mathf.RoundToInt(x) + " " + Mathf.RoundToInt(y)); return; }
            scriptPos = new Vector2(x, Screen.height - 1 - y);
        }
        internal static void ScriptButton(bool right, bool down)
        {
            if (RealMouse) { UnityEngine.Debug.Log("[PcInput] realmouse " + (down ? "down " : "up ") + (right ? "3" : "1")); return; }
            if (right) scriptRight = down; else scriptLeft = down;
        }
        internal static void ScriptWheel(int notches) { scriptWheel += notches; }

        // ---- the game's state
        // free field control: the player walks (no window, no battle, no message / event)
        public static bool FieldControl
        {
            get
            {
                // (the Pokétch is a window too, open while the player walks)
                var w = CurrentWindow;
                if ((w != null && !(w is PoketchWindow)) || PlayerWork.isBattling)
                    return false;
                return PcTest.Idle;
            }
        }

        public static UIWindow CurrentWindow
        {
            get
            {
                var ui = UIManager.Instance;
                return ui != null ? ui.GetCurrentUIWindow<UIWindow>() : null;
            }
        }

        // ---- per pad sample (PcHid.Sample, after the keyboard, pads and the test script)
        static int pendingWheel, tapPhase, aDelay;
        static bool leftHeldInUi;

        static int walkEnabled = -1;
        static bool WalkEnabled
        {
            get
            {
                if (walkEnabled < 0)
                {
                    string v = PcSettingsIni.Get("mouse_walk");
                    walkEnabled = v != null && v.Trim() == "0" ? 0 : 1;
                    PcConfig.Log("click-to-walk: " + (walkEnabled == 1 ? "on" : "off") + " (settings.ini mouse_walk=0 / 1)");
                }
                return walkEnabled == 1;
            }
        }

        public static void Apply(ref NpadButton buttons, ref int lx, ref int ly)
        {
            PcMouseButtons.Step();
            Vector2 pos = Position;
            Moved = !float.IsNaN(lastPos.x) && (pos - lastPos).sqrMagnitude > 0.25f && pos.x >= 0f;
            // a jump: the pointer landing somewhere at once - a touch screen sending its touches as mouse clicks (the Steam Deck in
            // Game Mode, Windows touch); a mouse or a trackpad moves in steps. A jump and the click after it select and press as
            // usual but do not show the cursor.
            bool jump = Moved && (pos - lastPos).magnitude > 60f * Mathf.Max(Screen.height, 1) / 1080f;
            if (jump)
                jumpSamples = 4;
            else if (jumpSamples > 0)
                jumpSamples--;
            lastPos = pos;
            int wheel;
            if (Virtual)
            {
                wheel = scriptWheel;
                scriptWheel = 0;
            }
            else
                wheel = Mathf.RoundToInt(Input.mouseScrollDelta.y);
            bool left = Left;
            // (down, up and down again between two looks is a new press)
            bool leftPressed = left && (!prevLeft || !Virtual && !PcTouchControls.PointerActive && PcMouseButtons.Down(0));
            prevLeft = left;
            bool right = Right;
            bool rightPressed = right && !prevRight;
            prevRight = right;
            // the cursor shows while the mouse is used, hides when a pad / the keyboard is (their input is all that is in
            // buttons / lx / ly so far)
            bool touch = PcTouchControls.PointerActive;
            bool tapLike = jumpSamples > 0 && !rightPressed && wheel == 0;
            PcMouseCursor.Note(!touch && !tapLike && (Moved || leftPressed || rightPressed || wheel != 0),
                touch || tapLike || buttons != 0 || Mathf.Abs(lx) > 8000 || Mathf.Abs(ly) > 8000);
            if (!Enabled || PcTextInput.Captures)
                return;     // (the in-game keyboard has the pointer: its own hit tests, and its closing press is not the game's)
            bool ui = !FieldControl;
            if ((Moved || leftPressed) && ui)
                PcMouseHover.Update(pos);
            // the field: click-to-walk, the right button as B (run)
            // (a hold that began in the field and is still down - a zone border, a door, a town's entry script take control for
            // a moment - pauses and goes on when the field is back; letting go meanwhile ends it)
            if (ui && left)
                PcMouseWalk.Pause();
            else if (ui)
                PcMouseWalk.Cancel();
            else
            {
                if (WalkEnabled && !PcDigPage.Open)
                    PcMouseWalk.Apply(ref buttons, ref lx, ref ly, pos, leftPressed, left);
                if (Right)
                    buttons |= NpadButton.B;
            }
            PcMouseWalk.ApplyTurn(ref lx, ref ly);
            // the left button counts as A only if it went down in a menu (a press begun in the field - the Pokétch, a walk - does
            // not turn into A when a window opens under it)
            // (a press that leaves the menu state - its A closed the dialogue - is over: the script's last frames flick between
            // states, and A coming back would start the same dialogue again)
            // (a tap's or a quick click's short hold may end before its A is decided: it stays pending for that one decision - a few
            // samples at most - and gives one A)
            bool tapPending = leftHeldInUi && !aSent && Time.frameCount - pressFrame <= 8;
            if (!ui || (!left && !tapPending))
                leftHeldInUi = false;
            else if (ui && leftPressed && PcMouseHover.KeyguideAt(pos, out NpadButton guide))
            {
                // the key guide's item: its button (B Back, Y Sort, R Save ...), held a moment as a pad's quick press
                keyPulse = guide;
                keyPulseUntil = Time.unscaledTime + 0.12f;
                keyPulseOwner = CurrentWindow;
            }
            else if (ui && leftPressed && !PcMouseHover.HandleClick(pos))     // (an arrow / a tab the window handled: no A)
            {
                leftHeldInUi = true;
                aSent = false;
                // (a touch tap: two samples, so the windows' hover has looked under it before its A is decided)
                tapOnly = PcTouchControls.PointerActive;
                aDelay = tapOnly ? 2 : 1;
                pressFrame = Time.frameCount;
                pressWindow = CurrentWindow;
            }
            if (leftHeldInUi && ui && PcMouseHover.LeftIsTouch)
                leftHeldInUi = false;                           // (also not when that press closes the case)
            // A starts one sample after the press: the press made hover due, so the item under the pointer is selected first
            // whatever order a window checks hover and A in
            if (leftHeldInUi && ui && !Stirring)     // (stirring: the button stirs, no A)
            {
                if (aDelay > 0)
                    aDelay--;
                else if (tapOnly && !aSent && CurrentWindow != pressWindow || PcMouseHover.HitFrame < pressFrame
                    && (PcMouseHover.PlaceFrame >= pressFrame || (tapOnly && !NothingToHit(pos) || CurrentWindow is ContextMenuWindow) && !DialogueOpen))
                {
                    // touch: a tap on nothing (no item, button, key icon - and no dialogue to move on) does nothing; the mouse
                    // the same in a list of answers (a click beside Yes and No was a Yes: the answer the cursor stood on).
                    // And a tap does nothing when another window came or went between it and its A: it was not meant for that one
                    leftHeldInUi = false;
                    if (PcInput.Scripted)
                        UnityEngine.Debug.Log("[PcPlatform] touch: a tap on nothing at " + pos + " in " + (CurrentWindow != null ? CurrentWindow.GetType().Name : "no window"));
                }
                else
                {
                    buttons |= NpadButton.A;
                    aSent = true;
                    if (!left)
                        leftHeldInUi = false;                   // (a pending tap: its one A given)
                }
            }
            if (Right && ui)
                buttons |= NpadButton.B;
            // the key guide's press belongs to the window it was clicked in: over once the field is back or another window has
            // the input (B Back closing the last window is not a B in the field)
            if (Time.unscaledTime < keyPulseUntil && (!ui || CurrentWindow != keyPulseOwner))
                keyPulseUntil = 0f;
            if (Time.unscaledTime < keyPulseUntil)
                buttons |= keyPulse;
            if (ui && wheel != 0)
            {
                if (!PcMouseHover.HandleScroll(Position, -wheel * 3)) pendingWheel += wheel;
            }
            else if (!ui)
                pendingWheel = 0;
            // one notch = one tap: pressed for a sample, released for a sample
            if (tapPhase == 1)
                tapPhase = 0;
            else if (pendingWheel != 0)
            {
                buttons |= pendingWheel > 0 ? NpadButton.Up : NpadButton.Down;
                pendingWheel -= pendingWheel > 0 ? 1 : -1;
                tapPhase = 1;
            }
        }

        // ---- stirring (Poffin cooking): the held pointer as a stick from a point on screen
        public static int StirFrame { get; private set; } = -10;
        public static bool Stirring => Time.frameCount - StirFrame <= 2;

        // the stick from the world point's place on screen to the held pointer (a finger, or the left button); false when none is held
        public static bool Stir(Vector3 world, out Vector2 stick)
        {
            stick = Vector2.zero;
            if (!Enabled)
                return false;
            StirFrame = Time.frameCount;
            Vector2 p;
            if (PcTouchControls.PointerActive)
            {
                if (!PcTouchControls.PointerHeld(out p))
                    return false;
            }
            else if (Left)
                p = Position;
            else
                return false;
            var cam = Camera.main;
            if (cam == null)
                return false;
            Vector3 c = cam.WorldToScreenPoint(world);
            Vector2 d = p - new Vector2(c.x, c.y);
            if (c.z <= 0f || d.magnitude < 12f * Mathf.Max(Screen.height, 1) / 1080f)
                return false;
            stick = d.normalized;
            return true;
        }

        static bool prevLeft, prevRight, tapOnly;

        // the press now down gives no A (PcMouseHover.TapSelects)
        internal static void DropPress() { leftHeldInUi = false; }

        // no window and no battle: the title, a movie, the credits. Nothing there can be hit and all of it waits for A, so a tap
        // anywhere is A. The field has the Pokétch as its window, also before the player owns one: beside it the same (the report on
        // the TV at the start of a new game, a fish that bites: neither is a message window, and both wait for A). And the pages
        // that only wait for A and ask nothing: named one by one, because on any other window a stray tap could choose something
        static bool NothingToHit(Vector2 at)
        {
            var w = CurrentWindow;
            if (w is UILevelUp || w is UIZukanRegister || w is UIPofinResult || w is UIContestInfo || w is UIContestPhoto || w is DialogWindow)
                return true;
            return !PlayerWork.isBattling && (w == null || w is PoketchWindow && !PcTouchControls.OverPoketch(at));
        }
        static int pressFrame;

        /// <summary>A message that its page closes itself waits for A now, such as "HP was restored" in the Bag: the message window does not say so.</summary>
        internal static void MessageWaits() { messageFrame = Time.frameCount; }
        static int messageFrame = -9;

        // a message (a dialogue, a sign) is open: a tap anywhere moves it on
        static bool DialogueOpen
        {
            get
            {
                // a message that takes an A. Field / battle talk: any open message (the script waits for the A itself). In a menu
                // window: only one waiting at a page break or one the player closes - not the window's description box (the
                // options' row help: never closed by A, the window's own A asks to save)
                var m = global::Dpr.MsgWindow.MsgWindowManager.Instance;
                if (m == null || m.MsgWindow == null || !m.MsgWindow.IsOpen)
                    return false;
                var w = CurrentWindow;
                if (Time.frameCount - messageFrame <= 2 && !(w is ContextMenuWindow))
                    return true;
                if (w == null || w is PoketchWindow || PlayerWork.isBattling && !(w is ContextMenuWindow))
                    return true;    // (a question with its answers in a battle: the tap has to be on an answer)
                if (!m.MsgWindow.IsEnabledInput)
                    return false;
                var state = m.MsgWindow.MsgState;
                return m.MsgWindow.IsEnabledCloseSelf || state == global::Dpr.MsgWindow.MsgWindowDataModel.MsgWindowState.Keywait
                    || state == global::Dpr.MsgWindow.MsgWindowDataModel.MsgWindowState.EnterKeywait;
            }
        }
        static int jumpSamples;
        static NpadButton keyPulse;
        static float keyPulseUntil;
        static UIWindow keyPulseOwner;
        static bool aSent;
        static UIWindow pressWindow;
    }
}
#endif
