// Clean-room implementation (pilot 3, batch 3) - written from pilot3/interface + pilot3/specs only.
using UnityEngine;

namespace Dpr.UI
{
    public partial class UIManager
    {
        // Spec: Dpr.UI.UIManager.ScreenScaled
        public static void ScreenScaled(ref Vector2 v)
        {
            float scale = global::PcPlatform.PcSafeArea.Scale;
            v.x *= scale;
            v.y *= scale;
        }
    }
}
