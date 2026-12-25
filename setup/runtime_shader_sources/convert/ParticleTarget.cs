// Lustre in-player shader converter. Adapt particle programs to the battle render target.
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lustre.ShaderConvert
{
    internal static class ParticleTarget
    {
        // The Z-A post chain option's linear blending (PcZaPost, a Lustre extension): while a Mega sequence camera draws its
        // transparents into a linear picture, this global is 1 and the programs below write linear light (no display
        // encode / the PICA programs' colours decoded). It is 0 everywhere else, and the output is then the same as without it.
        // At 2 the target itself stops at zero (Shield's scene): a colour below zero then reaches the blend with its sign, where
        // it takes light away from the picture, as the game's float target blends it. The other targets can hold a negative
        // value, so there the program stops at zero.
        internal const string LinearTarget="_PcLinearTarget";

        // Shield 0xf52d20 fixes backend gamma at 2.2 after the environment
        // copy. Do the inverse around just the linear path, preserving alpha.
        // Its display target is 8 bit: light above 1 ends here and must not
        // reach the host's float picture, whose bloom would spread it again.
        internal static string ShieldTransfer(bool encode) => @"void main(){
    vec4 scene=texture(_MainTex,uv);
    color=vec4("+(encode ? "min(pow(max(scene.rgb,vec3(0)),vec3(1.0/2.2)),vec3(1))" : "pow(max(scene.rgb,vec3(0)),vec3(2.2))")+@",scene.a);
}";

        // PcZaPost sets a global float. The GLSL std140 row is still padded to
        // 16 bytes, but Unity binds the number of components in the metadata.
        internal static uint LocalFieldDimension(string name) => name==LinearTarget ? 1u : 4u;

        // The display curve of the Mega scenes without Z-A's own post effects: GLSL text with vec3 displayLight(vec3 rgb), linear
        // light in and out. Our own curve, with numbers fitted to the look: an S over the logarithm of the light that ends at 1,
        // times a slow rise that lets strong light climb on toward 1 + white. It works on each channel in the wide colour space
        // ACEScg, so strong colours pale a little, as on film. The colour space, the two saturations (0.96, 0.93) and the
        // exponent for dim surroundings (0.9811) are published numbers of the Academy Color Encoding System (ACES),
        // Academy of Motion Picture Arts and Sciences.
        internal static string Filmic(float slope,float toe,float shoulder,float black,float white)
        {
            static bool Within(float value,float most) => value>=0 && value<=most;
            if (!(slope>0 && slope<=2) || !Within(toe,1) || !Within(shoulder,1) || !Within(black,1) || !Within(white,1)
                || toe>=1+black || shoulder>=1+white)
                throw new InvalidDataException(System.FormattableString.Invariant(
                    $"Unusable film curve: slope {slope}, toe {toe}, shoulder {shoulder}, black {black}, white {white}"));

            // The S is (t / (t + bend)) ^ root with t = (light / 0.18) ^ steep. In the shadows it falls like light ^ fall,
            // toward the ceiling it closes in like light ^ -steep. "bend" makes it pass through the middle grey.
            const double grey=0.18, greyShown=0.184, climb=7;
            // A slope below 0.05 is a nearly flat picture anyway; the limit keeps the exponents away from zero.
            double across=System.Math.Max(slope,0.05);
            double steep=1.49*System.Math.Pow(across,1.3)*(1+0.13*shoulder);
            double fall=System.Math.Min(0.75*System.Math.Pow(across,0.6)*System.Math.Pow(1.0+black-toe,-1.25),12);
            double root=fall/steep;
            double greyInS=(greyShown/(1+white*grey/(grey+climb))+black)/(1.0+black);
            double bend=System.Math.Pow(greyInS,-1/root)-1;

            // Rows: Rec.709 (D65) to ACEScg and back.
            double[,] toWide={{0.613097,0.339523,0.047380},{0.070194,0.916354,0.013452},{0.020616,0.109570,0.869814}};
            double[,] toDisplay={{1.7050525,-0.6217921,-0.0832604},{-0.1302570,1.1408047,-0.0105477},{-0.0240041,-0.1289691,1.1529732}};
            double[] luminance={0.272229,0.674082,0.053689};
            // Mixes a colour with its own luminance.
            double[,] Saturation(double amount)
            {
                var m=new double[3,3];
                for (int r=0;r<3;r++) for (int c=0;c<3;c++) m[r,c]=(1-amount)*luminance[c]+(r==c ? amount : 0);
                return m;
            }
            static double[,] Times(double[,] a,double[,] b)
            {
                var m=new double[3,3];
                for (int r=0;r<3;r++) for (int c=0;c<3;c++) for (int k=0;k<3;k++) m[r,c]+=a[r,k]*b[k,c];
                return m;
            }
            static string Number(double value) => value.ToString("0.0########",System.Globalization.CultureInfo.InvariantCulture);
            // GLSL lists a matrix column by column.
            static string Matrix(double[,] m) => "mat3("+string.Join(",",Enumerable.Range(0,9).Select(i=>Number(m[i%3,i/3])))+")";

            return @"vec3 displayLight(vec3 rgb){
    const mat3 toWide="+Matrix(Times(Saturation(0.96),toWide))+@";
    const mat3 toDisplay="+Matrix(Times(toDisplay,Saturation(0.93)))+@";
    // The upper limit keeps the powers finite.
    vec3 wide=toWide*clamp(rgb,vec3(0),vec3(65504));
    vec3 t=pow(wide/"+Number(grey)+",vec3("+Number(steep)+@"));
    vec3 film=pow(t/(t+"+Number(bend)+"),vec3("+Number(root)+"))*"+Number(1.0+black)+"-"+Number(black)+@";
    film=max(film,vec3(0))*(1.0+"+Number(white)+"*wide/(wide+"+Number(climb)+@"));
    // Dim surroundings: a slightly softer contrast of the luminance.
    film*=pow(max(dot(film,vec3("+string.Join(",",luminance.Select(Number))+@")),0.000001),0.9811-1.0);
    return max(toDisplay*film,vec3(0));
}
";
        }

        // A Hable piecewise power curve as ZaPostChain.Curve stores it (row 0: 1/W, x0/W, x1/W; the toe, linear and shoulder
        // segments' offset and scale; each segment's ln A and B), applied to each channel of linear light. Evaluated as
        // ZaPostChain.Evaluate does: the Scarlet/Violet move frames' display curve (SvBloom).
        internal static string Hable(float[] curve)
        {
            if (curve==null || curve.Length!=28 || !System.Array.TrueForAll(curve,float.IsFinite) || curve[0]<=0)
                throw new InvalidDataException("Invalid tone curve");
            string values=string.Join(",",System.Array.ConvertAll(curve,v=>v.ToString("E9",System.Globalization.CultureInfo.InvariantCulture)));
            return "const float hableCurve[28]=float[28]("+values+@");
float hable(float x) {
    float xn=max(x,0.0)*hableCurve[0];
    int s=xn<hableCurve[1] ? 0 : xn<hableCurve[2] ? 1 : 2;
    float t=(xn-hableCurve[4+4*s])*hableCurve[6+4*s];
    float y=t>0.0 ? exp(hableCurve[16+4*s]+hableCurve[17+4*s]*log(t)) : 0.0;
    return y*hableCurve[7+4*s]+hableCurve[5+4*s];
}
vec3 displayLight(vec3 rgb) {
    return vec3(hable(rgb.r),hable(rgb.g),hable(rgb.b));
}
";
        }

        // Framebuffer reads can select a sampled attachment dynamically.
        // All texture coordinates here already use the native target size.
        internal static string NativeResolution(string glsl) =>
            Regex.Replace(glsl,@"\bsupport_buffer\.render_scale\[(?:[0-9]+|temp_[0-9]+)\]","1.0");

        // Every lookup takes its UV from the projected position, before the Vulkan Y flip. A decal's texelFetch takes the
        // pixel itself and stays.
        internal static string DepthLookup(string glsl,string depth)
        {
            string read="texture("+depth+",";
            if (!glsl.Contains(read)) return glsl;
            int entry=glsl.IndexOf("void main",System.StringComparison.Ordinal);
            if (entry<0) throw new InvalidDataException("Missing soft particle entry point");
            return glsl.Replace(read,"sampleDepth("+depth+",").Insert(entry,
                "vec4 sampleDepth(sampler2D image,vec2 uv) { return texture(image,vec2(uv.x,1.0-uv.y)); }\n");
        }

        internal static string Vertex(string glsl)
        {
            // A soft particle offsets its origin by b toward the camera.
            // Forward clip Z subtracts b*(1-z/w). With reversed Z the
            // equivalent is to add b*z/w. Only change the constant term
            // in that multiply-add, leaving the view-space offset intact.
            // A stripe program divides by w first and scales by b in the
            // multiply-add; with b in metres a strip a few metres away left
            // the depth range and vanished (Poltergeist's ghosts).
            if (glsl.Contains("uniform _vp_c8"))
                glsl=Regex.Replace(glsl,
                    @"(fma\(\w+ \* \(1\.0 / \w+\), \(0\.0 - \(vp_c9\.data\[13\]\.z\)\), )vp_c9\.data\[13\]\.z\)",
                    "${1}(vp_c8.data[18].w < 0.0 ? 0.0 : vp_c9.data[13].z))");
            // Shield's programs hand the fragment stage window Z as z/2+w/2,
            // for a clip space from -1 to 1. Here clip Z is the depth
            // already (0 to 1, reversed). Halved again it put every fragment
            // within two near planes of the eye, so the soft fade against
            // the scene never began. Violet's programs pass clip Z itself.
            if (glsl.Contains("uniform _vp_c8"))
                glsl=Regex.Replace(glsl,
                    @"(out_attr\d+\.z = fma\((temp_\d+), )0\.5(, fma\(temp_\d+, )0\.5(, temp_\d+\)\);)",
                    m=>glsl.Contains("gl_Position.w = "+m.Groups[2].Value+";")
                        ? m.Result("${1}(vp_c8.data[18].w < 0.0 ? 0.0 : 0.5)${3}(vp_c8.data[18].w < 0.0 ? 1.0 : 0.5)${4}") : m.Value);
            if (!glsl.Contains("vp_c8.data[18].w")) return glsl;
            return Regex.Replace(glsl,
                    @"(fma\(\w+ \* vp_c9\.data\[13\]\.z, \(0\.0 - \(\w+\)\), )vp_c9\.data\[13\]\.z\)",
                    "${1}(vp_c8.data[18].w < 0.0 ? 0.0 : vp_c9.data[13].z))");
        }

        // The Alola effects use the six PICA texture combiners. Generate only
        // fixed expressions from validated selectors. Names and shader text
        // from the input pack never enter the compiler.
        // The texture units a program's combiners read (only the operands their operation uses) but the material does not bind.
        internal static string UnboundUnits(PcConvert.UltraWeather.WaterProgram program)
        {
            var units=new System.Collections.Generic.SortedSet<int>();
            for (int i=0;i<6;i++)
                foreach (int shift in new[]{0,16})
                {
                    int mode=(program.Stages[i,2]>>shift)&15;
                    int operands=mode==0 ? 1 : mode is 4 or 8 or 9 ? 3 : 2;
                    for (int n=0;n<operands;n++)
                    {
                        int source=(program.Stages[i,0]>>(4*n+shift))&15;
                        if (source is 3 or 4 or 5 && !program.Maps.ContainsKey(source-3)) units.Add(source-3);
                    }
                }
            return units.Count==0 ? null : string.Join(",",units);
        }

        internal static string WaterFragment(PcConvert.UltraWeather.WaterProgram program,bool linearTarget=false,bool linearSwitch=false)
        {
            var code=new System.Text.StringBuilder(@"#version 460 core
layout(set=1,binding=0,std140) uniform LustreWater {
    vec4 _Stage0,_Stage1,_Stage2,_Stage3,_Stage4,_Stage5,_Flow01,_Flow2;
} f;
layout(location=0) in vec4 primary;
layout(location=1) in vec2 uv0;
layout(location=2) in vec2 uv1;
layout(location=3) in vec2 uv2;
layout(location=0) out vec4 result;
");
            int binding=0;
            foreach (int j in program.Maps.Keys.OrderBy(unit=>unit))
                code.AppendLine($"layout(set=0,binding={binding++}) uniform sampler2D _Water{j};");
            if (program.DualTint) code.Replace("vec2 uv2","vec3 uv2");
            bool reflected=program.Reflection!=null;
            bool prism=reflected && !program.SceneReflection;
            linearSwitch&=!prism;
            if (program.SceneReflection)
            {
                code.Replace("_Flow01,_Flow2;","_Flow01,_Flow2,_Light;");
                code.AppendLine("layout(location=4) in vec4 facing;");
            }
            if (reflected) code.AppendLine($"layout(set=0,binding={program.Maps.Count}) uniform sampler2D _Reflection;");
            // The global switch follows the material vectors (LocalPass: a block member that is no material property).
            if (linearSwitch) code.Replace("_Flow2;","_Flow2,"+LinearTarget+";").Replace("_Light;","_Light,"+LinearTarget+";");
            code.AppendLine("void main(){ vec4 prev=primary, buf=vec4(0), pending=vec4(0);");
            if (reflected)
            {
                code.AppendLine(program.SceneReflection ?
                    "vec4 secondary=vec4(0,0,0,1); vec2 angles=vec2(facing.x,dot(facing.yzw,f._Light.xyz));" :
                    "vec4 secondary=vec4(0,0,0,1); vec2 angles=vec2(primary.x,dot(primary.yzw,f._Flow2.xyz));");
                for (int c=0;c<3;c++)
                {
                    int input=(program.Inputs>>(24-c*4))&15;
                    if (input==0) continue;
                    if (input is not (2 or 3)) throw new InvalidDataException("Unsupported reflection input");
                    // The table's output scale (0x1d2; the Guardian of Alola giant halves its red table), clamped as the
                    // fragment lighting result is.
                    float scale=PcConvert.UltraWeather.WaterProgram.LutFactor(program.LutScale,c);
                    code.AppendLine(scale==1f
                        ? $"secondary[{c}]=texture(_Reflection,vec2(angles[{input-2}]*.5+.501953125,.5))[{c}];"
                        : System.FormattableString.Invariant(
                            $"secondary[{c}]=min(texture(_Reflection,vec2(angles[{input-2}]*.5+.501953125,.5))[{c}]*{scale:R},1.0);"));
                }
            }
            string[] offsets={"f._Flow01.xy","f._Flow01.zw","f._Flow2.xy"};
            foreach (int j in program.Maps.Keys.OrderBy(unit=>unit))
            {
                if ((uint)j>=offsets.Length) throw new InvalidDataException("Unsupported water texture unit");
                string uv="uv"+j+"+"+offsets[j];
                if (prism)
                {
                    var map=program.Maps[j];
                    var basis=program.Maps[0];
                    if (map.angle!=0 || basis.u==0 || basis.v==0 || map.x!=basis.x || map.y!=basis.y)
                        throw new InvalidDataException("Unsupported prism transform");
                    uv=System.FormattableString.Invariant($"uv0*vec2({map.u/basis.u:R},{map.v/basis.v:R})");
                }
                code.AppendLine($"vec4 tex{j}=texture(_Water{j},{uv});");
            }
            for (int i=0;i<6;i++)
            {
                int Slot(int field,int shift) => (program.Stages[i,field]>>shift)&15;
                string Term(int n,bool alpha)
                {
                    int source=Slot(0,4*n+(alpha?16:0));
                    string input=source switch {
                        2 when reflected=>"secondary",
                        1 when !prism=>"primary", // Battle backdrop lighting travels in vertex colour.
                        4 when prism && alpha && program.Maps.Count==1=>"vec4(1.0)",
                        0=>"primary", 3 or 4 or 5 when program.Maps.ContainsKey(source-3)=>"tex"+(source-3),
                        // A unit the material does not bind reads zero. Azahar's fragment generator emits "return
                        // vec4(0.0);" for a disabled sampler (its installed binary's strings; no source was at hand), so
                        // which units that covers is unconfirmed: a Lustre fit, and UnboundUnits names each program.
                        3 or 4 or 5=>"vec4(0.0)",
                        14 when program.ReadsTint(i)=>"vec4(uv2,1.0)",
                        13=>"buf",14=>"f._Stage"+i,15=>"prev",
                        _=>throw new InvalidDataException("Unknown water texture source")
                    };
                    int op=Slot(1,4*n+(alpha?12:0));
                    string channel=alpha ? (op>>1) switch {
                        0=>"a",1=>"r",2=>"g",3=>"b",_=>throw new InvalidDataException("Unknown alpha input")
                    } : (op>>1) switch {
                        0=>"rgb",1=>"aaa",2=>"rrr",4=>"ggg",6=>"bbb",
                        _=>throw new InvalidDataException("Unknown color input")
                    };
                    string value=input+"."+channel;
                    return (op&1)==0 ? value : "(1.0-"+value+")";
                }
                string Combine(bool alpha)
                {
                    int shift=alpha ? 16 : 0;
                    // Unused combiner selectors may refer to unbound units.
                    // Resolve only the operands read by the selected operation.
                    int mode=Slot(2,shift);
                    string a=Term(0,alpha), b=mode==0 ? null : Term(1,alpha),
                        c=mode is 4 or 8 or 9 ? Term(2,alpha) : null;
                    string expr=mode switch {
                        0=>a, 1=>$"{a}*{b}", 2=>$"{a}+{b}", 3=>$"{a}+{b}-.5", 4=>$"mix({b},{a},{c})",
                        5=>$"{a}-{b}", 8=>$"{a}*{b}+{c}", 9=>$"min({a}+{b},1.0)*{c}",
                        _=>throw new InvalidDataException("Unknown water combiner")
                    };
                    return $"clamp(({expr})*{1<<(Slot(4,shift)&3)}.0,0.0,1.0)";
                }
                code.AppendLine($"prev=vec4({Combine(false)},{Combine(true)}); buf=pending;");
                if (i<4 && (program.BufferMask&(0x100<<i))!=0) code.AppendLine("pending.rgb=prev.rgb;");
                if (i<4 && (program.BufferMask&(0x1000<<i))!=0) code.AppendLine("pending.a=prev.a;");
            }
            if (program.AlphaThreshold>=0)
                code.Append("if(prev.a<=").Append(program.AlphaThreshold).AppendLine(".0/255.0)discard;");
            // PICA combines encoded colours. Decode only on a linear target.
            // Scene UV2 offsets occupy xy, leaving w for the player's colour
            // space. The prism path has its own fixed output convention.
            if (prism || linearTarget || linearSwitch)
            {
                if (!prism) code.Append("if(").Append(linearTarget ? "f._Flow2.w>0.5" : "false")
                    .Append(linearSwitch ? "||f."+LinearTarget+".x>0.5" : "").Append(") ");
                code.AppendLine("prev.rgb=mix(prev.rgb/12.92,pow((prev.rgb+.055)/1.055,vec3(2.4)),greaterThan(prev.rgb,vec3(.04045)));");
            }
            code.AppendLine("result=prev; }");
            return code.ToString();
        }

        // The translated fragment can bake coverage into all three color
        // channels. Some glow programs then export zero alpha to preserve
        // the destination. Applying SrcAlpha again erases those programs.
        internal static (bool weighted,bool glow) Coverage(string glsl)
        {
            var match=Regex.Match(glsl,
                @"out_attr0\.x\s*=\s*(\w+)\s*\*\s*max\([^;]*;\s*"+
                @"out_attr0\.y\s*=\s*\1\s*\*\s*max\([^;]*;\s*"+
                @"out_attr0\.z\s*=\s*\1\s*\*\s*max\([^;]*;\s*"+
                @"out_attr0\.w\s*=\s*(\1|0\.0)\s*;");
            return (match.Success,match.Success && match.Groups[2].Value=="0.0");
        }

        // The last write is the path that draws. The earlier ones belong to
        // discarded fragments.
        internal static bool ZeroAlpha(string glsl)
        {
            var writes=Regex.Matches(glsl,@"out_attr0\.w\s*=\s*([^;]+);");
            return writes.Count>0 && writes[^1].Groups[1].Value.Trim()=="0.0";
        }

        // Such a layer still multiplies its light by one coverage value.
        // Hand that back as alpha: encoding the product would brighten every
        // soft edge, and Terastal's stacked glows would fill the screen with
        // white. Null when the three lanes share no factor.
        internal static string LightCoverage(string glsl)
        {
            const string max=@"max(\((?>[^()]+|\((?<d>)|\)(?<-d>))*(?(d)(?!))\))";
            var write=Regex.Match(glsl,@"out_attr0\.x\s*=\s*([^;]+);\s*out_attr0\.y\s*=\s*([^;]+);\s*"+
                @"out_attr0\.z\s*=\s*([^;]+);\s*out_attr0\.w\s*=\s*0\.0\s*;",RegexOptions.RightToLeft);
            if (!write.Success) return null;
            string factor=null;
            for (int lane=1;lane<=3;lane++)
            {
                string value=write.Groups[lane].Value.Trim();
                var product=Regex.Match(value,@"^(?<k>\w+)\s*\*\s*"+max+"$");
                if (!product.Success) product=Regex.Match(value,"^"+max+@"\s*\*\s*(?<k>\w+)$");
                if (!product.Success) product=Regex.Match(value,@"^fma\((?<k>\w+),\s*\(0\.0 - \("+max+@"\)\), -0\.0\)$");
                if (!product.Success || factor!=null && factor!=product.Groups["k"].Value) return null;
                factor=product.Groups["k"].Value;
            }
            string alpha=Regex.Replace(write.Value,@"0\.0(\s*;)$","clamp("+factor+", 0.0, 1.0)$1");
            return glsl.Remove(write.Index,write.Length).Insert(write.Index,alpha);
        }

        // The last write multiplies all three lanes by the alpha it exports.
        internal static bool Premultiplied(string glsl)
        {
            const string light=@"(?:\w+|max(\((?>[^()]+|\((?<d>)|\)(?<-d>))*(?(d)(?!))\)))";
            string Lane(char lane)=>@"out_attr0\."+lane+@"\s*=\s*(?:\k<a>\s*\*\s*"+light+"|"+light+@"\s*\*\s*\k<a>)\s*;\s*";
            var write=Regex.Match(glsl,@"out_attr0\.w\s*=\s*(\w+)\s*;",RegexOptions.RightToLeft);
            if (!write.Success) return false;
            string lanes=(Lane('x')+Lane('y')+Lane('z')).Replace(@"\k<a>",Regex.Escape(write.Groups[1].Value));
            return Regex.IsMatch(glsl.Substring(0,write.Index),lanes+"$");
        }

        // A subtractive projector can export signed, coverage-weighted
        // light with zero alpha. Unlike the dynamic variants this shape
        // has a single final signed path, including all three RGB lanes.
        internal static bool NegativeDecal(string glsl) => Regex.IsMatch(glsl,
            @"out_attr0\.x\s*=\s*fma\((\w+),\s*\(0\.0 - \(max\([^;]*, -0\.0\);\s*"+
            @"out_attr0\.y\s*=\s*fma\(\1,\s*\(0\.0 - \(max\([^;]*, -0\.0\);\s*"+
            @"out_attr0\.z\s*=\s*fma\(\1,\s*\(0\.0 - \(max\([^;]*, -0\.0\);\s*"+
            @"out_attr0\.w\s*=\s*0\.0\s*;\s*(?:return;\s*)?\}\s*$");

        // linearTarget: the GLSL float of the global switch (LinearTarget); null = always encode.
        internal static string Fragment(string value, bool additive, bool weighted=false, bool straight=false, bool restoreStraight=false,
            string linearTarget=null,bool negativeDecal=false)
        {
            // These programs write linear light. The battle renderer uses a
            // gamma target, so encode RGB after all fragment return paths.
            // Preweighted programs already emit radiance times coverage.
            // Encode that product once, including the low end of zero-alpha
            // glows. Unweighting and reapplying coverage after encoding
            // suppresses the faint ends of the rays and the narrow ribbon highlights.
            string body=Regex.Replace(value,@"\bvoid\s+main\s*\(\s*\)", "void particle_main()");
            if (body==value) throw new InvalidDataException("Missing particle fragment entry point");
            // A move with SrcAlpha blending needs the uncovered colour in
            // display space. Recover it in linear light, before the transfer
            // function. Zero-alpha glow passes use a different blend path.
            return body + @"
void main()
{
    particle_main();" + (restoreStraight ? @"
    out_attr0.rgb = out_attr0.a > 0.0 ? out_attr0.rgb / out_attr0.a : vec3(0.0);" : "") + ((straight || additive) && !weighted ? @"
    out_attr0.rgb *= clamp(out_attr0.a, 0.0, 1.0);" : "") + @"
    vec3 rgb = max(" + (negativeDecal ? "-" : "") + @"out_attr0.rgb, vec3(0.0));" + (linearTarget == null ? "" : @"
    if (" + linearTarget + @" > 0.5) out_attr0.rgb = " + (negativeDecal ? "rgb" :
                linearTarget + " > 1.5 ? mix(out_attr0.rgb, vec3(0.0), isnan(out_attr0.rgb)) : rgb") + @"; else") + @"
    out_attr0.rgb = mix(1.055 * pow(rgb, vec3(1.0/2.4)) - 0.055,
                        12.92 * rgb, lessThanEqual(rgb, vec3(0.0031308)));
}
";
        }
    }
}
