// PC platform layer: batch the local particle emitters into camera-facing quads.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.Linq;
using PcConvert;
using UnityEngine;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        static Vector3 ParticleAcceleration(TrinityParticles.Emitter source)
        {
            var a=source.Acceleration;
            return new Vector3(-a.x,a.y,a.z)*source.AccelerationScale;
        }

        static System.Numerics.Vector3 ProjectGravity(TrinityParticles.Emitter source,Matrix4x4 basis)
        {
            System.Numerics.Vector3 Axis(int column)
            {
                var axis=basis.GetColumn(column);
                return new System.Numerics.Vector3(axis.x,axis.y,axis.z);
            }
            return source.AccelerationInFrame(Axis(0),Axis(1),Axis(2));
        }

        // A private seed keeps presentation independent of battle RNG and makes
        // each tick reproducible when fast-forward skips over several emissions.
        sealed class ParticleBatch
        {
            public struct Mote
            {
                public int Start, Life, Tile, Palette, ImpulseOffset;
                public float Angle, Dynamics;
                public Vector3 Scale;
                // Scale is the whole starting size, taken from the parent; the emitter's own does not count.
                public bool Sized;
                public Vector4 Random;
                public Vector3 Position, Velocity;
                // The parent particle's path and the tick on it at birth (RidesParentParticle).
                public Vector3[] Host;
                public int HostBirth;
                public Vector3 Ride(int age)=>Host==null ? default : Host[Math.Min(HostBirth+age,Host.Length-1)]-Host[HostBirth];
            }

            readonly Mote[] motes;
            public Mote[] Seeds => motes;

            public void ScheduleImpulses(TrinityParticles.Emitter source,uint emitterSeed,uint setSeed)
            {
                if (source.Impulse==null || motes.Length==0) return;
                var cursor=source.Impulse.InitialCursor(emitterSeed,setSeed);
                var schedule=source.Impulse.Schedule(motes.Select(m=>(m.Start,m.Life)).ToArray(),cursor);
                source.ImpulseRows=schedule.rows;
                for (int i=0;i<motes.Length;i++) motes[i].ImpulseOffset=schedule.offsets[i];
            }
            // Distance emission births at run time from the emitter's motion.
            // The pool's motes wait unborn until the emitter has moved.
            public const int Unborn=1<<28;
            public int DistanceTicks=-1;
            // Lustre limit, not source data: a host that never stops an
            // endless emitter (the Tera crown passes an unbounded window)
            // gets one emission period of births, repeated every Period
            // ticks once each particle has died. Violet draws new randoms
            // each time; the repeat keeps the pool finite.
            public const int PersistentWindow=1<<16;
            public int Period;
            // The emitter whose particles carry a child batch, or null.
            public TrinityParticles.Emitter Parent;
            // A primary stream follows its emitter. Secondary streams follow
            // their parent particles instead.
            public bool Root;

            static Vector3 Position((float x, float y, float z) point) => new Vector3(-point.x, point.y, point.z);

            public ParticleBatch(TrinityParticles bank, TrinityParticles.Emitter source, float size, int window,bool move=false,int instance=0,bool galar=false,bool violet=false)
            {
                int interval = Math.Max(1, source.Interval + 1);
                int duration=TrinityParticles.EmissionTicks(source.Duration,window,source.FiniteEmission);
                if (!source.FiniteEmission && window>=PersistentWindow && !(move && source.DistanceEmission))
                {
                    Period=TrinityParticles.EmissionPeriod(source.Life,source.LifeRandom,interval);
                    duration=window=Period;
                }
                Root = true;
                var sample = Sampler(bank, source, size, move, instance, violet ? ParticleSeed.For(source) : null);
                if (move && source.DistanceEmission && source.Stripe==null && !source.Children.Any())
                {
                    // The pool is the emitter's own pool size (a
                    // distance emitter's is not sized from rate and life);
                    // a birth that finds the pool full is dropped.
                    motes = new Mote[Math.Max(1, source.DistancePool)];
                    for (int j = 0; j < motes.Length; j++)
                    {
                        // Lustre limit: a pooled birth takes the curves at the emitter's first frame.
                        motes[j] = sample(j, 0, 1, source.Start, null);
                        motes[j].Start = Unborn;
                    }
                    DistanceTicks = Math.Min(duration, window);
                    return;
                }
                if (!source.RateCarry)
                {
                    int rate = TrinityParticles.BurstSize(source.Volume,(int)source.Rate,source.SameDivisions,source.DivideSequence);
                    motes = new Mote[TrinityParticles.ParticleCount(rate, duration, source.Interval, window)];
                    for (int j = 0; j < motes.Length; j++)
                    {
                        int start = (j / rate) * interval;
                        motes[j] = sample(j, j % rate, rate, start + source.Start, null);
                        motes[j].Start = start;
                    }
                    return;
                }
                // A separate stream keeps births where they were when the
                // rate has no random part.
                var rateRandom = new System.Random(TrinityParticles.InstanceSeed(unchecked((int)source.Texture(0)) ^ 0x804, instance));
                var intervalRandom = new System.Random(TrinityParticles.InstanceSeed(unchecked((int)source.Texture(0)) ^ 0x80c, instance));
                var bursts = TrinityParticles.RootBursts(source.Rate, t => source.RateAt(t + source.Start), source.RateRandom, interval,
                    Math.Min(duration, window), () => (float)rateRandom.NextDouble(), source.IntervalRandom, () => (float)intervalRandom.NextDouble());
                // One draw per burst, shared by every particle in the ring.
                var circle = galar && source.CircleRandom!=0
                    ? new System.Random(TrinityParticles.InstanceSeed(unchecked((int)source.Texture(0)) ^ 0x884,instance)) : null;
                var sizes = new int[bursts.Count];
                long total = 0;
                for (int k=0;k<bursts.Count;k++)
                {
                    int divisions=circle==null ? source.SameDivisions : source.CircleDivisions((float)circle.NextDouble());
                    sizes[k]=TrinityParticles.BurstSize(source.Volume,bursts[k].count,divisions,source.DivideSequence);
                    total+=sizes[k];
                }
                if (total > 16000) throw new System.IO.InvalidDataException("Excess particle count");
                motes = new Mote[total];
                for (int k = 0, j = 0; k < bursts.Count; k++)
                {
                    int? divisions=circle==null ? null : sizes[k]/bursts[k].count;
                    for (int i = 0; i < sizes[k]; i++, j++)
                    {
                        motes[j] = sample(j, i, sizes[k], bursts[k].start + source.Start, divisions);
                        motes[j].Start = bursts[k].start;
                    }
                }
            }

            // A hidden launcher can emit secondary volumes. Give those the
            // same direction, scatter and random streams as a primary birth.
            // A sample takes the birth's overall index, its index within its
            // burst, the burst's size and the emitter frame of the birth.
            // seed: Violet's own numbers for an emitter that authors them.
            static Func<int,int,int,int,int?,Mote> Sampler(TrinityParticles bank, TrinityParticles.Emitter source, float size, bool move, int instance,
                ParticleSeed seed=null)
            {
                var random = new System.Random(TrinityParticles.InstanceSeed(unchecked((int)source.Texture(0)),instance));
                float Unit() => (float)random.NextDouble();
                Vector3 Sphere()
                {
                    float h = 2*Unit()-1;
                    float theta = 2*Mathf.PI*Unit();
                    float r = Mathf.Sqrt(Mathf.Max(0,1-h*h));
                    return new Vector3(Mathf.Cos(theta) * r, h, Mathf.Sin(theta) * r);
                }
                // The vertex programs consume four independent random inputs.
                // Use a separate stream so adding axes does not move births.
                var attributes=new System.Random(TrinityParticles.InstanceSeed(unchecked((int)(source.Texture(0)>>32) ^ source.ShaderIndex),instance));
                float Axis() => (float)attributes.NextDouble();
                // Its own stream too, so the other draws stay where they were.
                var extra=new System.Random(TrinityParticles.InstanceSeed(unchecked((int)source.Texture(0)) ^ 0x8c0,instance));
                // Spread cone and random velocity draw from streams of their own.
                var cone=new System.Random(TrinityParticles.InstanceSeed(unchecked((int)source.Texture(0)) ^ 0x978,instance));
                var kick=new System.Random(TrinityParticles.InstanceSeed(unchecked((int)source.Texture(0)) ^ 0x980,instance));
                float spread=source.SpreadCone;
                var randomVelocity=source.RandomVelocity;
                bool kicked=randomVelocity.x!=0 || randomVelocity.y!=0 || randomVelocity.z!=0;
                // Mesh entries follow triangle order. Sequential reads cluster
                // small bursts on the first few faces of a random-point bank.
                var pointRandom=new System.Random(source.ShaderIndex ^ (int)source.VolumeMesh);
                var points = bank?.Points(source.VolumeMesh).ToArray() ?? Array.Empty<(float x,float y,float z)>();
                float startSample=0;
                Vector3 DrawScale()
                {
                    float x=1-source.ScaleRandom*Unit();
                    if (!source.ScaleRandomPerAxis) return Vector3.one*x;
                    var r=source.ScaleRandomAxes;
                    return new Vector3(x,1-r.y*(float)extra.NextDouble(),1-r.z*(float)extra.NextDouble());
                }
                Vector3 Outward(Vector3 point)
                {
                    if (source.HorizontalSpeed==0) return Vector3.zero;
                    var (x,z)=TrinityParticles.Outward(point.x,point.z,Unit);
                    return new Vector3(x,0,z)*source.HorizontalSpeed;
                }
                // The last argument is the emitter frame of the birth.
                return (j, index, burst, frame, circleDivisions) =>
                {
                    Vector3 pt, direction;
                    var scale=source.ShapeScaleAt(frame);
                    if (points.Length > 0)
                    {
                        // Violet scales the mesh point by the shape
                        // scale alone; the extents stay unused.
                        var radius=new Vector3(scale.x,scale.y,scale.z);
                        // Violet picks the point by the sequence: 1 at random, 2 by the
                        // emitter's birth counter (across bursts), anything else by the
                        // birth's index in its burst. Past the table the source
                        // keeps an uninitialised stack value; Lustre wraps to the table's start.
                        int at=source.DivideSequence switch { 1=>pointRandom.Next(points.Length), 2=>j, _=>index } % points.Length;
                        var point=points[at];
                        direction=new Vector3(point.x,point.y,point.z);
                        pt=Vector3.Scale(radius,direction);
                        direction=direction.normalized;
                    }
                    else
                    {
                        // A random start angle holds for the whole burst.
                        if (source.RandomArc && index==0) startSample=Unit();
                        // Sequence 2 counts births across bursts, sequence 0
                        // within one.
                        var (p,d)=source.Birth(source.DivideSequence==2 ? j : index,burst,startSample,Unit,scale,circleDivisions);
                        pt=new Vector3(p.x,p.y,p.z);
                        direction=new Vector3(d.x,d.y,d.z);
                    }
                    // Convert the sample exactly once, before deriving either
                    // velocity. Mirroring the extent reverses only the birth.
                    pt.x = -pt.x;
                    direction.x = -direction.x;
                    var heading = spread==0 ? source.Direction
                        : TrinityParticles.ConeDirection(source.Direction,spread,(float)cone.NextDouble(),(float)cone.NextDouble());
                    var velocity = Position(heading) * source.DirectionalSpeedAt(frame) + direction * source.RadialSpeedAt(frame)
                        + Outward(pt);
                    var added = kicked ? Position((randomVelocity.x*(2*(float)kick.NextDouble()-1),randomVelocity.y*(2*(float)kick.NextDouble()-1),
                        randomVelocity.z*(2*(float)kick.NextDouble()-1))) : Vector3.zero;
                    if (seed!=null)
                    {
                        var draw=seed.Draw(index==0,index==burst-1);
                        return new Mote
                        {
                            Life = Mathf.Max(1, (int)(source.LifeAt(frame) * (1 - draw.LifePercent * .01f))),
                            Position = (pt + Sphere() * source.PositionRandom) * size,
                            Velocity = (velocity * draw.Speed + added) * size,
                            Angle = draw.Random.w * 360,
                            Random = new Vector4(draw.Random.x,draw.Random.y,draw.Random.z,draw.Random.w),
                            Scale = new Vector3(draw.Scale.x,draw.Scale.y,draw.Scale.z),
                            Dynamics = draw.Dynamics,
                            Tile = random.Next(4),
                            Palette = random.Next(Math.Max(1, source.PaletteSize))
                        };
                    }
                    return new Mote
                    {
                        Life = Mathf.Max(1, (int)(source.LifeAt(frame) * (1 - source.LifeRandom * Unit()))),
                        Position = (pt + Sphere() * source.PositionRandom) * size,
                        Velocity = (velocity * TrinityParticles.SpeedFactor(source.SpeedRandom, Unit()) + added) * size,
                        Angle = Unit() * 360,
                        Random = new Vector4(Axis(),Axis(),Axis(),Axis()),
                        Scale = DrawScale(),
                        Dynamics = TrinityParticles.Dynamics(source.DynamicsRandom,(float)extra.NextDouble()),
                        Tile = random.Next(4),
                        Palette = random.Next(Math.Max(1, source.PaletteSize))
                    };
                };
            }

            // A child starts from its parent's position at birth, even
            // when fast-forward skipped the corresponding display frame.
            // Violet emits a child from its own volume, speeds and randoms,
            // then adds the parent's position, its velocity times
            // a factor, and takes its scale times another and
            // its rotation.
            const int ChildLimit = TrinityParticles.ChildSlots;
            public ParticleBatch(ParticleBatch parent, TrinityParticles.Emitter root,
                TrinityParticles.Emitter child, float size, TrinityParticles bank=null, int instance=0, float? fieldSize=null, Vector3? parentGravity=null, bool ride=false, bool posed=false)
            {
                var list = new List<Mote>();
                Parent=root;
                var sample = new float[25];
                var volume = Sampler(bank,child,size,true,instance);
                int interval = Mathf.Clamp(child.Interval, 0, 16000) + 1;
                // A parent moved by CPU fields (spin, noise, curl) carries its
                // children along that path, not its straight flight: the
                // helix of the Mega aura's dust trails. fieldSize: the size the
                // parent's draw applies its fields at (1 for move banks); without
                // it children keep the straight flight.
                bool onPath = root.HostField && fieldSize.HasValue;
                if (onPath && parent.motes.Length!=0)
                    TrinityParticles.FieldCapacity(parent.motes.Length,parent.motes.Max(m=>m.Life));
                var curl = onPath && root.Curl != null ? CurlNoise() : null;
                var fieldGravity = parentGravity ?? ParticleAcceleration(root);
                // Lustre limit, not source data: distance births are shared
                // out so every parent keeps its trail within the batch cap.
                int birthLimit=parent.Period==0 && child.Stripe==null && !child.InfiniteLife && !child.DistanceEmission
                    ? TrinityParticles.ChildSchedule : ChildLimit;
                int trailCap = Math.Max(1, ChildLimit / Math.Max(1, parent.motes.Length));
                foreach (var mote in parent.motes)
                {
                    var (begin,end)=child.ChildWindow(mote.Life,root.PositionFirst);
                    if (begin < 0) throw new System.IO.InvalidDataException("Invalid child start");
                    if (begin>=end) continue;
                    Vector3[] path=null,velocities=null;
                    if (onPath)
                    {
                        path = new Vector3[mote.Life + 1];
                        path[0] = mote.Position;
                        if (root.PositionFirst && child.ParentSpeed!=0)
                            velocities=new Vector3[path.Length];
                        // A world plane needs the live mount, unavailable at
                        // batch construction. Only local contacts are known.
                        var contacts=root.Collision is { World:false } ? new Contacts[1] : null;
                        // Batch seeds carry the bank's X reflected.
                        FieldSteps(mote,root,fieldGravity,fieldSize.Value,-1,curl,path,0,mote.Life,default,
                            contacts:contacts,velocities:velocities);
                        if (contacts!=null && contacts[0].End>0)
                        {
                            end=Math.Min(end,contacts[0].End);
                            if (begin>=end) continue;
                        }
                    }
                    int birthFrame=root.Start+mote.Start;
                    var cursor=new TrinityParticles.FallCursor();
                    bool sequential=path==null && root.KeyedGravity;
                    Vector3 ParentFall(int tick)
                    {
                        if (!sequential) return Fall(root,fieldGravity,birthFrame,tick);
                        while (cursor.Tick<tick) cursor.Step(root.Drag,root.GravityAt(birthFrame+cursor.Tick),root.PositionFirst);
                        var a=root.Acceleration;
                        return new Vector3(-a.x,a.y,a.z)*(tick==cursor.Tick ? cursor.Current : cursor.Previous);
                    }
                    // Violet updates the parent before emitting the child.
                    // Birth at age zero already sees the first displacement.
                    Vector3 Origin(int t)
                    {
                        int tick=root.Updates(t,mote.Life);
                        if (path!=null) return path[tick];
                        var travel=root.TravelAt(tick);
                        return mote.Position+(mote.Velocity*travel.velocity+ParentFall(tick))*mote.Dynamics;
                    }
                    Vector3 InheritedVelocity(int t)
                    {
                        int tick=root.Updates(t,mote.Life);
                        if (velocities!=null) return velocities[tick];
                        // Violet passes the updated velocity buffer,
                        // after drag and gravity. The next displacement reads
                        // that velocity before applying the dynamics factor.
                        int step=root.PositionFirst ? tick+1 : tick;
                        var travel=root.TravelAt(step);
                        var fallen=root.KeyedGravity ? ParentFall(step)-ParentFall(step-1)
                            : fieldGravity*travel.deltaGravity;
                        var velocity=mote.Velocity*travel.deltaVelocity+fallen;
                        return root.PositionFirst ? velocity : velocity*mote.Dynamics;
                    }
                    // Legends Arceus multiplies the child emitter's matrix by the
                    // parent emitter's current one, so a parent moved by
                    // its emitter keys brings its children along.
                    Vector3 Posed(int t)
                    {
                        if (!posed || !root.ChildUsesParentBasis) return Origin(t);
                        int frame=root.Start+mote.Start+t;
                        var p=root.TranslationAt(frame);
                        var r=root.RotationDegreesAt(frame);
                        var s=root.ScaleAt(frame);
                        return Matrix4x4.TRS(new Vector3(-p.x,p.y,p.z)*size,EmitterRotation(r.x,r.y,r.z,true),
                            new Vector3(s.x,s.y,s.z)).MultiplyPoint3x4(Origin(t));
                    }
                    Vector3[] host=null;
                    if (ride && child.RidesParentParticle && !sequential)
                    {
                        host=new Vector3[mote.Life+1];
                        for (int t=0;t<host.Length;t++) host[t]=Posed(t);
                    }
                    void Emit(int t,Vector3 origin,int index=0,int burst=1)
                    {
                        if (list.Count >= birthLimit) throw new System.IO.InvalidDataException("Too many child particles");
                        // Violet evaluates the shared parent's scale one
                        // step earlier than its current position and velocity.
                        int scaleAge=root.PositionFirst && !child.StartsOverParentLife ? Math.Max(0,t-1) : t;
                        root.Sample((int)((long)scaleAge * root.Life / mote.Life), size, sample);
                        var seed=volume(list.Count,index,burst,t,null);
                        seed.Start=mote.Start+t;
                        seed.Position+=origin;
                        if (child.ParentSpeed!=0) seed.Velocity+=InheritedVelocity(t)*child.ParentSpeed;
                        // Violet writes the parent's size now over the child's own starting size. Multiplying
                        // the two drew Shield's children, authored at 100 cm, a hundred times too large.
                        if (child.InheritScale)
                        {
                            seed.Scale=Vector3.Scale(mote.Scale,new Vector3(sample[4],sample[5],sample[6])*(child.ParentScale/size));
                            seed.Sized=true;
                        }
                        if (child.InheritRotation) seed.Angle=mote.Angle;
                        seed.Host=host;
                        seed.HostBirth=t;
                        list.Add(seed);
                    }
                    if (child.DistanceEmission)
                    {
                        // A distance emitter: the child instance emits by the
                        // distance its parent moved each tick, not by rate and
                        // interval. Its first tick has no move;
                        // births sit on the tick's segment.
                        // Its pool is its pool size per parent (times the
                        // parent pool); a birth while the pool is full is dropped.
                        float carry=0;
                        int trail=0;
                        var last=Origin(begin);
                        var alive=new List<int>();
                        int pool=Math.Max(1,child.DistancePool);
                        for (int t = begin; t < end && trail < trailCap; t++)
                        {
                            var here=Origin(t);
                            var births=TrinityParticles.DistanceBirths((here-last).magnitude/size,carry,child.DistanceSpacing);
                            carry=births.carry;
                            alive.RemoveAll(e=>t>e);
                            foreach (float fraction in births.fractions)
                            {
                                if (alive.Count>=pool || trail++ >= trailCap) break;
                                Emit(t,Vector3.Lerp(here,last,fraction));
                                alive.Add(t+list[^1].Life);
                            }
                            last=here;
                        }
                        continue;
                    }
                    int burst=0;
                    for (int t = begin; t < end; t += interval)
                    {
                        int count=TrinityParticles.ChildBurst(child.Rate,burst++);
                        if (count==0) continue;
                        // A child instance emits through the same routine as a root.
                        count=TrinityParticles.BurstSize(child.Volume,count,child.SameDivisions,child.DivideSequence);
                        var origin=host!=null ? host[t] : Posed(t);
                        for (int j = 0; j < count; j++) Emit(t,origin,j,count);
                    }
                }
                // Rotate through enough cohorts that a new cycle cannot overwrite a still-live child.
                if (parent.Period>0 && list.Count>0)
                {
                    int cycles=checked(1+list.Max(m=>m.Life)/parent.Period);
                    Period=checked(cycles*parent.Period);
                    int count=list.Count;
                    if (cycles>ChildLimit/count) throw new System.IO.InvalidDataException("Too many overlapping child particles");
                    for (int cycle=1;cycle<cycles;cycle++)
                        for (int i=0;i<count;i++)
                        {
                            var copy=list[i];
                            copy.Start=checked(copy.Start+cycle*parent.Period);
                            list.Add(copy);
                        }
                }
                // Children of different parents overlap. The renderer takes
                // a snapshot of the emitter matrix in chronological order.
                motes = list.OrderBy(m=>m.Start).ToArray();
            }
        }
    }
}
#endif
