#if !SWITCH
// PC platform layer: the built-in pipeline's lighting variables under the Universal Render Pipeline.
//
// The game's shaders (recovered from the Switch build, setup/data/shaders) were written for Unity's built-in pipeline: their
// lighting reads _WorldSpaceLightPos0 (the main light's direction, w = 0 for a directional light) and _LightColor0 (its colour x
// intensity), which the built-in pipeline sets for every ForwardBase pass. URP does not set them. So that the recovered lighting
// code runs unchanged - the same look - this sets them before each camera renders, from the light URP takes as its main light
// (RenderSettings.sun when set, else the brightest directional light). Under the built-in pipeline it does nothing.
//
// Shadow settings the game changes per scene through QualitySettings - shadowDistance (EnvironmentController: each scene's
// _ShadowDistance, small or 0 indoors) and shadowResolution (battle, contests) - are the built-in pipeline's: PcShadowSettings
// applies them the URP way (a ShadowsVolumeOverride volume, the asset's shadow map size) before each camera (the game's calls go
// to it through the edit layer's api_retarget). shadowNearPlaneOffset has no URP counterpart.
using UnityEngine;
using UnityEngine.Rendering;

namespace PcPlatform
{
    public static class PcBuiltinLighting
    {
        static readonly int LightPos = Shader.PropertyToID("_WorldSpaceLightPos0");
        static readonly int LightColor = Shader.PropertyToID("_LightColor0");
        static Light main;
        static int mainFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
            UnityEngine.Debug.Log("[PcPlatform] URP lighting: installed; pipeline now " + Describe());
        }

        // debugging the URP port: urp_shadows=0 switches URP's shadows off for the run, urp_diag=1 logs what each camera gets
        static int debugRead = -1;
        static bool diag;

        static void Debugging()
        {
            debugRead = 1;
            diag = PcSettingsIni.Get("urp_diag") == "1";
            shadowsOff = PcSettingsIni.Get("urp_shadows") == "0";
            if (shadowsOff)
                UnityEngine.Debug.Log("[PcPlatform] URP: shadows off (urp_shadows=0)");
        }

        static bool shadowsOff;

        // the shadow distance / resolution go through PcShadowSettings (URP's way: a volume override, the asset's shadow map size);
        // the game code calls it itself (api_retarget) and leaves QualitySettings alone. (Until 2026-12-19 this also handed over
        // QualitySettings changes, for a player built from uDPR's source; Lustre's players run the generated game code, where that
        // never fired, and it read the members Unity 7 made obsolete.)
        static void SyncShadowSettings()
        {
            PcShadowSettings.Off = shadowsOff;
            PcShadowSettings.Apply();
        }

        static void Diag(Camera camera, Light light)
        {
            int f = Time.frameCount;
            if (f % 300 != 0)
                return;                                   // every camera of every 300th frame
            var data = camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            UnityEngine.Debug.Log("[PcPlatform] URP diag f" + f + " camera " + camera.name + " depth " + camera.depth + " mask 0x" + camera.cullingMask.ToString("x")
                + " type " + (data != null ? data.renderType.ToString() : "-") + " stack " + (data != null && data.renderType == UnityEngine.Rendering.Universal.CameraRenderType.Base ? data.cameraStack.Count : 0)
                + " target " + (camera.targetTexture != null ? camera.targetTexture.name + " " + camera.targetTexture.width + "x" + camera.targetTexture.height : "screen")
                + " clear " + camera.clearFlags + " bg " + camera.backgroundColor
                + " | light " + (light != null ? light.name + " " + light.color + " x" + light.intensity + " fwd " + light.transform.forward + " shadows " + light.shadows + " bias " + light.shadowBias + " normalBias " + light.shadowNormalBias + " near " + light.shadowNearPlane : "none")
                + " | _LightColor0 " + Shader.GetGlobalVector(LightColor) + " _WorldSpaceLightPos0 " + Shader.GetGlobalVector(LightPos)
                + " _GlobalLightPower " + Shader.GetGlobalFloat("_GlobalLightPower") + " _VertexColorScale " + Shader.GetGlobalFloat("_VertexColorScale")
                + " _ShadowColor " + Shader.GetGlobalVector("_ShadowColor") + " shadows (" + PcShadowSettings.Describe() + ")" + " ambient " + RenderSettings.ambientLight + " " + RenderSettings.ambientMode);
            if (f % 1500 == 0 && (camera.name == "Main Camera" || camera.name == "BattleCamera_Main"))
                DiagKeywords();
        }

        static string Describe()
        {
            var p = GraphicsSettings.currentRenderPipeline;
            return (p != null ? p.name : "null") + " (default " + (GraphicsSettings.defaultRenderPipeline != null ? GraphicsSettings.defaultRenderPipeline.name : "null")
                + ", quality " + QualitySettings.GetQualityLevel() + " " + (QualitySettings.renderPipeline != null ? QualitySettings.renderPipeline.name : "null") + ")";
        }

        static bool firstCall = true;

        // the keywords the recovered shaders choose their program by: globally enabled ones, and those of a few field materials
        static void DiagKeywords()
        {
            var global = new System.Text.StringBuilder();
            foreach (var k in Shader.enabledGlobalKeywords)
                global.Append(k.name).Append(' ');
            UnityEngine.Debug.Log("[PcPlatform] URP diag global keywords: " + global);
            var sunLight = RenderSettings.sun;
            int sunMask = sunLight != null ? sunLight.cullingMask : -1;
            var perLayer = new System.Collections.Generic.Dictionary<int, int>();
            foreach (var r in Object.FindObjectsByType<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.shadowCastingMode == ShadowCastingMode.Off)
                    continue;
                int layer = r.gameObject.layer;
                perLayer[layer] = perLayer.TryGetValue(layer, out int c) ? c + 1 : 1;
                if ((sunMask & (1 << layer)) == 0 && perLayer[layer] <= 8)
                    UnityEngine.Debug.Log("[PcPlatform] URP diag caster outside the sun's mask: layer " + layer + " " + PathOf(r.transform) + " mode " + r.shadowCastingMode
                        + " shader " + (r.sharedMaterial != null && r.sharedMaterial.shader != null ? r.sharedMaterial.shader.name : "-") + " bounds " + r.bounds.center + " " + r.bounds.size);
            }
            var recv = new System.Collections.Generic.Dictionary<string, int[]>();
            foreach (var r in Object.FindObjectsByType<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.sharedMaterial == null || r.sharedMaterial.shader == null)
                    continue;
                string key = r.sharedMaterial.shader.name + " layer " + r.gameObject.layer;
                if (!recv.TryGetValue(key, out var rc))
                    recv[key] = rc = new int[2];
                rc[r.receiveShadows ? 1 : 0]++;
            }
            foreach (var kv in recv)
                UnityEngine.Debug.Log("[PcPlatform] URP diag receive shadows: " + kv.Key + " off " + kv.Value[0] + " on " + kv.Value[1]);
            var counts = new System.Text.StringBuilder();
            foreach (var kv in perLayer) counts.Append(kv.Key).Append(':').Append(kv.Value).Append(' ');
            UnityEngine.Debug.Log("[PcPlatform] URP diag shadow casters per layer: " + counts + "(sun mask 0x" + sunMask.ToString("x") + ")");
            foreach (var l in Object.FindObjectsByType<Light>())
                if (l.type == LightType.Directional)
                    UnityEngine.Debug.Log("[PcPlatform] URP diag light " + l.name + " enabled " + l.isActiveAndEnabled + " mask 0x" + l.cullingMask.ToString("x")
                        + " x" + l.intensity + " " + l.color + " shadows " + l.shadows + " bias " + l.shadowBias + " normalBias " + l.shadowNormalBias
                        + " fwd " + l.transform.forward + " sun " + (RenderSettings.sun == l) + " path " + PathOf(l.transform));
            var seen = new System.Collections.Generic.HashSet<Material>();
            int n = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>())
            {
                var m = r.sharedMaterial;
                if (m == null || m.shader == null || !m.shader.name.Contains("Map") || !seen.Add(m))
                    continue;
                var kw = new System.Text.StringBuilder();
                foreach (var k in m.enabledKeywords)
                    kw.Append(k.name).Append(' ');
                var declared = new System.Text.StringBuilder();
                foreach (var k in m.shader.keywordSpace.keywords)
                    declared.Append(k.name).Append(k.isOverridable ? "(g) " : " ");
                UnityEngine.Debug.Log("[PcPlatform] URP diag material " + m.name + " shader " + m.shader.name + " keywords: " + kw
                    + (n == 0 ? " | declared: " + declared : ""));
                if (++n >= 6)
                    break;
            }
        }

        static string PathOf(Transform t)
        {
            string p = t.name;
            for (var x = t.parent; x != null; x = x.parent)
                p = x.name + "/" + p;
            return p;
        }

        static void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            if (firstCall)
            {
                firstCall = false;
                UnityEngine.Debug.Log("[PcPlatform] URP lighting: first camera " + camera.name + "; pipeline " + Describe());
            }
            if (GraphicsSettings.currentRenderPipeline == null)
                return;
            if (debugRead < 0)
                Debugging();
            SyncShadowSettings();
            var light = MainLight();
            if (light == null)
            {
                Shader.SetGlobalVector(LightPos, Vector4.zero);
                Shader.SetGlobalVector(LightColor, Vector4.zero);
                if (diag)
                    Diag(camera, null);
                return;
            }
            Vector3 toLight = -light.transform.forward;
            Shader.SetGlobalVector(LightPos, new Vector4(toLight.x, toLight.y, toLight.z, 0f));
            Color c = light.color * light.intensity;      // gamma colour space: as the built-in pipeline passes it
            Shader.SetGlobalVector(LightColor, new Vector4(c.r, c.g, c.b, c.a));
            if (diag)
                Diag(camera, light);
        }

        // URP's choice of main light, looked up once per frame
        static Light MainLight()
        {
            if (mainFrame == Time.frameCount)
                return main;
            mainFrame = Time.frameCount;
            var sun = RenderSettings.sun;
            if (sun != null && sun.isActiveAndEnabled && sun.type == LightType.Directional)
                return main = sun;
            main = null;
            foreach (var l in Object.FindObjectsByType<Light>())
                if (l.isActiveAndEnabled && l.type == LightType.Directional && (main == null || l.intensity > main.intensity))
                    main = l;
            return main;
        }
    }
}
#endif
