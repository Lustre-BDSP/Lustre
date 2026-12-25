// PC platform layer: play the linked flash and sparks during Violet's faint.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        internal Func<Vector3> FaintFront,FaintOverhead;
        GameObject faintStage;
        float faintScale;
        readonly HashSet<Transform> faintPositioned=new();
        internal Transform FaintMaskCenter;
        readonly List<(Transform mount,TeraFaintLayers.Layer layer,List<Effect> draws)> faintLayers=new();

        void PrepareFaintLayers(string folder,int size,string timeline,bool fullFaint)
        {
            string PathOf(string resource)=>Path.Combine(folder,TeraMedia.FileName(resource));
            if (!File.Exists(PathOf(TeraFaintLayers.SceneFor(timeline)))) return;
            // Older layers have just the original four body banks, with
            // the battle-camera flash on both Full and native returns.
            bool legacy=!File.Exists(PathOf(TeraFaintLayers.Aura));
            var track=new TeraFaintLayers(path=>File.ReadAllBytes(PathOf(path)),fullFaint,timeline,size,legacy);
            faintScale=TeraMedia.CrownScale(size);
            faintStage=Own(new GameObject("Tera faint") {layer=gameObject.layer});
            faintStage.SetActive(false);
            bool warned=false;
            foreach (var layer in track.Layers)
            {
                // Older imports have only the flash and spark. Do not substitute a
                // generic centre for a missing mask locator.
                if (!File.Exists(PathOf(layer.Bank))) continue;
                if (layer.Node=="eff_mask_center01" && !FaintMaskCenter)
                {
                    if (!warned) Debug.LogWarning("[Tera] Missing mask locator for faint effects");
                    warned=true;
                    continue;
                }
                var mount=new GameObject("Faint "+Path.GetFileNameWithoutExtension(layer.Bank)){layer=gameObject.layer}.transform;
                mount.SetParent(faintStage.transform,false);
                var draws=new List<Effect>();
                faintLayers.Add((mount,layer,draws));
                // The pending banks bind in order. Isolate these draws from the
                // persistent crown even when binding stops after a partial bank.
                int first=0;
                pendingBanks.Enqueue(Step(()=>{first=effects.Count;}).GetEnumerator());
                string key=Path.GetFileNameWithoutExtension(TeraMedia.FileName(layer.Bank));
                pendingBanks.Enqueue(Tolerant(MoveBankSteps(folder,key,mount,layer.Start,layer.Stop,
                    layer.Kill,layer.Fade,true),"[Tera] Faint layer unavailable: ").GetEnumerator());
                pendingBanks.Enqueue(Step(()=>
                {
                    for (int i=first;i<effects.Count;i++)
                    {
                        effects[i].Renderer.enabled=false;
                        draws.Add(effects[i]);
                    }
                    effects.RemoveRange(first,effects.Count-first);
                }).GetEnumerator());
            }
        }

        void HideFaintLayers()
        {
            if (faintStage) faintStage.SetActive(false);
        }

        // SetTranslation samples the named joint on the command tick. Only
        // AttachTransform follows it on later frames, through the end of the link.
        void DrawFaintLayers(int tick,Quaternion rotation,Vector3 body,Vector3 crown)
        {
            if (!faintStage) return;
            if (tick>=DownTicks) { HideFaintLayers(); return; }
            if (!faintStage.activeSelf) faintStage.SetActive(true);
            foreach (var (mount,layer,draws) in faintLayers)
            {
                if (layer.Camera) continue;
                if (tick<layer.Start || layer.Kill && tick>=layer.Stop ||
                    layer.Node=="eff_mask_center01" && !FaintMaskCenter)
                {
                    foreach (var fx in draws) fx.Renderer.enabled=false;
                    continue;
                }
                if (faintPositioned.Add(mount) || tick<layer.Detach)
                {
                    var position=layer.Node switch
                    {
                        ""=>transform.position,
                        "ATK_CROWN"=>crown,
                        "eff_front01"=>FaintFront(),
                        "eff_overhead01"=>FaintOverhead(),
                        "eff_mask_center01"=>FaintMaskCenter.position,
                        _=>body
                    };
                    var p=layer.Offset;
                    mount.SetPositionAndRotation(position+rotation*new Vector3(p.x,p.y,p.z),rotation);
                }
                var scale=layer.ScaleAt(tick);
                mount.localScale=new Vector3(scale.x,scale.y,scale.z)*faintScale;
                foreach (var fx in draws) Draw(fx,tick);
            }
        }

        // PcBattleFraming composes the final eye in beginCameraRendering.
        // Freeze that world pose at detach, while the emitted particles fade.
        void DrawFaintCameraLayers(Camera camera)
        {
            if (!faintStage || !faintStage.activeInHierarchy || starTick<0) return;
            foreach (var (mount,layer,draws) in faintLayers)
            {
                if (!layer.Camera || starTick<layer.Start) continue;
                if (faintPositioned.Add(mount) || starTick<layer.Detach)
                {
                    // In source camera space -Z is forward. The particle
                    // conversion mirrors X, so the converted camera basis
                    // flips both X and Z relative to the Unity transform.
                    var basis=camera.transform.rotation*Quaternion.Euler(0,180,0);
                    var p=layer.Offset;
                    mount.SetPositionAndRotation(camera.transform.position+basis*new Vector3(p.x,p.y,p.z),basis);
                    var scale=layer.Scale;
                    mount.localScale=new Vector3(scale.x,scale.y,scale.z);
                }
                foreach (var fx in draws) Draw(fx,starTick);
            }
        }
    }
}
#endif
