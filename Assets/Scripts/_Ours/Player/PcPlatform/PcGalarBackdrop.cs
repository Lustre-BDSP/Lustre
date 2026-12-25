// PC platform layer: Shield's battle background mask on the character camera.
#if !SWITCH
using System;
using System.Collections.Generic;
using PcConvert;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        GalarBackdrop galarBackdrop;
        GalarStencil galarStencil;
        Vector4 backColour;
        bool backVisible;
        internal Func<bool> GalarTintEnabled;
        internal bool HasGalarBackdrop=>galarBackdrop!=null;

        // Shield's actor selector visits bystanders too. Keep these bindings
        // separate from the attack and trainer lanes (indexed by move role).
        internal void BindGalarSlot(GameObject pokemon,GameObject trainer)
        {
            if (pokemon) galarBackdrop.Participants.Add((1,pokemon.transform));
            if (trainer) galarBackdrop.Participants.Add((2,trainer.transform));
        }

        void PrepareGalarBackdrop()
        {
            var shader=Resources.Load<Shader>("PcGalarBackdrop");
            if (!shader || !shader.isSupported)
            {
                Debug.LogWarning("[Galar] Missing background mask shader");
                return;
            }
            galarBackdrop=new GalarBackdrop
            {
                Paint=Own(new Material(shader)),
                renderPassEvent=RenderPassEvent.BeforeRenderingTransparents-1
            };
        }

        void DrawGalarBackdrop(Camera camera)
        {
            // The arena renders first. The character overlay owns the actors'
            // depth and the following transparent attack layers.
            var pass=galarBackdrop;
            if (pass==null || camera.name!="CharaEffectCam") return;
            if (!backVisible || backColour.w<=0 || GalarTintEnabled?.Invoke()!=true)
            {
                pass.Deselect();
                return;
            }
            var renderer=camera.TryGetComponent<UniversalAdditionalCameraData>(out var data)
                ? data.scriptableRenderer : UniversalRenderPipeline.asset?.scriptableRenderer;
            if (renderer==null) return;
            pass.Deselect();
            void Add(Transform root)
            {
                if (!root) return;
                root.GetComponentsInChildren<Renderer>(false,pass.Scratch);
                foreach (var part in pass.Scratch)
                    if (part && part.enabled && !part.forceRenderingOff && (part is MeshRenderer or SkinnedMeshRenderer) &&
                        (camera.cullingMask & (1<<part.gameObject.layer))!=0) pass.Select(part);
            }
            if (galarStencil.Matches(1))
            {
                Add(attacker);
                Add(defender);
                if (signatureForm) Add(signatureForm.transform);
            }
            if (galarStencil.Matches(2) && moveTrainers!=null)
                foreach (var trainerModel in moveTrainers)
                    if (trainerModel) Add(trainerModel.transform);
            foreach (var actor in pass.Participants)
                if (galarStencil.Matches(actor.target)) Add(actor.root);
            foreach (var item in pass.Props)
                if (galarStencil.Matches(3,item.group)) Add(item.root);
            // All Galar particle banks draw in the transparent queue (>=3100).
            // They are already above the mask, including type 4's selected groups.
            pass.Paint.SetVector("_GalarTint",backColour);
            renderer.EnqueuePass(pass);
        }

        // Shield draws the selected geometry with stencil reference 1
        // and M_Mask where the reference differs. BDSP's battlers
        // already own the low six bits and 0x80 (PokemonMaskController: 136 plus
        // an entry below 32), so the mark is 0x40. The battlers draw again with
        // their own programs and an equal depth test: another vertex program
        // rounds differently and leaves holes.
        sealed class GalarBackdrop : ScriptableRenderPass
        {
            const int Mark=0x40;                    // PcGalarBackdrop.shader compares and clears it
            const uint Layer=1u<<30;                // a rendering layer of our own: light layers are off
            internal Material Paint;
            internal readonly List<(int group,Transform root)> Props=new();
            internal readonly List<(int target,Transform root)> Participants=new();
            internal readonly List<Renderer> Scratch=new();
            readonly List<Renderer> selected=new();
            static readonly List<ShaderTagId> Tags=new()
                { new ShaderTagId("SRPDefaultUnlit"),new ShaderTagId("UniversalForward"),new ShaderTagId("UniversalForwardOnly") };
            static readonly int Scene=Shader.PropertyToID("_GalarScene");
            bool stencilWarning;

            internal void Select(Renderer part)
            {
                if ((part.renderingLayerMask & Layer)!=0) return;
                part.renderingLayerMask|=Layer;
                selected.Add(part);
            }

            internal void Deselect()
            {
                foreach (var part in selected) if (part) part.renderingLayerMask&=~Layer;
                selected.Clear();
            }

            sealed class DrawData
            {
                internal TextureHandle Colour,Depth;
                internal RendererListHandle Marked;
                internal RTHandle Copy;
                internal Material Paint;
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer context)
            {
                var scene=context.Get<UniversalResourceData>();
                if (!Paint || !scene.activeDepthTexture.IsValid() || !scene.activeColorTexture.IsValid()) return;
                var desc=graph.GetTextureDesc(scene.activeColorTexture);
                if (!GraphicsFormatUtility.IsStencilFormat(graph.GetTextureDesc(scene.activeDepthTexture).format))
                {
                    if (!stencilWarning) Debug.LogWarning("[Galar] The character camera has no stencil for the background colour");
                    stencilWarning=true;
                    return;
                }
                var view=context.Get<UniversalRenderingData>();
                var drawing=RenderingUtils.CreateDrawingSettings(Tags,view,context.Get<UniversalCameraData>(),
                    context.Get<UniversalLightData>(),SortingCriteria.CommonOpaque);
                var list=new RendererListParams(view.cullResults,drawing,new FilteringSettings(RenderQueueRange.opaque,-1,Layer));
                var tag=new NativeArray<ShaderTagId>(1,Allocator.Temp);
                var state=new NativeArray<RenderStateBlock>(1,Allocator.Temp);
                tag[0]=ShaderTagId.none;
                state[0]=new RenderStateBlock(RenderStateMask.Blend|RenderStateMask.Depth|RenderStateMask.Stencil)
                {
                    blendState=new BlendState { blendState0=new RenderTargetBlendState(0) },
                    depthState=new DepthState(false,CompareFunction.Equal),
                    stencilState=new StencilState(true,0,Mark,CompareFunction.Always,StencilOp.Replace),
                    stencilReference=Mark
                };
                list.tagValues=tag;
                list.stateBlocks=state;
                using var builder=graph.AddUnsafePass<DrawData>("Galar background colour",out var data);
                data.Paint=Paint;
                data.Colour=scene.activeColorTexture;
                data.Depth=scene.activeDepthTexture;
                data.Marked=graph.CreateRendererList(list);
                data.Copy=PcZaPostTextures.Get("Galar background",desc.width,desc.height,desc.format);
                builder.UseTexture(data.Colour,AccessFlags.ReadWrite);
                builder.UseTexture(data.Depth,AccessFlags.ReadWrite);
                builder.UseRendererList(data.Marked);
                builder.SetRenderFunc(static (DrawData draw,UnsafeGraphContext ctx)=>
                {
                    var command=CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                    RTHandle colour=draw.Colour,depth=draw.Depth;
                    command.Blit(colour,draw.Copy);
                    command.SetRenderTarget(colour,depth);
                    command.DrawRendererList(draw.Marked);
                    draw.Paint.SetTexture(Scene,draw.Copy);
                    command.DrawProcedural(Matrix4x4.identity,draw.Paint,0,MeshTopology.Triangles,3);
                });
            }
        }
    }
}
#endif
