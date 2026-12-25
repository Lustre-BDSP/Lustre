// PC platform layer: render the trainer's Violet recall prop on its original hand joint.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        // Parse the selected ball while the actor is still on screen. Only raw
        // model and texture data can be prepared away from the render thread.
        internal static void PrewarmRecallBall(int ball)
        {
            string stem=TeraFaintBall.Stem(ball);
            if (stem==null) return;
            string bundle=PcMods.ModFilePath("NatDex/TeraScene/particles.bundle");
            if (string.IsNullOrEmpty(bundle)) return;
            string folder=Path.GetDirectoryName(bundle);
            string FileOf(string resource)=>Path.Combine(folder,TeraMedia.FileName(resource));
            string model=FileOf(stem+".trmdl");
            if (!File.Exists(model)) return;
            PcPrewarm.Hook();
            PcPrewarm.Start("recall:"+model,()=>
            {
                var prop=new TeraFaintBall(stem,path=>File.ReadAllBytes(FileOf(path)));
                foreach (var map in prop.Model.Surfaces.Single().Value.Maps.Values)
                    PcPrewarm.ParseImage(FileOf(prop.DirectoryName+map.File));
                return prop;
            });
        }

        internal GameObject MakeFaintBall(int ball,Transform socket)
        {
            string stem=TeraFaintBall.Stem(ball);
            if (stem==null || !socket) return null;
            string bundle=PcMods.ModFilePath("NatDex/TeraScene/particles.bundle");
            if (string.IsNullOrEmpty(bundle)) return null;
            string folder=Path.GetDirectoryName(bundle);
            string FileOf(string resource)=>Path.Combine(folder,TeraMedia.FileName(resource));
            if (!File.Exists(FileOf(stem+".trmdl"))) return null;
            GameObject root=null;
            try
            {
                if (!PcPrewarm.Take("recall:"+FileOf(stem+".trmdl"),out TeraFaintBall prop))
                    prop=new TeraFaintBall(stem,path=>File.ReadAllBytes(FileOf(path)));
                // The crown binds its own bank through crownPrograms. This
                // secondary bundle is released by the normal sequence teardown.
                if (!particleShaders) particleShaders=PcSharedBundle.Acquire(bundle);
                string program="orb_standard_"+prop.Program;
                var shader=particleShaders.LoadAsset<Shader>(program);
                if (!shader || !shader.isSupported) throw new InvalidDataException("Missing "+program);
                var surface=prop.Model.Surfaces.Single();
                var material=Own(new Material(shader){name=surface.Key,renderQueue=2000});
                foreach (var (slot,map) in surface.Value.Maps)
                {
                    string uniform=slot=="BaseColorMap" ? "_BaseMap" : "_"+slot;
                    if (!material.HasProperty(uniform)) throw new InvalidDataException("Missing ball texture slot "+uniform);
                    var image=PcPrewarm.TakeImage(FileOf(prop.DirectoryName+map.File));
                    var texture=Own(new Texture2D(image.Width,image.Height,TextureFormat.RGBA32,true,
                        slot is not ("BaseColorMap" or "EmissionColorMap")));
                    texture.wrapModeU=Wrap(map.U);
                    texture.wrapModeV=Wrap(map.V);
                    texture.SetPixelData(image.Pixels,0);
                    texture.Apply(true,true);
                    material.SetTexture(uniform,texture);
                }
                SetBallSurface(material,surface.Value);
                FaintSurface(material,SvFaintLighting.Ball);
                BindArenaProbeLater(new[]{material},transform);

                // All matched rigs have identity chara_root/origin/loc_attach.
                // BALL_1 inherits right_attach_off's full SRT, with no extra
                // rotation or scale. Waist's own rotation stays in the rig.
                root=new GameObject("BALL_1"){layer=gameObject.layer};
                root.SetActive(false);
                root.transform.SetParent(socket,false);
                var model=new MoveProp {Root=root.transform};
                BindProp("BALL_1",prop.Model,new Dictionary<string,Material>{{surface.Key,material}},model,null);
                // A static socket prop has no independent move playback clock.
                moveMounts.Remove("BALL_1");
                moveProps.Remove("BALL_1");
                return root;
            }
            catch (Exception ex)
            {
                if (root) Destroy(root);
                Debug.LogWarning("[Tera] Violet ball unavailable: "+ex.Message);
                return null;
            }

            static TextureWrapMode Wrap(TrinityModel.Address address)=>address switch
            {
                TrinityModel.Address.Clamp=>TextureWrapMode.Clamp,
                TrinityModel.Address.Mirror=>TextureWrapMode.Mirror,
                _=>TextureWrapMode.Repeat
            };
        }

        static void SetBallSurface(Material material,TrinityModel.Surface surface)
        {
            var sun=RenderSettings.sun;
            if (!sun) throw new InvalidDataException("Missing arena light");
            float V(string key)=>surface.Scalars.GetValueOrDefault(key);
            Vector4 ColorOf(string key)=>surface.Colors.TryGetValue(key,out var v)
                ? new Vector4((float)v[0],(float)v[1],(float)v[2],(float)v[3]) : Vector4.zero;
            material.SetVector("_Ambient",new Vector4(0,0,0,QualitySettings.activeColorSpace==ColorSpace.Gamma ? 1 : 0));
            material.SetVector("_ProbeGain",Vector4.one);
            material.SetVector("_LightDirection",sun.transform.forward);
            material.SetVector("_LightRadiance",sun.color.linear*sun.intensity);
            material.SetVector("_Tint",ColorOf("BaseColor"));
            material.SetVector("_Glow",ColorOf("EmissionColor"));
            material.SetVector("_BaseUV",ColorOf("UVScaleOffset"));
            material.SetVector("_DetailUV",ColorOf("UVScaleOffset4"));
            material.SetVector("_EmissionUV",ColorOf("UVScaleOffsetEmissionNormal"));
            material.SetVector("_Surface",new Vector4(0,0,0,V("Metallic")));
            material.SetVector("_Normal",new Vector4(0,V("Reflectance"),V("NormalHeight"),V("NormalHeight1")));
            material.SetVector("_Roughness",new Vector4(0,0,V("Roughness"),0));
            material.SetVector("_Emission",new Vector4(V("EmissionIntensity"),0,0,0));
        }
    }
}
#endif
