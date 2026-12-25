// PC platform layer: Violet's per-actor linear hit colour.
#if !SWITCH
using System.Collections.Generic;
using System.Linq;
using PcConvert;
using UnityEngine;
using UnityEngine.Rendering;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        sealed class ObjectBlendPass
        {
            internal Material Material;
            internal PcBattleModel Actor;   // the battler tinted directly, while a tint is on
            internal readonly List<(SkinnedMeshRenderer source,SkinnedMeshRenderer overlay)> Skins=new();
        }
        readonly Dictionary<Transform,ObjectBlendPass> objectBlends=new();

        void HideSvObjectBlend(Transform subject)
        {
            if (!objectBlends.TryGetValue(subject,out var pass)) return;
            foreach (var (_,overlay) in pass.Skins)
                if (overlay) overlay.enabled=false;
            // Without the overlay the tint sits on the battler itself.
            if (pass.Actor) pass.Actor.MoveColor(default);
            pass.Actor=null;
        }

        void ReleaseSvObjectBlends()
        {
            foreach (var pass in objectBlends.Values)
                foreach (var (_,overlay) in pass.Skins)
                    if (overlay)
                    {
                        overlay.enabled=false;
                        overlay.sharedMesh=null;
                    }
            objectBlends.Clear();
        }

        ObjectBlendPass PrepareSvObjectBlend(Transform subject,PcBattleModel actor)
        {
            var pass=new ObjectBlendPass();
            if (!svGradeBundle || !svGradeBundle.Contains("svtint")) return pass;
            var shader=svGradeBundle.LoadAsset<Shader>("svtint");
            if (!shader || !shader.isSupported) return pass;
            // After the actor's lit surfaces, highlights and rim, before the
            // first move bank (3100). Do not include lifted copies of faces.
            pass.Material=Own(new Material(shader){renderQueue=3070});
            var bodies=actor ? new[]{actor.ActiveSkin} : subject.GetComponentsInChildren<SkinnedMeshRenderer>();
            Material skip=null;
            foreach (var source in bodies)
            {
                if (!source || !source.sharedMesh || edgeSkins.Contains(source)) continue;
                var mesh=source.sharedMesh;
                Material[] slots;
                if (actor)
                {
                    if (actor.MoveRimParts.Count==0) continue;
                    mesh=MoveRimMesh(actor,mesh);
                    slots=Enumerable.Repeat(pass.Material,mesh.subMeshCount).ToArray();
                }
                else
                {
                    // Native models can split their opaque skins over several
                    // renderers. Their meshes need not be CPU readable. Give
                    // non-body slots zero coverage instead of copying indices.
                    if (!source.enabled || !mesh.HasVertexAttribute(VertexAttribute.Normal)) continue;
                    var materials=source.sharedMaterials;
                    slots=new Material[mesh.subMeshCount];
                    int active=0;
                    for (int i=0;i<slots.Length && i<materials.Length;i++)
                    {
                        var mat=materials[i];
                        if (!mat || mat.renderQueue>(int)RenderQueue.GeometryLast ||
                            PcBattleModel.ColorSlot(mat)==null || mesh.GetTopology(i)!=MeshTopology.Triangles) continue;
                        slots[i]=pass.Material;
                        active++;
                    }
                    if (active==0) continue;
                    if (active!=slots.Length)
                    {
                        if (!skip)
                        {
                            skip=Own(new Material(shader){renderQueue=3070});
                            skip.SetVector("_BlendLinear",Vector4.zero);
                            skip.SetVector("_BlendDisplay",Vector4.zero);
                        }
                        for (int i=0;i<slots.Length;i++) if (!slots[i]) slots[i]=skip;
                    }
                }
                var go=Own(new GameObject("SV object blend"){layer=source.gameObject.layer});
                go.transform.SetParent(source.transform,false);
                var overlay=go.AddComponent<SkinnedMeshRenderer>();
                overlay.enabled=false;
                overlay.rootBone=source.rootBone;
                overlay.bones=source.bones;
                overlay.sharedMesh=mesh;
                overlay.quality=source.quality;
                overlay.localBounds=source.localBounds;
                overlay.updateWhenOffscreen=source.updateWhenOffscreen;
                overlay.shadowCastingMode=ShadowCastingMode.Off;
                overlay.receiveShadows=false;
                overlay.sharedMaterials=slots;
                pass.Skins.Add((source,overlay));
            }
            return pass;
        }

        void DrawSvObjectBlend(Transform subject,Color color)
        {
            if (!subject) return;
            if (!(color.a>0))
            {
                HideSvObjectBlend(subject);
                return;
            }
            PcBattleModel Active()=>subject.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled && m.ActiveSkin);
            if (!objectBlends.TryGetValue(subject,out var pass))
            {
                pass=PrepareSvObjectBlend(subject,Active());
                objectBlends.Add(subject,pass);
            }
            if (pass.Skins.Count==0)
            {
                if (!pass.Actor || !pass.Actor.enabled || !pass.Actor.ActiveSkin) pass.Actor=Active();
                if (pass.Actor) pass.Actor.MoveColor(color);
                return;
            }
            // The render graph chooses the target after animation runs. Keep
            // the display fallback available for MSAA or a disabled SV look.
            var p=TrinityTimeline.ObjectBlendLinear(color.r,color.g,color.b,color.a);
            var d=TrinityTimeline.ObjectBlendOverlay(color.r,color.g,color.b,color.a);
            pass.Material.SetVector("_BlendLinear",new Vector4(p.r,p.g,p.b,p.a));
            pass.Material.SetVector("_BlendDisplay",new Vector4(d.r*d.a,d.g*d.a,d.b*d.a,d.a));
            foreach (var (source,overlay) in pass.Skins)
                if (overlay) overlay.enabled=source && source.enabled && !source.forceRenderingOff;
        }
    }
}
#endif
