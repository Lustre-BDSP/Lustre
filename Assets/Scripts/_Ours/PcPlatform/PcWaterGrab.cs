#if !SWITCH
// PC platform layer: what lies behind the ripple plane (WaterInteraction: the 35 x 35 cells of moving water around the player).
//
// The plane is opaque: it shows a refracted copy of the picture and lays its own water colour over it. In the built-in pipeline
// its GrabPass took that copy just before the plane was drawn (queue 3001), so the sea and the canals (queue 3000) were in it.
// URP's opaque texture is taken before every transparent object: the plane then painted the bare sea bed over the sea, and the
// water of Route 218, Canalave, Route 213, Route 226 ... was mauve-grey instead of blue. Here the plane gets a copy of its own:
// the picture so far with the transparent queues below the plane's drawn on it. The plane alone reads it (its property block);
// every other shader keeps URP's opaque texture, and the frame's own drawing and order stay as they are.
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    public sealed class PcWaterGrab : ScriptableRenderPass
    {
        static readonly int Grab = Shader.PropertyToID("_CameraOpaqueTexture");     // (the converter's name for the plane's _BackgroundTexture)
        static readonly ShaderTagId[] Passes = { new ShaderTagId("UniversalForward"), new ShaderTagId("UniversalForwardOnly"), new ShaderTagId("SRPDefaultUnlit") };
        const int FirstTransparent = 2501;

        // one copy per camera that sees the plane (their sizes differ); a replaced one lives until the camera's next frame, the
        // plane's property block still names it
        sealed class Copy
        {
            public RTHandle now, old;
            public int used;
        }

        static readonly Dictionary<Camera, Copy> copies = new Dictionary<Camera, Copy>();
        static readonly List<Camera> unused = new List<Camera>();
        static MaterialPropertyBlock block;
        static WaterInteraction planeOf;
        static MeshRenderer plane;

        public PcWaterGrab()
        {
            // after the camera's depth copy (_OpaqueDepthTexture: the sea's depth fade), which runs at BeforeRenderingTransparents
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents + 5;
        }

        static MeshRenderer Plane()
        {
            var w = WaterInteraction.global;
            if (w == null)
                return null;
            if (w != planeOf || plane == null)
            {
                planeOf = w;
                w.TryGetComponent(out plane);
            }
            return plane;
        }

        /// <summary>Does this camera draw the ripple plane?</summary>
        public static bool Wanted(Camera camera)
        {
            var r = Plane();
            return r != null && r.enabled && r.gameObject.activeInHierarchy && r.sharedMaterial != null
                && r.sharedMaterial.renderQueue > FirstTransparent && (camera.cullingMask & (1 << r.gameObject.layer)) != 0;
        }

        /// <summary>Before a camera is culled: the plane's property block (the game fills it anew every frame) names the camera's copy.</summary>
        public static void Begin(Camera camera)
        {
            if (copies.Count > 0)
                Forget();
            if (!Wanted(camera) || !copies.TryGetValue(camera, out var copy) || copy.now == null)
                return;                              // (a camera's first frame: URP's opaque texture)
            copy.old?.Release();
            copy.old = null;
            block ??= new MaterialPropertyBlock();
            plane.GetPropertyBlock(block);
            block.SetTexture(Grab, copy.now.rt);
            plane.SetPropertyBlock(block);
        }

        // the copies of cameras that are gone or have not seen the plane for two seconds or so
        static void Forget()
        {
            unused.Clear();
            foreach (var kv in copies)
                if (kv.Key == null || Time.frameCount - kv.Value.used > 120)
                    unused.Add(kv.Key);
            foreach (var camera in unused)
            {
                copies[camera].now?.Release();
                copies[camera].old?.Release();
                copies.Remove(camera);
            }
        }

        static RTHandle Target(Camera camera, int width, int height, GraphicsFormat format)
        {
            if (!copies.TryGetValue(camera, out var copy))
                copies[camera] = copy = new Copy();
            copy.used = Time.frameCount;
            var rt = copy.now != null ? copy.now.rt : null;
            if (rt != null && rt.width == width && rt.height == height && rt.graphicsFormat == format)
                return copy.now;
            copy.old?.Release();
            copy.old = copy.now;
            rt = new RenderTexture(new RenderTextureDescriptor(width, height, format, GraphicsFormat.None))
            {
                name = "Lustre water grab", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
            };
            rt.Create();
            return copy.now = RTHandles.Alloc(rt, true);
        }

        sealed class Data
        {
            public RendererListHandle list;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var res = frameData.Get<UniversalResourceData>();
            var cameraData = frameData.Get<UniversalCameraData>();
            if (res.isActiveTargetBackBuffer || !Wanted(cameraData.camera))
                return;
            var desc = renderGraph.GetTextureDesc(res.activeColorTexture);
            if (desc.msaaSamples != MSAASamples.None)
                return;                              // (the game's asset has none)
            var target = renderGraph.ImportTexture(Target(cameraData.camera, desc.width, desc.height, desc.format));
            renderGraph.AddBlitPass(res.activeColorTexture, target, Vector2.one, Vector2.zero, passName: "Lustre water grab");

            var rendering = frameData.Get<UniversalRenderingData>();
            var drawing = new DrawingSettings(Passes[0], new SortingSettings(cameraData.camera) { criteria = SortingCriteria.CommonTransparent })
            {
                perObjectData = rendering.perObjectData,
            };
            for (int i = 1; i < Passes.Length; i++)
                drawing.SetShaderPassName(i, Passes[i]);
            var filter = new FilteringSettings(new RenderQueueRange(FirstTransparent, Plane().sharedMaterial.renderQueue - 1), cameraData.camera.cullingMask);
            // the frame draws the same objects again right after: nothing here may change its depth or stencil
            var state = new RenderStateBlock(RenderStateMask.Depth | RenderStateMask.Stencil)
            {
                depthState = new DepthState(false, CompareFunction.LessEqual), stencilState = new StencilState(false),
            };
            var tags = new NativeArray<ShaderTagId>(1, Allocator.Temp);
            var states = new NativeArray<RenderStateBlock>(1, Allocator.Temp);
            tags[0] = ShaderTagId.none;
            states[0] = state;
            var list = new RendererListParams(rendering.cullResults, drawing, filter) { tagValues = tags, stateBlocks = states, isPassTagName = false };
            using (var builder = renderGraph.AddRasterRenderPass<Data>("Lustre water behind the ripples", out var data))
            {
                data.list = renderGraph.CreateRendererList(list);
                builder.UseRendererList(data.list);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(target, 0, AccessFlags.ReadWrite);
                builder.SetRenderAttachmentDepth(res.activeDepthTexture, AccessFlags.Read);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc((Data d, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(d.list));
            }
            tags.Dispose();
            states.Dispose();
        }
    }
}
#endif
