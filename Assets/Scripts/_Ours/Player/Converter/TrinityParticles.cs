// PC platform layer: sample locally supplied VFXB particle tracks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Float3 = System.Numerics.Vector3;

namespace PcConvert
{
    internal sealed partial class TrinityParticles
    {
        // The GPU evaluates fixed-width interpolation expressions, including
        // terms past the last authored key. Empty rows with repeated times
        // introduce 0/0 even when a later multiply masks the unused term.
        internal static void ExtendKeys(Span<byte> rows,int count)
        {
            if ((uint)count>8 || rows.Length!=128) throw new InvalidDataException("Invalid particle table");
            if (count==0 || count==8) return;
            var last=rows.Slice((count-1)*16,16);
            float time=BitConverter.ToSingle(last.Slice(12));
            for (int i=count;i<8;i++)
            {
                var row=rows.Slice(i*16,16);
                last.CopyTo(row);
                BitConverter.TryWriteBytes(row.Slice(12),time+i);
            }
        }

        // The emitter block layout is version-specific. Keep all offsets relative
        // to the current section and require forward progress on sibling links.
        readonly byte[] bytes;
        readonly Dictionary<ulong,(int header,int end)> primitives=new();
        readonly Dictionary<ulong, (int offset, int count)> volumes = new();
        public readonly List<Emitter> Emitters = new();

        public TrinityParticles(byte[] data)
        {
            bytes = data;
            if (data.Length < 0x20 || Tag(0) != "VFXB" || BitConverter.ToUInt16(data, 10) != 22)
                throw new InvalidDataException("Unsupported particle archive");
            foreach (int section in Chain(BitConverter.ToUInt16(data, 0x16), int.MaxValue))
            {
                if (Tag(section) == "PRMA")
                {
                    foreach (int item in Children(section))
                    {
                        if (Tag(item) != "PRIM") continue;
                        int header = item + 32;
                        if (header > bytes.Length - 0x58) throw new InvalidDataException("Truncated emission volume");
                        int count = BitConverter.ToInt32(bytes, header + 8);
                        if (count == 0) continue;
                        int offset = Relative(header, 0x3c);
                        if (count < 0 || count > (bytes.Length - offset) / 16)
                            throw new InvalidDataException("Invalid emission volume");
                        ulong id=BitConverter.ToUInt64(bytes,header);
                        volumes[id]=(offset,count);
                        long end=header+(long)BitConverter.ToUInt32(bytes,item+4);
                        if (end<=bytes.Length && end>=header+0x58)
                            primitives[id]=(header,(int)end);
                    }
                }
                if (Tag(section) != "ESTA") continue;
                foreach (int set in Children(section))
                {
                    if (Tag(set) != "ESET") continue;
                    foreach (int item in Children(set))
                    {
                        if (Tag(item) != "EMTR") continue;
                        var parent = ReadEmitter(item);
                        foreach (int nested in Children(item))
                            if (Tag(nested) == "EMTR") parent.Children.Add(ReadEmitter(nested));
                        Emitters.Add(parent);
                    }
                }
            }
            if (Emitters.Count == 0) throw new InvalidDataException("Missing emitter set");
            foreach (var e in Emitters.Concat(Emitters.SelectMany(e=>e.Children)))
                e.VolumePoints=volumes.TryGetValue(e.VolumeMesh,out var shape) ? shape.count : 0;
            AssignShaderVariants(Emitters.Concat(Emitters.SelectMany(e=>e.Children)));
        }

        // The same program can be packed with different render states. Keep the original name for
        // each first variant, then number the distinct states in the bank's stable traversal order.
        internal static void AssignShaderVariants(IEnumerable<Emitter> emitters)
        {
            var variants=new Dictionary<int,List<(int blend,int depth,bool write,int faces,bool stripe)>>();
            foreach (var e in emitters)
            {
                if (!variants.TryGetValue(e.ShaderIndex,out var states)) variants[e.ShaderIndex]=states=new();
                var state=(e.BlendEnabled ? e.Blend : -1,e.DepthTest ? e.DepthFunction : -1,
                    e.DepthTest && e.DepthWrite,e.Faces,e.Stripe!=null);
                int index=states.IndexOf(state);
                if (index<0) { index=states.Count; states.Add(state); }
                e.ShaderVariant=index;
            }
        }

        // VFXB section lengths include the header, so its 32 bytes
        // come off CSDP's size for the shader constants.
        int SectionEnd(int item)
        {
            uint size=BitConverter.ToUInt32(bytes,item+4);
            int next=BitConverter.ToInt32(bytes,item+12);
            if (size<32 || size>bytes.Length-item || next>0 && size>next)
                throw new InvalidDataException("Invalid particle section length");
            return item+(int)size;
        }

        Emitter ReadEmitter(int item)
        {
            int start = Relative(item, 0x14);
            if (start>SectionEnd(item)-0xac0)
                throw new InvalidDataException("Truncated particle block");
            var emitter=new Emitter(bytes,start);
            if (BitConverter.ToInt32(bytes,item+16)!=-1)
                foreach (int attribute in Chain(Relative(item,16),int.MaxValue))
                {
                    string tag=Tag(attribute);
                    int end=SectionEnd(attribute);
                    int slot=tag switch {
                        "EAC0"=>0, "EAC1"=>1, "EAA0"=>2, "EAA1"=>3,
                        "EAET"=>4, "EAER"=>5, "EAES"=>6, "EASL"=>7, "EATR"=>8,
                        "EAPL"=>9, "EAOV"=>10, "EADV"=>11, "EASS"=>12, "EAGV"=>13, _=>-1
                    };
                    if (slot>=0)
                    {
                        emitter.ReadCurve(slot,Relative(attribute,20),end);
                        continue;
                    }
                    // Field-simulated sprites receive current positions from
                    // the host even when the shader needs no direction input.
                    if (tag=="FRND") emitter.HasRandomField=true;
                    if (tag is "FRND" or "FSPN" or "FCLN" or "FMAG" or "FCOV" or "FCOL" or "FPAD" or "FRN1")
                    {
                        int fieldData=Relative(attribute,20);
                        int fieldLength=end-fieldData;
                        if (tag=="FRND") emitter.Noise=new NoiseField(bytes,fieldData,fieldLength);
                        else if (tag=="FSPN") emitter.Spin=new SpinField(bytes,fieldData,fieldLength);
                        else if (tag=="FCLN") emitter.Curl=new CurlField(bytes,fieldData,fieldLength);
                        else if (tag=="FMAG") emitter.MagnetBlock=(fieldData,fieldLength);
                        else if (tag=="FCOL") emitter.CollisionBlock=(fieldData,fieldLength);
                        else if (tag=="FRN1") emitter.ImpulseBlock=(fieldData,fieldLength);
                        else if (tag=="FPAD") emitter.PositionBlock=(fieldData,fieldLength);
                        else emitter.ConvergeBlock=(fieldData,fieldLength);
                    }
                    // Violet keeps each field block and reports
                    // their presence in a static flag word.
                    int field=tag switch {
                        "FRND"=>2, "FPAD"=>4, "FMAG"=>8, "FCOV"=>0x10, "FSPN"=>0x20,
                        "FCOL"=>0x40, "FCLN"=>0x80, "FRN1"=>0x100, _=>0
                    };
                    if (field!=0) { emitter.FieldBits|=field; continue; }
                    if (tag is not ("CSDP" or "EP02" or "EP03" or "EP04")) continue;
                    int data=Relative(attribute,20);
                    int available=end-data;
                    if (tag=="EP04")
                    {
                        if (available<80 || emitter.CameraBox!=null)
                            throw new InvalidDataException("Malformed camera particle box");
                        emitter.CameraBox=new CameraVolume(bytes,data);
                        continue;
                    }
                    if (tag!="CSDP")
                    {
                        emitter.Stripe=new StripeProfile(bytes,data,available,tag=="EP03");
                        continue;
                    }
                    // Copy exactly the payload. The runtime zero-fills the
                    // rest of the 512-byte uniform block. Shorter banks can
                    // otherwise upload the next emitter as shader data.
                    if (available is <80 or >512 || available%4!=0)
                        throw new InvalidDataException("Invalid particle shader parameters");
                    emitter.Custom=bytes.AsSpan(data,available).ToArray();
                }
            return emitter;
        }

        // Emission and draw streams can reference the same PRIM positions.
        public IEnumerable<(float x, float y, float z)> Points(ulong id)
        {
            if (!volumes.TryGetValue(id, out var mesh)) yield break;
            for (int i = 0; i < mesh.count; i++)
            {
                int p = mesh.offset + i * 16;
                yield return (BitConverter.ToSingle(bytes, p), BitConverter.ToSingle(bytes, p + 4), BitConverter.ToSingle(bytes, p + 8));
            }
        }

        string Tag(int offset) => Encoding.ASCII.GetString(bytes, offset, 4);
        int Relative(int section, int field)
        {
            int distance = BitConverter.ToInt32(bytes, section + field);
            if (distance < 32 || distance > bytes.Length - section)
                throw new InvalidDataException("Invalid particle section offset");
            return section + distance;
        }

        IEnumerable<int> Children(int parent)
        {
            int count = BitConverter.ToUInt16(bytes, parent + 0x1c);
            if (count == 0) yield break;
            foreach (int child in Chain(Relative(parent, 8), count)) yield return child;
        }

        IEnumerable<int> Chain(int offset, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (offset < 32 || offset > bytes.Length - 32) throw new InvalidDataException("Truncated particle section");
                yield return offset;
                if (i == count - 1) yield break;
                if (BitConverter.ToInt32(bytes, offset + 12) == -1)
                {
                    if (count != int.MaxValue) throw new InvalidDataException("Incomplete particle section list");
                    yield break;
                }
                offset = Relative(offset, 12);
            }
        }

        // Unity culls before the vertex program expands the particle. The
        // 100-metre envelope also needs conversion to emitter-local units,
        // or the side shot loses its beam once the muzzle leaves the frame.
        // Lustre envelope, not a source bound: Violet has no per-mesh bound.
        // Its only cull is the whole effect's view test (EMTR attribute CUDP,
        // version 4 and later: a sphere radius, the largest over the sets;
        // one mode turns the test off).
        // A sphere per effect, not per
        // emitter node, and move cameras always frame the effect, so the
        // envelope (never culling, like mode 2) draws what Violet draws.
        internal static float MoveUnit(bool galar) => galar ? .01f : 1f;

        // The horizontal way out from the emitter's axis. Shield and Violet take a random one
        // for a particle born on the axis: that spreads the bolts of Thunder Cage, all born at one point, into a cage.
        internal static (float x,float z) Outward(float x,float z,Func<float> random)
        {
            float square=x*x+z*z;
            if (square<=1.1920929e-7f)
            {
                x=2*random()-1;
                z=2*random()-1;
                square=x*x+z*z;
            }
            if (square==0) return (0,0);
            float scale=1/MathF.Sqrt(square);
            return (x*scale,z*scale);
        }
        internal static float ParticleBoundsSize(bool galar) => 100f / MoveUnit(galar);

        // Z-A takes the length of each mount column
        // independently. A zero axis stays zero, and a mirror keeps its sign.
        internal static (float x,float y,float z) DirectionColumn(float x,float y,float z)
        {
            float length=MathF.Sqrt(x*x+y*y+z*z);
            return length>0 ? (x/length,y/length,z/length) : default;
        }

        // Violet packs two complete affine transforms.
        // The volume projector inverts the second one in the vertex shader.
        // Leaving its homogeneous row at zero makes every decal singular.
        internal static void EmitterBases<T>(T[] block,T x,T y,T z,T dx,T dy,T dz,T homogeneous)
        {
            block[4]=x; block[5]=y; block[6]=z; block[7]=homogeneous;
            block[8]=dx; block[9]=dy; block[10]=dz; block[11]=homogeneous;
        }

        // Mesh particles in the staged actor frame, whose basis is reflected
        // for Unity's handedness. Plain billboards (display type 0) and
        // polygons (type 3) come out with the authored winding, whether the
        // program reads the dynamic block or per-particle matrix rows.
        // Y-billboards and ribbons (types 1 and 7) combine the emitter axis
        // with the camera and come out reversed, like the rest of the scene.
        internal static bool ActorFrameKeepsWinding(int orientation) => orientation is 0 or 3;

        // Move emitters' triangle order. The source culls by the
        // emitter's own setting (1 culls back faces, 2 front faces)
        // with one front-face setting for every emitter (counter-clockwise);
        // Unity's front faces are clockwise, so a triangle drawn where the
        // source draws it needs its indices reversed. The move frame is the
        // source's mirrored (world and node X negated, mesh X negated: the
        // same picture), and a vertex program keeps or loses its winding
        // under that mirror by how it builds its corners: from the camera
        // rows it keeps it, through a cross product with an emitter,
        // velocity or world axis it loses it. Evaluating the translated
        // vertex transform of 236 move programs (Galar and Violet, every
        // display type) in both frames: generated quads keep it only when
        // camera-facing (type 0), meshes and primitives lose it only then.
        // Galar and Violet corners map alike, so the rule has no game term.
        // (It also covers the world-mounted plain billboard meshes
        // found culled, Fickle Beam's red smoke in bank 0af3.)
        internal static bool MirrorFlipsWinding(bool generated,int orientation) => generated ? orientation!=0 : orientation==0;

        internal static bool ReverseMoveTriangles(bool generated,int orientation) => !MirrorFlipsWinding(generated,orientation);

        // A move's particle stands in a frame whose X is mirrored: its own
        // turn about Y and Z runs the other way there. Left as authored,
        // Jungle Healing's dome spun against the game's and swept its
        // brightest band past the lens, Psyblade cut from the wrong corner
        // with its glow, and Electro Shot's elbows folded back into the body.
        // A camera-facing particle (type 0) has no mirrored frame around it.
        internal static bool MirrorsSpin(int orientation) => orientation!=0;

        // The axis table: +X, -X, +Y, -Y, +Z,
        // -Z. A cap built around +Y turns the shortest way onto that axis.
        internal static (float x,float y,float z) AxisTurn(int axis,(float x,float y,float z) v) => axis switch {
            0=>(v.y,-v.x,v.z),
            1=>(-v.y,v.x,v.z),
            3=>(v.x,-v.y,-v.z),
            4=>(v.x,-v.z,v.y),
            5=>(v.x,v.z,-v.y),
            _=>v
        };

        static (float x,float y,float z) Unit3(float x,float y,float z)
        {
            float length=MathF.Sqrt(x*x+y*y+z*z);
            return length>0 ? (x/length,y/length,z/length) : (0,0,0);
        }

        // Stop ends an infinite emitter immediately. Only finite particles
        // with a remaining lifetime can outlive a non-killing stop.
        internal static int MoveEnd(bool kill,bool infinite,int stop,int duration)=>
            kill || infinite ? stop : duration;

        // Violet: with the same-divide sequence at 0, a
        // divided circle (2) or line (13) emits every division rate times per
        // tick. A random (1) or advancing (2) sequence emits rate particles.
        internal static int BurstSize(int volume,int rate,int divisions,int sequence)=>
            Math.Max(1,volume is 2 or 13 && sequence==0 && divisions>0 ? checked(divisions*Math.Max(1,rate)) : rate);

        // Each emission attempt adds the rate, less up to the
        // random percentage, to a carry and emits its whole part. An
        // attempt that emits nothing resets the interval clock to zero, so
        // the next one comes a tick after the interval. Where the carry
        // starts is not found yet, so the first attempt keeps the whole
        // burst it had before. Returns (tick, particles) per emission.
        // After each emission the next interval is the base interval
        // + 1 plus a whole random part; an attempt that emits
        // nothing keeps the interval it had.
        internal static List<(int start,int count)> RootBursts(float rate,int randomPercent,int interval,int ticks,Func<float> unit)=>
            RootBursts(rate,randomPercent,interval,ticks,unit,0,null);

        internal static List<(int start,int count)> RootBursts(float rate,int randomPercent,int interval,int ticks,Func<float> unit,
            int intervalRandom,Func<float> intervalUnit)
        {
            if (!(rate>0)) throw new InvalidDataException("Invalid emission rate");
            return RootBursts(rate,_=>rate,randomPercent,interval,ticks,unit,intervalRandom,intervalUnit);
        }

        internal static List<(int start,int count)> RootBursts(float rate,Func<int,float> rateAt,int randomPercent,int interval,int ticks,
            Func<float> unit,int intervalRandom,Func<float> intervalUnit)
        {
            if (intervalRandom<0 || intervalRandom>0 && intervalUnit==null) throw new InvalidDataException("Invalid emission interval");
            if (!(rate>=0 && rate<=16000) || interval<1) throw new InvalidDataException("Invalid emission rate");
            var bursts=new List<(int,int)>();
            float carry=0;
            long total=0;
            int step=interval;
            for (int t=0;t<ticks;)
            {
                int count;
                float now=rateAt(t);
                if (!(now>=0 && now<=16000)) throw new InvalidDataException("Invalid keyed emission rate");
                if (t==0) count=Math.Max(1,(int)now);
                else
                {
                    float add=now;
                    if (randomPercent!=0) add+=rate*(randomPercent/-100f)*unit();
                    carry=Math.Max(0,carry+add);
                    count=(int)carry;
                    carry-=count;
                }
                if (count>0)
                {
                    // The pool limit, before an unbounded window fills memory.
                    if ((total+=count)>16000) throw new InvalidDataException("Excess particle count");
                    bursts.Add((t,count));
                    step=interval+(intervalRandom>0 ? (int)Math.Min(intervalRandom-1,Math.Floor(intervalUnit()*intervalRandom)) : 0);
                }
                t+=count>0 ? step : step+1;
            }
            return bursts;
        }

        // The division a same-divide birth takes. Sequence 0 is
        // the birth's index in its tick, 1 a random division, 2 a counter
        // that advances by one per birth across ticks.
        internal static int DivisionIndex(int sequence,int birth,int burst,int divisions,float random)=>
            sequence switch {
                1=>Math.Min(divisions-1,(int)(random*divisions)),
                2=>birth%Math.Max(1,divisions),
                _=>birth%Math.Max(1,burst)
            };

        // Identical banks on different joints must not share every lifetime,
        // direction and fade. Keep replay deterministic without using battle RNG.
        internal static int InstanceSeed(int seed,int instance) =>
            unchecked(seed ^ (instance * (int)0x9e3779b9));

        // Linked bolts can share the same texture, so a texture seed and
        // bank offset alone give both meshes the same size and lifetime.
        internal static int EmitterStream(int bank,int ordinal) =>
            unchecked(bank + ordinal * (int)0x85ebca6b);

        // Violet seeds every emitter instance on its own (one generator
        // per instance). Children seeded by texture alone share a stream when
        // two of them use one texture (a bank's fire and fire_sub would draw
        // the same particles on top of each other). A stream already taken in
        // the bank (`used`: the texture seeds handed out so far) moves on to
        // the next instance; the first keeps its stream, and its pictures.
        internal static int UniqueStream(System.Collections.Generic.ISet<int> used,ulong texture,int instance)
        {
            int stream=instance;
            for (int n=1;!used.Add(InstanceSeed(unchecked((int)texture),stream));n++)
                stream=EmitterStream(instance,n);
            return stream;
        }

        // Violet: an emitter without a finite duration skips the end test
        // and emits at its interval until Particle/Stop or the effect ends.
        // Only a finite emitter stops after its duration.
        internal static int EmissionTicks(int duration,int window,bool finite) =>
            finite ? duration : window;

        // Violet sizes an emitter's pool by how many particles can be alive
        // at once (rate x (life / (interval + 1) + 1), a child's
        // times its parent's pool), not by how many it emits. Lustre draws
        // every birth of a stream from one mesh; a stream too big for one
        // mesh shares its draw slots the same way: a slot takes the next
        // birth once its particle's life has passed (age - start > life).
        internal const int ChildSlots=16000;
        // Bound the CPU schedule separately from resident GPU slots. Shield's
        // divided circles can fill many successive generations in one shot.
        internal const int ChildSchedule=1<<16;
        // Returns each birth's slot; slots open in birth order, so the first
        // births of the slots are in birth order too.
        internal static int[] ShareSlots(IReadOnlyList<(int start,int life)> births,out int slots,int capacity=int.MaxValue)
        {
            var order=Enumerable.Range(0,births.Count).OrderBy(i=>births[i].start).ToArray();
            var slotOf=new int[births.Count];
            // A min-heap of (last tick alive, slot).
            var heap=new List<(long end,int slot)>();
            slots=0;
            foreach (int i in order)
            {
                var (start,life)=births[i];
                if (life<0) throw new InvalidDataException("Invalid particle life");
                int slot;
                if (heap.Count>0 && heap[0].end<start)
                {
                    slot=heap[0].slot;
                    heap[0]=heap[^1];
                    heap.RemoveAt(heap.Count-1);
                    for (int k=0;;)
                    {
                        int l=2*k+1, r=l+1, m=k;
                        if (l<heap.Count && heap[l].end<heap[m].end) m=l;
                        if (r<heap.Count && heap[r].end<heap[m].end) m=r;
                        if (m==k) break;
                        (heap[k],heap[m])=(heap[m],heap[k]);
                        k=m;
                    }
                }
                else
                {
                    if (slots>=capacity) throw new InvalidDataException("Too many concurrent particles");
                    slot=slots++;
                }
                slotOf[i]=slot;
                heap.Add(((long)start+life,slot));
                for (int k=heap.Count-1;k>0;)
                {
                    int parent=(k-1)/2;
                    if (heap[parent].end<=heap[k].end) break;
                    (heap[k],heap[parent])=(heap[parent],heap[k]);
                    k=parent;
                }
            }
            return slotOf;
        }

        // Lustre limit (ParticleBatch.Period): the shortest whole number of
        // emission steps that outlasts the longest particle life, so a
        // repeated slot is always dead before it is born again.
        internal static int EmissionPeriod(int life,float lifeRandom,int step)
        {
            if (life<0 || step<1) throw new InvalidDataException("Invalid emission period");
            long longest=life+(long)Math.Ceiling(life*Math.Abs(lifeRandom))+1;
            long period=(longest+step-1)/step*step;
            if (period>PersistentPeriodLimit) throw new InvalidDataException("Excess emission period");
            return (int)period;
        }
        const int PersistentPeriodLimit=1<<16;

        // A child started over its parent's life emits until the
        // parent dies unless it is finite.
        internal static int ChildEmissionEnd(int begin,int duration,int parentLife,bool finite) =>
            finite ? Math.Min(parentLife,checked(begin+duration)) : parentLife;

        // Violet builds the emitter matrix as Rz*Ry*Rx: X applies first.
        // Unity's Euler applies Z, X, then Y. Moves reflect X, which keeps the
        // X angle and negates Y and Z. Returns (x,y,z,w); angles in degrees.
        internal static (float x,float y,float z,float w) EulerXyz(float x,float y,float z,bool mirrorX)
        {
            if (mirrorX) { y=-y; z=-z; }
            static (float s,float c) Half(float degrees)
            {
                double h=degrees*Math.PI/360;
                return ((float)Math.Sin(h),(float)Math.Cos(h));
            }
            var (sx,cx)=Half(x);
            var (sy,cy)=Half(y);
            var (sz,cz)=Half(z);
            // qz*qy*qx
            return (cz*cy*sx-sz*sy*cx, cz*sy*cx+sz*cy*sx, sz*cy*cx-cz*sy*sx, cz*cy*cx+sz*sy*sx);
        }

        internal static int ParticleCount(int rate, int duration, int interval, int window)
        {
            long count = (long)Math.Max(1, rate) * BurstCount(Math.Max(1, duration), interval, window);
            if (count > 16000) throw new InvalidDataException("Excess particle count");
            return (int)count;
        }

        // Each parent starts its own fractional emission clock. Computing
        // consecutive totals keeps skipped display frames deterministic.
        internal static int ChildBurst(float rate,int burst)
        {
            if (!(rate>=0 && rate<=ChildSlots) || burst<0) throw new InvalidDataException("Invalid child burst");
            return (int)(Math.Floor((burst+1d)*rate)-Math.Floor((double)burst*rate));
        }

        internal static int BurstCount(int duration, int interval, int window)
        {
            int ticks = Math.Min(duration, window);
            return ticks <= 0 ? 0 : 1 + (ticks - 1) / Math.Max(1, checked(interval + 1));
        }

        // The vertex program uses analytic constant acceleration for unit
        // drag and a geometric sum otherwise. Return the last displacement
        // too, so a skipped display frame cannot rotate a moving streak.
        // Field keys: a flag, a loop flag, a random phase
        // scale, the key count and a loop length, then up to eight keys of
        // XYZ and time. Without a loop the time is the age over the
        // emitter's nominal life.
        internal sealed class FieldCurve
        {
            readonly bool loop;
            readonly float phase;
            readonly int period;
            readonly (float x,float y,float z,float t)[] keys;

            internal static FieldCurve Read(byte[] bytes,int at,int available)
            {
                if (available<0x94 || BitConverter.ToInt32(bytes,at)==0) return null;
                return new FieldCurve(bytes,at);
            }

            FieldCurve(byte[] bytes,int at)
            {
                loop=BitConverter.ToInt32(bytes,at+4)!=0;
                phase=BitConverter.ToUInt32(bytes,at+8);
                int count=BitConverter.ToInt32(bytes,at+12);
                period=BitConverter.ToInt32(bytes,at+16);
                if (count<0 || count>8 || loop && period<=0) throw new InvalidDataException("Invalid field keys");
                keys=new (float,float,float,float)[count];
                for (int i=0;i<count;i++)
                {
                    int k=at+0x14+16*i;
                    keys[i]=(BitConverter.ToSingle(bytes,k),BitConverter.ToSingle(bytes,k+4),
                        BitConverter.ToSingle(bytes,k+8),BitConverter.ToSingle(bytes,k+12));
                    var point=keys[i];
                    if (!float.IsFinite(point.x) || !float.IsFinite(point.y) || !float.IsFinite(point.z) || !float.IsFinite(point.t))
                        throw new InvalidDataException("Nonfinite particle field key");
                }
            }

            internal (float x,float y,float z) At(float age,int life,float random)
            {
                if (keys.Length==0) return (0,0,0);
                if (keys.Length==1) return (keys[0].x,keys[0].y,keys[0].z);
                float span=loop ? period : Math.Max(1,life);
                if (loop)
                {
                    age=(random*phase*period+age)%period;
                }
                float t=age/span;
                var last=keys[^1];
                if (t>=last.t) return (last.x,last.y,last.z);
                if (t<keys[0].t) return (keys[0].x,keys[0].y,keys[0].z);
                for (int i=1;i<keys.Length;i++)
                {
                    var (a,b)=(keys[i-1],keys[i]);
                    if (t<a.t || t>=b.t) continue;
                    float f=(t-a.t)/(b.t-a.t);
                    return (a.x+(b.x-a.x)*f,a.y+(b.y-a.y)*f,a.z+(b.z-a.z)*f);
                }
                return (0,0,0);
            }
        }

        // Violet maps the unscaled emitter origin into
        // the scaled frame, or into a detached particle's
        // captured birth frame. The authored target is added *after* this
        // inverse transform. A singular frame has no projected displacement.
        internal readonly struct TargetFrame
        {
            readonly Float3 x,y,z,origin;
            internal TargetFrame(Float3 a,Float3 b,Float3 c,Float3 origin)
            {
                var cross=Float3.Cross(b,c);
                float determinant=Float3.Dot(a,cross);
                float scale=determinant==0 ? 0 : 1/determinant;
                x=cross*scale;
                y=Float3.Cross(c,a)*scale;
                z=Float3.Cross(a,b)*scale;
                this.origin=origin;
            }
            internal Float3 Offset(Float3 point,float mirror)
            {
                var d=point-origin;
                return new Float3(mirror*Float3.Dot(d,x),Float3.Dot(d,y),Float3.Dot(d,z));
            }
        }

        // Violet has two target fields. One steers the selected
        // velocity components, whereas the other converges the position
        // after spin. Only the latter includes the dynamics multiplier.
        internal sealed class TargetField
        {
            readonly Float3 target,axes;
            readonly float strength;
            readonly FieldCurve curve;
            readonly bool magnet;

            internal readonly bool RelativeToEmitter;
            internal static TargetField Read(byte[] bytes,int at,int length,bool magnet)
            {
                if (length==0 && at==0) return null;
                if (length<20 || at<0 || length>bytes.Length-at)
                    throw new InvalidDataException("Truncated particle target field");
                // FMAG uses a separate world-space calculation. The Violet
                // move banks supply only its local variant.
                if (magnet && bytes[at]!=0) return null;
                return new TargetField(bytes,at,length,magnet);
            }

            TargetField(byte[] bytes,int at,int length,bool magnet)
            {
                this.magnet=magnet;
                RelativeToEmitter=bytes[at]!=0;
                float Read(int offset)
                {
                    float value=BitConverter.ToSingle(bytes,at+offset);
                    return float.IsFinite(value) ? value : throw new InvalidDataException("Invalid particle target");
                }
                int xyz=magnet ? 8 : 4;
                target=new Float3(Read(xyz),Read(xyz+4),Read(xyz+8));
                strength=Read(magnet ? 4 : 16);
                axes=magnet ? new Float3(bytes[at+1]==0 ? 0 : 1,bytes[at+2]==0 ? 0 : 1,bytes[at+3]==0 ? 0 : 1) : Float3.One;
                if (length<20+0x94 && (length<24 || BitConverter.ToInt32(bytes,at+20)!=0))
                    throw new InvalidDataException("Truncated particle target keys");
                curve=FieldCurve.Read(bytes,at+20,length-20);
            }

            internal Float3 Step(int tick,int life,float random,Float3 position,Float3 velocity,float size,float dynamics,Float3 offset=default)
            {
                float gain=curve==null ? strength : curve.At(tick,life,random).x;
                var delta=target*size-position;
                if (RelativeToEmitter) delta+=offset;
                return magnet ? velocity+(delta-velocity)*axes*gain : position+delta*(gain*dynamics);
            }
        }

        // Violet tests a strict crossing after integration and
        // gravity, before noise and attraction. For world planes we only
        // need the Y row of the basis and the inverse's Y column.
        internal readonly struct FloorFrame
        {
            readonly Float3 row,correction;
            readonly float origin;
            internal FloorFrame(Float3 x,Float3 y,Float3 z,float height)
            {
                row=new Float3(x.Y,y.Y,z.Y);
                origin=height;
                var yz=Float3.Cross(y,z);
                float determinant=Float3.Dot(x,yz);
                correction=determinant==0 ? default :
                    new Float3(yz.Y,Float3.Cross(z,x).Y,Float3.Cross(x,y).Y)/determinant;
            }

            internal float Height(Float3 v)=>origin+Float3.Dot(row,v);
            internal Float3 Clamp(Float3 v,float depth)=>v+depth*correction;
            internal Float3 Reflect(Float3 v,float rebound)=>v-(1+rebound)*Float3.Dot(row,v)*correction;
        }

        internal sealed class CollisionField
        {
            internal readonly bool World;
            readonly bool expire;
            readonly float plane,rebound,retention;
            readonly int limit;

            internal static CollisionField Read(byte[] data,int at,int length,float unit=1)
            {
                if (length==0 && at==0) return null;
                if (length<20 || at<0 || length>data.Length-at)
                    throw new InvalidDataException("Truncated particle collision field");
                return new CollisionField(data,at,unit);
            }

            CollisionField(byte[] data,int at,float unit)
            {
                expire=data[at]==1;
                World=data[at+1]!=0;
                // The local floor stays in bank units. The world transform
                // already includes Shield's centimetre scale.
                plane=BitConverter.ToSingle(data,at+4)*(World ? unit : 1);
                rebound=BitConverter.ToSingle(data,at+8);
                limit=BitConverter.ToInt32(data,at+12);
                retention=BitConverter.ToSingle(data,at+16);
                if (data[at]>1 || limit< -1 || !float.IsFinite(plane) || !float.IsFinite(rebound) || !float.IsFinite(retention))
                    throw new InvalidDataException("Invalid particle collision field");
            }

            // Returns true when the emitter sets the particle life to the current age.
            internal bool Step(ref Float3 point,ref Float3 velocity,ref int hits,in FloorFrame frame,float size)
            {
                if (limit>=0 && hits>=limit) return false;
                float depth=World ? plane-frame.Height(point) : plane*size-point.Y;
                if (!(depth>0)) return false;
                if (!World) point.Y=plane*size;
                if (expire) return true;
                if (World)
                {
                    point=frame.Clamp(point,depth);
                    velocity=frame.Reflect(velocity,rebound);
                }
                else velocity.Y*=-rebound;
                velocity*=retention;
                hits++;
                return false;
            }
        }

        // FRND. Each update adds the change of a sum of four
        // sines over one step, per axis, scaled by the amplitude. The phase
        // runs at 2 pi per interval; type 0 offsets it by the particle's
        // random vector, type 1 by the emitter time. Built-in sines have
        // the default weights and periods the banks also store.
        internal sealed class NoiseField
        {
            internal readonly int Kind, Interval;
            internal readonly bool Custom, Warp;
            internal readonly (float x,float y,float z) Amplitude;
            internal readonly float Speed, Offset;
            internal readonly float[] Weights=new float[4], Periods=new float[4];
            internal readonly FieldCurve Curve;
            internal NoiseField(byte[] bytes,int at,int available)
            {
                if (available<0x3c) throw new InvalidDataException("Truncated random field");
                Kind=bytes[at]; Custom=bytes[at+1]!=0; Warp=bytes[at+2]!=0;
                float F(int o)=>BitConverter.ToSingle(bytes,at+o);
                Amplitude=(F(4),F(8),F(12));
                Interval=BitConverter.ToInt32(bytes,at+0x10);
                Speed=F(0x14); Offset=F(0x18);
                for (int i=0;i<4;i++) { Weights[i]=F(0x1c+4*i); Periods[i]=F(0x2c+4*i); }
                Curve=FieldCurve.Read(bytes,at+0x3c,available-0x3c);
            }

            // The waves of a field that does not bring its own, as (weight, period in intervals).
            static readonly (float weight,float period)[] seededWaves={(4,.6f),(3,.42f),(2,.23f),(1.5f,.15f)};
            // The drifting kinds have weights 3, 2 and 1.5 on the same period .42: one wave of their sum.
            static readonly (float weight,float period)[] driftingWaves={(4,.6f),(6.5f,.42f)};
            // Where each axis of a drifting kind starts, in intervals. Without it all three would move alike.
            const float DriftStartY=.31415f, DriftStartZ=.92653f;

            /// <summary>How far the wobble moves a particle in this one tick, in bank axes. The wobble is a sum of sines
            /// over time, and a tick is the difference between two moments of it.</summary>
            internal (float x,float y,float z) Step(int age,int emitterTime,float drag,int life,(float x,float y,float z) random)
            {
                if (Interval<=0) return (0,0,0);
                var amplitude=Curve==null ? Amplitude : Curve.At(age,life,random.x);
                // A warped field runs on the way travelled, so drag slows the wobble with the particle.
                double time=Warp && drag!=1 ? Travel(age,drag).velocity : age;

                // Kind 0 starts each particle at a random moment. The others share the emitter's moving start, with a
                // random offset to both sides, and the start's own movement in this tick (drift) is taken out again.
                double drift=0, startX, startY, startZ;
                if (Kind==0)
                {
                    startX=(double)random.x*Interval;
                    startY=(double)random.y*Interval;
                    startZ=(double)random.z*Interval;
                }
                else
                {
                    drift=Speed*.01*Interval;
                    double common=drift*emitterTime, scatter=Offset*.01*Interval;
                    startX=common+scatter*(2.0*random.x-1);
                    startY=common+scatter*(2.0*random.y-1)+DriftStartY*(double)Interval;
                    startZ=common+scatter*(2.0*random.z-1)+DriftStartZ*(double)Interval;
                }

                // sin(q + h) - sin(q) = 2 sin(h/2) cos(q + h/2): the first factor is the same for all axes, which leaves
                // one cosine per difference and axis, and none for the drift of a field without speed.
                double stride=1+drift, middle=time+.5*stride, driftMiddle=.5*drift;
                double x=0, y=0, z=0;
                var builtin=Kind==0 ? seededWaves : driftingWaves;
                int count=Custom ? Weights.Length : builtin.Length;
                for (int i=0;i<count;i++)
                {
                    var (weight,period)=Custom ? (Weights[i],Periods[i]) : builtin[i];
                    if (weight==0 || period==0) continue;
                    double rate=2*Math.PI/((double)Interval*period);
                    double gain=2*weight*Math.Sin(.5*rate*stride);
                    x+=gain*Math.Cos(rate*(startX+middle));
                    y+=gain*Math.Cos(rate*(startY+middle));
                    z+=gain*Math.Cos(rate*(startZ+middle));
                    if (drift==0) continue;
                    gain=2*weight*Math.Sin(.5*rate*drift);
                    x-=gain*Math.Cos(rate*(startX+driftMiddle));
                    y-=gain*Math.Cos(rate*(startY+driftMiddle));
                    z-=gain*Math.Cos(rate*(startZ+driftMiddle));
                }
                return ((float)(x*amplitude.x),(float)(y*amplitude.y),(float)(z*amplitude.z));
            }
        }

        // FSPN. Each update turns the position about one bank
        // axis by the speed (radians, or a degree curve) and then pushes it
        // away from that axis by the diffusion.
        internal sealed class SpinField
        {
            internal readonly float Speed, Diffusion;
            internal readonly int Axis;
            internal readonly FieldCurve SpeedCurve, DiffusionCurve;

            internal SpinField(byte[] bytes,int at,int available)
            {
                if (available<0x10) throw new InvalidDataException("Truncated spin field");
                Speed=BitConverter.ToSingle(bytes,at);
                Axis=BitConverter.ToInt32(bytes,at+4);
                Diffusion=BitConverter.ToSingle(bytes,at+8);
                SpeedCurve=FieldCurve.Read(bytes,at+0xc,available-0xc);
                DiffusionCurve=available>=0xa0 ? FieldCurve.Read(bytes,at+0xa0,available-0xa0) : null;
            }

            internal (float x,float y,float z) Step(int age,int life,float random,(float x,float y,float z) p,float size,float dynamics=1)
            {
                float speed=(SpeedCurve!=null ? SpeedCurve.At(age,life,random).x*MathF.PI/180 : Speed)*dynamics;
                float push=(DiffusionCurve!=null ? DiffusionCurve.At(age,life,random).x : Diffusion)*size*dynamics;
                float s=MathF.Sin(speed), c=MathF.Cos(speed);
                (float u,float v) Turn(float a,float b,bool forward)
                {
                    var (x,y)=forward ? (c*a+s*b,c*b-s*a) : (c*a-s*b,c*b+s*a);
                    float length=MathF.Sqrt(x*x+y*y);
                    if (push==0 || !(length>0)) return (x,y);
                    return (x+x*push/length,y+y*push/length);
                }
                switch (Axis)
                {
                    case 0: { var (y,z)=Turn(p.y,p.z,true); return (p.x,y,z); }
                    case 1: { var (x,z)=Turn(p.x,p.z,false); return (x,p.y,z); }
                    case 2: { var (x,y)=Turn(p.x,p.y,true); return (x,y,p.z); }
                    default: return p;
                }
            }
        }

        internal static float Dynamics(float range,float unit)=>1+range*(1-2*unit);
        // The initial velocity is scaled by 1 - u * random / 100
        // (times the set's own factor, 1 unless the game sets it): a random
        // speed only ever slows a particle down.
        internal static float SpeedFactor(float range,float unit)=>1-range*unit;

        // With a cone angle, y is uniform in [1 - cone/90, 1]
        // (a uniform spherical cap), the angle around it uniform, and the
        // cap's +Y is turned onto the normalised direction.
        internal static (float x,float y,float z) ConeDirection((float x,float y,float z) direction,float cone,float u,float v)
        {
            float c=1-cone/90f;
            float y=c+(1-c)*u;
            float r=MathF.Sqrt(MathF.Max(0,1-y*y));
            float phi=2*MathF.PI*v;
            float lx=r*MathF.Cos(phi), lz=r*MathF.Sin(phi);
            float n=MathF.Sqrt(direction.x*direction.x+direction.y*direction.y+direction.z*direction.z);
            if (!(n>0)) return (lx,y,lz);
            float dx=direction.x/n, dy=direction.y/n, dz=direction.z/n;
            // Shortest turn from +Y to d: axis (dz, 0, -dx), cos = dy.
            if (dy<-0.999999f) return (lx,-y,-lz);
            float k=1/(1+dy);
            float ax=dz, az=-dx;
            // Rodrigues with an unnormalised axis of length sin.
            float x=lx*(dy+k*ax*ax)+y*(-az)+lz*(k*ax*az);
            float yy=lx*az+y*dy+lz*(-ax);
            float z=lx*(k*ax*az)+y*ax+lz*(dy+k*az*az);
            return (x,yy,z);
        }

        // Births of an emitter that leaves particles along its way: one for every full step travelled. The fractions
        // place them on this tick's segment, measured back from where the emitter is now (0) to where it was a tick
        // ago (1), oldest first. The way left after the last birth is carried into the next tick.
        internal static (List<float> fractions,float carry) DistanceBirths(float moved,float carry,
            (float step,float min,float max,float threshold) spacing)
        {
            var fractions=new List<float>();
            // The lower limit also holds for an emitter at rest. The upper one only limits a real movement.
            bool still=moved<spacing.threshold || moved==0;
            float way=still ? spacing.min : Math.Min(Math.Max(moved,spacing.min),spacing.max);

            // In double, so that many small steps do not add up a rounding error.
            double pending=(double)carry+way;
            if (spacing.step>0)
            {
                while (pending>=spacing.step)
                {
                    pending-=spacing.step;
                    // What is left after a birth is how far the emitter has gone since. A way carried over from
                    // earlier ticks can put a birth before this tick's segment (above 1).
                    fractions.Add(way==0 ? 0 : (float)(pending/way));
                }
            }
            return (fractions,(float)pending);
        }

        // The fall after `tick` updates when update j adds gravity g(j). Each
        // update's impulse travels as in the constant case, so its share is
        // Travel(tick-j).gravity - Travel(tick-j-1).gravity; a constant g
        // sums to g * Travel(tick).gravity. Violet skips an update whose
        // magnitude is at or below 0.
        // Child birth ticks are monotone. Integrate each gravity sample once, retaining the
        // previous displacement for inherited velocity even when a tick emits several children.
        internal struct FallCursor
        {
            double velocity, displacement;
            internal int Tick { get; private set; }
            internal float Current => (float)displacement;
            internal float Previous { get; private set; }

            internal void Step(float drag,float magnitude,bool positionFirst=false)
            {
                Previous=Current;
                double g=magnitude>0 ? magnitude : 0;
                // Match both branches of Travel for keyed child births.
                displacement+=velocity+(!positionFirst && drag==1 ? .5*g : 0);
                velocity=drag*velocity+g;
                Tick++;
            }
        }

        // Host safety limits, independent of the authored particle counts.
        // Budget the complete history before allocating, even when individual
        // lifetimes and the number of particles each fit in an int.
        internal static int FieldCapacity(int slots,int life)
        {
            long count=(life+1L)*slots;
            if (slots<0 || life<0 || life>65536 || count>1048576)
                throw new InvalidDataException("Excess particle field history");
            return (int)count;
        }

        // A finite queue advances each generation incrementally. Budget
        // total updates separately from resident history. An expired slot's
        // path is cleared on rebirth, so only live slots need storage.
        internal static void QueueFieldCapacity(int births,int slots,int longest)
        {
            FieldCapacity(slots,longest);
            if (births<slots || births>ChildSchedule || slots>ChildSlots || (long)births*(longest+1)>4L*1048576)
                throw new InvalidDataException("Excess queued particle updates");
        }

        // Violet adds velocity to position before applying drag
        // and this tick's gravity. A rotating emitter changes the next impulse,
        // not any previously integrated velocity. Detached particles keep the
        // normalized basis of their birth instead (follow type 1).
        internal struct GravityPath
        {
            internal Float3 Displacement,Step;
            Float3 velocity,birth;
            internal Float3 Force(bool detached,Float3 current)=>detached ? birth : current;
            int through;

            internal void Born(Float3 force)
            {
                this=default;
                birth=force;
            }

            internal void Advance(int tick,float drag,bool detached,Float3 current,Emitter keyed=null,int birthFrame=0)
            {
                if (tick>65536) throw new InvalidDataException("Excess gravity history");
                var force=detached ? birth : current;
                while (through<tick)
                {
                    Step=velocity;
                    Displacement+=Step;
                    // EAGV is sampled on the emitter clock, including skipped
                    // ticks. A nonpositive key leaves the existing velocity alone.
                    float gain=keyed==null ? 1 : Math.Max(0,keyed.GravityAt(birthFrame+through));
                    velocity=velocity*drag+force*gain;
                    through++;
                }
            }
        }

        internal static float KeyedFall(int tick,float drag,Func<int,float> magnitude,bool positionFirst=false)
        {
            double sum=0;
            for (int j=0;j<tick;j++)
            {
                float g=magnitude(j);
                if (g>0) sum+=g*((double)Travel(tick-j,drag,positionFirst).gravity-Travel(tick-j-1,drag,positionFirst).gravity);
            }
            return (float)sum;
        }

        internal static (float velocity,float gravity,float deltaVelocity,float deltaGravity) Travel(int age,float drag,bool positionFirst=false)
        {
            if (age<=0) return (0,0,1,0);
            // Violet moves by the old velocity, then adds the
            // acceleration. At unit drag this gives 0, 1, 3, 6 ... .
            // The analytic vertex program uses the half-step convention.
            if (drag==1) return positionFirst
                ? (age,.5f*age*(age-1),1,age-1)
                : (age,.5f*age*age,1,age-.5f);
            double delta=Math.Pow(drag,age-1);
            double velocity=(1-drag*delta)/(1.0-drag);
            return ((float)velocity,(float)((age-velocity)/(1.0-drag)),(float)delta,(float)((1-delta)/(1.0-drag)));
        }

        // Both stripe plugins use paired vertices. EP03 moves the
        // distance into a fourth attribute and adds a width envelope.
        // EP04 wraps particles inside a camera-relative oriented box. The
        // original shader divides by each half extent before wrapping.
        internal sealed class CameraVolume
        {
            internal readonly (float x,float y,float z) Extent,Offset;
            internal readonly (float x,float y,float z,float w) Rotation;
            internal CameraVolume(byte[] source,int start)
            {
                float Read(int i)
                {
                    float v=BitConverter.ToSingle(source,start+i);
                    if (!float.IsFinite(v)) throw new InvalidDataException("Invalid camera volume");
                    return v;
                }
                Extent=(Read(16),Read(20),Read(24));
                Offset=(Read(32),Read(36),Read(40));
                Rotation=(Read(48),Read(52),Read(56),Read(60));
                var (x,y,z,w)=Rotation;
                if (Extent.x<1e-6f || Extent.y<1e-6f || Extent.z<1e-6f ||
                    Math.Abs(x*x+y*y+z*z+w*w-1)>.001f)
                    throw new InvalidDataException("Invalid particle box dimensions or rotation");
            }
        }

        // The plugin's words as Shield uses them (EP02 and EP03); Violet's
        // set-ups read the same ones.
        internal sealed class StripeProfile
        {
            public readonly bool Extended,Cross,WorldAxis;
            public readonly int Mode,History,Divisions;
            // Along the strip, from its newest point: the alpha, and an EP03 strip's width.
            public readonly float AlphaStart,AlphaEnd,WidthStart=1,WidthEnd=1;
            // How much of each new direction the strip's heading takes over; 0: all of it, unsmoothed.
            public readonly float Follow;
            readonly int fixedTexture;
            // The texture runs over the whole history, not over the points the strip has now.
            internal bool FixedTexture(int texture)=>(fixedTexture>>texture&1)!=0;

            internal StripeProfile(byte[] bytes,int start,long available,bool extended)
            {
                int required=(extended ? 25 : 11)*4;
                if (start<0 || available<required || start>bytes.Length-required)
                    throw new InvalidDataException("Truncated stripe parameters");
                float Read(int word)
                {
                    float v=BitConverter.ToSingle(bytes,start+4*word);
                    if (!float.IsFinite(v)) throw new InvalidDataException("Invalid stripe parameter");
                    return v;
                }
                int Word(int word)=>BitConverter.ToInt32(bytes,start+4*word);
                Extended=extended;
                Mode=Word(0);
                WorldAxis=Word(1)!=0;
                Cross=Word(2)==1;
                for (int i=0;i<3;i++) if (Word(extended ? 3+i : 3)==1) fixedTexture|=1<<i;
                History=(int)Read(extended ? 6 : 5);
                Divisions=extended ? Word(10) : (int)Read(4);
                if (History<2 || History>1024 || (uint)Divisions>32)
                    throw new InvalidDataException("Invalid stripe history");
                AlphaStart=Read(extended ? 8 : 7);
                AlphaEnd=Read(extended ? 9 : 8);
                if (extended)
                {
                    WidthStart=Read(23);
                    WidthEnd=Read(24);
                }
                else Follow=Read(10);
            }
        }

        internal sealed class Emitter
        {
            internal StripeProfile Stripe;
            internal CameraVolume CameraBox;
            readonly byte[] bytes;
            readonly int block;
            public readonly string Name;
            public readonly List<Emitter> Children = new();
            public bool HasRandomField;
            internal int FieldBits;
            internal NoiseField Noise;
            internal SpinField Spin;
            internal CurlField Curl;
            internal (int at,int length) MagnetBlock,ConvergeBlock,CollisionBlock,PositionBlock,ImpulseBlock;
            internal ParticleImpulse Impulse;
            internal ushort[] ImpulseRows;
            internal CollisionField Collision;
            internal ParticlePositionField Addition;
            internal TargetField Magnet,Converge;
            internal bool PositionFirst { get; private set; }
            // VFXB host update in Violet and Shield,
            // Arceus 00273408 and Z-A 02777c28. Compute mode falls back
            // to host simulation. Mode 1 uses the draw shader directly.
            internal Emitter MoveHost(bool galar=false)
            {
                if (bytes[block+0x752] is not (0 or 2)) return this;
                var host=(Emitter)MemberwiseClone();
                host.PositionFirst=true;
                host.Magnet=TargetField.Read(bytes,MagnetBlock.at,MagnetBlock.length,true);
                host.Converge=TargetField.Read(bytes,ConvergeBlock.at,ConvergeBlock.length,false);
                if (ImpulseBlock.at!=0) host.Impulse=ParticleImpulse.Read(bytes,ImpulseBlock.at,ImpulseBlock.length,block);
                host.Collision=CollisionField.Read(bytes,CollisionBlock.at,CollisionBlock.length,MoveUnit(galar));
                host.Addition=ParticlePositionField.Read(bytes,PositionBlock.at,PositionBlock.length);
                return host;
            }

            // Violet moves particles with these fields on the CPU.
            internal bool HostField => Noise!=null || Spin!=null || Curl!=null || Magnet!=null || Converge!=null || Collision!=null || Addition!=null || Impulse!=null;
            // Emission ends after the duration. At 0 it lasts until stopped.
            public bool FiniteEmission => bytes[block+0x7f0]!=0;
            // Violet forces the same-divide sequence to -1 for volume
            // types other than 2, 5, 6, 13 and 15.
            public int DivideSequence => Volume<16 && (0xa064>>Volume&1)!=0 ? Int(0x874) : -1;
            // A line (13) and a circle (2) have divisions of their own.
            public int SameDivisions => Volume==13 ? Int(0x888) : Int(0x880);
            // Shield uses the same draw for the number
            // of births and the angle between them. Only the divided circles
            // use this percentage in the imported Shield banks.
            internal int CircleRandom => Volume==2 && DivideSequence==0 ? Int(0x884) : 0;
            internal int CircleDivisions(float unit)
            {
                int n=SameDivisions, percent=CircleRandom;
                if (percent==0) return n;
                if ((uint)percent>100 || n<=0) throw new InvalidDataException("Invalid circle divisions");
                return n-(int)(unit*percent*.01f*n);
            }
            // Violet zeroes a disabled axis's initial rotation, random,
            // speed and speed random before the upload.
            public bool AxisOn(int axis) => (uint)axis<3 ? bytes[block+0x8b0+axis]!=0 : throw new ArgumentOutOfRangeException(nameof(axis));
            // Violet draws an emitter only when it is visible and the bit
            // of its draw path is in the view's mask. A view
            // takes the path whose name in the path table matches its own
            // name, so path 9 is drawn only by a view
            // named Vfx2DBeforeUI. The only code that makes one is the UI
            // renderer: its views UI, Vfx2DBeforeUI, Vfx2D and
            // BeforeUI share the UI's own target (attached to
            // RT_MainColorLDR, after tone mapping) at the UI's viewport, and
            // the vfx module reports exactly those two names as its 2D views
            // only. No other code names a view so, and the battle draws
            // its effects through its world views, so we draw no path 9. The
            // only path-9 emitters in Violet's moves are the 1400x800 'screen'
            // sheets of 802, 804 and 879 (white, alpha keys 0/.6/.6/0, a 4x4
            // white mask); the 879 Violet reference shows no sheet. (802 and
            // 804's references are Sword/Shield footage and cannot show it.)
            public bool DrawParticles => bytes[block+0x750]!=0 && DrawPath!=BeforeUiPath;
            internal const int BeforeUiPath=9;
            // The authored path is kept with the emitter.
            // The runtime can swap in far paths for a distant effect (a
            // distance LOD, in Violet and Z-A). That switch is
            // left out on purpose: battle arenas are small, so every effect
            // keeps its authored (near) path.
            public int DrawPath => (uint)Int(0x764)<DrawPathNames.Length ? Int(0x764) : throw new InvalidDataException("Invalid particle draw path");
            // Draw path names, index = path bit: Violet has 0-11,
            // Z-A adds 12 (its Presentation emitters use it).
            internal static readonly string[] DrawPathNames = {
                "Main:Opaque", "VfxFast", "VfxFastRefraction", "kVfxTransparent", "Vfx2D", "VfxFastTransparent",
                "VfxBetweenSkyAndCloud", "VfxAfterCloud", "VfxDepthCopyPath", "Vfx2DBeforeUI",
                "VfxFastAdditionalTransparent", "VfxFastSubtractionTransparent", "VfxAfterDlss" };
            // Violet's render state callback replaces the bank's
            // blend on some paths: One, OneMinusSrcAlpha into
            // the effect layer, whatever the bank asks
            // for. Their programs export premultiplied light, and the other
            // paths keep the bank's blend.
            internal static bool PremultipliedPath(int path) => path is 1 or 2 or 5 or 10 or 11;
            public bool InheritSpeed => bytes[block + 0x7d8] != 0;
            public bool InheritScale => bytes[block + 0x7d9] != 0;
            public bool InheritRotation => bytes[block + 0x7da] != 0;
            public float ParentScale => Float(0x7ec);
            // A disabled channel can still hold a nonzero multiplier. In
            // Matcha Gotcha the drops are left along the projectile's path.
            public float ParentSpeed => InheritSpeed ? Float(0x7e8) : 0f;
            public bool StartsOverParentLife => bytes[block+0x7e4]!=0;
            // Such a child has an emitter on each parent particle: its birth
            // leaves the parent's position out (as in Legends Arceus), and
            // every update adds the current one to the child emitter's matrix
            // (as in Legends Arceus, Violet, Shield and Z-A).
            // Particles that follow their emitter move with the parent, as
            // Power Shift's rings do with their orb.
            internal bool RidesParentParticle => StartsOverParentLife && ChildUsesParentBasis;
            public int ChildStart(int life) => bytes[block + 0x7e4] != 0
                ? checked(Int(0x7f8) * life) / 100 : Start;

            // Both Violet child clocks start at a percentage of the individual
            // parent's life. Violet advances the shared timer before
            // testing it, while a dedicated emitter tests its own
            // age first. The end test is effective only after the first burst.
            internal (int begin,int end) ChildWindow(int life,bool violetParent)
            {
                if (!violetParent)
                {
                    int start=ChildStart(life);
                    return (start,StartsOverParentLife ? ChildEmissionEnd(start,Duration,life,FiniteEmission)
                        : Math.Min(life,checked(start+Duration)));
                }
                float threshold=life*(Int(0x7f8)/100f);
                if (threshold<0 || life<0) throw new InvalidDataException("Invalid child timing");
                if (threshold>life) return (life,life);
                int advance=StartsOverParentLife ? 0 : 1;
                int begin=Math.Max(0,checked((int)Math.Ceiling(threshold))-advance);
                if (begin>=life) return (life,life);
                float limit=FiniteEmission ? threshold+Duration : life;
                int end=checked((int)Math.Ceiling(limit))-advance;
                return (begin,Math.Min(life,Math.Max(begin+1,end)));
            }
            public readonly int Start, Duration, Life;
            public ulong Mesh => BitConverter.ToUInt64(bytes, block + 0x8c8);
            public ulong Primitive => BitConverter.ToUInt64(bytes, block + 0x8d0);
            public ulong VolumeMesh => BitConverter.ToUInt64(bytes, block + 0x878);
            // Loading a bank replaces the rate for the shapes with a
            // fixed set of points, unless a sequence picks single
            // ones: a divided circle or line is 1 (times its divisions, in
            // BurstSize), a divided sphere its table size or its count
            // and a mesh every one of its points. A mesh shape
            // without its mesh emits 1. Shield and Violet
            // both do this, with the same tables.
            internal int VolumePoints=-1;
            static readonly float[] SphereDivisions={2,3,4,6,8,12,20,32};
            public float Rate => Volume switch
            {
                15 when VolumePoints==0 => 1,
                15 when DivideSequence==0 && VolumePoints>0 => VolumePoints,
                2 or 13 when DivideSequence==0 => 1,
                5 when DivideSequence==0 && bytes[block+0x83c]<8 => SphereDivisions[bytes[block+0x83c]],
                6 when DivideSequence==0 => bytes[block+0x83d],
                _ => Float(0x800)
            };
            public int RateRandom => Int(0x804);
            // A distance emitter leaves the rate carry for another
            // emission path that is not ported; it keeps whole rates.
            public bool RateCarry => bytes[block+0x7f2]==0 && (Rate>0 || curves[8].count>0);
            // The same whole number of births on every due tick.
            internal bool SteadyRate => RateCarry && Rate>=1 && Rate==MathF.Floor(Rate) && RateRandom==0 && IntervalRandom==0 && curves[8].count==0;
            // How the emitter seeds its random numbers (ParticleSeed).
            internal int SeedMode => bytes[block+0x757];
            internal uint AuthoredSeed => BitConverter.ToUInt32(bytes,block+0x760);
            internal bool RedrawsPose => bytes[block+0x758]!=0;
            // EATR keys the rate over the emitter's time. Violet adds
            // the keyed rate except for volumes 5 and 6, which keep
            // the static rate; the random part always scales the static rate.
            internal float RateAt(int frame)=>Volume is 5 or 6 ? Rate : Channel(8,0,frame,Rate);
            // Static row 11 is a signed direction and a magnitude. Steam
            // accelerates upward, unlike fragments thrown by an impact.
            // Violet initializes CPU gravity from the dynamics
            // block. The draw constants can differ, even for local gravity.
            public (float x,float y,float z) Acceleration => Vector(PositionFirst ? 0x818 : 0xb0);
            public float AccelerationScale => PositionFirst ? Math.Max(0,Float(0x814)) : Float(0xbc);
            // Violet emits and integrates before uploading the unadvanced
            // draw clock. A particle of age zero has travelled one step.
            internal int Updates(int age,int life)=>PositionFirst ? Math.Min(age+1,life) : age;
            internal int SampleAge(int update)=>PositionFirst ? update-1 : update;
            // The CPU field is separate from the vertex constant.
            // A flag selects a world direction. Violet projects it onto
            // the emitter's unscaled axes or the normalized particle
            // birth axes. The bank's X is mirrored in Unity.
            internal bool WorldGravity => CpuMotion && bytes[block+0x7f1]!=0 && (Float(0x814)>0 || KeyedGravity);
            internal Float3 AccelerationInFrame(Float3 x,Float3 y,Float3 z)
            {
                if (!WorldGravity)
                {
                    var a=Acceleration;
                    return new Float3(-a.x,a.y,a.z)*AccelerationScale;
                }
                var v=Vector(0x818);
                // A keyed emitter supplies just its direction here. GravityPath
                // applies the gain independently at each update.
                var force=new Float3(-v.Item1,v.Item2,v.Item3)*(KeyedGravity ? 1 : Float(0x814));
                float Axis(Float3 axis)
                {
                    if (ChildUsesParentBasis) return Float3.Dot(axis,force);
                    float length=axis.Length();
                    return length>0 ? Float3.Dot(axis,force)/length : 0;
                }
                return new Float3(Axis(x),Axis(y),Axis(z));
            }
            public float Drag => Float(0xc0);
            public float PositionRandom => Float(0x810);
            public float LifeRandom => Int(0x8bc) / 100f;
            internal int LifeRandomPercent => Int(0x8bc);
            public float SpeedRandom => Float(0x98c) / 100f;
            // The cone (degrees) the directional velocity spreads in.
            public float SpreadCone => Float(0x978);
            // A per-axis random velocity, added after the
            // speed random from a table of [-1,1] cube samples.
            public (float x,float y,float z) RandomVelocity => Vector(0x980);
            // Violet adds the emitter's own motion this frame
            // (in emitter axes) times this factor.
            public float InheritVelocity => Float(0x990);
            // Emission by distance travelled instead of by
            // rate: the spacing, the limits of one frame's
            // distance, and the move below which the lower limit counts.
            public bool DistanceEmission => bytes[block+0x7f2]!=0;
            public (float step,float min,float max,float threshold) DistanceSpacing =>
                (Float(0x824),Float(0x828),Float(0x82c),Float(0x830));
            // A distance emitter's particle pool, used as the pool size (times the parent
            // pool for a child not started over its parent's life) instead of rate x lifetime; nothing is born while it is full.
            public int DistancePool => Int(0x834);
            public float ScaleRandom => Float(0x9cc) / 100f;
            // One scale random for all axes when the X and
            // Y ranges are equal, and one per axis otherwise.
            public bool ScaleRandomPerAxis => Float(0x9cc)!=Float(0x9d0);
            public (float x,float y,float z) ScaleRandomAxes => (Float(0x9cc)/100f,Float(0x9d0)/100f,Float(0x9d4)/100f);
            // The step random: 1+r(1-2u), kept in the scale attribute's
            // w. Violet scales each position step (and FSPN's turn) by it.
            public float DynamicsRandom => Float(0x8c0);
            public bool RandomArc => bytes[block+0x839]!=0;
            public float ArcWidth => Float(0x840);
            public float PolarWidth => Float(0x844);
            public float ArcStart => Float(0x848);
            public int Divisions => Int(0x880);
            public float HorizontalSpeed => Float(0x97c);
            public float RadialSpeed => Float(0x964);
            public float DirectionalSpeed => Float(0x968);
            // Violet evaluates the resource entry's fourteen emitter
            // curves at the emitter frame every tick and
            // reads them at emission:
            // EAPL the life,
            // EAOV the radial speed and EADV
            // the directional speed.
            internal int LifeAt(int frame)=>curves[9].count==0 ? Life : Math.Min(Life,(int)Channel(9,0,frame,Life));
            internal float RadialSpeedAt(int frame)=>Channel(10,0,frame,RadialSpeed);
            internal float DirectionalSpeedAt(int frame)=>Channel(11,0,frame,DirectionalSpeed);
            // EASS keys the shape scale.
            // Every birth shape multiplies its extents by it, and the
            // primitive (15) its mesh points instead of the extents.
            public (float x,float y,float z) ShapeScale => Vector(0x868);
            internal (float x,float y,float z) ShapeScaleAt(int frame)=>TransformCurve(12,frame,ShapeScale);
            // The gravity magnitude comes from the EAGV
            // curve at the emitter's frame (a constant without one), and only
            // CPU emitters are updated with it.
            internal bool KeyedGravity => CpuMotion && curves[13].count>0;
            // A CPU emitter: Violet moves the particles itself and the
            // vertex program takes sysLocalPosAttr as the current position.
            // Otherwise the program integrates from the birth values itself.
            internal bool CpuMotion => bytes[block+0x752]==0 || PositionFirst;
            internal (float velocity,float gravity,float deltaVelocity,float deltaGravity) TravelAt(int tick)
                => Travel(tick,Drag,PositionFirst);
            internal float GravityAt(int frame)=>Channel(13,0,frame,AccelerationScale);
            internal float FallAt(int birthFrame,int tick)=>KeyedFall(tick,Drag,j=>GravityAt(birthFrame+j),PositionFirst);
            public float InnerRadius => Float(0x850);
            public (float x, float y, float z) Direction => Vector(0x96c);
            public (float x, float y, float z) Translation => Vector(0x770);
            public (float x,float y,float z) EmitterRotation => Vector(0x788);
            public (float x,float y,float z) EmitterScale => Vector(0x7a0);
            public bool InfiniteLife => bytes[block+0x8a8]!=0;
            // Violet reads the set's fade request on every
            // update. One flag then ends emission (without it the emitter keeps
            // emitting). With two others the emitter's alpha and its
            // scale take a level that starts at 1 and that each
            // update lowers by 1 / fade-out length. Below 0, or at the first update when
            // that length is under 1, the emitter is removed with all its particles.
            // Violet writes the alpha level to dynamic row 3 x, the
            // scale level to row 3 yzw.
            public bool StopsOnFade => bytes[block+0x754]!=0;
            public bool FadesAlpha => bytes[block+0x755]!=0;
            public bool FadesScale => bytes[block+0x756]!=0;
            public bool FadesOut => FadesAlpha || FadesScale;
            // The level after `updates` updates under the request, -1 once
            // removed. The runtime subtracts in single precision.
            public float FadeLevel(int updates) => FadesOut ? FadeLevel(updates,Int(0x768)) : 1;
            internal static float FadeLevel(int updates,int ticks)
            {
                if (updates<=0) return 1;
                if (ticks<1) return -1;
                float level=1, step=1f/ticks;
                for (int i=0;i<updates;i++)
                {
                    level-=step;
                    if (level<0) return -1;
                }
                return level;
            }
            // Fade-in (alpha or scale): the level
            // starts at 0 and rises by 1 / fade-in length per
            // update until it passes 1 (at once when the length is under 1); Violet
            // multiplies it into row 3 like the fade-out level.
            public bool FadesInAlpha => bytes[block+0x75B]!=0;
            public bool FadesInScale => bytes[block+0x75C]!=0;
            // A child that inherits the parent's fade-in or
            // fade-out multiplies its alpha level by the parent's
            // level of that fade.
            public bool FollowsParentFade => bytes[block+0x7DE]!=0 && bytes[block+0x7E2]!=0 || bytes[block+0x7DF]!=0 && bytes[block+0x7E3]!=0;
            internal bool ChildUsesParentBasis => bytes[block+0x753]!=1;
            // 0: particles follow the emitter; 1: they keep the pose of their birth; 2: they follow its place alone.
            internal int FollowKind => bytes[block+0x753];

            // Shield tests the parent's follow mode,
            // including when the child records a fixed matrix at birth. Both
            // the attached and detached child receive the scaled parent frame.
            // Translation stays in bank units until the mount converts cm.
            internal (Float3 position,System.Numerics.Quaternion rotation,Float3 scale) ParentPose(int age,float size)
            {
                if (!ChildUsesParentBasis) return (Float3.Zero,System.Numerics.Quaternion.Identity,Float3.One);
                int frame=age+Start;
                var p=TranslationAt(frame);
                var r=RotationDegreesAt(frame);
                var q=EulerXyz(r.x,r.y,r.z,true);
                var a=ScaleAt(frame);
                return (new Float3(-p.x,p.y,p.z)*size,new(q.x,q.y,q.z,q.w),new(a.x,a.y,a.z));
            }
            public float FadeInLevel(int updates) => FadesInAlpha || FadesInScale ? FadeInLevel(updates,Int(0x76C)) : 1;
            internal static float FadeInLevel(int updates,int ticks)
            {
                if (updates<=0) return 0;
                if (ticks<1) return 1;
                float level=0, step=1f/ticks;
                for (int i=0;i<updates;i++)
                {
                    level+=step;
                    if (level>1) return 1;
                }
                return level;
            }
            readonly (int offset,int count,bool loop)[] curves=new (int,int,bool)[14];
            internal bool AnimatedTransform=>curves[4].count>0 || curves[5].count>0 || curves[6].count>0;
            internal (float x,float y,float z) TranslationAt(int frame)=>TransformCurve(4,frame,Translation);
            internal (float x,float y,float z) ScaleAt(int frame)=>TransformCurve(6,frame,EmitterScale);
            // EASL replaces the initial scale of each particle at its birth.
            // EAES instead moves the entire emitter, including its volume.
            internal (float x,float y,float z) InitialScaleAt(int birth)=>
                TransformCurve(7,checked(Start+birth),InitialScale);
            internal (float x,float y,float z) RotationDegreesAt(int frame)
            {
                // Static orientation is stored in radians. Emitter keys
                // such as Tidy Up's sweeping brush are authored in degrees.
                var r=EmitterRotation;
                const float degrees=180f/MathF.PI;
                return TransformCurve(5,frame,(r.x*degrees,r.y*degrees,r.z*degrees));
            }
            (float x,float y,float z) TransformCurve(int slot,int frame,(float x,float y,float z) fallback)=>
                (Channel(slot,0,frame,fallback.x),Channel(slot,4,frame,fallback.y),Channel(slot,8,frame,fallback.z));
            internal void ReadCurve(int slot,int data,long end)
            {
                end=Math.Min(end,bytes.Length);
                if (data+12L>end) throw new InvalidDataException("Truncated emitter curve");
                if (bytes[data]==0) return;
                int count=BitConverter.ToInt32(bytes,data+4);
                if (count<0 || slot==13 && count>256 || data+12L+16L*count>end) throw new InvalidDataException("Invalid emitter keys");
                curves[slot]=(data+12-block,count,bytes[data+1]!=0);
            }

            float Channel(int slot,int component,float time,float fallback)
            {
                var (offset,count,loop)=curves[slot];
                if (count==0) return fallback;
                float last=Float(offset+16*count-4);
                if (loop && last>0) time%=last;
                float value=Float(offset+component);
                for (int i=1;i<count;i++)
                {
                    float start=Float(offset+12);
                    offset+=16;
                    float end=Float(offset+12), next=Float(offset+component);
                    if (time<=start) break;
                    if (time<end) return value+(next-value)*((time-start)/(end-start));
                    value=next;
                }
                return value;
            }

            public (float r,float g,float b,float a) Multiplier(int index,int frame=0)
            {
                int start=0x7ac+16*index;
                return (Channel(index,0,frame,Float(start)),Channel(index,4,frame,Float(start+4)),
                    Channel(index,8,frame,Float(start+8)),Channel(index+2,0,frame,Float(start+12)));
            }
            public (float columns, float rows) Atlas => (Float(0x308), Float(0x30c));
            public int PaletteSize => bytes[block + 0x99c] == 3 ? Math.Clamp(Int(0x60), 0, 8) : 0;
            // A trail can have fewer palette entries than its parent. A
            // shader without a random palette expects a neutral multiplier.
            public (float r,float g,float b) TrailTint(int parentIndex,int channel=0)
            {
                if ((uint)channel>1) throw new ArgumentOutOfRangeException(nameof(channel));
                int count=bytes[block+0x99c+channel]==3 ? Math.Clamp(Int(0x60+channel*8),0,8) : 0;
                return count==0 ? (1f,1f,1f) : Vector(0x3c0+channel*256+16*(parentIndex%count));
            }

            // A strip's colour is worked out on the CPU, once per point (Shield has two ways, the second from the
            // block's second set): fixed, picked from the palette or keyed over the particle's life, times the colour
            // scale; the alpha is keyed apart and takes no scale.
            internal (float r,float g,float b,float a) StripeColor(int channel,double age,int life,float random)
            {
                if ((uint)channel>1) throw new ArgumentOutOfRangeException(nameof(channel));
                int constant=0x9a0+16*channel, track=2*channel, count=Math.Clamp(Int(0x60+4*track),0,8);
                (float x,float y,float z) rgb=Vector(constant);
                float alpha=Float(constant+12);
                int source=bytes[block+0x99c+channel];
                if (source==3 && count>0) rgb=Vector(Tables[track]+16*Math.Clamp((int)(random*count),0,count-1));
                else if (source==2 && count>0)
                    rgb=((float)Curve(track,0,age,life,random,rgb.x),(float)Curve(track,1,age,life,random,rgb.y),
                        (float)Curve(track,2,age,life,random,rgb.z));
                if (bytes[block+0x99e+channel]==2) alpha=(float)Curve(track+1,0,age,life,random,alpha);
                if (bytes[block+0x9e4]!=0) alpha=Math.Clamp(alpha*Flicker(age,random),0,1);
                float scale=Float(0x3b0);
                return (rgb.x*scale,rgb.y*scale,rgb.z*scale,alpha);
            }

            // The width a point keeps from the moment it is laid (the X axis), before the particle's own scale.
            internal float StripeWidth(double age,int life,float random)=>
                (float)Curve(4,0,age,life,random,1)*(bytes[block+0x9e5]!=0 ? Flicker(age,random) : 1);

            // The emitter's fluctuation of alpha and size: a sine, saw or square wave over the particle's age.
            float Flicker(double age,float random)
            {
                float depth=Float(0xe0);
                double phase=(Float(0xf8)+age)/Float(0xe8)+Float(0xf0)*random, part=phase-Math.Truncate(phase);
                return (bytes[block+0x9e7]>>4) switch {
                    0 => (float)(1-depth*(Math.Cos(2*Math.PI*phase)+1)*.5),
                    1 => (float)Math.Abs(1-depth*part),
                    2 => (float)Math.Abs(1-(part>=.5 ? 0 : depth)),
                    _ => 1
                };
            }

            public (float r, float g, float b) Palette(int index)
            {
                if ((uint)index >= PaletteSize) throw new ArgumentOutOfRangeException(nameof(index));
                return Vector(0x3c0 + 16 * index);
            }
            public int Interval => Int(0x808);
            public int IntervalRandom => Int(0x80c);
            public int Volume => bytes[block + 0x838];

            /// <summary>Where a new particle appears in the emitter's shape (bank axes), and the unit vector its radial
            /// speed pushes it along. birth counts within the burst, or over all bursts with divide sequence 2.
            /// startSample is the burst's one random start angle, unit the next random number in 0..1.</summary>
            // Each shape takes the same number of draws in every case, so one particle's choices never shift the
            // numbers of the next. Angles in the ground plane run from +Z towards +X.
            internal ((float x,float y,float z) position,(float x,float y,float z) direction) Birth(int birth,int burst,
                float startSample,Func<float> unit,(float x,float y,float z) scale,int? circleDivisions=null)
            {
                int shape=Volume;
                (float x,float y,float z) half=(Float(0x85c)*scale.x,Float(0x860)*scale.y,Float(0x864)*scale.z);
                switch (shape)
                {
                    case 0:
                    case 15:   // the bank has no mesh for it: all of them start in the centre
                    {
                        float angle=2*MathF.PI*unit();
                        return ((0,0,0),OnSphere(angle,Signed(unit())));
                    }
                    case 1:
                        return OnWall(ArcAngle(startSample,unit()),half,0);
                    case 2:
                    {
                        float pick=unit(), jitter=Signed(unit());
                        float angle=DividedAngle(birth,burst,startSample,circleDivisions ?? SameDivisions,pick);
                        return OnWall(angle+Float(0x84c)*jitter,half,0);
                    }
                    case 3:
                    {
                        float angle=ArcAngle(startSample,unit());
                        return InDisc(angle,unit(),half,0);
                    }
                    case 4:
                    case 5:
                    case 6:
                    case 7:
                    {
                        float around=unit(), along=unit();
                        var v=SphereDirection(shape is 5 or 6,startSample,around,along);
                        float filled=InnerRadius;
                        float radius=shape==7 ? 1-filled+filled*MathF.Sqrt(unit()) : 1;
                        return ((half.x*v.x*radius,half.y*v.y*radius,half.z*v.z*radius),v);
                    }
                    case 8:
                    {
                        float angle=ArcAngle(startSample,unit());
                        return OnWall(angle,half,Signed(unit()));
                    }
                    case 9:
                    {
                        float angle=ArcAngle(startSample,unit()), depth=unit();
                        return InDisc(angle,depth,half,Signed(unit()));
                    }
                    case 10:
                        return FromCentre(BoxSurface(unit,half));
                    case 11:
                        return FromCentre(BoxShell(unit,half));
                    case 12:
                        return OnLine(unit(),scale.z);
                    case 13:
                    {
                        int divisions=SameDivisions;
                        int index=DivisionIndex(DivideSequence,birth,burst,divisions,unit());
                        // Divisions sit on both ends of the line, and a single one in its middle.
                        return OnLine(divisions>1 ? index/(float)(divisions-1) : .5f,scale.z);
                    }
                    case 14:
                        return FromCentre(RectangleEdge(unit,half));
                    default:
                        throw new InvalidDataException("Unsupported particle volume "+shape);
                }
            }

            static float Signed(float u) => 2*u-1;

            static (float x,float y,float z) OnSphere(float angle,float height)
            {
                float ring=MathF.Sqrt(MathF.Max(0,1-height*height));
                return (ring*MathF.Sin(angle),height,ring*MathF.Cos(angle));
            }

            static ((float x,float y,float z) position,(float x,float y,float z) direction) FromCentre((float x,float y,float z) p) =>
                (p,Unit3(p.x,p.y,p.z));

            // The first angle of the arc: the arc lies around the start angle, half of it to each side.
            float ArcBegin(float startSample) => (RandomArc ? 2*MathF.PI*startSample : ArcStart)-.5f*ArcWidth;

            float ArcAngle(float startSample,float u) => ArcBegin(startSample)+ArcWidth*u;

            float DividedAngle(int birth,int burst,float startSample,int divisions,float pick)
            {
                // The ends of a closed circle are one point, so it has a gap for each division. An open arc has a
                // division on both ends and one gap less.
                bool closed=ArcWidth==2*MathF.PI || divisions==1;
                int gaps=closed ? divisions : divisions-1;
                float spacing=gaps==0 ? 0 : ArcWidth/gaps;
                return ArcBegin(startSample)+spacing*DivisionIndex(DivideSequence,birth,burst,gaps,pick);
            }

            // Radial speed on a circle ignores the ellipse: the direction is the angle's own.
            static ((float x,float y,float z) position,(float x,float y,float z) direction) OnWall(float angle,
                (float x,float y,float z) half,float height)
            {
                float s=MathF.Sin(angle), c=MathF.Cos(angle);
                return ((half.x*s,half.y*height,half.z*c),(s,0,c));
            }

            static float Fraction(float from,float to,float u) => from+(to-from)*u;

            // Discs and full cylinders push along the normal of their ellipse instead.
            ((float x,float y,float z) position,(float x,float y,float z) direction) InDisc(float angle,float depth,
                (float x,float y,float z) half,float height)
            {
                float s=MathF.Sin(angle), c=MathF.Cos(angle), hole=1-InnerRadius;
                // Even over the area: the square of the radius is what spreads evenly.
                float radius=MathF.Sqrt(Fraction(hole*hole,1,depth));
                // A round disc needs no normal, and one without any size still has a direction.
                var normal=half.x==half.z ? (s,0,c) : Unit3(half.z*s,0,half.x*c);
                return ((half.x*radius*s,half.y*height,half.z*radius*c),normal);
            }

            (float x,float y,float z) SphereDirection(bool divided,float startSample,float around,float along)
            {
                if (!divided && bytes[block+0x83a]!=1) return OnSphere(ArcAngle(startSample,around),Signed(along));
                // The divided spheres' point tables are not in the banks: they spread evenly over their cap, which past
                // half a turn is the whole sphere. Even over the area means even in the height.
                float opening=divided ? MathF.Min(PolarWidth,MathF.PI) : PolarWidth;
                float height=1-along*(1-MathF.Cos(opening));
                return AxisTurn(bytes[block+0x83e],OnSphere(2*MathF.PI*around,height));
            }

            static (float x,float y,float z) BoxSurface(Func<float> unit,(float x,float y,float z) half)
            {
                float pair=unit(), side=unit()<.5f ? 1 : -1;
                float x=Signed(unit()), y=Signed(unit()), z=Signed(unit());
                if (pair<1f/3) z=side;
                else if (pair>2f/3) x=side;
                else y=side;
                return (half.x*x,half.y*y,half.z*z);
            }

            (float x,float y,float z) BoxShell(Func<float> unit,(float x,float y,float z) half)
            {
                // An empty shell has no volume to pick from, so a surface keeps a thin one.
                float hollow=1-InnerRadius;
                if (hollow==1) hollow=.999f;
                float wall=1-hollow;
                float pick=unit()*(1-hollow*hollow*hollow);
                float x=unit(), y=unit(), z=unit();
                // One eighth of the shell as three slabs without overlap, picked by their volumes. The later slabs leave
                // out what the earlier ones cover.
                if (pick<wall)
                    y=Fraction(hollow,1,y);
                else if (pick<wall+hollow*wall)
                {
                    x=Fraction(hollow,1,x);
                    y*=hollow;
                }
                else
                {
                    x*=hollow;
                    y*=hollow;
                    z=Fraction(hollow,1,z);
                }
                // The signs then pick the eighth.
                if (unit()<.5f) x=-x;
                if (unit()<.5f) y=-y;
                if (unit()<.5f) z=-z;
                return (half.x*x,half.y*y,half.z*z);
            }

            static (float x,float y,float z) RectangleEdge(Func<float> unit,(float x,float y,float z) half)
            {
                bool acrossZ=unit()<.5f;
                float side=unit()<.5f ? 1 : -1;
                float x=Signed(unit()), z=Signed(unit());
                return acrossZ ? (half.x*x,0,half.z*side) : (half.x*side,0,half.z*z);
            }

            // t runs from 0 to 1 along the line. The shift moves its centre back by half its share of the length.
            ((float x,float y,float z) position,(float x,float y,float z) direction) OnLine(float t,float scale)
            {
                float length=Float(0x858)*scale;
                return ((0,0,length*(t-.5f*(1+Float(0x854)))),(0,0,1));
            }
            public byte[] Custom;
            public (float x,float y,float z) InitialScale => Vector(0x9c0);
            // The CPU supplies Travel's last one-tick displacement. A zero
            // interval instead asks the vertex program to estimate speed
            // from untransformed birth velocity, still in centimetres.
            internal static float StretchTicks(bool galar,bool hasDelta,float stretch) =>
                galar && hasDelta && stretch!=0 ? 1f : 0f;
            internal float Stretch => Float(95*16);
            internal static void ConvertDepthBias(Span<byte> uniforms)
            {
                // Both fragment tests compare reconstructed eye distances.
                // 94.x clips intersections and 95.y fades soft contacts.
                // Their neighbours carry an alpha test and velocity stretch.
                static void Metres(Span<byte> field) =>
                    BitConverter.TryWriteBytes(field,BitConverter.ToSingle(field)*.01f);
                Metres(uniforms.Slice(13*16+8,4));
                Metres(uniforms.Slice(94*16,4));
                Metres(uniforms.Slice(95*16+4,4));
                // 93.xy: camera-distance alpha fade (near start, end); 116.xy:
                // distance size compensation (reference distance, limit).
                Metres(uniforms.Slice(93*16,4));
                Metres(uniforms.Slice(93*16+4,4));
                Metres(uniforms.Slice(116*16,4));
                Metres(uniforms.Slice(116*16+4,4));
            }

            // The turn per tick (row 114). Rows 113 and 115, the random
            // ranges, are symmetric about zero.
            internal static void MirrorSpin(Span<byte> uniforms)
            {
                for (int at=114*16+4;at<=114*16+8;at+=4)
                    BitConverter.TryWriteBytes(uniforms.Slice(at,4),-BitConverter.ToSingle(uniforms.Slice(at,4)));
            }

            // The refraction pass adds its displacement in pixels to projected
            // UVs. The bank supplies unit scale, the host supplies texel size.
            internal static void SetRefractionExtent(Span<byte> uniforms,int width,int height)
            {
                if (width<=0 || height<=0) throw new InvalidDataException("Empty refraction target");
                var xy=uniforms.Slice(16*16,8);
                BitConverter.TryWriteBytes(xy,BitConverter.ToSingle(xy)/width);
                BitConverter.TryWriteBytes(xy.Slice(4),BitConverter.ToSingle(xy.Slice(4))/height);
            }

            // Violet builds both static
            // flag words. 0x50: 0x7F1 gravity space, the colour wave selected by
            // the high nibble of 0x9E7, each texture slot's pattern mode, random
            // spin direction (0x8AD..F), random U/V flips (0xA55/6 per slot),
            // 0xA57 per slot, 0x8B3 and 0x8AC. 0x54: 0x8B4, the field blocks
            // present and the follow type 0x753.
            internal static (int first,int second) RuntimeFlags(ReadOnlySpan<byte> block,int fields)
            {
                if (block.Length<0xa78) throw new InvalidDataException("Truncated particle block");
                int w=0, x=fields;
                if (block[0x7f1]!=0) w|=8;
                int wave=block[0x9e7]>>4;
                if (wave<3) w|=1<<wave;
                for (int slot=0;slot<3;slot++)
                {
                    int mode=block[0xa50+16*slot];
                    if (mode is >=1 and <=4) w|=1<<(mode-1)<<(4+4*slot);
                }
                for (int a=0;a<3;a++) if (block[0x8ad+a]!=0) w|=0x10000<<a;
                for (int slot=0;slot<3;slot++)
                {
                    if (block[0xa55+16*slot]!=0) w|=0x80000<<2*slot;
                    if (block[0xa56+16*slot]!=0) w|=0x100000<<2*slot;
                    if (block[0xa57+16*slot]!=0) w|=0x2000000<<slot;
                }
                if (block[0x8b3]!=0) w|=0x10000000;
                if (block[0x8ac]==1) w|=0x40000000;
                else if (block[0x8ac]==0) w|=0x20000000;
                if (block[0x8b4]!=0) x|=1;
                int follow=(sbyte)block[0x753];
                if ((uint)follow<3) x|=follow switch { 0=>0x200, 1=>0x800, _=>0x400 };
                return (w,x);
            }

            // The static block as Violet prepares it for upload
            // on every emitter. Galar banks also convert their eye distances.
            internal byte[] MoveUniforms(bool centimetres=false,bool hasDelta=false)
            {
                var data=StaticData;
                // The camera and depth buffer use metres, independently of
                // the emitter's transform. SV banks already use these units.
                if (centimetres) ConvertDepthBias(data);
                // A streak is drawn in metres, but the step it is made from is handed over in centimetres.
                if (centimetres && hasDelta)
                    BitConverter.TryWriteBytes(data.AsSpan(95*16,4),Stretch*MoveUnit(true));
                return data;
            }

            public byte[] StaticData
            {
                get
                {
                    var data=bytes.AsSpan(block,0x750).ToArray();
                    // Constant channels live outside the GPU block. The vertex
                    // shader reads key zero even when no curve is enabled.
                    for (int i=0;i<2;i++)
                    {
                        int source=block+0x9a0+16*i;
                        if (bytes[block+0x99c+i]==0)
                            Buffer.BlockCopy(bytes,source,data,0x3c0+256*i,12);
                        if (bytes[block+0x99e+i]==0)
                            Buffer.BlockCopy(bytes,source+12,data,0x440+256*i,4);
                    }
                    for (int slot=0;slot<3;slot++)
                    {
                        // The UV repeat count of each texture slot
                        // comes from an option, through the tables
                        // {1,2,1,2} and {1,1,2,2}.
                        var (u,v)=UvRepeat((sbyte)bytes[block+0xa54+16*slot]);
                        if (u>0)
                        {
                            BitConverter.TryWriteBytes(data.AsSpan(0x300+slot*0x50,4),u);
                            BitConverter.TryWriteBytes(data.AsSpan(0x304+slot*0x50,4),v);
                        }
                        int flags=block+0xa50+slot*16;
                        var uv=data.AsSpan(0x2c0+slot*0x50,0x50);
                        if (bytes[flags+1]==0) uv.Slice(0,24).Clear();
                        if (bytes[flags+2]==0) uv.Slice(48,12).Clear();
                        if (bytes[flags+3]==0)
                        {
                            uv.Slice(24,24).Clear();
                            BitConverter.TryWriteBytes(uv.Slice(32),1f);
                            BitConverter.TryWriteBytes(uv.Slice(36),1f);
                        }
                    }
                    for (int axis=0;axis<3;axis++)
                        if (!AxisOn(axis))
                            foreach (int row in new[]{0x700,0x710,0x720,0x730})
                                data.AsSpan(row+4*axis,4).Clear();
                    for (int i=0;i<6;i++)
                    {
                        int offset=i==5 ? 0x680 : Tables[i];
                        ExtendKeys(data.AsSpan(offset,128),Int(0x60+i*4));
                    }
                    for (int i=0;i<5;i++)
                    {
                        float period=bytes[block+0x8d8+i]!=0 ? Int(0x8e4+i*4) : 0;
                        BitConverter.TryWriteBytes(data.AsSpan(0x80+i*4,4),period);
                        BitConverter.TryWriteBytes(data.AsSpan(0x94+i*4,4),bytes[block+0x8dd+i]!=0 ? 1f : 0f);
                    }
                    // A random pattern (mode 4) numbers its table 0..n-1 and
                    // uses all n entries.
                    for (int slot=0;slot<3;slot++)
                    {
                        if (bytes[block+0xa50+16*slot]!=4) continue;
                        float n=BitConverter.ToSingle(data,0x118+0x90*slot);
                        for (int k=0;k<n;k++)
                        {
                            int at=0x120+0x90*slot+4*k;
                            if (at>data.Length-4) throw new InvalidDataException("Invalid particle pattern count");
                            BitConverter.TryWriteBytes(data.AsSpan(at,4),k);
                        }
                        BitConverter.TryWriteBytes(data.AsSpan(0x110+0x90*slot,4),n);
                    }
                    var (first,second)=RuntimeFlags(bytes.AsSpan(block,0xac0),FieldBits);
                    BitConverter.TryWriteBytes(data.AsSpan(0x50,4),first);
                    BitConverter.TryWriteBytes(data.AsSpan(0x54,4),second);
                    return data;
                }
            }

            internal static (float u,float v) UvRepeat(int option) =>
                (uint)option<4 ? (1+(option&1),1+(option>>1)) : (0,0);

            public (float x,float y,float z) InitialRotation =>
                (AxisOn(0) ? Float(0x700) : 0,AxisOn(1) ? Float(0x704) : 0,AxisOn(2) ? Float(0x708) : 0);
            internal int ShaderVariant;
            internal string ShaderName(string bank) => bank+"_"+ShaderIndex+(ShaderVariant==0 ? "" : "_v"+ShaderVariant);
            public int ShaderIndex => Int(0x914);
            public bool BlendEnabled => bytes[block+0x898]!=0;
            public bool DepthTest => bytes[block+0x899]!=0;
            public int DepthFunction => bytes[block+0x89a];
            public bool DepthWrite => bytes[block+0x89b]!=0;
            public int Blend => bytes[block + 0x89e];
            public int Orientation => bytes[block+0x8aa];
            public int Faces => bytes[block + 0x89f];
            // Violet chooses one of 32 samplers:
            // V + 4*U + 16*filter. The filter is linear (0x2a) or
            // nearest (0x15).
            public (int u,int v,bool point) Sampler(int slot)
            {
                if ((uint)slot>=3) throw new ArgumentOutOfRangeException(nameof(slot));
                int sampler=block+0x9f8+32*slot;
                int u=bytes[sampler],v=bytes[sampler+1],filter=bytes[sampler+2];
                if (u>3 || v>3 || filter>1) throw new InvalidDataException("Invalid particle sampler");
                return (u,v,filter==1);
            }
            public ulong Texture(int slot)
            {
                if ((uint)slot >= 3) throw new ArgumentOutOfRangeException(nameof(slot));
                return BitConverter.ToUInt64(bytes, block + 0x9f0 + 32 * slot);
            }

            internal Emitter(byte[] data, int offset)
            {
                bytes = data;
                block = offset;
                int end = Array.IndexOf(data, (byte)0, offset + 16, 64);
                Name = Encoding.UTF8.GetString(data, offset + 16, end < 0 ? 64 : end - offset - 16);
                Start = Int(0x7f4);
                Duration = Int(0x7fc);
                Life = Int(0x8b8);
                if (Life <= 0 || Duration < 0 || Start < 0)
                    throw new InvalidDataException("Invalid particle timing");
            }

            (float, float, float) Vector(int field) => (Float(field), Float(field + 4), Float(field + 8));
            int Int(int field) => BitConverter.ToInt32(bytes, block + field);
            float Float(int field) => BitConverter.ToSingle(bytes, block + field);
            static readonly int[] Tables = { 0x3c0, 0x440, 0x4c0, 0x540, 0x600 };

            double Curve(int track, int channel, int age, double fallback)=>Curve(track,channel,age,Life,0,fallback);

            // random: the particle's own number, which shifts a looped curve whose track asks for it.
            double Curve(int track, int channel, double age, int life, float random, double fallback)
            {
                int count = Int(0x60 + 4 * track);
                if (count == 0) return fallback;
                if ((uint)count > 8) throw new InvalidDataException("Invalid particle curve length");
                int loop = bytes[block + 0x8d8 + track] == 0 ? 0 : Int(0x8e4 + 4 * track);
                double time = loop > 0 ? ((age + random * bytes[block + 0x8dd + track] * loop) % loop) / loop : age / life;
                int key = Tables[track];
                double previous = Float(key + 12);
                double value = Float(key + 4 * channel);
                if (time < previous) return value;
                for (int j = 1; j < count; j++)
                {
                    key += 16;
                    double next = Float(key + 12);
                    double target = Float(key + 4 * channel);
                    if (time < next) return value + (target - value) * ((time - previous) / (next - previous));
                    previous = next;
                    value = target;
                }
                return value;
            }

            // Local particle ticks, independent of the battle's render frame rate.
            // The reference reader uses double precision until the final sample.
            public void Sample(int age, float size, Span<float> result)
            {
                if ((uint)age >= Life) throw new ArgumentOutOfRangeException(nameof(age));
                if (result.Length < 25) throw new ArgumentException("Expected 25 particle channels", nameof(result));
                result[3] = (float)Curve(1, 0, age, 1);
                for (int c = 0; c < 3; c++)
                {
                    int axis = 4 * c;
                    result[c] = (float)Curve(0, c, age, Float(0x9a0 + axis));
                    result[4 + c] = (float)(Curve(4, c, age, 1) * Float(0x9c0 + axis) * size);
                    result[7 + c] = AxisOn(c) ? (float)((Float(0x700 + axis) + (double)age * Float(0x720 + axis)) * (180 / Math.PI)) : 0;
                    result[10 + c] = (float)Curve(2, c, age, Float(0x9b0 + axis));
                    int uv = 0x2c0 + 0x50 * c;
                    result[13 + axis] = Float(uv + 32);
                    result[14 + axis] = Float(uv + 36);
                    result[15 + axis] = Float(uv) * age;
                    result[16 + axis] = Float(uv + 4) * age;
                }
            }
        }
    }
}
