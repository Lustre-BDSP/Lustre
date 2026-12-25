#if !SWITCH
// PC platform layer: the renderer feature that runs PcUrpCameras' jobs (the game's camera command buffers under URP) and sets
// the built-in pipeline's shadow-caster bias. BdspUrp.Use adds it to Assets/RenderPipeline/BdspUrpRenderer.asset.
//
// Shadow bias: the recovered ShadowCaster code offsets each vertex by unity_LightShadowBias (x: depth bias in clip space,
// y: 1 = clamp casters onto the shadow near plane, z: normal bias), which the built-in pipeline set per light for the
// shadow map and to 0 for the camera depth texture. URP never sets it - zero bias: shadow acne (streaked self-shadowing on
// characters, the fridge...) and casters in front of the near plane clipped. This sets it before URP renders the main
// light's shadow map and puts it back to 0 after (the DepthOnly copies of the same code must stay unbiased). The built-in
// value, read from captures: x = -light.shadowBias x the shadow projection's depth per world unit (the bias is shadowBias world
// units: interior 0.00024827 = 0.05 x 0.004965), y = 1, z = 0 (the game's lights have normal bias 0). Under URP x is worked
// out the same way from URP's own shadow projection for the frame, whose depth range is not the built-in one (indoors 3.3x
// tighter: the built-in number copied as is gave a third of the bias, and acne).
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    public sealed class PcUrpCameraFeature : ScriptableRendererFeature
    {
        PcShadowBiasPass biasOn, biasOff;
        PcMotionRequestPass motion;
        PcFsr4.PreEffectsPass preEffects;
        PcFsr4.StackMotionPass stackMotion;
        PcPostOverflow.BeforePass overflowBefore;
        PcPostOverflow.AfterPass overflowAfter;
        PcTestTimePass testTime, testTimeAfterPrepass;
        PcWaterGrab waterGrab;

        public override void Create()
        {
            // URP's camera setup (after BeforeRendering, again inside a depth-normal prepass) writes the engine's time: set ours after it
            testTime = new PcTestTimePass { renderPassEvent = RenderPassEvent.BeforeRenderingPrePasses };
            testTimeAfterPrepass = new PcTestTimePass { renderPassEvent = RenderPassEvent.AfterRenderingPrePasses };
            biasOn = new PcShadowBiasPass { renderPassEvent = RenderPassEvent.BeforeRenderingShadows, on = true };
            biasOff = new PcShadowBiasPass { renderPassEvent = RenderPassEvent.AfterRenderingShadows, on = false };
            motion = new PcMotionRequestPass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
            preEffects = new PcFsr4.PreEffectsPass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
            stackMotion = new PcFsr4.StackMotionPass { renderPassEvent = RenderPassEvent.AfterRenderingTransparents };
            overflowBefore = new PcPostOverflow.BeforePass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
            // AfterRendering, not AfterRenderingPostProcessing: a pass in that range makes URP write the post-processing (the
            // upscale's full-size output) into its render-scale intermediate and stretch it again - the double resample
            overflowAfter = new PcPostOverflow.AfterPass { renderPassEvent = RenderPassEvent.AfterRendering };
            motion.ConfigureInput(ScriptableRenderPassInput.Motion);
            waterGrab = new PcWaterGrab();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData.camera;
            if (testTime != null && PcTest.TestShaderTime != null)      // (test runs only: seqshots, Mega/PcTestMega.cs)
                PcTestTimePass.Enqueue(renderer, testTime, testTimeAfterPrepass);
            var jobs = PcUrpCameras.jobs;
            for (int i = 0; i < jobs.Count; i++)
                if (jobs[i].camera == camera)
                {
                    var job = jobs[i];
                    if (job.compositor)     // (the render scale can change while the game runs: Options)
                    {
                        bool scaled = PcUpscaling.RenderScale < 0.999f;
                        job.toBackBuffer = scaled;
                        job.when = scaled ? RenderPassEvent.AfterRendering : RenderPassEvent.BeforeRenderingOpaques;
                        job.pass.renderPassEvent = job.when;
                    }
                    renderer.EnqueuePass(job.pass);
                }
            // the sea behind the ripples around the player
            if (waterGrab != null && PcWaterGrab.Wanted(camera))
                renderer.EnqueuePass(waterGrab);

            // the camera whose post-processing upscales a stack PcFsr4 jitters (URP renders no motion vectors for a camera stack)
            var stackBase = renderingData.cameraData.renderType == CameraRenderType.Overlay ? renderingData.cameraData.baseCamera : camera;
            bool overlay = renderingData.cameraData.renderType == CameraRenderType.Overlay;
            bool stackMotionCamera = stackMotion != null && PcFsr4.WantsStackMotion(camera, stackBase, overlay);
            if (motion != null && PcFsr4.StackJitter(stackBase, out _) && (PcUpscaling.IsUpscalingCamera(camera, stackBase) || stackMotionCamera))
                renderer.EnqueuePass(motion);
            if (stackMotionCamera)
                renderer.EnqueuePass(stackMotion);
            // the picture's values above 1 kept through URP's post-processing (each pass checks whether it applies)
            if (overflowBefore != null && renderingData.cameraData.postProcessEnabled && PcUpscaling.Upscaling)
            {
                renderer.EnqueuePass(overflowBefore);
                renderer.EnqueuePass(overflowAfter);
            }     // (its motion vectors, objects included, for the upscale - PcFsr4)
            // the colour before the battle's effects, for FSR 4's reactive mask (the pass checks the rest)
            if (preEffects != null && renderingData.cameraData.renderType == CameraRenderType.Overlay && camera != null
                && (camera.cullingMask & (1 << 22)) != 0 && PcFsr4.StackJitter(stackBase, out _))
                renderer.EnqueuePass(preEffects);
            // the game's image effects (PcImageEffects: on the last camera of a stack that has effect chains)
            PcImageEffects.Enqueue(renderer, ref renderingData);
            if (biasOn != null && renderingData.cameraData.renderType == CameraRenderType.Base)
            {
                renderer.EnqueuePass(biasOn);
                renderer.EnqueuePass(biasOff);
            }
        }
    }

    // records nothing: its input asks URP for motion vectors (camera motion) on a camera URP would render none for
    public sealed class PcMotionRequestPass : ScriptableRenderPass
    {
        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData) { }
    }

    public sealed class PcShadowBiasPass : ScriptableRenderPass
    {
        static readonly int LightShadowBias = Shader.PropertyToID("unity_LightShadowBias");
        static readonly int MipBias = Shader.PropertyToID("_PcMipBias");
        public bool on;

        sealed class Data
        {
            public Vector4 bias;
            public float mipBias;
        }

        // the recovered shaders' texture LOD bias (setup/stages/shaders.py MIP_BIAS) for this camera, as URP works out its own
        // _GlobalMipBias: 0 at full size, log2(scale) when the picture is stretched, one level lower again when a temporal upscaler
        // runs on this camera (it gathers the finer detail over frames). Set after the shadow map (casters keep the full mips).
        static float CameraMipBias(UniversalCameraData cameraData)
        {
            var camera = cameraData.camera;
            if (camera == null || camera.pixelWidth <= 0 || cameraData.scaledWidth >= camera.pixelWidth)
                return 0f;
            float bias = Mathf.Log((float)cameraData.scaledWidth / camera.pixelWidth, 2f);
            if (TemporalUpscaled(cameraData))
                bias -= 1f;
            return Mathf.Min(bias, 0f);
        }

        // does a temporal upscaler gather this camera's picture over frames? Decided by the stack's base camera: an overlay draws
        // into the stack's picture, which is what gets upscaled, whichever camera's post-processing runs the upscale (the battle's
        // Pokemon are drawn by its overlays). URP runs its temporal upscalers only on a camera without a stack; a stack is
        // jittered by PcFsr4 alone.
        static bool TemporalUpscaled(UniversalCameraData cameraData)
        {
            if (!PcUpscaling.TemporalActive)
                return false;
            Camera b = cameraData.renderType == CameraRenderType.Overlay && cameraData.baseCamera != null ? cameraData.baseCamera
                : cameraData.camera;
            if (b == null)
                return false;
            b.TryGetComponent(out UniversalAdditionalCameraData data);     // (GetUniversalAdditionalCameraData would ADD one: URP's
                                                                            // teardown then threw at quit)
            if (PcFsr4.StackJitter(b, out _))
                return true;                         // FSR 4 on the stack (post-processing on its last overlay, PcUpscaling)
            if (data == null || !data.renderPostProcessing)
                return false;
            bool stacked = false;
            if (data.cameraStack != null)
                foreach (var layer in data.cameraStack)
                    stacked |= layer != null && layer.isActiveAndEnabled;
            return !stacked;
        }

        // the built-in pipeline's unity_LightShadowBias for the main light's shadow map, from URP's projection of this frame
        static Vector4 Bias(ContextContainer frameData)
        {
            var lightData = frameData.Get<UniversalLightData>();
            var shadowData = frameData.Get<UniversalShadowData>();
            var renderingData = frameData.Get<UniversalRenderingData>();
            int index = lightData.mainLightIndex;
            if (index < 0 || !shadowData.supportsMainLightShadows)
                return Vector4.zero;
            var light = lightData.visibleLights[index].light;
            if (light == null)
                return Vector4.zero;
            int cascades = shadowData.mainLightShadowCascadesCount;
            int resolution = cascades == 1 ? shadowData.mainLightShadowmapWidth : shadowData.mainLightShadowmapWidth / 2;
            if (!renderingData.cullResults.ComputeDirectionalShadowMatricesAndCullingPrimitives(index, 0, cascades,
                    shadowData.mainLightShadowCascadesSplit, resolution, light.shadowNearPlane, out _, out Matrix4x4 proj, out _))
                return Vector4.zero;
            float depthPerUnit = Mathf.Abs(GL.GetGPUProjectionMatrix(proj, true).m22);
            return new Vector4(-light.shadowBias * depthPerUnit, 1f, 0f, 0f);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            using (var builder = renderGraph.AddUnsafePass<Data>("Lustre shadow caster bias", out var data))
            {
                data.bias = on ? Bias(frameData) : Vector4.zero;
                data.mipBias = on ? 0f : CameraMipBias(frameData.Get<UniversalCameraData>());
                if (on)
                    PcUpscaling.Report(frameData.Get<UniversalCameraData>());
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((Data d, UnsafeGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalVector(LightShadowBias, d.bias);
                    ctx.cmd.SetGlobalFloat(MipBias, d.mipBias);
                });
            }
        }
    }
}
#endif
