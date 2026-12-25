// PC platform layer: Legends Arceus battle radial and frame history.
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
        HisuiPost hisuiPost;
        HisuiPass hisuiPass;
        internal Func<bool> HisuiFeedbackEnabled=null;

        readonly Material[] hisuiRims=new Material[2];

        void HisuiRim(int side,int start,int end,TrinityTable body,bool tint=false)
        {
            var actor=side==0 ? attacker : defender;
            if (!actor) return;
            if (!hisuiRims[side])
            {
                var shader=Resources.Load<Shader>("PcHisuiRim");
                if (!shader || !shader.isSupported) return;
                hisuiRims[side]=Own(new Material(shader) { renderQueue=3001 });
                var model=actor.GetComponent<PcBattleModel>();
                AttachRim(actor,hisuiRims[side],model && model.enabled && model.ActiveSkin ? model : null);
            }
            // Legends Arceus interpolates the two authored RGBA and power
            // keys before the light is packed. Both field light records in
            // the supplied archive have zero underside decay on all slots.
            var material=hisuiRims[side];
            var from=body.Floats(4,3);
            // Kind 132 addresses ObjectBlendColor
            // on the same actor, without either power key.
            if (tint)
            {
                var rgb=body.Floats(6,3);
                float begin=BitConverter.Int32BitsToSingle(body.Int(5)),finish=BitConverter.Int32BitsToSingle(body.Int(7));
                Curve(start,end,t=>{
                    float f=NatDexMoveMedia.HisuiParticleEase(body.U8(8),t);
                    float Mix(int i)=>Mathf.LerpUnclamped((float)from[i],(float)rgb[i],f);
                    var value=HisuiPost.Tint(Mix(0),Mix(1),Mix(2),Mathf.LerpUnclamped(begin,finish,f));
                    material.SetVector("_HisuiTint",new Vector4(value.r,value.g,value.b,value.alpha));
                });
                return;
            }
            var to=body.Floats(7,3);
            float a=BitConverter.Int32BitsToSingle(body.Int(5)),b=BitConverter.Int32BitsToSingle(body.Int(8));
            float p=BitConverter.Int32BitsToSingle(body.Int(6)),q=BitConverter.Int32BitsToSingle(body.Int(9));
            Curve(start,end,t=>{
                float weight=NatDexMoveMedia.HisuiParticleEase(body.U8(10),t);
                float Component(int i)=>Mathf.LerpUnclamped((float)from[i],(float)to[i],weight);
                var rim=HisuiPost.Rim(Component(0),Component(1),Component(2),
                    Mathf.LerpUnclamped(a,b,weight),Mathf.LerpUnclamped(p,q,weight));
                material.SetVector("_EdgeColor",new Vector4(rim.r,rim.g,rim.b,rim.alpha));
                material.SetFloat("_EdgePower",rim.power);
            });
        }

        void DrawHisuiPost(Camera camera)
        {
            if (hisuiPost==null || camera.name!="CharaEffectCam") return;
            bool blur=hisuiPost.Radial && hisuiPost.Blur[2]>0 && GalarRadialEnabled?.Invoke()==true;
            bool history=hisuiPost.HasFeedback && HisuiFeedbackEnabled?.Invoke()==true;
            if (!blur && !history) return;
            var renderer=camera.TryGetComponent<UniversalAdditionalCameraData>(out var data)
                ? data.scriptableRenderer : UniversalRenderPipeline.asset?.scriptableRenderer;
            if (renderer==null) return;
            if (hisuiPass==null)
            {
                hisuiPass=new HisuiPass { renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing };
                var shader=Resources.Load<Shader>("PcHisuiPost");
                if (shader && shader.isSupported) hisuiPass.Paint=Own(new Material(shader));
                else Debug.LogWarning("[Hisui] Missing battle post shader");
            }
            if (!hisuiPass.Paint) return;
            hisuiPass.Blur=blur;
            hisuiPass.History=history;
            hisuiPass.State=hisuiPost;
            renderer.EnqueuePass(hisuiPass);
        }

        void ReleaseHisuiPost()
        {
            if (hisuiRims[0] || hisuiRims[1])
            {
                RestoreRims();
                hisuiRims[0]=hisuiRims[1]=null;
            }
            HisuiFeedbackEnabled=null;
            hisuiPost=null;
            if (hisuiPass==null) return;
            hisuiPass.State=null;
            if (hisuiPass.Previous) Destroy(hisuiPass.Previous);
            hisuiPass=null;
        }

        sealed class HisuiPass : ScriptableRenderPass
        {
            internal HisuiPost State;
            internal Material Paint;
            internal RenderTexture Previous;
            internal bool Blur,History;
            static readonly int Scratch=Shader.PropertyToID("_LustreHisuiCopy");
            static readonly int Lens=Shader.PropertyToID("_LustreHisuiLens");
            static readonly int Warp=Shader.PropertyToID("_LustreHisuiWarp");
            static readonly int Grade=Shader.PropertyToID("_LustreHisuiGrade");

            sealed class DrawData
            {
                internal HisuiPass Pass;
                internal TextureHandle Colour;
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer context)
            {
                var scene=context.Get<UniversalResourceData>();
                if (!scene.activeColorTexture.IsValid()) return;
                using var builder=graph.AddUnsafePass<DrawData>("Hisui battle post",out var data);
                data.Colour=scene.activeColorTexture;
                data.Pass=this;
                builder.UseTexture(data.Colour,AccessFlags.ReadWrite);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (DrawData draw,UnsafeGraphContext ctx)=>{
                    RTHandle target=(RTHandle)draw.Colour;
                    var pass=draw.Pass;
                    if (!pass.Paint || pass.State==null || !target.rt) return;
                    var cmd=CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                    var desc=target.rt.descriptor;
                    desc.msaaSamples=1;
                    desc.bindMS=false;
                    desc.depthBufferBits=0;
                    desc.useMipMap=desc.autoGenerateMips=false;
                    var colour=(RenderTargetIdentifier)target;
                    if (pass.Blur)
                    {
                        var lens=pass.State.Blur;
                        pass.Paint.SetVector(Lens,new Vector4(lens[0],lens[1],lens[2],lens[3]));
                        cmd.GetTemporaryRT(Scratch,desc,FilterMode.Bilinear);
                        var copy=new RenderTargetIdentifier(Scratch);
                        cmd.Blit(colour,copy);
                        cmd.Blit(copy,colour,pass.Paint,0);
                        cmd.ReleaseTemporaryRT(Scratch);
                    }
                    if (!pass.History) return;
                    // The LDR copy follows the history blend, so successive
                    // frames accumulate the warped picture (as in Legends Arceus).
                    var previous=pass.Previous;
                    if (!previous || previous.width!=desc.width || previous.height!=desc.height ||
                        previous.graphicsFormat!=desc.graphicsFormat || !previous.IsCreated())
                    {
                        if (previous) UnityEngine.Object.Destroy(previous);
                        pass.Previous=new RenderTexture(desc) { name="Hisui battle history",filterMode=FilterMode.Bilinear };
                        if (!pass.Previous.Create()) return;
                    }
                    else if (pass.State.Feedback && pass.State.History[0]>0)
                    {
                        var h=pass.State.History;
                        pass.Paint.SetVector(Warp,new Vector4(h[0],h[1],pass.State.InvScale,0));
                        pass.Paint.SetVector(Grade,new Vector4(h[3],h[4],h[5],h[6]));
                        cmd.Blit(new RenderTargetIdentifier(previous),colour,pass.Paint,1);
                    }
                    cmd.Blit(colour,new RenderTargetIdentifier(pass.Previous));
                });
            }
        }
    }
}
#endif
