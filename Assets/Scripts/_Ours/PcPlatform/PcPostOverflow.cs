#if !SWITCH
// PC platform layer, URP: keeps the picture's values above 1 through URP's post-processing.
//
// Below render scale 1 PcUpscaling turns post-processing on for the camera that upscales (URP runs its upscalers inside it). URP's
// post-processing (UberPost, LDR colour grading) clamps the picture to 1. The game renders in gamma colour space into a float
// buffer, and its additive effects go above 1 there - a hit's glow and the sparks' cores; the game's own bloom, after the camera
// stack, turns those values into their halo. When post-processing runs after the effects - the battle's stack is upscaled after
// its last overlay - the clamp removed them and the hit's glow was gone (also with a plain bilinear stretch: not the upscaler).
// The game has no colour grading of its own (URP's is neutral), so post-processing is otherwise a copy: the part above 1 is taken
// just before it and added back onto the camera's finished target at AfterRendering (Resources/PcPostOverflow.shader, sampled
// bilinear up to the output size) - before the game's own bloom, which runs after the camera stack. Not at
// AfterRenderingPostProcessing: any pass there makes URP write the upscale's full-size output into its render-scale intermediate
// and stretch it again (the battle went soft). It is added after the upscale, so these flashes also skip the temporal history.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    public static class PcPostOverflow
    {
        static Material material;
        static bool materialFailed;
        static RTHandle pre;
        static int preFrame = -1;
        static Camera preCamera;

        // the cameras whose post-processing PcUpscaling turned on (scaled; not the 3D model views etc., which have none)
        static bool Wants(UniversalCameraData cameraData)
        {
            return cameraData.postProcessEnabled && PcUpscaling.Upscaling && cameraData.camera != null
                && cameraData.camera.cameraType == CameraType.Game && !Disabled;
        }

        // debugging: LUSTRE_POST_OVERFLOW=0 turns it off (the clamp as before)
        static readonly bool Disabled = PcEnvironment.Get("POST_OVERFLOW") == "0";

        static Material Material
        {
            get
            {
                if (material == null && !materialFailed)
                {
                    var shader = Resources.Load<Shader>("PcPostOverflow");
                    if (shader == null || !shader.isSupported)
                    {
                        materialFailed = true;
                        UnityEngine.Debug.LogWarning("[PcPlatform] post overflow: shader Hidden/uDPR/PostOverflow missing or unsupported");
                    }
                    else
                        material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                }
                return material;
            }
        }

        public sealed class BeforePass : ScriptableRenderPass
        {
            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var cameraData = frameData.Get<UniversalCameraData>();
                var resources = frameData.Get<UniversalResourceData>();
                if (!Wants(cameraData) || Material == null || !resources.activeColorTexture.IsValid())
                    return;
                var desc = renderGraph.GetTextureDesc(resources.activeColorTexture);
                if (pre == null || pre.rt == null || pre.rt.width != desc.width || pre.rt.height != desc.height || pre.rt.graphicsFormat != desc.format)
                {
                    pre?.Release();
                    pre = RTHandles.Alloc(desc.width, desc.height, desc.format, filterMode: FilterMode.Bilinear, name: "_PcPostOverflowPre");
                }
                renderGraph.AddCopyPass(resources.activeColorTexture, renderGraph.ImportTexture(pre), "Lustre colour before post-processing");
                preFrame = Time.frameCount;
                preCamera = cameraData.camera;
            }
        }

        public sealed class AfterPass : ScriptableRenderPass
        {
            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var cameraData = frameData.Get<UniversalCameraData>();
                var resources = frameData.Get<UniversalResourceData>();
                if (!Wants(cameraData) || Material == null || pre == null || preFrame != Time.frameCount || preCamera != cameraData.camera
                    || !resources.activeColorTexture.IsValid())
                    return;
                renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(renderGraph.ImportTexture(pre), resources.activeColorTexture,
                    Material, 0), "Lustre colour above 1, back after post-processing");
            }
        }
    }
}
#endif
