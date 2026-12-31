// PC platform layer: the everyday motions of followers and roaming Pokemon (rest, sleep, eat, look, react, hop).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    // The stance a motion was made for, numbered as in the names of the games' own clips.
    internal enum LivelySet : byte { Ground, Water, Air }

    // Stored in the file: append only.
    internal enum LivelyClip : byte { Wait, Walk, Run, Look, Search, Notice, Glad, Hate, Inquire, Rest, Sleep, Eat, Hop, TurnRight, TurnLeft }

    // One form's motions: a short index that is read at once, and each motion packed on its own so only those that play
    // are ever unpacked. Rotations keep the 15 bits per component the newer games store.
    internal sealed class LivelyFile
    {
        const uint Magic=0x594c564c;       // LVLY
        const int Version=2, SameAs=0xff;
        const float Range=.70710678f;

        internal sealed class Entry
        {
            internal int Rig, Offset, Size;
            // Seconds of each part.
            internal float[] Lengths;
        }

        readonly string path;
        long data;
        // The stance of the model's ordinary walk and run (.lfield): those three clips are not stored again here.
        internal LivelySet Stance { get; private set; }
        internal readonly List<TrinityModel> Rigs=new();
        internal readonly Dictionary<(LivelySet set,LivelyClip clip),Entry> Entries=new();

        LivelyFile(string path) { this.path=path; }

        internal static LivelyFile Open(string path)
        {
            for (int hop=0;hop<2;hop++)
            {
                using var input=File.OpenRead(path);
                using var r=new BinaryReader(input);
                if (r.ReadUInt32()!=Magic) throw new InvalidDataException("Not a motion file");
                int version=r.ReadByte();
                if (version==SameAs)
                {
                    // Forms that share a model share its motions.
                    path=Path.Combine(Path.GetDirectoryName(path),$"{r.ReadUInt16()}_{r.ReadByte()}.llively");
                    continue;
                }
                if (version!=Version) throw new InvalidDataException("Unknown motion file");
                var file=new LivelyFile(path) { Stance=(LivelySet)r.ReadByte() };
                for (int n=r.ReadByte();n>0;n--)
                {
                    var rig=new TrinityModel();
                    for (int b=Count(r,4096);b>0;b--)
                        rig.Bones.Add(new TrinityModel.Bone { Name=r.ReadString(),Parent=r.ReadInt16(),
                            Translation=Doubles(r,3),Rotation=Doubles(r,4),Scale=Doubles(r,3) });
                    file.Rigs.Add(rig);
                }
                for (int n=r.ReadByte();n>0;n--)
                {
                    var key=((LivelySet)r.ReadByte(),(LivelyClip)r.ReadByte());
                    var entry=new Entry { Rig=r.ReadByte(),Offset=r.ReadInt32(),Size=r.ReadInt32(),Lengths=new float[r.ReadByte()] };
                    for (int i=0;i<entry.Lengths.Length;i++) entry.Lengths[i]=r.ReadSingle();
                    if (entry.Rig>=file.Rigs.Count || entry.Offset<0 || (uint)entry.Size>32<<20 || entry.Lengths.Length is 0 or >8)
                        throw new InvalidDataException("Invalid motion index");
                    file.Entries[key]=entry;
                }
                file.data=input.Position;
                return file;
            }
            throw new InvalidDataException("Motion files refer to each other");
        }

        static int Count(BinaryReader r,int max)
        {
            int n=r.ReadInt32();
            if ((uint)n>max) throw new InvalidDataException("Invalid motion size");
            return n;
        }
        static double[] Doubles(BinaryReader r,int n)
        {
            var v=new double[n];
            for (int i=0;i<n;i++) v[i]=r.ReadSingle();
            return v;
        }

        /// <summary>The motion on `target`, its parts linked by Next; null when it does not fit (a fifth of the movement has no joint there, or joints end up elsewhere). Touches no engine
        /// object, so a worker thread may call it. foreign: the target is not one of the games' own rigs for this model (BDSP's), its
        /// joints rest differently and every key goes through both rigs' world rests. own: how such a model stands, for the height it flies at.</summary>
        internal TrinityMotion Load(LivelySet set,LivelyClip clip,TrinityModel target,float unit,bool foreign,TrinityMotion own=null)
        {
            var entry=Entries[(set,clip)];
            var rig=Rigs[entry.Rig];
            byte[] packed=new byte[entry.Size];
            using (var input=File.OpenRead(path))
            {
                input.Position=data+entry.Offset;
                input.ReadExactly(packed);
            }
            using var zip=new DeflateStream(new MemoryStream(packed),CompressionMode.Decompress);
            using var r=new BinaryReader(zip);
            bool same=!foreign && SameRig(rig,target);
            var map=same ? null : MotionVariants.Map(rig,target,true);
            float carried=0,all=0;
            TrinityMotion first=null,last=null;
            int budget=32<<20;
            for (int i=0;i<entry.Lengths.Length;i++)
            {
                var part=ReadPart(r,rig,target,ref budget);
                if (map!=null)
                    foreach (var bone in part.Bones)
                    {
                        if (bone.Value[1]==null || MotionSignature.Face.IsMatch(bone.Key)) continue;
                        float swing=Swing(bone.Value[1].values);
                        if (swing<8) continue;
                        all+=swing;
                        if (map.ContainsKey(bone.Key)) carried+=swing;
                    }
                // Where its joints are half way through, before and after the move to the other skeleton.
                var before=foreign ? Joints(rig,part,1) : null;
                if (same) part.Retarget(rig,target,unit);
                else MotionVariants.RetargetSignature(part,rig,target,unit,foreign);
                if (part.Bones.Count==0 || foreign && !Lands(rig,target,map,before,Joints(target,part,unit))) return null;
                if (first==null) first=part; else last.Next=part;
                last=part;
            }
            // The newer rigs have many joints BDSP's lack, most of them still: what counts is how much of the movement arrives.
            if (carried<.8f*all) return null;
            if (first!=null) ShapeSwitches.Fit(new[]{(clip.ToString(),first)},target);
            if (own!=null && first!=null) FlightHeight.Raise(first,target,unit,own,set==LivelySet.Air);
            return first;
        }

        // Metres, in the model's space.
        static Dictionary<string,Vector3> Joints(TrinityModel rig,TrinityMotion clip,float unit)
        {
            int n=rig.Bones.Count;
            var place=new Vector3[n];
            var turn=new Quaternion[n];
            var v=new float[4];
            var result=new Dictionary<string,Vector3>();
            for (int i=0;i<n;i++)
            {
                var b=rig.Bones[i];
                var at=new Vector3((float)b.Translation[0],(float)b.Translation[1],(float)b.Translation[2])*.01f;
                var q=new Quaternion((float)b.Rotation[0],(float)b.Rotation[1],(float)b.Rotation[2],(float)b.Rotation[3]);
                if (clip!=null && clip.Bones.TryGetValue(b.Name,out var tracks))
                {
                    float frame=(clip.Frames-1)*.5f;
                    if (tracks[1]!=null) { tracks[1].Sample(frame,v); q=new Quaternion(v[0],v[1],v[2],v[3]); }
                    if (tracks[2]!=null) { tracks[2].Sample(frame,v); at=new Vector3(v[0],v[1],v[2])*unit; }
                }
                // (parents come first in every rig these are read from)
                bool child=b.Parent>=0 && b.Parent<i;
                place[i]=child ? place[b.Parent]+Vector3.Transform(at,turn[b.Parent]) : at;
                turn[i]=child ? Quaternion.Normalize(turn[b.Parent]*q) : q;
                result.TryAdd(b.Name,place[i]);
            }
            return result;
        }

        static readonly Regex NoLimb=new("cusanim|skin|^pm|eff|root|^origin|vri",RegexOptions.IgnoreCase);

        // Nothing strays by more than a third of the body, and it neither sinks into the ground nor hangs above it.
        static bool Lands(TrinityModel source,TrinityModel target,Dictionary<string,string> map,Dictionary<string,Vector3> from,Dictionary<string,Vector3> to)
        {
            var (a,b)=(Joints(source,null,1),Joints(target,null,1));
            float top=float.MinValue,foot=float.MaxValue,topB=float.MinValue,footB=float.MaxValue,low=float.MaxValue,lowB=float.MaxValue;
            var limbs=map.Where(m=>!NoLimb.IsMatch(m.Key) && !NoLimb.IsMatch(m.Value) && from.ContainsKey(m.Key) && to.ContainsKey(m.Value)).ToList();
            if (limbs.Count<3) return true;
            foreach (var (x,y) in limbs)
            {
                top=Math.Max(top,a[x].Y); foot=Math.Min(foot,a[x].Y); low=Math.Min(low,from[x].Y);
                topB=Math.Max(topB,b[y].Y); footB=Math.Min(footB,b[y].Y); lowB=Math.Min(lowB,to[y].Y);
            }
            float height=Math.Max(.05f,topB-footB),size=height/Math.Max(.05f,top-foot);
            return Math.Abs(lowB-size*low)<.12f*height && limbs.All(m=>(to[m.Value]-size*from[m.Key]).Length()<.35f*height);
        }

        /// <summary>The newer games keep the mouth in a clip of its own: a jaw that an act leaves at the skeleton's rest hangs open. It
        /// gets the jaw of the model's idle, which the import has chosen shut (TrinityFace).</summary>
        internal static void ShutJaw(TrinityMotion act,TrinityModel model,TrinityMotion idle)
        {
            foreach (var bone in model.Bones)
            {
                if (bone.Name.IndexOf("jaw",StringComparison.OrdinalIgnoreCase)<0 || !idle.Bones.TryGetValue(bone.Name,out var shut) || shut[1]==null) continue;
                var rest=bone.Rotation;
                bool left=act.Sections().All(p=>!p.Bones.TryGetValue(bone.Name,out var t) || t[1]==null || Swing(t[1].values)<1 &&
                    Math.Abs(t[1].values[0]*rest[0]+t[1].values[1]*rest[1]+t[1].values[2]*rest[2]+t[1].values[3]*rest[3])>Math.Cos(Math.PI/180));
                if (!left) continue;
                foreach (var part in act.Sections())
                {
                    if (!part.Bones.TryGetValue(bone.Name,out var tracks)) part.Bones[bone.Name]=tracks=new TrinityMotion.Track[3];
                    var v=new float[4];
                    shut[1].Sample(0,v);
                    tracks[1]=new TrinityMotion.Track(v,4);
                    if (shut[2]==null) continue;
                    v=new float[3];
                    shut[2].Sample(0,v);
                    tracks[2]=new TrinityMotion.Track(v,3);
                }
            }
        }

        // The furthest a joint turns from where it starts, in degrees.
        static float Swing(float[] v)
        {
            double least=1;
            for (int i=4;i<v.Length;i+=4)
                least=Math.Min(least,Math.Abs(v[0]*v[i]+v[1]*v[i+1]+v[2]*v[i+2]+(double)v[3]*v[i+3]));
            return (float)(2*Math.Acos(Math.Min(1,least))*180/Math.PI);
        }

        static bool SameRig(TrinityModel a,TrinityModel b)
        {
            if (a.Bones.Count!=b.Bones.Count) return false;
            for (int i=0;i<a.Bones.Count;i++)
            {
                var (x,y)=(a.Bones[i],b.Bones[i]);
                if (x.Name!=y.Name || x.Parent!=y.Parent) return false;
                for (int j=0;j<4;j++) if (Math.Abs(x.Rotation[j]-y.Rotation[j])>1e-3) return false;
                for (int j=0;j<3;j++) if (Math.Abs(x.Translation[j]-y.Translation[j])>1e-2) return false;
            }
            return true;
        }

        // ---- the packed tracks

        static void WritePart(BinaryWriter w,TrinityMotion clip,TrinityModel rig)
        {
            w.Write(clip.Frames); w.Write(clip.Fps);
            var index=new Dictionary<string,int>();
            for (int i=0;i<rig.Bones.Count;i++) index.TryAdd(rig.Bones[i].Name,i);
            var bones=clip.Bones.Where(b=>index.ContainsKey(b.Key)).ToList();
            w.Write((ushort)bones.Count);
            foreach (var (name,tracks) in bones)
            {
                w.Write((ushort)index[name]);
                for (int j=0;j<3;j++)
                {
                    var track=tracks[j];
                    int width=j==1 ? 4 : 3, n=track==null ? 0 : track.values.Length/width;
                    // A joint that holds still needs one key.
                    if (n>1 && Still(track.values,width)) n=1;
                    var times=n>1 ? track.times : null;
                    w.Write((ushort)n);
                    if (n==0) continue;
                    w.Write(times!=null);
                    if (times!=null) foreach (int t in times) w.Write((ushort)t);
                    for (int k=0;k<n;k++)
                        if (j==1) Pack(w,track.values,k*4);
                        else for (int c=0;c<3;c++) w.Write(track.values[k*3+c]);
                }
            }
            MotionVariants.WriteExtras(w,clip);
        }

        static bool Still(float[] v,int width)
        {
            float near=width==4 ? 2e-5f : 1e-6f;
            for (int i=width;i<v.Length;i++) if (Math.Abs(v[i]-v[i%width])>near) return false;
            return true;
        }

        static void Pack(BinaryWriter w,float[] v,int at)
        {
            int big=0;
            for (int i=1;i<4;i++) if (Math.Abs(v[at+i])>Math.Abs(v[at+big])) big=i;
            // The sign is kept: consecutive keys must stay on the same side for the interpolation.
            ulong bits=(ulong)big|(v[at+big]<0 ? 4ul : 0);
            int shift=3;
            for (int i=0;i<4;i++)
            {
                if (i==big) continue;
                bits|=(ulong)Math.Clamp((int)Math.Round((v[at+i]/Range+1)*.5f*32767),0,32767)<<shift;
                shift+=15;
            }
            w.Write((uint)bits);
            w.Write((ushort)(bits>>32));
        }

        static void Unpack(BinaryReader r,float[] v,int at)
        {
            ulong bits=r.ReadUInt32()|(ulong)r.ReadUInt16()<<32;
            int big=(int)(bits&3);
            bool negative=(bits&4)!=0;
            bits>>=3;
            double rest=1;
            for (int i=0;i<4;i++)
            {
                if (i==big) continue;
                float x=((bits&32767)/32767f*2-1)*Range;
                bits>>=15;
                v[at+i]=x;
                rest-=x*(double)x;
            }
            v[at+big]=(float)Math.Sqrt(Math.Max(0,rest))*(negative ? -1 : 1);
        }

        static TrinityMotion ReadPart(BinaryReader r,TrinityModel rig,TrinityModel target,ref int budget)
        {
            int frames=r.ReadInt32(),fps=r.ReadInt32();
            if (frames is <2 or >65536 || fps is <1 or >240) throw new InvalidDataException("Invalid motion length");
            var clip=new TrinityMotion(frames,fps);
            for (int b=r.ReadUInt16();b>0;b--)
            {
                int bone=r.ReadUInt16();
                if (bone>=rig.Bones.Count) throw new InvalidDataException("Invalid motion joint");
                var tracks=new TrinityMotion.Track[3];
                clip.Bones.Add(rig.Bones[bone].Name,tracks);
                for (int j=0;j<3;j++)
                {
                    int width=j==1 ? 4 : 3, n=r.ReadUInt16();
                    if (n==0) continue;
                    if ((budget-=n*width)<0) throw new InvalidDataException("Motion too large");
                    int[] times=null;
                    if (r.ReadBoolean())
                    {
                        times=new int[n];
                        for (int k=0;k<n;k++) times[k]=r.ReadUInt16();
                    }
                    var values=new float[n*width];
                    for (int k=0;k<n;k++)
                        if (j==1) Unpack(r,values,k*4);
                        else for (int c=0;c<3;c++) values[k*3+c]=r.ReadSingle();
                    tracks[j]=new TrinityMotion.Track(values,width,times);
                }
            }
            MotionVariants.ReadExtras(r,clip,target,5,ref budget);      // (Version 2: UV offsets as MotionVariants format 5 has them)
            return clip;
        }

        internal static byte[] Write(LivelySet stance,Dictionary<(LivelySet,LivelyClip),(TrinityMotion clip,TrinityModel rig)> motions)
        {
            using var body=new MemoryStream();
            using var head=new MemoryStream();
            using var w=new BinaryWriter(head);
            w.Write(Magic); w.Write((byte)Version); w.Write((byte)stance);
            var rigs=motions.Values.Select(m=>m.rig).Distinct().ToList();
            w.Write((byte)rigs.Count);
            foreach (var rig in rigs)
            {
                w.Write(rig.Bones.Count);
                foreach (var b in rig.Bones)
                {
                    w.Write(b.Name); w.Write((short)b.Parent);
                    foreach (var v in new[]{b.Translation,b.Rotation,b.Scale ?? new double[]{1,1,1}})
                        foreach (double x in v) w.Write((float)x);
                }
            }
            w.Write(checked((byte)motions.Count));
            // Some models use one clip in two stances.
            var stored=new Dictionary<string,(int start,int size)>();
            foreach (var pair in motions.OrderBy(m=>m.Key.Item1).ThenBy(m=>m.Key.Item2))
            {
                var parts=pair.Value.clip.Sections().ToList();
                using var packed=new MemoryStream();
                using (var zip=new DeflateStream(packed,CompressionLevel.Optimal,true))
                using (var part=new BinaryWriter(zip))
                    foreach (var p in parts) WritePart(part,p,pair.Value.rig);
                byte[] bytes=packed.ToArray();
                string print=rigs.IndexOf(pair.Value.rig)+Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(bytes));
                if (!stored.TryGetValue(print,out var place))
                {
                    stored[print]=place=((int)body.Position,bytes.Length);
                    body.Write(bytes);
                }
                w.Write((byte)pair.Key.Item1); w.Write((byte)pair.Key.Item2); w.Write((byte)rigs.IndexOf(pair.Value.rig));
                w.Write(place.start); w.Write(place.size);
                w.Write((byte)parts.Count);
                foreach (var p in parts) w.Write((p.Frames-1f)/p.Fps);
            }
            body.Position=0;
            body.CopyTo(head);
            return head.ToArray();
        }

        internal static byte[] Reference(int species,int form)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(Magic); w.Write((byte)SameAs); w.Write((ushort)species); w.Write((byte)form);
            return stream.ToArray();
        }
    }

    internal static partial class NatDexImport
    {
        internal sealed partial class Source
        {
            // A motion is taken whole from one game: a loop alone can lie down or hang in the air.
            static readonly (LivelyClip clip,string[] keys)[] LivelyKeys={
                (LivelyClip.Look,new[]{"0010_defaultidle01"}),
                (LivelyClip.Search,new[]{"0330_search01_start","0331_search01_loop","0332_search01_end"}),
                (LivelyClip.Notice,new[]{"0560_notice01"}),
                (LivelyClip.Glad,new[]{"0550_glad01"}),
                (LivelyClip.Hate,new[]{"0563_hate01"}),
                (LivelyClip.Inquire,new[]{"0566_inquiringly01"}),
                (LivelyClip.Rest,new[]{"0270_rest01_start","0271_rest01_loop","0272_rest01_end"}),
                (LivelyClip.Rest,new[]{"3200_rest_start","3201_rest_loop","3202_rest_end"}),
                (LivelyClip.Sleep,new[]{"0280_sleep01_start","0281_sleep01_loop","0282_sleep01_end"}),
                (LivelyClip.Eat,new[]{"0293_eat02_start","0294_eat02_loop","0295_eat02_end"}),
                (LivelyClip.Eat,new[]{"0290_eat01_start","0291_eat01_loop","0292_eat01_end"}),
                (LivelyClip.Hop,new[]{"0150_jumpup01_start","0151_jumpup01_loop","0152_jumpdown01_start","0153_jumpdown01_loop","0155_land02"}),
                (LivelyClip.TurnRight,new[]{"0021_turn_r090"}),
                (LivelyClip.TurnLeft,new[]{"0024_turn_l090"})
            };
            static readonly (LivelyClip clip,string[] keys)[] LivelyMoves={
                (LivelyClip.Wait,new[]{"0000_defaultwait01_loop"}),
                (LivelyClip.Walk,new[]{"0030_walk01_loop"}),
                (LivelyClip.Run,new[]{"0100_run01_loop"})
            };
            // The handhelds, Let's Go and Sword/Shield: the slots Social names.
            // (made when asked for: Social is in another file of this class, and which file's values are there first depends on the compiler)
            static (LivelyClip clip,string[] keys)[] LivelySocial=>new[]{
                (LivelyClip.Notice,new[]{Social[1]}),
                (LivelyClip.Glad,new[]{Social[12]}),
                (LivelyClip.Hate,new[]{Social[9]}),
                (LivelyClip.Sleep,new[]{Social[4],Social[5],Social[6]}),
                (LivelyClip.Eat,new[]{Social[22],Social[23],Social[24]})
            };

            /// <summary>The motions this game has for a model that `want` asks for. Returns the stance its walk and run belong to;
            /// `known` is that of a newer game: it decides which stance gets the full set, and the games that do not tell stances
            /// apart are read as that one.</summary>
            internal LivelySet Lively(string folder,LivelySet? known,Func<LivelySet,LivelyClip,bool> want,
                Action<LivelySet,LivelyClip,TrinityMotion,TrinityModel> keep,Action<string> say)
            {
                TrinityModel rig=null;
                var usual=known ?? LivelySet.Ground;
                void Attempt(string name,Action read)
                {
                    try { read(); }
                    catch (Exception ex) when (Recoverable(ex)) {
                        if (SourceFiles.IsFile(ex)) SourceFiles.Left(say,"everyday motions ("+Name+", "+folder+")",ex);
                        else SourceFiles.Skipped(say,$"Skipped motion {Name} {folder} {name}: {SourceFiles.Why(ex)}");
                    }
                }
                void Chain(LivelySet set,LivelyClip clip,TrinityMotion[] parts,bool centimetres)
                {
                    if (parts.Any(p=>p==null || p.Frames<2 || p.Bones.Count==0)) return;
                    for (int i=1;i<parts.Length;i++) parts[i-1].Next=parts[i];
                    if (centimetres)
                        foreach (var part in parts)
                        foreach (var tracks in part.Bones.Values) tracks[2]?.Translate(Vector3.Zero,100);
                    keep(set,clip,parts[0],rig);
                }
                if (alola!=null)
                {
                    var wanted=LivelySocial.Where(s=>want(usual,s.clip)).ToArray();
                    if (wanted.Length==0) return usual;
                    int id=int.Parse(folder);
                    byte[] mesh=alola.Parts(id)[0];
                    rig=alola.Gen6 ? AlolaModel.LoadBch(mesh) : AlolaModel.Load(mesh);
                    var files=alola.Parts(id+(alola.Gen6 ? 6 : 5));
                    if (alola.Gen6 && (files.Length==0 || files[0].Length<8 || BitConverter.ToInt32(files[0],0) is <1 or >512)) return usual;
                    foreach (var (clip,keys) in wanted)
                        Attempt(clip.ToString(),()=>{
                            var slots=keys.Select(k=>Array.IndexOf(Social,k)).ToArray();
                            if (alola.Gen6)
                            {
                                var read=BchMotion.Read(files[0],rig,slots);
                                Chain(usual,clip,slots.Select(s=>read.GetValueOrDefault(s)).ToArray(),true);
                                return;
                            }
                            if (slots.Any(s=>s>=files.Length || files[s].Length<4 || BitConverter.ToInt32(files[s],0)!=0x60000)) return;
                            Chain(usual,clip,slots.Select(s=>AlolaMotion.Read(files[s],rig)).ToArray(),true);
                        });
                    return usual;
                }
                GfPack pack=null;
                if (Archive==null)
                {
                    string file=Path.Combine(packs,folder+".gfpak");
                    if (!File.Exists(file)) return usual;
                    pack=new GfPack(file,kraken);
                }
                string stem=pack?.Stem ?? Prefix+"pokemon/data/"+folder.Substring(0,6)+"/"+folder+"/"+folder;
                bool Has(string file)=>pack!=null ? pack.Has(file) : Archive.Has(file);
                byte[] Read(string file)=>pack!=null ? pack.Read(file) : Archive.Read(file);
                bool packed=pack!=null && !arceus;
                if (packed)
                {
                    string FileFor(string key)=>stem+"_"+key+".gfbanm";
                    foreach (var (clip,keys) in LivelySocial)
                    {
                        if (!want(usual,clip) || !keys.All(k=>Has(FileFor(k)))) continue;
                        Attempt(clip.ToString(),()=>{
                            rig ??= GfModel.Load(Read(stem+".gfbmdl"));
                            Chain(usual,clip,keys.Select(k=>{
                                byte[] bytes=Read(FileFor(k));
                                var motion=new TrinityMotion(bytes);
                                TrinityBattleModel.ReadVisibility(new TrinityTable(bytes),motion,rig,true);
                                return motion;
                            }).ToArray(),true);
                        });
                    }
                    return usual;
                }
                if (!Has(stem+".trskl")) return usual;
                bool Moves(LivelySet stance)=>Has(stem+"_"+(int)stance+"0030_walk01_loop.tranm") || Has(stem+"_"+(int)stance+"0100_run01_loop.tranm");
                var stances=new[]{LivelySet.Ground,LivelySet.Water,LivelySet.Air};
                // As FieldLoops: the first stance that moves.
                var own=Array.Find(stances,Moves);
                void Collect(LivelySet set,IEnumerable<(LivelyClip clip,string[] keys)> list)
                {
                    foreach (var (clip,keys) in list)
                    {
                        string FileFor(string key)=>stem+"_"+(int)set+key+".tranm";
                        if (!want(set,clip) || !keys.All(k=>Has(FileFor(k)))) continue;
                        Attempt(clip.ToString(),()=>{
                            if (rig==null)
                            {
                                rig=new TrinityModel();
                                rig.Skeleton(new TrinityTable(Read(stem+".trskl")));
                            }
                            Chain(set,clip,keys.Select(k=>{
                                var motion=new TrinityMotion(Read(FileFor(k)));
                                string companion=Path.ChangeExtension(FileFor(k),"tracm");
                                if (Has(companion)) motion.VariantMaterial=Read(companion);
                                return motion;
                            }).ToArray(),false);
                        });
                    }
                }
                var main=known ?? own;
                foreach (var set in stances)
                {
                    if (set!=own && !Moves(set)) continue;
                    if (set!=main) Collect(set,LivelyMoves);
                    // Nothing to eat, no ledge and no turning on the spot in the water. In the air of a Pokemon that also stands,
                    // only what it does on the way.
                    Collect(set,LivelyKeys.Where(k=>set==main || (set==LivelySet.Water ? k.clip is not (LivelyClip.Eat or LivelyClip.Hop
                        or LivelyClip.TurnRight or LivelyClip.TurnLeft) : set==LivelySet.Ground || main!=LivelySet.Ground || k.clip is LivelyClip.Look or LivelyClip.Notice)));
                }
                return own;
            }
        }

        /// <summary>NatDex/Lively/species_form.llively: each motion from the newest supplied game that has it.</summary>
        internal static int PrepareLively(Source[] sources,string dir,ISet<int> species,Action<string> say,Func<bool> cancelled,ImportSteps steps)
        {
            string path=Path.Combine(dir,"Lively");
            Directory.CreateDirectory(path);
            int forms=0,total=0;
            long bytes=0;
            var written=new Dictionary<string,(int species,int form)>();
            var keys=sources.SelectMany(s=>s.Folders.Keys).Distinct().OrderBy(k=>k).ToList();
            int at=0;
            foreach (var key in keys)
            {
                Progress?.Did("everyday motions",at++,keys.Count);
                var (s,f)=key;
                if (s<1 || s>1025 || f>=2*SexLooks.Female || species!=null && !species.Contains(s)) continue;
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                string file=Path.Combine(path,$"{s}_{f}.llively");
                string shared=string.Join("|",sources.Select(g=>g.Folders.GetValueOrDefault(key)));
                if (written.TryGetValue(shared,out var same))
                {
                    if (same.species==0) continue;
                    File.WriteAllBytes(file,LivelyFile.Reference(same.species,same.form));
                    forms++;
                    continue;
                }
                // (how many motions and bytes)
                string[] made=steps.Do($"lively {s} {f}",()=>Lively(key,file)).Split(' ');
                if (made.Length<2) { written[shared]=(0,0); continue; }
                written[shared]=key;
                total+=int.Parse(made[0]);
                bytes+=long.Parse(made[1]);
                if (++forms%100==0) say($"Collected everyday motions for {forms} forms…");
            }

            Progress?.Did("everyday motions");

            string Lively((int species,int form) key,string file)
            {
                var (s,f)=key;
                var found=new Dictionary<(LivelySet,LivelyClip),(TrinityMotion,TrinityModel)>();
                LivelySet? stance=null;
                foreach (var source in sources)
                {
                    if (!source.Folders.TryGetValue(key,out var folder)) continue;
                    try
                    {
                        var own=source.Lively(folder,stance,(set,clip)=>!found.ContainsKey((set,clip)),(set,clip,motion,rig)=>found.TryAdd((set,clip),(motion,rig)),say);
                        if (found.Count>0) stance ??= own;
                    }
                    catch (Exception ex) when (Recoverable(ex)) {
                        if (SourceFiles.IsFile(ex)) SourceFiles.Left(say,"everyday motions of "+SourceFiles.Mon(s,f),ex);
                        else SourceFiles.Skipped(say,$"Skipped motions of {source.Name} {s}/{f}: {SourceFiles.Why(ex)}");
                    }
                }
                // A battle-only form (a Mega) has no everyday life.
                if (!found.Keys.Any(k=>k.Item2 is >=LivelyClip.Look and <=LivelyClip.Eat)) return "";
                byte[] output=LivelyFile.Write(stance ?? LivelySet.Ground,found);
                File.WriteAllBytes(file,output);
                return found.Count+" "+output.Length;
            }
            say($"Everyday motions: {total} for {forms} forms, {bytes>>20} MB.");
            return forms;
        }
    }
}
