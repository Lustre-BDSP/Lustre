#if !SWITCH
// Luminescent Platinum support: the pass-through shader for the depth of field and FXAA image effects.
// Source: not Luminescent's code (github.com/SaltContainer/Luminescent a8b0bf44 has no such patch) but its DATA: 2.2F's
// Dpr/shaders bundle leaves out Custom/DepthOfField and Custom/Fxaa (every other shader in it is byte-identical to vanilla's),
// so on Switch both effects drop out; this project builds its shaders from its own recovered set, hence the same result in code.
// Backported from uDPRE's Luminescent pack 1.3.13 (Lumi.Rendering of its player: UseLumiPassThrough).
using UnityEngine;

namespace Lumi
{
    public static class Rendering
    {
        static Shader passThrough;
        static bool missingTold;

        // SmartPoint.Rendering.DepthOfField.Build / Fxaa.Build, right after InstantiateMaterials: every material instance
        // gets the "UI/Custom" shader, so both effects pass the image through unchanged.
        public static void UseLumiPassThrough(Material[] materials)
        {
            if (materials == null)
                return;
            if (passThrough == null)
                passThrough = Shader.Find("UI/Custom");
            if (passThrough == null)
            {
                if (!missingTold) UnityEngine.Debug.LogWarning("[Lumi] UI/Custom shader not found - DoF / FXAA stay as shipped");
                missingTold = true;                      // (once: every camera asks again)
                return;
            }
            for (int i = 0; i < materials.Length; i++)
            {
                Material material = materials[i];
                if (material != null)
                    material.shader = passThrough;
            }
        }
    }
}
#endif
