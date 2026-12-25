// Lustre in-player shader converter: the Scarlet/Violet move screen effects BDSP's own effects do not draw the same way
// (PcConvert.SvScreenPost has the source's maths): the radial blur with its Offset falloff, and the chromatic aberration.
// Our own passes, written for the move bundles that ask for them; drawn as legacy image-effect blits (PcImageEffects).
using System;
using System.IO;
using System.Text.RegularExpressions;
using Lustre.Shaders;
using Lustre.ShaderCompiler;
using PcConvert;

namespace Lustre.ShaderConvert
{
    internal sealed partial class ParticleShaderWriter
    {
        internal const string SvRadialPass = "svpost_radial", SvAberrationPass = "svpost_aberration";

        // Keep the two directional filters and threshold shader from the supplied
        // program bank. Only replace the full-screen triangle and the light bindings.
        byte[] StarPass(GlslCompiler compiler,byte[] bank,int index,int pass)
        {
            var source=BankStage(bank,index,1,4096);
            source.Textures.Add(new TextureSlot { Name="Post0",Index=0,SamplerIndex=0,Dim=2,HandleBase=8 });
            string glsl=StageTranslator.Translate(source).Glsl;
            int body=glsl.IndexOf("void main()",StringComparison.Ordinal);
            if (body<0) throw new InvalidDataException("Missing star fragment entry");
            glsl=glsl.Substring(body).Replace("fp_t_tcb_8","_MainTex")
                .Replace("in_attr0.x","uv.x").Replace("in_attr0.y","uv.y")
                .Replace("out_attr0","color");
            glsl=Regex.Replace(glsl,@"fp_c3\.data\[(\d+)\]",m=>m.Groups[1].Value switch {
                "0"=>"f._StarViewport", "1"=>"f._StarScale", "81"=>"f._StarColor",
                "82"=>"f._StarShape", "83"=>"f._StarFalloff",
                _=>throw new InvalidDataException("Unknown bloom star light parameter")
            });
            localPass=true;
            localVectors=new[]{"_StarViewport","_StarScale","_StarColor","_StarShape","_StarFalloff"};
            textures.Clear();
            textures.Add("_MainTex");
            string frag=@"#version 460 core
layout(set=0,binding=0) uniform sampler2D _MainTex;
layout(set=1,binding=0,std140) uniform LustrePanelLight {
    vec4 _StarViewport; vec4 _StarScale; vec4 _StarColor; vec4 _StarShape; vec4 _StarFalloff;
} f;
layout(location=0) in vec2 uv;
layout(location=0) out vec4 color;
"+glsl;
            return LocalPass(compiler,"Lustre/SVStar"+pass,SvPostVertex,frag,null,bloom:true);
        }

        const string SvPostVertex = @"#version 460 core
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

        // _SvBlur: centre (viewport), intensity, offset; _SvBlurShape: samples, picture aspect.
        byte[] SvRadial(GlslCompiler compiler,bool halfSize=false)
        {
            localPass=true;
            localVectors=new[]{"_SvBlur","_SvBlurShape"};
            textures.Clear();
            textures.Add("_MainTex");
            string fragment=@"#version 460 core
layout(set=0,binding=0) uniform sampler2D _MainTex;
layout(set=1,binding=0,std140) uniform LustrePanelLight { vec4 _SvBlur; vec4 _SvBlurShape; } f;
layout(location=0) in vec2 uv;
layout(location=0) out vec4 color;
void main(){
    vec4 scene=texture(_MainTex,uv);
    vec2 c=f._SvBlur.xy;
    vec2 d=uv-c;
    float n=max(floor(f._SvBlurShape.x),1.0);
    float w=clamp(length(d*vec2(f._SvBlurShape.y,1.0))/max(f._SvBlur.w,0.001),0.0,1.0);
    float k=w*f._SvBlur.z/n;
    vec3 sum=vec3(0);
    for(float i=0.0;i<n;i+=1.0)
        sum+=texture(_MainTex,c+d*(1.0-i*k)).rgb;
    color=vec4("+(halfSize ? "sum/n,1.0" : "mix(scene.rgb,sum/n,w),scene.a")+@");
}";
            return LocalPass(compiler,halfSize ? "Lustre/SvPost/radialhalf" : "Lustre/SvPost/radial",SvPostVertex,fragment,null,bloom:true);
        }

        // The second radial program recomputes the falloff at the final
        // pixel, not at the texels of the smaller blur. Resolve the source
        // alpha blend explicitly so the unblurred colour stays full size.
        byte[] SvRadialResolve(GlslCompiler compiler)
        {
            localPass=true;
            localVectors=new[]{"_SvBlur"};
            textures.Clear();
            textures.Add("_MainTex");
            textures.Add("_SvRadialHalf");
            const string fragment=@"#version 460 core
layout(set=0,binding=0) uniform sampler2D _MainTex;
layout(set=0,binding=1) uniform sampler2D _SvRadialHalf;
layout(set=1,binding=0,std140) uniform LustrePanelLight { vec4 _SvBlur; } f;
layout(location=0) in vec2 uv;
layout(location=0) out vec4 color;
void main(){
    vec4 scene=texture(_MainTex,uv);
    vec2 d=(uv-f._SvBlur.xy)*vec2(1.77777779,1.0);
    float w=clamp(length(d)/max(f._SvBlur.w,0.001),0.0,1.0);
    color=vec4(mix(scene.rgb,texture(_SvRadialHalf,uv).rgb,w),scene.a);
}";
            return LocalPass(compiler,"Lustre/SvPost/radialresolve",SvPostVertex,fragment,null,bloom:true);
        }

        // _SvAberration: red shift, green shift, threshold (SvScreenPost.Aberration).
        byte[] SvAberration(GlslCompiler compiler)
        {
            localPass=true;
            localVectors=new[]{"_SvAberration"};
            textures.Clear();
            textures.Add("_MainTex");
            const string fragment=@"#version 460 core
layout(set=0,binding=0) uniform sampler2D _MainTex;
layout(set=1,binding=0,std140) uniform LustrePanelLight { vec4 _SvAberration; } f;
layout(location=0) in vec2 uv;
layout(location=0) out vec4 color;
void main(){
    vec2 p=uv*2.0-1.0;
    vec2 e=clamp(abs(p)-vec2(f._SvAberration.z),0.0,1.0)*sign(p);
    vec4 scene=texture(_MainTex,uv);
    float r=texture(_MainTex,(p-e*f._SvAberration.x)*0.5+0.5).r;
    float g=texture(_MainTex,(p-e*f._SvAberration.y)*0.5+0.5).g;
    color=vec4(r,g,scene.b,scene.a);
}";
            return LocalPass(compiler,"Lustre/SvPost/aberration",SvPostVertex,fragment,null,bloom:true);
        }
    }
}
