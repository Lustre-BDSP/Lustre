// Lustre runtime shader converter: Shield TexUtil fullscreen passes from the user's executable.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Lustre.ShaderCompiler;
using PcConvert;

namespace Lustre.ShaderConvert
{
    internal sealed partial class ParticleShaderWriter
    {
        bool glareVertexConstants;

        static void GalarGlarePrograms(string directory,GlslCompiler compiler,Action<string,Func<byte[]>,bool> add)
        {
            var source=GalarGlare.Load(directory);
            if (source==null) return; // Keep pre-glare imports playable.
            foreach (GalarGlare.Pass pass in Enum.GetValues(typeof(GalarGlare.Pass)))
                add(GalarGlare.Asset(pass),()=>new ParticleShaderWriter().GalarGlarePass(compiler,source,pass),false);
        }

        // Original target handles (8, A, C, ...) select the input texture.
        // Translation's declaration order can differ, particularly for MadT7.
        byte[] GalarGlarePass(GlslCompiler compiler,GalarGlare source,GalarGlare.Pass pass)
        {
            localPass=true;
            var (vs,ps)=source.Program(pass);
            var vectors=new SortedSet<int>();
            string Body(GalarGlare.Stage stage,int kind)
            {
                var program=new SwitchProgram { Code=stage.Code,C1=stage.C1,NativePixelCoordinates=true,Stage=kind };
                for (int i=0;i<7;i++)
                    program.Textures.Add(new TextureSlot { Index=i,SamplerIndex=i,Dim=2,HandleBase=8 });
                string glsl=StageTranslator.Translate(program).Glsl;
                int at=glsl.IndexOf("layout (location",StringComparison.Ordinal);
                if (at<0) throw new InvalidDataException("Missing TexUtil stage interface");
                return Regex.Replace(glsl.Substring(at),@"[vf]p_c3\.data\[(\d+)\]",m=>{
                    int slot=int.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture);
                    // Unity's own fullscreen transform supplies the clip scale.
                    if (kind==0 && slot==5) return "vec4(1.0)";
                    if (kind==0 ? slot<62 || slot>69 : !(slot==10 || slot>=13 && slot<=22 ||
                        slot>=46 && slot<=49 || slot==161))
                        throw new InvalidDataException("Unknown Shield glare uniform "+slot);
                    vectors.Add(slot);
                    return "f._GalarC"+slot;
                });
            }
            string vertex=Body(vs,0);
            glareVertexConstants=vectors.Count!=0 || pass==GalarGlare.Pass.Linear;
            string fragment=Body(ps,1);
            localVectors=vectors.Select(i=>"_GalarC"+i).ToArray();
            // The full display pass has separate UV streams for the secondary
            // image and mask. Do not silently alias them to the scene colour.
            if (pass==GalarGlare.Pass.Linear)
                localVectors=localVectors.Concat(new[]{"_GalarUv2","_GalarUv3","_GalarUv4","_GalarUv5"}).ToArray();
            // The game draws this pass into an 8 bit surface.
            if (pass==GalarGlare.Pass.Linear)
            {
                const string end="    return;\n}";
                int at=fragment.LastIndexOf(end,StringComparison.Ordinal);
                if (at<0 || !fragment.Contains("out_attr0.z =")) throw new InvalidDataException("Unknown Shield display pass");
                fragment=fragment.Insert(at,"    out_attr0.xyz=min(out_attr0.xyz,vec3(1.0));\n");
            }
            const string header="#version 460 core\nconst int undef=0;\n";
            string light="layout(set=1,binding=0,std140) uniform LustrePanelLight { vec4 "+string.Join(",",localVectors)+"; } f;\n";
            vertex=Regex.Replace(vertex,@"layout \(location = (\d+)\) in vec4 in_attr\d+;",m=>{
                int slot=int.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture);
                if (slot<2) return "";
                if (slot>5 || pass!=GalarGlare.Pass.Linear) throw new InvalidDataException("Unknown TexUtil input");
                return "#define in_attr"+slot+" vec4(texcoord*f._GalarUv"+slot+".xy+f._GalarUv"+slot+".zw,0,1)\n";
            });
            vertex=header+(glareVertexConstants ? light : "")+@"
layout(set=1,binding=1,std140) uniform LustrePanelView {
    mat4 unity_ObjectToWorld; mat4 unity_MatrixVP; vec4 _WorldSpaceCameraPos;
} g;
layout(location=0) in vec3 position;
layout(location=1) in vec2 texcoord;
vec4 in_attr0, in_attr1;
"+vertex.Replace("void main()","void texUtil()")+@"
void main(){
    vec4 clip=g.unity_MatrixVP*g.unity_ObjectToWorld*vec4(position,1);
    in_attr0=vec4(clip.x,-clip.y,clip.zw);
    in_attr1=vec4(texcoord,0,1);
    texUtil();
}";
            int count=pass switch { GalarGlare.Pass.Combine7=>7,GalarGlare.Pass.Combine2=>2,GalarGlare.Pass.Linear=>3,_=>1 };
            string samplers="";
            for (int i=0;i<count;i++)
            {
                string input="fp_t_tcb_"+(8+i*2).ToString("X",CultureInfo.InvariantCulture);
                string sampler=i==0 ? "_MainTex" : "_GalarTex"+i;
                if (!fragment.Contains(input)) throw new InvalidDataException("Missing TexUtil input "+input);
                textures.Add(sampler);
                samplers+="layout(set=0,binding="+i+") uniform sampler2D "+sampler+";\n";
                fragment=Regex.Replace(fragment,@"\b"+input+@"\b",sampler);
            }
            return LocalPass(compiler,"Lustre/Galar/Glare"+(int)pass,vertex,header+light+samplers+fragment,null,bloom:true);
        }
    }
}
