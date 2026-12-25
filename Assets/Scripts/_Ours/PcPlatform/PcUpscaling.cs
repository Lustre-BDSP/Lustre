#if !SWITCH
// PC platform layer: render scale and upscaler under the Universal Render Pipeline.
//
// settings.ini (or --set for one run):
//   render_scale=<0.33..1>|native_aa   the 3D view's resolution as a share of the screen's. 1 (the default) is Native: the game
//                            as made - no upscaler runs, the game's FXAA smooths the edges. native_aa is Native AA: 100 % through
//                            the upscaler below, as anti-aliasing (FXAA then keeps only its colour grade - PcEffectOptions.IsOn).
//                            The Options row's quality modes: Native, Native AA, Ultra Quality 0.77, Quality 0.67, Balanced 0.59,
//                            Performance 0.5, Ultra Performance 0.33. The UI is always drawn at the screen's resolution.
//   upscaler=<name>          which upscaler brings it back to the screen's resolution: auto (default: the best one the machine
//                            supports, in BdspUrp.UpscalerPriority's order - DLSS 4, FSR 4, FSR 3 / 2, XeSS, MetalFX temporal,
//                            STP, FSR 1, bilinear), dlss, fsr4, fsr3, fsr2, xess, metalfx, stp, fsr1, bilinear, point. An
//                            upscaler the machine or graphics API does not support falls back along the same order. On Linux
//                            and Windows fsr4 / fsr3 / fsr2 are PcFsr4's (AMD's FSR through Vulkan and the native plugin
//                            liblustre_fsr4.so / lustre_fsr4.dll; Unity's own is D3D12 only, and Lustre's Windows players are
//                            Vulkan). dlss and xess are Unity's own on Windows (Vulkan included; xess needs the
//                            com.unity.modules.intelxess module). On Linux dlss is PcFsr4's udpr.dlss: NVIDIA's DLSS through the
//                            same plugin and Lustre's DLSS module (dlss/ beside Lustre.x86_64, built with NVIDIA's SDK, not in the
//                            repository); Linux has no XeSS (Intel ships no Linux library). metalfx is Unity's, Apple players only.
//                            At Native AA a spatial one (fsr1, bilinear, point) is no anti-aliasing: auto's temporal one runs.
//                            Unity's DLSS and XeSS are given the quality mode of the render scale (QualityModes): DLAA / XeSS AA at
//                            Native AA, and so on down.
//   anti_aliasing=<name>     (before 2026-12-12: the Anti-Aliasing row) read once: an upscaler there at render scale 1 becomes
//                            render_scale=native_aa with upscaler=<name>; the key is then dropped from the file.
// The values are put on the URP asset when the game starts and the asset's own put back when it quits (an editor Play session
// does not change the saved asset). Which upscaler URP actually resolved is logged per camera ("[PcPlatform] upscaling: ...").
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    public static class PcUpscaling
    {
        // setting name -> URP upscaler id
        static readonly Dictionary<string, string> Ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "dlss", Application.platform == RuntimePlatform.LinuxPlayer ? PcFsr4.IdDlss : "nvidia.dlss4" }, { "fsr4", PcFsr4.OnThisPlatform ? PcFsr4.Id : "amd.fsr4" }, { "fsr3", PcFsr4.OnThisPlatform ? PcFsr4.Id3 : "amd.fsr3" },
            { "fsr2", PcFsr4.OnThisPlatform ? PcFsr4.Id2 : "amd.fsr3" }, { "xess", XessId }, { "metalfx", "apple.metalfx-temporal" },
            { "stp", "unity.stp" }, { "fsr1", "amd.fsr1" }, { "bilinear", "unity.bilinear" }, { "point", "unity.point" },
        };
        static readonly string[] Fallback = { "unity.stp", "amd.fsr1", "unity.auto" };
        // Unity's XeSS (com.unity.modules.intelxess; registered on Windows only)
        const string XessId = "intel.xess";

        // the temporal upscalers, best first: the Upscaler row offers exactly those of them that run here (Temporal), for Native AA
        // and every lower quality mode alike.
        static readonly string[] TemporalOrder = { "dlss", "fsr4", "fsr3", "fsr2", "xess", "metalfx", "stp" };

        /// <summary>Whether the upscaler of a setting (dlss, fsr4, xess ...) runs on this machine: URP's own instance of it says
        /// (isSupportedOnDevice: Unity's DLSS / XeSS / MetalFX ask their plugin and the GPU, ours ask PcFsr4). Before the pipeline
        /// exists: whether it is registered on this platform at all.</summary>
        public static bool Runs(string choice)
        {
            if (string.IsNullOrEmpty(choice) || !Ids.TryGetValue(choice, out string id))
                return false;
            if (PcFsr4.IsOurs(id))
                return PcFsr4.Supports(id);
            if (UpscalingField?.GetValue(null) is Upscaling upscaling)
            {
                IUpscaler u = upscaling.GetIUpscalerById(id);
                return u != null && u.isSupportedOnDevice;
            }
            return UpscalerRegistry.s_RegisteredUpscalers.ContainsKey(id);
        }

        /// <summary>The temporal upscalers this machine runs, best first: the Upscaler row's choices after auto.</summary>
        public static string[] Temporal() => Array.FindAll(TemporalOrder, Runs);

        // a setting that is anti-aliasing at Native AA: auto or a temporal upscaler (else Native AA takes auto's)
        internal static bool Temporal(string choice) => choice == "auto" || Array.IndexOf(TemporalOrder, choice) >= 0;

        /// <summary>The name an upscaler setting shows in the Options rows.</summary>
        public static string Label(string u)
        {
            switch (u)
            {
                case "fsr4": return "FSR 4";
                case "fsr3": return "FSR 3";
                case "fsr2": return "FSR 2";
                case "stp": return "STP";
                case "fsr1": return "FSR 1";
                case "bilinear": return "Bilinear";
                case "point": return "Point";
                case "dlss": return "DLSS";
                case "xess": return "XeSS";
                case "metalfx": return "MetalFX";
                default: return u;
            }
        }

        static readonly FieldInfo PriorityField = typeof(UniversalRenderPipelineAsset).GetField("m_UpscalerPriority",
            BindingFlags.Instance | BindingFlags.NonPublic);
        // URP resolves the upscaler from its priority list only for an asset in Upscaling mode, when the pipeline is created
        // (BdspUrp's asset is in None mode: at render scale 1 a temporal upscaler would otherwise run as anti-aliasing on every
        // game camera); the running pipeline's list is UniversalRenderPipeline.upscaling
        static readonly FieldInfo ScalingModeField = typeof(UniversalRenderPipelineAsset).GetField("m_ScalingMode",
            BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo UpscalingField = typeof(UniversalRenderPipeline).GetField("upscaling",
            BindingFlags.Static | BindingFlags.NonPublic);
        static object savedScalingMode;

        static UniversalRenderPipelineAsset asset;
        static float savedScale;
        static IList savedPriority;
        public static float RenderScale { get; private set; } = 1f;
        // the active upscaler gathers detail over frames (STP, FSR 4 ...): PcUrpCameraFeature biases texture LOD one level more
        public static bool TemporalActive { get; private set; }
        public static string ActiveId { get; private set; } = "";
        // Native AA (the render scale row's second quality mode, above Ultra Quality): render scale 1 through the chosen temporal upscaler as anti-aliasing (URP runs a temporal
        // upscaler at render scale 1 when one is active; the game's FXAA then keeps only its colour grade - PcEffectOptions.IsOn).
        public static bool NativeAA { get; private set; }
        // a URP upscaler runs (below render scale 1, or as native anti-aliasing at 1)
        public static bool Upscaling => RenderScale < 0.999f || NativeAA;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null)
                return;
            // HDR output (PcHdr, the Options row): URP encodes for an HDR display only with HDR rendering on - the game's asset
            // renders LDR. NOT verified: no system here reports HDR support (Linux reports none), and URP's encoding assumes linear
            // colour (this game is gamma).
            bool hdrRendering = asset.supportsHDR;
            PcHdr.PipelineHook = on => asset.supportsHDR = on || hdrRendering;
            savedScale = asset.renderScale;
            savedPriority = Copy(PriorityField?.GetValue(asset) as IList);
            savedScalingMode = ScalingModeField?.GetValue(asset);
            Application.quitting -= Restore;
            Application.quitting += Restore;
            RenderPipelineManager.beginCameraRendering -= EnablePost;
            RenderPipelineManager.beginCameraRendering += EnablePost;
            RenderPipelineManager.activeRenderPipelineCreated -= Activate;
            RenderPipelineManager.activeRenderPipelineCreated += Activate;
            PcUpscalingOptions.Backend = new OptionsBackend();
            float scale = 1f;
            bool nativeAa = false;
            string s = PcSettingsIni.Get("render_scale");
            if (string.Equals(s, NativeAaValue, StringComparison.OrdinalIgnoreCase))
                nativeAa = true;
            else if (!string.IsNullOrEmpty(s) && float.TryParse(s, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float v))
                scale = v;
            string choice = PcSettingsIni.Get("upscaler");
            choice = string.IsNullOrEmpty(choice) ? "auto" : choice.Trim().ToLowerInvariant();
            MigrateAntiAliasing(ref nativeAa, ref choice, scale);
            Configure(scale, nativeAa, choice);
        }

        // the upscaler setting in effect (auto, fsr4, ...)
        public static string Choice { get; private set; } = "auto";

        public const string NativeAaValue = "native_aa";

        // The Anti-Aliasing row's key (2026-12-04 to 2026-12-12: fxaa or an upscaler at render scale 1) -> Native AA with that upscaler.
        // The file is converted from what it holds (never from a --set / -pcset value, which is for one run), in one write that leaves
        // the file as it was if it fails. This run then takes the value in effect (a --set one first) when it runs at render scale 1
        // (the scale already read, a --set one included); an upscaler given with --set stays this run's upscaler.
        static void MigrateAntiAliasing(ref bool nativeAa, ref string choice, float scale)
        {
            var stored = PcSettingsIni.ReadAll();
            stored.TryGetValue("anti_aliasing", out string fileAa);
            if (fileAa != null)
            {
                string a = fileAa.Trim().ToLowerInvariant();
                stored.TryGetValue("render_scale", out string fileScale);
                bool fileNativeAa = string.Equals(fileScale?.Trim(), NativeAaValue, StringComparison.OrdinalIgnoreCase);
                float fs = 1f;
                if (!fileNativeAa && fileScale != null)
                    float.TryParse(fileScale, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out fs);
                bool convert = a != "fxaa" && Ids.ContainsKey(a) && !fileNativeAa && fs >= 0.999f;
                if (PcSettingsIni.Replace(new[] { "anti_aliasing" }, null, convert ? new[] { "render_scale=" + NativeAaValue, "upscaler=" + a } : new string[0]))
                    UnityEngine.Debug.Log("[PcPlatform] upscaling: settings.ini's old anti_aliasing=" + a + (convert
                        ? " is now render_scale=native_aa, upscaler=" + a : " dropped (" + (a == "fxaa" || !Ids.ContainsKey(a)
                            ? "the game's FXAA = Native" : fileNativeAa ? "render_scale is native_aa already" : "render scale below 1") + ")"));
            }
            string aa = SessionValue("anti_aliasing") ?? fileAa;
            if (string.IsNullOrEmpty(aa))
                return;
            aa = aa.Trim().ToLowerInvariant();
            if (aa == "fxaa" || !Ids.ContainsKey(aa) || scale < 0.999f || nativeAa)
                return;
            nativeAa = true;
            if (SessionValue("upscaler") == null)
                choice = aa;
            UnityEngine.Debug.Log("[PcPlatform] upscaling: the old anti_aliasing=" + aa + " is render_scale=native_aa, upscaler=" + choice);
        }

        // a value given for this run only (-pcset key=value first, then --set key=value: PcSettingsIni.Get's order)
        static string SessionValue(string key)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "-pcset" && args[i + 1].StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                    return args[i + 1].Substring(key.Length + 1).Trim();
            foreach (var kv in PcArgs.All("--set"))
                if (kv.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                    return kv.Substring(key.Length + 1).Trim();
            return null;
        }

        // render scale and upscaler: at start-up and from the Options rows (PcUpscalingOptions) while the game runs
        internal static void Configure(float scale, bool nativeAa, string choice)
        {
            scale = nativeAa ? 1f : Mathf.Clamp(scale, 0.33f, 1f);
            Choice = choice;
            PriorityField?.SetValue(asset, Copy(savedPriority));
            NativeAA = nativeAa;
            if (scale >= 0.999f && !NativeAA)
            {
                asset.renderScale = savedScale;
                RenderScale = 1f;
                if (savedScalingMode != null)
                    ScalingModeField?.SetValue(asset, savedScalingMode);
                TemporalActive = false;
                ActiveId = "";
                DisablePost();
                UnityEngine.Debug.Log("[PcPlatform] upscaling: off (render_scale 1, native resolution)");
                return;
            }
            if (NativeAA && !Temporal(choice))
            {
                UnityEngine.Debug.Log("[PcPlatform] upscaling: " + choice + " is no anti-aliasing - Native AA takes auto's temporal upscaler");
                choice = "auto";
            }
            asset.renderScale = scale;
            RenderScale = scale;
            if (ScalingModeField != null)
                ScalingModeField.SetValue(asset, Enum.ToObject(ScalingModeField.FieldType, 1));     // ScalingMode.Upscaling
            if (PcFsr4.OnThisPlatform)
            {
                InsertAfter("amd.fsr4", PcFsr4.Id);     // (auto order: the Vulkan FSR 4 where Unity's would be, FSR 3 / 2 after Unity's FSR 3)
                InsertAfter("amd.fsr3", PcFsr4.Id3);
                InsertAfter(PcFsr4.Id3, PcFsr4.Id2);
            }
            if (Application.platform == RuntimePlatform.LinuxPlayer)
                InsertAfter("nvidia.dlss4", PcFsr4.IdDlss);     // (auto order: Linux's DLSS where Unity's would be - first)
            // (auto order: Unity's XeSS after the FSRs - BdspUrp's asset list predates it; ignored where it is not registered)
            if (UpscalerRegistry.s_RegisteredUpscalers.ContainsKey(XessId))
                InsertAfter(PcFsr4.OnThisPlatform ? PcFsr4.Id2 : "amd.fsr3", XessId);
            if (!string.Equals(choice, "auto", StringComparison.OrdinalIgnoreCase))
            {
                if (Ids.TryGetValue(choice, out string id))
                    Prefer(id);
                else
                    UnityEngine.Debug.LogWarning("[PcPlatform] upscaling: unknown upscaler '" + choice + "' (auto used); known: auto, "
                        + string.Join(", ", Ids.Keys));
            }
            UnityEngine.Debug.Log("[PcPlatform] upscaling: render scale " + scale.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                + ", upscaler " + choice + (NativeAA ? " (Native AA)" : "") + " - order " + Describe());
            Activate();
        }

        // back at render scale 1: the post-processing turned on for the upscale goes off again
        static readonly HashSet<Camera> postOn = new HashSet<Camera>();

        static void DisablePost()
        {
            foreach (var c in postOn)
                if (c != null && c.TryGetComponent(out UniversalAdditionalCameraData d))
                    d.renderPostProcessing = false;
            postOn.Clear();
            postOverlay.Clear();
        }

        // ---- the Options rows' backend (PcUpscalingOptions)
        sealed class OptionsBackend : PcUpscalingOptions.IBackend
        {
            // auto, the temporal upscalers this machine runs, then the spatial ones (the same list at every quality mode)
            public float Scale => RenderScale;
            public bool NativeAA => PcUpscaling.NativeAA;
            public string Upscaler => Choice;
            public string[] Upscalers
            {
                get
                {
                    var l = new List<string> { "auto" };
                    l.AddRange(Temporal());
                    l.AddRange(new[] { "fsr1", "bilinear" });
                    if (!l.Contains(Choice))
                        l.Add(Choice);
                    return l.ToArray();
                }
            }
            public string Name(string u) => Label(u);
            // the upscaler a setting runs: itself, or for auto the first temporal one here (the order Configure sets); at Native AA a
            // spatial one is auto's (as Configure does)
            static string Effective(string u, bool nativeAa)
            {
                if (nativeAa && !PcUpscaling.Temporal(u))
                    u = "auto";
                if (u != "auto")
                    return u;
                var t = Temporal();
                return t.Length > 0 ? t[0] : "";
            }
            // an FSR of PcFsr4's plugin (Linux and Windows): sharpness applies
            public bool Fsr(string u, bool nativeAa) => PcFsr4.OnThisPlatform && Array.IndexOf(new[] { "fsr4", "fsr3", "fsr2" }, Effective(u, nativeAa)) >= 0;
            // FSR 4 (Linux and Windows): the model applies (Linux: ffx-vk-linux; Windows: the plugin's answer to AMD's DLLs, at start)
            public bool Fsr4(string u, bool nativeAa) => PcFsr4.OnThisPlatform && Effective(u, nativeAa) == "fsr4";
            public bool Lite => PcFsr4.Model == "lite";
            public float Sharpness => PcFsr4.Sharpness;
            public void Apply(float scale, bool nativeAa, string upscaler, bool lite, float sharpness)
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                string scaleValue = nativeAa ? NativeAaValue : scale.ToString("0.##", inv);
                PcSettingsIni.Set("# quality mode / upscaler (Options > Render Scale / Upscaler / FSR 4 Model / Sharpness): render_scale 1 "
                    + "(Native, the original) | native_aa | 0.77 | 0.67 | 0.59 | 0.5 | 0.33",
                    "render_scale=" + scaleValue, "upscaler=" + upscaler, "fsr4_model=" + (lite ? "lite" : "full"),
                    "fsr4_sharpness=" + sharpness.ToString("0.##", inv));
                PcFsr4.SetModel(lite);
                PcFsr4.SetSharpness(sharpness);
                if (Mathf.Abs(scale - RenderScale) > 0.001f || nativeAa != PcUpscaling.NativeAA || upscaler != Choice)
                    Configure(scale, nativeAa, upscaler);
                UnityEngine.Debug.Log("[PcPlatform] upscaling options: render scale " + scaleValue + ", " + upscaler
                    + (lite ? ", FSR 4 Lite" : "") + ", sharpness " + sharpness.ToString("0.##", inv) + " (saved)");
            }
        }

        // URP runs its upscalers (all but bilinear / point) inside post-processing, which a camera without URP's camera data - all
        // of the game's - has off. Below render scale 1 a compositor's main camera (the base of its stack: the 3D scene and the
        // layers over it) gets it, so the upscaler runs once on the finished scene; the game has no URP volumes, so post-processing
        // adds nothing else but a neutral colour-grading pass. The other cameras (the compositor's own, effect layers, mirrors,
        // model views) are stretched as before (bilinear) - and unjittered: URP jitters only cameras with post-processing.
        //
        // A temporal upscaler, though, runs in the post-processing of the camera that has it on (URP's RenderPostProcessing), not
        // at the end of the stack as the spatial ones do (FinalPost): on a stack base it ran before the overlays, and its
        // full-size output went back into the stack's scaled buffers for them and was stretched again - the battle (overlays
        // CharaEffectCam / DepthCam: the Pokemon) came out softer than a plain stretch, the Pokemon stair-stepped. So under a
        // temporal upscaler a stack with active overlays gets post-processing on its LAST active overlay instead (checked every
        // frame: effect layers come and go); the jitter stays on the whole stack (PcFsr4.JitterStack). FSR 4 only: URP runs STP /
        // TAA on no stack.
        static readonly Dictionary<Camera, Camera> postOverlay = new Dictionary<Camera, Camera>();
        // LUSTRE_FSR4_POST_ON_BASE=1 keeps a stack's post-processing (the upscale) on its base camera, as before: the overlays'
        // effects are then drawn after the upscale, untouched by it - a hit's glow (drawn by CharaEffectCam) keeps its full
        // strength, which with the upscale after the overlays is averaged away (~60 % weaker; the reactive mask does not catch
        // it) - but the battle is double-resampled again (soft, Pokemon stair-stepped). A trade-off, 2026-11-19.
        static readonly bool PostOnBase = PcEnvironment.Get("FSR4_POST_ON_BASE") == "1";
        // the temporal upscalers that are given a stack's picture: this plugin's FSR 4 / 3 / 2 (URP runs STP / TAA on no camera stack at all)
        static bool StackJittered => (TemporalActive && Upscaling && PcFsr4.IsOurs(ActiveId)) || PostOnLastForced;
        // debugging: LUSTRE_POST_ON_LAST=1 moves a stack's post-processing to its last overlay with any upscaler (bilinear too)
        static readonly bool PostOnLastForced = PcEnvironment.Get("POST_ON_LAST") == "1";

        static void EnablePost(ScriptableRenderContext context, Camera camera)
        {
            if (!Upscaling || camera == null || camera.cameraType != CameraType.Game || !PcUrpCameras.IsStackBase(camera))
                return;
            var data = camera.GetUniversalAdditionalCameraData();
            if (data == null)
                return;
            Camera last = StackJittered && !PostOnBase ? LastActiveOverlay(data) : null;
            postOverlay.TryGetValue(camera, out Camera was);
            if (was != null && was != last)
            {
                var wasData = was.GetUniversalAdditionalCameraData();
                if (wasData != null)
                    wasData.renderPostProcessing = false;
            }
            if (last != null)
            {
                postOverlay[camera] = last;
                var lastData = last.GetUniversalAdditionalCameraData();
                if (data.renderPostProcessing || !lastData.renderPostProcessing)
                {
                    data.renderPostProcessing = false;
                    lastData.renderPostProcessing = true;
                    postOn.Add(last);
                    if (was != last)
                        UnityEngine.Debug.Log("[PcPlatform] upscaling: " + camera.name + "'s stack upscaled after its last overlay "
                            + last.name + " (post-processing on there)");
                }
                return;
            }
            postOverlay.Remove(camera);
            if (!data.renderPostProcessing)
            {
                data.renderPostProcessing = true;
                postOn.Add(camera);
                UnityEngine.Debug.Log("[PcPlatform] upscaling: " + camera.name + " upscaled (post-processing on)");
            }
        }

        static Camera LastActiveOverlay(UniversalAdditionalCameraData data)
        {
            Camera last = null;
            if (data.cameraStack != null)
                foreach (var c in data.cameraStack)
                    if (c != null && c.isActiveAndEnabled && c.GetUniversalAdditionalCameraData() != null)
                        last = c;
            return last;
        }

        // the stack base whose picture a temporal upscaler gathers this frame (scaled, the stack jittered by PcFsr4): `camera` is
        // that base or one of its overlays
        public static Camera UpscaledStackBase(Camera camera, Camera baseCamera)
        {
            Camera b = baseCamera != null ? baseCamera : camera;
            if (b == null || !Upscaling || !StackJittered || !PcUrpCameras.IsStackBase(b))
                return null;
            return b;
        }

        // the camera of a stack whose post-processing runs the temporal upscaler (the last active overlay, or the base alone)
        public static bool IsUpscalingCamera(Camera camera, Camera baseCamera)
        {
            Camera b = UpscaledStackBase(camera, baseCamera);
            if (b == null)
                return false;
            return postOverlay.TryGetValue(b, out Camera o) && o != null ? o == camera : camera == b;
        }

        // the running pipeline's active upscaler: the first one in our order the machine supports
        static bool offerLogged;

        static void Activate()
        {
            if (!Upscaling)
            {
                TemporalActive = false;             // (native: no upscaler, no temporal texture bias)
                ActiveId = "";
                return;
            }
            var upscaling = UpscalingField?.GetValue(null);
            if (upscaling == null)
                return;                                   // the pipeline is not created yet: activeRenderPipelineCreated
            var ids = new List<string>();
            var list = PriorityField?.GetValue(asset) as IList;
            if (list != null)
            {
                var idField = PriorityField.FieldType.GetGenericArguments()[0].GetField("upscalerId");
                foreach (var e in list)
                    ids.Add((string)idField.GetValue(e));
            }
            QualityModes(upscaling as Upscaling);
            upscaling.GetType().GetMethod("SetActiveUpscalerToFirstSupported")?.Invoke(upscaling, new object[] { ids });
            var active = upscaling.GetType().GetProperty("activeUpscaler")?.GetValue(upscaling) as IUpscaler;
            TemporalActive = active != null && active.isTemporal;
            ActiveId = active != null ? active.upscalerId : "";
            if (!offerLogged)
            {
                offerLogged = true;
                UnityEngine.Debug.Log("[PcPlatform] upscaling: the Upscaler row offers auto, " + string.Join(", ", Temporal()) + ", fsr1, bilinear");
            }
            UnityEngine.Debug.Log("[PcPlatform] upscaling: active upscaler " + (active != null ? active.upscalerId + " (" + active.name + ")" : "none (bilinear / point)"));
        }

        // Unity's DLSS and XeSS size the render themselves from their own quality mode (GetResolutionInfo: Fixed), which would
        // override the render scale; each is given the quality mode of the scale in effect. XeSS keeps its quality-mode sizing (its
        // ratios are the quality modes': AA 1, Ultra Quality Plus 1/1.3, Ultra Quality 1/1.5, Quality 1/1.7, Balanced 1/2,
        // Ultra Performance 1/3); DLSS takes CustomScaling, under which URP keeps the render scale inside DLSS's [min,max] for the
        // mode (Ultra Performance has no range: its 1/3). MetalFX and the FSRs / STP take the render scale as it is. By name
        // (reflection): DLSSOptions / XeSSOptions exist only in players with Unity's NVIDIA / Intel XeSS modules.
        static void QualityModes(Upscaling upscaling)
        {
            if (upscaling == null)
                return;
            float s = RenderScale;
            // DLSSQuality: MaximumPerformance 0, Balanced 1, MaximumQuality 2, UltraPerformance 3, DLAA 4
            int dlss = s >= 0.999f ? 4 : s >= 0.62f ? 2 : s >= 0.545f ? 1 : s >= 0.415f ? 0 : 3;
            // XeSSQuality: UltraPerformance 0, Performance 1, Balanced 2, Quality 3, UltraQuality 4, UltraQualityPlus 5, AA 6
            int xess = s >= 0.999f ? 6 : s >= 0.72f ? 5 : s >= 0.62f ? 4 : s >= 0.545f ? 3 : s >= 0.415f ? 2 : 0;
            foreach (string id in upscaling.upscalerIds)
            {
                IUpscaler u = upscaling.GetIUpscalerById(id);
                UpscalerOptions o = u != null ? upscaling.GetGlobalOptions(u) : null;
                if (o == null)
                    continue;
                PropertyInfo q = o.GetType().GetProperty("dlssQualityMode") ?? o.GetType().GetProperty("xessQualityMode");
                if (q == null || !q.PropertyType.IsEnum)
                    continue;
                bool isDlss = q.Name == "dlssQualityMode";
                q.SetValue(o, Enum.ToObject(q.PropertyType, isDlss ? dlss : xess));
                o.resolutionMode = isDlss ? UpscalerResolutionMode.CustomScaling : UpscalerResolutionMode.QualityMode;
                UnityEngine.Debug.Log("[PcPlatform] upscaling: " + id + " quality mode " + q.GetValue(o) + " (" + o.resolutionMode + ")");
            }
        }

        // `id` first, the asset's other entries after it (the fallback order); the built-in fallbacks are kept at the end
        static void Prefer(string id)
        {
            var list = PriorityField?.GetValue(asset) as IList;
            if (list == null)
                return;
            var entryType = PriorityField.FieldType.GetGenericArguments()[0];
            var idField = entryType.GetField("upscalerId");
            object wanted = null;
            foreach (var e in list)
                if ((string)idField.GetValue(e) == id)
                    wanted = e;
            if (wanted == null)
            {
                wanted = Activator.CreateInstance(entryType);
                idField.SetValue(wanted, id);
                object boxed = wanted;
                entryType.GetField("upscalerName").SetValue(boxed, id);
                wanted = boxed;
            }
            var reordered = new List<object> { wanted };
            foreach (var e in list)
                if ((string)idField.GetValue(e) != id)
                    reordered.Add(e);
            list.Clear();
            foreach (var e in reordered)
                list.Add(e);
            foreach (var f in Fallback)
            {
                bool present = false;
                foreach (var e in list)
                    present |= (string)idField.GetValue(e) == f;
                if (!present)
                {
                    object e = Activator.CreateInstance(entryType);
                    idField.SetValue(e, f);
                    entryType.GetField("upscalerName").SetValue(e, f);
                    list.Add(e);
                }
            }
        }

        // `id` into the order right after `after` (at the front when `after` is not in it), unless it is there already
        static void InsertAfter(string after, string id)
        {
            var list = PriorityField?.GetValue(asset) as IList;
            if (list == null)
                return;
            var entryType = PriorityField.FieldType.GetGenericArguments()[0];
            var idField = entryType.GetField("upscalerId");
            int at = 0;
            for (int i = 0; i < list.Count; i++)
            {
                string e = (string)idField.GetValue(list[i]);
                if (e == id)
                    return;
                if (e == after)
                    at = i + 1;
            }
            object entry = Activator.CreateInstance(entryType);
            idField.SetValue(entry, id);
            entryType.GetField("upscalerName").SetValue(entry, id);
            list.Insert(at, entry);
        }

        static string Describe()
        {
            var list = PriorityField?.GetValue(asset) as IList;
            if (list == null || list.Count == 0)
                return "-";
            var idField = PriorityField.FieldType.GetGenericArguments()[0].GetField("upscalerId");
            var ids = new List<string>();
            foreach (var e in list)
                ids.Add((string)idField.GetValue(e));
            return string.Join(" > ", ids);
        }

        static IList Copy(IList list)
        {
            if (list == null)
                return null;
            var copy = (IList)Activator.CreateInstance(list.GetType());
            foreach (var e in list)
                copy.Add(e);
            return copy;
        }

        static void Restore()
        {
            if (asset == null)
                return;
            asset.renderScale = savedScale;
            if (savedPriority != null && PriorityField != null)
                PriorityField.SetValue(asset, savedPriority);
            if (savedScalingMode != null && ScalingModeField != null)
                ScalingModeField.SetValue(asset, savedScalingMode);
        }

        // ---- which upscaler URP resolved, per camera (called from PcUrpCameraFeature's shadow-bias pass, once per base camera) ----
        static readonly FieldInfo ResolvedField = typeof(UniversalCameraData).GetField("resolvedUpscalerHash",
            BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly Dictionary<Camera, int> reported = new Dictionary<Camera, int>();
        static Dictionary<int, string> names;

        internal static void Report(UniversalCameraData cameraData)
        {
            if (!Upscaling || cameraData == null || cameraData.camera == null || ResolvedField == null)
                return;
            int hash = (int)ResolvedField.GetValue(cameraData);
            if (reported.TryGetValue(cameraData.camera, out int old) && old == hash)
                return;
            reported[cameraData.camera] = hash;
            if (names == null)
            {
                names = new Dictionary<int, string>();
                foreach (var id in new[] { "nvidia.dlss4", PcFsr4.IdDlss, XessId, "amd.fsr4", PcFsr4.Id, "amd.fsr3", PcFsr4.Id3, PcFsr4.Id2, "amd.fsr2", "apple.metalfx-temporal",
                    "apple.metalfx-spatial", "unity.stp", "amd.fsr1", "unity.bilinear", "unity.point", "unity.auto" })
                    names[Shader.PropertyToID(id)] = id;
            }
            UnityEngine.Debug.Log("[PcPlatform] upscaling: camera " + cameraData.camera.name + " renders at "
                + cameraData.scaledWidth + "x" + cameraData.scaledHeight + " (scale " + cameraData.renderScale + ", post-processing "
                + (cameraData.postProcessEnabled ? "on" : "off") + "), upscaler "
                + (names.TryGetValue(hash, out string n) ? n : hash == -1 ? "none" : "#" + hash));
        }
    }
}
#endif
