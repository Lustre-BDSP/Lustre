// Clean-room implementation (pilot 2, batch 2). Written from specs/Dpr.DigFossil.DigInput.TouchPos.spec.md and
// interface/Dpr.DigFossil.DigInput.interface.md only.
using UnityEngine;

namespace Dpr.DigFossil
{
    public static partial class DigInput
    {
        public static Vector2 TouchPos
        {
            get
            {
                // Ours: the mouse counts as a touch.
                if (global::PcPlatform.PcMouseTouch.touchCount < 1)
                    return Vector2.zero;
                Touch touch = global::PcPlatform.PcMouseTouch.GetTouch(0);
                Vector2 position = touch.position;
                position.y -= Screen.height;
                return position;
            }
        }
    }
}
