#if !SWITCH
// PC platform layer: the game's camera command buffers under the Universal Render Pipeline.
//
// The game composes its 3D view with camera command buffers. MultipleCameraCompositor (field) and BattleMultipleCameraCompositor
// (battle) point a main camera and its layer cameras at one off-screen colour + depth buffer (SetTargetBuffers, the layers with
// clearFlags Nothing), publish depth copies as _OpaqueDepthTexture / _GlobalDepthTexture, and copy the colour to the screen in
// a command buffer on the compositor's own camera. URP runs no camera command buffers and ignores SetTargetBuffers, so under URP
// the compositors call this instead:
//   Stack(main, layer)          the layer camera becomes a URP Overlay camera in the main camera's stack, without a depth clear
//                               (what clearFlags Nothing on a shared buffer did); the stack renders into the main camera's
//                               targetTexture
//   Blit(camera, rt, when)      copies rt over the camera's colour at that point of its frame (the resolve command buffer)
//   CopyDepth(camera, when, id) copies the camera's depth at that point into a texture of ours and makes it the global id
// The passes run in PcUrpCameraFeature, a renderer feature of Assets/RenderPipeline/BdspUrpRenderer.asset (BdspUrp.Use adds it).
//
// Two more things the built-in pipeline did for cameras and URP does not:
//   camera messages            OnPreCull / OnPreRender to the enabled scripts on a camera before it renders, OnPostRender after
//                              (the game's PostProcessFilter updates its effects in OnPreCull, BattlePostProcessFilter runs them
//                              in OnPostRender; our own helpers use URP's begin/endCameraRendering directly)
//   AfterStack(camera, cb)     a camera command buffer at BeforeImageEffects: run when the camera's stack (it and its overlay
//                              cameras) has finished, with the camera's properties set - BuiltinRenderTextureType.CameraTarget in
//                              the buffer is then the camera's target texture (the compositor's off-screen texture)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    public static class PcUrpCameras
    {
        public static bool Active { get { return GraphicsSettings.currentRenderPipeline != null; } }

        // a depth copy several jobs write to (the last writer of a frame wins), released with its last job
        public sealed class DepthTarget
        {
            internal RTHandle handle;
            internal int users;
            internal void Release()
            {
                if (handle != null)
                    handle.Release();     // ours (transferOwnership): the RenderTexture goes with it
                handle = null;
            }
        }

        public sealed class Job
        {
            internal Camera camera;
            internal RenderPassEvent when;
            internal RenderTexture blitSource;
            internal bool toBackBuffer;             // Blit: into the back buffer after URP's final pass (full resolution)
            internal bool compositor;               // a compositor's copy: toBackBuffer / when follow the render scale (Options)
            internal RTHandle blitHandle;
            internal int globalId;
            internal DepthTarget depth;
            internal RenderTexture copyTarget;      // CopyColor: the camera's colour is copied into it
            internal RTHandle copyHandle;
            internal Material material;             // MaterialBlit: the colour run through it (OnRenderImage's Graphics.Blit)
            internal int invertCulling = -1;        // InvertCulling: 0 / 1
            internal PcUrpCameraPass pass;
        }

        internal static readonly List<Job> jobs = new List<Job>();

        // ---- command buffers run after a camera stack ----
        sealed class AfterStackEntry
        {
            public Camera camera;
            public CommandBuffer buffer;
            public System.Action<System.Action<CommandBuffer>> action;     // decides per frame which buffers to run
            public bool imageEffect;        // AfterStackImageEffect: runs after every plain entry of the stack
        }

        static readonly List<AfterStackEntry> afterStack = new List<AfterStackEntry>();
        static readonly List<AfterStackEntry> afterStackRun = new List<AfterStackEntry>();    // this frame's entries (RunAfterStack)

        public static void AfterStack(Camera camera, CommandBuffer buffer)
        {
            if (camera != null && buffer != null)
                afterStack.Add(new AfterStackEntry { camera = camera, buffer = buffer });
        }

        public static void RemoveAfterStack(CommandBuffer buffer)
        {
            if (buffer == null)
                return;                         // (null would match every action entry)
            afterStack.RemoveAll(e => e.buffer == buffer);
        }

        // ---- the camera a compositor camera post-processes ----
        // The game's compositor cameras only copy their main camera's off-screen picture to the screen; the image effects on
        // them (command buffers, OnRenderImage scripts) work on that picture, so under URP they run after the main camera's
        // stack, on its target texture.
        static readonly Dictionary<Camera, Camera> postTargets = new Dictionary<Camera, Camera>();
        // the compositor's finished picture: what the full-screen GrabPass shaders (encounter fade, UI blur) grabbed - see
        // setup/stages/shaders.py FULLSCREEN_GRAB
        static readonly int ScreenGrab = Shader.PropertyToID("_PcScreenGrab");
        static readonly int ScreenGrabTexelSize = Shader.PropertyToID("_PcScreenGrab_TexelSize");   // UI/Blur's tap spacing
        // 1 when the grab is the picture under the UI that reads it (a demo camera's, under its canvas); a compositor's picture is
        // not what lies under overlay UI (URP draws overlay canvases after every camera) - UI/Blur draws nothing then
        static readonly int ScreenGrabUnderUI = Shader.PropertyToID("_PcScreenGrabUnderUI");
        // other cameras whose target texture is the picture under such an effect: DemoSceneManager's camera (the starter
        // briefcase, ...), which its RawImage shows full screen under the demo canvas - UI/Blur there grabbed that picture
        static readonly HashSet<Camera> screenPictures = new HashSet<Camera>();

        public static void SetScreenPicture(Camera camera, bool on)
        {
            if (camera == null)
                return;
            if (on)
                screenPictures.Add(camera);
            else
                screenPictures.Remove(camera);
        }

        // overlay UI drawn into a texture for its own UI/Blur (PcUiGrab): published instead of the compositor's picture
        static RenderTexture uiGrab;

        public static void SetUiGrab(RenderTexture picture)
        {
            uiGrab = picture;
        }

        static void PublishScreenGrab(RenderTexture picture, bool underUI)
        {
            Shader.SetGlobalTexture(ScreenGrab, picture);
            Shader.SetGlobalFloat(ScreenGrabUnderUI, underUI ? 1f : 0f);
            Shader.SetGlobalVector(ScreenGrabTexelSize, new Vector4(1f / picture.width, 1f / picture.height, picture.width, picture.height));
        }

        public static void SetPostTarget(Camera owner, Camera stackBase)
        {
            if (owner == null)
                return;
            if (stackBase == null)
                postTargets.Remove(owner);
            else
                postTargets[owner] = stackBase;
        }

        // a compositor's main camera: the base of its camera stack (the 3D scene and the layers drawn over it)
        public static bool IsStackBase(Camera camera)
        {
            return camera != null && postTargets.ContainsValue(camera);
        }

        public static Camera PostTarget(Camera camera)
        {
            return camera != null && postTargets.TryGetValue(camera, out var b) && b != null ? b : camera;
        }

        // the enabled OnRenderImage(src, dest) scripts on the cameras post-processing `stackBase`, in component order, each
        // given a copy of the picture as src and the picture as dest (Graphics.Blit work, run right away)
        static readonly Dictionary<System.Type, System.Reflection.MethodInfo> renderImage = new Dictionary<System.Type, System.Reflection.MethodInfo>();
        static readonly System.Type[] RenderImageArgs = { typeof(RenderTexture), typeof(RenderTexture) };
        static readonly List<Camera> owners = new List<Camera>();

        static void RunRenderImage(Camera stackBase)
        {
            var target = stackBase.targetTexture;
            if (target == null)
                return;
            owners.Clear();
            foreach (var kv in postTargets)
                if (kv.Value == stackBase && kv.Key != null)
                    owners.Add(kv.Key);
            foreach (var owner in owners)
            {
                owner.GetComponents(behaviours);
                foreach (var b in behaviours)
                {
                    if (b == null || !b.isActiveAndEnabled)
                        continue;
                    var type = b.GetType();
                    if (!renderImage.TryGetValue(type, out var method))
                    {
                        method = null;
                        for (var t = type; t != null && t != typeof(MonoBehaviour) && method == null; t = t.BaseType)
                            method = t.GetMethod("OnRenderImage", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly, null, RenderImageArgs, null);
                        renderImage[type] = method;
                    }
                    if (method == null)
                        continue;
                    var src = RenderTexture.GetTemporary(target.width, target.height, 0, target.format);
                    Graphics.Blit(target, src);
                    try
                    {
                        method.Invoke(b, new object[] { src, target });
                    }
                    catch (System.Reflection.TargetInvocationException e)
                    {
                        UnityEngine.Debug.LogException(e.InnerException ?? e, b);
                    }
                    RenderTexture.ReleaseTemporary(src);
                }
                behaviours.Clear();
            }
        }

        // an action run after the camera's stack each frame; it hands the command buffers to run to `execute`
        public static void AfterStack(Camera camera, System.Action<System.Action<CommandBuffer>> action)
        {
            if (camera != null && action != null)
                afterStack.Add(new AfterStackEntry { camera = camera, action = action });
        }

        // an image effect on the stack's finished picture (what OnRenderImage did): run after all the stack's plain AfterStack
        // entries (the built-in pipeline ran BeforeImageEffects buffers before OnRenderImage), in registration order
        public static void AfterStackImageEffect(Camera camera, System.Action<System.Action<CommandBuffer>> action)
        {
            if (camera != null && action != null)
                afterStack.Add(new AfterStackEntry { camera = camera, action = action, imageEffect = true });
        }

        // (also from inside a running entry: the frame's other entries still run - RunAfterStack works on a copy)
        public static void RemoveAfterStack(System.Action<System.Action<CommandBuffer>> action)
        {
            if (action == null)
                return;                         // (null would match every command-buffer entry)
            afterStack.RemoveAll(e => e.action == action);
        }

        // the base camera of the stack `camera` renders in, and whether `camera` is the stack's last camera this frame
        static Camera StackBase(Camera camera, out bool last)
        {
            last = false;
            var data = camera.GetComponent<UniversalAdditionalCameraData>();
            if (data != null && data.renderType == CameraRenderType.Overlay)
            {
                // every base with after-stack work: AfterStack entries, a compositor's post target (SetPostTarget), a screen picture
                foreach (var e in afterStack)
                    if (InStack(e.camera, camera, ref last))
                        return e.camera;
                foreach (var kv in postTargets)
                    if (InStack(kv.Value, camera, ref last))
                        return kv.Value;
                foreach (var c in screenPictures)
                    if (InStack(c, camera, ref last))
                        return c;
                return null;
            }
            last = data == null || data.cameraStack == null || LastActive(data.cameraStack) == null;
            return camera;
        }

        static bool InStack(Camera stackBase, Camera overlay, ref bool last)
        {
            if (stackBase == null)
                return false;
            var bd = stackBase.GetComponent<UniversalAdditionalCameraData>();
            if (bd == null || bd.cameraStack == null || !bd.cameraStack.Contains(overlay))
                return false;
            last = LastActive(bd.cameraStack) == overlay;
            return true;
        }

        static Camera LastActive(List<Camera> stack)
        {
            for (int i = stack.Count - 1; i >= 0; i--)
                if (stack[i] != null && stack[i].isActiveAndEnabled)
                    return stack[i];
            return null;
        }

        static void RunAfterStack(ScriptableRenderContext context, Camera camera)
        {
            if (afterStack.Count == 0 && postTargets.Count == 0 && screenPictures.Count == 0)
                return;
            afterStack.RemoveAll(e => e.camera == null);          // cameras destroyed with their scene
            var stackBase = StackBase(camera, out bool last);
            if (stackBase == null || !last)
                return;
            bool any = false;
            System.Action<CommandBuffer> execute = cb =>
            {
                if (cb == null)
                    return;
                if (!any)
                    context.SetupCameraProperties(stackBase);      // CameraTarget = the base camera's target
                context.ExecuteCommandBuffer(cb);
                any = true;
            };
            // a copy: an entry may remove entries (itself included) while it runs - an entry removed before its turn does not run
            afterStackRun.Clear();
            foreach (var e in afterStack)
                if (e.camera == stackBase && !e.imageEffect)
                    afterStackRun.Add(e);
            foreach (var e in afterStack)
                if (e.camera == stackBase && e.imageEffect)
                    afterStackRun.Add(e);
            for (int i = 0; i < afterStackRun.Count; i++)
            {
                var e = afterStackRun[i];
                if (!afterStack.Contains(e))
                    continue;
                if (e.action != null)
                    e.action(execute);
                else
                    execute(e.buffer);
            }
            afterStackRun.Clear();
            // the Brightness / Reduce Flashing options on a 3D stack whose effects are the game's command buffers above (the stacks
            // with PcImageEffects chains get them there instead)
            if (afterStack.Exists(e => e.camera == stackBase) && !PcImageEffects.HasChains(stackBase))
                PcScreenAdjust.AfterStack(stackBase, execute);
            if (any)
                context.Submit();
            if (postTargets.Count > 0)
            {
                RunRenderImage(stackBase);                         // after the command buffers above: Graphics.Blit runs right away
                if (postTargets.ContainsValue(stackBase) && stackBase.targetTexture != null)
                    PublishScreenGrab(uiGrab != null ? uiGrab : stackBase.targetTexture, uiGrab != null);    // the finished picture, for the grab shaders
            }
            if (screenPictures.Contains(stackBase) && stackBase.targetTexture != null)
                PublishScreenGrab(stackBase.targetTexture, true);
        }

        // ---- the built-in pipeline's camera messages ----
        static readonly Dictionary<System.Type, System.Reflection.MethodInfo[]> messages = new Dictionary<System.Type, System.Reflection.MethodInfo[]>();
        static readonly string[] MessageNames = { "OnPreCull", "OnPreRender", "OnPostRender" };
        const int PreCull = 0, PreRender = 1, PostRender = 2;
        static readonly List<MonoBehaviour> behaviours = new List<MonoBehaviour>();

        static void Send(Camera camera, int message)
        {
            camera.GetComponents(behaviours);
            foreach (var b in behaviours)
            {
                if (b == null || !b.isActiveAndEnabled)
                    continue;
                var type = b.GetType();
                if (!messages.TryGetValue(type, out var methods))
                {
                    methods = new System.Reflection.MethodInfo[MessageNames.Length];
                    for (int i = 0; i < MessageNames.Length; i++)
                        for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
                        {
                            var m = t.GetMethod(MessageNames[i], System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly, null, System.Type.EmptyTypes, null);
                            if (m != null)
                            {
                                methods[i] = m;
                                break;
                            }
                        }
                    messages[type] = methods;
                }
                var method = methods[message];
                if (method == null)
                    continue;
                try
                {
                    method.Invoke(b, null);
                }
                catch (System.Reflection.TargetInvocationException e)
                {
                    UnityEngine.Debug.LogException(e.InnerException ?? e, b);
                }
            }
            behaviours.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
            RenderPipelineManager.beginContextRendering -= BeginFrame;
            RenderPipelineManager.beginContextRendering += BeginFrame;
            RenderPipelineManager.endContextRendering -= EndFrame;
            RenderPipelineManager.endContextRendering += EndFrame;
        }

        // A camera drawing on the screen that clears nothing (or only depth): under the built-in pipeline it drew over what the
        // cameras before it left on the screen; under URP it draws into an intermediate texture that holds whatever was last
        // rendered into it, and URP's final pass then copies that whole texture over the screen.
        //   the first such camera of a frame clears to black for the frame (the built-in screen started black) - the yellow at
        //     boot (DistortionCamera, alone until the game's Main Camera exists);
        //   a later one starts from the compositor's finished picture when a compositor camera ran before it this frame (what
        //     the screen held), else clears to black - the solid yellow at the start of wild battles was the battle's
        //     ForeFrontEffectCamera copying the grass encounter's last yellow frame over the battle.
        static readonly List<Camera> frameCleared = new List<Camera>();
        static readonly List<CameraClearFlags> frameClearedFlags = new List<CameraClearFlags>();
        static readonly List<Color> frameClearedColor = new List<Color>();
        static readonly Dictionary<Camera, Job> startJobs = new Dictionary<Camera, Job>();    // one per camera, reused
        static readonly List<Job> frameStartJobs = new List<Job>();
        static readonly List<Camera> frameOrder = new List<Camera>();
        static readonly List<Camera> deadStarts = new List<Camera>();

        static void BeginFrame(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!Active)
                return;
            bool first = true;
            RenderTexture picture = null;       // the latest compositor picture of this frame
            frameOrder.Clear();
            frameOrder.AddRange(cameras);
            for (int i = 1; i < frameOrder.Count; i++)      // by depth, stable (URP sorts them only after this callback)
            {
                var c = frameOrder[i];
                int j = i - 1;
                for (; j >= 0 && Depth(frameOrder[j]) > Depth(c); j--)
                    frameOrder[j + 1] = frameOrder[j];
                frameOrder[j + 1] = c;
            }
            foreach (var camera in frameOrder)
            {
                if (camera == null)
                    continue;
                if (postTargets.ContainsKey(camera))
                {
                    foreach (var job in jobs)
                        if (job.camera == camera && job.compositor && job.blitSource != null && job.blitSource.IsCreated())
                            picture = job.blitSource;
                    first = false;              // it covers the screen with its picture
                    continue;
                }
                if (camera.targetTexture != null || camera.cameraType != CameraType.Game)
                    continue;
                // (TryGetComponent: GetUniversalAdditionalCameraData adds the component to a camera without one)
                if (camera.TryGetComponent<UniversalAdditionalCameraData>(out var data) && data.renderType == CameraRenderType.Overlay)
                    continue;
                bool keeps = camera.clearFlags == CameraClearFlags.Nothing || camera.clearFlags == CameraClearFlags.Depth;
                if (keeps && !first && picture != null)
                {
                    if (!startJobs.TryGetValue(camera, out var start))
                    {
                        start = new Job { camera = camera, when = RenderPassEvent.BeforeRenderingOpaques };
                        start.pass = new PcUrpCameraPass(start);
                        startJobs[camera] = start;
                    }
                    start.blitSource = picture;     // (the pass re-wraps its handle when the picture changes)
                    jobs.Add(start);
                    frameStartJobs.Add(start);
                }
                else if (keeps)
                {
                    frameCleared.Add(camera);
                    frameClearedFlags.Add(camera.clearFlags);
                    frameClearedColor.Add(camera.backgroundColor);
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = Color.black;
                }
                first = false;
            }
        }

        static void EndFrame(ScriptableRenderContext context, List<Camera> cameras)
        {
            for (int i = 0; i < frameCleared.Count; i++)
                if (frameCleared[i] != null)
                {
                    frameCleared[i].clearFlags = frameClearedFlags[i];
                    frameCleared[i].backgroundColor = frameClearedColor[i];
                }
            frameCleared.Clear();
            frameClearedFlags.Clear();
            frameClearedColor.Clear();
            foreach (var job in frameStartJobs)
                jobs.Remove(job);
            frameStartJobs.Clear();
            foreach (var pair in startJobs)
                if (pair.Key == null)
                    deadStarts.Add(pair.Key);
            foreach (var camera in deadStarts)
            {
                if (startJobs[camera].blitHandle != null)
                    startJobs[camera].blitHandle.Release();     // the game's texture: only the handle goes
                startJobs.Remove(camera);
            }
            deadStarts.Clear();
        }

        static float Depth(Camera camera)
        {
            return camera != null ? camera.depth : float.MinValue;
        }

        // game cameras, and the compositor cameras (CameraType.Reflection under URP: they copy a finished picture and must not
        // be render-scaled - SetPostTarget)
        static bool GameCamera(Camera camera)
        {
            return camera.cameraType == CameraType.Game || postTargets.ContainsKey(camera);
        }

        static void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!Active || !GameCamera(camera))
                return;
            Send(camera, PreCull);
            Send(camera, PreRender);
            PcWaterGrab.Begin(camera);
        }

        static void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!Active || !GameCamera(camera))
                return;
            RunAfterStack(context, camera);
            Send(camera, PostRender);
        }
        static readonly System.Reflection.FieldInfo ClearDepth = typeof(UniversalAdditionalCameraData).GetField("m_ClearDepth",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        public static Job Blit(Camera camera, RenderTexture source, RenderPassEvent when)
        {
            return Add(new Job { camera = camera, when = when, blitSource = source });
        }

        // The compositor's copy of its finished picture. At a render scale below 1 (PcUpscaling) URP renders the compositor camera
        // scaled too: the full-resolution picture would be squeezed into its smaller buffer and upscaled a second time. Then the
        // copy goes straight into the back buffer after URP's final pass instead.
        /// <summary>The finished picture a compositor copies to the screen now, or null (the test command `upright` compares the two).</summary>
        internal static RenderTexture CompositorPicture => jobs.FindLast(j => j.compositor && j.camera != null && j.camera.isActiveAndEnabled)?.blitSource;

        public static Job CompositorBlit(Camera camera, RenderTexture source)
        {
            bool scaled = PcUpscaling.RenderScale < 0.999f;
            return Add(new Job { camera = camera, blitSource = source, toBackBuffer = scaled, compositor = true,
                when = scaled ? RenderPassEvent.AfterRendering : RenderPassEvent.BeforeRenderingOpaques });
        }

        // the camera's colour at `when` copied into `target` (a camera command buffer's Blit(CameraTarget, rt))
        public static Job CopyColor(Camera camera, RenderTexture target, RenderPassEvent when)
        {
            return Add(new Job { camera = camera, when = when, copyTarget = target });
        }

        // the camera's colour run through `material` (OnRenderImage: Graphics.Blit(src, dest, material); _MainTex = the colour)
        public static Job MaterialBlit(Camera camera, Material material, RenderPassEvent when)
        {
            return Add(new Job { camera = camera, when = when, material = material });
        }

        // GL.invertCulling for the draws that follow (a mirrored camera's OnPreRender / OnPostRender)
        public static Job InvertCulling(Camera camera, bool invert, RenderPassEvent when)
        {
            return Add(new Job { camera = camera, when = when, invertCulling = invert ? 1 : 0 });
        }

        // debugging: LUSTRE_URP_TRACE_DEPTHCOPY=1 logs each depth copy's camera and size (or why it was skipped) once
        static readonly bool TraceDepthCopy = PcEnvironment.Get("URP_TRACE_DEPTHCOPY") == "1";
        static readonly HashSet<string> depthCopyLogged = new HashSet<string>();
        internal static void LogDepthCopy(Camera camera, Job job, string what)
        {
            if (!TraceDepthCopy)
                return;
            string key = (camera != null ? camera.name : "?") + "/" + job.globalId + "/" + what;
            if (depthCopyLogged.Add(key))
                UnityEngine.Debug.Log("[PcPlatform] depth copy on '" + (camera != null ? camera.name : "?") + "' (global " + job.globalId
                    + ", " + job.when + "): " + what);
        }

        public static Job CopyDepth(Camera camera, RenderPassEvent when, int globalId, DepthTarget target = null)
        {
            var job = Add(new Job { camera = camera, when = when, globalId = globalId, depth = target ?? new DepthTarget() });
            if (job != null)
                job.depth.users++;              // (a rejected job has no one to remove it: not counted)
            return job;
        }

        static Job Add(Job job)
        {
            if (job.camera == null)
                return null;
            job.pass = new PcUrpCameraPass(job);
            jobs.Add(job);
            return job;
        }

        public static void Remove(List<Job> list)
        {
            if (list == null)
                return;
            foreach (var job in list)
            {
                if (job == null)
                    continue;
                jobs.Remove(job);
                if (job.blitHandle != null)
                    job.blitHandle.Release();       // the game's texture: not ours, only the handle goes
                job.blitHandle = null;
                if (job.copyHandle != null)
                    job.copyHandle.Release();
                job.copyHandle = null;
                if (job.depth != null && --job.depth.users == 0)
                    job.depth.Release();
            }
            list.Clear();
        }

        // a camera rendered on its own into `target`, outside the frame's render loop (Camera.Render() is the built-in pipeline's;
        // under URP a render request). Call it before rendering starts (Application.onBeforeRender), not from a camera callback.
        public static bool RenderInto(Camera camera, RenderTexture target)
        {
            PcQualityOptions.FitMirror(camera, target);         // (a MirrorPlane's texture: the Mirror Reflections option's size)
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            if (!RenderPipeline.SupportsRenderRequest(camera, request))
                return false;
            RenderPipeline.SubmitRenderRequest(camera, request);
            return true;
        }

        public static void Stack(Camera baseCamera, Camera layer)
        {
            if (baseCamera == null || layer == null || layer == baseCamera)
                return;
            var ld = layer.GetUniversalAdditionalCameraData();
            ld.renderType = CameraRenderType.Overlay;
            ClearDepth.SetValue(ld, false);       // URP has no setter: the inspector's "Clear Depth" field
            var bd = baseCamera.GetUniversalAdditionalCameraData();
            bd.renderType = CameraRenderType.Base;
            var stack = bd.cameraStack;
            stack.RemoveAll(c => c == null);
            if (!stack.Contains(layer))
                stack.Add(layer);
            stack.Sort((a, b) => a.depth.CompareTo(b.depth));        // the order the built-in pipeline drew them in
        }

        public static void Unstack(Camera baseCamera, Camera layer)
        {
            if (layer == null)
                return;
            if (baseCamera != null)
                baseCamera.GetUniversalAdditionalCameraData().cameraStack.Remove(layer);
            layer.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Base;
        }
    }

    public sealed class PcUrpCameraPass : ScriptableRenderPass
    {
        readonly PcUrpCameras.Job job;
        static bool warned;

        sealed class CopyData
        {
            public TextureHandle src, dst;
            public int id;
        }

        sealed class BlitData
        {
            public TextureHandle colour, temp;
            public Material material;
        }

        sealed class CullData
        {
            public bool invert;
        }

        public PcUrpCameraPass(PcUrpCameras.Job job)
        {
            this.job = job;
            renderPassEvent = job.when;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var res = frameData.Get<UniversalResourceData>();
            if (job.invertCulling >= 0)
            {
                using (var builder = renderGraph.AddUnsafePass<CullData>("Lustre invert culling", out var data))
                {
                    data.invert = job.invertCulling == 1;
                    builder.AllowPassCulling(false);
                    builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc((CullData d, UnsafeGraphContext ctx) =>
                        CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd).SetInvertCulling(d.invert));
                }
                return;
            }
            if (job.copyTarget != null)
            {
                if (!job.copyTarget.IsCreated())
                    job.copyTarget.Create();
                if (job.copyHandle == null || job.copyHandle.rt != job.copyTarget)
                {
                    if (job.copyHandle != null)
                        job.copyHandle.Release();
                    job.copyHandle = RTHandles.Alloc(job.copyTarget);
                }
                renderGraph.AddBlitPass(res.activeColorTexture, renderGraph.ImportTexture(job.copyHandle), Vector2.one, Vector2.zero,
                    passName: "Lustre camera colour copy");
                return;
            }
            if (job.material != null)
            {
                var colourDesc = renderGraph.GetTextureDesc(res.activeColorTexture);
                colourDesc.name = "Lustre OnRenderImage source";
                colourDesc.clearBuffer = false;
                using (var builder = renderGraph.AddUnsafePass<BlitData>("Lustre OnRenderImage", out var data))
                {
                    data.colour = res.activeColorTexture;
                    data.temp = renderGraph.CreateTexture(colourDesc);
                    data.material = job.material;
                    builder.UseTexture(data.colour, AccessFlags.ReadWrite);
                    builder.UseTexture(data.temp, AccessFlags.ReadWrite);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc((BlitData d, UnsafeGraphContext ctx) =>
                    {
                        var cmd = CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                        cmd.Blit(d.colour, d.temp);
                        cmd.Blit(d.temp, d.colour, d.material);           // _MainTex = the camera's picture, as Graphics.Blit
                    });
                }
                return;
            }
            if (job.blitSource != null)
            {
                if (!job.blitSource.IsCreated())
                    return;
                if (job.blitHandle == null || job.blitHandle.rt != job.blitSource)
                {
                    if (job.blitHandle != null)
                        job.blitHandle.Release();
                    job.blitHandle = RTHandles.Alloc(job.blitSource);
                }
                if (job.toBackBuffer)
                {
                    // (the back buffer is the other way up from a render texture here, Vulkan / D3D style: AddBlitPass knows and turns it)
                    renderGraph.AddBlitPass(renderGraph.ImportTexture(job.blitHandle), res.backBufferColor, Vector2.one, Vector2.zero,
                        passName: "Lustre compositor colour (full resolution)");
                    return;
                }
                renderGraph.AddBlitPass(renderGraph.ImportTexture(job.blitHandle), res.activeColorTexture, Vector2.one, Vector2.zero,
                    passName: "Lustre compositor colour");
                return;
            }
            if (job.depth == null)
                return;                                   // a colour job whose texture is gone (or was never given): not a depth copy
            var camForLog = frameData.Get<UniversalCameraData>().camera;
            if (res.isActiveTargetBackBuffer)
            {
                PcUrpCameras.LogDepthCopy(camForLog, job, "skipped: the camera draws to the back buffer");
                return;                                   // the back buffer's depth cannot be copied from
            }
            TextureHandle depth = res.activeDepthTexture;
            TextureDesc desc = renderGraph.GetTextureDesc(depth);
            PcUrpCameras.LogDepthCopy(camForLog, job, desc.width + "x" + desc.height + " " + desc.format);
            if (!GraphicsFormatUtility.IsDepthFormat(desc.format) || desc.msaaSamples != MSAASamples.None)
            {
                if (!warned)
                    UnityEngine.Debug.LogWarning("[PcPlatform] URP cameras: the camera depth is " + desc.format + " x" + desc.msaaSamples
                        + " - no depth copy");
                warned = true;
                return;
            }
            var t = job.depth;
            RenderTexture rt = t.handle != null ? t.handle.rt : null;
            if (rt == null || rt.width != desc.width || rt.height != desc.height || rt.depthStencilFormat != desc.format)
            {
                t.Release();
                rt = new RenderTexture(new RenderTextureDescriptor(desc.width, desc.height, GraphicsFormat.None, desc.format))
                {
                    name = "Lustre depth copy",
                };
                rt.Create();
                t.handle = RTHandles.Alloc(rt, true);
            }
            using (var builder = renderGraph.AddUnsafePass<CopyData>("Lustre depth copy", out var data))
            {
                data.src = depth;
                data.dst = renderGraph.ImportTexture(t.handle);
                data.id = job.globalId;
                builder.UseTexture(data.src, AccessFlags.Read);
                builder.UseTexture(data.dst, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((CopyData d, UnsafeGraphContext ctx) =>
                {
                    ctx.cmd.CopyTexture(d.src, d.dst);
                    ctx.cmd.SetGlobalTexture(d.id, d.dst);
                });
            }
        }
    }
}
#endif
