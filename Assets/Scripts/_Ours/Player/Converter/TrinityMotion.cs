// PC platform layer: shared Trinity skeletal animation sampling.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace PcConvert
{
    internal sealed class TrinityMotion
    {
        internal Dictionary<(string material,int slot),float[][]> Constants;
        public readonly int Frames, Fps;
        // A multipart action is a single shuffle entry. Each section keeps its own
        // sampling rate, visibility, material animation and endpoint.
        internal TrinityMotion Next;
        /// <summary>The action it is made for (ba10_waitA01), where someone who compares takes with it asks.</summary>
        internal string Slot;
        internal double Duration=>(Frames-1.0)/Fps+(Next?.Duration ?? 0);
        internal TrinityMotion Section(double seconds,out float frame)
        {
            var part=this;
            while (part.Next!=null && seconds>=(part.Frames-1.0)/part.Fps)
            {
                seconds-=(part.Frames-1.0)/part.Fps;
                part=part.Next;
            }
            frame=(float)Math.Clamp(seconds*part.Fps,0,part.Frames-1);
            return part;
        }

        internal IEnumerable<TrinityMotion> Sections()
        {
            for (var part=this;part!=null;part=part.Next) yield return part;
        }
        internal byte[] VariantMaterial;
        internal TrinityBattleModel.MaterialClip VariantLighting;
        public readonly Dictionary<string,(float[] u,float[] v)> ColorTranslation=new();
        // GF texture units after the first, as offsets from each unit's rest translation.
        public readonly Dictionary<(string material,int unit),(float[] u,float[] v)> LayerTranslation=new();
        public readonly Dictionary<(string material,string key),float[]> Scalars=new();
        public readonly Dictionary<string,byte[]> Visibility=new();
        /// <summary>It was made for another skeleton than the model's: another game's take.</summary>
        internal bool OtherRig;

        /// <summary>Which frames show a shape of the model, a bit each; null: all of them. A take of another game has no key for
        /// a shape that game's model lacks (Greninja's second, third and shut eye, folded and open wings): the model's idle
        /// says whether it shows. Sword/Shield leave the key out of their own takes where the shape shows.</summary>
        internal byte[] ShapeBits(string shape,TrinityMotion idle,bool swordShield,ref int frame)
        {
            if (Visibility.TryGetValue(shape,out var bits)) return bits;
            if (swordShield && !OtherRig || idle==null || !idle.Visibility.TryGetValue(shape,out bits)) return null;
            frame=0;
            return bits;
        }
        public readonly Dictionary<string,Track[]> Bones = new Dictionary<string,Track[]>(StringComparer.Ordinal);

        internal TrinityMotion(int frames,int fps=30) { Frames=frames; Fps=fps; }

        // The Starmobile embeds two engine rigs with identically named
        // expression nodes. Bind each occurrence to its own source track.
        internal static string BindingName(string name,Dictionary<string,int> order)
        {
            if (order==null) return name;
            order.TryGetValue(name,out int index);
            order[name]=index+1;
            return index==0 ? name : name+"#"+index;
        }

        public TrinityMotion(byte[] data,bool composite=false)
        {
            var root = new TrinityTable(data);
            var header = root.Table(0);
            Frames = header.Int(1, 1);
            Fps = header.Int(2, 30);
            // (an hour at 60 frames a second: whoever counts frames can do it in an int)
            if (Frames <= 0 || Frames > 216000 || Fps <= 0) throw new InvalidDataException("Bad motion duration");
            if (!root.Has(1)) return;
            var order=composite ? new Dictionary<string,int>() : null;
            foreach (var bone in root.Table(1).Children(0))
            {
                Bones.Add(BindingName(bone.Text(0),order), new[] { Read(bone, 1), Read(bone, 3), Read(bone, 5) });
            }
        }

        // clip_compare.canon is a fallback only. LLeg and LLeg2 can both
        // exist and must keep their own tracks even though they fold together.
        internal static string Canon(string name)=>canons.TryGetValue(name,out var known) ? known : canons[name]=Folded(name);
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string,string> canons=new(StringComparer.Ordinal);
        static string Folded(string name)
        {
            string n=name.ToLowerInvariant();
            if (!n.StartsWith("tri",StringComparison.Ordinal)) n=Regex.Replace(n,"^tr(?=[a-z])","");
            n=Regex.Replace(Regex.Replace(n,"^left_","l"),"^right_","r");
            n=Regex.Replace(n,@"_0*(\d+)","$1").Replace("_","");
            string side=n.Length>0 && n[0] is 'l' or 'r' ? n.Substring(0,1) : "";
            string rest=n.Substring(side.Length);
            return side+(rest switch { "arm1"=>"arm", "arm2"=>"forearm", "leg1"=>"thigh",
                "leg2"=>"leg", "spine"=>"spine1", _=>rest });
        }

        // worldRest compares whole rest chains instead of local rests. A rig
        // whose rests are only partly known (bones outside the skin keep a
        // live pose) then still lands every skinned bone on its bind pose.
        internal void Retarget(TrinityModel source,TrinityModel target,float targetUnit,Dictionary<string,string> mapped=null,bool worldRest=false)
        {
            OtherRig|=!source.Bones.Select(b=>b.Name).SequenceEqual(target.Bones.Select(b=>b.Name));
            var rest=source.Bones.ToDictionary(b=>b.Name);
            var sourceWorld=worldRest ? WorldRests(source) : null;
            var targetWorld=worldRest ? WorldRests(target) : null;
            var exact=target.Bones.ToDictionary(b=>b.Name);
            var splits=Splits(source,target);
            var names=target.Bones.GroupBy(b=>Canon(b.Name)).ToDictionary(g=>g.Key,g=>g.Last());
            var tracks=Bones.OrderByDescending(pair=>exact.ContainsKey(pair.Key)).ToArray();
            Bones.Clear();
            foreach (var pair in tracks)
            {
                if (!rest.TryGetValue(pair.Key,out var src)) continue;
                TrinityModel.Bone dst;
                if (mapped!=null)
                {
                    if (!mapped.TryGetValue(pair.Key,out var name) || !exact.TryGetValue(name,out dst)) continue;
                }
                else if (!exact.TryGetValue(pair.Key,out dst) && !names.TryGetValue(Canon(pair.Key),out dst)) continue;
                if (splits.TryGetValue(dst.Name,out var carrier)) dst=exact[carrier];
                if (!Bones.TryAdd(dst.Name,pair.Value)) continue;
                // Donor Trinity translations are metres. Both rest rigs are
                // stored in centimetres, including rigs from the handhelds.
                static Vector3 T(double[] a)=>new((float)a[0],(float)a[1],(float)a[2]);
                static Quaternion Q(double[] a)=>new((float)a[0],(float)a[1],(float)a[2],(float)a[3]);
                Vector3 delta=T(dst.Translation)-T(src.Translation);
                if (delta.Length()<=.01f) delta=Vector3.Zero;
                if (worldRest)
                {
                    static int Slot(TrinityModel model,int bone)=>(uint)bone<(uint)model.Bones.Count ? bone+1 : 0;
                    var above=Quaternion.Inverse(targetWorld[Slot(target,dst.Parent)])*sourceWorld[Slot(source,src.Parent)];
                    var own=Quaternion.Inverse(sourceWorld[source.Bones.IndexOf(src)+1])*targetWorld[target.Bones.IndexOf(dst)+1];
                    pair.Value[1]?.Rotate(above,own);
                    pair.Value[2]?.Translate(delta*.01f,targetUnit,above,T(src.Translation)*.01f);
                    continue;
                }
                pair.Value[2]?.Translate(delta*.01f,targetUnit);
                var from=Q(src.Rotation);
                var to=Q(dst.Rotation);
                if (Math.Abs(Quaternion.Dot(from,to))<Math.Cos(.05*Math.PI/360))
                    pair.Value[1]?.Rotate(to*Quaternion.Inverse(from));
            }
            foreach (var (leaf,carrier) in splits) Stretch(target,targetUnit,exact[leaf],carrier);
        }

        /// <summary>BDSP splits a joint whose stretch must not reach what hangs on it: trWaist is moved and turned, and Waist below it, which
        /// has the skin, is stretched. The eyes, the jaw or the next limb hang on trWaist. Where the source has one joint for both,
        /// its movement belongs to the upper one (leaf, the joint above it): on the leaf alone the body left its face behind.</summary>
        internal static Dictionary<string,string> Splits(TrinityModel source,TrinityModel target)
        {
            var result=new Dictionary<string,string>();
            HashSet<string> known=null;
            foreach (var bone in target.Bones)
            {
                if ((uint)bone.Parent>=(uint)target.Bones.Count || target.Bones[bone.Parent].Name!="tr"+bone.Name) continue;
                known??=new HashSet<string>(source.Bones.Select(b=>b.Name));
                if (!known.Contains("tr"+bone.Name)) result.TryAdd(bone.Name,"tr"+bone.Name);
            }
            return result;
        }

        // The stretch goes to the leaf, which otherwise rests. In the source it moves the joints below without stretching them.
        void Stretch(TrinityModel target,float unit,TrinityModel.Bone leaf,string carrier)
        {
            if (!Bones.TryGetValue(carrier,out var tracks)) return;
            Track Rest(TrinityModel.Bone b)=>new(b.Translation.Select(x=>(float)x*.01f/unit).ToArray(),3);
            var scale=tracks[0];
            Bones[carrier]=new[]{null,tracks[1],tracks[2]};
            // (stretch is all BDSP's own clips give it: it is never turned or moved)
            Bones[leaf.Name]=new[]{scale ?? new Track(new[]{1f,1f,1f},3),null,null};
            if (scale==null || scale.UnitScale) return;
            Span<float> size=stackalloc float[3];
            for (int i=0;i<target.Bones.Count;i++)
            {
                var child=target.Bones[i];
                if (child==leaf || (uint)child.Parent>=(uint)target.Bones.Count || target.Bones[child.Parent].Name!=carrier) continue;
                if (!Bones.TryGetValue(child.Name,out var own)) Bones[child.Name]=own=new Track[3];
                var place=own[2] ?? Rest(child);
                var moved=new float[3*Frames];
                for (int f=0;f<Frames;f++)
                {
                    var at=moved.AsSpan(3*f,3);
                    place.Sample(f,at);
                    scale.Sample(f,size);
                    for (int j=0;j<3;j++) at[j]*=size[j];
                }
                own[2]=new Track(moved,3);
            }
        }

        // Rest orientation of every bone in model space; index 0 is the root.
        static Quaternion[] WorldRests(TrinityModel model)
        {
            var world=new Quaternion[model.Bones.Count+1];
            var done=new bool[world.Length];
            world[0]=Quaternion.Identity;
            done[0]=true;
            Quaternion At(int i,int depth)
            {
                if (done[i+1]) return world[i+1];
                if (depth>model.Bones.Count) throw new InvalidDataException("Cyclic bone parents");
                var b=model.Bones[i];
                var r=b.Rotation;
                var parent=(uint)b.Parent<(uint)model.Bones.Count ? At(b.Parent,depth+1) : Quaternion.Identity;
                world[i+1]=Quaternion.Normalize(parent*new Quaternion((float)r[0],(float)r[1],(float)r[2],(float)r[3]));
                done[i+1]=true;
                return world[i+1];
            }
            for (int i=0;i<model.Bones.Count;i++) At(i,0);
            return world;
        }

        static Track Read(TrinityTable bone, int field)
        {
            int kind = bone.U8(field);
            if (kind == 0 || !bone.Has(field + 1)) return null;
            if (kind > 4) throw new InvalidDataException("Unknown motion encoding");
            var source = bone.Table(field + 1);
            if (!source.Has(0)) return null;
            bool rotation = field == 3;
            int stride = rotation ? 6 : 12;
            byte[] data = kind == 1 ? source.Inline(0, stride) : source.Elements(kind == 2 ? 0 : 1, stride);
            int count = data.Length / stride;
            if (count == 0) return null;
            if (data.Length % stride != 0) throw new InvalidDataException("Incomplete motion key");
            int[] times = null;
            if (kind >= 3)
            {
                int width = kind == 3 ? 2 : 1;
                if (source.Count(0, width) != count) throw new InvalidDataException("Wrong key count");
                // These are vectors of scalars, so read the element width explicitly.
                byte[] raw = source.Elements(0, width);
                times = new int[count];
                for (int i = 0; i < count; ++i)
                {
                    times[i] = width == 1 ? raw[i] : BitConverter.ToUInt16(raw, 2*i);
                    if (i > 0 && times[i] < times[i-1]) throw new InvalidDataException("Unordered motion keys");
                }
            }
            return new Track(data, times, rotation);
        }

        internal sealed class Track
        {
            internal readonly int[] times;
            internal readonly float[] values;
            readonly int width;
            internal Track(float[] samples,int size,int[] keys=null) { values=samples; width=size; times=keys; }

            internal Track(byte[] data, int[] times, bool rotation)
            {
                this.times = times;
                width = rotation ? 4 : 3;
                if (!rotation)
                {
                    values = new float[data.Length / 4];
                    Buffer.BlockCopy(data, 0, values, 0, data.Length);
                    return;
                }
                values = new float[checked(data.Length / 6 * 4)];
                for (int pos = 0, at = 0; pos < data.Length; pos += 6, at += 4)
                {
                    ulong bits = BitConverter.ToUInt16(data, pos) | ((ulong)BitConverter.ToUInt32(data, pos+2) << 16);
                    int missing = (int)(bits & 3);
                    bits >>= 3;
                    double sum = 0;
                    for (int j = 0; j < 4; j++)
                    {
                        if (j == missing) continue;
                        double value = ((bits & 32767) / 32767d * 2 - 1) * (Math.PI / 4);
                        values[at+j] = (float)value;
                        sum += value * value;
                        bits >>= 15;
                    }
                    values[at+missing] = (float)Math.Sqrt(Math.Max(0, 1-sum));
                    // The omitted component is positive, so successive keys can have opposite signs.
                    double dot = 0;
                    if (at != 0)
                        for (int j = 0; j < 4; j++) dot += values[at+j] * values[at+j-4];
                    float scale = (float)((dot < 0 ? -1 : 1) / Math.Sqrt(Math.Max(1, sum)));
                    for (int j = 0; j < 4; j++) values[at+j] *= scale;
                }
            }

            internal bool UnitScale => width==3 && values.All(n=>n==1f);

            internal void Translate(Vector3 delta,float unit)
            {
                for (int i=0;i<values.Length;i+=3)
                {
                    values[i]=(values[i]+delta.X)/unit; values[i+1]=(values[i+1]+delta.Y)/unit; values[i+2]=(values[i+2]+delta.Z)/unit;
                }
            }

            internal void Rotate(Quaternion parent,Quaternion own)
            {
                for (int i=0;i<values.Length;i+=4)
                {
                    var q=Turns.Times(Turns.Times(parent,new Quaternion(values[i],values[i+1],values[i+2],values[i+3])),own);
                    values[i]=q.X; values[i+1]=q.Y; values[i+2]=q.Z; values[i+3]=q.W;
                }
            }

            // Moves each key into the target parent's rest frame around the
            // source rest position, then applies the rest difference.
            internal void Translate(Vector3 delta,float unit,Quaternion parent,Vector3 sourceRest)
            {
                for (int i=0;i<values.Length;i+=3)
                {
                    var v=Turns.Turn(new Vector3(values[i]-sourceRest.X,values[i+1]-sourceRest.Y,values[i+2]-sourceRest.Z),parent);
                    values[i]=(v.X+sourceRest.X+delta.X)/unit; values[i+1]=(v.Y+sourceRest.Y+delta.Y)/unit; values[i+2]=(v.Z+sourceRest.Z+delta.Z)/unit;
                }
            }

            internal void Rotate(Quaternion correction)
            {
                for (int i=0;i<values.Length;i+=4)
                {
                    var q=Turns.Times(correction,new Quaternion(values[i],values[i+1],values[i+2],values[i+3]));
                    values[i]=q.X; values[i+1]=q.Y; values[i+2]=q.Z; values[i+3]=q.W;
                }
            }

            public void Sample(float frame, Span<float> result)
            {
                int last = values.Length / width - 1;
                int i = (int)Math.Floor(frame);
                if (times != null)
                {
                    i = Array.BinarySearch(times, i);
                    if (i < 0) i = ~i - 1;
                    else while (i + 1 < times.Length && times[i+1] == times[i]) i++;
                }
                if (i < 0 || i >= last)
                {
                    values.AsSpan(i < 0 ? 0 : last*width, width).CopyTo(result);
                    return;
                }
                float t = times == null ? frame - i : (frame - times[i]) / (times[i+1] - times[i]);
                float length = 0;
                for (int j = 0; j < width; j++)
                {
                    int p = width*i+j;
                    float v = values[p] + t * (values[p+width] - values[p]);
                    result[j] = v;
                    length += v*v;
                }
                if (width == 4)
                {
                    float scale = 1f / (float)Math.Sqrt(length);
                    for (int j = 0; j < 4; j++) result[j] *= scale;
                }
            }
        }
    }
}
