// PC platform layer: compare and retain local animation takes by action.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace PcConvert
{
    /// <summary>Rotations and points in plain float arithmetic. System.Numerics has processor code for them on the desktops, but
    /// on the phones (IL2CPP) every product goes through its slow general fallback: a second for each imported Pokemon.</summary>
    internal static class Turns
    {
        internal static Quaternion Times(in Quaternion a,in Quaternion b)=>new(
            a.X*b.W+b.X*a.W+(a.Y*b.Z-a.Z*b.Y),
            a.Y*b.W+b.Y*a.W+(a.Z*b.X-a.X*b.Z),
            a.Z*b.W+b.Z*a.W+(a.X*b.Y-a.Y*b.X),
            a.W*b.W-(a.X*b.X+a.Y*b.Y+a.Z*b.Z));
        internal static Quaternion Back(in Quaternion q)=>new(-q.X,-q.Y,-q.Z,q.W);
        internal static float Dot(in Quaternion a,in Quaternion b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z+a.W*b.W;
        internal static Quaternion Normal(in Quaternion q)
        {
            float size=MathF.Sqrt(Dot(q,q));
            return new(q.X/size,q.Y/size,q.Z/size,q.W/size);
        }
        internal static Vector3 Turn(in Vector3 v,in Quaternion q)
        {
            float x=q.X+q.X,y=q.Y+q.Y,z=q.Z+q.Z;
            float wx=q.W*x,wy=q.W*y,wz=q.W*z,xx=q.X*x,xy=q.X*y,xz=q.X*z,yy=q.Y*y,yz=q.Y*z,zz=q.Z*z;
            return new(v.X*(1-yy-zz)+v.Y*(xy-wz)+v.Z*(xz+wy),
                v.X*(xy+wz)+v.Y*(1-xx-zz)+v.Z*(yz-wx),
                v.X*(xz-wy)+v.Y*(yz+wx)+v.Z*(1-xx-yy));
        }
        internal static Vector3 Plus(in Vector3 a,in Vector3 b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        internal static float Distance(in Vector3 a,in Vector3 b)
        {
            float x=a.X-b.X,y=a.Y-b.Y,z=a.Z-b.Z;
            return MathF.Sqrt(x*x+y*y+z*z);
        }
    }

    /// <summary>A pattern for names of joints. All takes share the same few names, so each is looked at once. Any thread.</summary>
    internal sealed class NamePattern
    {
        readonly Regex pattern;
        readonly ConcurrentDictionary<string,bool> known=new(StringComparer.Ordinal);
        internal NamePattern(string text) { pattern=new(text,RegexOptions.IgnoreCase); }
        internal bool IsMatch(string name)=>known.TryGetValue(name,out bool match) ? match : known[name]=pattern.IsMatch(name);
    }

    internal sealed class MotionSignature
    {
        // clip_compare.anim_likeness compares movement, independent of rest pose and sampling rate.
        const int Samples=64;
        internal static readonly NamePattern Face=new("jaw|tongue|eye|lid|mouth|lip|brow|cheek|teeth|tooth");
        readonly Dictionary<string,(bool moving,float[][] axes,double[] rms)> bones=new();
        readonly double duration;
        readonly MotionSignature next;

        internal MotionSignature(TrinityMotion clip)
        {
            duration=(clip.Frames-1)/(double)clip.Fps;
            if (clip.Next!=null) next=new MotionSignature(clip.Next);
            var v=new float[4];
            foreach (var pair in clip.Bones)
            {
                var track=pair.Value[1];
                if (track==null || Face.IsMatch(pair.Key)) continue;
                var axes=new[]{new float[Samples],new float[Samples],new float[Samples]};
                var rms=new double[3];
                Quaternion inverse=default;
                bool moving=false;
                for (int i=0;i<Samples;i++)
                {
                    track.Sample((clip.Frames-1)*(i/(Samples-1f)),v);
                    var q=Turns.Normal(new Quaternion(v[0],v[1],v[2],v[3]));
                    if (i==0) inverse=Turns.Back(q);
                    q=Turns.Times(inverse,q);
                    float size=MathF.Sqrt(q.X*q.X+q.Y*q.Y+q.Z*q.Z);
                    if (size<1e-9f) continue;
                    double angle=360/Math.PI*Math.Asin(Math.Min(1,size));
                    moving|=angle>.5;
                    float by=(float)(angle/size)*(q.W<0 ? -1 : 1);
                    axes[0][i]=q.X*by; axes[1][i]=q.Y*by; axes[2][i]=q.Z*by;
                }
                for (int j=0;j<3;j++)
                {
                    var x=axes[j];
                    double sum=0;
                    for (int i=0;i<Samples;i++) sum+=x[i];
                    float mean=(float)(sum/Samples);
                    for (int i=0;i<Samples;i++) { x[i]-=mean; rms[j]+=x[i]*x[i]; }
                    rms[j]=Math.Sqrt(rms[j]/Samples);
                }
                bones[TrinityMotion.Canon(pair.Key)]=(moving,axes,rms);
            }
            foreach (var bone in bones) if (bone.Value.moving) Moving++;
        }

        internal int Moving { get; }

        internal bool Same(MotionSignature other)
        {
            if ((next==null)!=(other.next==null) || next!=null && !next.Same(other.next)) return false;
            if (Math.Max(duration,other.duration)>=1.05*Math.Min(duration,other.duration)) return false;
            double num=0,den=0;
            int shared=0,left=0,right=0;
            foreach (var pair in bones)
            {
                if (!other.bones.TryGetValue(pair.Key,out var b)) continue;
                var a=pair.Value;
                shared++;
                if (a.moving) left++;
                if (b.moving) right++;
                for (int j=0;j<3;j++)
                {
                    double max=Math.Max(a.rms[j],b.rms[j]),min=Math.Min(a.rms[j],b.rms[j]);
                    if (max<.5) continue;
                    if (min<.1) { den+=max; continue; }
                    double dot=0;
                    float[] x=a.axes[j],y=b.axes[j];
                    for (int i=0;i<x.Length && i<y.Length;i++) dot+=x[i]*y[i];
                    num+=dot/(Samples*max);
                    den+=min;
                }
            }
            return shared>=2 && left>0 && right>0 && left*2>=Moving && right*2>=other.Moving && den>0 && num>=.5*den;
        }
    }

    internal sealed class MotionVariants
    {
        internal static readonly NamePattern Skip=new(@"mesh|lod|var_vis|pointlight|^pm\d|^Eff|^CusAnim|^$");

        static Quaternion Rest(TrinityModel.Bone b)
        {
            var q=b.Rotation;
            return new Quaternion((float)q[0],(float)q[1],(float)q[2],(float)q[3]);
        }

        // Every joint's rest point and rotation in model space.
        internal static (Vector3[] points,Quaternion[] rotations) Rests(TrinityModel model)
        {
            int n=model.Bones.Count;
            var points=new Vector3[n];
            var rotations=new Quaternion[n];
            var done=new bool[n];
            var stack=new Stack<int>();
            for (int i=0;i<n;i++)
            {
                for (int j=i;j>=0 && j<n && !done[j];j=model.Bones[j].Parent)
                {
                    done[j]=true;
                    stack.Push(j);
                }
                while (stack.Count>0)
                {
                    int j=stack.Pop();
                    var b=model.Bones[j];
                    var t=b.Translation;
                    points[j]=new Vector3((float)t[0],(float)t[1],(float)t[2]);
                    rotations[j]=Rest(b);
                    int p=b.Parent;
                    if (p<0 || p>=n || p==j) continue;
                    points[j]=Turns.Plus(points[p],Turns.Turn(points[j],rotations[p]));
                    rotations[j]=Turns.Times(rotations[p],rotations[j]);
                }
            }
            return (points,rotations);
        }

        // A signature clip keyed on another family's rig (Sword/Shield, the handhelds) for a battler drawn from a newer
        // one: Scarlet/Violet and Z-A renamed and re-axed most secondary joints, so the joints map by name and then by
        // rest point (Map across), and every key moves through both rigs' world rests. Rigs of one family keep the
        // plain name retarget. Effect joints that keep their name stay keyed.
        internal static void RetargetSignature(TrinityMotion motion,TrinityModel source,TrinityModel target,float unit,bool worldRest=false)
        {
            var map=Map(source,target,true);
            if (!map.Any(pair=>TrinityMotion.Canon(pair.Key)!=TrinityMotion.Canon(pair.Value)))
            {
                motion.Retarget(source,target,unit,null,worldRest);
                return;
            }
            var names=new HashSet<string>(target.Bones.Select(b=>b.Name));
            var claimed=new HashSet<string>(map.Values);
            foreach (var bone in source.Bones)
                if (!map.ContainsKey(bone.Name) && names.Contains(bone.Name) && claimed.Add(bone.Name)) map.Add(bone.Name,bone.Name);
            motion.Retarget(source,target,unit,map,true);
        }

        // Match exact names first. A renamed child may inherit its mapped parent's
        // correspondence only if the local axes and world-space rest points agree.
        internal static Dictionary<string,string> Map(TrinityModel source,TrinityModel target) => Map(source,target,false);

        /// <summary>across: the rigs come from different families (a handheld or Sword/Shield rig onto a Scarlet/Violet or
        /// Z-A one, which renamed and re-axed most secondary joints: LFingerB1 / left_index_01, ClothA2 / left_cloth_a_01).
        /// After the name and axis passes, a joint whose nearest mapped ancestor has an unused target joint at the same
        /// rest point (half the tolerance) takes it whatever its local axes; Retarget carries the rest rotation.</summary>
        internal static Dictionary<string,string> Map(TrinityModel source,TrinityModel target,bool across)
        {
            static Quaternion Rotation(TrinityModel.Bone b)
            {
                var q=b.Rotation;
                return new Quaternion((float)q[0],(float)q[1],(float)q[2],(float)q[3]);
            }
            static Vector3[] World(TrinityModel model) => Rests(model).points;
            var src=source.Bones;
            var dst=target.Bones;
            var map=new Dictionary<string,string>();
            if (dst.Count==0) return map;
            var used=new HashSet<int>();
            var indices=new Dictionary<int,int>();
            // (a joint BDSP splits in two is matched by the upper one alone)
            var splits=TrinityMotion.Splits(source,target);
            var candidates=Enumerable.Range(0,dst.Count).Where(i=>!Skip.IsMatch(dst[i].Name) && !splits.ContainsKey(dst[i].Name)).ToArray();
            var exact=candidates.ToDictionary(i=>dst[i].Name);
            var canon=candidates.ToLookup(i=>TrinityMotion.Canon(dst[i].Name));
            void Match(int i,int j)
            {
                if (j<0 || !used.Add(j)) return;
                map.Add(src[i].Name,dst[j].Name);
                indices.Add(i,j);
            }
            var a=World(source);
            var b=World(target);
            float tolerance=Math.Max(2,.08f*(b.Max(p=>p.Y)-b.Min(p=>p.Y)));
            // A name can belong to another joint: Violet's Koffing has its pores in another order. Then a different one stands where
            // the source has it, and the source has nothing of that one's name there either. (A head that is only set elsewhere
            // keeps its name.)
            var named=Enumerable.Range(0,src.Count).ToLookup(i=>TrinityMotion.Canon(src[i].Name));
            bool Elsewhere(int i,int j)
            {
                if (across) return false;
                // (seen from the parent of that name: Yanmega's whole body rests lower in one of the games)
                int up=src[i].Parent,over=dst[j].Parent;
                var shift=up>=0 && over>=0 && TrinityMotion.Canon(src[up].Name)==TrinityMotion.Canon(dst[over].Name) ? b[over]-a[up] : Vector3.Zero;
                var at=a[i]+shift;
                return Turns.Distance(at,b[j])>1.5f*tolerance &&
                    candidates.Any(k=>k!=j && Turns.Distance(at,b[k])<=.5f*tolerance &&
                        named[TrinityMotion.Canon(dst[k].Name)].All(l=>Turns.Distance(a[l]+shift,b[k])>1.5f*tolerance));
            }
            // The whole chain then: of Ninetales' tails, close together at their roots, only the ends tell.
            static string Chain(string name)=>TrinityMotion.Canon(name).TrimEnd('0','1','2','3','4','5','6','7','8','9');
            var moved=new HashSet<string>();
            for (int i=0;i<src.Count;i++)
                if (canon[TrinityMotion.Canon(src[i].Name)].Any(j=>Elsewhere(i,j))) moved.Add(Chain(src[i].Name));
            for (int i=0;i<src.Count;i++)
                if (exact.TryGetValue(splits.GetValueOrDefault(src[i].Name,src[i].Name),out int j) && !moved.Contains(Chain(src[i].Name))) Match(i,j);
            // Across families a folded name can point at another joint (Calyrex's rider SpineA1 and the mount's
            // spine_a_01): there it must also stand at the same rest point.
            for (int i=0;i<src.Count;i++)
                if (!indices.ContainsKey(i) && !Skip.IsMatch(src[i].Name) && !moved.Contains(Chain(src[i].Name)))
                    foreach (int j in canon[TrinityMotion.Canon(src[i].Name)])
                        if (!used.Contains(j) && (!across || Turns.Distance(a[i],b[j])<=tolerance)) { Match(i,j); break; }
            var children=candidates.ToLookup(j=>dst[j].Parent);
            int before;
            do
            {
                before=map.Count;
                for (int i=0;i<src.Count;i++)
                {
                    if (indices.ContainsKey(i) || !indices.TryGetValue(src[i].Parent,out int parent) ||
                        Skip.IsMatch(src[i].Name) || MotionSignature.Face.IsMatch(src[i].Name)) continue;
                    float best=tolerance;
                    int nearest=-1;
                    foreach (int j in children[parent])
                    {
                        if (used.Contains(j) || MotionSignature.Face.IsMatch(dst[j].Name)) continue;
                        float distance=Turns.Distance(a[i],b[j]);
                        if (distance>best || Math.Abs(Turns.Dot(Rotation(src[i]),Rotation(dst[j])))<Math.Cos(Math.PI/36)) continue;
                        best=distance;
                        nearest=j;
                    }
                    Match(i,nearest);
                }
            } while (map.Count!=before);
            // One of such a chain that found no joint in its place keeps its name's, where that is not another's.
            for (int i=0;i<src.Count;i++)
                if (!indices.ContainsKey(i) && !Skip.IsMatch(src[i].Name) && moved.Contains(Chain(src[i].Name)))
                    foreach (int j in canon[TrinityMotion.Canon(src[i].Name)])
                        if (!used.Contains(j) && !Elsewhere(i,j)) { Match(i,j); break; }
            if (!across) return map;
            float near=tolerance*.5f;
            int Up(TrinityModel model,int bone) =>
                (uint)bone<(uint)model.Bones.Count && model.Bones[bone].Parent!=bone ? model.Bones[bone].Parent : -1;
            bool Below(int j,int ancestor)
            {
                for (int k=Up(target,j),depth=0;k>=0 && depth<3;k=Up(target,k),depth++)
                    if (k==ancestor) return true;
                return false;
            }
            do
            {
                before=map.Count;
                for (int i=0;i<src.Count;i++)
                {
                    if (indices.ContainsKey(i) || Skip.IsMatch(src[i].Name) || MotionSignature.Face.IsMatch(src[i].Name)) continue;
                    // The mapped ancestors within three joints (an inserted WaistA on one side only).
                    var anchors=new List<int>();
                    for (int k=Up(source,i),depth=0;k>=0 && depth<3;k=Up(source,k),depth++)
                        if (indices.TryGetValue(k,out int anchor)) anchors.Add(anchor);
                    if (anchors.Count==0) continue;
                    float best=near;
                    int nearest=-1;
                    foreach (int j in candidates)
                    {
                        if (used.Contains(j) || MotionSignature.Face.IsMatch(dst[j].Name) || !anchors.Any(k=>Below(j,k))) continue;
                        float distance=Turns.Distance(a[i],b[j]);
                        if (distance>best) continue;
                        best=distance;
                        nearest=j;
                    }
                    Match(i,nearest);
                }
            } while (map.Count!=before);
            // A folded name no joint claimed by its rest point keeps its name match (a wing spread in another rest pose).
            for (int i=0;i<src.Count;i++)
                if (!indices.ContainsKey(i) && !Skip.IsMatch(src[i].Name))
                    foreach (int j in canon[TrinityMotion.Canon(src[i].Name)])
                        if (!used.Contains(j)) { Match(i,j); break; }
            return map;
        }

        internal static bool BodyAction(TrinityMotion clip) =>
            clip.Bones.Count(p=>!MotionSignature.Face.IsMatch(p.Key) && p.Value[1]!=null)>=2 &&
            new MotionSignature(clip).Moving>0;

        // How many body joints of a take are turned, moved or stretched from the rig's rest pose: as it opens, and at most for two
        // fifths of its length. unit: metres in one unit of its positions.
        internal static (int open,int least) Posed(TrinityMotion clip,TrinityModel rig,float unit=1)
        {
            const int samples=17;
            var counts=Enumerable.Range(0,samples).Select(i=>Posed(clip,rig,unit,(clip.Frames-1)*i/(samples-1f))).ToArray();
            int open=counts[0];
            Array.Sort(counts);
            return (open,counts[samples*2/5]);
        }

        static int Posed(TrinityMotion clip,TrinityModel rig,float unit,float frame)
        {
            int posed=0;
            var known=new HashSet<string>();
            var v=new float[4];
            foreach (var bone in rig.Bones)
            {
                if (!known.Add(bone.Name) || MotionSignature.Face.IsMatch(bone.Name) || Skip.IsMatch(bone.Name) ||
                    !clip.Bones.TryGetValue(bone.Name,out var keys)) continue;
                bool rests=true;
                if (keys[1]!=null)
                {
                    keys[1].Sample(frame,v);
                    var turn=Turns.Normal(new Quaternion(v[0],v[1],v[2],v[3]));
                    rests=Math.Abs(Turns.Dot(turn,Turns.Normal(Rest(bone))))>=Math.Cos(Math.PI/360);
                }
                if (rests && keys[2]!=null)
                {
                    keys[2].Sample(frame,v);
                    var t=bone.Translation;
                    rests=Turns.Distance(new Vector3(v[0]*unit,v[1]*unit,v[2]*unit),new Vector3((float)t[0]*.01f,(float)t[1]*.01f,(float)t[2]*.01f))<.005f;
                }
                if (rests && keys[0]!=null)
                {
                    keys[0].Sample(frame,v);
                    rests=Math.Abs(v[0]-1)+Math.Abs(v[1]-1)+Math.Abs(v[2]-1)<.03f;
                }
                if (!rests) posed++;
            }
            return posed;
        }

        // Among the clips the games give no action of their own are ones nobody was meant to see: a 166-frame clip in most Sword and
        // Shield packs stands in the rest pose, arms or wings straight out, and steps through loose parts, and others move only a
        // mouth or wings. They open in the rest pose, where a gesture opens in the idle. Takes with an action stay whatever they
        // show (Stakataka's rest is its closed wall), those that soon leave the rest pose stay (it unfolds), and so does everything of a
        // Pokemon whose idle is its rest pose.
        internal static bool HasAction(string slot) => !Unnamed.IsMatch(slot);

        internal static bool TestClip(string slot,int frames,(int open,int least) posed,int idle) =>
            idle>=4 && posed.open*6<=idle && (frames==166 || posed.least*2<idle) && Unnamed.IsMatch(slot) || Layer.IsMatch(slot);
        static readonly Regex Unnamed=new(@"^extra\.(stance\.extra\.)?(archive|handheld)$");
        // Ogerpon's faces, a layer over any body action. Extra leaves them out; an older import has them.
        static readonly Regex Layer=new(@"^extra\.(stance\.extra\.)?face\d+$");

        /// <summary>For the check of all models (PcTestTakes): what came of each.</summary>
        internal static Action<MotionVariants> Told;

        /// <summary>The takes left out for it, by slot.</summary>
        internal readonly List<string> Rested=new();

        internal static string Extra(string name)
        {
            // Isolated transitions and face/material layers are not body actions.
            if (name.EndsWith("_start",StringComparison.Ordinal) || name.EndsWith("_end",StringComparison.Ordinal) ||
                Regex.IsMatch(name,@"^(eye|mouth|face|loop|merge|category|turn|backwalk|week|charge|down|stepin|stepout|jump|land|megaappeal)")) return null;
            if (name.EndsWith("_loop",StringComparison.Ordinal) && !name.Contains("idle") && !name.Contains("wait")) return null;
            return "extra."+name;
        }


        // Preserve the timeline key through deduplication and retargeting.
        // Unscripted BDSP hits may still cycle either complete take.
        internal const string Damage="ba30_damageS01",SecondDamage="damage02";
        // Step-in also lives in extra.step. Give step-out its own semantic
        // slot so an attacker cannot enter the wrong sequence at hit time.
        internal const string StepOut="extra.stepout";
        internal static readonly string[] HisuiStep={"0145_stepout01_start","0146_stepout01_loop","0147_stepout01_end"};
        internal static readonly string[] HisuiDamage={"0500_damage01_start","0501_damage01_loop","0502_damage01_end"};
        // The only multipart sequence stored in the battle damage slot
        // is HisuiDamage (NatDexVariants.Sequences). A single take from
        // another game can precede it in the same slot.
        internal HisuiHit StartHisuiHit(bool stepOut=false)
        {
            var take=Groups.GetValueOrDefault(stepOut ? StepOut : Damage)?.FirstOrDefault(t=>t.Next?.Next!=null && t.Next.Next.Next==null);
            return take==null ? null : new HisuiHit(take);
        }

        // PLA's damage state machine: finish the start, hold the middle
        // while damage01_bool is true, then play the end once. Never
        // modify the cached take: a new trigger gets a fresh clock.
        internal sealed class HisuiHit
        {
            readonly TrinityMotion start,loop,end;
            double release=double.PositiveInfinity;
            internal HisuiHit(TrinityMotion take)
            {
                start=take;
                loop=take.Next;
                end=loop.Next;
            }
            static double Length(TrinityMotion part)=>(part.Frames-1d)/part.Fps;
            internal void Release(double time)=>release=Math.Min(release,Math.Max(Length(start),time));
            internal bool Done(double time)=>time>=release+Length(end);
            internal TrinityMotion Sample(double time,out float frame)
            {
                var part=start;
                if (time>=release) { part=end; time-=release; }
                else if (time>=Length(start))
                {
                    part=loop;
                    time=(time-Length(start))%Length(loop);
                }
                frame=(float)Math.Clamp(time*part.Fps,0,part.Frames-1);
                return part;
            }
        }

        internal TrinityMotion Reaction(int damage)=>
            Groups.GetValueOrDefault(damage==2 ? SecondDamage : Damage)?.FirstOrDefault();

        internal static bool Eligible(string action,string slot,bool viewer)
        {
            if (action==slot || action==Damage && slot==SecondDamage) return true;
            if (action is not ("ba10_waitA01" or "ba10_waitB01")) return false;
            if (viewer) return slot.StartsWith("extra.",StringComparison.Ordinal) ||
                slot is "kw01_wait01" or "kw10_respond01" or "kw30_hate01" or "kw34_lonely01" or
                    "kw36_mad01" or "kw60_touch01" or "ba02_roar01";
            if (slot is "extra.notice" or "extra.lookaround" or "extra.refresh" or "extra.inquiry") return true;
            return action=="ba10_waitB01" && slot is "extra.search" or "extra.lookback";
        }

        internal static string Slot(string name)=>Regex.Replace(name,@"^pm[0-9]{4}_[0-9]{2}(?:_[0-9]{2})?_","");

        internal readonly Dictionary<string,List<TrinityMotion>> Groups=new();
        /// <summary>Takes that leave the place of the battle idle (FlightHeight).</summary>
        internal readonly HashSet<TrinityMotion> Away=new();
        readonly List<MotionSignature> signatures=new();
        readonly HashSet<string> exact=new();
        readonly Dictionary<MotionSignature,(string slot,int index)> retained=new();

        static string Fingerprint(TrinityMotion motion)
        {
            // Static or single-joint motions cannot establish correlation. Match identical tracks too.
            using var buffer=new MemoryStream();
            using var writer=new BinaryWriter(buffer);
            foreach (var part in motion.Sections()) WriteClip(writer,part,true);
            using var hash=System.Security.Cryptography.SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(buffer.GetBuffer(),0,(int)buffer.Length));
        }

        internal bool Add(string slot,TrinityMotion motion,Dictionary<TrinityMotion,TrinityModel> origins=null)
        {
            if (motion.Frames<2 || motion.Fps<1 || motion.Bones.Count==0 || !exact.Add(Fingerprint(motion))) return false;
            var signature=new MotionSignature(motion);
            // The two scripted hits can have highly correlated movements. Keep
            // installed clips (no retained location) as global exclusions.
            int match=signatures.FindIndex(s=>
                (!retained.TryGetValue(s,out var place) || place.slot==slot ||
                    (slot is not (Damage or SecondDamage) && place.slot is not (Damage or SecondDamage))) &&
                s.Same(signature));
            if (match>=0)
            {
                var previous=signatures[match];
                if (!retained.TryGetValue(previous,out var location)) return false;
                // Python rank_key favours frame rate when both copies drive at least
                // 90 percent of the more complete take's moving joints.
                var existing=Groups[location.slot][location.index];
                int max=Math.Max(signature.Moving,previous.Moving);
                (bool,int,int,int) Rank(MotionSignature s,TrinityMotion m)
                {
                    bool full=s.Moving>=.9*max;
                    return (full,full ? m.Fps : 0,s.Moving,m.Frames);
                }
                if (Rank(signature,motion).CompareTo(Rank(previous,existing))<=0) return false;
                origins?.Remove(existing);
                Groups[location.slot][location.index]=motion;
                retained.Remove(previous);
                retained[signature]=location;
                signatures[match]=signature;
                return true;
            }
            signatures.Add(signature);
            if (!Groups.TryGetValue(slot,out var list)) Groups.Add(slot,list=new());
            retained.Add(signature,(slot,list.Count));
            list.Add(motion);
            return true;
        }

        static void WriteClip(BinaryWriter w,TrinityMotion clip,bool skeletonOnly=false)
        {
            w.Write(clip.Frames); w.Write(clip.Fps); w.Write(clip.Bones.Count);
            foreach (var p in clip.Bones.OrderBy(b=>b.Key,StringComparer.Ordinal))
            {
                w.Write(p.Key);
                foreach (var track in p.Value)
                {
                    w.Write(track?.values.Length ?? 0);
                    if (track==null) continue;
                    w.Write(track.times!=null);
                    if (track.times!=null) w.Write(MemoryMarshal.AsBytes(track.times.AsSpan()));
                    w.Write(MemoryMarshal.AsBytes(track.values.AsSpan()));
                }
            }
            if (!skeletonOnly) WriteExtras(w,clip);
        }

        // Everything of a take that is not a joint: material file, texture motion, scalars and visibility.
        internal static void WriteExtras(BinaryWriter w,TrinityMotion clip)
        {
            w.Write(clip.VariantMaterial?.Length ?? 0);
            if (clip.VariantMaterial!=null) w.Write(clip.VariantMaterial);
            w.Write(clip.ColorTranslation.Count);
            foreach (var p in clip.ColorTranslation)
            {
                w.Write(p.Key);
                foreach (float f in p.Value.u) w.Write(f);
                foreach (float f in p.Value.v) w.Write(f);
            }
            w.Write(clip.Scalars.Count);
            foreach (var p in clip.Scalars)
            {
                w.Write(p.Key.material); w.Write(p.Key.key);
                foreach (float f in p.Value) w.Write(f);
            }
            w.Write(clip.Visibility.Count);
            foreach (var p in clip.Visibility) { w.Write(p.Key); w.Write(p.Value.Length); w.Write(p.Value); }
        }

        // Per form, retain just the local rest transforms and sparse tracks, never duplicate donor meshes.
        internal void Write(Stream stream,Dictionary<TrinityMotion,TrinityModel> origins)
        {
            using var zip=new DeflateStream(stream,CompressionLevel.Fastest,true);
            using var w=new BinaryWriter(zip);
            w.Write(5);
            var rigs=origins.Values.Distinct().ToList();
            w.Write(rigs.Count);
            foreach (var rig in rigs)
            {
                w.Write(rig.Bones.Count);
                foreach (var b in rig.Bones)
                {
                    w.Write(b.Name); w.Write(b.Parent);
                    foreach (double v in b.Translation) w.Write((float)v);
                    foreach (double v in b.Rotation) w.Write((float)v);
                }
            }
            w.Write(Groups.Sum(g=>g.Value.Count));
            foreach (var g in Groups)
            foreach (var clip in g.Value)
            {
                w.Write(g.Key); w.Write(rigs.IndexOf(origins[clip]));
                w.Write(clip.Sections().Count());
                foreach (var part in clip.Sections()) WriteClip(w,part);
            }
        }

        internal static void ReadExtras(BinaryReader r,TrinityMotion clip,TrinityModel target,int format,ref int budget)
        {
            int Count(int max)
            {
                int n=r.ReadInt32();
                if ((uint)n>max) throw new InvalidDataException("Invalid motion variant size");
                return n;
            }
            int materialSize=Count(16<<20);
            if (materialSize>0)
            {
                byte[] material=r.ReadBytes(materialSize);
                if (material.Length!=materialSize) throw new EndOfStreamException();
                if (target.Parts.Count>0)
                {
                    TrinityBattleModel.ReadVisibility(new TrinityTable(material),clip,target);
                    clip.VariantLighting=new TrinityBattleModel.MaterialClip(material);
                }
                else if (target.Switches.Count>0)
                    foreach (var (name,bits) in TrinityBattleModel.Visibilities(new TrinityTable(material),clip.Frames)) clip.Visibility[name]=bits;
            }
            float[] Curve(ref int left)
            {
                if ((left-=clip.Frames)<0) throw new InvalidDataException("Invalid variant curve");
                float[] keys=new float[clip.Frames];
                for (int j=0;j<keys.Length;j++) keys[j]=r.ReadSingle();
                return keys;
            }
            for (int b=Count(4096);b>0;b--)
            {
                string name=r.ReadString();
                var pair=(Curve(ref budget),Curve(ref budget));
                // Up to format 4 the UV offsets were stored as the games have them, not negated (GfModel.LayerUV).
                if (format<5) foreach (var axis in new[]{pair.Item1,pair.Item2})
                    for (int j=0;j<axis.Length;j++) axis[j]=0-axis[j];
                if (target.Surfaces.ContainsKey(name)) clip.ColorTranslation.Add(name,pair);
            }
            for (int b=Count(4096);b>0;b--) clip.Scalars.Add((r.ReadString(),r.ReadString()),Curve(ref budget));
            for (int b=Count(4096);b>0;b--)
            {
                string name=r.ReadString();
                int size=Count(65536);
                if (size<(clip.Frames+7)/8 || (budget-=size)<0) throw new InvalidDataException("Invalid visibility track");
                var bytes=r.ReadBytes(size);
                if (bytes.Length!=size) throw new EndOfStreamException();
                clip.Visibility[name]=bytes;
            }
        }

        internal static MotionVariants Read(Stream stream,TrinityModel target,float unit,IEnumerable<TrinityMotion> originals)
        {
            var result=new MotionVariants();
            int idle=-1;
            var own=new List<TrinityMotion>();
            foreach (var original in originals)
            {
                if (original==null) continue;
                own.Add(original);
                // (the first one is the battle idle, in imported models and in the game's own)
                if (idle<0) idle=Posed(original,target,unit).open;
                result.exact.Add(Fingerprint(original));
                result.signatures.Add(new MotionSignature(original));
            }
            using var zip=new DeflateStream(stream,CompressionMode.Decompress,true);
            using var r=new BinaryReader(zip);
            int Count(int max)
            {
                int n=r.ReadInt32();
                if ((uint)n>max) throw new InvalidDataException("Invalid motion variant size");
                return n;
            }
            int format=Count(5);
            if (format<3) throw new InvalidDataException("Unknown motion variants");
            var rigs=new TrinityModel[Count(32)];
            for (int i=0;i<rigs.Length;i++)
            {
                var rig=rigs[i]=new TrinityModel();
                for (int n=Count(4096);n>0;n--)
                    rig.Bones.Add(new TrinityModel.Bone { Name=r.ReadString(),Parent=r.ReadInt32(),
                        Translation=new double[]{r.ReadSingle(),r.ReadSingle(),r.ReadSingle()},
                        Rotation=new double[]{r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()} });
            }
            var maps=rigs.Select(rig=>Map(rig,target)).ToArray();
            int budget=64<<20;
            var read=new List<(string slot,int rig,TrinityMotion motion)>();
            for (int n=Count(1024);n>0;n--)
            {
                string slot=r.ReadString();
                int id=Count(rigs.Length-1);
                var rig=rigs[id];
                int count=format==3 ? 1 : Count(8);
                TrinityMotion first=null,last=null;
                bool compatible=true;
                (int open,int least) posed=default;
                for (int part=0;part<count;part++)
                {
                    var next=ReadPart();
                    if (part==0 && !HasAction(slot)) posed=Posed(next,rig);
                    int rotations=next.Bones.Values.Count(t=>t[1]!=null);
                    next.Retarget(rig,target,unit,maps[id]);
                    if (next.Bones.Values.Count(t=>t[1]!=null)*2<rotations) compatible=false;
                    if (last==null) first=next;
                    else last.Next=next;
                    last=next;
                }
                // (an import from before output 52 still has them)
                if (first!=null && TestClip(slot,first.Frames,posed,idle)) result.Rested.Add(slot);
                else if (first!=null && compatible) read.Add((slot,id,first));
            }
            for (int i=0;i<rigs.Length;i++)
            {
                var unknown=ShapeSwitches.Fit(read.Where(t=>t.rig==i).Select(t=>(t.slot,t.motion)),target);
                read.RemoveAll(t=>unknown.Contains(t.motion));
            }
            FlightHeight.Align(read,target,unit,own,result.Away);
            foreach (var (slot,_,motion) in read) result.Add(slot,motion);
            Told?.Invoke(result);

            void Fill(Span<byte> to)
            {
                while (to.Length>0)
                {
                    int n=r.Read(to);
                    if (n==0) throw new EndOfStreamException();
                    to=to.Slice(n);
                }
            }
            TrinityMotion ReadPart()
            {
                var clip=new TrinityMotion(Count(65536),Count(240));
                if (clip.Frames<2 || clip.Fps<1) throw new InvalidDataException("Invalid variant duration");
                for (int b=Count(4096);b>0;b--)
                {
                    var tracks=new TrinityMotion.Track[3];
                    clip.Bones.Add(r.ReadString(),tracks);
                    for (int j=0;j<3;j++)
                    {
                        int width=j==1 ? 4 : 3;
                        int size=Count(262144);
                        if (size==0) continue;
                        if (size%width!=0 || (budget-=size)<0) throw new InvalidDataException("Invalid variant track");
                        int[] times=null;
                        if (r.ReadBoolean())
                        {
                            times=new int[size/width];
                            Fill(MemoryMarshal.AsBytes(times.AsSpan()));
                            foreach (int t in times) if ((uint)t>65536) throw new InvalidDataException("Invalid motion variant size");
                        }
                        float[] values=new float[size];
                        Fill(MemoryMarshal.AsBytes(values.AsSpan()));
                        tracks[j]=new TrinityMotion.Track(values,width,times);
                    }
                }
                ReadExtras(r,clip,target,format,ref budget);
                return clip;
            }
            // The renderer needs only the retained tracks for this instance.
            result.exact.Clear();
            result.signatures.Clear();
            result.retained.Clear();
            return result;
        }
    }

    /// <summary>Some shapes of a model show in some movements only: Starly's folded wings, Sandslash rolled up. A clip of BDSP says
    /// it at a joint of the shape's name (CusAnimVis_...), another game's in tracks beside the skeleton. Left unread, the folded
    /// wings stood beside a Starly that had opened them.</summary>
    static class ShapeSwitches
    {
        internal const string Joint="CusAnimVis_";
        static readonly Regex Other=new("eye|iris|lod|depth",RegexOptions.IgnoreCase);

        internal static string Key(string name)=>TrinityBattleModel.VisibilityKey(name.Replace("left_","l",StringComparison.OrdinalIgnoreCase)
            .Replace("right_","r",StringComparison.OrdinalIgnoreCase));

        /// <summary>Gives the takes of one skeleton the model's own names for what they show. The answer: takes that do not tell,
        /// where the others of that skeleton differ. They are left out.</summary>
        internal static HashSet<TrinityMotion> Fit(IEnumerable<(string slot,TrinityMotion motion)> takes,TrinityModel target)
        {
            var unknown=new HashSet<TrinityMotion>();
            if (target.Switches.Count==0) return unknown;
            var list=takes.ToList();
            var states=new Dictionary<string,(bool shown,bool hidden)>();
            foreach (var part in list.SelectMany(t=>t.motion.Sections()))
            foreach (var (name,bits) in part.Visibility)
            {
                var state=states.GetValueOrDefault(Key(name));
                for (int f=0;f<part.Frames && !(state.shown && state.hidden);f++)
                    if ((bits[f>>3]>>(f&7)&1)!=0) state.shown=true; else state.hidden=true;
                states[Key(name)]=state;
            }
            var names=target.Switches.Keys.ToDictionary(n=>n,n=>states.ContainsKey(Key(n)) ? Key(n) :
                target.Switches[n] is string known && states.ContainsKey(known) ? known : null);
            var missing=names.Where(n=>n.Value==null).Select(n=>n.Key).ToList();
            var free=states.Where(s=>s.Value.shown && s.Value.hidden && !names.ContainsValue(s.Key) && !Other.IsMatch(s.Key)).Select(s=>s.Key).ToList();
            // (Staravia's are "body b" here and "wing" there)
            if (missing.Count==1 && free.Count==1) target.Switches[missing[0]]=names[missing[0]]=free[0];
            // Where only some of them are told apart (one half of a cloud of smoke), all stay as the model's own clip has them.
            bool all=names.Values.All(k=>k!=null);
            bool differ=all && names.Values.Any(k=>states[k].shown && states[k].hidden);
            foreach (var (slot,motion) in list)
            {
                bool told=false;
                foreach (var part in motion.Sections())
                {
                    var known=new Dictionary<string,byte[]>();
                    foreach (var (name,bits) in part.Visibility) known.TryAdd(Key(name),bits);
                    part.Visibility.Clear();
                    if (!all || !names.Values.Any(known.ContainsKey)) continue;
                    told=true;
                    // (a shape that shows throughout may have no track)
                    foreach (var (name,key) in names)
                        part.Visibility[name]=known.GetValueOrDefault(key) ?? Enumerable.Repeat((byte)255,(part.Frames+7)/8).ToArray();
                }
                if (differ && !told && !MotionVariants.HasAction(slot)) unknown.Add(motion);
            }
            return unknown;
        }
    }

    /// <summary>The height a flying or floating Pokemon keeps. BDSP, Sword/Shield and the handhelds have it in the clips; the newer
    /// games' clips hover just above the origin, and the game lifts the whole model. Taken over as they are, such takes dropped it
    /// to the ground and below, out of the Pokedex page. They begin where the model's own clip does.</summary>
    static class FlightHeight
    {
        const float Same=.15f,Apart=.25f;       // (of the height of the body)

        /// <summary>away: the takes that spend a quarter of their time or more where the model's battle idle never is: on the ground,
        /// or under it, for one that flies there; far above it for another; or beside it, where a walk has taken it. The page of the
        /// Pokedex, set to the idle, would not show them.</summary>
        internal static void Align(List<(string slot,int rig,TrinityMotion motion)> takes,TrinityModel target,float unit,List<TrinityMotion> own,HashSet<TrinityMotion> away)
        {
            var idle=own.FirstOrDefault();
            if (idle==null || takes.Count==0) return;
            var rest=new Poser(target,unit,null,null).At(0).place;
            float least=.02f*(rest.Max(p=>p.Y)-rest.Min(p=>p.Y));
            // The joint that carries the body: the first one that is off the ground.
            int anchor=-1;
            var stands=new Poser(target,unit,idle,null).At(0).place;
            for (int i=0;i<rest.Length && anchor<0;i++) if (rest[i].Y>least && stands[i].Y>least) anchor=i;
            if (anchor<0) return;
            // The joint everything hangs on: Magnezone's or Dodrio's parts have no other in common than the origin.
            var limbs=Enumerable.Range(0,rest.Length).Where(i=>!MotionVariants.Skip.IsMatch(target.Bones[i].Name)).ToList();
            var holds=new HashSet<int>();
            foreach (int i in limbs) for (int j=i,k=0;j>=0 && k<rest.Length;j=target.Bones[j].Parent,k++) holds.Add(j);
            int whole=limbs.FirstOrDefault(i=>target.Bones[i].Parent<0,-1);
            // An imported model's first joint has the model's name (pm0614_00_00) and is none of the limbs. Its clips keep their height.
            bool lifts=whole>=0;
            if (!lifts) whole=limbs.FirstOrDefault(i=>!limbs.Contains(target.Bones[i].Parent),-1);
            if (whole<0) return;
            while (true)
            {
                var next=holds.Where(j=>target.Bones[j].Parent==whole).Take(2).ToList();
                if (whole==anchor || next.Count!=1) break;
                limbs.Remove(whole);
                whole=next[0];
            }
            limbs.RemoveAll(i=>rest[i].Y<=0 && target.Bones[i].Parent<=0 && i!=whole);
            // A body of one joint (Bronzor) has its rest height below that joint.
            float under=limbs.Count<2 ? rest[anchor].Y : 0;
            if (limbs.Count<2) limbs=new List<int>{anchor};
            float body=limbs.Max(i=>stands[i].Y)-limbs.Min(i=>stands[i].Y)+2*under;
            float At(TrinityMotion clip,bool end=false)=>new Poser(target,unit,clip,idle,anchor).At(end ? 1 : 0).place[anchor].Y;
            bool Flies(TrinityMotion clip)
            {
                var poser=new Poser(target,unit,clip,null);
                for (int i=0;i<9;i++) if (!(Lowest(limbs,poser.At(i/8f).place)-under>.1f*body)) return false;
                return true;
            }
            TrinityMotion Last(TrinityMotion clip) { while (clip.Next!=null) clip=clip.Next; return clip; }
            static bool Field(string slot)=>slot.StartsWith("fi",StringComparison.Ordinal);

            var walk=own.FirstOrDefault(m=>m.Slot=="fi20_walk01");
            var run=own.FirstOrDefault(m=>m.Slot=="fi21_run01") ?? walk;
            foreach (var (slot,_,motion) in takes)
            {
                var like=slot=="fi20_walk01" ? walk : slot=="fi21_run01" ? run : null;
                if (!lifts || like==null || !Flies(like)) continue;
                float lift=At(like)-At(motion);
                if (Math.Abs(lift)>Apart*body) Lift(motion,target,unit,idle,whole,lift,lift);
            }
            if (lifts && Flies(idle)) Raise();

            var low=new Vector3(float.MaxValue);
            var high=new Vector3(float.MinValue);
            var stand=new Poser(target,unit,idle,null);
            for (int i=0;i<=16;i++)
            {
                var place=stand.At(i/16f).place;
                foreach (int j in limbs)
                {
                    ref var p=ref place[j];
                    low=new Vector3(MathF.Min(low.X,p.X),MathF.Min(low.Y,p.Y),MathF.Min(low.Z,p.Z));
                    high=new Vector3(MathF.Max(high.X,p.X),MathF.Max(high.Y,p.Y),MathF.Max(high.Z,p.Z));
                }
            }
            low.Y-=under;
            high.Y+=under;
            // (sideways it may lean out of its own outline, or lie down beside it)
            low.X-=Apart*body; low.Z-=Apart*body;
            high.X+=Apart*body; high.Z+=Apart*body;
            foreach (var (_,_,motion) in takes)
            {
                double outside=0;
                foreach (var part in motion.Sections())
                {
                    var poser=new Poser(target,unit,part,idle);
                    for (int i=0;i<=16;i++)
                    {
                        var place=poser.At(i/16f).place;
                        float x=0,y=0,z=0;
                        foreach (int j in limbs) { x+=place[j].X; y+=place[j].Y; z+=place[j].Z; }
                        x/=limbs.Count; y/=limbs.Count; z/=limbs.Count;
                        if (!(x>=low.X && x<=high.X && y>=low.Y && y<=high.Y && z>=low.Z && z<=high.Z)) outside+=(part.Frames-1.0)/part.Fps/17;
                    }
                }
                if (outside>=.25*motion.Duration) away.Add(motion);
            }

            void Raise()
            {
                float height=At(idle);
                var down=own.FirstOrDefault(m=>m.Slot=="ba41_down01");
                foreach (var group in takes.Where(t=>!Field(t.slot)).GroupBy(t=>t.rig))
                {
                    var opens=group.Select(t=>(t.slot,t.motion,at:At(t.motion))).ToList();
                    // What it does sitting on the ground (kw50_eatB01) says nothing about its flight.
                    var flight=opens.Where(t=>!t.slot.StartsWith("kw",StringComparison.Ordinal)).Select(t=>t.at).OrderBy(y=>y).ToList();
                    if (flight.Count==0 || flight.Count(y=>Math.Abs(y-height)<=Same*body)*5>=flight.Count) continue;
                    float usual=flight[flight.Count/2],lift=height-usual;
                    foreach (var (slot,motion,at) in opens)
                    {
                        if (slot.StartsWith("kw",StringComparison.Ordinal) && Math.Abs(at-usual)>Apart*body) continue;
                        // It faints onto the ground, as in its own clip.
                        float after=slot=="ba41_down01" && down!=null ? At(down,true)-At(Last(motion),true) : lift;
                        Lift(motion,target,unit,idle,whole,lift,after);
                    }
                }
            }
        }

        /// <summary>One act on a flying model, which stands as in "own". air: it is an act in the air; another one is raised only
        /// when it would go through the ground.</summary>
        internal static void Raise(TrinityMotion act,TrinityModel target,float unit,TrinityMotion own,bool air)
        {
            var joints=Enumerable.Range(0,target.Bones.Count).Where(i=>!MotionVariants.Skip.IsMatch(target.Bones[i].Name)).ToList();
            if (joints.Count==0) return;
            float Low(TrinityMotion clip)
            {
                var poser=new Poser(target,unit,clip,own);
                float low=float.MaxValue;
                for (int i=0;i<9;i++) low=MathF.Min(low,Lowest(joints,poser.At(i/8f).place));
                return low;
            }
            var stands=new Poser(target,unit,own,null).At(0).place;
            float body=joints.Max(j=>stands[j].Y)-joints.Min(j=>stands[j].Y);
            if (!air && act.Sections().Min(Low)>=-.1f*body) return;
            Align(new(){("extra.act",0,act)},target,unit,new(){own},new());
        }

        static void Lift(TrinityMotion clip,TrinityModel target,float unit,TrinityMotion idle,int anchor,float from,float to)
        {
            double all=clip.Duration,before=0;
            var bone=target.Bones[anchor];
            foreach (var part in clip.Sections())
            {
                if (!part.Bones.TryGetValue(bone.Name,out var tracks)) part.Bones[bone.Name]=tracks=new TrinityMotion.Track[3];
                var moved=new float[3*part.Frames];
                var poser=new Poser(target,unit,part,idle,anchor);
                for (int f=0;f<part.Frames;f++)
                {
                    float along=(float)((before+f/(double)part.Fps)/all);
                    var (_,turn,local)=poser.At(part.Frames<2 ? 0 : f/(part.Frames-1f));
                    var up=new Vector3(0,from+(to-from)*Math.Clamp(along,0,1),0);
                    if (bone.Parent>=0) up=Turns.Turn(up,Turns.Back(turn[bone.Parent]));
                    moved[3*f]=local.X+up.X; moved[3*f+1]=local.Y+up.Y; moved[3*f+2]=local.Z+up.Z;
                }
                tracks[2]=new TrinityMotion.Track(moved,3);
                before+=(part.Frames-1)/(double)part.Fps;
            }
        }

        static float Lowest(List<int> joints,Vector3[] place)
        {
            float low=float.MaxValue;
            foreach (int j in joints) low=MathF.Min(low,place[j].Y);
            return low;
        }

        /// <summary>The joints in the model's space at a part (0 to 1) of a clip, in the clip's units; what it does not move is as in "idle".
        /// Up to "last", whose place under its parent comes too. The next pose overwrites the one before.</summary>
        sealed class Poser
        {
            readonly int frames;
            readonly int[] parents;
            readonly TrinityMotion.Track[] turns,places;     // (null: it stays)
            readonly Quaternion[] stillTurn,turn;
            readonly Vector3[] stillPlace,place;
            readonly float[] v=new float[4];

            internal Poser(TrinityModel rig,float unit,TrinityMotion clip,TrinityMotion idle,int last=int.MaxValue)
            {
                int n=(int)Math.Min(rig.Bones.Count,last+1L);
                frames=clip?.Frames ?? 1;
                parents=new int[n];
                turns=new TrinityMotion.Track[n]; places=new TrinityMotion.Track[n];
                stillTurn=new Quaternion[n]; turn=new Quaternion[n];
                stillPlace=new Vector3[n]; place=new Vector3[n];
                float by=.01f/unit;
                for (int i=0;i<n;i++)
                {
                    var b=rig.Bones[i];
                    // (parents come first in every rig)
                    parents[i]=b.Parent>=0 && b.Parent<i ? b.Parent : -1;
                    stillPlace[i]=new Vector3((float)b.Translation[0]*by,(float)b.Translation[1]*by,(float)b.Translation[2]*by);
                    stillTurn[i]=new Quaternion((float)b.Rotation[0],(float)b.Rotation[1],(float)b.Rotation[2],(float)b.Rotation[3]);
                    TrinityMotion.Track[] tracks=null,still=null;
                    clip?.Bones.TryGetValue(b.Name,out tracks);
                    idle?.Bones.TryGetValue(b.Name,out still);
                    turns[i]=tracks?[1];
                    places[i]=tracks?[2];
                    if (turns[i]==null && still?[1]!=null) { still[1].Sample(0,v); stillTurn[i]=new Quaternion(v[0],v[1],v[2],v[3]); }
                    if (places[i]==null && still?[2]!=null) { still[2].Sample(0,v.AsSpan(0,3)); stillPlace[i]=new Vector3(v[0],v[1],v[2]); }
                }
            }

            internal (Vector3[] place,Quaternion[] turn,Vector3 local) At(float part)
            {
                Vector3 at=default;
                for (int i=0;i<place.Length;i++)
                {
                    at=stillPlace[i];
                    var q=stillTurn[i];
                    if (turns[i]!=null) { turns[i].Sample((frames-1)*part,v); q=new Quaternion(v[0],v[1],v[2],v[3]); }
                    if (places[i]!=null) { places[i].Sample((frames-1)*part,v.AsSpan(0,3)); at=new Vector3(v[0],v[1],v[2]); }
                    int up=parents[i];
                    place[i]=up>=0 ? Turns.Plus(place[up],Turns.Turn(at,turn[up])) : at;
                    turn[i]=Turns.Normal(up>=0 ? Turns.Times(turn[up],q) : q);
                }
                return (place,turn,at);
            }
        }
    }

    // One independent shuffle per action and actor. Index zero is the installed clip.
    internal sealed class MotionCycle
    {
        readonly Random random;
        readonly Dictionary<string,(int[] order,int offset)> bags=new();
        internal MotionCycle(Random random) { this.random=random; }

        internal int Pick(string slot,int count)
        {
            if (count<=1) return 0;
            if (!bags.TryGetValue(slot,out var bag) || bag.order.Length!=count)
                bag=(Enumerable.Range(0,count).ToArray(),0);
            if (bag.offset==0)
            {
                int last=bag.order[count-1];
                for (int i=count-1;i>0;i--)
                {
                    int j=random.Next(i+1);
                    (bag.order[i],bag.order[j])=(bag.order[j],bag.order[i]);
                }
                if (bags.ContainsKey(slot) && bag.order[0]==last)
                {
                    int j=random.Next(1,count);
                    (bag.order[0],bag.order[j])=(bag.order[j],bag.order[0]);
                }
            }
            int pick=bag.order[bag.offset];
            bags[slot]=(bag.order,(bag.offset+1)%count);
            return pick;
        }
    }
}
