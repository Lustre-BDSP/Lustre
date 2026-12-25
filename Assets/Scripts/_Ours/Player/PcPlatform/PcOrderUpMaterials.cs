// PC platform layer: Violet Order Up companion body and eyes.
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
        // Tatsugiri is hidden by Commander before the move list opens. Its
        // form is already known when building the partner's battle rig.
        internal static void PrewarmOrderUp(int form)
        {
            try
            {
                var path=PcMods.ModFilePath("NatDex/Moves/856/orderup.programs");
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                StartOrderUpMaps(Path.GetDirectoryName(path),OrderUpMaterials.Resource(form));
            }
            catch (Exception e) { Debug.LogWarning("[SV move] Order Up prewarm: "+e.Message); }
        }

        static string StartOrderUpMaps(string directory,string resource)
        {
            PcPrewarm.Hook();
            string key="orderup:"+directory+"/"+resource;
            PcPrewarm.Start(key,()=>
            {
                string FileFor(string ext)=>Path.Combine(directory,TrinityArchive.Hash(Path.ChangeExtension(resource,ext)).ToString("x16")+".bin");
                var model=TrinityModel.Load(ext=>File.ReadAllBytes(FileFor(ext)),true);
                return OrderUpMaterials.Load(directory,resource,model,false);
            });
            return key;
        }

        Dictionary<string,Material> OrderUpSurfaces(string directory,string resource,TrinityModel model,MoveProp prop)
        {
            string task=StartOrderUpMaps(directory,resource);
            var set=OrderUpMaterials.Header(directory,resource);
            var bindings=new List<(string name,string slot,Material material,string property)>();
            var sun=RenderSettings.sun;
            if (!sun) throw new InvalidDataException("Missing Order Up arena light");
            string path=PcMods.ModFilePath("NatDex/Tera/"+TeraMedia.FileName(TeraMedia.StarLight));
            var light=new TrinityTable(File.ReadAllBytes(path)).Children(1).Single(g=>g.Text(0)=="DirectionalMain");
            float Angle(string name)=>BitConverter.Int32BitsToSingle(light.Children(3).Single(p=>p.Text(0)==name).Int(1));
            var angles=new Vector4(Angle("ShadowSSSMinAngle"),Angle("ShadowSSSMaxAngle"),Angle("SSSMinAngle"),Angle("SSSMaxAngle"));
            var result=new Dictionary<string,Material>();
            prop.EyeCoats=new Dictionary<string,Material>();
            foreach (var (name,surface) in model.Surfaces)
            {
                float V(string key)=>surface.Scalars.GetValueOrDefault(key);
                Vector4 C(string key)
                {
                    var v=surface.Colors[key];
                    return new Vector4((float)v[0],(float)v[1],(float)v[2],(float)v[3]);
                }

                Material Pass(string bank)
                {
                    string id="orderup_"+bank+"_"+set.Program(bank);
                    var shader=particleShaders.LoadAsset<Shader>(id);
                    if (!shader || !shader.isSupported) throw new InvalidDataException("Missing "+id);
                    var mat=Own(new Material(shader){name=name,renderQueue=bank=="eye_clear_coat" ? 3000 : 2000});
                    foreach (string slot in surface.Maps.Keys)
                    {
                        string key=slot=="BaseColorMap" ? "_BaseMap" : "_"+slot;
                        if (mat.HasProperty(key)) bindings.Add((name,slot,mat,key));
                    }
                    mat.SetVector("_Ambient",new Vector4(0,0,0,QualitySettings.activeColorSpace==ColorSpace.Gamma ? 1 : 0));
                    mat.SetVector("_ProbeGain",Vector4.one);
                    mat.SetVector("_LightDirection",sun.transform.forward);
                    mat.SetVector("_LightRadiance",sun.color.linear*sun.intensity);
                    mat.SetVector("_BaseUV",C("UVScaleOffset"));
                    mat.SetVector("_Normal",new Vector4(V("MetallicClearCoat"),0,V("NormalHeight"),V("NormalHeight1")));
                    BindArenaProbe(mat);
                    return mat;
                }

                if (surface.Shader=="SSS")
                {
                    var body=Pass("sss");
                    body.SetVector("_Subsurface",C("SubsurfaceColor"));
                    body.SetVector("_SssScale",new Vector4(0,0,V("SSSMaskScale"),0));
                    body.SetVector("_SssOffset",new Vector4(V("SSSMaskOffset"),0,0,0));
                    body.SetVector("_SssAngles",angles);
                    result.Add(name,body);
                    continue;
                }
                var eye=Pass("eye");
                var coat=Pass("eye_clear_coat");
                result.Add(name,eye);
                prop.EyeCoats.Add(name,coat);
                eye.SetVector("_Surface",new Vector4(0,0,0,V("Metallic")));
                eye.SetVector("_MetalLayers",new Vector4(V("MetallicLayer1"),V("MetallicLayer2"),V("MetallicLayer3"),V("MetallicLayer4")));
                eye.SetVector("_Roughness",new Vector4(0,0,V("Roughness"),V("RoughnessLayer1")));
                eye.SetVector("_RoughLayers",new Vector4(V("RoughnessLayer2"),V("RoughnessLayer3"),V("RoughnessLayer4"),0));
                eye.SetVector("_Emission",new Vector4(V("EmissionIntensity"),V("EmissionIntensityLayer1"),V("EmissionIntensityLayer2"),V("EmissionIntensityLayer3")));
                eye.SetVector("_EmissionLayers",new Vector4(V("EmissionIntensityLayer4"),0,0,V("LayerMaskScale1")));
                eye.SetVector("_LayerMasks",new Vector4(V("LayerMaskScale2"),V("LayerMaskScale3"),V("LayerMaskScale4"),0));
                eye.SetVector("_Glow",C("EmissionColor"));
                for (int i=1;i<=4;i++)
                {
                    eye.SetVector("_Layer"+i,C("BaseColorLayer"+i));
                    eye.SetVector("_Glow"+i,C("EmissionColorLayer"+i));
                }
                coat.SetVector("_CoatColor",C("BaseColorClearCoat"));
                coat.SetVector("_CoatRoughness",new Vector4(0,0,0,V("RoughnessClearCoat")));
                var rotation=new Vector4(V("UVRotation"),0,0,0);
                eye.SetVector("_EyeRotation",rotation);
                coat.SetVector("_EyeRotation",rotation);
                // Both forward variants use UVScaleOffset on UV0. The second
                // normal map does not enable an independent UV transform.
                var uv=C("UVScaleOffset");
                prop.MaterialFrame+=frame=>{
                    (uv.z,uv.w)=set.UV(name,0,frame);
                    eye.SetVector("_BaseUV",uv);
                    coat.SetVector("_BaseUV",uv);
                };
            }
            prop.MaterialFrame?.Invoke(0);
            pendingBanks.Enqueue(Upload().GetEnumerator());
            return result;

            // Keep shader and locator validation synchronous. Upload each unique
            // map under BindSome's frame budget before the move can start.
            IEnumerable<int> Upload()
            {
                while (PcPrewarm.Pending(task)) yield return ParseWait;
                if (!PcPrewarm.Take(task,out OrderUpMaterials maps))
                    throw new InvalidDataException("Order Up material decode failed");
                // Reusing the same prop on another turn needs no second decode.
                // The scene-unload hook drops this immutable data with the banks.
                PcPrewarm.Start(task,()=>maps);
                var textures=new Dictionary<(string,TrinityModel.Address,TrinityModel.Address),Texture2D>();
                foreach (var (name,slot,material,property) in bindings)
                {
                    var map=model.Surfaces[name].Maps[slot];
                    if (!textures.TryGetValue(map,out var tex))
                    {
                        var src=maps.Texture(name,slot);
                        tex=Own(new Texture2D(src.Width,src.Height,TextureFormat.RGBA32,true,slot!="BaseColorMap"){
                            wrapModeU=Wrap(map.U),wrapModeV=Wrap(map.V),filterMode=FilterMode.Trilinear});
                        tex.SetPixelData(src.Pixels,0);
                        tex.Apply(true,true);
                        textures.Add(map,tex);
                        yield return 0;
                    }
                    material.SetTexture(property,tex);
                }
            }

            static TextureWrapMode Wrap(TrinityModel.Address mode)=>mode switch {
                TrinityModel.Address.Clamp=>TextureWrapMode.Clamp,
                TrinityModel.Address.Mirror=>TextureWrapMode.Mirror,
                _=>TextureWrapMode.Repeat
            };
        }
    }
}
#endif
