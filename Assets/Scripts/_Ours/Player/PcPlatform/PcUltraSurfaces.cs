// PC platform layer: the surfaces of an Ultra Sun battle model that draw with their own program (UltraSurfaces).
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using PcConvert;
using Program = PcConvert.UltraWeather.WaterProgram;

namespace PcPlatform
{
    public sealed partial class PcBattleModel
    {
        static readonly int[] places={Shader.PropertyToID("_PPlace0"),Shader.PropertyToID("_PPlace1"),Shader.PropertyToID("_PPlace2")};
        static readonly int constants=Shader.PropertyToID("_PConstant"), towardsLight=Shader.PropertyToID("_PLight");
        readonly Dictionary<string,Material> programMaterials=new();

        void BindPrograms()
        {
            if (data.Model.Programs==null) return;
            var shader=Resources.Load<Shader>("PcUltraSurface");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("Missing the Ultra Sun surface shader");
            var images=new Dictionary<(TrinityTexture,int,int),Texture2D>();
            foreach (var (name,program) in data.Model.Programs)
            {
                var mat=Own(new Material(shader) { name=name });
                programMaterials.Add(name,mat);
                var mapped=Vector4.zero;
                foreach (var (unit,map) in program.Maps)
                {
                    // Unit zero's colours went through the fit of the whole model where it is the surface's sheet.
                    if (!(unit==0 && data.Colors.TryGetValue(name,out var image)) && !data.Colors.TryGetValue(map.image,out image)) continue;
                    if (!images.TryGetValue((image,map.wrapU,map.wrapV),out var tex))
                    {
                        static TextureWrapMode Wrap(int mode)=>mode switch { 2=>TextureWrapMode.Repeat, 3=>TextureWrapMode.Mirror, _=>TextureWrapMode.Clamp };
                        tex=Own(new Texture2D(image.Width,image.Height,TextureFormat.RGBA32,true,true) { wrapModeU=Wrap(map.wrapU), wrapModeV=Wrap(map.wrapV) });
                        tex.SetPixelData(image.Pixels,0);
                        tex.Apply(true,true);
                        images.Add((image,map.wrapU,map.wrapV),tex);
                    }
                    mat.SetTexture("_PTex"+unit,tex);
                    mapped[unit]=program.Mapping[unit]==2 ? 1 : program.UvSet[unit]==1 ? 2 : 0;
                }
                mat.SetVector("_PReads",mapped);
                var tables=Own(new Texture2D(256,1,TextureFormat.RGBA32,false,true) { wrapMode=TextureWrapMode.Clamp });
                tables.LoadRawTextureData(program.Reflection);
                tables.Apply(false,true);
                mat.SetTexture("_PTables",tables);
                Vector4 input=default, scale=default;
                for (int c=0;c<3;c++)
                {
                    input[c]=(program.Inputs>>(24-4*c))&15;
                    scale[c]=Program.LutFactor(program.LutScale,c);
                }
                mat.SetVector("_PTableInput",input);
                mat.SetVector("_PTableScale",scale);
                mat.SetVector("_PEdge",new Vector4(program.Edge[0],program.Edge[1],program.Edge[2],program.Edge[3]));
                int on=program.EdgeLight;
                mat.SetVector("_PEdgeOn",new Vector4((on>>8)&1,(on>>16)&1,(on>>24)&1,(on&0x01010100)!=0 ? 1 : 0));
                var inputs=new Vector4[6]; var work=new Vector4[6];
                for (int i=0;i<6;i++)
                {
                    int s=program.Stages[i,0], o=program.Stages[i,1], f=program.Stages[i,2], x=program.Stages[i,4];
                    inputs[i]=new Vector4(s&0xfff,(s>>16)&0xfff,o&0xfff,Alphas(o>>12));
                    work[i]=new Vector4(f&15,(f>>16)&15,(x&3)|((x>>16)&3)<<4,
                        i<4 ? (program.BufferMask>>(8+i)&1)|(program.BufferMask>>(12+i)&1)<<4 : 0);
                }
                static int Alphas(int o) => (o&7)|((o>>4)&7)<<4|((o>>8)&7)<<8;
                mat.SetVectorArray("_PInputs",inputs);
                mat.SetVectorArray("_PWork",work);
                var (from,to)=program.Blend switch {
                    UltraSurfaces.Opaque=>(BlendMode.One,BlendMode.Zero),
                    UltraSurfaces.Blended=>(BlendMode.SrcAlpha,BlendMode.OneMinusSrcAlpha),
                    UltraSurfaces.Additive=>(BlendMode.SrcAlpha,BlendMode.One),
                    UltraSurfaces.Multiplied=>(BlendMode.DstColor,BlendMode.Zero),
                    _=>throw new InvalidOperationException("Unknown surface blend "+program.Blend.ToString("x8")) };
                mat.SetFloat("_PSource",(float)from);
                mat.SetFloat("_PTarget",(float)to);
                bool depth=((program.Depth>>12)&1)!=0;
                mat.SetFloat("_PDepth",depth ? 1 : 0);
                mat.SetFloat("_PCull",(float)(program.Cull==0 ? CullMode.Off : CullMode.Back));
                mat.renderQueue=program.Blend==UltraSurfaces.Opaque ? 2000 : 3000+Math.Min(program.Order,20);
                if ((program.StencilTest&1)!=0)
                {
                    var test=((program.StencilTest>>4)&7) switch { 0=>CompareFunction.Never, 1=>CompareFunction.Always, 2=>CompareFunction.Equal,
                        3=>CompareFunction.NotEqual, 4=>CompareFunction.Less, 5=>CompareFunction.LessEqual, 6=>CompareFunction.Greater, _=>CompareFunction.GreaterEqual };
                    mat.SetFloat("_PStencil",(program.StencilTest>>16)&255);
                    mat.SetFloat("_PStencilTest",(float)test);
                    mat.SetFloat("_PStencilPass",(program.StencilAction>>8)&7);     // numbered alike
                    // A flame's core writes the value, the flame fills it afterwards.
                    if (program.Blend==UltraSurfaces.Opaque) mat.renderQueue=test==CompareFunction.Always ? 2010 : 2011;
                }
            }
            SamplePrograms(data.Motions.GetValueOrDefault(TrinityBattleModel.Role.Wait),0,null,0);
        }

        void SamplePrograms(TrinityMotion motion,int frame,TrinityMotion eyes,int eyeFrame)
        {
            if (programMaterials.Count==0) return;
            var sun=RenderSettings.sun;
            Vector4 light=(sun && sun.isActiveAndEnabled ? -sun.transform.forward : (Vector3)Shader.GetGlobalVector("_MainLightPosition")).normalized;
            var values=new Vector4[6];
            foreach (var (name,mat) in programMaterials)
            {
                var program=data.Model.Programs[name];
                bool blink=eyes!=null && name.IndexOf("eye",StringComparison.OrdinalIgnoreCase)>=0 && eyes.ColorTranslation.ContainsKey(name);
                var source=blink ? eyes : motion;
                int at=blink ? eyeFrame : frame;
                foreach (var (unit,map) in program.Maps)
                {
                    float x=map.x, y=map.y;
                    // Clips hold the offsets negated: unit zero's as they are, the others' as steps from rest.
                    if (unit==0) { if (source!=null && source.ColorTranslation.TryGetValue(name,out var keys)) (x,y)=(-keys.u[at],-keys.v[at]); }
                    else if (source!=null && source.LayerTranslation.TryGetValue((name,unit),out var steps)) (x,y)=(x-steps.u[at],y-steps.v[at]);
                    var (su,sv,ou,ov)=UltraSurfaces.Place(program,unit,x,y);
                    mat.SetVector(places[unit],new Vector4(su,sv,ou,ov));
                }
                for (int i=0;i<6;i++)
                {
                    int packed=program.Stages[i,3];
                    Vector4 value=(Color)new Color32((byte)packed,(byte)(packed>>8),(byte)(packed>>16),(byte)(packed>>24));
                    if (motion?.Constants!=null && motion.Constants.TryGetValue((name,program.Slots[i]),out var tracks))
                        for (int c=0;c<4;c++) if (!float.IsNaN(tracks[c][frame])) value[c]=tracks[c][frame];
                    values[i]=value;
                }
                mat.SetVectorArray(constants,values);
                light.w=program.AlphaThreshold<0 ? -1 : program.AlphaThreshold/255f;
                mat.SetVector(towardsLight,light);
            }
        }
    }
}
