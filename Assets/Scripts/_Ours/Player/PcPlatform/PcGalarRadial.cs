// PC platform layer: Shield battle camera zoom passes.
#if !SWITCH
using System;
using PcConvert;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        internal Func<bool> GalarRadialEnabled;
        GalarRadialPass radialPass;

        void DrawGalarRadial(Camera camera)
        {
            if (!shieldRadial.Enabled || shieldRadial.Shutter<=0 || camera.name!="CharaEffectCam" ||
                GalarRadialEnabled?.Invoke()!=true) return;
            var renderer=camera.TryGetComponent<UniversalAdditionalCameraData>(out var data)
                ? data.scriptableRenderer : UniversalRenderPipeline.asset?.scriptableRenderer;
            if (renderer==null) return;
            if (radialPass==null)
            {
                radialPass=new GalarRadialPass { renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing };
                var shader=Resources.Load<Shader>("PcGalarRadial");
                if (shader && shader.isSupported) radialPass.Paint=Own(new Material(shader));
                else Debug.LogWarning("[Galar] Missing camera zoom shader");
            }
            if (!radialPass.Paint) return;
            radialPass.Settings=shieldRadial;
            radialPass.Fov=camera.fieldOfView;
            renderer.EnqueuePass(radialPass);
        }

        sealed class GalarRadialPass : ScriptableRenderPass
        {
            internal Material Paint;
            internal GalarRadial Settings;
            internal float Fov;
            static readonly int Scratch=Shader.PropertyToID("_LustreGalarZoomCopy");
            static readonly int Zoom=Shader.PropertyToID("_LustreGalarZoom");
            sealed class DrawData
            {
                internal Material Paint;
                internal GalarRadial Settings;
                internal TextureHandle Colour;
                internal float Fov;
            }

            // Keep temporary texture allocation inside the pass, for the same
            // URP Core player/editor signature difference as MoveBackdrop.
            public override void RecordRenderGraph(RenderGraph graph,ContextContainer context)
            {
                var scene=context.Get<UniversalResourceData>();
                if (!scene.activeColorTexture.IsValid()) return;
                using var builder=graph.AddUnsafePass<DrawData>("Galar camera zoom",out var data);
                data.Colour=scene.activeColorTexture;
                data.Settings=Settings;
                data.Paint=Paint;
                data.Fov=Fov;
                builder.UseTexture(data.Colour,AccessFlags.ReadWrite);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (DrawData draw,UnsafeGraphContext ctx)=>{
                    RTHandle target=(RTHandle)draw.Colour;
                    if (!draw.Paint || !target.rt) return;
                    var desc=target.rt.descriptor;
                    var state=draw.Settings;
                    var p=state.Plan(draw.Fov,desc.width,desc.height);
                    if (p.passes==0) return;
                    desc.msaaSamples=1;
                    desc.bindMS=false;
                    desc.depthBufferBits=0;
                    desc.useMipMap=desc.autoGenerateMips=false;
                    var cmd=CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                    cmd.GetTemporaryRT(Scratch,desc,FilterMode.Bilinear);
                    var colour=(RenderTargetIdentifier)target;
                    var copy=new RenderTargetIdentifier(Scratch);
                    var source=colour;
                    var destination=copy;
                    float step=p.step;
                    for (int i=0;i<p.passes;i++)
                    {
                        int count=i==p.passes-1 ? p.last : p.taps;
                        cmd.SetGlobalVector(Zoom,new Vector4(-state.X,-state.Y,step,count));
                        cmd.Blit(source,destination,draw.Paint,0);
                        (source,destination)=(destination,source);
                        step*=p.taps;
                    }
                    if ((p.passes&1)!=0) cmd.Blit(copy,colour);
                    cmd.SetGlobalVector(Zoom,Vector4.zero);
                    cmd.ReleaseTemporaryRT(Scratch);
                });
            }
        }
    }
}
#endif
