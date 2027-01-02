#if !SWITCH
// PC platform layer: a wild Terastallized Pokemon while it walks about: the crystal surface of its type over its field model and the light of that type around
// it (Violet's own of a Terastallized Pokemon in battle, from the National Dex import). No crown: that is the battle's.
using System;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        internal void PrepareGlow(string folder,AssetBundle shaders,int type,GameObject model,Camera camera,float size,string lights,PcBattleModel rig)
        {
            battleCamera=camera;
            violetMove=true;
            stage=new GameObject("Tera glow bank") {layer=gameObject.layer};
            stage.transform.localScale=Vector3.one*size;
            if (size>0)
            {
                pendingBanks.Enqueue(Step(()=>{ crownPrograms=shaders; moveTrack=new TrinityTimeline(3600); }).GetEnumerator());
                deferBinds=true;
                try
                {
                    foreach (string part in lights.Split('+'))
                    {
                        string light=TeraMedia.FileName(part=="core" ? TeraMedia.Core(type) : part=="parts" ? TeraMedia.Parts(type) : TeraMedia.Prism(type));
                        if (!File.Exists(Path.Combine(folder,light))) continue;
                        // (the glow stands in the middle of the body, everything else on the ground under it)
                        var mount=new GameObject(part) {layer=gameObject.layer}.transform;
                        mount.SetParent(stage.transform,false);
                        if (part=="core") mount.localPosition=Vector3.up*Mathf.Max(0,(BoundsCentre(model.transform).y-model.transform.position.y)/size);
                        MoveBank(folder,Path.GetFileNameWithoutExtension(light),mount,0,int.MaxValue,false);
                    }
                }
                finally { deferBinds=false; }
                StartWhenBound("Tera glow",()=>{ crownPrograms=null; moveTrack=null; Debug.Log($"[Tera] glow in the field: type {type}, {lights}, {effects.Count} emitters, size {size}"); });
            }
            PrepareCrystal(folder,shaders,type,model,rig);
        }
    }

    /// <summary>On a walking Pokemon's model, while it is shown as Terastallized.</summary>
    public sealed class PcTeraGlow : MonoBehaviour
    {
        // What is around a wild one beside its crystal, each its own switch: the pieces of its type that float up, and the ring of light of a Stellar one.
        const bool Pieces=true, StellarRing=true;

        PcMegaSequence host;
        AssetBundle shaders;
        Camera view;
        string folder,lights;
        float age,size;
        public int Type { get; private set; }

        /// <summary>type: a type's number or 19, Stellar. size: of the light, by the model's size. Null: the import has no such files, or this camera cannot show it.</summary>
        public static PcTeraGlow Attach(GameObject model,int type,Camera camera,float size,string lights="prism")
        {
            Detach(model);
            string bundle=PcMegaSequence.HasTeraMedia(type) ? PcMods.ModFilePath("NatDex/Tera/particles.bundle") : null;
            if (!model || !camera || string.IsNullOrEmpty(bundle)) return null;
            var glow=model.AddComponent<PcTeraGlow>();
            try
            {
                glow.Type=type;
                glow.size=size;
                glow.view=camera;
                camera.GetUniversalAdditionalCameraData();      // (the crystal is a pass of this camera's renderer; the field's has no such part until it is asked for)
                glow.lights=lights;
                glow.folder=Path.GetDirectoryName(bundle);
                glow.shaders=PcSharedBundle.Acquire(bundle);
                RenderPipelineManager.beginCameraRendering+=glow.View;
                return glow;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Tera] no glow in the field: "+e);
                Detach(model);
                return null;
            }
        }

        /// <summary>On a wild one that walks about, for the field's camera; again when that is another one than before. False: this game's import has no such files.</summary>
        public static bool Wild(GameObject model,int type)
        {
            var camera=Camera.main;
            if (!model || !camera) return true;               // (not yet)
            if (model.TryGetComponent<PcTeraGlow>(out var now) && now.Type==type && now.view==camera) return true;
            return Attach(model,type,camera,type==19 ? StellarRing ? 1 : 0 : Pieces ? 1 : 0,"parts");
        }

        public static void Detach(GameObject model)
        {
            if (model && model.TryGetComponent<PcTeraGlow>(out var old)) DestroyImmediate(old);
        }

        void LateUpdate()
        {
            if (!host && !Begin()) return;
            if (host.Binding) { host.DrawCrystal(true); return; }     // (its lights follow)
            host.DrawCrown((int)(age*60),transform.position,transform.rotation,size,true);
            age+=Time.deltaTime;
        }

        // (an imported model replaces the game's once its files are read: not before)
        bool Begin()
        {
            var rig=GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
            if (!view || rig && !rig.ActiveSkin) return false;
            var child=new GameObject("Tera glow") {layer=gameObject.layer};
            child.transform.SetParent(transform,false);
            host=child.AddComponent<PcMegaSequence>();
            try { host.PrepareGlow(folder,shaders,Type,gameObject,view,size,lights,rig); }
            catch (Exception e)
            {
                Debug.LogWarning("[Tera] no glow in the field: "+e);
                enabled=false;
                return false;
            }
            return true;
        }

        void OnDisable() { if (host) host.HideCrown(); }

        void View(ScriptableRenderContext context,Camera camera) { if (host && isActiveAndEnabled) host.ViewCrown(camera); }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering-=View;
            if (host) { host.ReleaseCrystal(); Destroy(host.gameObject); }
            if (shaders) PcSharedBundle.Release(shaders);
        }
    }
}
#endif
