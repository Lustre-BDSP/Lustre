#if !SWITCH
// PC platform layer: the game's shadow distance / resolution under the Universal Render Pipeline.
//
// The game sets QualitySettings.shadowDistance (EnvironmentController: each scene's _ShadowDistance, small or 0 indoors) and
// QualitySettings.shadowResolution (battles, contests). Those are the built-in pipeline's settings (obsolete in Unity 7). Since
// Unity 7 URP reads the shadow distance from the ShadowsVolumeOverride volume component: setting UniversalRenderPipelineAsset.
// shadowDistance has no effect. This is the one place both players apply the game's values the URP way:
//   shadowDistance     a global Volume of ours (highest priority, on every camera's Default volume layer) whose
//                      ShadowsVolumeOverride.maxShadowDistance is overridden with the game's value (0 = no shadows, as before)
//   shadowResolution   the URP asset's mainLightShadowmapResolution: the built-in pipeline's directional shadow map size per
//                      level (at this game's screen sizes); the asset's own value is put back when the game quits (editor Play)
// The game code calls these accessors directly (the edit layer's api_retarget redirects its QualitySettings shadow calls here).
// Before the game sets them they hold the project's quality level values (ProjectSettings/QualitySettings.asset, its one level
// "Ultra": shadowDistance 20, shadowResolution 2 = High - what the game read on the built-in pipeline; tools/tests
// test_shadow_defaults.py keeps the two in step). Nothing reads or writes QualitySettings' shadow members any more (obsolete
// since Unity 7, 2026-12-19): the resolution is the built-in level as a number, 0 Low .. 3 Very High (ShadowResolution's values;
// the game's IL passes the enum, an int32, to the same accessors).
//
// The PC options' Shadow Quality / Shadow Distance rows (PcQualityOptions) go on top:
//   Quality 0 Original   exactly the above (1 cascade, the game's map size, the asset's Medium soft-shadow filter)
//           1 High       4 cascades (ShadowsVolumeOverride.cascadeCount on the same volume), a 4096 shadow map at least, the High
//                        soft-shadow filter on the directional lights (the asset's default; a light with its own Hard shadows /
//                        own filter is switched to Soft / High and put back at Original)
//           2 Ultra      High + PCSS (percentage-closer soft shadows: edges that soften with the distance to the caster; the URP
//                        asset keeps the PCSS variants in the build, BdspUrp.Configure)
//   DistanceScale        the game's per-scene distance times this (1, 1.5, 2; 0 stays 0: no shadows indoors where the game has none)
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    public static class PcShadowSettings
    {
        // the project's quality level (see above)
        const float ProjectShadowDistance = 20f;
        const int ProjectShadowResolution = 2;
        static readonly string[] ResolutionNames = { "Low", "Medium", "High", "VeryHigh" };
        static float distance = ProjectShadowDistance;
        static int resolution = ProjectShadowResolution;
        static bool distanceSet, resolutionSet;
        // urp_shadows=0 (PcBuiltinLighting's debugging switch): no shadows whatever the game sets
        public static bool Off;
        // the PC options (PcQualityOptions.Apply): 0 Original, 1 High, 2 Ultra; the distance factor
        public static int Quality { get; private set; }
        public static float DistanceScale { get; private set; } = 1f;

        public static void SetQuality(int quality, float distanceScale)
        {
            quality = Mathf.Clamp(quality, 0, 2);
            distanceScale = Mathf.Clamp(distanceScale, 1f, 4f);
            if (quality == Quality && distanceScale == DistanceScale)
                return;
            Quality = quality;
            DistanceScale = distanceScale;
            lightsFrame = -1000;
            UnityEngine.Debug.Log("[PcPlatform] shadows: quality " + (quality == 0 ? "Original" : quality == 1 ? "High" : "Ultra") + ", distance x"
                + distanceScale.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Apply();
        }

        public static float shadowDistance
        {
            get { return distance; }
            set { if (!distanceSet || distance != value) UnityEngine.Debug.Log("[PcPlatform] shadows: distance " + value + " (game)"); distance = value; distanceSet = true; ApplyDistance(); }
        }

        public static int shadowResolution
        {
            get { return resolution; }
            set { if (!resolutionSet || resolution != value) UnityEngine.Debug.Log("[PcPlatform] shadows: resolution " + ResolutionName(value) + " (game)"); resolution = value; resolutionSet = true; ApplyResolution(); }
        }

        static string ResolutionName(int r) => r >= 0 && r < ResolutionNames.Length ? ResolutionNames[r] : r.ToString();

        // before each camera (PcBuiltinLighting): the volume / asset follow the current values (a scene load, a new asset)
        public static void Apply()
        {
            ApplyDistance();
            ApplyResolution();
            ApplyFilter();
        }

        static GameObject volumeObject;
        static ShadowsVolumeOverride shadows;

        static void ApplyDistance()
        {
            if (GraphicsSettings.currentRenderPipeline == null)
                return;
            if (shadows == null)
            {
                volumeObject = new GameObject("PcShadowSettings volume");
                volumeObject.hideFlags = HideFlags.HideAndDontSave;
                Object.DontDestroyOnLoad(volumeObject);
                var volume = volumeObject.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 10000f;
                var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.hideFlags = HideFlags.HideAndDontSave;
                shadows = profile.Add<ShadowsVolumeOverride>();
                volume.sharedProfile = profile;
            }
            float d = Off ? 0f : shadowDistance * DistanceScale;
            if (!shadows.maxShadowDistance.overrideState || shadows.maxShadowDistance.value != d)
                shadows.maxShadowDistance.Override(d);
            // cascades: Original leaves the project's own (BdspUrp_VolumeProfile: 1)
            if (Quality > 0)
            {
                if (!shadows.cascadeCount.overrideState || shadows.cascadeCount.value != 4)
                    shadows.cascadeCount.Override(4);
            }
            else if (shadows.cascadeCount.overrideState)
                shadows.cascadeCount.overrideState = false;
        }

        // what URP uses: the volume stack's shadow distance (the last camera's), the asset's main light shadow map size
        public static string Describe()
        {
            var stack = VolumeManager.instance != null ? VolumeManager.instance.stack : null;
            var o = stack != null ? stack.GetComponent<ShadowsVolumeOverride>() : null;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            return "game distance " + shadowDistance + " / URP stack maxShadowDistance " + (o != null ? o.maxShadowDistance.value.ToString() : "-")
                + ", game resolution " + ResolutionName(shadowResolution) + " / URP shadowmap " + (urp != null ? urp.mainLightShadowmapResolution.ToString() : "-")
                + ", cascades " + (o != null ? o.cascadeCount.value.ToString() : "-") + ", quality " + Quality + " distance x" + DistanceScale
                + ", filter " + (urp != null && SoftQualityField != null ? SoftQualityField.GetValue(urp) : "-") + " pcss " + (urp != null && PcssField != null ? PcssField.GetValue(urp) : "-")
                + ", sun " + Sun();
        }

        static string Sun()
        {
            var sun = RenderSettings.sun;
            if (sun == null)
                foreach (var l in Object.FindObjectsByType<Light>())
                    if (l.type == LightType.Directional && l.isActiveAndEnabled) { sun = l; break; }
            if (sun == null)
                return "none";
            return sun.name + " " + sun.shadows + (sun.TryGetComponent(out UniversalAdditionalLightData d) ? " own filter " + d.softShadowQuality : " (no URP light data)");
        }

        static UniversalRenderPipelineAsset saved;
        static int savedResolution;

        static void ApplyResolution()
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp))
                return;
            if (saved != urp)
            {
                saved = urp;
                savedResolution = urp.mainLightShadowmapResolution;
                savedSoft = SoftQualityField != null ? SoftQualityField.GetValue(urp) : null;
                savedPcss = PcssField != null ? PcssField.GetValue(urp) : null;
                Application.quitting -= Restore;
                Application.quitting += Restore;
            }
            int size = ShadowMapSize(shadowResolution);
            if (Quality > 0)
                size = Mathf.Max(size, 4096);
            if (urp.mainLightShadowmapResolution != size)
                urp.mainLightShadowmapResolution = size;
        }

        // the built-in pipeline's directional shadow map size per quality level (at this game's screen sizes)
        static int ShadowMapSize(int r)
        {
            switch (r)
            {
                case 0: return 512;      // Low
                case 1: return 1024;     // Medium
                case 2: return 2048;     // High
                default: return 4096;    // Very High
            }
        }

        static void Restore()
        {
            if (saved == null)
                return;
            saved.mainLightShadowmapResolution = savedResolution;
            if (savedSoft != null)
                SoftQualityField?.SetValue(saved, savedSoft);
            if (savedPcss != null)
                PcssField?.SetValue(saved, savedPcss);
        }

        // ---- the soft-shadow filter (High / Ultra) ---------------------------------------------------------------------------------
        // The asset's default filter for lights that use the pipeline's setting (the game's lights carry no URP light data), PCSS for the
        // main light (both internal to URP: its serialized fields). Lights with their own setting are switched and remembered.
        static readonly System.Reflection.FieldInfo SoftQualityField = typeof(UniversalRenderPipelineAsset).GetField("m_SoftShadowQuality",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Reflection.FieldInfo PcssField = typeof(UniversalRenderPipelineAsset).GetField("m_MainLightShadowsPCSS",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static object savedSoft, savedPcss;
        static int lightsFrame = -1000;
        struct LightWas { public LightShadows shadows; public SoftShadowQuality soft; public bool hadData; }
        static readonly System.Collections.Generic.Dictionary<Light, LightWas> changedLights = new System.Collections.Generic.Dictionary<Light, LightWas>();

        static void ApplyFilter()
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp) || saved != urp)
                return;
            if (Quality == 0 && changedLights.Count == 0 && lightsFrame == -1)
                return;                                          // Original, nothing of ours left to put back
            if (savedSoft != null && SoftQualityField != null)
            {
                object want = Quality > 0 ? (object)SoftShadowQuality.High : savedSoft;
                if (!Equals(SoftQualityField.GetValue(urp), want))
                    SoftQualityField.SetValue(urp, want);
            }
            if (savedPcss != null && PcssField != null)
            {
                // (the asset enables PCSS so the build keeps its variants; it applies only with the High filter, so High turns it
                // off and Original - Medium filter - leaves the asset's value)
                object want = Quality == 0 ? savedPcss : (object)(Quality >= 2);
                if (!Equals(PcssField.GetValue(urp), want))
                    PcssField.SetValue(urp, want);
            }
            // the scene's lights: every 30 frames (a scene load brings new ones), at once after a change
            if (Time.frameCount - lightsFrame < 30 && lightsFrame >= 0)
                return;
            lightsFrame = Time.frameCount;
            if (Quality == 0)
            {
                foreach (var kv in changedLights)
                {
                    var l = kv.Key;
                    if (l == null)
                        continue;
                    l.shadows = kv.Value.shadows;
                    if (kv.Value.hadData && l.TryGetComponent(out UniversalAdditionalLightData d))
                        d.softShadowQuality = kv.Value.soft;
                }
                if (changedLights.Count > 0)
                    UnityEngine.Debug.Log("[PcPlatform] shadows: " + changedLights.Count + " light(s) back to their own shadow filter");
                changedLights.Clear();
                lightsFrame = -1;
                return;
            }
            int n = 0;
            foreach (var l in Object.FindObjectsByType<Light>())
            {
                if (l.type != LightType.Directional || l.shadows == LightShadows.None)
                    continue;
                bool hasData = l.TryGetComponent(out UniversalAdditionalLightData d);
                bool ownFilter = hasData && d.softShadowQuality != SoftShadowQuality.UsePipelineSettings && d.softShadowQuality != SoftShadowQuality.High;
                if (l.shadows == LightShadows.Soft && !ownFilter)
                    continue;
                if (!changedLights.ContainsKey(l))
                    changedLights[l] = new LightWas { shadows = l.shadows, soft = hasData ? d.softShadowQuality : SoftShadowQuality.UsePipelineSettings, hadData = hasData };
                l.shadows = LightShadows.Soft;
                if (ownFilter)
                    d.softShadowQuality = SoftShadowQuality.High;
                n++;
            }
            if (n > 0)
                UnityEngine.Debug.Log("[PcPlatform] shadows: " + n + " directional light(s) switched to soft High filtering");
        }
    }
}
#endif
