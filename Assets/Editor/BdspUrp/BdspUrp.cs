// BDSP PC rebuild - the Universal Render Pipeline set-up. Editor only,
// `-executeMethod BdspUrp.Use` creates (or updates) Assets/RenderPipeline/BdspUrp.asset + BdspUrpRenderer.asset with the settings
// the game had on the built-in pipeline (ProjectSettings QualitySettings "Ultra": soft shadows of the main light, no cascades,
// distance 20, 2048 shadow map, 4 per-pixel lights, no MSAA; gamma colour space; HDR as the cameras ask) and makes it the active
// pipeline; `BdspUrp.UseBuiltin` switches back to the built-in pipeline. Marker BDSP_URP_DONE OK|FAILED; run with -quit.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class BdspUrp
{
    const string Folder = "Assets/RenderPipeline";
    const string AssetPath = Folder + "/BdspUrp.asset";
    const string RendererPath = Folder + "/BdspUrpRenderer.asset";

    [MenuItem("BDSP/Render pipeline/Use URP")]
    public static void Use()
    {
        bool ok = false;
        try
        {
            Directory.CreateDirectory(Folder);
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(data, RendererPath);
            }
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetPath);
            if (asset == null)
            {
                asset = UniversalRenderPipelineAsset.Create(data);
                AssetDatabase.CreateAsset(asset, AssetPath);
            }
            Configure(asset, data);
            GraphicsSettings.defaultRenderPipeline = asset;
            SetEveryQualityLevel(asset);
            AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log("[BdspUrp] URP active: " + AssetPath);
            ok = true;
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogError("[BdspUrp] " + e);
        }
        Finish(ok);
    }

    [MenuItem("BDSP/Render pipeline/Use the built-in pipeline")]
    public static void UseBuiltin()
    {
        // Unity 7 (the pinned 7000.0 editor) no longer renders the built-in pipeline - it draws black - so switching would save a
        // project that cannot render; refused there, with the URP set-up left as it is
        int major;
        if (int.TryParse(Application.unityVersion.Split('.')[0], out major) && major >= 7000)
        {
            UnityEngine.Debug.LogError("[BdspUrp] the built-in pipeline does not render on Unity " + Application.unityVersion + "; URP kept");
            Finish(false);
            return;
        }
        GraphicsSettings.defaultRenderPipeline = null;
        SetEveryQualityLevel(null);
        AssetDatabase.SaveAssets();
        UnityEngine.Debug.Log("[BdspUrp] built-in pipeline active");
        Finish(true);
    }

    // every quality level's pipeline override; the selected quality level is restored afterwards
    static void SetEveryQualityLevel(RenderPipelineAsset pipeline)
    {
        int current = QualitySettings.GetQualityLevel();
        try
        {
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }
        }
        finally { QualitySettings.SetQualityLevel(current, false); }
    }

    static void Finish(bool ok)
    {
        UnityEngine.Debug.Log("BDSP_URP_DONE " + (ok ? "OK" : "FAILED"));     // the editor quits after (-quit): an Exit here would lose the log
    }

    // the built-in pipeline's settings (QualitySettings "Ultra"), set through the serialized fields: several have no setter
    static void Configure(UniversalRenderPipelineAsset asset, UniversalRendererData data)
    {
        var so = new SerializedObject(asset);
        Set(so, "m_SupportsHDR", false);                         // gamma colour space, LDR cameras (as shipped)
        Set(so, "m_MSAA", 1);                                    // antiAliasing 0
        Set(so, "m_RenderScale", 1f);
        Set(so, "m_RequireDepthTexture", true);                  // _CameraDepthTexture: Map/Additive, Blend, Fog, Water, Wave
        Set(so, "m_RequireOpaqueTexture", true);                 // a stand-in for GrabPass until the own grab pass exists
        Set(so, "m_MainLightRenderingMode", 1);                  // per pixel
        Set(so, "m_MainLightShadowsSupported", true);
        Set(so, "m_MainLightShadowmapResolution", 2048);         // shadowResolution 2 (High)
        Set(so, "m_AdditionalLightsRenderingMode", 1);           // per pixel
        Set(so, "m_AdditionalLightsPerObjectLimit", 4);          // pixelLightCount 4
        Set(so, "m_AdditionalLightShadowsSupported", false);
        Set(so, "m_ShadowDistance", 20f);                        // shadowDistance 20
        Set(so, "m_ShadowCascadeCount", 1);                      // shadowCascades 1
        Set(so, "m_SoftShadowsSupported", true);                 // shadows 2 = soft
        Set(so, "m_SupportsDynamicBatching", false);
        // PCSS: the PCSS shader variants stay in the build (builds strip them unless an asset enables it) for the Shadow Quality
        // option's Ultra (PcShadowSettings switches it per run; it applies only to a light with the High soft-shadow filter, which
        // Original never sets - the asset's filter stays Medium)
        Set(so, "m_MainLightShadowsPCSS", true);
        SetUpscalerPriority(so);
        UseRenderer(so, data);
        so.ApplyModifiedPropertiesWithoutUndo();
        var ro = new SerializedObject(data);
        Set(ro, "m_RenderingMode", 0);                           // Forward
        ro.ApplyModifiedPropertiesWithoutUndo();
        // URP's post-processing resources: its upscalers (other than bilinear / point) run inside post-processing, which PcUpscaling
        // turns on for the game's cameras below render scale 1 (the game has no volumes: nothing else changes)
        data.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
            "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
        AddScreenSpaceShadows(data);
        // the game's compositors: Lustre.Player's host creates the game assembly's PcUrpCameraFeature (the renderer names no script
        // that editor_mode switches off or that the product player lacks before its first start)
        AddFeature(data, typeof(PcPlatform.PcGameRendererFeature), "Lustre camera command buffers");
        EditorUtility.SetDirty(asset);
        EditorUtility.SetDirty(data);
    }

    // the default renderer slot names this renderer data (an existing pipeline asset may still name a deleted, re-created one);
    // the other slots stay as they are
    static void UseRenderer(SerializedObject so, UniversalRendererData data)
    {
        var list = so.FindProperty("m_RendererDataList");
        var index = so.FindProperty("m_DefaultRendererIndex");
        if (list == null || index == null)
            throw new Exception("URP asset has no m_RendererDataList / m_DefaultRendererIndex");
        if (list.arraySize == 0)
        {
            list.arraySize = 1;
            index.intValue = 0;
        }
        if (index.intValue < 0 || index.intValue >= list.arraySize)
            index.intValue = 0;
        var slot = list.GetArrayElementAtIndex(index.intValue);
        if (slot.objectReferenceValue != data)
            slot.objectReferenceValue = data;
    }

    // URP's "Screen Space Shadows" renderer feature: the main light's shadows resolved into a screen-space texture
    // (_ScreenSpaceShadowmapTexture, keyword _MAIN_LIGHT_SHADOWS_SCREEN) - what the recovered shaders sample, as they sampled the
    // built-in pipeline's _ShadowMapTexture. The class is internal to URP: created by name, added as the editor's Add Renderer
    // Feature does (a sub-asset of the renderer data + its local id in m_RendererFeatureMap).
    static void AddScreenSpaceShadows(UniversalRendererData data)
    {
        var type = typeof(UniversalRendererData).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceShadows");
        if (type == null)
            throw new Exception("URP has no ScreenSpaceShadows renderer feature");
        AddFeature(data, type, "ScreenSpaceShadows");
        // its shader is a hidden serialized field the feature fills in its editor Create(), which a feature made by script never
        // ran: without it the player logs "Missing material" every frame and draws no screen-space shadows
        foreach (var f in data.rendererFeatures)
            if (f != null && f.GetType() == type)
            {
                var so = new SerializedObject(f);
                var shader = Shader.Find("Hidden/Universal Render Pipeline/ScreenSpaceShadows");
                if (shader == null)
                    throw new Exception("URP's ScreenSpaceShadows shader not found");
                so.FindProperty("m_Shader").objectReferenceValue = shader;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(f);
            }
    }

    // a renderer feature as the editor's Add Renderer Feature adds it: a sub-asset of the renderer data + its local id in
    // m_RendererFeatureMap; nothing when the renderer has one of that type already
    static void AddFeature(UniversalRendererData data, Type type, string name)
    {
        foreach (var f in data.rendererFeatures)
            if (f != null && f.GetType() == type)
                return;
        var feature = (ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
        feature.name = name;
        AssetDatabase.AddObjectToAsset(feature, data);
        data.rendererFeatures.Add(feature);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string guid, out long localId);
        var so = new SerializedObject(data);
        var map = so.FindProperty("m_RendererFeatureMap");
        map.arraySize++;
        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data);
        UnityEngine.Debug.Log("[BdspUrp] renderer feature added: " + name);
    }

    // debugging: how the editor sees the native plugins (load on startup, platforms)
    public static void ProbePlugins()
    {
        foreach (var imp in PluginImporter.GetAllImporters())
        {
            if (!imp.isNativePlugin)
                continue;
            UnityEngine.Debug.Log("[BdspUrp] plugin " + imp.assetPath + " preloaded=" + imp.isPreloaded + " linux64="
                + imp.GetCompatibleWithPlatform(BuildTarget.StandaloneLinux64) + " editor=" + imp.GetCompatibleWithEditor()
                + " anyPlatform=" + imp.GetCompatibleWithAnyPlatform());
        }
        UnityEngine.Debug.Log("[BdspUrp] plugins probed");
    }

    // debugging: what the editor holds as the keywords of the materials of a few recovered shaders (valid / invalid, distinct
    // combinations) - the variants a build compiles come from these. Writes <BDSP_SETUP_WORK>/urp_material_keywords.txt.
    public static void ProbeMaterialKeywords()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var shaderName in new[] { "Delphis/Map/Standard", "Delphis/Character/Standard" })
        {
            var shader = Shader.Find(shaderName);
            sb.Append("== ").Append(shaderName).Append(shader == null ? " NOT FOUND" : " keyword space " + shader.keywordSpace.keywordCount
                + ", passes " + shader.passCount + ", supported " + shader.isSupported).Append('\n');
            if (shader == null)
                continue;
            int mats = 0, withInvalid = 0;
            var combos = new System.Collections.Generic.Dictionary<string, int>();
            var invalidSeen = new System.Collections.Generic.HashSet<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Material"))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null || m.shader != shader)
                    continue;
                mats++;
                var en = new System.Collections.Generic.List<string>();
                foreach (var k in m.enabledKeywords) en.Add(k.name);
                en.Sort();
                string key = string.Join(" ", en);
                combos[key] = combos.TryGetValue(key, out int c) ? c + 1 : 1;
                var inv = new SerializedObject(m).FindProperty("m_InvalidKeywords");
                if (inv != null && inv.arraySize > 0)
                {
                    withInvalid++;
                    for (int i = 0; i < inv.arraySize; i++) invalidSeen.Add(inv.GetArrayElementAtIndex(i).stringValue);
                }
            }
            sb.Append("materials ").Append(mats).Append(", with invalid keywords ").Append(withInvalid)
              .Append(", distinct enabled-keyword sets ").Append(combos.Count).Append('\n');
            sb.Append("invalid keywords seen: ").Append(string.Join(" ", invalidSeen)).Append('\n');
            int shown = 0;
            foreach (var kv in combos)
            {
                sb.Append("  ").Append(kv.Value).Append(" x [").Append(kv.Key).Append("]\n");
                if (++shown >= 12) break;
            }
        }
        string work = Environment.GetEnvironmentVariable("BDSP_SETUP_WORK") ?? ".";
        File.WriteAllText(Path.Combine(work, "urp_material_keywords.txt"), sb.ToString());
        UnityEngine.Debug.Log("BDSP_URP_DONE OK");
    }

    // debugging: does Unity accept the map shader's material variants for each pass type? (ShaderVariant's constructor throws for a
    // keyword set the pass does not have.) Appends to <BDSP_SETUP_WORK>/urp_material_keywords.txt.
    public static void ProbeVariants()
    {
        var sb = new System.Text.StringBuilder("== variant probe\n");
        var shader = Shader.Find("Delphis/Map/Standard");
        var sets = new[] {
            new[] { "DIRECTIONAL" },
            new[] { "DIRECTIONAL", "_ALPHATEST_ON" },
            new[] { "DIRECTIONAL", "_CASCADE_SINGLE" },
            new[] { "DIRECTIONAL", "_CASCADE_SINGLE", "_ALPHATEST_ON", "_SWING_ON" },
            new[] { "DIRECTIONAL", "_ENVIRONMENTMAPENABLE_ENVIRONMENTMAP" },
        };
        foreach (PassType pt in new[] { PassType.ScriptableRenderPipeline, PassType.ScriptableRenderPipelineDefaultUnlit, PassType.Normal, PassType.ForwardBase })
            foreach (var kw in sets)
            {
                string r;
                try { new ShaderVariantCollection.ShaderVariant(shader, pt, kw); r = "ok"; }
                catch (Exception e) { r = "REJECTED: " + e.Message.Split('\n')[0]; }
                sb.Append(pt).Append(" [").Append(string.Join(" ", kw)).Append("] ").Append(r).Append('\n');
            }
        // the keyword space as the pass sees it
        var pass = new UnityEngine.Rendering.PassIdentifier(0, 0);
        foreach (var k in ShaderUtil.GetPassKeywords(shader, pass))
            sb.Append("pass 0 keyword ").Append(k.name).Append(" type ").Append(k.type).Append(" valid ").Append(k.isValid).Append('\n');
        string work = Environment.GetEnvironmentVariable("BDSP_SETUP_WORK") ?? ".";
        File.AppendAllText(Path.Combine(work, "urp_material_keywords.txt"), sb.ToString());
        UnityEngine.Debug.Log("BDSP_URP_DONE OK");
    }

    // debugging: the material keyword sets of the recovered map / character shaders that the shipped variant collection has no
    // forward variant for (those materials draw with whatever program the shader falls back to). Appends to
    // <BDSP_SETUP_WORK>/urp_material_keywords.txt.
    public static void ProbeMissingVariants()
    {
        var svc = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>("Assets/SharedAssets/shaders/WinBuildShippedVariants.shadervariants");
        var sb = new System.Text.StringBuilder("== missing variants (collection " + (svc == null ? "MISSING" : svc.variantCount + " variants") + ")\n");
        var missing = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>>();
        foreach (var guid in AssetDatabase.FindAssets("t:Material"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null || m.shader == null || !m.shader.name.StartsWith("Delphis/Map/"))
                continue;
            var kw = new System.Collections.Generic.List<string> { "DIRECTIONAL" };
            foreach (var k in m.enabledKeywords) kw.Add(k.name);
            bool found;
            try { found = svc != null && svc.Contains(new ShaderVariantCollection.ShaderVariant(m.shader, PassType.ScriptableRenderPipeline, kw.ToArray())); }
            catch (Exception) { continue; }            // a shader without a forward pass
            if (found)
                continue;
            kw.Sort();
            string key = m.shader.name + " [" + string.Join(" ", kw) + "]";
            if (!missing.TryGetValue(key, out var list))
                missing[key] = list = new System.Collections.Generic.List<string>();
            list.Add(Path.GetFileNameWithoutExtension(path));
        }
        foreach (var kv in missing)
            sb.Append(kv.Value.Count).Append(" x ").Append(kv.Key).Append("  e.g. ").Append(string.Join(", ", kv.Value.GetRange(0, Math.Min(4, kv.Value.Count)))).Append('\n');
        string work = Environment.GetEnvironmentVariable("BDSP_SETUP_WORK") ?? ".";
        File.AppendAllText(Path.Combine(work, "urp_material_keywords.txt"), sb.ToString());
        UnityEngine.Debug.Log("BDSP_URP_DONE OK");
    }

    // The upscalers in the order URP tries them when the render scale is below 1 (the first one supported on the running machine
    // and graphics API is used): NVIDIA DLSS 4 and AMD FSR 4 / 3 (Windows), Apple MetalFX temporal (macOS), Unity's STP (every
    // platform with compute shaders), AMD FSR 1, then plain bilinear. At render scale 1 - the default, the game as made - none
    // runs; PcPlatform.PcUpscaling applies the player's render_scale / upscaler settings.
    public static readonly string[,] UpscalerPriority =
    {
        { "nvidia.dlss4", "Deep Learning Super Sampling 4" },
        { "amd.fsr4", "FidelityFX Super Resolution 4" },
        { "amd.fsr3", "FidelityFX Super Resolution 3" },
        { "apple.metalfx-temporal", "MetalFX Temporal" },
        { "unity.stp", "Spatial-Temporal Post-Processing" },
        { "amd.fsr1", "FidelityFX Super Resolution 1.0" },
        { "unity.auto", "Auto (Bilinear or Nearest-Neighbor)" },
    };

    static void SetUpscalerPriority(SerializedObject so)
    {
        var list = so.FindProperty("m_UpscalerPriority");
        if (list == null)
        {
            UnityEngine.Debug.LogWarning("[BdspUrp] no m_UpscalerPriority on the URP asset");
            return;
        }
        list.arraySize = UpscalerPriority.GetLength(0);
        for (int i = 0; i < list.arraySize; i++)
        {
            var e = list.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("upscalerId").stringValue = UpscalerPriority[i, 0];
            e.FindPropertyRelative("upscalerName").stringValue = UpscalerPriority[i, 1];
        }
    }

    static void Set(SerializedObject so, string name, object value)
    {
        var p = so.FindProperty(name);
        if (p == null)
        {
            UnityEngine.Debug.LogWarning("[BdspUrp] no field " + name + " on " + so.targetObject.GetType().Name);
            return;
        }
        if (value is bool b) p.boolValue = b;
        else if (value is int i) p.intValue = i;
        else if (value is float f) p.floatValue = f;
    }
}

// debugging: with BDSP_VARIANT_LOG=1 the build logs every variant of the recovered Delphis/Map + Character shaders it is given
// ("[BdspVariant] shader | pass | pass type | stage | keywords"), before any stripping (callbackOrder -1000)
class BdspVariantLog : UnityEditor.Build.IPreprocessShaders
{
    public int callbackOrder => -1000;

    public void OnProcessShader(Shader shader, UnityEditor.Rendering.ShaderSnippetData snippet,
        System.Collections.Generic.IList<UnityEditor.Rendering.ShaderCompilerData> data)
    {
        if (Environment.GetEnvironmentVariable("BDSP_VARIANT_LOG") != "1")
            return;
        if (!shader.name.StartsWith("Delphis/Map/Standard") && !shader.name.StartsWith("Delphis/Character/Standard"))
            return;
        foreach (var d in data)
        {
            var kw = new System.Collections.Generic.List<string>();
            foreach (var k in d.shaderKeywordSet.GetShaderKeywords())
                kw.Add(k.name);
            kw.Sort();
            UnityEngine.Debug.Log("[BdspVariant] " + shader.name + " | " + snippet.passName + " | " + snippet.passType + " | " + snippet.shaderType
                + " | " + d.shaderCompilerPlatform + " | " + string.Join(" ", kw));
        }
    }
}
