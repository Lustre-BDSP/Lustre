// PC platform layer: sample Alola skeletal curves for the shared battle renderer.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;

namespace PcConvert
{
    internal static class AlolaMotion
    {
        internal static float[] Channel(BinaryReader r,int kind,int frames,float rest)
        {
            var result=new float[frames];
            if (kind<4)
            {
                Array.Fill(result,kind==0 ? rest : kind==3 ? r.ReadSingle() : kind-1);
                return result;
            }
            int n=r.ReadInt32();
            if (kind>5 || n<=0 || n>4096) throw new InvalidDataException("Bad skeletal curve");
            var times=new int[n];
            for (int i=0;i<n;i++) times[i]=frames>256 ? r.ReadUInt16() : r.ReadByte();
            r.BaseStream.Position=(r.BaseStream.Position+3)&~3L;
            var values=new float[n];
            var slopes=new float[n];
            float vs=1,vo=0,ss=1,so=0;
            if (kind==4)
            {
                vs=r.ReadSingle()/65535; vo=r.ReadSingle();
                ss=r.ReadSingle()/65535; so=r.ReadSingle();
            }
            for (int i=0;i<n;i++)
            {
                values[i]=kind==4 ? vs*r.ReadUInt16()+vo : r.ReadSingle();
                slopes[i]=kind==4 ? ss*r.ReadUInt16()+so : r.ReadSingle();
            }
            for (int f=0,i=0;f<frames;f++)
            {
                while (i+1<n && times[i+1]<=f) i++;
                if (f<=times[i] || i+1==n) { result[f]=values[i]; continue; }
                float d=times[i+1]-times[i], t=(f-times[i])/d, u=1-t;
                result[f]=u*u*((1+2*t)*values[i]+t*d*slopes[i])+t*t*((1+2*u)*values[i+1]-u*d*slopes[i+1]);
            }
            return result;
        }

        /// <summary>The surfaces with a texture unit after the first that this clip moves.</summary>
        internal static IEnumerable<string> Sliding(byte[] clip,TrinityModel model)
        {
            try
            {
                return Read(clip,model).LayerTranslation.Where(t=>t.Value.u.Concat(t.Value.v).Any(x=>Math.Abs(x)>1e-4f)).Select(t=>t.Key.material);
            }
            catch (InvalidDataException) { return Array.Empty<string>(); }
        }

        // Two clips in one block. A clip finds its sections from its head, so the second one can follow it: its bytes, its length
        // and a mark.
        const int Joined=0x32455945; // EYE2
        internal static byte[] Join(byte[] first,byte[] second)
        {
            if (second==null || second.Length<4 || BitConverter.ToInt32(second,0)!=0x60000) return first;
            return first.Concat(second).Concat(BitConverter.GetBytes(second.Length)).Concat(BitConverter.GetBytes(Joined)).ToArray();
        }

        /// <summary>The surfaces' tracks of a clip Join added.</summary>
        internal static void Companion(byte[] bytes,TrinityModel model,TrinityMotion motion)
        {
            int end=bytes.Length-8;
            if (end<8 || BitConverter.ToInt32(bytes,end+4)!=Joined) return;
            int size=BitConverter.ToInt32(bytes,end);
            if (size<4 || size>end-4) throw new InvalidDataException("Bad joined clip");
            var other=Read(bytes.AsSpan(end-size,size).ToArray(),model);
            if (other.Frames!=motion.Frames) return;
            foreach (var pair in other.ColorTranslation) motion.ColorTranslation.TryAdd(pair.Key,pair.Value);
        }

        // GF material motion has its own section. The base map is unit zero; later units are kept as offsets
        // from their own rest (LayerTranslation). Read the scale and rotation curves too so translation starts
        // at the correct byte even for units carrying all five channels.
        static void Materials(BinaryReader r,int offset,int length,TrinityModel model,TrinityMotion motion)
        {
            var input=r.BaseStream;
            if (offset<0 || length<8 || length>input.Length-offset)
                throw new InvalidDataException("Bad material section");
            long end=(long)offset+length;
            input.Position=offset;
            int count=r.ReadInt32(), namesSize=r.ReadInt32();
            if ((uint)count>2048 || namesSize<0 || input.Position+4L*count+namesSize>end)
                throw new InvalidDataException("Bad material header");
            var units=new int[count];
            for (int i=0;i<count;i++) units[i]=r.ReadInt32();
            long next=(input.Position+namesSize+3)&~3L;
            var names=new string[count];
            for (int i=0;i<count;i++) names[i]=Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte()));
            if (input.Position>next) throw new InvalidDataException("Bad material names");
            for (int i=0;i<count;i++)
            {
                if ((uint)units[i]>3) throw new InvalidDataException("Bad texture unit count");
                for (int n=0;n<units[i];n++)
                {
                    if (next+12>end) throw new InvalidDataException("Truncated material track");
                    input.Position=next;
                    int unit=r.ReadInt32(), flags=r.ReadInt32(), size=r.ReadInt32();
                    next=input.Position+size;
                    if (size<0 || next>end) throw new InvalidDataException("Bad material track size");
                    if ((flags&0x7e00)==0 || !model.Surfaces.TryGetValue(names[i],out var surface) ||
                        surface.ColorTransform==null) continue;
                    float[] rest=unit==0 ? surface.ColorTransform :
                        surface.UnitTransforms.TryGetValue(unit,out var layer) ? layer : new float[5];
                    float[] Read(int c) => Channel(r,(flags>>(3*c))&7,motion.Frames,c<3 ? rest[c] : 0-rest[c]);
                    for (int c=0;c<3;c++) if (((flags>>(3*c))&7)!=0) Read(c);
                    // (negated like the surfaces' own, see AlolaModel.Material)
                    float[] Offset(int c) => Array.ConvertAll(Read(c),x=>0-x);
                    var (u,v)=(Offset(3),Offset(4));
                    if (input.Position>next) throw new InvalidDataException("Truncated material curve");
                    if (unit==0) motion.ColorTranslation[names[i]]=(u,v);
                    else motion.LayerTranslation[(names[i],unit)]=(u.Select(x=>x-rest[3]).ToArray(),v.Select(x=>x-rest[4]).ToArray());
                }
            }
        }

        // Ultra Sun's second texture unit is the Switch model's Layer1 (LyCol0Tex): Marshadow's Zenith look scrolls
        // BodyA2 / BodyA_lyc by the same V offset in both games. A retargeted owner's unit-1 track therefore moves the
        // target surface's layer from that layer's own rest (both sides are negated, GfModel.LayerUV); surfaces without a
        // layer keep their look. Eyes keep their own iris tracks (the eye clip drives them).
        internal static void LayersToLayer(TrinityMotion motion,TrinityModel target)
        {
            static bool Moves(float[] keys) => keys.Any(x => Math.Abs(x) > 1e-4f);
            foreach (var ((material,unit),(u,v)) in motion.LayerTranslation)
            {
                if (unit!=1 || !Moves(u) && !Moves(v) || material.Contains("eye",StringComparison.OrdinalIgnoreCase) ||
                    !target.Surfaces.TryGetValue(material,out var surface) || surface.IrisSources is not { Length:1 } || !target.Surfaces.TryGetValue(surface.IrisSources[0],out var layer) ||
                    layer.ColorTransform==null) continue;
                var rest=layer.ColorTransform;
                motion.ColorTranslation[surface.IrisSources[0]]=(u.Select(x => rest[3]+x).ToArray(),v.Select(x => rest[4]+x).ToArray());
            }
        }

        internal static TrinityMotion Signature(byte[] bytes,TrinityModel source,TrinityModel target,float targetUnit,bool worldRest=false)
        {
            var motion=Read(bytes,source);
            foreach (var tracks in motion.Bones.Values)
                tracks[2]?.Translate(System.Numerics.Vector3.Zero,100);
            // The source holds bones without keys at their rest. A target that
            // keeps playing its own idle meanwhile needs those rests as keys.
            if (worldRest)
                foreach (var bone in source.Bones)
                {
                    if (motion.Bones.ContainsKey(bone.Name)) continue;
                    var r=bone.Rotation;
                    var t=bone.Translation;
                    motion.Bones.Add(bone.Name,new TrinityMotion.Track[]{null,
                        new(new[]{(float)r[0],(float)r[1],(float)r[2],(float)r[3]},4),
                        new(new[]{(float)t[0]*.01f,(float)t[1]*.01f,(float)t[2]*.01f},3)});
                }
            MotionVariants.RetargetSignature(motion,source,target,targetUnit,worldRest);
            if (motion.Bones.Count==0) throw new InvalidDataException("Incompatible Z-Move owner");
            LayersToLayer(motion,target);
            return motion;
        }

        internal static TrinityMotion Read(byte[] bytes,TrinityModel model)
        {
            using var input=new MemoryStream(bytes);
            using var r=new BinaryReader(input);
            if (r.ReadInt32()!=0x60000) throw new InvalidDataException("Bad GF motion");
            int sections=r.ReadInt32();
            if ((uint)sections>32) throw new InvalidDataException("Bad motion sections");
            var offsets=new Dictionary<int,int>();
            int visibilitySize=0, materialSize=0, skeletonSize=0;
            for (int i=0;i<sections;i++)
            {
                int type=r.ReadInt32();
                int sectionSize=r.ReadInt32();
                offsets[type]=r.ReadInt32();
                if (type==1) skeletonSize=sectionSize;
                if (type==3) materialSize=sectionSize;
                if (type==6) visibilitySize=sectionSize;
            }
            input.Position=offsets[0];
            int frames=checked(r.ReadInt32()+1);
            // A stationary form can have a timed idle with only visibility keys.
            if (frames<1 || frames>4096) throw new InvalidDataException("Bad GF duration");
            var result=new TrinityMotion(frames);
            if (model.Prism!=null) result.Constants=UltraWeather.WaterColors(bytes,frames);
            else if (model.Programs!=null) result.Constants=UltraWeather.WaterColors(bytes,frames,float.NaN);
            if (offsets.TryGetValue(3,out int material))
                Materials(r,material,materialSize,model,result);
            if (offsets.TryGetValue(6,out int visibility))
            {
                if (visibility<0 || visibilitySize<8 || visibilitySize>bytes.Length-visibility)
                    throw new InvalidDataException("Bad visibility section");
                input.Position=visibility;
                int tracks=r.ReadInt32(), length=r.ReadInt32();
                long first=input.Position+length;
                if ((uint)tracks>2048 || length<0 || first+tracks*((frames+7)/8)>visibility+(long)visibilitySize) throw new InvalidDataException("Bad visibility header");
                var shapes=new string[tracks];
                for (int i=0;i<tracks;i++) shapes[i]=Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte()));
                if (input.Position>first) throw new InvalidDataException("Bad visibility names");
                input.Position=first;
                int stride=(frames+7)/8;
                foreach (string shape in shapes)
                {
                    byte[] bits=r.ReadBytes(stride);
                    if (bits.Length!=stride) throw new EndOfStreamException();
                    result.Visibility[shape]=bits;
                }
            }
            if (!offsets.ContainsKey(1)) return result;
            input.Position=offsets[1];
            int count=r.ReadInt32(), size=r.ReadInt32();
            // A material-only clip may retain an empty skeleton header.
            if (skeletonSize==8 && count==0 && size==0) return result;
            if (frames<=1 || frames>4096 || count<1 || count>2048 || count*frames>1000000)
                throw new InvalidDataException("Bad GF motion size");
            long data=input.Position+size;
            var names=new string[count];
            for (int i=0;i<count;i++) names[i]=Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte()));
            var rest=model.Bones.ToDictionary(b=>b.Name);
            foreach (string name in names)
            {
                input.Position=data;
                int flags=r.ReadInt32(), length=r.ReadInt32();
                data=input.Position+length;
                if (!rest.TryGetValue(name,out var bone)) continue;
                var tracks=new TrinityMotion.Track[3];
                for (int i=0;i<3;i++)
                {
                    int bits=(flags>>(i*9))&511;
                    if (bits==0) continue;
                    var xyz=new float[3][];
                    for (int j=0;j<3;j++)
                        xyz[j]=Channel(r,(bits>>(3*j))&7,frames,(float)(i==0 ? bone.Scale[j] : i==1 ? 0 : bone.Translation[j]));
                    int width=i==1 ? 4 : 3;
                    var values=new float[frames*width];
                    for (int f=0;f<frames;f++)
                    {
                        int p=f*width;
                        for (int j=0;j<3;j++) values[p+j]=xyz[j][f];
                        if (i!=1) continue;
                        // The high bit selects Euler XYZ per joint. A single
                        // gesture can mix Euler wrists and axis-angle elbows.
                        if (flags<0)
                        {
                            var q=TrinityModel.Rotation(new double[]{values[p],values[p+1],values[p+2]});
                            for (int j=0;j<4;j++) values[p+j]=(float)q[j];
                            continue;
                        }
                        // Unflagged tracks encode an axis times the half-angle.
                        double x=values[p], y=values[p+1], z=values[p+2], a=Math.Sqrt(x*x+y*y+z*z);
                        float scale=a<1e-9 ? 1 : (float)(Math.Sin(a)/a);
                        for (int j=0;j<3;j++) values[p+j]*=scale;
                        values[p+3]=(float)Math.Cos(a);
                    }
                    tracks[i]=new TrinityMotion.Track(values,width);
                }
                result.Bones[name]=tracks;
            }
            return result;
        }
    }
}
