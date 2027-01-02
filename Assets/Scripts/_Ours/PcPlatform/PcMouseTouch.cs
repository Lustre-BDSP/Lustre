#if !SWITCH
// PC platform layer: the mouse as the touch screen.
// The game reads the Switch touch screen through Unity's Input.touchCount / Input.GetTouch (the Pokétch and its apps, the
// Underground fossil dig, the badge case via UITouchInputController); on PC Unity reports no touches for a mouse, so those call
// sites read this instead: a real touch screen when there is one, else the left mouse button as one finger (Began on the press
// frame, Moved / Stationary while held, Ended on the release frame), at the mouse position in the same screen pixels Unity gives
// touches. settings.ini mouse_touch=0 turns it off; a scripted test run (-pcinput) ignores the physical mouse like the keys.
using UnityEngine;

namespace PcPlatform
{
    public static class PcMouseTouch
    {
        static int frame = -1;
        static bool has;
        static Touch current;
        static Vector2 lastPos;
        static int enabled = -1;
        static bool mouseDown;      // the mouse's touch began and has not ended
        static bool waitPress;      // it was handed to a finger / turned off: the mouse touches again only from a new press

        static bool Enabled
        {
            get
            {
                if (enabled < 0)
                {
                    string v = PcSettingsIni.Get("mouse_touch");
                    enabled = v != null && v.Trim() == "0" ? 0 : 1;
                    PcConfig.Log("touch screen: " + (enabled == 1 ? "the left mouse button touches" : "mouse off")
                        + " (settings.ini mouse_touch=0 / 1)");
                }
                return enabled == 1;
            }
        }

        static void Sample()
        {
            if (frame == Time.frameCount)
                return;
            frame = Time.frameCount;
            has = false;
            // the touch controls own the fingers: the game touches with their pointer finger only (not with a finger on a button)
            if (PcTouchControls.Enabled)
            {
                if (PcTouchControls.GameTouch(out current))
                {
                    has = true;
                    if (mouseDown) { mouseDown = false; waitPress = true; }   // (the finger takes the one touch over)
                    return;
                }
                if (PcTouchControls.AnyFinger || Input.touchCount > 0)
                {
                    HandOff();
                    return;
                }
            }
            if (Input.touchCount > 0 || !Enabled || PcInput.Scripted && !PcMouseUi.RealMouse)
            {
                HandOff();
                return;
            }
            Vector2 pos = Input.mousePosition;
            TouchPhase phase;
            if (waitPress && !PcMouseButtons.Down(0))
            {
                lastPos = pos;                                  // (still held since it was handed over: no touch until a new press)
                return;
            }
            waitPress = false;
            if (PcMouseButtons.Down(0))
                phase = TouchPhase.Began;
            else if (PcMouseButtons.Held(0))
                phase = (pos - lastPos).sqrMagnitude > 0.01f ? TouchPhase.Moved : TouchPhase.Stationary;
            else if (PcMouseButtons.Up(0))
                phase = TouchPhase.Ended;
            else
            {
                lastPos = pos;
                return;
            }
            current = new Touch
            {
                fingerId = 0,
                position = pos,
                rawPosition = pos,
                deltaPosition = phase == TouchPhase.Began ? Vector2.zero : pos - lastPos,
                deltaTime = Time.unscaledDeltaTime,
                tapCount = 1,
                phase = phase,
                type = TouchType.Direct,
                pressure = 1f,
                maximumPossiblePressure = 1f,
            };
            has = true;
            lastPos = pos;
            mouseDown = phase != TouchPhase.Ended;
        }

        // the mouse's touch, if one is down, ends (Canceled at its last position) as something else takes over
        static void HandOff()
        {
            if (!mouseDown)
                return;
            mouseDown = false;
            waitPress = true;
            current = new Touch
            {
                fingerId = 0,
                position = lastPos,
                rawPosition = lastPos,
                deltaPosition = Vector2.zero,
                deltaTime = Time.unscaledDeltaTime,
                tapCount = 1,
                phase = TouchPhase.Canceled,
                type = TouchType.Direct,
                pressure = 0f,
                maximumPossiblePressure = 1f,
            };
            has = true;
        }

        public static int touchCount
        {
            get
            {
                Sample();
                return Input.touchCount > 0 && !PcTouchControls.Enabled ? Input.touchCount : (has ? 1 : 0);
            }
        }

        public static Touch GetTouch(int index)
        {
            Sample();
            return Input.touchCount > 0 && !PcTouchControls.Enabled ? Input.GetTouch(index) : current;
        }
    }
}
#endif
