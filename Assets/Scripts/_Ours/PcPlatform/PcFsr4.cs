#if !SWITCH
// PC platform layer: AMD FSR 4 through Vulkan (Linux and Windows players) as one of URP's upscalers.
//
// Unity 6.7's own FSR 4 (amd.fsr4) runs on Windows with Direct3D 12 only; Lustre's players are Vulkan (Windows too). This is the
// same upscaler through the native plugin liblustre_fsr4.so / lustre_fsr4.dll (native/lustre_fsr4: it readies Unity's Vulkan
// device for it at start-up and records AMD's dispatch into Unity's command buffer) and AMD's own Vulkan DLLs - loaded as they
// are on Windows, through ffx-vk-linux on Linux. The player ships those files in fsr4/ beside the executable (see
// native/lustre_fsr4/README.md); without them, or without an AMD GPU, the upscaler reports itself unsupported and
// PcUpscaling's order falls back (STP).
//
// Chosen with `upscaler=fsr4` (or auto) at a render scale below 1 (PcUpscaling). fsr4_sharpness=<0..1> adds AMD's sharpening
// pass (default 0.5: see Sharpness).
//
// AMD's SDK DLL also carries FSR 3.1 and FSR 2.3: `upscaler=fsr3` / `fsr2` are the same plugin and pass (udpr.fsr3, udpr.fsr2) -
// the battle's stack jitter, motion vectors and reactive mask included - with AMD's provider of that version.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using static PcPlatform.PcFsr4Native;   // P/Invokes in Lustre.Player: compiled ahead of time on the phones (PcNativeCalls.cs)

namespace PcPlatform
{
    public static class PcFsr4
    {
        public const string Id = "udpr.fsr4", Id3 = "udpr.fsr3", Id2 = "udpr.fsr2";
        public const string DisplayName = "FidelityFX Super Resolution 4 (Vulkan)";
        public const string DisplayName3 = "FidelityFX Super Resolution 3 (Vulkan)", DisplayName2 = "FidelityFX Super Resolution 2 (Vulkan)";
        // NVIDIA's DLSS on the Linux player: the same pass, handed by the plugin to Lustre's DLSS module (liblustre_dlss.so in
        // dlss/ beside Lustre.x86_64 - built with NVIDIA's SDK, not in the repository). Windows runs Unity's own (nvidia.dlss4).
        public const string IdDlss = "udpr.dlss", DisplayNameDlss = "NVIDIA DLSS (Vulkan, Linux)";
        internal const int ProviderDlss = 100;     // (Frame.provider: the plugin's kProviderDlss)

        // one of this plugin's upscalers (the stack jitter, motion and reactive mask are theirs)
        public static bool IsOurs(string id) => id == Id || id == Id3 || id == Id2 || id == IdDlss;

        // (must match the plugin's Frame)
        [StructLayout(LayoutKind.Sequential)]
        internal struct Frame
        {
            public int handle, flags;
            public IntPtr color, depth, motion, output;
            public int renderW, renderH, maxRenderW, maxRenderH, outW, outH;
            public float jitterX, jitterY, motionScaleX, motionScaleY;
            public float cameraNear, cameraFar, fovY, deltaMs, sharpness;
            public int reset, dispatchFlags;
            public IntPtr opaqueOnly;          // the colour before the effects (reactive mask), or zero
            public float reactiveScale;
            public int provider;               // AMD's upscaler by major version (4, 3, 2)
        }

        internal const int EventDispatch = 0x46535234, EventDestroy = EventDispatch + 1;
        // AMD's FFX_UPSCALE_ENABLE_* (context)
        internal const int EnableHdr = 1 << 0, EnableDisplayResolutionMotionVectors = 1 << 1, EnableJitterCancellation = 1 << 2,
            EnableDepthInverted = 1 << 3, EnableAutoExposure = 1 << 5, EnableDynamicResolution = 1 << 6, EnableNonLinear = 1 << 8;

        // the plugin's functions: PcFsr4Native (Lustre.Player), imported with `using static`

        static int majors;           // the FSR versions AMD's files offer (bit n: n.x)

        // AMD's files offer FSR <major>.x
        public static bool Has(int major) => Ready && (majors & (1 << major)) != 0;

        // one of this plugin's upscalers runs here (asked of the plugin: right before URP's pipeline exists too)
        public static bool Supports(string id) => id == IdDlss ? DlssReady : id == Id ? Has(4) : id == Id3 ? Has(3) : id == Id2 && Has(2);


        // settings.ini fsr4_model = full (default: the model AMD's DLLs pick for this GPU) | lite: FSR 4 Lite, AMD's smaller
        // network for its integrated GPUs, which runs on any GPU FSR 4 takes - faster (RX 7900 XTX at 4K: 1.4 ms against 2.3 ms),
        // its own picture (2026-11-19: battle sharpness as the full model's, a little more stair-stepping on the Pokemon's edges;
        // ffx-vk-linux's ffxvkFsr4Model, November 2026 or later)
        internal static string Model
        {
            get
            {
                string m = PcSettingsIni.Get("fsr4_model");
                return string.Equals(m, "lite", StringComparison.OrdinalIgnoreCase) ? "lite" : "";
            }
        }

        // the players this upscaler is built for (the plugin: Assets/Plugins/Linux, Assets/Plugins/Windows)
        public static bool OnThisPlatform => PcSystem.LinuxPlayer || PcSystem.WindowsPlayer;

        static bool checkedOnce, ready;
        internal static IntPtr EventFunc;
        public static string Problem { get; private set; } = "FSR 4 through Vulkan is for the Linux and Windows players only";

        // the plugin's verdict, asked once (after the graphics device exists)
        public static bool Ready
        {
            get
            {
                if (checkedOnce)
                    return ready;
                checkedOnce = true;
                if (!OnThisPlatform)
                    return false;
                try
                {
                    if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Vulkan)
                        Problem = "FSR 4 here needs the Vulkan renderer (this is " + SystemInfo.graphicsDeviceType + ")";
                    else if (udpr_fsr4_frame_size() != Marshal.SizeOf<Frame>())
                        Problem = PluginFile + " does not match this build (frame " + udpr_fsr4_frame_size() + " bytes, "
                            + Marshal.SizeOf<Frame>() + " expected)";
                    else
                    {
                        try
                        {
                            udpr_fsr4_set_model(Model);
                        }
                        catch (EntryPointNotFoundException)
                        {
                        }
                        int state = udpr_fsr4_state();
                        ready = state == 4;
                        Problem = ready ? "" : Marshal.PtrToStringAnsi(udpr_fsr4_problem());
                        if (ready)
                        {
                            EventFunc = udpr_fsr4_event();
                            try
                            {
                                majors = udpr_fsr4_providers();
                                if ((majors & (1 << 4)) == 0)
                                    UnityEngine.Debug.Log("[PcPlatform] fsr4: " + Marshal.PtrToStringAnsi(udpr_fsr4_fsr4_problem()));
                            }
                            catch (EntryPointNotFoundException)
                            {
                                majors = 1 << 4;
                            }
                        }
                    }
                    UnityEngine.Debug.Log("[PcPlatform] fsr4: " + (ready ? "FSR " + Marshal.PtrToStringAnsi(udpr_fsr4_version())
                        + (Model == "lite" ? (Application.platform == RuntimePlatform.LinuxPlayer ? " (FSR 4 Lite asked for)"
                            : " (FSR 4 Lite asked for: taken when AMD's DLLs load - the plugin's log says)") : "") + " ready - FSR " + Versions() + " offered"
                        : "not available - " + Problem));
                }
                catch (Exception e)
                {
                    Problem = PluginFile + " missing (" + e.GetType().Name + ")";
                    UnityEngine.Debug.Log("[PcPlatform] fsr4: " + Problem);
                }
                return ready;
            }
        }

        static string PluginFile => Application.platform == RuntimePlatform.WindowsPlayer ? "lustre_fsr4.dll" : "liblustre_fsr4.so";

        static bool dlssChecked, dlssReady;
        public static string DlssProblem { get; private set; } = "DLSS through Lustre's module is for the Linux player only";

        // the plugin's DLSS verdict (Linux), asked once after the graphics device exists
        public static bool DlssReady
        {
            get
            {
                if (dlssChecked)
                    return dlssReady;
                dlssChecked = true;
                if (!PcSystem.LinuxPlayer)
                    return false;
                try
                {
                    if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Vulkan)
                        DlssProblem = "DLSS here needs the Vulkan renderer (this is " + SystemInfo.graphicsDeviceType + ")";
                    else if (udpr_fsr4_frame_size() != Marshal.SizeOf<Frame>())
                        DlssProblem = PluginFile + " does not match this build";
                    else
                    {
                        dlssReady = udpr_dlss_state() == 1;
                        DlssProblem = dlssReady ? "" : Marshal.PtrToStringAnsi(udpr_dlss_problem());
                        if (dlssReady && EventFunc == IntPtr.Zero)
                            EventFunc = udpr_fsr4_event();
                    }
                }
                catch (EntryPointNotFoundException)
                {
                    DlssProblem = PluginFile + " has no DLSS (an older plugin)";
                }
                catch (Exception e)
                {
                    DlssProblem = PluginFile + " missing (" + e.GetType().Name + ")";
                }
                UnityEngine.Debug.Log("[PcPlatform] dlss: " + (dlssReady ? Marshal.PtrToStringAnsi(udpr_dlss_version()) + " ready"
                    : "not available - " + DlssProblem));
                return dlssReady;
            }
        }

        static string Versions()
        {
            var v = new List<string>();
            for (int m = 9; m >= 1; m--)
                if ((majors & (1 << m)) != 0)
                    v.Add(m.ToString());
            return string.Join(", ", v);
        }

        // frame records for the render thread: a ring the plugin reads when the event runs (a few frames behind at most)
        const int RingSize = 64;
        static IntPtr ring;
        static int ringNext;

        // contexts URP is done with: destroyed in the plugin from the next upscale's own command buffer. URP hands
        // IUpscalerContext.Cleanup a command buffer it never runs - the plugin got no destroy, AMD's runtime refused a new
        // context after 8 live ones, and each frame's retry took memory (Lumi's radar test: 12 GB within seconds, killed)
        static readonly List<int> pendingDestroy = new List<int>();

        internal static void QueueDestroy(int handle)
        {
            lock (pendingDestroy)
                pendingDestroy.Add(handle);
        }

        // ---- releasing what an upscaler no longer uses (DLSS stayed allocated after a switch)
        // URP drops a context only after 400 frames without use, and nothing used to reach the plugin until one of our upscalers
        // ran again: after a switch to STP, FSR 1, bilinear or Native the plugin kept its FSR context or DLSS feature (and the
        // module the NGX feature) for good. Now a context none of our upscalers dispatched for IdleFrames frames - the upscaler
        // changed, or its camera stopped - has its plugin side released (URP may keep the object: the plugin makes a fresh one
        // when it is used again), and the destroys go to the plugin from a command buffer of their own each frame, followed by a
        // few collect events, so what the GPU was still using is freed once it is past it.
        internal const int IdleFrames = 30;
        const int CollectFrames = 8;           // (frames in flight are fewer)
        static readonly Dictionary<int, PcFsr4Context> live = new Dictionary<int, PcFsr4Context>();
        static int collectUntil = -1;
        static CommandBuffer housekeepCmd;

        internal static void Track(PcFsr4Context c)
        {
            lock (live)
                live[c.handle] = c;
        }

        internal static void Untrack(PcFsr4Context c)
        {
            lock (live)
                live.Remove(c.handle);
        }

        // the contexts the plugin holds something for (PcTest's upscaling state)
        internal static string Resident(out int all, out int dlss)
        {
            all = dlss = 0;
            var held = new List<string>();
            lock (live)
                foreach (var c in live.Values)
                    if (c.resident)
                    {
                        all++;
                        if (c.provider == ProviderDlss)
                            dlss++;
                        held.Add(c.handle + " " + c.owner);
                    }
            return all + " held" + (held.Count > 0 ? ": " + string.Join(", ", held) : "");
        }

        static void Housekeep(ScriptableRenderContext _, List<Camera> __)
        {
            int now = Time.frameCount;
            lock (live)
                foreach (var c in live.Values)
                    if (c.resident && now - c.lastDispatchFrame > IdleFrames)
                    {
                        c.resident = false;
                        QueueDestroy(c.handle);
                        if (PcFsr4Upscaler.LogFrames || c.provider == ProviderDlss)
                            UnityEngine.Debug.Log("[PcPlatform] upscaling: context " + c.handle + " (" + c.owner + ") unused for " + IdleFrames
                                + " frames - released in the plugin");
                    }
            bool any;
            lock (pendingDestroy)
                any = pendingDestroy.Count > 0;
            if (any)
                collectUntil = now + CollectFrames;
            if ((!any && now > collectUntil) || EventFunc == IntPtr.Zero)
                return;
            housekeepCmd ??= new CommandBuffer { name = "Lustre upscaler housekeeping" };
            housekeepCmd.Clear();
            FlushDestroys(housekeepCmd);
            housekeepCmd.IssuePluginEventAndData(EventFunc, EventDestroy, IntPtr.Zero);    // (handle 0: collect only)
            Graphics.ExecuteCommandBuffer(housekeepCmd);
        }

        internal static void FlushDestroys(CommandBuffer cmd)
        {
            lock (pendingDestroy)
            {
                foreach (int h in pendingDestroy)
                    cmd.IssuePluginEventAndData(EventFunc, EventDestroy, new IntPtr(h));
                pendingDestroy.Clear();
            }
        }

        // ---- reactive mask
        // A temporal upscaler averages each pixel with its history; what changes completely every frame - the battle's effects
        // (hit sparks, flashes: layer Effect, drawn as transparents by the overlay CharaEffectCam) - was averaged away (a Tackle's
        // sparks ~85 % weaker than at native). AMD's generator makes a reactive mask from the colour before and after the effects
        // (the plugin), which tells FSR 4 to take those pixels from the current frame. The colour before the effects is copied in
        // the first overlay of a jittered stack that draws the Effect layer, just before its transparents (the characters, drawn
        // as opaques, stay out of the mask and keep their detail). settings.ini fsr4_reactive = the mask's strength (default 1,
        // 0 = no mask).
        const int EffectLayer = 22;
        static RTHandle preEffects;
        static int preEffectsFrame = -1;
        static Camera preEffectsBase;
        static float reactiveScale = -1f;
        internal static float ReactiveScale
        {
            get
            {
                if (reactiveScale < 0f)
                {
                    string v = PcSettingsIni.Get("fsr4_reactive");
                    reactiveScale = v != null && float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                        out float x) ? Mathf.Clamp(x, 0f, 4f) : 1f;
                }
                return reactiveScale;
            }
        }

        internal static bool WantsPreEffects(UniversalCameraData cameraData)
        {
            var camera = cameraData.camera;
            if (ReactiveScale <= 0f || cameraData.renderType != CameraRenderType.Overlay || cameraData.baseCamera == null || camera == null)
                return false;
            if ((camera.cullingMask & (1 << EffectLayer)) == 0 || preEffectsFrame == Time.frameCount)
                return false;
            if (PcUpscaling.ActiveId == IdDlss)
                return false;       // (DLSS takes no reactive mask from us)
            return StackJitter(cameraData.baseCamera, out _);
        }

        internal sealed class PreEffectsPass : ScriptableRenderPass
        {
            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var cameraData = frameData.Get<UniversalCameraData>();
                var resources = frameData.Get<UniversalResourceData>();
                if (!WantsPreEffects(cameraData) || !resources.activeColorTexture.IsValid())
                    return;
                var desc = renderGraph.GetTextureDesc(resources.activeColorTexture);
                if (preEffects == null || preEffects.rt == null || preEffects.rt.width != desc.width || preEffects.rt.height != desc.height
                    || preEffects.rt.graphicsFormat != desc.format)
                {
                    preEffects?.Release();
                    preEffects = RTHandles.Alloc(desc.width, desc.height, desc.format, name: "_PcFsr4PreEffects");
                }
                renderGraph.AddCopyPass(resources.activeColorTexture, renderGraph.ImportTexture(preEffects), "Lustre FSR 4 colour before the effects");
                preEffectsFrame = Time.frameCount;
                preEffectsBase = cameraData.baseCamera;
            }
        }

        // ---- the stack's motion vectors
        // URP draws an object's motion only into the motion texture of the camera that draws the object. A jittered stack is
        // upscaled on its last overlay (PcUpscaling) - in battle DepthCam, which draws only a depth-only layer - so its motion
        // texture held camera motion alone, while the Pokemon and trainers are drawn by CharaEffectCam. The overlay of the stack
        // that draws the Character layer therefore renders motion vectors too (camera motion + its objects, from the per-object
        // pass the shader stage adds) and they are copied for the upscale, which reads them instead.
        const int CharacterLayer = 20;
        static RTHandle stackMotion;
        static int stackMotionFrame = -1;
        static Camera stackMotionBase;

        // the overlay that draws the characters: its motion vectors (with DrawCharacterMotion's) for the stack's upscale
        internal static bool WantsStackMotion(Camera camera, Camera baseCamera, bool overlay)
        {
            return !NoStackMotion && IsOurs(PcUpscaling.ActiveId) && overlay && camera != null && baseCamera != null
                && (camera.cullingMask & (1 << CharacterLayer)) != 0 && StackJitter(baseCamera, out _);
        }

        internal sealed class StackMotionPass : ScriptableRenderPass
        {
            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var cameraData = frameData.Get<UniversalCameraData>();
                var resources = frameData.Get<UniversalResourceData>();
                if (!WantsStackMotion(cameraData.camera, cameraData.baseCamera, cameraData.renderType == CameraRenderType.Overlay)
                    || !resources.motionVectorColor.IsValid())
                    return;
                DrawCharacterMotion(renderGraph, frameData, cameraData, resources);
                var desc = renderGraph.GetTextureDesc(resources.motionVectorColor);
                if (stackMotion == null || stackMotion.rt == null || stackMotion.rt.width != desc.width || stackMotion.rt.height != desc.height
                    || stackMotion.rt.graphicsFormat != desc.format)
                {
                    stackMotion?.Release();
                    stackMotion = RTHandles.Alloc(desc.width, desc.height, desc.format, name: "_PcStackMotion");
                }
                renderGraph.AddCopyPass(resources.motionVectorColor, renderGraph.ImportTexture(stackMotion), "Lustre the stack's motion vectors");
                stackMotionFrame = Time.frameCount;
                stackMotionBase = cameraData.baseCamera;
                if (MvProbe && Time.frameCount % 60 == 0)
                    Probe(stackMotion.rt, cameraData.baseCamera);
            }
        }

        // debugging: LUSTRE_FSR4_MV_PROBE=1 logs the stack's motion vectors (the copy of the previous frame: read before this frame's
        // copy runs) at a few points of the battle - Turtwig, Bidoof, grass, a tree, the sky - every 60 frames, with the jitter
        static readonly bool MvProbe = PcEnvironment.Get("FSR4_MV_PROBE") == "1";
        static Vector2 probePrevJitter;
        static void Probe(RenderTexture rt, Camera stackBase)
        {
            if (rt == null)
                return;
            stackJitter.TryGetValue(stackBase, out Vector2 jitter);
            Vector2 prev = probePrevJitter;
            probePrevJitter = jitter;
            int w = rt.width, h = rt.height, frame = Time.frameCount;
            UnityEngine.Rendering.AsyncGPUReadback.Request(rt, 0, req =>
            {
                if (req.hasError)
                    return;
                var data = req.GetData<ushort>();
                var points = new[] { ("turtwig", 0.31f, 0.66f), ("bidoof", 0.66f, 0.62f), ("grass", 0.5f, 0.85f), ("tree", 0.45f, 0.25f), ("sky", 0.5f, 0.03f) };
                var sb = new System.Text.StringBuilder("[PcPlatform] fsr4 mv probe frame " + frame + " " + w + "x" + h + " jitter " + jitter.ToString("F3")
                    + " (probe before " + prev.ToString("F3") + "), pixels:");
                foreach (var (name, x, y) in points)    // (x, y from the top left; the readback's rows start at the bottom)
                {
                    int px = Mathf.Clamp((int)(x * w), 0, w - 1), py = Mathf.Clamp((int)((1f - y) * h), 0, h - 1);
                    int i = (py * w + px) * 2;
                    float mx = Mathf.HalfToFloat(data[i]), my = Mathf.HalfToFloat(data[i + 1]);
                    sb.Append(" " + name + " (" + (mx * w).ToString("F3") + ", " + (my * h).ToString("F3") + ")");
                }
                int big = 0;
                float max = 0f;
                for (int k = 0; k + 1 < data.Length; k += 2)
                {
                    float vx = Mathf.HalfToFloat(data[k]) * w, vy = Mathf.HalfToFloat(data[k + 1]) * h;
                    float len = Mathf.Sqrt(vx * vx + vy * vy);
                    if (len > 4f)
                        big++;
                    if (len > max)
                        max = len;
                }
                sb.Append("; pixels over 4 px " + big + ", largest " + max.ToString("F1") + " px, timescale " + Time.timeScale);
                UnityEngine.Debug.Log(sb.ToString());
            });
        }

        // ---- the characters' motion vectors again, through the SRP Batcher
        // In the battle's character overlay Unity hands the Pokemon's motion draws (Mitake shaders, URP's motion pass by UsePass -
        // not SRP Batcher compatible) unity_MatrixPreviousM = identity (RenderDoc: all ten draws; unity_ObjectToWorld their real
        // transform, unity_MotionVectorsParams.x 1). The skinned previous positions then went through no transform: about 10000
        // pixels of 640x360 moved by tens to hundreds of pixels in every idle moment of a battle (LUSTRE_FSR4_MV_PROBE). The field's
        // camera draws the same kind of shader with correct matrices (RenderDoc, the player included), and flagging the stack's
        // cameras with DepthTextureMode.MotionVectors did not help - why the engine leaves it unset there is not known. Drawn here
        // once more over URP's result with URP's own motion shader as an override material, the SRP Batcher gives each renderer
        // its own matrices: no pixel over 4 px through the same battle. LUSTRE_FSR4_CHARA_MV=0: not (URP's result as it is).
        // In player builds this pass does not run: nothing references URP's shader, so the build leaves it out and Shader.Find
        // finds none ("URP's motion vector shader not found" in every a23 and b2 battle log). Nor is it needed there now: in a b2
        // player (2026-12-19, LUSTRE_FSR4_MV_PROBE=1, test 03_battle_exp, 96 probes) URP's own motion vectors had no pixel over 4 px
        // in the battle's idle moments (largest 0.6-3 px); only camera pans moved more, the whole picture alike. Putting the shader
        // in the build (GraphicsSettings' always-included shaders) would turn this pass on, untested in a player.
        static readonly bool NoCharaMotion = PcEnvironment.Get("FSR4_CHARA_MV") == "0";
        static Material motionMaterial;
        static bool motionMaterialFailed;
        static readonly ShaderTagId MotionVectorsTag = new ShaderTagId("MotionVectors");

        sealed class CharaMotionData
        {
            public RendererListHandle list;
        }

        static void DrawCharacterMotion(RenderGraph renderGraph, ContextContainer frameData, UniversalCameraData cameraData, UniversalResourceData resources)
        {
            if (NoCharaMotion || !resources.motionVectorDepth.IsValid())
                return;
            if (motionMaterial == null && !motionMaterialFailed)
            {
                var shader = Shader.Find("Hidden/Universal Render Pipeline/ObjectMotionVectorFallback");
                if (shader == null || !shader.isSupported)
                {
                    motionMaterialFailed = true;
                    UnityEngine.Debug.LogWarning("[PcPlatform] fsr4: URP's motion vector shader not found - the characters' motion vectors stay as URP drew them");
                    return;
                }
                motionMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (motionMaterial == null)
                return;
            var renderingData = frameData.Get<UniversalRenderingData>();
            var lightData = frameData.Get<UniversalLightData>();
            using (var builder = renderGraph.AddRasterRenderPass<CharaMotionData>("Lustre character motion vectors (SRP Batcher)", out var data))
            {
                var drawing = RenderingUtils.CreateDrawingSettings(MotionVectorsTag, renderingData, cameraData, lightData, SortingCriteria.CommonOpaque);
                drawing.overrideMaterial = motionMaterial;
                drawing.overrideMaterialPassIndex = 0;
                drawing.perObjectData = PerObjectData.MotionVectors;
                var filtering = new FilteringSettings(RenderQueueRange.opaque, cameraData.camera.cullingMask);
                data.list = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, filtering));
                builder.UseRendererList(data.list);
                builder.SetRenderAttachment(resources.motionVectorColor, 0, AccessFlags.ReadWrite);
                builder.SetRenderAttachmentDepth(resources.motionVectorDepth, AccessFlags.ReadWrite);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc((CharaMotionData d, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(d.list));
            }
        }

        // this frame's stack motion vectors, imported (invalid: none - the upscaling camera's own are used)
        static readonly bool NoStackMotion = PcEnvironment.Get("FSR4_STACK_MV") == "0";   // debugging
        internal static TextureHandle StackMotion(RenderGraph renderGraph, Camera stackBase)
        {
            if (NoStackMotion || stackMotion == null || stackMotionFrame != Time.frameCount || stackMotionBase != stackBase)
                return TextureHandle.nullHandle;
            return renderGraph.ImportTexture(stackMotion);
        }

        // the colour before the effects of this frame's stack, imported (invalid: none this frame)
        internal static TextureHandle PreEffects(RenderGraph renderGraph, Camera stackBase)
        {
            if (preEffects == null || preEffectsFrame != Time.frameCount || preEffectsBase != stackBase)
                return TextureHandle.nullHandle;
            return renderGraph.ImportTexture(preEffects);
        }

        internal static IntPtr Push(Frame frame)
        {
            int size = Marshal.SizeOf<Frame>();
            if (ring == IntPtr.Zero)
                ring = Marshal.AllocHGlobal(size * RingSize);       // (lives as long as the game)
            IntPtr slot = ring + size * ringNext;
            ringNext = (ringNext + 1) % RingSize;
            Marshal.StructureToPtr(frame, slot, false);
            return slot;
        }

        // the Options rows (PcUpscalingOptions, saved to settings.ini by PcUpscaling)
        internal static void SetSharpness(float v) => sharpness = Mathf.Clamp01(v);

        internal static void SetModel(bool lite)
        {
            if (!OnThisPlatform)
                return;
            try
            {
                udpr_fsr4_set_model(lite ? "lite" : "");      // (contexts made before are made again with the new model)
            }
            catch (Exception)
            {
            }
        }

        static float sharpness = -1f;
        internal static float Sharpness
        {
            get
            {
                if (sharpness < 0f)
                {
                    // default 0.5: AMD's sharpening. FSR 4 at render scale 0.5 kept ~70 % of native's detail in the frozen battle
                    // (Laplacian 6.45 vs 9.22; field 5.07 vs 6.06) - not the motion vectors, the reactive mask or the frame time;
                    // 0.6 brought 7.45 / 5.79, 1.0 overshot native (9.65 / 7.25)
                    sharpness = 0.5f;
                    string s = PcSettingsIni.Get("fsr4_sharpness");
                    if (!string.IsNullOrEmpty(s) && float.TryParse(s, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out float v))
                        sharpness = Mathf.Clamp01(v);
                }
                return sharpness;
            }
        }

        // registered before URP's pipeline is made (it instantiates the registered upscalers then)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Register()
        {
            if (!OnThisPlatform && !Application.isEditor)
                return;
            UpscalerRegistry.Register<PcFsr4Upscaler>(Id, DisplayName);
            UpscalerRegistry.Register<PcFsr3Upscaler>(Id3, DisplayName3);
            UpscalerRegistry.Register<PcFsr2Upscaler>(Id2, DisplayName2);
            if (Application.platform == RuntimePlatform.LinuxPlayer)
                UpscalerRegistry.Register<PcDlssUpscaler>(IdDlss, DisplayNameDlss);
            RenderPipelineManager.beginCameraRendering -= JitterStack;
            RenderPipelineManager.beginCameraRendering += JitterStack;
            RenderPipelineManager.endCameraRendering -= Unjitter;
            RenderPipelineManager.endCameraRendering += Unjitter;
            RenderPipelineManager.endContextRendering -= Housekeep;
            RenderPipelineManager.endContextRendering += Housekeep;
        }

        // ---- jitter for a camera with a stack ----
        // URP neither jitters nor renders motion vectors for a camera that has a camera stack (UniversalCameraData.
        // IsTemporalAAEnabled: "No Camera stack") - but a compositor's main camera carries its layers as a stack (the battle's
        // always): a temporal upscaler then gets the same samples every frame and no motion, and a panning camera smears. For such
        // a camera under FSR 4 the jitter is put on the projections here (the main camera's and its layers', as URP's own:
        // Translate(2 x jitter / render size) x projection), PcUrpCameraFeature asks for motion vectors, and the upscale is told
        // the jitter (and that the motion vectors include it: URP takes them from these projections).
        static readonly Dictionary<Camera, Vector2> stackJitter = new Dictionary<Camera, Vector2>();
        static readonly HashSet<Camera> jittered = new HashSet<Camera>();
        static readonly Dictionary<Camera, int> stackFrame = new Dictionary<Camera, int>();

        // a camera whose stack the jitter is put on this frame (its upscale's jitter)
        internal static bool StackJitter(Camera camera, out Vector2 jitter) => stackJitter.TryGetValue(camera, out jitter);

        // (PcUpscaling moves the stack's post-processing - the upscale - to its last active overlay: the base's own flag is off)
        internal static bool WantsStackJitter(Camera camera)
        {
            if (camera == null || !IsOurs(PcUpscaling.ActiveId) || PcUpscaling.UpscaledStackBase(camera, null) != camera)
                return false;
            var data = camera.GetUniversalAdditionalCameraData();
            return data != null && data.cameraStack != null && data.cameraStack.Count > 0;
        }

        static void JitterStack(ScriptableRenderContext context, Camera camera)
        {
            if (!WantsStackJitter(camera))
            {
                stackJitter.Remove(camera);
                return;
            }
            float scale = PcUpscaling.RenderScale;
            int w = Mathf.Max(1, (int)(camera.pixelWidth * scale)), h = Mathf.Max(1, (int)(camera.pixelHeight * scale));
            stackFrame.TryGetValue(camera, out int frame);
            stackFrame[camera] = frame + 1;
            Vector2 jitter = PcFsr4Upscaler.Jitter(frame, 1f / scale);
            stackJitter[camera] = jitter;
            var offset = Matrix4x4.Translate(new Vector3(jitter.x * 2f / w, jitter.y * 2f / h, 0f));
            Apply(camera, offset);
            foreach (var layer in camera.GetUniversalAdditionalCameraData().cameraStack)
                if (layer != null && layer.isActiveAndEnabled)
                    Apply(layer, offset);
        }

        static void Apply(Camera camera, Matrix4x4 offset)
        {
            camera.ResetProjectionMatrix();
            camera.projectionMatrix = offset * camera.projectionMatrix;
            jittered.Add(camera);
        }

        static void Unjitter(ScriptableRenderContext context, Camera camera)
        {
            if (camera != null && jittered.Remove(camera))
                camera.ResetProjectionMatrix();
        }
    }

    // one per camera: the plugin's context handle (its own temporal history)
    public sealed class PcFsr4Context : IUpscalerContext
    {
        static int nextHandle = 1;
        public readonly int handle = nextHandle++;
        public Vector2Int createdForDisplayResolution { get; }
        public int lastUsedFrame { get; set; }
        internal readonly string owner;            // the upscaler that made it
        internal readonly int provider;            // its Frame.provider
        internal int lastDispatchFrame;            // the last frame its upscaler dispatched it (PcFsr4.Housekeep)
        internal bool resident;                    // the plugin holds something for it

        public PcFsr4Context(Vector2Int displayResolution, string owner, int provider)
        {
            createdForDisplayResolution = displayResolution;
            this.owner = owner;
            this.provider = provider;
            PcFsr4.Track(this);
            if (PcFsr4Upscaler.LogFrames)
                UnityEngine.Debug.Log("[PcPlatform] fsr4 context " + handle + " created (" + displayResolution + ") frame " + Time.frameCount);
        }

        public bool IsValidForOptions(UpscalerOptions options) => true;

        public void Cleanup(CommandBuffer cmd)
        {
            if (PcFsr4Upscaler.LogFrames)
                UnityEngine.Debug.Log("[PcPlatform] fsr4 context " + handle + " cleanup, command buffer " + (cmd != null) + " frame " + Time.frameCount);
            PcFsr4.Untrack(this);
            PcFsr4.QueueDestroy(handle);         // (the command buffer passed here is not run: PcFsr4.Housekeep / FlushDestroys)
        }
    }

    // AMD's FSR 4, 3 and 2 through the plugin: one pass, AMD's provider of the version
    public sealed class PcFsr4Upscaler : PcFfxUpscaler
    {
        public override string upscalerId => PcFsr4.Id;
        public override string name => PcFsr4.DisplayName;
        protected override int Major => 4;
    }

    public sealed class PcFsr3Upscaler : PcFfxUpscaler
    {
        public override string upscalerId => PcFsr4.Id3;
        public override string name => PcFsr4.DisplayName3;
        protected override int Major => 3;
    }

    public sealed class PcFsr2Upscaler : PcFfxUpscaler
    {
        public override string upscalerId => PcFsr4.Id2;
        public override string name => PcFsr4.DisplayName2;
        protected override int Major => 2;
    }

    // NVIDIA's DLSS (Linux): the same pass and inputs, the plugin hands the frame to Lustre's DLSS module (DLAA at render scale 1)
    public sealed class PcDlssUpscaler : PcFfxUpscaler
    {
        public override string upscalerId => PcFsr4.IdDlss;
        public override string name => PcFsr4.DisplayNameDlss;
        protected override int Major => 0;
        protected override int Provider => PcFsr4.ProviderDlss;
        protected override bool Available => PcFsr4.DlssReady;
        public override bool isSupportedOnDevice => PcFsr4.DlssReady;
    }

    public abstract class PcFfxUpscaler : AbstractUpscaler
    {
        protected abstract int Major { get; }
        // Frame.provider: AMD's FSR by major version, or PcFsr4.ProviderDlss
        protected virtual int Provider => Major;
        // the plugin runs this upscaler's kind (AMD's runtime, or the DLSS module)
        protected virtual bool Available => PcFsr4.Ready;
        public override bool isSupportedOnDevice => PcFsr4.Has(Major);
        public override bool isTemporal => true;
        public override bool supportsSharpening => true;

        public override IUpscalerContext CreateContext(UpscalerOptions options, Vector2Int displayResolution)
            => Available ? new PcFsr4Context(displayResolution, upscalerId, Provider) : null;

        public override void CalculateJitter(int frameIndex, float upscaleRatio, out Vector2 jitter, out bool allowScaling)
        {
            allowScaling = false;
            jitter = Available && !NoJitter ? Jitter(frameIndex, upscaleRatio) : Vector2.zero;
        }

        public override float CalculateMipBias(Vector2Int preUpscaleResolution, Vector2Int postUpscaleResolution)
            => Available ? MipBias(preUpscaleResolution, postUpscaleResolution)
                : base.CalculateMipBias(preUpscaleResolution, postUpscaleResolution);

        // (as URP's FSRUtils, which is compiled only where Unity's AMD module is: Windows)
        // Halton(2, 3) jitter over 8 x ratio^2 phases
        internal static Vector2 Jitter(int frameIndex, float upscaleRatio)
        {
            int phases = Mathf.Max(1, Mathf.FloorToInt(8f * upscaleRatio * upscaleRatio + 0.5f));
            int i = frameIndex % phases + 1;
            return new Vector2(HaltonSequence.Get(i, 2) - 0.5f, HaltonSequence.Get(i, 3) - 0.5f);
        }

        static float MipBias(Vector2Int pre, Vector2Int post)
            => Mathf.Min(Mathf.Log((float)pre.x / post.x, 2f), Mathf.Log((float)pre.y / post.y, 2f)) - 1f;

        // the full-resolution storage texture AMD's dispatch writes. The descriptor follows URP's STP pass (Unity Companion License,
        // see THIRD_PARTY.md)
        static TextureHandle OutputTexture(RenderGraph renderGraph, UpscalingIO io, string name)
        {
            TextureDesc desc = io.cameraColor.GetDescriptor(renderGraph);
            desc.width = io.postUpscaleResolution.x;
            desc.height = io.postUpscaleResolution.y;
            desc.format = GraphicsFormatUtility.GetLinearFormat(desc.format);
            desc.msaaSamples = MSAASamples.None;
            desc.useMipMap = false;
            desc.autoGenerateMips = false;
            desc.useDynamicScale = false;
            desc.anisoLevel = 0;
            desc.discardBuffer = false;
            desc.enableRandomWrite = true;
            desc.name = name;
            desc.clearBuffer = false;
            desc.filterMode = FilterMode.Bilinear;
            return renderGraph.CreateTexture(desc);
        }

        // debugging: LUSTRE_FSR4_NO_JITTER=1 renders unjittered (FSR 4 then has one sample per pixel each frame)
        static readonly bool NoJitter = PcEnvironment.Get("FSR4_NO_JITTER") == "1";
        // debugging: LUSTRE_FSR4_LOG=1 logs the upscale's inputs every 30th frame, on a history reset and on a second upscale in a frame
        internal static readonly bool LogFrames = PcEnvironment.Get("FSR4_LOG") == "1";
        static int logFrame, logCount;

        sealed class PassData
        {
            public PcFsr4.Frame frame;
            public TextureHandle color, depth, motion, output, preEffects;
        }

        static bool loggedTextures, loggedSkip;

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (!Available)
                return;
            UpscalingIO io = frameData.Get<UpscalingIO>();
            if (!(io.context is PcFsr4Context context) || !io.cameraColor.IsValid() || !io.cameraDepth.IsValid() || !io.motionVectorColor.IsValid())
            {
                if (!loggedSkip)
                {
                    loggedSkip = true;
                    UnityEngine.Debug.LogWarning("[PcPlatform] fsr4: frame not upscaled - context " + (io.context == null ? "none" : io.context.GetType().Name)
                        + ", colour " + io.cameraColor.IsValid() + ", depth " + io.cameraDepth.IsValid() + ", motion " + io.motionVectorColor.IsValid());
                }
                return;
            }
            TextureHandle output = OutputTexture(renderGraph, io, "_PcFsr4Output");

            using (var builder = renderGraph.AddUnsafePass<PassData>("Lustre FSR 4 (Vulkan)", out var data))
            {
                // the game is in gamma colour space: its colour holds display (gamma-encoded) values whatever the buffer's format
                // (URP gives the upscaler a float buffer here even with HDR off). (Passing that as HDR too was tried for the
                // battle's lost hit glow: no difference - the glow is lost to the temporal accumulation, see PcUpscaling.)
                int flags = PcFsr4.EnableAutoExposure;
                if (QualitySettings.activeColorSpace == ColorSpace.Gamma)
                    flags |= PcFsr4.EnableNonLinear;
                else if (io.hdrInput)
                    flags |= PcFsr4.EnableHdr;
                if (io.motionVectorTextureSize == io.postUpscaleResolution)
                    flags |= PcFsr4.EnableDisplayResolutionMotionVectors;
                if (io.jitteredMotionVectors)
                    flags |= PcFsr4.EnableJitterCancellation;
                if (io.invertedDepth)
                    flags |= PcFsr4.EnableDepthInverted;
                if (io.dynamicResolution.HasValue)
                    flags |= PcFsr4.EnableDynamicResolution;

                Vector2 jitter = io.subpixelJitter;
                var cameraData = frameData.Get<UniversalCameraData>();
                var camera = cameraData.camera;
                var stackBase = cameraData.baseCamera != null ? cameraData.baseCamera : camera;    // the upscale runs on its last overlay
                if (PcFsr4.StackJitter(stackBase, out Vector2 stack))
                {
                    jitter = stack;
                    flags |= PcFsr4.EnableJitterCancellation;      // (URP's motion vectors come from the jittered projections)
                }
                float mvSign = io.motionVectorDirection == UpscalingIO.MotionVectorDirection.PreviousFrameToCurrentFrame ? -1f : 1f;
                bool ndc = io.motionVectorDomain == UpscalingIO.MotionVectorDomain.NDC;
                context.lastDispatchFrame = Time.frameCount;
                context.resident = true;
                data.frame = new PcFsr4.Frame
                {
                    handle = context.handle,
                    flags = flags,
                    renderW = io.preUpscaleResolution.x,
                    renderH = io.preUpscaleResolution.y,
                    maxRenderW = io.maxPreUpscaleResolution.x,
                    maxRenderH = io.maxPreUpscaleResolution.y,
                    outW = io.postUpscaleResolution.x,
                    outH = io.postUpscaleResolution.y,
                    jitterX = jitter.x,
                    jitterY = jitter.y,
                    motionScaleX = mvSign * (ndc ? io.motionVectorTextureSize.x : 1f),
                    motionScaleY = mvSign * (ndc ? io.motionVectorTextureSize.y : 1f),
                    cameraNear = io.nearClipPlane,
                    cameraFar = io.farClipPlane,
                    fovY = io.fieldOfViewDegrees * Mathf.Deg2Rad,
                    // the time between frames as shown, not game time: URP's io.deltaTime follows Time.timeScale (0 while the game
                    // is paused or frozen, smaller under slow motion) and FSR takes the frame time for its history and exposure
                    deltaMs = Mathf.Max(Time.unscaledDeltaTime, 0.0001f) * 1000f,
                    sharpness = PcFsr4.Sharpness,
                    reset = io.resetHistory ? 1 : 0,
                    provider = Provider,
                };
                if (LogFrames)
                {
                    int f = Time.frameCount;
                    if (f != logFrame)
                    {
                        logFrame = f;
                        logCount = 0;
                    }
                    logCount++;
                    if (f % 30 == 0 || logCount > 1 || io.resetHistory)
                        UnityEngine.Debug.Log("[PcPlatform] fsr4 frame " + f + " #" + logCount + " camera '" + camera.name + "' context "
                            + context.GetHashCode() + " base '" + stackBase.name + "' stack " + PcFsr4.StackJitter(stackBase, out _) + " jitter " + jitter.ToString("F3")
                            + " urp " + io.subpixelJitter.ToString("F3") + " reset " + io.resetHistory + " " + io.preUpscaleResolution
                            + " -> " + io.postUpscaleResolution + " mv " + io.motionVectorTextureSize + " fov " + io.fieldOfViewDegrees.ToString("F2")
                            + " near " + io.nearClipPlane + " far " + io.farClipPlane + " flags " + flags);
                }
                data.color = io.cameraColor;
                data.depth = io.cameraDepth;
                TextureHandle stackMv = PcFsr4.StackMotion(renderGraph, stackBase);
                data.motion = stackMv.IsValid() ? stackMv : io.motionVectorColor;
                data.preEffects = PcFsr4.PreEffects(renderGraph, stackBase);
                if (data.preEffects.IsValid())
                {
                    builder.UseTexture(data.preEffects);
                    data.frame.reactiveScale = PcFsr4.ReactiveScale;
                }
                data.output = output;
                builder.UseTexture(io.cameraColor);
                builder.UseTexture(io.cameraDepth);
                builder.UseTexture(data.motion);
                builder.UseTexture(output, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc((PassData d, UnsafeGraphContext ctx) =>
                {
                    var frame = d.frame;
                    frame.color = Native(d.color);
                    frame.depth = Native(d.depth);
                    frame.motion = Native(d.motion);
                    frame.opaqueOnly = d.preEffects.IsValid() ? Native(d.preEffects) : IntPtr.Zero;
                    frame.output = Native(d.output);
                    if (!loggedTextures)
                    {
                        loggedTextures = true;
                        UnityEngine.Debug.Log("[PcPlatform] fsr4: first frame " + frame.renderW + "x" + frame.renderH + " -> " + frame.outW
                            + "x" + frame.outH + ", flags " + frame.flags + ", textures " + Describe(d.color) + " / " + Describe(d.depth)
                            + " / " + Describe(d.motion) + " / " + Describe(d.output));
                    }
                    CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                    PcFsr4.FlushDestroys(cmd);
                    cmd.IssuePluginEventAndData(PcFsr4.EventFunc, PcFsr4.EventDispatch, PcFsr4.Push(frame));
                });
            }
            io.cameraColor = output;
        }

        static IntPtr Native(TextureHandle handle)
        {
            RTHandle rt = handle;
            Texture t = rt != null ? (rt.rt != null ? rt.rt : rt.externalTexture) : null;
            return t != null ? t.GetNativeTexturePtr() : IntPtr.Zero;
        }

        static string Describe(TextureHandle handle)
        {
            RTHandle rt = handle;
            if (rt == null)
                return "null";
            if (rt.rt != null)
                return rt.rt.name + " " + rt.rt.width + "x" + rt.rt.height + " " + rt.rt.graphicsFormat + "/" + rt.rt.depthStencilFormat;
            return rt.externalTexture != null ? rt.externalTexture.name : "?";
        }
    }
}
#endif
