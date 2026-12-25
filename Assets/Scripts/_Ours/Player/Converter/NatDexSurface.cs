// PC platform layer: carry detail between locally supplied rest poses.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using static PcConvert.TrinityModel;

namespace PcConvert
{
    // The two games have different UV islands. Match in centimetres, then
    // sample through the donor's own material and addressing modes.
    internal sealed class NatDexSurface
    {
        readonly struct Face
        {
            public readonly Vector3 A, B, C, Normal;
            public readonly Vector2 U, V, W;
            public readonly string Material;
            public readonly Address X, Y;

            public Face(Part p, int i, Address x, Address y)
            {
                Vector3 Point(int n) => new Vector3(p.Position[3*n],p.Position[3*n+1],p.Position[3*n+2]);
                Vector2 UV(int n) => new Vector2(p.UV[2*n],p.UV[2*n+1]);
                int a=p.Indices[i], b=p.Indices[i+1], c=p.Indices[i+2];
                A=Point(a); B=Point(b); C=Point(c);
                U=UV(a); V=UV(b); W=UV(c);
                Normal=Vector3.Normalize(Vector3.Cross(B-A,C-A));
                Material=p.Material;
                X=x; Y=y;
            }

            // Barycentric weights of the closest point, including the three
            // edge regions where a perpendicular projection misses the face.
            public Vector2 Closest(Vector3 p)
            {
                var ab=B-A; var ac=C-A;
                float d1=Vector3.Dot(ab,p-A), d2=Vector3.Dot(ac,p-A);
                if (d1<=0 && d2<=0) return Vector2.Zero;
                float d3=Vector3.Dot(ab,p-B), d4=Vector3.Dot(ac,p-B);
                if (d3>=0 && d4<=d3) return Vector2.UnitX;
                float vc=d1*d4-d3*d2;
                if (vc<=0 && d1>=0 && d3<=0) return new Vector2(d1/(d1-d3),0);
                float d5=Vector3.Dot(ab,p-C), d6=Vector3.Dot(ac,p-C);
                if (d6>=0 && d5<=d6) return Vector2.UnitY;
                float vb=d5*d2-d1*d6;
                if (vb<=0 && d2>=0 && d6<=0) return new Vector2(0,d2/(d2-d6));
                float va=d3*d6-d5*d4;
                if (va<=0 && d4>=d3 && d5>=d6)
                {
                    float t=(d4-d3)/(d4-d3+d5-d6);
                    return new Vector2(1-t,t);
                }
                return new Vector2(vb,vc)/(va+vb+vc);
            }
        }

        static IEnumerable<Face> Faces(TrinityModel model, string key=null)
        {
            foreach (var p in model.Parts)
            {
                if (p.Material.Contains("eye",StringComparison.OrdinalIgnoreCase)
                    || !model.Surfaces[p.Material].Maps.TryGetValue("BaseColorMap",out var map)
                    || key!=null && p.Material!=key) continue;
                for (int i=0;i+2<p.Indices.Length;i+=3)
                {
                    var f=new Face(p,i,map.U,map.V);
                    if (float.IsFinite(f.Normal.X)) yield return f;
                }
            }
        }

        readonly Dictionary<(int,int,int),List<Face>> grid=new();
        readonly Dictionary<string,TrinityTexture> colors;
        readonly Dictionary<string,TrinityTexture> openness=new();
        static int Cell(float x) => (int)MathF.Floor(x/6);

        internal NatDexSurface(TrinityModel donor,Dictionary<string,TrinityTexture> maps,
            Dictionary<string,TrinityTexture> effects=null)
        {
            colors=maps;
            if (effects!=null)
                foreach (var pair in donor.Surfaces)
                {
                    var slots=pair.Value.Maps;
                    if ((slots.TryGetValue("AOMap",out var ao) || slots.TryGetValue("OcclusionMap",out ao))
                        && effects.TryGetValue(ao.File,out var tex)) openness[pair.Key]=tex;
                }
            foreach (var f in Faces(donor))
            {
                var lo=Vector3.Min(f.A,Vector3.Min(f.B,f.C))-new Vector3(3);
                var hi=Vector3.Max(f.A,Vector3.Max(f.B,f.C))+new Vector3(3);
                if (!(lo.Length()<1000 && hi.Length()<1000 && (hi-lo).Length()<160)) continue;
                for (int x=Cell(lo.X);x<=Cell(hi.X);x++)
                for (int y=Cell(lo.Y);y<=Cell(hi.Y);y++)
                for (int z=Cell(lo.Z);z<=Cell(hi.Z);z++)
                {
                    if (!grid.TryGetValue((x,y,z),out var list)) grid[(x,y,z)]=list=new();
                    list.Add(f);
                }
            }
        }

        static float Wrap(float t,Address mode)
        {
            if (mode==Address.Clamp) return Math.Clamp(t,0,1);
            if (mode==Address.Repeat) return t-MathF.Floor(t);
            t-=2*MathF.Floor(t/2);
            return t>1 ? 2-t : t;
        }

        static Vector3 Pixel(TrinityTexture image,int x,int y)
        {
            int i=4*(Math.Clamp(y,0,image.Height-1)*image.Width+Math.Clamp(x,0,image.Width-1));
            var p=image.Pixels;
            return new Vector3(p[i],p[i+1],p[i+2]);
        }

        internal static Vector3 Sample(TrinityTexture image,Vector2 uv,Address horizontal,Address vertical)
        {
            float u=Wrap(uv.X,horizontal)*image.Width-.5f,v=Wrap(uv.Y,vertical)*image.Height-.5f;
            int x=(int)MathF.Floor(u),y=(int)MathF.Floor(v);
            // After Wrap only the adjacent taps can cross the seam. A mirrored
            // edge repeats its last texel, which Pixel already handles by clamping.
            static int Tap(int i,int size,Address mode)=>mode==Address.Repeat ? (i+size)%size : i;
            Vector3 Fetch(int i,int j)=>Pixel(image,Tap(i,image.Width,horizontal),Tap(j,image.Height,vertical));
            Vector3 Row(int j)=>Vector3.Lerp(Fetch(x,j),Fetch(x+1,j),u-x);
            return Vector3.Lerp(Row(y),Row(y+1),v-y);
        }

        bool Project(Vector3 point,Vector3 normal,out Vector3 result,out byte occlusion)
        {
            result=default;
            occlusion=0;
            if (!grid.TryGetValue((Cell(point.X),Cell(point.Y),Cell(point.Z)),out var list)) return false;
            float best=9;
            Face hit=default;
            Vector2 uv=default;
            foreach (ref readonly var f in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list))
            {
                var b=f.Closest(point);
                float d=Vector3.DistanceSquared(point,f.A+(f.B-f.A)*b.X+(f.C-f.A)*b.Y);
                if (!(d<best)) continue;
                hit=f; best=d;
                uv=f.U+(f.V-f.U)*b.X+(f.W-f.U)*b.Y;
                if (d<1e-8f) break;
            }
            if (best>=9 || Math.Abs(Vector3.Dot(hit.Normal,normal))<.3f
                || !colors.TryGetValue(hit.Material,out var tex)) return false;
            result=Sample(tex,uv,hit.X,hit.Y);
            if (openness.TryGetValue(hit.Material,out var ao))
                occlusion=(byte)(255-MathF.Round(Sample(ao,uv,hit.X,hit.Y).X));
            return true;
        }

        static float Cross(Vector2 a,Vector2 b) => a.X*b.Y-a.Y*b.X;

        // Convert the handheld object-space bake to Mitake tangent space.
        // Reconstruct the frame on the mirrored mesh with Unity's upward V.
        internal static TrinityTexture TangentMap(TrinityModel model,string key,TrinityTexture image)
        {
            var st=model.Surfaces[key].Scalars;
            var scale=new Vector2(st["NormalU"],st["NormalV"]);
            var offset=new Vector2(st["NormalX"],st["NormalY"]);
            int w=image.Width,h=image.Height;
            var pixels=new Vector2[w*h];
            var covered=new bool[pixels.Length];
            static Vector3 Unit(Vector3 v)=>v/Math.Max(1e-12f,v.Length());
            static Vector3 Read(float[] a,int i)=>new(-a[3*i],a[3*i+1],a[3*i+2]);
            foreach (var part in model.Parts.Where(p=>p.Material==key))
            {
                var indices=part.Indices;
                var n=new Vector3[part.Position.Length/3];
                var t=new Vector3[n.Length];
                var b=new Vector3[n.Length];
                var sign=new float[n.Length];
                Vector2 UV(int i)=>new(part.UV[2*i],1-part.UV[2*i+1]);
                for (int i=0;i<indices.Length;i+=3)
                {
                    int a=indices[i],j=indices[i+1],k=indices[i+2];
                    var d1=UV(j)-UV(a);
                    var d2=UV(k)-UV(a);
                    float det=Cross(d1,d2);
                    if (Math.Abs(det)<1e-12f) continue;
                    var p=Read(part.Position,a);
                    var e1=Read(part.Position,j)-p;
                    var e2=Read(part.Position,k)-p;
                    for (int v=i;v<i+3;v++)
                    {
                        t[indices[v]]+=(e1*d2.Y-e2*d1.Y)/det;
                        b[indices[v]]+=(e2*d1.X-e1*d2.X)/det;
                    }
                }
                for (int i=0;i<n.Length;i++)
                {
                    n[i]=Unit(Read(part.Normal,i));
                    t[i]-=n[i]*Vector3.Dot(n[i],t[i]);
                    if (t[i].Length()<1e-12f)
                        t[i]=Vector3.Cross(Math.Abs(n[i].Y)<.9f ? Vector3.UnitY : Vector3.UnitX,n[i]);
                    t[i]=Unit(t[i]);
                    sign[i]=Vector3.Dot(Vector3.Cross(n[i],t[i]),b[i])<0 ? -1 : 1;
                }
                for (int i=0;i<indices.Length;i+=3)
                {
                    int a=indices[i],j=indices[i+1],k=indices[i+2];
                    var mid=(UV(a)+UV(j)+UV(k))*scale/3+offset;
                    var shift=new Vector2(MathF.Floor(mid.X),MathF.Floor(mid.Y));
                    Vector2 Texel(int v)
                    {
                        var uv=UV(v)*scale+offset-shift;
                        return new Vector2(uv.X*w-.5f,(1-uv.Y)*h-.5f);
                    }
                    var p=Texel(a);
                    var q=Texel(j);
                    var r=Texel(k);
                    var lo=Vector2.Min(p,Vector2.Min(q,r));
                    var hi=Vector2.Max(p,Vector2.Max(q,r));
                    float det=Cross(q-p,r-p);
                    if (Math.Abs(det)<1e-12f) continue;
                    for (int y=Math.Max(0,(int)MathF.Floor(lo.Y));y<h && y<=MathF.Ceiling(hi.Y);y++)
                    for (int x=Math.Max(0,(int)MathF.Floor(lo.X));x<w && x<=MathF.Ceiling(hi.X);x++)
                    {
                        var d=new Vector2(x,y)-p;
                        float v=Cross(d,r-p)/det,z=Cross(q-p,d)/det,u=1-v-z;
                        if (Math.Min(u,Math.Min(v,z))< -1e-6f) continue;
                        var normal=Unit(n[a]*u+n[j]*v+n[k]*z);
                        var tangent=t[a]*u+t[j]*v+t[k]*z;
                        tangent=Unit(tangent-normal*Vector3.Dot(normal,tangent));
                        var bitangent=Vector3.Cross(normal,tangent)*(sign[a]*u+sign[j]*v+sign[k]*z<0 ? -1 : 1);
                        int index=y*w+x;
                        var obj=Pixel(image,x,y)/127.5f-Vector3.One;
                        obj.X=-obj.X;
                        pixels[index]=new Vector2(Vector3.Dot(obj,tangent),Vector3.Dot(obj,bitangent));
                        covered[index]=true;
                    }
                }
            }
            // Grow four texels into the UV gutters before mip generation.
            var grow=new List<int>();
            for (int pass=0;pass<4;pass++)
            {
                grow.Clear();
                for (int i=0;i<pixels.Length;i++)
                {
                    if (covered[i]) continue;
                    int count=0;
                    Vector2 sum=default;
                    void Add(int j) { if (covered[j]) { sum+=pixels[j]; count++; } }
                    Add(i%w==0 ? i+w-1 : i-1);
                    Add(i%w==w-1 ? i-w+1 : i+1);
                    Add(i<w ? i+pixels.Length-w : i-w);
                    Add((i+w)%pixels.Length);
                    if (count==0) continue;
                    pixels[i]=sum/count;
                    grow.Add(i);
                }
                foreach (int i in grow) covered[i]=true;
            }
            var rgba=new byte[image.Pixels.Length];
            static byte Pack(float v)=>(byte)Math.Clamp(MathF.Round((v+1)*127.5f),0,255);
            for (int i=0;i<pixels.Length;i++)
            {
                rgba[4*i]=255;
                rgba[4*i+1]=rgba[4*i+2]=Pack(pixels[i].Y);
                rgba[4*i+3]=Pack(pixels[i].X);
            }
            return new TrinityTexture(w,h,rgba);
        }

        // Keep the graded recipient's broad colours. tex_transfer.py estimates
        // a smooth RGB difference from flat, agreeing regions, so finer donor
        // detail survives without painting a second shade across the UV seams.
        static void MatchPalette(TrinityTexture recipient,byte[] pixels,byte[] coverage)
        {
            const int scale=4, sigma=6, radius=sigma*4;
            int w=recipient.Width*scale,h=recipient.Height*scale;
            var field=new Vector4[w*h];
            var residuals=new List<Vector3>();
            for (int y=0;y<recipient.Height;y++)
            for (int x=0;x<recipient.Width;x++)
            {
                var center=Pixel(recipient,x,y);
                var lo=center;
                var hi=center;
                for (int j=-1;j<=1;j++)
                for (int i=-1;i<=1;i++)
                {
                    var rgb=Pixel(recipient,x+i,y+j);
                    lo=Vector3.Min(lo,rgb);
                    hi=Vector3.Max(hi,rgb);
                }
                var range=hi-lo;
                if (range.X>=12 || range.Y>=12 || range.Z>=12) continue;
                for (int j=0;j<scale;j++)
                for (int i=0;i<scale;i++)
                {
                    int k=(scale*y+j)*w+scale*x+i;
                    if (coverage[k]==0) continue;
                    var delta=center-new Vector3(pixels[k*4],pixels[k*4+1],pixels[k*4+2]);
                    if (delta.LengthSquared()>=60*60) continue;
                    field[k]=new Vector4(delta,1);
                    residuals.Add(delta);
                }
            }
            if (residuals.Count<=200) return;
            float Median(Func<Vector3,float> component)
            {
                var sorted=residuals.Select(component).ToArray();
                Array.Sort(sorted);
                return (sorted[(sorted.Length-1)/2]+sorted[sorted.Length/2])*.5f;
            }
            var fallback=new Vector3(Median(v=>v.X),Median(v=>v.Y),Median(v=>v.Z));
            var weights=new float[2*radius+1];
            for (int i=-radius;i<=radius;i++) weights[i+radius]=MathF.Exp(-i*i/(2f*sigma*sigma));
            float total=weights.Sum();
            for (int i=0;i<weights.Length;i++) weights[i]/=total;
            // Normalised convolution. The fourth component carries sample
            // weight, independent of the texture's actual opacity.
            var tmp=new Vector4[field.Length];
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
            {
                var sum=Vector4.Zero;
                for (int i=-radius;i<=radius;i++) sum+=field[y*w+Math.Clamp(x+i,0,w-1)]*weights[i+radius];
                tmp[y*w+x]=sum;
            }
            static byte Channel(float v) => (byte)Math.Clamp(MathF.Round(v),0,255);
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
            {
                int k=y*w+x;
                if (coverage[k]==0) continue;
                var sum=Vector4.Zero;
                for (int i=-radius;i<=radius;i++) sum+=tmp[Math.Clamp(y+i,0,h-1)*w+x]*weights[i+radius];
                var correction=sum.W>.001f ? new Vector3(sum.X,sum.Y,sum.Z)/sum.W : fallback;
                int p=k*4;
                pixels[p]=Channel(pixels[p]+correction.X);
                pixels[p+1]=Channel(pixels[p+1]+correction.Y);
                pixels[p+2]=Channel(pixels[p+2]+correction.Z);
            }
        }

        internal int Upgrade(TrinityModel model,Dictionary<string,TrinityTexture> textures)
        {
            int count=0;
            foreach (string key in textures.Keys.ToArray())
            {
                var src=textures[key];
                // Eye atlases hold alternate expressions, not a continuous skin.
                if (key.IndexOf("Eye",StringComparison.OrdinalIgnoreCase)>=0 ||
                    key.IndexOf("Iris",StringComparison.OrdinalIgnoreCase)>=0) continue;
                if (src.Width<128 || src.Width>512 || src.Height>512) continue;
                int w=src.Width*4,h=src.Height*4;
                byte[] dst=null, ambient=null, coverage=null;
                int hits=0;
                foreach (var f in Faces(model,key))
                {
                    var lo=Vector2.Min(f.U,Vector2.Min(f.V,f.W));
                    var hi=Vector2.Max(f.U,Vector2.Max(f.V,f.W));
                    var ab=f.V-f.U; var ac=f.W-f.U;
                    float det=Cross(ab,ac);
                    if (Math.Abs(det)<1e-14f || !(lo.Length()<16 && hi.Length()<16)
                        || (hi.X-lo.X)*(hi.Y-lo.Y)>4) continue;
                    for (int y=(int)MathF.Floor(lo.Y*h);y<hi.Y*h;y++)
                    for (int x=(int)MathF.Floor(lo.X*w);x<hi.X*w;x++)
                    {
                        var uv=new Vector2((x+.5f)/w,(y+.5f)/h);
                        float b=Cross(uv-f.U,ac)/det,c=Cross(ab,uv-f.U)/det;
                        if (b<0 || c<0 || b+c>1) continue;
                        if (!Project(f.A+(f.B-f.A)*b+(f.C-f.A)*c,f.Normal,out var color,out var occlusion)) continue;
                        int i=Math.Min(w-1,(int)(Wrap(uv.X,f.X)*w)),j=Math.Min(h-1,(int)(Wrap(uv.Y,f.Y)*h));
                        if (occlusion!=0)
                        {
                            // Occlusion follows geometry even where the crest
                            // or other form-specific paint rejects donor colour.
                            if (ambient==null)
                            {
                                ambient=new byte[w*h*4];
                                for (int k0=0;k0<ambient.Length;k0+=4)
                                {
                                    ambient[k0+2]=128;
                                    ambient[k0+3]=255;
                                }
                            }
                            ambient[4*(j*w+i)+1]=occlusion;
                        }
                        // A donor with no nearby matching colour would erase
                        // this form's distinctive markings. Feather the boundary.
                        float distance=48*48;
                        for (int dy=-1;dy<=1;dy++)
                        for (int dx=-1;dx<=1;dx++)
                            distance=Math.Min(distance,Vector3.DistanceSquared(color,Pixel(src,i/4+dx,j/4+dy)));
                        if (distance>=48*48) continue;
                        dst??=src.Resize(w,h);
                        coverage??=new byte[w*h];
                        coverage[j*w+i]=1;
                        int k=4*(j*w+i);
                        float blend=Math.Min(1,(48-MathF.Sqrt(distance))/24);
                        var rgb=Vector3.Lerp(new Vector3(dst[k],dst[k+1],dst[k+2]),color,blend);
                        dst[k]=(byte)MathF.Round(rgb.X);
                        dst[k+1]=(byte)MathF.Round(rgb.Y);
                        dst[k+2]=(byte)MathF.Round(rgb.Z);
                        hits++;
                    }
                }
                if (hits<w*h/100) continue;
                MatchPalette(src,dst,coverage);
                textures[key]=new TrinityTexture(w,h,dst);
                if (ambient!=null) textures["Ambient:"+key]=new TrinityTexture(w,h,ambient);
                count+=hits;
            }
            return count;
        }
    }
}
