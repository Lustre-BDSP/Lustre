// PC platform layer: select a visible idle jaw pose from local motions.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using static PcConvert.TrinityModel;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    internal static class TrinityFace
    {
        static bool Jaw(string name)=>name.IndexOf("jaw",StringComparison.OrdinalIgnoreCase)>=0;

        // Coordinates are centimetres. The mouth and body use the same 1 mm
        // grid, so triangles behind the front of the face don't contribute.
        internal static void Raster(Vector3[] points,int[] triangles,float x,float y,int w,int h,float[] depth)
        {
            for (int i=0;i<triangles.Length;i+=3)
            {
                var a=points[triangles[i]];
                var b=points[triangles[i+1]];
                var c=points[triangles[i+2]];
                var min=Vector3.Min(a,Vector3.Min(b,c));
                var max=Vector3.Max(a,Vector3.Max(b,c));
                int x0=Math.Max(0,(int)Math.Floor((min.X-x)*10)), x1=Math.Min(w-1,(int)Math.Ceiling((max.X-x)*10));
                int y0=Math.Max(0,(int)Math.Floor((min.Y-y)*10)), y1=Math.Min(h-1,(int)Math.Ceiling((max.Y-y)*10));
                if (x1<x0 || y1<y0) continue;
                double d=(b.Y-c.Y)*(a.X-c.X)+(c.X-b.X)*(a.Y-c.Y);
                if (Math.Abs(d)<1e-9) continue;
                for (int row=y0;row<=y1;row++)
                for (int col=x0;col<=x1;col++)
                {
                    double dx=x+col*.1-c.X,dy=y+row*.1-c.Y;
                    double u=((b.Y-c.Y)*dx+(c.X-b.X)*dy)/d;
                    double v=((c.Y-a.Y)*dx+(a.X-c.X)*dy)/d;
                    if (u<0 || v<0 || u+v>1) continue;
                    int index=row*w+col;
                    depth[index]=Math.Max(depth[index],(float)(u*a.Z+v*b.Z+(1-u-v)*c.Z));
                }
            }
        }

        static void Override(TrinityMotion idle,TrinityMotion face,int frame)
        {
            var sample=new float[4];
            foreach (var pair in face.Bones)
            {
                if (!Jaw(pair.Key)) continue;
                if (!idle.Bones.TryGetValue(pair.Key,out var tracks))
                    idle.Bones[pair.Key]=tracks=new TrinityMotion.Track[3];
                for (int k=0;k<3;k++)
                {
                    if (pair.Value[k]==null) continue;
                    pair.Value[k].Sample(frame,sample);
                    int width=k==1 ? 4 : 3;
                    tracks[k]=new TrinityMotion.Track(sample.Take(width).ToArray(),width);
                }
            }
        }

        internal static void Apply(Stream input,TrinityMotion idle)
        {
            using var read=new BinaryReader(input);
            int frame=read.ReadInt32(),length=read.ReadInt32();
            if (length<1 || length>16<<20) throw new InvalidDataException("Invalid face motion");
            var face=new TrinityMotion(read.ReadBytes(length));
            if ((uint)frame>=face.Frames) throw new InvalidDataException("Invalid face frame");
            Override(idle,face,frame);
        }

        internal static void Select(TrinityBattleModel view,TrinityArchive archive,string stem,string path,Action<string> log)
        {
            var model=view.Model;
            var idle=view.Motions[TrinityBattleModel.Role.Wait];
            var jaw=model.Bones.Select(b=>Jaw(b.Name)).ToArray();
            if (!jaw.Contains(true)) return;
            float Share(Part part,int i)
            {
                float total=0,weight=0;
                for (int k=i*4;k<i*4+4;k++)
                {
                    total+=part.Weights[k];
                    if (jaw[part.Joints[k]]) weight+=part.Weights[k];
                }
                return total>0 ? weight/total : 0;
            }
            var body=model.Parts.OrderByDescending(p=>p.Indices.Distinct().Count()).First();
            var piece=model.Parts.FirstOrDefault(p=>p!=body && p.Indices.Length>0 &&
                p.Material.IndexOf("eye",StringComparison.OrdinalIgnoreCase)<0 &&
                p.Indices.Distinct().Count()<500 && p.Indices.Distinct().Average(i=>Share(p,i))>.5f);
            int[] front=body.Indices, mouth=piece?.Indices;
            if (piece==null)
            {
                // Detect the painted interior in the source palette. HOME
                // grading may compress the contrast below the selection cutoff.
                var surface=model.Surfaces[body.Material];
                string folder=stem.Substring(0,stem.LastIndexOf('/')+1);
                var tex=TrinityTexture.Bake(surface,file=>
                {
                    string key=file.StartsWith("../",StringComparison.Ordinal)
                        ? folder.Substring(0,folder.LastIndexOf('/',folder.Length-2)+1)+file.Substring(3) : folder+file;
                    return archive.Has(key) ? new TrinityTexture(archive.Read(key)) : null;
                });
                if (tex==null) return;
                var part=body;
                var pixels=new List<(float weight,int offset)>();
                var address=model.Surfaces[body.Material].Maps.GetValueOrDefault("BaseColorMap");
                for (int i=0;i<front.Length;i+=3)
                {
                    float u=0,v=0,weight=0;
                    for (int j=i;j<i+3;j++)
                    {
                        int k=front[j];
                        u+=part.UV[2*k]; v+=part.UV[2*k+1]; weight+=Share(part,k);
                    }
                    u/=3; v/=3;
                    float wrap=address.U==Address.Mirror ? 2 : 1;
                    u-=MathF.Floor(u/wrap)*wrap;
                    if (u>1) u=2-u;
                    v-=MathF.Floor(v);
                    pixels.Add((weight/3,4*(Math.Min(tex.Height-1,(int)(v*tex.Height))*tex.Width+Math.Min(tex.Width-1,(int)(u*tex.Width)))));
                }
                if (!pixels.Any(t=>t.weight>.3f)) return;
                var reference=pixels.Where(t=>t.weight<.05f).ToArray();
                if (reference.Length==0) reference=pixels.ToArray();
                var median=new float[3];
                for (int k=0;k<3;k++)
                {
                    var values=reference.Select(t=>tex.Pixels[t.offset+k]).OrderBy(t=>t).ToArray();
                    median[k]=(values[(values.Length-1)/2]+values[values.Length/2])*.5f;
                }
                var face=new List<int>();
                var inside=new List<int>();
                for (int i=0;i<pixels.Count;i++)
                {
                    var (weight,offset)=pixels[i];
                    float diff=0;
                    for (int k=0;k<3;k++) diff+=Math.Abs(tex.Pixels[offset+k]-median[k]);
                    var dest=weight>.3f && diff>60 ? inside : face;
                    for (int j=0;j<3;j++) dest.Add(front[3*i+j]);
                }
                if (inside.Count<12) return;
                piece=body;
                mouth=inside.ToArray();
                front=face.ToArray();
            }

            var world=new Matrix4x4[jaw.Length];
            var bind=new Matrix4x4[jaw.Length];
            var scale=new Vector3[jaw.Length];
            var sample=new float[4];
            void Pose(bool rest,TrinityMotion face,int frame)
            {
                for (int i=0;i<world.Length;i++)
                {
                    var b=model.Bones[i];
                    Vector3 V(double[] a)=>new((float)a[0],(float)a[1],(float)a[2]);
                    var t=V(b.Translation);
                    var r=new Quaternion(V(b.Rotation),(float)b.Rotation[3]);
                    var s=V(b.Scale);
                    if (!rest)
                    {
                        idle.Bones.TryGetValue(b.Name,out var baseTracks);
                        TrinityMotion.Track[] jawTracks=null;
                        if (jaw[i] && face!=null) face.Bones.TryGetValue(b.Name,out jawTracks);
                        for (int k=0;k<3;k++)
                        {
                            var track=jawTracks?[k] ?? baseTracks?[k];
                            if (track==null) continue;
                            track.Sample(jawTracks?[k]!=null ? frame : 0,sample);
                            var v=new Vector3(sample[0],sample[1],sample[2]);
                            if (k==0) s=v;
                            if (k==1) r=new Quaternion(v,sample[3]);
                            if (k==2) t=v*100;
                        }
                    }
                    static float Safe(float a)=>Math.Abs(a)<.0001f ? .0001f : a;
                    scale[i]=new Vector3(Safe(s.X),Safe(s.Y),Safe(s.Z));
                    var m=Matrix4x4.CreateScale(scale[i])*Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(r));
                    if (b.Parent>=0) m*=Matrix4x4.CreateScale(Vector3.One/scale[b.Parent]);
                    m.Translation=t;
                    world[i]=b.Parent<0 ? m : m*world[b.Parent];
                }
                for (int i=0;i<world.Length;i++)
                    if (rest) Matrix4x4.Invert(world[i],out bind[i]);
                    else world[i]=bind[i]*world[i];
            }
            Vector3[] Skin(Part p)
            {
                var dst=new Vector3[p.Position.Length/3];
                for (int i=0;i<dst.Length;i++)
                {
                    var pos=new Vector3(p.Position[i*3],p.Position[i*3+1],p.Position[i*3+2]);
                    for (int k=i*4;k<i*4+4;k++)
                        if (p.Weights[k]!=0) dst[i]+=Vector3.Transform(pos,world[p.Joints[k]])*p.Weights[k];
                }
                return dst;
            }
            int Shown(TrinityMotion face,int frame)
            {
                Pose(false,face,frame);
                var points=Skin(piece);
                var min=new Vector3(float.PositiveInfinity);
                var max=new Vector3(float.NegativeInfinity);
                foreach (int k in mouth) { min=Vector3.Min(min,points[k]); max=Vector3.Max(max,points[k]); }
                int w=(int)Math.Ceiling((max.X-min.X)*10+4),h=(int)Math.Ceiling((max.Y-min.Y)*10+4);
                if (w<=0 || h<=0 || (long)w*h>4000000) return 0;
                float[] a=new float[w*h],b=new float[w*h];
                Array.Fill(a,float.NegativeInfinity);
                Array.Fill(b,float.NegativeInfinity);
                Raster(points,mouth,min.X-.2f,min.Y-.2f,w,h,a);
                Raster(piece==body ? points : Skin(body),front,min.X-.2f,min.Y-.2f,w,h,b);
                int count=0;
                for (int k=0;k<a.Length;k++) if (a[k]>float.NegativeInfinity && a[k]>=b[k]-.02f) count++;
                return count;
            }
            Pose(true,null,0);
            int start=Shown(null,0), best=-1, chosen=0;
            string selected=null;
            byte[] bytes=null;
            foreach (string name in new[]{"00550_glad01","08100_mouth01","10550_glad01","20550_glad01"})
            {
                string key=stem+"_"+name+".tranm";
                if (!archive.Has(key)) continue;
                var raw=archive.Read(key);
                var clip=new TrinityMotion(raw);
                if (!clip.Bones.Keys.Any(Jaw)) continue;
                for (int f=0;f<clip.Frames;f+=Math.Max(1,clip.Frames/30))
                {
                    int score=Shown(clip,f);
                    if (score<=best) continue;
                    best=score; selected=name; chosen=f; bytes=raw;
                }
            }
            if (best<Math.Max(100,start*1.5)) return;
            using var output=new BinaryWriter(File.Create(path));
            output.Write(chosen);
            output.Write(bytes.Length);
            output.Write(bytes);
            log($"Idle jaw {Path.GetFileName(path)} {mouth.Length/3} faces, {selected} frame {chosen}, {start} to {best} square mm");
        }
    }
}
