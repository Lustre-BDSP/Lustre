// Lustre in-player shader converter: glow and highlight roll-off for the Legends Arceus move scenes; drawn as image-effect blits.
using System;
using Lustre.ShaderCompiler;
using PcConvert;

namespace Lustre.ShaderConvert
{
    internal sealed partial class ParticleShaderWriter
    {
        // _HisuiLook: glow intensity, roll-off start, roll-off end, the level's share. _HisuiAxis: blur direction, taps.
        static void HisuiLookPrograms(GlslCompiler compiler,Action<string,Func<byte[]>,bool> add)
        {
            foreach (string pass in HisuiLook.Passes)
            {
                string name=pass;
                add(HisuiLook.Prefix+name,()=>new ParticleShaderWriter().HisuiLookPass(compiler,name),true);
            }
        }

        byte[] HisuiLookPass(GlslCompiler compiler,string pass)
        {
            // The same sRGB transfer pair as the other scenes' linear blending.
            if (pass=="decode") return Bloom(compiler,5,null);
            if (pass=="encode") return Bloom(compiler,6,null);
            localPass=true;
            localVectors=new[]{"_HisuiLook","_HisuiAxis"};
            textures.Clear();
            textures.Add("_MainTex");
            string second=pass switch { "up"=>"_HisuiLarger", "look"=>"_HisuiGlow", _=>null };
            if (second!=null) textures.Add(second);
            if (pass=="look") textures.Add("_HisuiPicture");
            string fragment=@"#version 460 core
layout(set=0,binding=0) uniform sampler2D _MainTex;
"+(second==null ? "" : "layout(set=0,binding=1) uniform sampler2D "+second+";\n")+(pass=="look" ? "layout(set=0,binding=2) uniform sampler2D _HisuiPicture;\n" : "")+@"layout(set=1,binding=0,std140) uniform LustrePanelLight { vec4 _HisuiLook; vec4 _HisuiAxis; } f;
layout(location=0) in vec2 uv;
layout(location=0) out vec4 color;
vec3 linearize(vec3 c){
    c=max(c,vec3(0));
    return mix(pow((c+0.055)/1.055,vec3(2.4)),c/12.92,lessThanEqual(c,vec3(0.04045)));
}
"+pass switch {
                // The source filters a linear picture: decode the four neighbours before averaging them.
                "prepare"=>@"void main(){
    ivec2 extent=textureSize(_MainTex,0);
    vec2 at=uv*vec2(extent)-0.5;
    ivec2 a=ivec2(floor(at)),b=clamp(a+ivec2(1),ivec2(0),extent-1);
    a=clamp(a,ivec2(0),extent-1);
    vec2 t=fract(at);
    vec3 rgb=mix(mix(linearize(texelFetch(_MainTex,a,0).rgb),linearize(texelFetch(_MainTex,ivec2(b.x,a.y),0).rgb),t.x),
                 mix(linearize(texelFetch(_MainTex,ivec2(a.x,b.y),0).rgb),linearize(texelFetch(_MainTex,b,0).rgb),t.x),t.y);
    color=vec4(rgb,max(max(rgb.r,rgb.g),rgb.b)>=1.0 ? f._HisuiLook.x : 0.0);
}",
                // One direction of the glow's Gaussian. Only marked texels (alpha above 0) shine; how much the unmarked ones
                // thin the light out depends on the mark: at 1 they count as black, near 0 hardly at all.
                "blur"=>@"void main(){
    const float spread=4.0;
    ivec2 size=textureSize(_MainTex,0);
    ivec2 centre=min(ivec2(uv*vec2(size)),size-1);
    ivec2 along=ivec2(f._HisuiAxis.xy+0.5);
    int reach=clamp(int(f._HisuiAxis.z+0.5),0,7);
    vec4 sum=vec4(0);
    float window=0.0,marked=0.0;
    for(int i=-reach;i<=reach;i++){
        float weight=exp(-float(i*i)/(2.0*spread*spread));
        window+=weight;
        ivec2 at=centre+i*along;
        if(any(lessThan(at,ivec2(0)))||any(greaterThanEqual(at,size))) continue;
        vec4 texel=texelFetch(_MainTex,at,0);
        if(texel.a<0.0001) continue;
        marked+=weight;
        sum+=weight*texel;
    }
    // sum.a/marked is the mean mark of the texels that shine.
    color=marked>0.0 ? sum/(marked+(window-marked)*sum.a/marked) : vec4(0);
}",
                // Joins a smaller glow picture with the next larger one: a cross-fade where nothing is marked, a sum at full mark.
                "up"=>@"void main(){
    vec4 smaller=texture(_MainTex,uv),larger=texture(_HisuiLarger,uv);
    float share=f._HisuiLook.w,mark=smaller.a;
    color=smaller*max(mix(1.0-share,1.0,mark),0.0)+larger*clamp(mix(share,1.0,mark),0.0,1.0);
}",
                // Adds the glow to the scene in linear light, then bends luminance above the start down to a flatter line.
                "look"=>@"vec3 encodeDisplay(vec3 c){
    return mix(1.055*pow(c,vec3(1.0/2.4))-0.055,12.92*c,lessThanEqual(c,vec3(0.0031308)));
}
void main(){
    vec4 scene=texture(_MainTex,uv),glow=texture(_HisuiGlow,uv);
    float strength=clamp(max(glow.a,texture(_HisuiPicture,uv).a),0.0,1.0);
    vec3 lit=linearize(scene.rgb)+glow.rgb*strength;
    float low=f._HisuiLook.y,high=f._HisuiLook.z;
    float luminance=dot(lit,vec3(0.299,0.587,0.114));
    if(high>low&&luminance>low){
        // The line runs from (low, low) through (high, 1); it never falls, also when it starts above 1.
        float rise=max(1.0-low,0.0)/(high-low);
        lit*=(low+(luminance-low)*rise)/max(luminance,0.000001);
    }
    color=vec4(encodeDisplay(max(lit,vec3(0))),scene.a);
}",
                _=>throw new InvalidOperationException("Unknown Legends Arceus pass "+pass)
            };
            return LocalPass(compiler,"Lustre/Hisui/"+pass,SvPostVertex,fragment,null,bloom:true);
        }
    }
}
