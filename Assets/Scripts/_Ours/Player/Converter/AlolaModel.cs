// PC platform layer: Alola GFModel skin, material and PICA vertex layout.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using static PcConvert.TrinityModel;

namespace PcConvert
{
    internal sealed partial class AlolaModel : BinaryReader
    {
        readonly TrinityModel model=new();
        bool effect;
        readonly Dictionary<string,float[]> transforms=new();
        long Pos { get => BaseStream.Position; set => BaseStream.Position=value; }
        AlolaModel(byte[] bytes) : base(new MemoryStream(bytes)) {}
        string Text(int length) => Encoding.ASCII.GetString(ReadBytes(length)).Split('\0')[0];
        double[] Vector() => new double[]{ReadSingle(),ReadSingle(),ReadSingle()};
        int Count(int max)
        {
            int n=ReadInt32();
            if ((uint)n>max) throw new InvalidDataException("Invalid GFModel count");
            return n;
        }

        internal static TrinityModel Load(byte[] b, bool staticEffect = false)
        {
            using var r=new AlolaModel(b) { effect=staticEffect };
            if (r.ReadUInt32()!=0x15122117) throw new InvalidDataException("Expected GFModel");
            r.Pos=32;
            for (int i=0;i<4;i++)
            {
                int n=r.Count(10000);
                r.Pos+=68*n;
            }
            r.Pos+=96;
            long skip=(long)r.ReadUInt32()+r.ReadUInt32();
            r.Pos+=8+skip;
            int bones=r.Count(2048);
            r.Pos+=12;
            var indices=new Dictionary<string,int>();
            if (bones == 0 && staticEffect) r.model.Bones.Add(new Bone { Name="root", Parent=-1 });
            for (int i=0;i<bones;i++)
            {
                string name=r.Text(r.ReadByte()), parent=r.Text(r.ReadByte());
                byte jointFlags=r.ReadByte();
                r.model.Bones.Add(new Bone { Name=name, Billboard=(byte)((jointFlags>>2)&3), Parent=indices.TryGetValue(parent,out int j) ? j : -1,
                    Scale=r.Vector(),Rotation=Rotation(r.Vector()),Translation=r.Vector() });
                indices.Add(name,i);
            }
            for (int p=(int)r.Pos;p<=b.Length-16;p++)
            {
                if (b[p]!='m' || BitConverter.ToInt32(b,p+12)!=-1) continue;
                string tag=Encoding.ASCII.GetString(b,p,8).TrimEnd('\0');
                if (tag!="material" && tag!="mesh") continue;
                r.Pos=p+8;
                int length=r.Count(b.Length-p-16);
                r.Pos=p+16;
                if (tag=="material") r.Material(b,p+16+length);
                else r.Mesh();
                p+=15+length;
            }
            return r.model;
        }

        // A texture unit in a material: the name's length and name (*.tga), the unit, the mapping, then 28 bytes of placement and
        // wrap. The name's hash comes before the length, and one of its bytes can pass for a length that ends at the same place.
        // The name would start with the rest of the hash then, and its texture would never be found (Pikipek's eyes, Mimikyu's
        // body); the true length among its characters gives it away.
        internal static bool TextureName(byte[] bytes,int p,int end)
        {
            int n=bytes[p], q=p+1+n;
            return n is >=5 and <=64 && q+30<=end && bytes[q]<=2 && BitConverter.ToUInt32(bytes,q-4)==0x6167742e &&
                Array.FindIndex(bytes,p+1,n,c=>c is <=32 or >=127)<0;
        }

        void Material(byte[] bytes,int end)
        {
            Pos+=4;
            string name=Text(ReadByte());
            Surface surface=null;
            for (int p=(int)Pos;p+36<=end;p++)
            {
                if (!TextureName(bytes,p,end)) continue;
                int n=bytes[p], q=p+1+n;
                Pos=q+2;
                // Scale, rotation, translation. The game subtracts the translation: Ultra Sun and Sword store the same raw UVs
                // and the same offsets for one species' eye, and Sword's shader subtracts them (GfModel.LayerUV). Added, the
                // sheet's quarter rows are swapped (a glare for the pinched eye of a hit). A battler's surfaces keep it negated,
                // as the Switch models do. The effect programs place their own maps.
                float[] Placement()
                {
                    var t=new[]{ReadSingle(),ReadSingle(),ReadSingle(),ReadSingle(),ReadSingle()};
                    if (!effect) { t[3]=0-t[3]; t[4]=0-t[4]; }
                    return t;
                }
                // Only unit zero supplies the baked UV transform. Sphere coordinates
                // are generated from the view normal, independently of those UVs.
                if (bytes[q]==0 && surface==null)
                {
                    transforms[name]=Placement();
                    model.Surfaces[name]=surface=new Surface { Shader="SSS", ColorTransform=transforms[name] };
                }
                else if (surface!=null && bytes[q]==2 && transforms.TryGetValue(name,out var baseUV))
                {
                    // Base UVs already include unit zero's tiling.
                    var bump=Placement();
                    float u=bump[0],v=bump[1],angle=bump[2],x=bump[3],y=bump[4];
                    if (baseUV[0]!=0 && baseUV[1]!=0 && angle==0 && baseUV[2]==0)
                    {
                        surface.Scalars["NormalU"]=u/baseUV[0];
                        surface.Scalars["NormalV"]=v/baseUV[1];
                        surface.Scalars["NormalX"]=u*(x-baseUV[3]);
                        surface.Scalars["NormalY"]=1-v/baseUV[1]-v*(y-baseUV[4]);
                    }
                }
                else
                {
                    var rest=Placement();
                    if (surface!=null && bytes[q]>0) surface.UnitTransforms.TryAdd(bytes[q],rest);
                }
                if (surface==null) continue;
                string key=bytes[q] switch { 0=>"BaseColorMap",1 when bytes[q+1]==2=>"SphereMap",2=>"NormalMap",_=>null };
                Address Mode() => ReadInt32() switch { 2=>Address.Repeat,3=>Address.Mirror,_=>Address.Clamp };
                if (key!=null && !surface.Maps.ContainsKey(key))
                    surface.Maps[key]=(Encoding.ASCII.GetString(bytes,p+1,n),Mode(),Mode());
                p=q+29;
            }
            // Torracat's inner flame has no texture, only constants and a rim (UltraSurfaces).
            if (surface==null) model.Surfaces.TryAdd(name,new Surface { Shader="SSS" });
        }

        Dictionary<int,uint> Commands(int length,Action<int,uint> record=null)
        {
            var regs=new Dictionary<int,uint>();
            long end=Pos+length;
            while (Pos+8<=end)
            {
                uint value=ReadUInt32(), header=ReadUInt32();
                int id=(int)(header&65535), n=(int)((header>>20)&2047);
                void Set(int key,uint val) { regs[key]=val; record?.Invoke(key,val); }
                Set(id,value);
                for (int i=1;i<=n;i++) Set(id+(header>>31==0 ? 0 : i),ReadUInt32());
                if (n%2!=0) Pos+=4;
            }
            Pos=end;
            return regs;
        }

        void Mesh()
        {
            Pos+=4;
            string shape=Text(68);
            Pos+=32;
            int n=Count(256);
            Pos+=20;
            var regs=new List<Dictionary<int,uint>>();
            var inputs=new List<PicaState>();
            do
            {
                int length=Count(1<<20), i=Count(4096), total=Count(4096);
                ReadUInt32();
                var state=new PicaState();
                inputs.Add(state);
                regs.Add(Commands(length,state.Write));
                if (i>=total-1) break;
            } while (regs.Count<=4096);
            var subs=new List<(string name,byte[] palette,int nv,int ni,int vl,int il)>();
            for (int i=0;i<n;i++)
            {
                Pos+=4;
                string name=Text(Count(256));
                int count=ReadByte();
                var palette=ReadBytes(31);
                subs.Add((name,palette.AsSpan(0,count).ToArray(),Count(500000),Count(3000000),Count(32<<20),Count(16<<20)));
            }
            for (int i=0;i<n;i++)
            {
                var (name,palette,nv,ni,vl,il)=subs[i];
                long start=Pos;
                var part=Vertices(regs[i*3],shape,name,palette,nv,ni,vl,fixedInputs:inputs[i*3]);
                Pos=start+vl;
                bool wide=regs[i*3+2][0x227]>>31!=0;
                if (ni*(wide ? 2 : 1)>il) throw new InvalidDataException("Truncated triangle list");
                for (int j=0;j<part.Indices.Length;j++)
                {
                    int index=wide ? ReadUInt16() : ReadByte();
                    if (index>=nv) throw new InvalidDataException("Invalid triangle");
                    part.Indices[j]=index;
                }
                Pos=start+vl+il;
                model.Parts.Add(part);
            }
        }

        Part Vertices(Dictionary<int,uint> cmd,string shape,string name,byte[] palette,int nv,int ni,int vl,PicaState state=null,
            PicaState fixedInputs=null)
        {
            var part=new Part { Shape=shape,Material=name,Position=new float[nv*3],Normal=new float[nv*3],
                UV=new float[nv*2],Weights=new float[nv*4],Joints=new int[nv*4],Indices=new int[ni-ni%3] };
            long start=Pos;

            ulong Pair(int id) => cmd[id] | ((ulong)cmd[id+1]<<32);
            ulong fmt=Pair(0x201), layout=Pair(0x204), perm=Pair(0x2bb);
            int stride=(int)((layout>>48)&255);
            if (stride==0 || stride*nv>vl) throw new InvalidDataException("Invalid vertex stride");
            int offset=0;
            for (int k=0;k<(int)(layout>>60);k++)
            {
                int a=(int)(layout>>(4*k))&15;
                if (a>=12) { offset+=4*(a-11); continue; }
                int format=(int)(fmt>>(a*4))&15, semantic=(int)(perm>>(a*4))&15;
                int type=format&3, width=type<2 ? 1 : type==2 ? 2 : 4, size=1+(format>>2);
                offset=(offset+width-1)&-width;
                for (int v=0;v<nv;v++)
                {
                    Pos=start+v*stride+offset;
                    for (int j=0;j<size;j++)
                    {
                        float x=type switch { 0=>ReadSByte(),1=>ReadByte(),2=>ReadInt16(),_=>ReadSingle() };
                        switch (semantic)
                        {
                            case 0 when j<3: part.Position[v*3+j]=x; break;
                            case 1 when j<3: part.Normal[v*3+j]=x; break;
                            case 3 when effect:
                                part.VertexColors??=new float[nv*4];
                                part.VertexColors[v*4+j]=type==1 ? x/255f : x;
                                break;
                            case 4 when j<2: part.UV[v*2+j]=x; break;
                            case 5 when j<2:
                                part.SecondUV??=new float[nv*2];
                                part.SecondUV[v*2+j]=x;
                                break;
                            case 7: part.Joints[v*4+j]=(int)x; break;
                            case 8: part.Weights[v*4+j]=x; break;
                        }
                    }
                }
                offset+=size*width;
            }
            if (state!=null) state.Apply(part,nv,perm,fmt);
            // An effect mesh without a colour stream takes the colour its command list fixes for the input (PICA fixed vertex
            // attribute, float24 like every fixed input), not white: the Guardian of Alola giant's (0,0,0,255) leaves its program
            // the constant yellow it adds the vertex colour to. The values are on the byte stream's scale (the program scales
            // both alike: white is 255,255,255,255). Lustre fit: the absolute value and the saturate to 0..1 (696's ring sets
            // alpha 2550) follow a recollection of how Citra treats vertex colours before interpolation; neither Citra's
            // source nor hardware was checked.
            if (effect && part.VertexColors==null && fixedInputs?.Fixed(3,perm,fmt) is float[] color)
            {
                part.VertexColors=new float[nv*4];
                for (int v=0;v<nv;v++)
                    for (int j=0;j<4;j++) part.VertexColors[v*4+j]=Math.Min(Math.Abs(color[j])/255f,1f);
            }
            if (effect) part.DetailUV=(float[])part.UV.Clone();
            for (int v=0;v<nv;v++)
            {
                int b=v*4;
                float sum=0;
                for (int j=b;j<b+4;j++) sum+=part.Weights[j];
                if (sum==0) { part.Weights[b]=1; sum=1; }
                for (int j=b;j<b+4;j++)
                {
                    int index=part.Joints[j];
                    part.Joints[j]=palette.Length==0 ? 0 : palette[(uint)index<palette.Length ? index : 0];
                    if (part.Joints[j]>=model.Bones.Count) throw new InvalidDataException("Invalid skin palette");
                    part.Weights[j]/=sum;
                }
                if (transforms.TryGetValue(name,out var t))
                {
                    double u=part.UV[2*v]+t[3], y=part.UV[2*v+1]+t[4];
                    part.UV[2*v]=(float)(t[0]*(u*Math.Cos(t[2])-y*Math.Sin(t[2])));
                    part.UV[2*v+1]=(float)(t[1]*(u*Math.Sin(t[2])+y*Math.Cos(t[2])));
                }
            }
            return part;
        }

        // Where the iris may show. The iris material names a texture in its third unit whose alpha is set inside the open eye of
        // each cell and empty on lids and skin (the eye's normal map, or the sheet itself). Kept beside the eye sheet, texel for
        // texel, as the cover the sheet lays over its iris.
        const string Window="IrisWindow:";

        /// <summary>The eye surfaces that draw an iris under their sheet, given the names of the colour textures.</summary>
        internal static HashSet<string> LayeredEyes(byte[] bytes,ISet<string> sheets)
        {
            var model=Load(bytes);
            LayerEyes(model,model.Surfaces.Where(s=>s.Value.Maps.TryGetValue("BaseColorMap",out var map) && sheets.Contains(map.File))
                .ToDictionary(s=>s.Key,_=>new TrinityTexture(1,1,new byte[4])));
            return model.Surfaces.Where(s=>s.Value.IrisSources is { Length:>0 }).Select(s=>s.Key).ToHashSet();
        }

        internal static void IrisWindows(byte[] bytes,Dictionary<string,TrinityTexture> maps,Func<string,TrinityTexture> resolve)
        {
            var model=Load(bytes);
            LayerEyes(model,maps.ToDictionary(m=>m.Key,m=>new TrinityTexture(m.Value.Width,m.Value.Height,(byte[])m.Value.Pixels.Clone())));
            foreach (var (name,surface) in model.Surfaces)
                if (surface.IrisSources is { Length:>0 } sources && maps.TryGetValue(name,out var sheet) &&
                    IrisWindow(surface,model.Surfaces[sources[0]],sheet.Width,sheet.Height,resolve) is TrinityTexture window)
                    maps[Window+name]=window;
        }

        internal static TrinityTexture IrisWindow(Surface eye,Surface iris,int width,int height,Func<string,TrinityTexture> resolve)
        {
            if (!iris.Maps.TryGetValue("NormalMap",out var map) || !iris.Scalars.ContainsKey("NormalU") ||
                eye.ColorTransform[0]==0 || eye.ColorTransform[1]==0 || eye.ColorTransform[2]!=0 ||
                resolve(map.File) is not TrinityTexture mask) return null;
            bool open=false,shut=false;
            for (int i=3;i<mask.Pixels.Length;i+=4) { open|=mask.Pixels[i]>=128; shut|=mask.Pixels[i]<128; }
            if (!open || !shut) return null;
            // both meshes carry the same UVs before their materials place them: sheet -> UVs -> iris -> mask
            float Place(float x,int axis) => (x/eye.ColorTransform[axis]-eye.ColorTransform[3+axis]+iris.ColorTransform[3+axis])*
                iris.ColorTransform[axis]*iris.Scalars[axis==0 ? "NormalU" : "NormalV"]+
                (axis==0 ? iris.Scalars["NormalX"] : 1-iris.Scalars["NormalV"]-iris.Scalars["NormalY"]);
            static int Texel(float x,int n,Address mode)
            {
                int i=(int)MathF.Floor(x*n);
                if (mode==Address.Clamp) return Math.Clamp(i,0,n-1);
                int period=mode==Address.Mirror ? 2*n : n;
                i=(i%period+period)%period;
                return i<n ? i : period-1-i;
            }
            var pixels=new byte[width*height*4];
            for (int y=0;y<height;y++)
            for (int x=0;x<width;x++)
            {
                int u=Texel(Place((x+.5f)/width,0),mask.Width,map.U), v=Texel(Place((y+.5f)/height,1),mask.Height,map.V);
                pixels[(y*width+x)*4+3]=mask.Pixels[(v*mask.Width+u)*4+3];
            }
            return new TrinityTexture(width,height,pixels);
        }

        // The handheld uses a stencil for the iris. Port neutral.iris_layer_3ds
        // to the battle shader's second UV set, with the lid in front.
        internal static void LayerEyes(TrinityModel model,Dictionary<string,TrinityTexture> maps)
        {
            Part[] Find(string tag) => model.Parts.Where(p=>maps.ContainsKey(p.Material) && model.Programs?.ContainsKey(p.Material)!=true &&
                p.Material.Contains(tag,StringComparison.OrdinalIgnoreCase)).ToArray();
            var irises=Find("iris");
            var eyes=Find("eye");
            if (irises.Length==0 || eyes.Length==0) return;
            var points=irises.SelectMany(p=>p.Indices.Distinct().OrderBy(v=>v).Select(v=>(p,v))).ToArray();
            if (points.Length==0) return;
            var transfers=new List<(Part eye,float[] uv,HashSet<string> sources)>();
            var transferred=new HashSet<Part>();
            foreach (var eye in eyes)
            {
                var sources=new HashSet<string>();
                var uv=Enumerable.Repeat(.5f,eye.UV.Length).ToArray();
                foreach (int v in eye.Indices.Distinct())
                {
                    float best=float.PositiveInfinity;
                    Part matched=null;
                    foreach (var (part,index) in points)
                    {
                        float Delta(int axis) => eye.Position[v*3+axis]-part.Position[index*3+axis];
                        float x=Delta(0),y=Delta(1),z=Delta(2);
                        float distance=x*x+y*y+z*z;
                        if (distance>.25f || distance>=best) continue;
                        best=distance;
                        matched=part;
                        uv[2*v]=part.UV[2*index];
                        uv[2*v+1]=part.UV[2*index+1];
                    }
                    if (matched!=null) { sources.Add(matched.Material); transferred.Add(matched); }
                }
                if (sources.Count!=0) transfers.Add((eye,uv,sources));
            }
            // Several parts may share a texture. Leave the original layers intact
            // unless every iris has a replacement, before editing any shared pixels.
            if (!irises.All(transferred.Contains)) return;
            var prepared=new HashSet<string>();
            foreach (var (eye,uv,sources) in transfers)
            {
                eye.IrisUV=uv;
                var surface=model.Surfaces[eye.Material];
                surface.IrisSources=(surface.IrisSources??Array.Empty<string>()).Union(sources).ToArray();
                if (!prepared.Add(eye.Material)) continue;
                var pixels=maps[eye.Material].Pixels;
                if (maps.TryGetValue(Window+eye.Material,out var window) && window.Pixels.Length==pixels.Length)
                {
                    for (int i=3;i<pixels.Length;i+=4) pixels[i]=(byte)(255-window.Pixels[i]);
                    continue;
                }
                // without one, the sheet's white stands for the open eye
                for (int i=0;i<pixels.Length;i+=4)
                {
                    int low=Math.Min(pixels[i],Math.Min(pixels[i+1],pixels[i+2]));
                    pixels[i+3]=(byte)Math.Clamp((210-low)*255/60,0,255);
                }
            }
            foreach (string name in irises.Select(p=>p.Material).Distinct())
            {
                var pixels=maps[name].Pixels;
                for (int i=0;i<pixels.Length;i+=4)
                {
                    int a=pixels[i+3];
                    for (int j=i;j<i+3;j++) pixels[j]=(byte)((pixels[j]*a+255*(255-a)+127)/255);
                    pixels[i+3]=255;
                }
            }
            model.Parts.RemoveAll(p=>irises.Contains(p));
        }

        internal static Dictionary<string,TrinityTexture> Textures(byte[][] entries,bool masks=false)
        {
            var images=new Dictionary<string,TrinityTexture>();
            foreach (var bytes in entries)
            {
                if (bytes.Length<128 || BitConverter.ToUInt32(bytes,0)!=0x15041213) continue;
                string name=Encoding.ASCII.GetString(bytes,40,64).Split('\0')[0];
                int w=BitConverter.ToUInt16(bytes,104), h=BitConverter.ToUInt16(bytes,106), channels=BitConverter.ToUInt16(bytes,108);
                if (masks && channels==35)
                {
                    images[name]=Pixels(bytes,128,w,h,2,true);
                    continue;
                }
                if (channels is not (2 or 3 or 4)) continue;
                images[name]=Pixels(bytes,128,w,h,channels);
            }
            return images;
        }

        internal static TrinityTexture Pixels(byte[] bytes,int start,int w,int h,int channels,bool luminanceAlpha=false)
        {
            if (w*h<=0 || w>4096 || h>4096 || w%8!=0 || h%8!=0 || start<0 || start>bytes.Length-w*h*channels)
                throw new InvalidDataException("Invalid GFTexture");
            var rgba=new byte[w*h*4];
            // Morton order within 8x8 tiles, ABGR with the bottom row first.
            static int Coord(int p) => (p&1)|((p>>1)&2)|((p>>2)&4);
            for (int p=0;p<w*h;p++)
            {
                int x=p/64%(w/8)*8+Coord(p), y=p/64/(w/8)*8+Coord(p>>1);
                int dst=4*((h-1-y)*w+x), src=start+(p+1)*channels;
                rgba[dst+3]=255;
                if (luminanceAlpha)
                {
                    rgba[dst]=rgba[dst+1]=rgba[dst+2]=bytes[src-1];
                    rgba[dst+3]=bytes[src-2];
                }
                else if (channels==2)
                {
                    int rgb=BitConverter.ToUInt16(bytes,src-2);
                    rgba[dst]=(byte)((rgb>>11)*255/31);
                    rgba[dst+1]=(byte)(((rgb>>5)&63)*255/63);
                    rgba[dst+2]=(byte)((rgb&31)*255/31);
                }
                else for (int j=0;j<channels;j++) rgba[dst+j]=bytes[src-1-j];
            }
            return new TrinityTexture(w,h,rgba);
        }
    }
}
