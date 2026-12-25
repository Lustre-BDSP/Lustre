#if !SWITCH
// One mouse button without Unity's stuck state (PcMouseButtons reads them). A click that goes down and up within one frame leaves
// Input.GetMouseButton true until the NEXT release, and the press in between is reported nowhere: every click after a very short one
// was lost, however long it was held (7000.0.0b2 on Linux: 19 of 180 presses at 30 frames a second, one after each such click).
// Unity's event queue has every press; it is asked only while the state is stuck. No Unity types here: tools/tests/test_mouse_button.py.
namespace PcPlatform
{
    public sealed class PcMouseButton
    {
        public bool Held { get; private set; }
        public bool Down { get; private set; }
        public bool Up { get; private set; }
        /// <summary>Unity's state is stuck: pass it the queue's events (Queue) until it is not.</summary>
        public bool Stuck { get; private set; }

        bool queued, queueHeld, seen;

        /// <summary>A press or release from the event queue; before the frame's Step.</summary>
        public void Queue(bool down)
        {
            if (!Stuck) return;
            queueHeld = down;
            if (down) queued = seen = true;
        }

        /// <summary>Once a frame, with Unity's GetMouseButtonDown, GetMouseButtonUp and GetMouseButton.</summary>
        public void Step(bool down, bool up, bool held)
        {
            bool before = Held;
            if (!Stuck)
            {
                Down = down;
                Held = held || down;
                if (down && up)
                {
                    Stuck = true;
                    queued = queueHeld = seen = false;
                }
            }
            else
            {
                // (the release of a press nobody reported is that press)
                Down = down || queued || (up && !seen);
                Held = Down || queueHeld;
                queued = false;
                if (!held)
                    Stuck = queueHeld = false;
            }
            Up = before && !Held;
        }
    }
}
#endif
