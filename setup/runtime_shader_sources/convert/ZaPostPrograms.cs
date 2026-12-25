// Lustre in-player shader converter: Legends Z-A's post programs for the Z-A post chain option (PcZaPost, a Lustre extension).
// The programs come from the user's dump at first start (ZaPostChain); only the player's prepared directory holds the result.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Lustre.ShaderCompiler;
using Lustre.Shaders;
using PcConvert;
using File=PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace Lustre.ShaderConvert
{
    internal sealed partial class ParticleShaderWriter
    {
        // Texture dimension per sampler property (Unity TextureDimension) where it is not 2D or a cube.
        readonly Dictionary<string,int> dims=new();

        // Every pass of the chain: Lustre's colour-space adapter first, then each listed Z-A program.
        static IEnumerable<(string Pass,Func<byte[]> Build,bool Authored)> ZaPostShaders(GlslCompiler compiler,string directory,List<string> notes)
        {
            yield return ("linear",()=>new ParticleShaderWriter().ZaLinear(compiler),true);
            foreach (string line in File.ReadAllLines(Path.Combine(directory,ZaPostChain.ProgramList)))
            {
                var parts=line.Split(' ');
                string pass=parts.Length==3 ? parts[0] : throw new InvalidDataException("Malformed Z-A post program list");
                string bank=Path.Combine(directory,ZaPostChain.Bank(parts[1]));
                int variation=int.Parse(parts[2],System.Globalization.CultureInfo.InvariantCulture);
                yield return (pass,()=>new ParticleShaderWriter().ZaPost(compiler,pass,File.ReadAllBytes(bank),variation,
                    File.ReadAllBytes(Path.Combine(directory,ZaPostChain.ConstantFile)),notes),false);
            }
        }

        // BDSP's battle picture is display-encoded. Z-A's chain starts from a linear scene colour: decode each pixel once.
        byte[] ZaLinear(GlslCompiler compiler)
        {
            textures.Clear();
            textures.Add("_ZaPicture");
            const string vertex=@"#version 460 core
void main(){
    vec2 p=vec2((gl_VertexIndex<<1)&2,gl_VertexIndex&2);
    gl_Position=vec4(p*2.0-1.0,0,1);
    gl_Position.y=-gl_Position.y;
}";
            const string fragment=@"#version 460 core
layout(set=0,binding=0) uniform sampler2D _ZaPicture;
layout(location=0) out vec4 color;
void main(){
    vec4 c=texelFetch(_ZaPicture,ivec2(gl_FragCoord.xy),0);
    vec3 v=max(c.rgb,vec3(0));
    color=vec4(mix(pow((v+0.055)/1.055,vec3(2.4)),v/12.92,lessThanEqual(v,vec3(0.04045))),c.a);
}";
            var p=new Unity7Parameters();
            p.Textures.Add(new ParameterTexture { Name="_ZaPicture",Flags=4,
                Binding=new ResourceBinding { Encoded=0x30010200u,Slot=0 },
                SamplerBinding=new ResourceBinding { Encoded=0x90000000u,Slot=uint.MaxValue } });
            var program=ProgramBuilder.Assemble(compiler,"Lustre/ZaPost/linear",vertex,fragment,p.Write(),
                Array.Empty<(int,int)>(),0,Array.Empty<string>());
            return Pack("Lustre/ZaPost/linear",program,1,0,8,0,0);
        }

        static readonly Regex UniformBlock=new(@"layout \([^)]*\) uniform _\w+\s*\{[^}]*\}\s*\w+;",RegexOptions.Compiled);
        static readonly Regex SamplerDeclaration=new(@"layout \([^)]*\) uniform (sampler\w+) [vf]p_t_tcb_([0-9A-F]+);",RegexOptions.Compiled);
        static readonly Regex ConstantRead=new(@"\bc3\.data\[(0x[0-9A-Fa-f]+|\d+)\](\.[xyzw]+)?",RegexOptions.Compiled);

        // One pass: translate both stages of the chosen variation, then bind them to the chain's resources. Every c3 read
        // must hit a value ZaPostChain defined; the texture slots keep the game's slot numbers (_ZaSlot<n>).
        byte[] ZaPost(GlslCompiler compiler,string pass,byte[] bank,int index,byte[] constants,List<string> notes)
        {
            if (constants.Length!=ZaPostChain.FileBytes) throw new InvalidDataException("Invalid Z-A post constants");
            string name="Lustre/ZaPost/"+pass;
            textures.Clear();
            dims.Clear();
            var samplers=new SortedDictionary<int,string>();
            bool slice=false;
            string Translate(int stage)
            {
                var source=BankStage(bank,index,stage,4096);
                for (int unit=0;unit<=16;unit++)
                    source.Textures.Add(new TextureSlot { Name="Post"+unit,Index=unit,SamplerIndex=unit,Dim=2,HandleBase=8 });
                return StageTranslator.Translate(source).Glsl;
            }
            bool Defined(int row,int component) => row>=0 && row<ZaPostChain.Rows &&
                (constants[ZaPostChain.BlockBytes+row]&(1<<component))!=0;
            string Rewrite(string src,bool vertex)
            {
                src=SamplerDeclaration.Replace(src,m=>{
                    samplers[(Convert.ToInt32(m.Groups[2].Value,16)-8)/2]=m.Groups[1].Value;
                    return "";
                });
                src=UniformBlock.Replace(src,"");
                // NVN's draw parameters: base vertex and base instance are 0 (each draw starts at vertex 0, instance 0).
                src=Regex.Replace(src,@"floatBitsToInt\(vp_c0\.data\[100\]\.[xy]\)","0");
                src=src.Replace("gl_BaseInstanceARB","0");
                if (src.Contains("gl_Layer"))
                {
                    // combine_lut picks the 3D slice in the vertex stage. Unity's Vulkan player cannot be relied on to enable
                    // layer output from a vertex program: drop that write and draw once per slice with the layer as a uniform.
                    if (pass!="combine") throw new InvalidDataException(name+" uses the render target layer");
                    if (vertex)
                    {
                        int before=src.Length;
                        src=Regex.Replace(src,@"\n\s*gl_Layer = [^;]*;","");
                        if (src.Length==before || src.Contains("gl_Layer")) throw new InvalidDataException(name+": unexpected layer write");
                    }
                    else src=src.Replace("gl_Layer","int(zaSlice._ZaSlice.x)");
                    slice|=!vertex;
                    notes.Add("zapost_"+pass+": vertex gl_Layer write dropped, fragment layer from a uniform, one draw per 3D slice");
                }
                src=Regex.Replace(src,@"\b[vf]p_c3\.data\b","c3.data");
                foreach (Match m in ConstantRead.Matches(src))
                {
                    string literal=m.Groups[1].Value;
                    int row=literal.StartsWith("0x",StringComparison.Ordinal) ? Convert.ToInt32(literal.Substring(2),16) : int.Parse(literal);
                    string swizzle=m.Groups[2].Success ? m.Groups[2].Value.Substring(1) : "xyzw";
                    foreach (char c in swizzle)
                        if (!Defined(row,"xyzw".IndexOf(c)))
                            throw new InvalidDataException($"{name} reads c3 0x{row*16+4*"xyzw".IndexOf(c):x}, which the chain does not define");
                }
                // The ghost pass indexes its eight tint colours (0x390 + 16 * instance) at run time.
                if (Regex.IsMatch(src,@"\bc3\.data\[(?!0x[0-9A-Fa-f]+\]|\d+\])"))
                {
                    if (pass!="ghost" || Enumerable.Range(0x39,8).Any(r=>constants[ZaPostChain.BlockBytes+r]!=15))
                        throw new InvalidDataException(name+" indexes c3 at run time");
                }
                src=Regex.Replace(src,@"\b[vf]p_t_tcb_([0-9A-F]+)\b",m=>"_ZaSlot"+(Convert.ToInt32(m.Groups[1].Value,16)-8)/2);
                if (src.Contains("support_buffer") || Regex.IsMatch(src,@"\b[vf]p_c\d+\b") || Regex.IsMatch(src,@"\b[vf]p_t_"))
                    throw new InvalidDataException(name+" reads an input the chain does not bind");
                if (!vertex)
                {
                    // The vertical blur writes BlurY at 0 and Blur at 2. Pack the targets the program writes into 0, 1, ...
                    var outputs=Regex.Matches(src,@"layout \(location = (\d+)\) out vec4 (out_attr\d+);").Select(m=>int.Parse(m.Groups[1].Value)).OrderBy(x=>x).ToList();
                    for (int i=0;i<outputs.Count;i++)
                        if (outputs[i]!=i)
                        {
                            src=src.Replace($"layout (location = {outputs[i]}) out vec4","layout (location = "+i+") out vec4");
                            notes.Add($"zapost_{pass}: fragment output {outputs[i]} -> render target {i}");
                        }
                }
                int main=src.IndexOf("void main()",StringComparison.Ordinal);
                if (main<0) throw new InvalidDataException(name+" has no entry point");
                return src.Remove(main,"void main()".Length).Insert(main,"void original()");
            }
            string vs=Rewrite(Translate(0),true), fs=Rewrite(Translate(1),false);
            var units=samplers.Keys.ToList();
            foreach (int unit in units)
            {
                textures.Add("_ZaSlot"+unit);
                if (samplers[unit]=="sampler3D") dims["_ZaSlot"+unit]=3;
                else if (samplers[unit]!="sampler2D") throw new InvalidDataException(name+" samples a "+samplers[unit]);
            }
            string Declarations(string src,bool vertex)
            {
                string d=$"layout(set=1,binding=0,std140) uniform ZaPostLight {{ vec4 data[{ZaPostChain.Rows}]; }} c3;\n";
                if (slice && !vertex) d+="layout(set=1,binding=1,std140) uniform ZaPostSlice { vec4 _ZaSlice; } zaSlice;\n";
                for (int i=0;i<units.Count;i++)
                    if (Regex.IsMatch(src,@"\b_ZaSlot"+units[i]+@"\b"))
                        d+=$"layout(set=0,binding={i}) uniform {samplers[units[i]]} _ZaSlot{units[i]};\n";
                // after the #version / #extension / #pragma header
                var header=Regex.Match(src,@"\A(?:[ \t]*(?:#[^\n]*)?\n)*");
                return src.Insert(header.Length,d);
            }
            vs=Declarations(vs,true)+"\nvoid main(){\n    original();\n    gl_Position.y=-gl_Position.y;\n}\n";
            fs=Declarations(fs,false)+"\nvoid main(){\n    original();\n}\n";

            var p=new Unity7Parameters();
            var light=new ParameterBuffer { Name="ZaPostLight",ByteSize=ZaPostChain.BlockBytes };
            light.Vectors.Add(new ParameterVariable { Name="data",Offset=0,Shape=4,ArraySize=ZaPostChain.Rows });
            p.ConstantBuffers.Add(light);
            p.ConstantBindings.Add(new ParameterConstantBinding { Name=light.Name,Binding=new ResourceBinding { Encoded=0x00010301u,Slot=0 } });
            if (slice)
            {
                var sliceBuffer=new ParameterBuffer { Name="ZaPostSlice",ByteSize=16 };
                sliceBuffer.Vectors.Add(new ParameterVariable { Name="_ZaSlice",Offset=0,Shape=4 });
                p.ConstantBuffers.Add(sliceBuffer);
                p.ConstantBindings.Add(new ParameterConstantBinding { Name=sliceBuffer.Name,Binding=new ResourceBinding { Encoded=0x00010201u,Slot=1 } });
                localPass=true;
                localVectors=new[]{"_ZaSlice"};
            }
            for (int i=0;i<units.Count;i++)
                p.Textures.Add(new ParameterTexture { Name="_ZaSlot"+units[i],Flags=samplers[units[i]]=="sampler3D" ? 6u : 4u,
                    Binding=new ResourceBinding { Encoded=0x30010300u,Slot=(uint)i },
                    SamplerBinding=new ResourceBinding { Encoded=0x90000000u,Slot=uint.MaxValue } });
            var program=ProgramBuilder.Assemble(compiler,name,vs,fs,p.Write(),Array.Empty<(int,int)>(),0,Array.Empty<string>());
            // The bokeh sprites and the ghosts add light (findings: "additive"); eye adaptation blends its new value in
            // with alpha = TMChangeSpeed (assumed SrcAlpha / OneMinusSrcAlpha). Everything else replaces its target.
            (int src,int dst)=pass switch { "bokeh" or "ghost" => (1,1), "eye" => (5,10), _ => (1,0) };
            return Pack(name,program,src,dst,8,0,0);
        }
    }
}
