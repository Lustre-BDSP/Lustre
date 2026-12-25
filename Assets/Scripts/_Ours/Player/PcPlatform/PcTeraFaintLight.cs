// PC platform layer: Violet's actor lighting during a Terastal faint.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.Linq;
using PcConvert;
using UnityEngine;
using UnityEngine.Rendering;
using Cue = PcConvert.TrinityTimeline.Cue;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        SvFaintLighting faintLighting;
        readonly List<(Material material,string category,Vector4 radiance,Vector4 probe)> faintSurfaces=new();
        bool faintSurfacesActive;

        // Only the private materials of this crown and its return ball. The
        // shader multiplies both IBL lobes by _ProbeGain. Leave _Ambient alone
        // so an asynchronous arena-probe bind cannot overwrite the animation.
        void FaintSurface(Material material,string category) =>
            faintSurfaces.Add((material,category,material.GetVector("_LightRadiance"),material.GetVector("_ProbeGain")));

        void BeginFaintSurfaces()
        {
            if (starTick<0 || faintLighting==null) return;
            faintSurfacesActive=true;
            foreach (var surface in faintSurfaces)
            {
                if (!surface.material) continue;
                var light=faintLighting.Sample(surface.category,starTick);
                surface.material.SetVector("_LightRadiance",surface.radiance*light.direct);
                surface.material.SetVector("_ProbeGain",surface.probe*light.probe);
            }
        }

        internal void EndFaintSurfaces(Camera camera)
        {
            if (!faintSurfacesActive || camera!=battleCamera) return;
            faintSurfacesActive=false;
            foreach (var surface in faintSurfaces)
            {
                if (!surface.material) continue;
                surface.material.SetVector("_LightRadiance",surface.radiance);
                surface.material.SetVector("_ProbeGain",surface.probe);
            }
        }

        Cue[] faintLight;
        Material faintRim;
        readonly List<(CrystalPass crystal,SkinnedMeshRenderer edge)> faintEdges=new();
        bool faintLightActive;

        void PrepareFaintLight(TrinityTimeline timeline,AssetBundle shaders)
        {
            faintLight=timeline.Events.Where(c=>c.Target=="ATK" && c.Command is
                "Title/BlendColor/ObjectBlendColor" or "Title/BlendColor/Rim" or
                "Title/BlendColor/RimBlend" or "Title/BlendColor/ResetRim")
                .OrderBy(c=>c.Start).ToArray();
            if (!shaders || !shaders.Contains("rim")) return;
            var shader=shaders.LoadAsset<Shader>("rim");
            if (shader && shader.isSupported) faintRim=Own(new Material(shader));
        }

        // A crown host is under the actor. Its rim must use just the original body skins:
        // enumerating the actor's current children would also light the crystal and tint
        // overlays, and a separately owned renderer can outlive the normal faint hide.
        void AttachFaintRim()
        {
            foreach (var crystal in crystals)
            {
                var skin=crystal.Skin;
                if (!skin || !crystal.Original) continue;
                var go=Own(new GameObject("Terastal faint rim"){layer=skin.gameObject.layer});
                go.transform.SetParent(skin.transform,false);
                var edge=go.AddComponent<SkinnedMeshRenderer>();
                edge.enabled=false;
                edge.rootBone=skin.rootBone;
                edge.bones=skin.bones;
                edge.sharedMesh=crystal.Original;
                edge.quality=skin.quality;
                edge.localBounds=skin.localBounds;
                edge.updateWhenOffscreen=skin.updateWhenOffscreen;
                edge.shadowCastingMode=ShadowCastingMode.Off;
                edge.receiveShadows=false;
                foreach (var layer in crystal.Layers)
                    faintRim.renderQueue=Math.Max(faintRim.renderQueue,layer.material.renderQueue+1);
                edge.sharedMaterials=Enumerable.Repeat(faintRim,crystal.Original.subMeshCount).ToArray();
                faintEdges.Add((crystal,edge));
            }
        }

        void DrawFaintLight(int tick)
        {
            if (faintLight==null || crystals.Count==0) return;
            faintLightActive=true;
            // Resolve the last key at or before this tick. A skipped frame can contain
            // a one-frame clear. ResetRim acts on the preceding rim, never a later one.
            Cue? tint=null,rim=null,reset=null;
            foreach (var c in faintLight)
            {
                if (c.Start>tick) break;
                if (c.Command=="Title/BlendColor/ObjectBlendColor") tint=c;
                else if (c.Command=="Title/BlendColor/ResetRim") reset=c;
                else { rim=c; reset=null; }
            }
            if (tint is Cue key)
            {
                // Violet interpolates the RGB and alpha independently and
                // writes the result to ObjectBlendColor. The converted
                // crystal program already consumes that vector in linear light.
                float t=TrinityTimeline.Ease(key.OptionalEase,key.Start,key.End,tick);
                var from=key.Vector("BeginColor");
                var to=key.Vector("EndColor");
                var blend=Vector4.LerpUnclamped(new Vector4(from.x,from.y,from.z,key.Scalar("BeginAlpha")),
                    new Vector4(to.x,to.y,to.z,key.Scalar("EndAlpha")),t);
                foreach (var crystal in crystals)
                {
                    if (crystal.Shell && crystal.Shell.enabled)
                    {
                        foreach (var layer in crystal.Layers) layer.material.SetVector("_Blend",blend);
                    }
                    else if (crystal.Actor && crystal.Skin && crystal.Skin.enabled &&
                        !crystal.Skin.forceRenderingOff && crystal.Skin.sharedMesh==crystal.Original)
                        crystal.Actor.MoveColor(new Color(blend.x,blend.y,blend.z,blend.w));
                }
            }
            if (faintRim && rim is Cue light)
            {
                if (faintEdges.Count==0) AttachFaintRim();
                actorRims[transform]=(faintRim,light,reset);
                SampleActorRims(tick);
            }
            foreach (var (crystal,edge) in faintEdges)
            {
                var skin=crystal.Skin;
                if (edge) edge.enabled=rim.HasValue && (!reset.HasValue || tick<reset.Value.End) &&
                    skin && skin.enabled && !skin.forceRenderingOff && skin.sharedMesh==crystal.Original;
            }
        }

        void EndFaintLight()
        {
            EndFaintSurfaces(battleCamera);
            if (!faintLightActive) return;
            faintLightActive=false;
            actorRims.Remove(transform);
            foreach (var (_,edge) in faintEdges)
                if (edge) edge.enabled=false;
            foreach (var crystal in crystals)
                foreach (var layer in crystal.Layers)
                    if (layer.material) layer.material.SetVector("_Blend",Vector4.zero);
        }
    }
}
#endif
