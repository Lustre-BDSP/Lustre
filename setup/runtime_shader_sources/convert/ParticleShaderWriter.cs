// Lustre in-player shader converter: compile locally supplied VFXB graphics programs.
// Only the player's prepared directory holds the resulting shader bundle.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Lustre.ShaderCompiler;
using Lustre.Shaders;
using PcConvert;
using Row = System.Collections.Generic.Dictionary<string,object>;
using File=PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory=PcConvert.PackFolders;

namespace Lustre.ShaderConvert
{
    internal sealed partial class ParticleShaderWriter : IProgramEdits, IPassEdits
    {
        public string Keyword(string value) => value;
        public string TextureName(string value) => value switch {
            "sysDepthBufferTexture"=>"_CameraDepthTexture",
            "sysFrameBufferTexture"=>moveGrab ? "_MoveBackdrop" : "_CameraOpaqueTexture",
            _=>value
        };
        // A particle bank shares fragments across vertex variants. Optional
        // channels (e.g. the third UV and the alpha multiplier) can be absent.
        // Vulkan leaves unlinked inputs undefined. Supply the generic attribute
        // default explicitly so the fragment never samples driver garbage.
        readonly HashSet<string> outputs=new();
        int packedScale=-1;
        // Instanced mesh particles (Lustre): the per-particle input locations, in the order of each instance's rows.
        int[] instanceInputs=Array.Empty<int>();
        bool instancedProgram;

        // A mesh particle program also draws instanced: with the stride global above 0, each per-particle input
        // reads its row from the instance buffer instead of its vertex attribute. One mesh copy then serves every
        // particle of a stream (TrinityParticles.InstanceBuffer); at 0 the program is the source program as before.
        string Instanced(string value,StageEditContext context)
        {
            const string call="main_nvn();";
            if (!value.Contains(call)) throw new InvalidDataException("Missing particle vertex wrapper");
            // Every per-particle input must be a plain vec4 input, or the program stays per vertex (no instance rows:
            // the material then has no instance buffer and the stream draws one mesh copy per particle as before).
            var inputs=Array.ConvertAll(instanceInputs,location=>new Regex(@"layout\s*\(location\s*=\s*"+location+@"\)\s*in vec4 in_attr"+location+";"));
            if (!inputs.All(input=>input.Matches(value).Count==1)) return value;
            instancedProgram=true;
            string reads="";
            for (int k=0;k<instanceInputs.Length;k++)
            {
                int location=instanceInputs[k];
                value=inputs[k].Replace(value,$"layout (location = {location}) in vec4 lustreVertex{location};\nvec4 in_attr{location};",1);
                reads+=$"    in_attr{location} = lustreStride > 0 ? lustreInstances.data[gl_InstanceIndex * lustreStride + {k}] : lustreVertex{location};\n";
            }
            int binding=context.AddStorage(TrinityParticles.InstanceBuffer);
            string stride=context.AddGlobal(TrinityParticles.InstanceStride,1)+".x";
            const string entry="void main_nvn()";
            if (!value.Contains(entry)) throw new InvalidDataException("Missing particle vertex entry");
            return value.Replace(entry,$"layout (set = 0, binding = {binding}, std430) readonly buffer {TrinityParticles.InstanceBuffer} {{ vec4 data[]; }} lustreInstances;\n"+entry)
                .Replace(call,$"int lustreStride = int({stride} + 0.5);\n"+reads+"    "+call);
        }
        public string Glsl(string value,bool vertex,StageEditContext context)
        {
            if (vertex)
            {
                outputs.Clear();
                if (packedScale>=0)
                {
                    // Decode before the original vertex program. Restore the
                    // generic UV and scale components it would otherwise see.
                    value=Regex.Replace(value,@"layout\s*\(location\s*=\s*3\)\s*in vec4 in_attr3;", "");
                    value=Regex.Replace(value,@"\bin_attr(1|3|"+packedScale+@")\b",m=>"packedInput"+m.Groups[1].Value);
                    value=value.Replace("in vec4 packedInput1;","in vec4 in_attr1;")
                        .Replace($"in vec4 packedInput{packedScale};",$"in vec4 in_attr{packedScale};");
                    const string entry="void main_nvn()";
                    value=value.Replace(entry,$"vec4 packedInput1, packedInput3, packedInput{packedScale};\n"+entry)
                        .Replace("main_nvn();",$"packedInput1=vec4(in_attr1.xy,0.,0.);\n"+
                            $"packedInput{packedScale}=vec4(in_attr{packedScale}.xyz,1.);\n"+
                            $"packedInput3=vec4(unpackUnorm4x8(uint(in_attr1.z)).rgb,in_attr{packedScale}.w);\nmain_nvn();");
                }
                if (instanceInputs.Length!=0) value=Instanced(value,context);
                foreach (Match match in Regex.Matches(value,@"\bout vec4 out_attr(\d+);"))
                    outputs.Add(match.Groups[1].Value);
                // Some programs export RGB but never assign alpha. Initialize
                // every component before any branch or early exit in the vertex stage.
                if (move)
                {
                    // Collapsed axes and stationary particles have no direction.
                    // Avoid 0 * inverseSqrt(0) and keep invalid clip coordinates
                    // out of rasterization, including on early shader returns.
                    const string entry="void main_nvn()";
                    const string call="main_nvn();";
                    if (!value.Contains(entry) || !value.Contains(call))
                        throw new InvalidDataException("Missing move vertex wrapper");
                    value=value.Replace("inversesqrt(","lustreParticleInvSqrt(")
                        .Replace(entry,"float lustreParticleInvSqrt(float x) { return x > 0.0 ? inversesqrt(x) : 0.0; }\n"+entry)
                        .Replace(call,call+"\n    if (any(isnan(gl_Position)) || any(isinf(gl_Position))) gl_Position = vec4(0.0,0.0,2.0,1.0);");
                }
                if (outputs.Count==0) return value;
                var main=Regex.Match(value,@"void\s+main\s*\(\s*\)\s*\{");
                if (!main.Success) throw new InvalidDataException("Missing particle vertex entry point");
                return value.Insert(main.Index+main.Length,string.Concat(outputs.OrderBy(x=>x,StringComparer.Ordinal)
                    .Select(i=>"\n    out_attr"+i+" = vec4(0.0,0.0,0.0,1.0);")));
            }
            value = Regex.Replace(value,@"layout\s*\(location\s*=\s*\d+\)\s*in vec4 in_attr(\d+);",
                m=>outputs.Contains(m.Groups[1].Value) ? m.Value :
                    "const vec4 in_attr"+m.Groups[1].Value+" = vec4(0.0,0.0,0.0,1.0);");
            // Grab UVs are generated before the Vulkan Y flip. The battle
            // color copy is display encoded, while the source distortion
            // expects linear samples and the output wrapper encodes once.
            if (moveGrab && context.TextureVariables.TryGetValue("_MoveBackdrop",out string scene))
            {
                value=value.Replace("texture("+scene+",","sampleBackdrop("+scene+",");
                int entry=value.IndexOf("void main",StringComparison.Ordinal);
                if (entry<0) throw new InvalidDataException("Missing refraction entry point");
                value=value.Insert(entry,@"vec4 sampleBackdrop(sampler2D image,vec2 uv){
                    vec4 c=texture(image,vec2(uv.x,1.0-uv.y));
                    vec3 rgb=max(c.rgb,vec3(0.0));
                    c.rgb=mix(rgb/12.92,pow((rgb+0.055)/1.055,vec3(2.4)),greaterThan(rgb,vec3(0.04045)));
                    return c;
                }
");
            }
            // The depth copy lies the same way round as the grab above. Read upright, a soft particle faded against the scene
            // upside down.
            if (context.TextureVariables.TryGetValue("_CameraDepthTexture",out string depth))
                value=ParticleTarget.DepthLookup(value,depth);
            // The effects camera's linear blending (ParticleTarget.LinearTarget): a global, 0 outside it.
            string linear=context.AddGlobal(ParticleTarget.LinearTarget,1)+".x";
            // The scene copy is taken before the picture turns linear: decode its samples then, as the program expects
            // linear scene colour.
            if (!moveGrab && context.TextureVariables.TryGetValue("_CameraOpaqueTexture",out string opaque))
            {
                int entry=value.IndexOf("void main",StringComparison.Ordinal);
                if (entry<0) throw new InvalidDataException("Missing scene colour entry point");
                value=value.Replace("texture("+opaque+",","sampleScene("+opaque+",").Replace("textureLod("+opaque+",","sampleSceneLod("+opaque+",");
                // (macros: the switch's buffer is declared after the edits, before the program's first function)
                value=value.Insert(entry,@"vec4 linearScene(vec4 c,float on){
                    if (on <= 0.5) return c;
                    vec3 rgb=max(c.rgb,vec3(0.0));
                    c.rgb=mix(rgb/12.92,pow((rgb+0.055)/1.055,vec3(2.4)),greaterThan(rgb,vec3(0.04045)));
                    return c;
                }
#define sampleScene(image,uv) linearScene(texture(image,uv),"+linear+@")
#define sampleSceneLod(image,uv,lod) linearScene(textureLod(image,uv,lod),"+linear+@")
");
            }
            var coverage=ParticleTarget.Coverage(value);
            weighted=coverage.weighted;
            // Violet's fast paths blend premultiplied light (Emitter.
            // PremultipliedPath). A layer that only adds light exports zero
            // alpha there, with its coverage in RGB: Jet Punch's shine on the
            // fist, Revival Blessing's streamers and four hundred layers more.
            // On the other paths the bank's SrcAlpha erases such a layer, in
            // Violet as here. The target cannot store negative light, so a
            // subtracting one draws its magnitude with the reverse-subtract
            // state.
            bool negative=fastPath && blendMode==2 && ParticleTarget.NegativeDecal(value);
            bool zero=negative || fastPath && (violet || blendMode is 0 or 1) && ParticleTarget.ZeroAlpha(value);
            string light=zero ? ParticleTarget.LightCoverage(value) : null;
            lightLayer=light!=null;
            covered=zero && !lightLayer;
            if (lightLayer) value=light;
            // The coverage in alpha decides, not the bank's blend: also where
            // that is off or adds.
            blended=fastPath && violet && weighted && !zero;
            // A move uses its original fixed-function source alpha. Encoding
            // a premultiplied colour first would brighten every soft edge.
            // A refraction layer redraws the picture behind it, multiplied by its coverage. Encoding that product
            // draws the picture brighter than it is: Mystical Power's lens became a yellow disc on an orange sky.
            refraction=move && premultiplied && !covered && !lightLayer && value.Contains("sampleBackdrop(") && ParticleTarget.Premultiplied(value);
            if (move) return ParticleTarget.Fragment(value,false,restoreStraight:refraction || lightLayer || blended || straight && weighted && !covered,
                linearTarget:linear,negativeDecal:negative);
            return ParticleTarget.Fragment(value, additive || coverage.glow, weighted, straight, linearTarget:linear);

        }
        public IEnumerable<Row> Expand(string name,Row pass,Func<List<BuiltProgram>,(Row Vertex,Row Fragment)> programs)
        {
            yield return pass;
        }

        // fastPath: Violet's draw path blends premultiplied light, whatever the bank says. premultiplied: the bank says so (5).
        bool additive,weighted,straight,move,moveGrab,violet,fastPath,premultiplied,covered,lightLayer,blended,refraction;
        int blendMode;
        string[] localVectors={ "_PanelCell", "_PanelMotion", "_PanelFresnel", "_PanelRim", "_PanelEdge" };
        bool localPass;
        readonly List<string> textures=new();
        public void EditProperties(string name,List<object> properties,Func<Row> create)
        {
            if (localPass)
                foreach (string nameOfVector in localVectors)
                {
                    var vector=create();
                    vector["m_Name"]=nameOfVector;
                    vector["m_Type"]=1;
                    properties.Add(vector);
                }
            foreach (string sampler in textures)
            {
                // The render graph binds these intermediates globally.
                if (sampler is "_LustreBloomLight" or "_SvRadialHalf" or "_HisuiLarger" or "_HisuiGlow" or "_HisuiPicture") continue;
                var property=create();
                property["m_Name"]=sampler;
                property["m_Type"]=4;
                ((Row)property["m_DefTexture"])["m_TexDim"]=dims.TryGetValue(sampler,out int dim) ? dim : IsCube(sampler) ? 4 : 2;
                properties.Add(property);
            }
        }

        SwitchProgram Program(TrinityParticles.ShaderStage stage,int kind)
        {
            var pr=new SwitchProgram { Code=stage.Code, C1=stage.Constants, NativePixelCoordinates=true, Stage=kind };
            foreach (var slot in stage.Samplers)
            {
                if ((uint)slot.Value>=5 && !(slot.Key=="Stencil" && slot.Value==28)) throw new InvalidDataException("Invalid particle sampler");
                if (slot.Value<3 && !textures.Contains(slot.Key)) textures.Add(slot.Key);
                pr.Textures.Add(new TextureSlot { Name=slot.Key, Index=slot.Value, SamplerIndex=slot.Value, Dim=2, HandleBase=8 });
            }
            void Buffer(string name,int slot,int size)
            {
                pr.Buffers.Add(new CbLayout { Name=name, Size=size });
                pr.BufferBindings.Add(name,slot);
            }
            foreach (var block in stage.Buffers)
            {
                int size=block.Value switch {
                    5 => 512, 6 => 0x750, 7 => 256, 10 or 11 or 12 => 512, 13 => 16,
                    // SV stripe vertex programs read twelve vec4 rows from c9.
                    9 when block.Key=="sysEmitterPluginUniformBlock" => 12*16,
                    _ => throw new InvalidDataException("Unknown particle constant block "+block.Key)
                };
                Buffer(block.Key,block.Value,size);
            }
            // Dynamically indexed c1 reads survive the translator's constant
            // folding. ProgramBuilder adds three to each reflected binding.
            if (kind==1 && stage.Constants.Length!=0) Buffer("VfxConstants",-2,stage.Constants.Length);
            if (kind==0)
                foreach (var input in stage.Inputs.OrderBy(p=>p.Value))
                {
                    int location=input.Value;
                    if (location<0) continue;
                    int channel=stage.Channel(location);
                    if (channel==-1 && stage.PackedScale>=0) continue;
                    if (channel>=12) throw new InvalidDataException("Invalid particle attribute");
                    pr.SourceMap|=1<<channel;
                    pr.Channels.Add((channel,location));
                }
            return pr;
        }

        static Row Float(float value) => new Row { ["val"]=value, ["name"]="<noninit>" };
        static Row Tags(string key,string value) => new Row { ["tags"]=new List<object>{new object[]{key,value}} };

        byte[] Shader(string name,TrinityParticles.Emitter emitter,
            (TrinityParticles.ShaderStage vertex,TrinityParticles.ShaderStage fragment) stages, GlslCompiler compiler)
        {
            textures.Clear();
            if (moveGrab && stages.fragment.Samplers.ContainsKey("sysFrameBufferTexture")) textures.Add("_MoveBackdrop");
            weighted=false;
            straight=emitter.BlendEnabled && emitter.Blend==0;
            bool subtract=emitter.BlendEnabled && emitter.Blend==2;
            additive=emitter.BlendEnabled && emitter.Blend is 1 or 2;
            covered=lightLayer=blended=refraction=false;
            fastPath=move && (!violet || TrinityParticles.Emitter.PremultipliedPath(emitter.DrawPath));
            premultiplied=emitter.BlendEnabled && emitter.Blend==5;
            blendMode=emitter.BlendEnabled ? emitter.Blend : -1;
            packedScale=stages.vertex.PackedScale;
            instanceInputs=emitter.Stripe==null ? stages.vertex.InstanceInputs : Array.Empty<int>();
            instancedProgram=false;
            var builder=new ProgramBuilder(name,this,()=>compiler);
            BuiltProgram program;
            try { program=builder.Build(Program(stages.vertex,0),Program(stages.fragment,1),Array.Empty<string>()); }
            finally { instanceInputs=Array.Empty<int>(); }
            // Translate the bank's fixed function render state independently
            // of the fragment program. Disabling depth testing disables writes
            // too. Unity Always alone would let a transparent flare occlude
            // all the trails drawn after it.
            (int src,int dst)=!emitter.BlendEnabled ? (1,0) : emitter.Blend switch {
                0 => (5,10), 1 or 2 => (5,1), 3 => (2,0), 5 => (1,10),
                _ => throw new InvalidDataException("Unknown particle blend mode")
            };
            // Light only adds, whatever the bank asks for.
            if (lightLayer) (src,dst)=(5,1);
            else if (blended) (src,dst)=(5,10);
            else if (covered) dst=1;
            // The fragment now applies straight coverage before gamma encoding.
            if (covered || !move && (straight || additive || (weighted && emitter.BlendEnabled))) src=1;
            if (refraction) src=5;
            return Pack(name,program,src,dst,emitter.DepthTest ? emitter.DepthFunction+1 : 8,
                emitter.DepthTest && emitter.DepthWrite ? 1 : 0,emitter.Faces,subtract && !blended ? 2 : 0,instancedProgram);
        }

        // instanced: the pass reads its per-particle inputs from the instance rows when the stride is set (pass tag
        // TrinityParticles.InstanceTag, read by PcMegaMaterials).
        byte[] Pack(string name,BuiltProgram program,int src,int dst,int depthTest,int depthWrite,int faces,int blendOp=0,bool instanced=false)
        {
            var blend=new Row {
                ["srcBlend"]=Float(src), ["destBlend"]=Float(dst),
                ["srcBlendAlpha"]=Float(src), ["destBlendAlpha"]=Float(dst),
                ["blendOp"]=Float(blendOp), ["blendOpAlpha"]=Float(0), ["colMask"]=Float(15)
            };
            var state=new Row {
                ["m_Name"]="Particle", ["rtBlend0"]=blend, ["zClip"]=Float(1),
                ["zTest"]=Float(depthTest),
                ["zWrite"]=Float(depthWrite),
                ["culling"]=Float(faces),
                ["m_Tags"]=Tags("LightMode","SRPDefaultUnlit")
            };
            if (instanced) ((List<object>)((Row)state["m_Tags"])["tags"]).Add(new object[]{TrinityParticles.InstanceTag,"1"});
            var pass=new Row { ["m_ProgramMask"]=6u, ["m_State"]=state, ["m_Name"]="Particle" };
            var sub=new Row { ["m_Passes"]=new List<object>{pass}, ["m_Tags"]=Tags("Queue","Transparent") };
            var source=new SwitchShader {
                Name=name, Value=new Row { ["m_ParsedForm"]=new Row {
                    ["m_Name"]=name, ["m_SubShaders"]=new List<object>{sub}
                }}
            };
            source.SubShaders.Add(new List<SwitchPass>{new SwitchPass { Value=pass }});
            var result=Unity7ShaderWriter.Write(source,_=>new List<BuiltProgram>{program},Keyword,this);
            return TypeValue.WriteObject(result.Value,Unity7ShaderWriter.Tree,false);
        }

        // Every source program a pack draws must convert. Record each one, converted or not, and name every
        // failure before giving up: an unconverted program is a converter bug, never a case for a substitute look.
        sealed class Coverage
        {
            readonly SortedSet<string> converted=new(StringComparer.Ordinal);
            readonly SortedDictionary<string,string> failed=new(StringComparer.Ordinal);
            internal bool HasFailures => failed.Count!=0;
            internal void Converted(string program) { if (!failed.ContainsKey(program)) converted.Add(program); }
            internal void Failed(string program,string reason)
            {
                converted.Remove(program);
                if (!failed.ContainsKey(program)) failed.Add(program,reason);
            }
            // Lustre's own passes (rim light, bloom chain, panels) are counted apart from the source programs.
            internal readonly SortedSet<string> Authored=new(StringComparer.Ordinal);
            // Converter paths a program needed (written after the first line, one "PATH" line each).
            internal readonly List<string> Notes=new();
            // Writes the pack's report beside its bundle. Throws, naming every unconverted program.
            internal void Finish(string bundle)
            {
                string pack=TrinityPresentation.ShaderPackName(bundle);
                int total=converted.Count+failed.Count, own=Authored.Count(a=>converted.Contains(a));
                string report=Path.ChangeExtension(bundle,TrinityPresentation.ShaderCoverage);
                if (total==0)
                {
                    if (File.Exists(report)) File.Delete(report);
                    return;
                }
                string note=own==0 ? "" : $" (incl. {own} Lustre passes: {string.Join(", ",Authored)})";
                var lines=new List<string>{$"{pack}: {converted.Count}/{total} programs converted{note}"};
                lines.AddRange(failed.Select(f=>"UNCONVERTED "+f.Key+": "+f.Value));
                lines.AddRange(Notes.Distinct().Select(n=>"PATH "+n));
                TrinityPresentation.WriteShaderReport(bundle,lines);
                if (failed.Count!=0)
                    throw new InvalidDataException($"Shader conversion incomplete in {pack} ({converted.Count}/{total}): "+
                        string.Join("; ",failed.Select(f=>f.Key+" ("+f.Value+")")));
            }
        }

        internal static void Prepare(string template,string directory) => PrepareBundle(template,directory,false);
        internal static void PreparePanels(string template,string directory) => PrepareBundle(template,directory,true);
        internal static void PrepareMove(string template,string directory) =>
            PrepareBundle(template,directory,false,"lustre-move-"+Path.GetFileName(directory));

        // The Starmobile's lights have their own emission map and keyed
        // intensity. Add it after shading the opaque paint, without adding
        // a dependency on the host project's stripped unlit variants.
        byte[] StarEmission(GlslCompiler compiler)
        {
            localPass=true;
            localVectors=new[]{"_Emission"};
            textures.Add("_EmissionColorMap");
            const string vertex=@"#version 460 core
layout(set=1,binding=1,std140) uniform LustrePanelView {
    mat4 unity_ObjectToWorld;
    mat4 unity_MatrixVP;
    vec4 _WorldSpaceCameraPos;
} g;
layout(location=0) in vec3 position;
layout(location=1) in vec2 baseUV;
layout(location=0) out vec2 uv;
void main() {
    gl_Position=g.unity_MatrixVP*(g.unity_ObjectToWorld*vec4(position,1));
    gl_Position.y=-gl_Position.y;
    gl_Position.z+=abs(gl_Position.z)*0.000008;
    uv=baseUV;
}";
            const string fragment=@"#version 460 core
layout(set=1,binding=0,std140) uniform LustrePanelLight {
    vec4 _Emission;
} f;
layout(set=0,binding=0) uniform sampler2D _EmissionColorMap;
layout(location=0) in vec2 uv;
layout(location=0) out vec4 glow;
void main() {
    glow=vec4(texture(_EmissionColorMap,uv).rgb*f._Emission.rgb,0);
}";
            return LocalPass(compiler,"Lustre/StarEmission",vertex,fragment,null,emission:true);
        }

        // Light added on top of a battler's finished surface. Two kinds of material share the program: panels and gems whose
        // light seems to lie behind the surface, with a lit rim, and (negative brightness) surfaces with up to four glowing layers.
        byte[] Panel(GlslCompiler compiler)
        {
            localPass=true;
            textures.Add("_PanelLight");
            textures.Add("_PanelHeight");
            textures.Add("_PanelMask");
            const string vertex=@"#version 460 core
layout(set=1,binding=1,std140) uniform LustrePanelView {
    mat4 unity_ObjectToWorld;
    mat4 unity_MatrixVP;
    vec4 _WorldSpaceCameraPos;
} g;
layout(location=0) in vec3 position;
layout(location=1) in vec3 normal;
layout(location=2) in vec2 baseUV;
layout(location=3) in vec2 panelUV;
layout(location=0) out vec3 toCamera;
layout(location=1) out vec3 worldNormal;
layout(location=2) out vec2 panelAt;
layout(location=3) out vec2 baseAt;
void main() {
    vec4 world=g.unity_ObjectToWorld*vec4(position,1);
    gl_Position=g.unity_MatrixVP*world;
    gl_Position.y=-gl_Position.y;
    // A touch nearer than the surface below, whose own program rounds the same position differently.
    gl_Position.z+=abs(gl_Position.z)*0.000008;
    toCamera=g._WorldSpaceCameraPos.xyz-world.xyz;
    worldNormal=mat3(g.unity_ObjectToWorld)*normal;
    panelAt=panelUV;
    baseAt=baseUV;
}";
            const string fragment=@"#version 460 core
layout(set=1,binding=0,std140) uniform LustrePanelLight {
    vec4 _PanelCell;
    vec4 _PanelMotion;
    vec4 _PanelFresnel;
    vec4 _PanelRim;
    vec4 _PanelEdge;
} f;
layout(set=0,binding=0) uniform sampler2D _PanelLight;
layout(set=0,binding=1) uniform sampler2D _PanelHeight;
layout(set=0,binding=2) uniform sampler2D _PanelMask;
layout(location=0) in vec3 toCamera;
layout(location=1) in vec3 worldNormal;
layout(location=2) in vec2 panelAt;
layout(location=3) in vec2 baseAt;
layout(location=0) out vec4 glow;

vec3 unitOrZero(vec3 a){
    float square=dot(a,a);
    return square>0.0 ? a*inversesqrt(square) : vec3(0);
}
vec3 encodeDisplay(vec3 c){
    return mix(1.055*pow(c,vec3(1.0/2.4))-0.055,12.92*c,lessThanEqual(c,vec3(0.0031308)));
}
// Pushes a rim value away from the threshold; 0, the threshold and 1 stay where they are.
float sharpen(float e,float threshold,float contrast){
    if(contrast<=0.0) return e;
    float t=clamp(threshold,0.0,1.0);
    if(e<t) return e*pow(e/t,contrast);
    float rest=1.0-e;
    return 1.0-rest*pow(rest/max(1.0-t,0.000001),contrast);
}
// How far the panel coordinates move for a height of 1. The mesh brings no tangents: the directions on the surface along
// which the two coordinates grow come from the neighbouring pixels.
vec2 lean(vec3 view,float facing,vec2 acrossUV,vec2 downUV){
    vec3 across=-dFdx(toCamera),down=-dFdy(toCamera);
    float turn=acrossUV.x*downUV.y-acrossUV.y*downUV.x;
    float hand=turn<0.0 ? -1.0 : 1.0;
    vec3 alongU=unitOrZero((across*downUV.y-down*acrossUV.y)*hand);
    vec3 alongV=unitOrZero((down*acrossUV.x-across*downUV.x)*hand);
    return vec2(dot(view,alongU),dot(view,alongV))/max(facing,0.0001);
}
// Wraps a moved place inside the cell in which the original place lies, so it never shows the neighbour picture.
vec2 insideCell(vec2 original,vec2 moved){
    vec2 cell=1.0/max(f._PanelCell.xy,vec2(1));
    vec2 margin=min(vec2(f._PanelCell.z),cell*0.5);
    vec2 corner=floor(original/cell)*cell+margin;
    vec2 room=max(cell-2.0*margin,vec2(0.00001));
    return corner+mod(moved-corner,room);
}
void main() {
    vec4 mask=texture(_PanelMask,baseAt);
    float height=f._PanelMotion.z*texture(_PanelHeight,baseAt).r+f._PanelMotion.w;
    vec2 acrossUV=dFdx(panelAt),downUV=dFdy(panelAt);
    vec3 view=unitOrZero(toCamera);
    float facing=clamp(dot(unitOrZero(worldNormal),view),0.0,1.0);
    vec2 shift=height*lean(view,facing,acrossUV,downUV);

    if(f._PanelCell.w<0.0){
        // Glowing layers: each channel of the mask carries one colour.
        vec3 layers=mask.r*f._PanelMotion.rgb+mask.g*f._PanelFresnel.rgb+mask.b*f._PanelRim.rgb+mask.a*f._PanelEdge.rgb;
        glow=vec4(encodeDisplay(max(layers,vec3(0))),0);
        return;
    }

    // The size level follows the unmoved coordinates; the moved ones jump at the cell borders.
    vec3 behind=textureGrad(_PanelLight,insideCell(panelAt,panelAt+shift)+f._PanelMotion.xy,acrossUV,downUV).rgb;
    float edgeOn=pow(1.0-facing,5.0);
    float strength=max(mix(f._PanelFresnel.x,f._PanelFresnel.y,edgeOn),0.0);
    float rim=sharpen(clamp(mix(f._PanelEdge.x,f._PanelEdge.y,edgeOn),0.0,1.0),f._PanelEdge.z,f._PanelEdge.w);
    vec3 light=behind*(strength*f._PanelCell.w*f._PanelFresnel.z)+f._PanelRim.rgb*(rim*f._PanelRim.w);
    glow=vec4(max(light,vec3(0))*mask.r,0);
}";
            return LocalPass(compiler,"Lustre/InsideEmission",vertex,fragment,null);
        }

        // Integrate a two-texel Gaussian over each pixel footprint with
        // Simpson's rule. At six decimals all 15 taps match Violet's
        // Gaussian. Its two axes each apply the same 0.9999 gain.
        static string BloomKernel()
        {
            var weights=new double[15];
            for (int i=0;i<weights.Length;i++)
                for (int j=0;j<=8;j++)
                {
                    double x=i-7.5+j/8.0;
                    int factor=j==0 || j==8 ? 1 : j%2==0 ? 2 : 4;
                    weights[i]+=factor*Math.Exp(-x*x/8);
                }
            double sum=weights.Sum();
            return string.Join(",",weights.Select(w=>(w/sum).ToString("F6",System.Globalization.CultureInfo.InvariantCulture)));
        }

        // bloom0-4: the Mega scene's glow (T9) and meter (T7); bloom5/bloom6: the decode / encode around the scene's linear
        // blending (Z-A blends its effects in linear light; PcMegaSequence.LinearBlend).
        internal const int LinearBlendPasses=7;

        // Keep the intermediate buffers linear. The scene itself uses display
        // space, so encode only after combining the two light contributions.
        byte[] Bloom(GlslCompiler compiler,int stage,string display,bool violet=false,bool grade=false)
        {
            localPass=true;
            localVectors=grade ? new[]{"_BloomProfile","_Meter","_SvLinearStage"} : new[]{"_BloomProfile","_Meter"};
            textures.Clear();
            textures.Add("_MainTex");
            if (stage==3) textures.Add("_LustreBloomLight");
            textures.Add("_LustreExposure");
            if (grade)
            {
                // Violet's tonemap samples the generated 32-cube at texel centres
                // after log encoding. The colour transfer still follows the lookup.
                textures.Add("_SvColorLut");
                dims["_SvColorLut"]=3;
                display=@"layout(set=0,binding=3) uniform sampler3D _SvColorLut;
vec3 displayLight(vec3 rgb) {
    vec3 logRgb=log2(max(rgb,vec3(0.0))/0.18+0.047996);
    vec3 index=clamp(logRgb*0.0734997839+0.386036009,0.0,1.0);
    return texture(_SvColorLut,(index*31.0+0.5)/32.0).rgb;
}
";
            }
            const string vertex=@"#version 460 core
layout(set=1,binding=1,std140) uniform LustrePanelView {
    mat4 unity_ObjectToWorld;
    mat4 unity_MatrixVP;
    vec4 _WorldSpaceCameraPos;
} g;
layout(location=0) in vec3 position;
layout(location=1) in vec2 texcoord;
layout(location=0) out vec2 uv;
void main(){
    gl_Position=g.unity_MatrixVP*g.unity_ObjectToWorld*vec4(position,1);
    gl_Position.y=-gl_Position.y;
    uv=texcoord;
}";
            string common=@"#version 460 core
layout(set=0,binding=0) uniform sampler2D _MainTex;
layout(set=1,binding=0,std140) uniform LustrePanelLight { vec4 _BloomProfile; vec4 _Meter;"+(grade ? " vec4 _SvLinearStage;" : "")+@" } f;
layout(set=0,binding=" + (stage==3 ? "2" : "1") + @") uniform sampler2D _LustreExposure;
float meterValue(){return texelFetch(_LustreExposure,ivec2(0),0).r;}
float gain(){
    if(f._Meter.w==0.0) return 1.0;
    float v=meterValue();
    if(v<f._Meter.x) return f._Meter.x/(v+0.001);
    return v>f._Meter.y ? f._Meter.y/v : 1.0;
}
layout(location=0) in vec2 uv;
layout(location=0) out vec4 color;
vec3 linearize(vec3 c){
    c=max(c,vec3(0));
    return mix(pow((c+0.055)/1.055,vec3(2.4)),c/12.92,lessThanEqual(c,vec3(0.04045)));
}
vec3 light(vec2 offset){
    // The source samples a linear scene. Decode the four neighbours
    // before interpolation so a small HDR spark survives downsampling.
    ivec2 extent=textureSize(_MainTex,0);
    vec2 sampleAt=(uv+offset)*vec2(extent)-0.5;
    ivec2 a=ivec2(floor(sampleAt));
    ivec2 b=clamp(a+ivec2(1),ivec2(0),extent-1);
    a=clamp(a,ivec2(0),extent-1);
    vec2 t=fract(sampleAt);
    vec3 lo=mix(linearize(texelFetch(_MainTex,a,0).rgb),
                linearize(texelFetch(_MainTex,ivec2(b.x,a.y),0).rgb),t.x);
    vec3 hi=mix(linearize(texelFetch(_MainTex,ivec2(a.x,b.y),0).rgb),
                linearize(texelFetch(_MainTex,b,0).rgb),t.x);
    return mix(lo,hi,t.y);
}
";
            string fragment=common+(stage switch {
                7 or 8=>ParticleTarget.ShieldTransfer(stage==8),
                // 5 and 6: the Mega scene's linear blending (PcMegaSequence.LinearBlend): the picture decoded before the
                // transparents of the camera that draws the scene's effects, and encoded again after them
                5=>@"void main(){
    vec4 scene=texture(_MainTex,uv);
    color=vec4(linearize(scene.rgb),scene.a);
}",
                6=>@"void main(){
    vec4 scene=texture(_MainTex,uv);
    vec3 rgb=max(scene.rgb,vec3(0));
    color=vec4(mix(1.055*pow(rgb,vec3(1.0/2.4))-0.055,12.92*rgb,lessThanEqual(rgb,vec3(0.0031308))),scene.a);
}",
                0=>@"void main(){
    vec2 d=1.0/vec2(textureSize(_MainTex,0));
    vec3 mean=(light(d)+light(-d)+light(vec2(d.x,-d.y))+light(vec2(-d.x,d.y)))*0.25;
    color=vec4(min(mean*gain(),vec3(f._BloomProfile.z)),1);
}",
                4=>@"void main(){
    vec3 average=(texture(_MainTex,vec2(0.4,0.75)).rgb+
                  texture(_MainTex,vec2(0.5,0.75)).rgb+
                  texture(_MainTex,vec2(0.6,0.75)).rgb)/3.0;
    float luma=dot(average,vec3(0.299,0.587,0.114))/max(gain(),1e-6);
    color=vec4(mix(meterValue(),clamp(luma,0.0,1.0),f._Meter.z));
}",
                3=>display+@"layout(set=0,binding=1) uniform sampler2D _LustreBloomLight;
void main(){
    vec4 scene=texture(_MainTex,uv);
"+(grade ? @"    // Composite 0x104 precedes radial 0x109/0x10a and tonemap 0x12c.
    // Stage 1 writes linear HDR. Stage 2 grades the filtered result.
    // With no filters, stage 0 combines both operations in one draw.
    vec3 rgb=scene.rgb;
    if(f._SvLinearStage.x!=2.0)
        rgb=linearize(rgb)*gain()+texture(_LustreBloomLight,uv).rgb;
    if(f._SvLinearStage.x==1.0){ color=vec4(rgb,scene.a); return; }
" : @"    vec3 rgb=linearize(scene.rgb)*gain()+texture(_LustreBloomLight,uv).rgb;
")+@"    rgb=displayLight(rgb);
    color=vec4(mix(1.055*pow(rgb,vec3(1.0/2.4))-0.055,12.92*rgb,lessThanEqual(rgb,vec3(0.0031308))),scene.a);
}",
                _=>@"void main(){
    vec2 d=" +(stage==1 ? "vec2(1,0)" : "vec2(0,1)")+@"/vec2(textureSize(_MainTex,0));
    d*=f._BloomProfile.w;
    vec3 sum=vec3(0);
    const float weights[15]=float[15]("+BloomKernel()+@");
    for(int i=-7;i<=7;i++)
        sum+=texture(_MainTex,uv+d*float(i)).rgb*weights[i+7];
    vec3 rgb=sum;
"+(violet ? "    rgb*=0.9999;\n" : stage==2 ? "    rgb/=1.0001;\n" : "")+(stage==2 ? @"
    float mask=clamp(dot(rgb,vec3(0.299,0.587,0.114))-f._BloomProfile.y,0.0,1.0);
    rgb*=mask*f._BloomProfile.x;
" : "")+@"    color=vec4(rgb,1);
}"
            });
            return LocalPass(compiler,stage is 7 or 8 ? "Lustre/Galar/Transfer"+stage : grade ? "Lustre/SvGrade" : "Lustre/BattleBloom"+stage,vertex,fragment,null,bloom:true);
        }

        // Composite the per-object rim against the lit skin, before the
        // translucent charge. Use the deformed normals and the current lens.
        byte[] Rim(GlslCompiler compiler,bool objectBlend=false,bool shield=false)
        {
            localPass=true;
            localVectors=shield ? new[]{"_RimLit","_RimShadow","_RimShape","_RimLight"} : objectBlend ? new[]{"_BlendLinear","_BlendDisplay"} : new[]{"_EdgeColor","_EdgeShape"};
            textures.Clear();
            const string vertex=@"#version 460 core
layout(set=1,binding=1,std140) uniform LustrePanelView {
    mat4 unity_ObjectToWorld;
    mat4 unity_MatrixVP;
    vec4 _WorldSpaceCameraPos;
} g;
layout(location=0) in vec3 position;
layout(location=1) in vec3 normal;
layout(location=0) out vec3 view;
layout(location=1) out vec3 surface;
void main(){
    vec4 p=g.unity_ObjectToWorld*vec4(position,1);
    view=g._WorldSpaceCameraPos.xyz-p.xyz;
    surface=transpose(inverse(mat3(g.unity_ObjectToWorld)))*normal;
    // A millimetre toward the camera, tested less-or-equal: the redrawn skin never loses the depth test to itself
    // (an over-range rim lights the whole body, where an equal test showed the unlit body through in speckles).
    p.xyz+=normalize(view)*0.001;
    gl_Position=g.unity_MatrixVP*p;
    gl_Position.y=-gl_Position.y;
}";
            const string fragment=@"#version 460 core
layout(set=1,binding=0,std140) uniform LustrePanelLight {
    vec4 _EdgeColor, _EdgeShape, _PcLinearTarget;
} f;
layout(location=0) in vec3 view;
layout(location=1) in vec3 surface;
layout(location=0) out vec4 color;
void main(){
    vec3 n=normalize(surface);
    float facing=clamp(dot(n,normalize(view)),0.00001,1.0);
    float edge=pow(min((1.0-facing)*abs(f._EdgeShape.y),1.0),f._EdgeShape.x);
    float weight=clamp(edge*mix(1.0,n.y*0.5+0.5,f._EdgeShape.z)*f._EdgeColor.a,0.0,1.0);
    vec3 rgb=max(vec3(0.0),f._EdgeColor.rgb*f._EdgeShape.w);
    // Premultiplied output (blend One, OneMinusSrcAlpha). y<0: Violet's deferred light pass (system/light), which mixes
    // the lit colour toward the over-range rim colour (colour x intensity) by the weight, so the body keeps (1-weight)
    // of its own light and the target clips per channel. y>0: a straight-alpha rim, as before.
    if (f._PcLinearTarget.x>0.5) { color=vec4(rgb*weight,weight); return; }
    vec3 lit=min(f._EdgeShape.y<0.0 ? rgb*weight : rgb,vec3(1.0));
    vec3 encoded=mix(1.055*pow(lit,vec3(1.0/2.4))-0.055,12.92*lit,lessThanEqual(lit,vec3(0.0031308)));
    color=vec4(f._EdgeShape.y<0.0 ? encoded : encoded*weight,weight);
}";
            // The final step in the Pokemon forward stages is a linear mix
            // after shading. Reuse the skin vertex and premultiplied blend,
            // with no Fresnel term or clamp on the authored HDR colour.
            if (objectBlend)
            {
                const string tint=@"#version 460 core
layout(set=1,binding=0,std140) uniform LustrePanelLight {
    vec4 _BlendLinear, _BlendDisplay, _PcLinearTarget;
} f;
layout(location=0) out vec4 color;
void main(){
    color=f._PcLinearTarget.x>0.5 ? f._BlendLinear : f._BlendDisplay;
}";
                return LocalPass(compiler,"Lustre/SvObjectBlend",vertex,tint,null,true,globals:new[]{ParticleTarget.LinearTarget});
            }
            // The rim term of Shield's own Pokemon programs (the fragment stage in each pm*.gfpak): a Fresnel edge on the vertex
            // normal, times the lit and the shadow colour mixed by the light twice over, added to the shaded surface. Their
            // light ramp is not read here; the plain N.L stands in for it, as in a material without one.
            if (shield)
            {
                const string light=@"#version 460 core
layout(set=1,binding=0,std140) uniform LustrePanelLight {
    vec4 _RimLit, _RimShadow, _RimShape, _RimLight, _PcLinearTarget;
} f;
layout(location=0) in vec3 view;
layout(location=1) in vec3 surface;
layout(location=0) out vec4 color;
void main(){
    vec3 n=normalize(surface);
    float edge=min(f._RimShape.y*pow(1.0-max(dot(n,normalize(view)),0.0),f._RimShape.x),1.0);
    vec3 side=mix(f._RimShadow.rgb,f._RimLit.rgb,clamp(dot(n,normalize(f._RimLight.xyz)),0.0,1.0));
    color=vec4(side*side*edge,0.0);
}";
                return LocalPass(compiler,"Lustre/Galar/Rim",vertex,light,null,true,globals:new[]{ParticleTarget.LinearTarget});
            }
            return LocalPass(compiler,"Lustre/CharacterRim",vertex,fragment,null,true,globals:new[]{ParticleTarget.LinearTarget});
        }

        byte[] Water(GlslCompiler compiler,string name,UltraWeather.WaterProgram water,bool linearTarget=false,bool trainerRing=false)
        {
            localPass=true;
            localVectors=new[]{"_Stage0","_Stage1","_Stage2","_Stage3","_Stage4","_Stage5","_Flow01","_Flow2"};
            textures.Clear();
            foreach (int i in water.Maps.Keys.OrderBy(unit=>unit)) textures.Add("_Water"+i);
            if (water.Reflection!=null) textures.Add("_Reflection");
            if (water.Reflection!=null && !water.SceneReflection)
            {
                const string skin=@"#version 460 core
layout(set=1,binding=1,std140) uniform LustrePanelView {
    mat4 unity_ObjectToWorld;
    mat4 unity_MatrixVP;
    vec4 _WorldSpaceCameraPos;
} g;
layout(location=0) in vec3 position;
layout(location=1) in vec3 normal;
layout(location=2) in vec2 map0;
layout(location=0) out vec4 primary;
layout(location=1) out vec2 uv0;
layout(location=2) out vec2 uv1;
layout(location=3) out vec2 uv2;
void main(){
    vec4 world=g.unity_ObjectToWorld*vec4(position,1);
    gl_Position=g.unity_MatrixVP*world;
    gl_Position.y=-gl_Position.y;
    vec3 n=normalize(mat3(g.unity_ObjectToWorld)*normal);
    primary=vec4(dot(n,normalize(g._WorldSpaceCameraPos.xyz-world.xyz)),n);
    uv0=map0; uv1=map0; uv2=map0;
}";
                return LocalPass(compiler,"Lustre/Prism/"+name,skin,ParticleTarget.WaterFragment(water),water);
            }
            const string vertex=@"#version 460 core
layout(set=1,binding=1,std140) uniform LustrePanelView {
    mat4 unity_ObjectToWorld;
    mat4 unity_MatrixVP;
    vec4 _WorldSpaceCameraPos;
} g;
layout(location=0) in vec3 position;
layout(location=1) in vec4 color;
layout(location=2) in vec2 map0;
layout(location=3) in vec2 map1;
layout(location=4) in vec2 map2;
layout(location=0) out vec4 primary;
layout(location=1) out vec2 uv0;
layout(location=2) out vec2 uv1;
layout(location=3) out vec2 uv2;
void main(){
    gl_Position=g.unity_MatrixVP*g.unity_ObjectToWorld*vec4(position,1);
    gl_Position.y=-gl_Position.y;
    primary=color;
    uv0=map0; uv1=map1; uv2=map2;
}";
            string source=water.DualTint ? vertex.Replace("vec2 map2","vec3 map2").Replace("vec2 uv2","vec3 uv2") : vertex;
            if (water.SceneReflection)
            {
                // The effect mesh still needs animated UVs and primary colour.
                // Pass the normal lookup independently of those channels.
                localVectors=localVectors.Append("_Light").ToArray();
                source=source.Replace("void main(){",@"layout(location=5) in vec3 normal;
layout(location=4) out vec4 facing;
void main(){
    vec3 n=normalize(mat3(g.unity_ObjectToWorld)*normal);
    vec3 world=(g.unity_ObjectToWorld*vec4(position,1)).xyz;
    facing=vec4(dot(n,normalize(g._WorldSpaceCameraPos.xyz-world)),n);");
            }
            if (trainerRing)
            {
                // Z-Power Ring: BattleChara instructions 60-62 and 161-166
                // produce the mode-2 sphere UV from the view normal. The
                // camera's projection scales cancel on normalizing its rows.
                if (!water.SceneReflection || !water.Maps.TryGetValue(1,out var rimMap) ||
                    rimMap.u!=1 || rimMap.v!=1 || rimMap.angle!=0 || rimMap.x!=0 || rimMap.y!=0)
                    throw new InvalidDataException("Unexpected Z-Power Ring rim mapping");
                source=source.Replace("uv1=map1;",@"
    mat3 rows=transpose(mat3(g.unity_MatrixVP));
    uv1=0.5+0.5*vec2(dot(n,normalize(rows[0])),dot(n,normalize(rows[1])));");
            }
            return LocalPass(compiler,"Lustre/Water/"+name,source,ParticleTarget.WaterFragment(water,linearTarget,linearSwitch:true),water,
                globals:new[]{ParticleTarget.LinearTarget});
        }

        // Standalone model effects use a TRSHA option table and a BNSH
        // without the emitter reflection dictionary. Translate the selected
        // forward, single-UV program, then rebind its original inputs.
        bool modelEffect, tangent, crystal,orbBlend,orbSolid;
        const string EnvironmentMap="_EffectEnvironment", DiffuseMap="_EffectDiffuse";
        static bool IsCube(string name)=>name is EnvironmentMap or DiffuseMap or "_LocalSpecularProbe";

        // The colour reads of a program (texture / textureLod / ... calls on one sampler), each wrapped in a function of the
        // vec4 it returns: the whole call, found by matching its parentheses.
        internal static string WrapSamples(string source,string sampler,string function)
        {
            var calls=new Regex(@"\b(texture|textureLod|textureGrad|textureOffset|textureLodOffset|textureGradOffset|texelFetch|texelFetchOffset)\s*\(\s*"+
                Regex.Escape(sampler)+@"\b");
            var output=new System.Text.StringBuilder();
            int at=0,count=0;
            for (var m=calls.Match(source);m.Success;m=calls.Match(source,at))
            {
                int open=source.IndexOf('(',m.Index),depth=0,end=open;
                for (;end<source.Length;end++)
                {
                    if (source[end]=='(') depth++;
                    else if (source[end]==')' && --depth==0) break;
                }
                if (end>=source.Length) throw new InvalidDataException("Unbalanced sample of "+sampler);
                output.Append(source,at,m.Index-at).Append(function).Append('(').Append(source,m.Index,end+1-m.Index).Append(')');
                at=end+1;
                count++;
            }
            if (count==0) throw new InvalidDataException("No sample of "+sampler);
            return output.Append(source,at,source.Length-at).ToString();
        }
        static string EffectSource(byte[] bank,int index,int stage,bool galar=false,bool orb=false,bool mask=false)
        {
            var source=BankStage(bank,index,stage,orb ? 8192 : 4096);
            // The forward banks include the Order Up SSS mask on unit 9 (texture word 0x1A).
            foreach (int unit in galar ? Enumerable.Range(0,8) : mask ? new[]{0,2,6,7,8,9,11,14,15,16,22,23,27,29} : orb ? new[]{0,1,2,4,5,6,7,8,9,11,13,14,16,22,23,27,29} : new[]{0,1,2,4,5,9,10,13,14,16,22,23,27,28,29})
                source.Textures.Add(new TextureSlot { Name="Effect"+unit, Index=unit,SamplerIndex=unit,
                    Dim=unit is 22 or 23 || mask && unit==8 ? 4 : unit is 16 or 29 ? 5 : 2, HandleBase=8 });
            return StageTranslator.Translate(source).Glsl;
        }

        // One stage of one variation of a BNSH program bank (no texture slots yet).
        static SwitchProgram BankStage(byte[] bank,int index,int stage,int limit)
        {
            int Word(int at)=>BitConverter.ToInt32(bank,at);
            int Ptr(int at)=>checked((int)BitConverter.ToUInt64(bank,at));
            if (bank.Length<136 || Word(28)!=bank.Length || index<0 || index>=Word(124) || Word(124)>limit)
                throw new InvalidDataException("Invalid model effect bank");
            int program=Ptr(checked(Ptr(128)+64*index+16));
            int record=Ptr(checked(program+8+stage*32));
            int control=Ptr(checked(record+8)), data=Ptr(checked(record+16));
            int size=Word(checked(record+24)), constants=Word(checked(control+0x700));
            if (Word(control)!=unchecked((int)0x98761234) || Word(data)!=0x12345678 ||
                Word(control+0x708)!=48 || Word(control+0x704)!=size || constants<128 || size<constants ||
                size>bank.Length-data || (size&7)!=0) throw new InvalidDataException("Invalid effect stage");
            return new SwitchProgram { Stage=stage,NativePixelCoordinates=true,
                Code=bank.AsSpan(data+48,size-48).ToArray(),C1=bank.AsSpan(data+constants,size-constants).ToArray() };
        }

        // Galar ships each prop material as two standalone stage banks.
        // Unity skins first. Feed the source vertex program one identity
        // joint, retaining its tangent frame, UVs and packed color handling.
        readonly List<(int Source,int Target)> propInputs=new();
        byte[] GalarEffect(GlslCompiler compiler,string name,byte[] vs,byte[] fs)
        {
            modelEffect=localPass=true;
            const string view="layout(set=1,binding=1,std140) uniform LustrePanelView {mat4 unity_ObjectToWorld;mat4 unity_MatrixVP;vec4 _WorldSpaceCameraPos;} g;\n";
            string Body(byte[] data,int stage)
            {
                string src=EffectSource(data,0,stage,true);
                int start=src.IndexOf("layout (location",StringComparison.Ordinal);
                if (start<0) throw new InvalidDataException("Missing Galar prop interface");
                return "const int undef=0;\n"+src.Substring(start).Replace("void main()","void original()");
            }
            var vertex=Body(vs,0);
            vertex=Regex.Replace(vertex,@"layout \(location = (\d+)\) in vec4 in_attr\d+;",m=>{
                int slot=int.Parse(m.Groups[1].Value);
                if (slot==11) return "const vec4 in_attr11=vec4(0);";
                if (slot==12) return "const vec4 in_attr12=vec4(1,0,0,0);";
                int channel=slot switch {0=>0,1=>1,2=>2,3=>4,4=>5,7=>3,_=>throw new InvalidDataException("Unknown prop vertex channel")};
                propInputs.Add((channel,13+slot));
                return m.Value;
            });
            vertex=Regex.Replace(vertex,@"float\(floatBitsToUint\(in_attr7\.(\w)\)\) \* 0\.00392156886","in_attr7.$1");
            vertex=Regex.Replace(vertex,@"vp_c4\.data\[([^\]]+)\]","mat4(1.0)[int($1)&3]");
            vertex=Regex.Replace(vertex,@"vp_c3\.data\[(\d+)\]",m=>{
                int row=int.Parse(m.Groups[1].Value);
                if (row<4 || row>11) throw new InvalidDataException("Unknown prop matrix");
                return (row<8 ? "g.unity_ObjectToWorld" : "(g.unity_MatrixVP*g.unity_ObjectToWorld)")+"["+(row%4)+"]";
            });
            var fragment=Body(fs,1);
            bool camera=fragment.Contains("fp_c3.data[19]");
            var fields=new SortedSet<string>{"_Display"};
            fragment=Regex.Replace(fragment,@"fp_c(\d+)\.data\[(\d+)\]",m=>{
                int block=int.Parse(m.Groups[1].Value),row=int.Parse(m.Groups[2].Value);
                if (camera && block==3 && row==19) return "g._WorldSpaceCameraPos";
                string key=(block-(camera ? 1 : 0)) switch {
                    2 when row is >=12 and <=14=>"_View",3=>"_Flags",4=>"_Scalar",5=>"_Color",6=>"_Direction",
                    _=>throw new InvalidDataException("Unknown Galar prop uniforms "+name+" "+m.Value)
                };
                key+=row;
                fields.Add(key);
                return "f."+key;
            });
            string samplers="";
            fragment=Regex.Replace(fragment,@"\bfp_t_tcb_([0-9A-F]+)\b",m=>{
                int unit=(Convert.ToInt32(m.Groups[1].Value,16)-8)/2;
                if ((uint)unit>=8) throw new InvalidDataException("Unknown prop texture");
                string key="_Map"+unit;
                if (!textures.Contains(key))
                {
                    samplers+="layout(set=0,binding="+textures.Count+") uniform sampler2D "+key+";\n";
                    textures.Add(key);
                }
                return key;
            });
            if (vertex.Contains(".data[") || fragment.Contains(".data[") || fragment.Contains("support_buffer."))
                throw new InvalidDataException("Unbound Galar prop input");
            // The additional outputs target the original game's outline
            // buffers. Keep those writes private in the forward color pass.
            fragment=Regex.Replace(fragment,@"layout \(location = [12]\) out vec4 (out_attr[12]);","vec4 $1;");
            localVectors=fields.ToArray();
            vertex="#version 460 core\n"+view+vertex+@"
void main(){
    original();
    gl_Position.y=-gl_Position.y;
    if(any(isnan(gl_Position))||any(isinf(gl_Position))) gl_Position=vec4(0,0,2,1);
}";
            fragment="#version 460 core\n"+view+"layout(set=1,binding=0,std140) uniform LustrePanelLight {vec4 "+
                string.Join(",",localVectors)+";} f;\n"+samplers+fragment+@"
void main(){
    original();
    if(any(isnan(out_attr0))||any(isinf(out_attr0))||out_attr0.a<=0.0) discard;
    if(f._Display.x>0.5){
        vec3 c=max(out_attr0.rgb,vec3(0));
        out_attr0.rgb=mix(c*12.92,1.055*pow(c,vec3(1.0/2.4))-0.055,greaterThan(c,vec3(0.0031308)));
    }
}";
            return LocalPass(compiler,"Lustre/Galar/"+name,vertex,fragment,null);
        }

        // Translate the crystal surface directly from the locally supplied
        // material program. Its two light arrays use a per-instance selector.
        // URP provides a single main light and probe per renderer. Specialize
        // that selector to the bound pair before translating indirect reads.
        // The three inputs held at fixed values, named from the program (Violet's jewel bank, variations 100 / 104):
        // - 7_33: .y is that selector, the draw's light group n (int(y) << 4 bytes): the indirect reads are c4[1 + n] (light
        //   radiance) and c4[27 + n] (probe gain). 0 = the first group, which jewelLight binds.
        // - 10_12: the object's ObjectBlendColor, the program's last step out.rgb = mix(lit, .rgb, .a) after fog, as in
        //   Violet's sss / standard Pokemon programs (TrinityTimeline.ObjectBlendOverlay). This port draws that tint as one
        //   shell over the whole body, crystal included (PcBattleModel's silhouette), so here it stays 0 (no double tint).
        // - 4_25: the scene fog's amount (.x), height-colour weight (.y) and sun-scatter power (.z) over the c3 164-170 fog
        //   colours and ranges. BDSP's own character shader has no fog, so the crystal on a body gets
        //   none either: 0, with the ranges kept valid (PcTeraCrown).
        // The jewel material's scalars (TeraMedia.Shell.Scalars: IndexOfRefraction, Thickness, FresnelAlpha*, ...) are not
        // inputs: the variation is compiled with them as constants (1 / 1.333, 0.4, 0.3 + 0.5 * f^5, NormalHeight 1.3, ...),
        // the same for all 19 typed materials. Only the colour vectors come through block 8.
        // Reversed Z: clip Z over W is the near plane over the distance.
        const string ShellNearer="1.00002";
        byte[] Crystal(GlslCompiler compiler,byte[] bank,int index)
        {
            crystal=modelEffect=localPass=tangent=true;
            string vertex=EffectSource(bank,index,0);
            string fragment=EffectSource(bank,index,1);
            var inputs=new Dictionary<string,string> {
                ["5_19"]="g._WorldSpaceCameraPos", ["10_9"]="f._Opacity", ["10_12"]="f._Blend",
                ["3_3"]="f._TimeSeconds", ["3_117"]="f._ProbeOrientation",
                ["4_0"]="f._LightDirection", ["4_25"]="f._Fog", ["4_26"]="f._Ambient",
                ["4_41"]="f._DiffuseGain", ["4_42"]="f._SpecularGain",
                ["7_33"]="vec4(0)", ["8_1"]="f._BaseUV", ["8_19"]="f._EmissionColor",
                ["8_57"]="f._EmissionFresnelColor", ["8_58"]="f._FresnelUVSpeed", ["8_85"]="f._NormalUV"
            };
            for(int i=164;i<=170;i++) inputs["3_"+i]="f._Fog"+i;
            for(int i=0;i<4;i++)
            {
                inputs["5_"+i]="g.unity_MatrixVP["+i+"]";
                inputs["10_"+i]="g.unity_ObjectToWorld["+i+"]";
            }
            localVectors=inputs.Values.Where(x=>x.StartsWith("f.",StringComparison.Ordinal)).Select(x=>x.Substring(2))
                .Concat(new[]{"_LightRadiance","_ProbeGain","_Display"}).ToArray();
            const string common="#version 460 core\nlayout(set=1,binding=1,std140) uniform LustrePanelView {mat4 unity_ObjectToWorld;mat4 unity_MatrixVP;vec4 _WorldSpaceCameraPos;} g;\n";
            string Body(string source)
            {
                string body=source.Substring(source.IndexOf("layout (location",StringComparison.Ordinal));
                body=Regex.Replace(body,@"[vf]p_c(\d+)\.data\[(\d+)\]",m=>inputs[m.Groups[1].Value+"_"+m.Groups[2].Value]);
                int reads=0;
                body=Regex.Replace(body,@"fp_c4\.data\[(int\((?:uint\(temp_\d+\)|temp_\d+) >> 2\))\]",m=>{
                    reads++;
                    return "jewelLight("+m.Groups[1].Value+")";
                });
                if (reads!=(source.Contains("fp_c4.") ? 6 : 0) || body.Contains(".data[") || body.Contains("support_buffer."))
                    throw new InvalidDataException("Unmapped jewel block");
                return (source.Contains("const int undef = 0;") ? "const int undef = 0;\n" : "")+body;
            }
            string samplers="";
            foreach (var (id,name) in new[]{("8","_BaseMap"),("C","_NormalMap"),("12","_EmissionColorMap"),
                ("22","_EmissionNormalMap"),("24","_FresnelNoiseMap"),("34",DiffuseMap),("36",EnvironmentMap),("40","_CrystalBackdrop")})
            {
                if (!fragment.Contains("fp_t_tcb_"+id+";")) throw new InvalidDataException("Incomplete crystal sampler set");
                fragment=Regex.Replace(fragment,@"\bfp_t_tcb_"+id+@"\b",name);
                string kind=IsCube(name) ? "samplerCube" : "sampler2D";
                samplers+=$"layout(set=0,binding={textures.Count}) uniform {kind} {name};\n";
                textures.Add(name);
            }
            // The battle renders in Gamma space: the colour maps and the refraction backdrop (a copy of the display-encoded
            // picture) are read as stored, sRGB. Decode those inputs even during linear blending.
            // Only the output transfer changes when the effects camera is drawing in linear light.
            foreach (string colour in new[]{"_BaseMap","_EmissionColorMap","_CrystalBackdrop"})
                fragment=WrapSamples(fragment,colour,"displayToLinear");
            // The crystal draws over a body of the same vertices, tested less-or-equal. Violet's two programs place them with
            // the same arithmetic. BDSP's body shader does not: the last bit differed, and in a close shot the skin showed
            // through in hatched patches. The shell stands nearer by 1/50000 of its distance, as the error grows: a
            // millionth is enough on Blastoise.
            vertex=common+Body(vertex).Replace("void main()","void sourceVertex()")+
                "\nvoid main(){sourceVertex();gl_Position.y=-gl_Position.y;gl_Position.z*="+ShellNearer+";if(any(isnan(gl_Position))||any(isinf(gl_Position)))gl_Position=vec4(0,0,2,1);}\n";
            fragment=common+"layout(set=1,binding=0,std140) uniform LustrePanelLight { vec4 "+
                string.Join(",",localVectors)+", _PcLinearTarget; } f;\n"+samplers+
                "vec4 jewelLight(int i){return i==1 ? f._LightRadiance : i==27 ? f._ProbeGain : vec4(0);}\n"+
                "vec4 displayToLinear(vec4 c){if(f._Display.x<=0.5) return c;vec3 e=max(c.rgb,vec3(0));"+
                "return vec4(mix(e/12.92,pow((e+0.055)/1.055,vec3(2.4)),greaterThan(e,vec3(0.04045))),c.a);}\n"+
                Body(fragment).Replace("void main()","void sourceFragment()")+@"
                void main(){
                    sourceFragment();
                    if(any(isnan(out_attr0))||any(isinf(out_attr0))) discard;
                    if(f._Display.x>0.5 && f._PcLinearTarget.x<=0.5){
                        vec3 c=max(out_attr0.rgb,vec3(0));
                        out_attr0.rgb=mix(c*12.92,1.055*pow(c,vec3(1.0/2.4))-0.055,greaterThan(c,vec3(0.0031308)));
                    }
                }";
            return LocalPass(compiler,"Lustre/Crystal/"+index,vertex,fragment,null,globals:new[]{ParticleTarget.LinearTarget});
        }

        // Rebind the three native passes of the trainer orb. All use the
        // same forward lighting layout but the two jewel samplers have a
        // different purpose from the detail slots on the opaque surface.
        byte[] Orb(GlslCompiler compiler,byte[] bank,int index,string technique,bool mask=false,bool fish=false)
        {
            modelEffect=localPass=true;
            string vertex=EffectSource(bank,index,0,orb:true,mask:mask);
            string fragment=EffectSource(bank,index,1,orb:true,mask:mask);
            bool jewel=technique=="character_jewel";
            orbBlend=!mask && !fish && technique!="standard";
            orderUpCoat=fish && technique=="eye_clear_coat";
            tangent=vertex.Contains("in_attr3");
            orbSolid=!tangent;
            // As for move props, select the no-atlas path. This excludes
            // all reads from absent cascades, including dynamic matrices.
            int sample=fragment.IndexOf("texture(fp_t_tcb_3E",StringComparison.Ordinal);
            if (!fish || technique!="sss")
            {
                if (sample<0) throw new InvalidDataException("Unknown orb shadow lookup");
                int start=fragment.LastIndexOf("    if (",sample,StringComparison.Ordinal);
                int end=fragment.IndexOf("\n    }",sample,StringComparison.Ordinal);
                if (start<0 || end<0 || !fragment.Substring(start,end-start).Contains("fp_c6.data["))
                    throw new InvalidDataException("Unknown orb shadow block");
                fragment=fragment.Remove(start,end+6-start);
            }
            var slots=new Dictionary<string,string> {
                ["8"]="_BaseMap",["A"]="_MetallicMap",["C"]="_NormalMap",["10"]="_RoughnessMap",
                ["12"]="_EmissionColorMap",["14"]="_AOMap",["16"]="_LayerMaskMap",
                ["18"]="_JewelMaskMap",["1E"]="_NormalMap1",["22"]=jewel ? "_EmissionNormalMap" : "_DetailMaskMap",
                ["24"]="_RoughnessMap1",["34"]=DiffuseMap,["36"]=EnvironmentMap
            };
            var inputs=new Dictionary<string,string> {
                ["5_19"]="g._WorldSpaceCameraPos",["10_9"]="vec4(1.0,0.0,0.0,0.0)",
                ["10_11"]="vec4(intBitsToFloat(3))",["10_12"]="vec4(0)",
                ["4_0"]="f._LightDirection",["4_25"]="vec4(0)",["4_26"]="f._Ambient",
                ["4_40"]="vec4(1)",["4_41"]="vec4(1)",["4_42"]="vec4(1)",["4_45"]="vec4(0)",
                ["7_1"]="f._Surface",["7_3"]="f._JewelMetal",["7_4"]="f._Normal",
                ["7_5"]="f._Roughness",["7_7"]="f._JewelRoughness",["7_8"]="f._Emission",
                ["7_9"]="f._EmissionLayers",["7_10"]="f._LayerMasks",["7_25"]="f._Fresnel",
                ["7_31"]="f._JewelFresnel",["7_33"]="vec4(0)",["7_41"]="vec4(0)",
                ["7_50"]="vec4(0)",["7_55"]="f._JewelMask",["7_56"]="f._JewelPulse",["7_67"]="vec4(0)",
                ["8_1"]="f._BaseUV",["8_5"]="f._DetailUV",["8_9"]="f._Tint",
                ["8_14"]="f._JewelColor",["8_19"]="f._Glow",["8_25"]="f._JewelEmission",["8_85"]="f._EmissionUV"
            };
            for (int i=164;i<=170;i++) inputs["3_"+i]=i is 168 or 169 ? "vec4(0,1,0,1)" : "vec4(0)";
            for (int i=0;i<4;i++)
            {
                inputs["8_"+(10+i)]="f._Layer"+(i+1);
                inputs["5_"+i]="g.unity_MatrixVP["+i+"]";
                inputs["10_"+i]="g.unity_ObjectToWorld["+i+"]";
            }
            bool displacement=mask && technique=="standard";
            if (fish) OrderUpBindings(slots,inputs,technique,fragment);
            if (mask)
            {
                // The crystal mask uses two UV streams. Only the Standard
                // feelers read signed vertex colours and vertex displacement.
                foreach (var (slot,channel) in new[]{(0,0),(1,1),(3,2),(4,3),(5,4),(7,5)})
                    if (vertex.Contains("in vec4 in_attr"+slot+";")) propInputs.Add((channel,13+slot));
                slots["18"]="_LocalSpecularProbe";
                slots["1A"]="_BaseColorMap1";
                slots["26"]="_FresnelMaskMap";
                inputs["7_2"]="f._MetalLayers";
                inputs["7_6"]="f._RoughLayers";
                inputs["7_10"]="f._LayerMasks";
                inputs["7_17"]="f._UVIndex0";
                inputs["7_18"]="f._UVIndex1";
                inputs["7_22"]="f._Displacement";
                inputs["7_41"]="f._UVIndexAO";
                inputs["7_50"]="f._FresnelAngle";
                inputs["7_61"]="f._FresnelPower";
                inputs["7_63"]="f._Saturation";
                inputs["7_64"]="f._LocalSpecular";
                inputs["8_2"]="f._BaseUV1";
                inputs["8_4"]="f._DisplacementUV";
                inputs["8_105"]="f._NormalOffset";
                for (int i=0;i<4;i++) inputs["8_"+(20+i)]="f._Glow"+(i+1);
                // No dynamic field-volume table is bound in a BDSP arena.
                int volume=fragment.IndexOf("    if (0.0 < fp_c7.data[57].y)",StringComparison.Ordinal);
                if (volume>=0)
                {
                    int finish=fragment.IndexOf("\n    }",volume,StringComparison.Ordinal);
                    if (finish<0 || !fragment.Substring(volume,finish-volume).Contains("fp_c3.data[int("))
                        throw new InvalidDataException("Unexpected mask light volume");
                    fragment=fragment.Remove(volume,finish+6-volume);
                }
            }
            localVectors=inputs.Values.Where(x=>x.StartsWith("f.",StringComparison.Ordinal)).Select(x=>x.Substring(2))
                .Concat(new[]{"_LightRadiance","_ProbeGain"}).ToArray();
            const string common="#version 460 core\nlayout(set=1,binding=1,std140) uniform LustrePanelView {mat4 unity_ObjectToWorld;mat4 unity_MatrixVP;vec4 _WorldSpaceCameraPos;} g;\n";
            string Rewrite(string src)
            {
                string body=src.Substring(src.IndexOf("layout (location",StringComparison.Ordinal));
                int helper=body.IndexOf("int TextureSizeUnscale(",StringComparison.Ordinal);
                if (helper>=0) body=body.Remove(helper,body.IndexOf("void main()",StringComparison.Ordinal)-helper);
                body=Regex.Replace(body,@"[vf]p_c(\d+)\.data\[(\d+)\]",m=>inputs[m.Groups[1].Value+"_"+m.Groups[2].Value]);
                body=Regex.Replace(body,@"fp_c4\.data\[(int\((?:uint\(temp_\d+\)|temp_\d+) >> 2\))\]",m=>"orbLight("+m.Groups[1].Value+")");
                if (body.Contains(".data[") || body.Contains("support_buffer.") || body.Contains("fp_t_tcb_"))
                    throw new InvalidDataException("Unmapped orb input");
                return (src.Contains("const int undef = 0;") ? "const int undef = 0;\n" : "")+body;
            }
            string samplers="";
            foreach (var (id,name) in slots)
            {
                if (!fragment.Contains("fp_t_tcb_"+id+";")) continue;
                fragment=Regex.Replace(fragment,@"\bfp_t_tcb_"+id+@"\b",name);
                string kind=IsCube(name) ? "samplerCube" : "sampler2D";
                samplers+=$"layout(set=0,binding={textures.Count}) uniform {kind} {name};\n";
                textures.Add(name);
            }
            string vertexResources="";
            if (displacement)
            {
                vertexResources="layout(set=1,binding=0,std140) uniform LustrePanelLight { vec4 "+
                    string.Join(",",localVectors)+", _PcLinearTarget; } f;\n"+
                    $"layout(set=0,binding={textures.Count}) uniform sampler2D _DisplacementMap;\n";
                vertex=vertex.Replace("vp_t_tcb_24","_DisplacementMap");
                textures.Add("_DisplacementMap");
            }
            vertex=common+vertexResources+Rewrite(vertex).Replace("void main()","void sourceVertex()")+
                "\nvoid main(){sourceVertex();gl_Position.y=-gl_Position.y;if(any(isnan(gl_Position))||any(isinf(gl_Position)))gl_Position=vec4(0,0,2,1);}\n";
            fragment=common+"layout(set=1,binding=0,std140) uniform LustrePanelLight { vec4 "+
                string.Join(",",localVectors)+", _PcLinearTarget; } f;\n"+samplers+
                "vec4 orbLight(int i){return i==1 ? f._LightRadiance : i==27 ? f._ProbeGain : i==17||i==9 ? vec4(0,1,0,1) : vec4(0);}\n"+
                Rewrite(fragment).Replace("void main()","void sourceFragment()")+@"
                void main(){
                    sourceFragment();
                    if(any(isnan(out_attr0))||any(isinf(out_attr0))) discard;
                    if(f._Ambient.w>0.5 && f._PcLinearTarget.x<=0.5){
                        vec3 c=max(out_attr0.rgb,vec3(0));
                        out_attr0.rgb=mix(c*12.92,1.055*pow(c,vec3(1.0/2.4))-0.055,greaterThan(c,vec3(0.0031308)));
                    }
                }";
            return LocalPass(compiler,(fish ? "Lustre/OrderUp/" : "Lustre/Orb/")+technique+"_"+index,vertex,fragment,null,globals:new[]{ParticleTarget.LinearTarget});
        }

        byte[] ModelEffect(GlslCompiler compiler,byte[] bank,int index)
        {
            modelEffect=localPass=true;
            string vertex=EffectSource(bank,index,0);
            string fragment=EffectSource(bank,index,1);
            tangent=vertex.Contains("in_attr3");
            // The host has no Titan cascades. Specialize the shader's own
            // no-atlas path (shadow mode 3), removing all unreachable guest
            // texture reads and dynamic light matrix indexing before upload.
            if (fragment.Contains("fp_t_tcb_3E"))
            {
                int sample=fragment.IndexOf("texture(fp_t_tcb_3E",StringComparison.Ordinal);
                if (sample<0) throw new InvalidDataException("Unknown shadow lookup");
                int start=fragment.LastIndexOf("    if (",sample,StringComparison.Ordinal);
                int end=fragment.IndexOf("\n    }",sample,StringComparison.Ordinal);
                if (start<0 || end<0 || !fragment.Substring(start,end-start).Contains("fp_c6.data["))
                    throw new InvalidDataException("Unknown model shadow block");
                fragment=fragment.Remove(start,end+6-start);
            }
            var inputs=new Dictionary<string,string> {
                ["5_19"]="g._WorldSpaceCameraPos", ["3_228"]="vec4(0,0,1,0)",
                ["10_11"]="vec4(0)", ["10_12"]="vec4(0)", ["7_50"]="vec4(0)", ["7_62"]="vec4(0)",
                ["4_0"]="f._LightDirection", ["4_1"]="f._LightRadiance",
                ["4_26"]="f._Ambient", ["4_27"]="vec4(1)", ["4_40"]="vec4(1)",
                ["4_41"]="vec4(1)", ["4_42"]="vec4(1)",
                ["7_23"]="f._Flow", ["7_50"]="vec4(0)", ["8_5"]="f._FlowUV",
                ["7_1"]="f._Surface", ["7_4"]="f._Normal", ["7_5"]="f._Roughness",
                ["7_8"]="f._Emission", ["7_24"]="f._Edge", ["7_25"]="f._Fresnel",
                ["8_9"]="f._Tint", ["8_10"]="f._Layer", ["8_19"]="f._Glow",
                ["8_50"]="f._EdgeColor", ["8_51"]="f._Rim"
            };
            // Both source props use the default texture operations. UV
            // transforms have already been applied by TrinityModel.
            for (int i=16;i<=22;i++) inputs["7_"+i]="vec4(0)";
            for (int i=1;i<=3;i++) inputs["8_"+i]="vec4(1,1,0,0)";
            for (int i=0;i<4;i++)
            {
                inputs["5_"+i]="g.unity_MatrixVP["+i+"]";
                inputs["10_"+i]="g.unity_ObjectToWorld["+i+"]";
            }
            localVectors=inputs.Values.Where(x=>x.StartsWith("f.",StringComparison.Ordinal)).Select(x=>x.Substring(2)).ToArray();
            string common="layout(set=1,binding=1,std140) uniform LustrePanelView { mat4 unity_ObjectToWorld; mat4 unity_MatrixVP; vec4 _WorldSpaceCameraPos; } g;\n";
            string Rewrite(string src)
            {
                string body=src.Substring(src.IndexOf("layout (location",StringComparison.Ordinal));
                body=Regex.Replace(body,@"[vf]p_c(\d+)\.data\[(\d+)\]",m=>inputs[m.Groups[1].Value+"_"+m.Groups[2].Value]);
                if (body.Contains(".data[") || body.Contains("support_buffer.")) throw new InvalidDataException("Unmapped effect block");
                return (src.Contains("const int undef = 0;") ? "const int undef = 0;\n" : "")+body;
            }
            string samplers="";
            foreach (var (id,name) in new[]{("8","_BaseMap"),("1A","_Layer1"),("1C","_Layer2"),("C","_NormalMap"),
                ("A","_MetallicMap"),("10","_RoughnessMap"),("12","_EmissionColorMap"),("22","_FlowMap"),("36",EnvironmentMap),("34",DiffuseMap)})
            {
                if (!fragment.Contains("fp_t_tcb_"+id+";")) continue;
                fragment=Regex.Replace(fragment,@"\bfp_t_tcb_"+id+@"\b",name);
                if (textures.Contains(name)) continue;
                string sampler=IsCube(name) ? "samplerCube" : "sampler2D";
                samplers+=$"layout(set=0,binding={textures.Count}) uniform {sampler} {name};\n";
                textures.Add(name);
            }
            // The archive stores scene-referred radiance, not display RGB.
            // Match the probe's mean diffuse response (irradiance / pi) to
            // the arena's ambient light, preserving directional reflections.
            if (textures.Contains(DiffuseMap))
            {
                samplers+=@"vec4 probeGain(){
                    vec3 sum=vec3(0);
                    for(int i=0;i<3;i++){
                        vec3 axis=i==0 ? vec3(1,0,0) : i==1 ? vec3(0,1,0) : vec3(0,0,1);
                        sum+=textureLod(_EffectDiffuse,axis,0.0).rgb+textureLod(_EffectDiffuse,-axis,0.0).rgb;
                    }
                    return vec4(f._Ambient.rgb*(6.0*3.14159265)/max(sum,vec3(0.0001)),1.0);
                }
";
                inputs["4_26"]="probeGain()";
            }
            vertex="#version 460 core\n"+common+Rewrite(vertex).Replace("void main()","void sourceVertex()")+
                "\nvoid main(){sourceVertex();gl_Position.y=-gl_Position.y;if(any(isnan(gl_Position))||any(isinf(gl_Position)))gl_Position=vec4(0,0,2,1);}\n";
            fragment="#version 460 core\n"+common+"layout(set=1,binding=0,std140) uniform LustrePanelLight { vec4 "+
                string.Join(",",localVectors)+", _PcLinearTarget; } f;\n"+samplers+Rewrite(fragment).Replace("void main()","void sourceFragment()")+
                // The source pass writes linear RGB. In a gamma player the
                // attachment does not apply the sRGB transfer function.
                @"void main(){
                    sourceFragment();
                    if(f._Ambient.w>0.5 && f._PcLinearTarget.x<=0.5){
                        vec3 c=max(out_attr0.rgb,vec3(0));
                        out_attr0.rgb=mix(c*12.92,1.055*pow(c,vec3(1.0/2.4))-0.055,greaterThan(c,vec3(0.0031308)));
                    }
                }";
            return LocalPass(compiler,"Lustre/Effect/"+index,vertex,fragment,null,globals:new[]{ParticleTarget.LinearTarget});
        }

        // globals: block members after the material vectors that no material property sets (Unity fills them from global values).
        byte[] LocalPass(GlslCompiler compiler,string name,string vertex,string fragment,UltraWeather.WaterProgram water,bool rim=false,bool bloom=false,bool emission=false,
            string[] globals=null)
        {
            var p=new Unity7Parameters();
            var vb=new ParameterBuffer { Name="LustrePanelView",ByteSize=144 };
            ParameterVariable Field(string key,uint offset)=>new ParameterVariable {
                Name=key,Offset=offset,Shape=ParticleTarget.LocalFieldDimension(key)
            };
            vb.Matrices.Add(Field("unity_ObjectToWorld",0));
            vb.Matrices.Add(Field("unity_MatrixVP",64));
            vb.Vectors.Add(Field("_WorldSpaceCameraPos",128));
            var fields=localVectors.Concat(globals ?? Array.Empty<string>()).ToArray();
            var pb=new ParameterBuffer { Name=water==null ? "LustrePanelLight" : "LustreWater",ByteSize=(uint)fields.Length*16 };
            for(int i=0;i<fields.Length;i++) pb.Vectors.Add(Field(fields[i],(uint)i*16));
            p.ConstantBuffers.Add(pb);
            p.ConstantBuffers.Add(vb);
            p.ConstantBindings.Add(new ParameterConstantBinding { Name=pb.Name,Binding=new ResourceBinding { Encoded=glareVertexConstants || textures.Contains("_DisplacementMap") ? 0x00010301u : 0x00010201u,Slot=0 } });
            p.ConstantBindings.Add(new ParameterConstantBinding { Name=vb.Name,Binding=new ResourceBinding { Encoded=modelEffect ? 0x00010301u : 0x00010101u,Slot=1 } });
            for(int i=0;i<textures.Count;i++)
                p.Textures.Add(new ParameterTexture { Name=textures[i],Flags=textures[i]=="_SvColorLut" ? 6u : IsCube(textures[i]) ? 8u : 4u,
                    Binding=new ResourceBinding { Encoded=textures[i]=="_DisplacementMap" ? 0x30010100u : 0x30010200u,Slot=(uint)i },
                    SamplerBinding=new ResourceBinding { Encoded=0x90000000u,Slot=uint.MaxValue } });
            if (modelEffect)
            {
                if (propInputs.Count!=0)
                {
                    int mask=propInputs.Aggregate(0,(bits,pair)=>bits | (1<<pair.Source));
                    var prop=ProgramBuilder.Assemble(compiler,name,vertex,fragment,p.Write(),propInputs,mask,Array.Empty<string>());
                    return name.StartsWith("Lustre/Orb/",StringComparison.Ordinal) ? Pack(name,prop,1,0,4,1,2) : Pack(name,prop,5,10,4,1,2);
                }
                var attributes=orbSolid ? new[]{(0,13),(1,14)} : tangent ? new[]{(0,13),(1,14),(2,16),(4,18)} : new[]{(0,13),(1,14),(4,18)};
                var model=ProgramBuilder.Assemble(compiler,name,vertex,fragment,p.Write(),attributes,
                    orbSolid ? (byte)3 : tangent ? (byte)0x17 : (byte)0x13,Array.Empty<string>());
                if (orderUpCoat) return Pack(name,model,1,10,4,0,2);
                if (orbBlend) return Pack(name,model,5,10,4,0,2);
                return Pack(name,model,1,0,4,crystal ? 0 : 1,2);
            }
            if (bloom || emission)
            {
                var setup=ProgramBuilder.Assemble(compiler,name,vertex,fragment,p.Write(),
                    new[]{(0,13),(4,14)},0x11,Array.Empty<string>());
                return emission ? Pack(name,setup,1,1,4,0,2) : Pack(name,setup,1,0,8,0,0);
            }
            if (rim)
            {
                var edge=ProgramBuilder.Assemble(compiler,name,vertex,fragment,p.Write(),
                    new[]{(0,13),(1,14)},3,Array.Empty<string>());
                return Pack(name,edge,1,10,4,0,2);
            }
            if (water!=null)
            {
                var pass=ProgramBuilder.Assemble(compiler,name,vertex,fragment,p.Write(),
                    water.SceneReflection ? new[]{(0,13),(3,14),(4,15),(5,16),(6,17),(1,18)} :
                    water.Reflection!=null ? new[]{(0,13),(1,14),(4,15)} : new[]{(0,13),(3,14),(4,15),(5,16),(6,17)},
                    water.SceneReflection ? (byte)0x7b : water.Reflection!=null ? (byte)0x13 : (byte)0x79,Array.Empty<string>());
                (int src,int dst)=water.BlendFactors;
                return Pack(name,pass,src,dst,(water.Depth&1)==0 ? 8 : 4,(water.Depth>>12)&1,water.Cull,(water.Blend&255)==2 ? 2 : 0);
            }
            var program=ProgramBuilder.Assemble(compiler,name,vertex,fragment,p.Write(),
                new[]{(0,13),(1,14),(4,15),(5,16)},0x33,Array.Empty<string>());
            return Pack(name,program,1,1,4,0,2);
        }

        static void PrepareBundle(string template,string directory,bool panels,string moveBundle=null)
        {
            bool water=!panels && File.Exists(Path.Combine(directory,"bond.bin"));
            string model=Path.Combine(directory,"pm0800_03_00.lmodel");
            bool prism=!panels && File.Exists(model);
            string output=Path.Combine(directory,prism ? "prism.bundle" : panels ? "panel.bundle" : water ? "water.bundle" : "particles.bundle");
            // Leave an incomplete report if a malformed bank aborts before
            // Coverage can count individual programs.
            TrinityPresentation.BeginShaderBundle(output);
            GpuProgramIds.UseFor(directory);
            // Use just the local bundle's AssetBundle schema and engine version.
            var entry=UnityFs.Read(File.ReadAllBytes(template)).Entries.First(e=>!e.IsStream);
            var layout=SerializedFile.Read(entry.Data,entry.Name);
            var bundleType=layout.Types.First(t=>t.ClassId==142);
            var file=new SerializedFile {
                Version=layout.Version, UnityVersion=layout.UnityVersion, HasTypeTree=true,
                TargetPlatform=ShaderTarget.Metal ? 2 : Environment.OSVersion.Platform==PlatformID.Win32NT ? 19 : 24
            };
            file.Types.Add(bundleType);
            file.Types.Add(new SerializedType { ClassId=48, Tree=Unity7ShaderWriter.Tree, OldTypeHash=Unity7ShaderWriter.TypeHash });
            var container=new List<object>();
            var preload=new List<object>();
            var writer=new ParticleShaderWriter { move=moveBundle!=null,moveGrab=moveBundle!=null,violet=SvBloom.Applies(moveBundle) };
            using var compiler=new GlslCompiler();
            var coverage=new Coverage();
            void Add(string name,Func<byte[]> build,bool authored=false)
            {
                if (authored) coverage.Authored.Add(name);
                byte[] shader;
                try { shader=build(); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    coverage.Failed(name,ex.Message);
                    return;
                }
                coverage.Converted(name);
                long id=preload.Count+2;
                file.Add(new SerializedObject { PathId=id, TypeIndex=1, Data=shader });
                var ptr=new Row { ["m_FileID"]=0, ["m_PathID"]=id };
                container.Add(new object[]{name,new Row { ["preloadIndex"]=preload.Count, ["preloadSize"]=1, ["asset"]=ptr }});
                preload.Add(ptr);
            }
            if (prism)
            {
                using var stream=File.OpenRead(model);
                var parsed=new TrinityBattleModel(stream,false,0);
                foreach (var pair in parsed.Model.Prism)
                {
                    string prismName="prism_"+pair.Value.Index;
                    Add(prismName,()=>writer.Water(compiler,prismName,pair.Value));
                }
            }
            else if (water)
            {
                bool burst=File.Exists(Path.Combine(directory,"burst.bin"));
                // Physical and special attacks of each type share a cut. Compile
                // each source program once, including the trainer and scenery.
                string archivePath=Path.Combine(directory,"zscenes.bin");
                using var stream=burst && File.Exists(archivePath) ? new BinaryReader(File.OpenRead(archivePath)) : null;
                var spritesZ=new Dictionary<int,UltraEffects.ZScene>();
                var modelsZ=new Dictionary<int,UltraEffects.ZScene>();
                if (stream!=null)
                    foreach (var (move,variant) in UltraEffects.PlayableZCuts())
                    {
                        stream.BaseStream.Position=0;
                        var pair=new UltraEffects.ZScene(stream,move,variant);
                        foreach (var cue in new UltraEffects.ZTimeline(pair.Trainer,pair.Attack).Events)
                        {
                            if (cue.Code is 50 or 134) spritesZ.TryAdd(cue.Args[0],pair);
                            if (cue.Code is 69 or 133) modelsZ.TryAdd(cue.Args[0],pair);
                        }
                    }
                for (int player=0;player<2;player++)
                {
                    string ringPath=Path.Combine(directory,"zring"+player+".bin");
                    if (!File.Exists(ringPath)) continue;
                    var ring=UltraWeather.WaterPrograms(File.ReadAllBytes(ringPath),true).Values.Single();
                    string name="zring_"+player;
                    Add(name,()=>writer.Water(compiler,name,ring,linearTarget:true,trainerRing:true));
                }
                var banks=Enumerable.Range(1420,7);
                if (burst) banks=banks.Concat(Enumerable.Range(1445,13)).Append(1539).Concat(new[]{4122,3861,3862,4115,4121,4126,4125,1462,3863,3866,3864});
                if (File.Exists(Path.Combine(directory,"zattack.bin"))) banks=banks.Append(3860).Concat(Enumerable.Range(3867,10)).Concat(Enumerable.Range(3879,11));
                // Primal field weather (PcPrimalWeather): heavy rain, harsh sunlight and their bursts.
                banks=banks.Concat(UltraWeather.PrimalWeatherBanks.Where(i=>File.Exists(Path.Combine(directory,i+".bin"))));
                // Ultra Sun's Primal Reversion scene (PcMegaReversion).
                banks=banks.Concat(UltraWeather.PrimalReversionBanks.Where(i=>File.Exists(Path.Combine(directory,i+".bin"))));
                foreach (int i in banks.Union(spritesZ.Keys))
                {
                    string path=Path.Combine(directory,i+".bin");
                    if (!spritesZ.ContainsKey(i) && !File.Exists(path)) continue;
                    var sprites=UltraWeather.Particles(spritesZ.ContainsKey(i) ? spritesZ[i].Bank(i) : File.ReadAllBytes(path),true);
                    foreach (var group in sprites.GroupBy(e=>e.Program.Index))
                    {
                        string name="sprite_"+i+"_"+group.Key;
                        Add(name,()=>writer.Water(compiler,name,group.First().Program,spritesZ.ContainsKey(i)));
                    }
                }
                var meshes=Enumerable.Range(4329,4);
                if (burst) meshes=meshes.Append(4350).Append(4648);
                if (File.Exists(Path.Combine(directory,"zcamera.bin"))) meshes=meshes.Concat(new[]{5894,5895,6603,6860});
                if (File.Exists(Path.Combine(directory,"5896.bin"))) meshes=meshes.Append(5896).Append(6606);
                if (File.Exists(Path.Combine(directory,"zattack.bin"))) meshes=meshes.Concat(new[]{5891,5892,5897,5899,5900,5901,5903,5905,5906,5907,5908});
                // The strong winds' storm layer.
                if (File.Exists(Path.Combine(directory,UltraWeather.PrimalStorm+".bin"))) meshes=meshes.Append(UltraWeather.PrimalStorm);
                meshes=meshes.Concat(UltraWeather.PrimalEmblems.Where(i=>File.Exists(Path.Combine(directory,i+".bin"))));
                foreach (int i in meshes.Union(modelsZ.Keys))
                    foreach (var material in UltraWeather.WaterPrograms(modelsZ.ContainsKey(i) ? modelsZ[i].Bank(i) :
                        File.ReadAllBytes(Path.Combine(directory,i+".bin")),modelsZ.ContainsKey(i)).Values)
                    {
                        string name="water_"+i+"_"+material.Index;
                        if (ParticleTarget.UnboundUnits(material) is string units)
                            coverage.Notes.Add($"{name}: combiner reads unbound texture unit {units} as zero");
                        Add(name,()=>writer.Water(compiler,name,material,modelsZ.ContainsKey(i)));
                    }
            }
            else if (panels) Add("panel",()=>writer.Panel(compiler),true);
            else foreach (string path in Directory.GetFiles(directory,"*.ptcl").OrderBy(p=>p,StringComparer.Ordinal))
            {
                string stem=Path.GetFileNameWithoutExtension(path);
                var bank=new TrinityParticles(File.ReadAllBytes(path));
                var programs=bank.Programs().ToArray();
                var emitters=bank.Emitters.Concat(bank.Emitters.SelectMany(e=>e.Children)).OrderBy(e=>e.ShaderIndex).ToArray();
                // Some Max move variants need more mesh streams than the vertex binding carries. Name them: the
                // binding is what has to grow, the programs are not optional.
                if (moveBundle=="lustre-move-Galar" && programs.Any(p=>p.vertex.Inputs.Values
                    .Any(location=>location>=0 && p.vertex.Channel(location)>=12)))
                {
                    foreach (var emitter in emitters)
                        coverage.Failed(stem+"_"+emitter.ShaderIndex,"the bank needs vertex streams past the twelve bound channels");
                    continue;
                }
                // PcMegaSequence draws every Mega bank with its converted programs.
                if (moveBundle==null)
                {
                    var shapes=new HashSet<ulong>(bank.Shapes().Select(s=>s.Id));
                    foreach (var root in bank.Emitters)
                        if (TrinityParticles.MegaDrawMismatch(root,programs,shapes) is string why)
                            coverage.Failed(stem+"_"+root.ShaderIndex,root.Name+": "+why);
                }
                foreach (var emitter in emitters.GroupBy(e=>e.ShaderName(stem)).Select(g=>g.First()))
                {
                    string name=emitter.ShaderName(stem);
                    Add(name,()=>writer.Shader("Lustre/Particles/"+name,emitter,programs[emitter.ShaderIndex],compiler));
                }
            }
            if (moveBundle!=null && int.TryParse(Path.GetFileName(directory),out int moveId) && moveId is >=896 and <=900)
                Add("star_emission",()=>new ParticleShaderWriter().StarEmission(compiler),true);
            if (moveBundle=="lustre-move-Hisui") HisuiLookPrograms(compiler,Add);
            if (moveBundle=="lustre-move-Galar")
            {
                // Keep this path independent of the optional Tera and Mega packs.
                Add("galar_decode",()=>new ParticleShaderWriter().Bloom(compiler,7,null),true);
                Add("galar_encode",()=>new ParticleShaderWriter().Bloom(compiler,8,null),true);
                Add("galar_rim",()=>new ParticleShaderWriter().Rim(compiler,shield:true),true);
                GalarGlarePrograms(directory,compiler,Add);
                foreach (string pair in Directory.GetFiles(directory,"*.pair").OrderBy(x=>x,StringComparer.Ordinal))
                {
                    string propKey=Path.GetFileNameWithoutExtension(pair);
                    if (File.Length(pair)!=8) throw new InvalidDataException("Malformed Galar shader pair");
                    string pixel=BitConverter.ToUInt64(File.ReadAllBytes(pair),0).ToString("x16");
                    string vs=Path.ChangeExtension(pair,"bnsh_vsh"),fs=Path.Combine(directory,pixel+".bnsh_fsh");
                    if (!File.Exists(vs) || !File.Exists(fs))
                    {
                        coverage.Failed("prop_"+propKey,"its "+(File.Exists(vs) ? "pixel" : "vertex")+" program was not imported");
                        continue;
                    }
                    Add("prop_"+propKey,()=>new ParticleShaderWriter().GalarEffect(compiler,propKey,File.ReadAllBytes(vs),File.ReadAllBytes(fs)));
                }
            }
            if (moveBundle is "lustre-move-TeraScene" or "lustre-move-Tera")
            {
                bool maskPrograms=moveBundle=="lustre-move-Tera";
                foreach (string orbFile in Directory.EnumerateFiles(directory,"*.orb"))
                {
                    using var reader=new BinaryReader(File.OpenRead(orbFile));
                    string pass=reader.ReadString();
                    int count=reader.ReadInt32();
                    if ((maskPrograms ? pass is not ("standard" or "fresnel_effect") : pass is not ("standard" or "transparent" or "character_jewel")) || count<1 || count>(pass=="standard" ? 5 : 4) ||
                        reader.BaseStream.Length-reader.BaseStream.Position!=4*count)
                        throw new InvalidDataException("Bad trainer orb bindings");
                    var bank=File.ReadAllBytes(Path.ChangeExtension(orbFile,"bnsh"));
                    for (int i=0;i<count;i++)
                    {
                        int index=reader.ReadInt32();
                        Add("orb_"+pass+"_"+index,()=>new ParticleShaderWriter().Orb(compiler,bank,index,pass,maskPrograms));
                    }
                }
            }
            if (moveBundle=="lustre-move-Tera")
            {
                foreach (string surfaceFile in Directory.EnumerateFiles(directory,"*.jewel"))
                {
                    var bank=File.ReadAllBytes(Path.ChangeExtension(surfaceFile,"bnsh"));
                    using var reader=new BinaryReader(File.OpenRead(surfaceFile));
                    int count=reader.ReadInt32();
                    if (count<1 || count>38 || reader.BaseStream.Length!=4+count*4)
                        throw new InvalidDataException("Bad crystal surface bindings");
                    for (int i=0;i<count;i++)
                    {
                        int index=reader.ReadInt32();
                        Add("crystal_"+index,()=>new ParticleShaderWriter().Crystal(compiler,bank,index));
                    }
                }
            }
            if (moveBundle=="lustre-move-856" && File.Exists(Path.Combine(directory,"orderup.programs")))
                OrderUpPrograms(directory,compiler,Add);
            if (moveBundle!=null && File.Exists(Path.Combine(directory,"effect.bnsh")))
            {
                var bank=File.ReadAllBytes(Path.Combine(directory,"effect.bnsh"));
                var stages=new SortedSet<int>();
                foreach (var fileName in Directory.GetFiles(directory,"*.effect"))
                {
                    using var bindings=new BinaryReader(File.OpenRead(fileName));
                    for (int i=bindings.ReadInt32();i>0;i--)
                    {
                        bindings.ReadString();
                        int program=bindings.ReadInt32();
                        if (bindings.ReadInt32()==0) stages.Add(program);
                    }
                }
                foreach (int program in stages)
                    Add("effect_"+program,()=>new ParticleShaderWriter().ModelEffect(compiler,bank,program));
            }
            // (Title/BlendColor/Rim or RimBlend: MoveBundleUpgrade.RimCommands, which prepare's stale-bundle check uses too)
            bool actorRim=moveBundle!=null && MoveBundleUpgrade.WantsRim(directory);
            if (moveBundle=="lustre-move-ZA" || actorRim || (!water && !panels && File.Exists(Path.Combine(directory,"rim.bin"))))
                Add("rim",()=>writer.Rim(compiler),true);
            // The Scarlet/Violet screen effects BDSP's own effects do not draw the same way (SvPostPrograms.cs).
            if (moveBundle!=null && MoveBundleUpgrade.WantsScreenPost(directory))
            {
                Add(SvRadialPass,()=>writer.SvRadial(compiler),true);
                Add(SvAberrationPass,()=>writer.SvAberration(compiler),true);
            }
            // Violet's bloom and display curve for the Scarlet/Violet move frames (SvBloom: Violet's defaults; the Z-A post effects
            // option draws them, PcSvPost.cs). A timeline naming one of those light keys is noted: the defaults are drawn.
            if (moveBundle!=null && SvBloom.Applies(moveBundle))
            {
                string svDisplay=ParticleTarget.Hable(SvBloom.Curve());
                string StarPath(string name)=>Path.Combine(directory,TeraMedia.FileName(name));
                bool stars=moveBundle=="lustre-move-Tera" && File.Exists(StarPath(TeraMedia.StarLight));
                if (stars)
                {
                    Add("svtint",()=>new ParticleShaderWriter().Rim(compiler,objectBlend:true),true);
                    Add("svgrade",()=>new ParticleShaderWriter().Bloom(compiler,3,svDisplay,violet:true,grade:true),true);
                    Add("svradialhalf",()=>new ParticleShaderWriter().SvRadial(compiler,halfSize:true),true);
                    Add("svradialresolve",()=>new ParticleShaderWriter().SvRadialResolve(compiler),true);
                    var profile=new SvStarProfile(File.ReadAllBytes(StarPath(TeraMedia.StarLight)));
                    byte[] bank=File.ReadAllBytes(StarPath(TeraMedia.StarProgram+"bnsh"));
                    int[] variants=profile.Variants(File.ReadAllBytes(StarPath(TeraMedia.StarProgram+"trsha")),BitConverter.ToInt32(bank,124));
                    for (int i=0;i<variants.Length;i++)
                    {
                        int pass=i;
                        Add("svstar"+pass,()=>new ParticleShaderWriter().StarPass(compiler,bank,variants[pass],pass));
                    }
                }
                foreach (string timeline in Directory.EnumerateFiles(directory,"*.trtml").OrderBy(x=>x,StringComparer.Ordinal))
                {
                    string text=System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(timeline));
                    if (stars) text=text.Replace("PfxBloomStar","");
                    foreach (string light in SvBloom.Keys.Where(k=>text.Contains(k,StringComparison.Ordinal)))
                        coverage.Notes.Add($"{Path.GetFileName(timeline)} keys {light}*: {SvBloom.Pass} draws Violet's default instead");
                }
                // As in the Z-A fallback, 5 decodes the opaque scene and 6 restores
                // display colour after the transparent effects. No exposure meter.
                foreach (int stage in Enumerable.Range(0,SvBloom.Passes).Concat(new[]{5,6}))
                {
                    int pass=stage;
                    Add(SvBloom.Pass+pass,()=>new ParticleShaderWriter().Bloom(compiler,pass,svDisplay,violet:true),true);
                }
            }
            // A Z-A scene pack (Mega Evolution, Primal Reversion, Battle Bond) whose timelines blur the picture radially: Z-A's
            // radial blur program has the same maths as the Scarlet/Violet one (PcMegaSequence.UpdatePost draws it; prepare's
            // stale-bundle check uses MoveBundleUpgrade.WantsSceneBlur too).
            if (!water && !panels && !prism && moveBundle==null && MoveBundleUpgrade.WantsSceneBlur(directory))
                Add(SvRadialPass,()=>writer.SvRadial(compiler),true);
            // The Z-A post chain option (PcZaPost): Z-A's own post programs, one shader per pass.
            if (!water && !panels && moveBundle==null && File.Exists(Path.Combine(directory,ZaPostChain.ProgramList)))
                foreach (var (pass,build,authored) in ZaPostShaders(compiler,directory,coverage.Notes))
                    Add("zapost_"+pass,build,authored);
            if (!water && !panels && File.Exists(Path.Combine(directory,"bloom.bin")))
            {
                string display="vec3 displayLight(vec3 rgb){return rgb;}\n";
                string film=Path.Combine(directory,"filmic.bin");
                if (File.Exists(film) && File.Length(film)!=0)
                {
                    using var reader=new BinaryReader(File.OpenRead(film));
                    if (reader.BaseStream.Length!=20) throw new InvalidDataException("Invalid filmic profile");
                    display=ParticleTarget.Filmic(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),
                        reader.ReadSingle(),reader.ReadSingle());
                }
                for (int stage=0;stage<LinearBlendPasses;stage++)
                {
                    int pass=stage;
                    Add("bloom"+pass,()=>writer.Bloom(compiler,pass,display),true);
                }
            }
            if (coverage.HasFailures || preload.Count==0)
            {
                coverage.Finish(output);
                return;
            }
            var bundle=(Row)ScriptPack.Zero(bundleType.Tree);
            bundle["m_Name"]=bundle["m_AssetBundleName"]=prism ? "lustre-prism" : panels ? "lustre-panel" : water ? "lustre-water" : (moveBundle ?? "lustre-transform");
            bundle["m_Container"]=container;
            bundle["m_PreloadTable"]=preload;
            bundle["m_RuntimeCompatibility"]=1u;
            bundle["m_PathFlags"]=7;
            file.Add(new SerializedObject { PathId=1, TypeIndex=0, Data=TypeValue.WriteObject(bundle,bundleType.Tree,false) });
            var archive=new UnityFs { Version=7, EngineVersion=layout.UnityVersion };
            var contents=file.Write();
            using var digest=System.Security.Cryptography.SHA256.Create();
            string key=BitConverter.ToString(digest.ComputeHash(contents),0,16).Replace("-","").ToLowerInvariant();
            archive.Entries.Add(new ArchiveEntry { Name="CAB-"+key, Flags=4, Data=contents });
            string staged=output+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllBytes(staged,archive.Write());
                File.Move(staged,output);
                coverage.Finish(output);
            }
            finally { if (File.Exists(staged)) File.Delete(staged); }
        }
    }
}
