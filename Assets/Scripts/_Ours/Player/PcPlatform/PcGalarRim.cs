// PC platform layer: draws a Shield move's rim light on the battlers.
using System.Collections.Generic;
using System.Linq;
using PcConvert;
using UnityEngine;
using UnityEngine.Rendering;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        GalarRim galarRim;
        readonly Dictionary<int,(Material material,List<SkinnedMeshRenderer> skins)> galarRims=new();
        bool galarRimMissing;

        /// <summary>Follows the keys of this frame. The skins wait switched off; the Shield light pass draws them into its
        /// linear picture, under the effects.</summary>
        void SampleGalarRim(System.Func<int,Transform> actorAt)
        {
            if (galarRim==null) return;
            foreach (var (slot,light) in galarRim.Battlers)
            {
                if (!galarRims.TryGetValue(slot,out var rim))
                {
                    if (!light.On || galarRimMissing) continue;
                    var subject=actorAt(slot);
                    if (!subject) continue;
                    if (shieldLinear==null || !particleShaders || !particleShaders.Contains("galar_rim"))
                    {
                        galarRimMissing=true;
                        Debug.LogWarning("[Galar] a keyed rim light has no shader in this move bundle (re-import the moves)");
                        continue;
                    }
                    var material=Own(new Material(particleShaders.LoadAsset<Shader>("galar_rim")));
                    int before=edgeSkins.Count;
                    var actor=subject.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled && m.ActiveSkin);
                    AttachRim(subject,material,actor);
                    rim=(material,edgeSkins.Skip(before).ToList());
                    foreach (var skin in rim.skins) skin.forceRenderingOff=true;
                    galarRims.Add(slot,rim);
                    Debug.Log($"[Galar] rim light on battler {slot}, {rim.skins.Count} skins");
                }
                rim.material.SetVector("_RimLit",light.HasColour ? Row(light.Colour) : Vector4.zero);
                rim.material.SetVector("_RimShadow",light.HasShadow ? Row(light.Shadow) : Vector4.zero);
                rim.material.SetVector("_RimShape",new Vector4(light.Power,light.On ? GalarRim.Strength : 0,0,0));
                var sun=RenderSettings.sun;
                Vector4 toward=sun && sun.isActiveAndEnabled ? -sun.transform.forward : Shader.GetGlobalVector("_MainLightPosition");
                toward.w=0;
                rim.material.SetVector("_RimLight",toward);
            }
            static Vector4 Row(System.Numerics.Vector3 v)=>new(v.X,v.Y,v.Z,0);
        }

        void DrawGalarRims(CommandBuffer command)
        {
            foreach (var (slot,rim) in galarRims)
            {
                if (!galarRim.Battlers[slot].On) continue;
                foreach (var skin in rim.skins)
                {
                    // The skin it lies over can be hidden between two cues.
                    if (!skin || !skin.gameObject.activeInHierarchy || !skin.sharedMesh) continue;
                    var body=skin.transform.parent ? skin.transform.parent.GetComponent<SkinnedMeshRenderer>() : null;
                    if (body && (!body.enabled || body.forceRenderingOff)) continue;
                    for (int i=0;i<skin.sharedMesh.subMeshCount;i++) command.DrawRenderer(skin,rim.material,i,0);
                }
            }
        }

        void ReleaseGalarRims()
        {
            galarRims.Clear();
            galarRim=null;
            galarRimMissing=false;
        }
    }
}
