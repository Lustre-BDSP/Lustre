// PC platform layer: Shield's animated battle locator bindings.
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace PcConvert
{
    internal sealed class GalarLocators
    {
        internal const int MaxBytes=1<<20;
        internal readonly float Ratio;
        Vector3 min,max;
        readonly Dictionary<string,(string parent,Vector3 rest,Quaternion basis,Vector3 offset,Quaternion turn)> points=
            new(StringComparer.OrdinalIgnoreCase);

        internal GalarLocators(float ratio)
        {
            if (!(ratio>0 && ratio<=100)) throw new InvalidDataException("Invalid Shield rig ratio");
            Ratio=ratio;
        }

        internal static string FileName(string dir,int species,int form)=>
            Path.Combine(dir,"Locators",$"{species}_{form}.bin");

        // Shield maps both selector 3 and selector 15 to EffCenter01.
        // The attack selectors (1/2) depend on the current motion.
        internal static string Name(int joint)=>joint switch {
            3 or 15=>"EffCenter01",4=>"EffOverHead01",5=>"EffFront01",6=>"EffHeadCenter01",
            7=>"EffEye01",8=>"EffMouth01",9=>"EffHorn01",10=>"EffTail01",
            11=>"EffHand01",12=>"EffHand02",13=>"EffFoot01",14=>"EffFoot02",_=>null
        };

        internal static GalarLocators FromModel(byte[] packed,byte[] config)
        {
            var source=new TrinityModel();
            var table=new TrinityTable(packed);
            if (table.Count(9)>8192) throw new InvalidDataException("Oversized Shield rig");
            foreach (var node in table.Children(9))
            {
                int parent=node.Int(2,-1);
                if (parent>=source.Bones.Count) throw new InvalidDataException("Unordered Shield rig");
                source.Bones.Add(new TrinityModel.Bone {Name=node.Text(0),Parent=parent,
                    Translation=node.Floats(7,3),Rotation=TrinityModel.Rotation(node.Floats(6,3))});
            }
            var rig=Capture(source,NatDexMoveMedia.GalarDimensions(config).ratio);
            var cfg=new TrinityTable(config);
            float F(int field)=>(float)cfg.Floats(field,1)[0];
            // Shield reads the model-space box from the
            // same ordinary GF configuration as the battle height ratio.
            rig.min=new Vector3(F(11),F(12),F(13));
            rig.max=new Vector3(F(14),F(15),F(16));
            return rig;
        }

        // As in Shield.
        // EffFront01 moves with the skeleton, but the box stays in the
        // model frame. Apply the actor transform only after selecting axes.
        internal static Vector3? Box(int joint,Vector3 min,Vector3 max,Vector3? front)
        {
            if (!(max.X>min.X && max.Y>min.Y && max.Z>min.Z)) return null;
            var middle=(min+max)*.5f;
            return joint switch {
                30 when front.HasValue=>new Vector3(front.Value.X,front.Value.Y,max.Z),
                31=>new Vector3(middle.X,middle.Y,max.Z),
                32=>middle,
                33=>new Vector3(0,min.Y,0),
                34=>new Vector3(middle.X,min.Y,max.Z),
                _=>null
            };
        }

        internal Vector3? Box(int joint,Vector3? front)=>Box(joint,min,max,front);

        // Keep the parent rest in model space so the corresponding joint
        // may have a different local basis in a newer game's skeleton.
        internal static GalarLocators Capture(TrinityModel source,float ratio)
        {
            var result=new GalarLocators(ratio);
            var (p,q)=MotionVariants.Rests(source);
            foreach (var bone in source.Bones)
            {
                int k=bone.Parent;
                if (k<0 || !bone.Name.StartsWith("Eff",StringComparison.OrdinalIgnoreCase)) continue;
                var t=bone.Translation;
                var r=bone.Rotation;
                result.points.TryAdd(bone.Name,(source.Bones[k].Name,p[k],q[k],
                    new Vector3((float)t[0],(float)t[1],(float)t[2]),
                    new Quaternion((float)r[0],(float)r[1],(float)r[2],(float)r[3])));
            }
            return result;
        }

        internal byte[] Encode()
        {
            using var output=new MemoryStream();
            using var w=new BinaryWriter(output);
            w.Write(2);
            w.Write(Ratio);
            w.Write(points.Count);
            void V(Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
            void Q(Quaternion q) { w.Write(q.X); w.Write(q.Y); w.Write(q.Z); w.Write(q.W); }
            V(min); V(max);
            foreach (var (name,entry) in points)
            {
                w.Write(name);
                w.Write(entry.parent);
                V(entry.rest); Q(entry.basis); V(entry.offset); Q(entry.turn);
            }
            return output.ToArray();
        }

        internal static GalarLocators Decode(byte[] packet)
        {
            if (packet.Length>MaxBytes) throw new InvalidDataException("Oversized Shield locators");
            using var r=new BinaryReader(new MemoryStream(packet));
            int version=r.ReadInt32();
            if (version is not (1 or 2)) throw new InvalidDataException("Unknown Shield locators");
            var result=new GalarLocators(r.ReadSingle());
            int n=r.ReadInt32();
            if ((uint)n>8192) throw new InvalidDataException("Oversized Shield locator count");
            Vector3 V()
            {
                var v=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                if (!(v.LengthSquared()<1e10f)) throw new InvalidDataException("Invalid Shield locator");
                return v;
            }
            Quaternion Q()
            {
                var q=new Quaternion(V(),r.ReadSingle());
                if (!(Math.Abs(q.LengthSquared()-1)<.001f)) throw new InvalidDataException("Invalid Shield orientation");
                return Quaternion.Normalize(q);
            }
            if (version==2) { result.min=V(); result.max=V(); }
            for (int i=0;i<n;i++)
                result.points.Add(r.ReadString(),(r.ReadString(),V(),Q(),V(),Q()));
            if (r.BaseStream.Position!=packet.Length) throw new InvalidDataException("Unexpected Shield locator bytes");
            return result;
        }

        internal Dictionary<string,(int parent,Vector3 offset,Quaternion turn)> Bind(TrinityModel target)
        {
            var result=new Dictionary<string,(int,Vector3,Quaternion)>(StringComparer.OrdinalIgnoreCase);
            var (p,q)=MotionVariants.Rests(target);
            var names=new string[p.Length];
            for (int i=0;i<p.Length;i++) names[i]=TrinityMotion.Canon(target.Bones[i].Name);
            foreach (var (name,entry) in points)
            {
                string parent=TrinityMotion.Canon(entry.parent);
                int selected=-1;
                for (int i=0;i<p.Length;i++)
                {
                    // Both readers use centimetres. Only tolerate rounding
                    // between the two serialized rest poses (one tenth mm).
                    if (names[i]!=parent || !(Vector3.DistanceSquared(entry.rest,p[i])<=.0001f)) continue;
                    if (selected>=0) { selected=-1; break; }
                    selected=i;
                }
                if (selected<0) continue;
                var basis=Quaternion.Inverse(q[selected])*entry.basis;
                result.Add(name,(selected,Vector3.Transform(entry.offset,basis),basis*entry.turn));
            }
            return result;
        }
    }
}
