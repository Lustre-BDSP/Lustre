// PC platform layer: surfaces of Sun/Moon and Ultra Sun/Moon battle models that are more than a colour sheet.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Program = PcConvert.UltraWeather.WaterProgram;

namespace PcConvert
{
    /// <summary>Most battle surfaces of the 3DS games are an opaque colour sheet under the game's light; they draw with BDSP's own
    /// battle shader. The rest say more in their combiner program (PICA200): a cell one looks through (Solosis), light added to
    /// the picture (Zygarde's eyes), a flame cut out by the stencil of its core (Braixen's branch), a colour that comes from
    /// constants and masks. Those keep their program. PcUltraSurface.shader runs it, except where an opaque body only mixes
    /// its sheets (Marshadow): there the mix is baked and the body stays under the same light as its other surfaces.</summary>
    internal static class UltraSurfaces
    {
        internal const int Opaque=0x01010000, Blended=0x76760000, Additive=0x16160000, Multiplied=0x08040000;
        internal enum Kind : byte { Run=1, Bake=2 }
        const string Raw="Raw:";

        static bool PlainFormat(int format) => format is 2 or 3 or 4;

        /// <summary>The sources a combiner stage reads, as (stage, source) pairs; operands its operation ignores are left out.</summary>
        internal static IEnumerable<int> Sources(Program p)
        {
            for (int i=0;i<6;i++)
                foreach (int shift in new[]{0,16})
                {
                    int mode=(p.Stages[i,2]>>shift)&15, operands=mode==0 ? 1 : mode is 4 or 8 or 9 ? 3 : 2;
                    for (int n=0;n<operands;n++) yield return (p.Stages[i,0]>>(4*n+shift))&15;
                }
        }

        static bool Reads(Program p,int unit) => Sources(p).Contains(3+unit);

        // Many bodies write a stencil value no surface of the model asks for. It matters for flames: the core writes a value and
        // the flame draws where it finds it.
        static HashSet<string> Stenciled(IEnumerable<KeyValuePair<string,Program>> programs)
        {
            var on=programs.Where(p=>(p.Value.StencilTest&1)!=0).ToArray();
            static int Value(Program p) => (p.StencilTest>>16)&255;
            static bool Tests(Program p) => ((p.StencilTest>>4)&7)!=1;
            var asked=on.Where(p=>Tests(p.Value)).Select(p=>Value(p.Value)).ToHashSet();
            return on.Where(p=>Tests(p.Value) || asked.Contains(Value(p.Value))).Select(p=>p.Key).ToHashSet();
        }

        /// <summary>The surfaces that keep their program, and how. formats: image name to its GFTexture format; layered: eyes that
        /// draw an iris under their sheet; sliding: surfaces whose clips move a texture over another (Marshadow's other colours).</summary>
        internal static Dictionary<string,Kind> Choose(TrinityModel model,Dictionary<string,Program> programs,
            Dictionary<string,int> formats,ISet<string> layered,ISet<string> sliding)
        {
            var result=new Dictionary<string,Kind>();
            var drawn=model.Parts.Select(p=>p.Material).ToHashSet();
            var stenciled=Stenciled(programs.Where(p=>drawn.Contains(p.Key)));
            foreach (string name in drawn)
            {
                if (!programs.TryGetValue(name,out var p) || layered.Contains(name)) continue;
                bool sheet=p.Maps.TryGetValue(0,out var map) && PlainFormat(formats.GetValueOrDefault(map.image,-1));
                // An iris is drawn through its eye's window (AlolaModel.LayerEyes).
                bool solid=p.Blend==Opaque && !stenciled.Contains(name);
                if (sheet && (solid || name.Contains("iris",StringComparison.OrdinalIgnoreCase))) continue;
                bool lit=Sources(p).Any(s=>s==2);
                bool flat=solid && lit && !sliding.Contains(name) && !model.Surfaces[name].Maps.ContainsKey("SphereMap") &&
                    p.Maps.All(m=>!Reads(p,m.Key) || p.Mapping[m.Key]==0 && p.UvSet[m.Key]==0 && m.Value.angle==0 && Whole(m.Value.u) && Whole(m.Value.v));
                result.Add(name,flat ? Kind.Bake : Kind.Run);
            }
            return result;
            static bool Whole(float x) => x!=0 && x==MathF.Round(x);
        }

        /// <summary>The program's colour in full light, seen straight on, over one period of the mesh's own UVs.</summary>
        internal static TrinityTexture Bake(Program p,Func<string,TrinityTexture> image)
        {
            var maps=p.Maps.Where(m=>Reads(p,m.Key)).ToDictionary(m=>m.Key,m=>(map:m.Value,tex:image(m.Value.image) ??
                throw new InvalidDataException("Missing surface texture "+m.Value.image)));
            int w=8,h=8;
            foreach (var (map,tex) in maps.Values)
            {
                w=Math.Max(w,(int)(tex.Width*Math.Abs(map.u)));
                h=Math.Max(h,(int)(tex.Height*Math.Abs(map.v)));
            }
            w=Math.Min(w,1024); h=Math.Min(h,1024);
            var pixels=new byte[w*h*4];
            var units=new float[3][];
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
            {
                foreach (var (unit,(map,tex)) in maps)
                {
                    int u=Texel(map.u*((x+.5f)/w-map.x),tex.Width,map.wrapU), v=Texel(map.v*((y+.5f)/h-map.y),tex.Height,map.wrapV);
                    int at=(v*tex.Width+u)*4;
                    units[unit]=new[]{tex.Pixels[at]/255f,tex.Pixels[at+1]/255f,tex.Pixels[at+2]/255f,tex.Pixels[at+3]/255f};
                }
                var colour=Run(p,units);
                for (int c=0;c<4;c++) pixels[(y*w+x)*4+c]=(byte)(colour[c]*255+.5f);
                pixels[(y*w+x)*4+3]=255;
            }
            return new TrinityTexture(w,h,pixels);
        }

        static int Texel(float x,int n,int wrap)
        {
            int i=(int)MathF.Floor(x*n);
            if (wrap<2) return Math.Clamp(i,0,n-1);
            int period=wrap==3 ? 2*n : n;
            i=(i%period+period)%period;
            return i<n ? i : period-1-i;
        }

        // The light tables' red and blue channels mix shadow and light, green is the highlight. Rim, highlight and the light
        // from behind (the vertex colour, PcUltraSurface.shader) are nothing on a face turned to the viewer.
        static readonly float[] lit={1,0,1,1}, none=new float[4], one={1,1,1,1};

        internal static float[] Run(Program p,float[][] units,float[] edge=null,float[] tables=null)
        {
            edge??=none; tables??=lit;
            float[] previous=edge, buffer=none, pending=new float[4];
            for (int i=0;i<6;i++)
            {
                int stage=i, packed=p.Stages[i,3];
                var constant=new float[4];
                for (int c=0;c<4;c++) constant[c]=((packed>>(8*c))&255)/255f;
                float[] Source(int s) => s switch { 0=>edge, 1=>one, 2=>tables, 3 or 4 or 5=>units[s-3] ?? none, 13=>buffer, 14=>constant,
                    15=>previous, _=>throw new InvalidDataException("Unknown surface source") };
                float Operand(int n,int c)
                {
                    bool alpha=c==3;
                    var source=Source((p.Stages[stage,0]>>(4*n+(alpha ? 16 : 0)))&15);
                    int op=(p.Stages[stage,1]>>(4*n+(alpha ? 12 : 0)))&(alpha ? 7 : 15);
                    int channel=alpha ? (op>>1) switch { 0=>3, var k=>k-1 } : (op>>1) switch { 0=>c, 1=>3, 2=>0, 4=>1, 6=>2,
                        _=>throw new InvalidDataException("Unknown surface operand") };
                    return (op&1)==0 ? source[channel] : 1-source[channel];
                }
                var next=new float[4];
                for (int c=0;c<4;c++)
                {
                    int shift=c==3 ? 16 : 0, mode=(p.Stages[i,2]>>shift)&15;
                    float a=Operand(0,c), b=mode==0 ? 0 : Operand(1,c), d=mode is 4 or 8 or 9 ? Operand(2,c) : 0;
                    float value=mode switch { 0=>a, 1=>a*b, 2=>a+b, 3=>a+b-.5f, 4=>a*d+b*(1-d), 5=>a-b, 8=>a*b+d, 9=>Math.Min(a+b,1)*d,
                        _=>throw new InvalidDataException("Unknown surface combiner") };
                    next[c]=Math.Clamp(value*(1<<((p.Stages[i,4]>>shift)&3)),0,1);
                }
                previous=next;
                buffer=(float[])pending.Clone();
                if (i>=4) continue;
                if ((p.BufferMask&(0x100<<i))!=0) for (int c=0;c<3;c++) pending[c]=next[c];
                if ((p.BufferMask&(0x1000<<i))!=0) pending[3]=next[3];
            }
            return previous;
        }

        /// <summary>Every texture of a pack, whatever its format, with its GFTexture format.</summary>
        internal static Dictionary<string,(TrinityTexture image,int format)> Textures(byte[][] entries)
        {
            var result=new Dictionary<string,(TrinityTexture,int)>();
            foreach (var bytes in entries)
            {
                if (bytes.Length<128 || BitConverter.ToUInt32(bytes,0)!=0x15041213) continue;
                string name=System.Text.Encoding.ASCII.GetString(bytes,40,64).Split('\0')[0];
                result[name]=(UltraWeather.Texture(bytes,0).Upright(),BitConverter.ToUInt16(bytes,108));
            }
            return result;
        }

        /// <summary>Import: the textures the kept programs read, and the baked sheets.</summary>
        internal static void Store(Dictionary<string,Kind> kept,Dictionary<string,Program> programs,Dictionary<string,TrinityTexture> maps,
            Func<string,TrinityTexture> image)
        {
            foreach (var (name,kind) in kept)
            {
                var p=programs[name];
                if (kind==Kind.Bake)
                {
                    maps[name]=Bake(p,image);
                    maps[Raw+name]=new TrinityTexture(1,1,new byte[4]);
                    continue;
                }
                // The colour fit is made for skin. Light that is added must stay black where it ends, and an environment as it is.
                if (p.Blend==Additive || p.Mapping[0]==2) maps.Remove(name);
                foreach (var (unit,map) in p.Maps)
                    if (Reads(p,unit)) maps[map.image]=image(map.image) ?? throw new InvalidDataException("Missing surface texture "+map.image);
            }
        }

        /// <summary>See-through surfaces draw one over the other as the model orders them: Lampent's eyes after its glass.</summary>
        internal static void Arrange(TrinityModel model,byte[] mesh)
        {
            var order=UltraDrawOrder.Read(mesh);
            int next=0;
            foreach (string name in model.Parts.Select(p=>p.Material).Distinct()
                .Where(n=>model.Programs.TryGetValue(n,out var p) && p.Blend!=Opaque).OrderBy(n=>order.GetValueOrDefault(n)))
                model.Programs[name].Order=next++;
        }

        /// <summary>Load: a baked sheet covers the mesh's own UVs, not those of its first texture unit; a program that reads the
        /// mesh's second UV set gets it in the iris channel.</summary>
        internal static void Unplace(TrinityModel model,Dictionary<string,TrinityTexture> maps)
        {
            if (model.Programs!=null)
                foreach (var part in model.Parts)
                    if (model.Programs.TryGetValue(part.Material,out var program) && program.UvSet.Contains(1)) part.IrisUV=part.SecondUV;
            foreach (string key in maps.Keys.Where(k=>k.StartsWith(Raw,StringComparison.Ordinal)).ToArray())
            {
                string name=key.Substring(Raw.Length);
                maps.Remove(key);
                var t=model.Surfaces[name].ColorTransform;
                foreach (var part in model.Parts.Where(p=>p.Material==name))
                {
                    part.UV=(float[])part.UV.Clone();
                    for (int i=0;i<part.UV.Length;i++) part.UV[i]=part.UV[i]/t[i&1]-t[3+(i&1)];
                }
                model.Surfaces[name].ColorTransform=new[]{1f,1f,0f,t[3],t[4]};
                model.Surfaces[name].Maps["BaseColorMap"]=(name,TrinityModel.Address.Repeat,TrinityModel.Address.Repeat);
            }
        }

        /// <summary>Where unit `unit` reads its texture, in the coordinates of the mesh's first UV set (scaled and moved by unit
        /// zero at rest): scale and offset. first, own: the offsets subtracted by unit zero at rest and by this unit now.</summary>
        internal static (float su,float sv,float ou,float ov) Place(Program p,int unit,float x,float y)
        {
            var map=p.Maps[unit];
            if (p.Mapping[unit]==2 || p.UvSet[unit]!=0 || !p.Maps.TryGetValue(0,out var first) || first.u==0 || first.v==0)
                return (map.u,map.v,-map.u*x,-map.v*y);
            return (map.u/first.u,map.v/first.v,map.u*(first.x-x),map.v*(first.y-y));
        }
    }
}
