#if !SWITCH
// The physical mouse's buttons for everything that reads them (menus, click-to-walk, the touch-screen games, the camera): Unity's own
// state loses the press after a very short click, see PcMouseButton. PcMouseUi.Apply steps it every frame.
using UnityEngine;

namespace PcPlatform
{
    public static class PcMouseButtons
    {
        static readonly PcMouseButton[] buttons = { new PcMouseButton(), new PcMouseButton(), new PcMouseButton() };
        static int frame = -1;
        static Listener listener;

        public static bool Held(int button) { Step(); return buttons[button].Held; }
        public static bool Down(int button) { Step(); return buttons[button].Down; }
        public static bool Up(int button) { Step(); return buttons[button].Up; }

        public static void Step()
        {
            if (frame == Time.frameCount)
                return;
            frame = Time.frameCount;
            bool stuck = false;
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i].Step(Input.GetMouseButtonDown(i), Input.GetMouseButtonUp(i), Input.GetMouseButton(i));
                stuck |= buttons[i].Stuck;
            }
            if (stuck && listener == null)
            {
                var go = new GameObject("PcMouseButtons") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(go);
                listener = go.AddComponent<Listener>();
                listener.useGUILayout = false;
            }
            if (listener != null && listener.enabled != stuck)
                listener.enabled = stuck;               // (OnGUI costs a little every frame: only while it is needed)
        }

        sealed class Listener : MonoBehaviour
        {
            void OnGUI()
            {
                var e = Event.current;
                // (a frame's events come before its updates; one already stepped is over)
                if (frame == Time.frameCount || e.button < 0 || e.button >= buttons.Length)
                    return;
                if (e.rawType == EventType.MouseDown)
                    buttons[e.button].Queue(true);
                else if (e.rawType == EventType.MouseUp)
                    buttons[e.button].Queue(false);
            }
        }
    }
}
#endif
