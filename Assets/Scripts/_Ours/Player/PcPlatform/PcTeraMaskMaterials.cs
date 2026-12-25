// PC platform layer: Violet's Ogerpon accessory material bindings.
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
        Texture MaskImage(string file,bool cube)
        {
            var data=TrinityTexture.MaskTexture(File.ReadAllBytes(file),cube);
            if (cube)
            {
                // The translated program already flips the reflection vector's Z.
                // This is the mask's own HDR environment, separate from arena lighting.
                var probe=Own(new Cubemap(data.side,TextureFormat.RGBAHalf,false));
                for (int face=0;face<6;face++) probe.SetPixelData(data.images[face],0,(CubemapFace)face);
                probe.Apply(false,true);
                return probe;
            }
            var format=(TextureFormat)data.format;
            bool native=data.side>=4 && SystemInfo.SupportsTextureFormat(format);
            var map=Own(new Texture2D(data.side,data.side,native ? format : TextureFormat.RGBA32,
                data.images.Length,!data.srgb){filterMode=FilterMode.Trilinear});
            for (int mip=0;mip<data.images.Length;mip++)
            {
                int side=data.side>>mip;
                var bytes=data.images[mip];
                map.SetPixelData(native ? bytes : Bc.Decode(bytes,0,side,side,data.format),mip);
            }
            map.Apply(false,true);
            return map;
        }

        Dictionary<string,Material> MaskSurfaces(TeraMask mask,string folder,AssetBundle shaders)
        {
            var sun=RenderSettings.sun;
            if (!sun) throw new InvalidDataException("Missing mask light");
            var materials=new Dictionary<string,Material>();
            var images=new Dictionary<(string,TrinityModel.Address,TrinityModel.Address),Texture>();
            foreach (var pass in mask.Programs)
            {
                var surface=mask.Rig.Surfaces[pass.material];
                string technique=Path.GetFileNameWithoutExtension(pass.shader);
                string name="orb_"+technique+"_"+pass.index;
                var shader=shaders.LoadAsset<Shader>(name);
                if (!shader || !shader.isSupported) throw new InvalidDataException("Missing "+name);
                var mat=Own(new Material(shader){name=pass.material,renderQueue=technique=="standard" ? 2000 : 3000});
                materials.Add(pass.material,mat);
                foreach (var (slot,map) in surface.Maps)
                {
                    string uniform=slot=="BaseColorMap" ? "_BaseMap" : "_"+slot;
                    if (!mat.HasProperty(uniform)) throw new InvalidDataException("Missing mask texture slot "+uniform);
                    if (!images.TryGetValue(map,out var texture))
                    {
                        string file=Path.Combine(folder,TeraMedia.FileName(mask.Directory+map.File));
                        texture=MaskImage(file,slot=="LocalSpecularProbe");
                        texture.wrapModeU=Wrap(map.U);
                        texture.wrapModeV=Wrap(map.V);
                        images.Add(map,texture);
                    }
                    mat.SetTexture(uniform,texture);
                }

                float V(string key)=>surface.Scalars.GetValueOrDefault(key);
                Vector4 C(string key)=>surface.Colors.TryGetValue(key,out var v)
                    ? new Vector4((float)v[0],(float)v[1],(float)v[2],(float)v[3]) : Vector4.zero;
                mat.SetVector("_Ambient",new Vector4(0,0,0,QualitySettings.activeColorSpace==ColorSpace.Gamma ? 1 : 0));
                mat.SetVector("_ProbeGain",Vector4.one);
                mat.SetVector("_LightDirection",sun.transform.forward);
                mat.SetVector("_LightRadiance",sun.color.linear*sun.intensity);
                mat.SetVector("_Tint",C("BaseColor"));
                mat.SetVector("_Glow",C("EmissionColor"));
                mat.SetVector("_BaseUV",C("UVScaleOffset"));
                mat.SetVector("_BaseUV1",C("UVScaleOffset1"));
                mat.SetVector("_DisplacementUV",C("UVScaleOffset3"));
                mat.SetVector("_NormalOffset",C("ParallaxUVIntensity"));
                mat.SetVector("_UVIndex0",new Vector4(0,0,0,V("UVIndexLayer1")));
                mat.SetVector("_UVIndex1",new Vector4(V("UVIndexLayer2"),V("UVIndexLayer3"),V("UVIndexLayerMask"),0));
                mat.SetVector("_UVIndexAO",new Vector4(0,V("UVIndexAO"),0,0));
                mat.SetVector("_Displacement",new Vector4(0,0,0,V("DisplacementHeight")));
                mat.SetVector("_Surface",new Vector4(0,0,0,V("Metallic")));
                mat.SetVector("_Normal",new Vector4(0,V("Reflectance"),V("NormalHeight"),V("NormalHeight1")));
                mat.SetVector("_Roughness",new Vector4(0,0,V("Roughness"),V("RoughnessLayer1")));
                mat.SetVector("_RoughLayers",new Vector4(V("RoughnessLayer2"),V("RoughnessLayer3"),V("RoughnessLayer4"),0));
                mat.SetVector("_MetalLayers",new Vector4(V("MetallicLayer1"),V("MetallicLayer2"),V("MetallicLayer3"),V("MetallicLayer4")));
                mat.SetVector("_Emission",new Vector4(V("EmissionIntensity"),V("EmissionIntensityLayer1"),
                    V("EmissionIntensityLayer2"),V("EmissionIntensityLayer3")));
                mat.SetVector("_EmissionLayers",new Vector4(V("EmissionIntensityLayer4"),0,0,V("LayerMaskScale1")));
                mat.SetVector("_LayerMasks",new Vector4(V("LayerMaskScale2"),V("LayerMaskScale3"),V("LayerMaskScale4"),0));
                for (int i=1;i<=4;i++)
                {
                    mat.SetVector("_Layer"+i,C("BaseColorLayer"+i));
                    mat.SetVector("_Glow"+i,C("EmissionColorLayer"+i));
                }
                mat.SetVector("_Fresnel",new Vector4(V("FresnelAlphaMin"),V("FresnelAlphaMax"),0,0));
                mat.SetVector("_FresnelAngle",new Vector4(0,0,V("FresnelAngleBias"),0));
                mat.SetVector("_FresnelPower",new Vector4(0,0,V("FresnelPower"),0));
                mat.SetVector("_Saturation",new Vector4(0,0,0,V("BaseColorMapSaturation")));
                mat.SetVector("_LocalSpecular",new Vector4(V("LocalSpecularProbeIntensity"),0,0,0));
            }
            foreach (var mat in materials.Values) FaintSurface(mat,SvFaintLighting.Mask);
            BindArenaProbeLater(materials.Values,transform);
            return materials;

            static TextureWrapMode Wrap(TrinityModel.Address address)=>address switch
            {
                TrinityModel.Address.Clamp=>TextureWrapMode.Clamp,
                TrinityModel.Address.Mirror=>TextureWrapMode.Mirror,
                _=>TextureWrapMode.Repeat
            };
        }
    }
}
#endif
