// PC platform layer: local transformation surface animation.
#if !SWITCH
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using PcConvert;
using UnityEngine;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        // The source vertex program evaluates its own animation curves. Give
        // it the original mesh and emitter data, before the CPU sprite path
        // mirrors positions, flips UVs or applies scale a second time.
        AssetBundle particleShaders;
        readonly List<ComputeBuffer> particleBuffers=new();
        readonly List<GraphicsBuffer> instanceBuffers=new();
        GraphicsBuffer instanceDummy;
        readonly Vector4[] viewData=new Vector4[32];
        ComputeBuffer viewBuffer, lightBuffer, screenBuffer;
        readonly Vector4[] lightData=new Vector4[32];

        ComputeBuffer AllocateBlock(int bytes)
        {
            if (bytes<=0 || bytes%16!=0) throw new InvalidDataException("Incomplete particle uniform row");
            var buffer=new ComputeBuffer(bytes/16,16,ComputeBufferType.Constant);
            particleBuffers.Add(buffer);
            return buffer;
        }

        void ViewBlock(Camera camera)
        {
            if (viewBuffer==null) return;
            var view=camera.worldToCameraMatrix;
            // The battle stack renders into URP's intermediate colour target.
            // Use its projection even when Camera.targetTexture is null.
            var projection=GL.GetGPUProjectionMatrix(camera.projectionMatrix,true);
            var vp=projection*view;
            for (int i=0;i<4;i++)
            {
                viewData[i]=view.GetRow(i);
                viewData[4+i]=projection.GetRow(i);
                viewData[8+i]=vp.GetRow(i);
                viewData[12+i]=camera.cameraToWorldMatrix.GetRow(i);
                // These rows orient a local billboard offset. The shader adds
                // its emitter origin separately, so camera translation would
                // move the glow and streaks away from their attachment.
                if (i<3) viewData[12+i].w=0;
            }
            // Camera-facing meshes derive yaw from the inverse view Z axis.
            // Unity cameras look down negative view Z. Using forward here
            // puts the rear arc of the ribbon between the shell and the lens.
            // Short plays from the field camera. Its sphere also calculates
            // its own camera yaw, unlike the rigid Full shell.
            viewData[16]=ShortMega ? (Vector4)camera.transform.forward : camera.cameraToWorldMatrix.GetColumn(2);
            viewData[17]=camera.transform.position;
            // The fragment programs reconstruct eye distance as z/(y-depth*w).
            float near=camera.nearClipPlane, far=camera.farClipPlane;
            viewData[18]=SystemInfo.usesReversedZBuffer
                ? new Vector4(far,near,near*far,near-far)
                : new Vector4(near,far,near*far,far-near);
            viewBuffer.SetData(viewData);
            foreach (var fx in effects)
            {
                if (fx.Program?.BoxBuffer==null || !fx.Renderer.enabled) continue;
                var profile=fx.Source.CameraBox;
                var (x,y,z,w)=profile.Rotation;
                var offset=profile.Offset;
                var box=camera.cameraToWorldMatrix*Matrix4x4.TRS(
                    new Vector3(-offset.x,offset.y,offset.z),new Quaternion(x,-y,-z,w),Vector3.one);
                var local=box.inverse;
                var rows=fx.Program.BoxRows;
                for (int i=0;i<4;i++)
                {
                    rows[2+i]=box.GetColumn(i);
                    rows[6+i]=local.GetColumn(i);
                }
                var extent=profile.Extent;
                rows[11]=new Vector4(extent.x,extent.y,extent.z,0);
                fx.Program.BoxBuffer.SetData(rows);
            }
            if (lightBuffer!=null)
            {
                // The custom shell shader takes its direction in view space
                // and indexes a light colour table beginning at vector ten.
                var sun=RenderSettings.sun;
                // The imported vertex stage negates the light axis for N.L.
                // URP publishes the opposite vector and may still hold the
                // last camera's globals at beginCameraRendering.
                if (sun && !sun.isActiveAndEnabled) sun=null;
                if (!sun)
                    foreach (var entry in arenaLights)
                        if (entry.light && entry.light.isActiveAndEnabled &&
                            (!sun || entry.light.intensity>sun.intensity))
                            sun=entry.light;
                Vector3 incoming=sun ? sun.transform.forward : -(Vector3)Shader.GetGlobalVector("_MainLightPosition");
                // ApplyLighting has already dimmed the arena for this shot.
                // The particle light table needs the original key light so
                // the shell and its cracks stay lit as the field fades.
                float intensity=sun ? sun.intensity : 0;
                if (lit && sun)
                    foreach (var entry in arenaLights)
                        if (entry.light==sun) { intensity=entry.intensity; break; }
                var color=sun ? (Vector4)(sun.color.linear*intensity) : Shader.GetGlobalVector("_MainLightColor");
                lightData[9]=view.MultiplyVector(incoming);
                lightData[10]=color;
                if (HasHisuiScript)
                {
                    // Legends Arceus's programs turn this axis and the particle's world normal by the same matrix, so it
                    // is a world direction. The colour is its field light's colour times intensity, which
                    // its materials divide by pi for a surface; Unity's intensity has that division in it already.
                    lightData[9]=incoming;
                    lightData[10]=color*Mathf.PI;
                }
                lightData[11]=HisuiHighlight;
                lightData[18].w=1;
                lightBuffer.SetData(lightData);
            }
        }

        // EP02 and EP03 draw one strip per particle, in world space (TrinityParticles.StripeTrail). Each strip has its own
        // parameter block (colour, clock, life, length) and is a submesh of its own, twice when the profile asks for a
        // second blade across the first (Shield).
        sealed class StripeStream
        {
            // A constant buffer range starts on 256 bytes on every API; 64 KB is the most one may hold.
            const int BlockRows=16, BlocksPerBuffer=256;
            readonly TrinityParticles.StripeProfile profile;
            readonly TrinityParticles.Emitter source;
            readonly MeshRenderer renderer;
            readonly Material material;
            readonly Func<int,ComputeBuffer> allocate;
            readonly float boundsSize;
            // Shield lays a point per game frame, and its frame is two effect ticks (it hands the runtime the
            // frame's length in 1/60 s; the game runs at 30).
            readonly int framed;
            readonly bool explicitDirection;
            readonly List<Matrix4x4> births=new();
            readonly List<TrinityParticles.StripeTrail> trails=new();
            readonly Dictionary<int,TrinityParticles.StripeTrail> alive=new();
            readonly List<ComputeBuffer> buffers=new();
            readonly List<Vector4[]> rows=new();
            readonly List<Vector3> vertices=new();
            readonly List<Vector4>[] inputs={new(),new(),new(),new()};
            readonly List<List<int>> indices=new();
            readonly MaterialPropertyBlock properties=new();
            static readonly List<int> none=new();
            int previous=-1, slots, strips;

            public StripeStream(Func<int,ComputeBuffer> allocate,MeshRenderer renderer,Material material,TrinityParticles.Emitter source,
                bool explicitDirection,bool galarUnits)
            {
                this.allocate=allocate; this.renderer=renderer; this.material=material; this.source=source;
                this.explicitDirection=explicitDirection;
                profile=source.Stripe ?? throw new InvalidDataException("Missing stripe profile");
                boundsSize=TrinityParticles.ParticleBoundsSize(galarUnits);
                framed=galarUnits ? 2 : 1;
                Grow(1);
                material.SetConstantBuffer("sysEmitterPluginUniformBlock",buffers[0],0,BlockRows*16);
            }

            void Grow(int count)
            {
                if (count<=slots) return;
                // A strip more now and then: grow in steps, not at every birth.
                slots=Math.Max(count,Math.Min(slots*2,slots+32));
                while (buffers.Count*BlocksPerBuffer<slots)
                {
                    buffers.Add(allocate(BlocksPerBuffer*BlockRows*16));
                    rows.Add(new Vector4[BlocksPerBuffer*BlockRows]);
                }
                renderer.sharedMaterials=Enumerable.Repeat(material,slots).ToArray();
                for (int i=0;i<slots;i++)
                {
                    properties.Clear();
                    properties.SetConstantBuffer("sysEmitterPluginUniformBlock",buffers[i/BlocksPerBuffer],
                        i%BlocksPerBuffer*BlockRows*16,BlockRows*16);
                    renderer.SetPropertyBlock(properties,i);
                }
            }

            /// <summary>Advances every strip to age and rebuilds the mesh. scale: the emitter set's own scale and fade, which
            /// widen a strip as it is drawn; unit: scene units in an effect unit.</summary>
            public void Sample(Mesh mesh,ParticleBatch.Mote[] seeds,int age,Matrix4x4 basis,float scale,float unit,Vector3[] positions,int stride)
            {
                if (age<previous) { trails.Clear(); alive.Clear(); previous=-1; }
                var gravity=ParticleAcceleration(source);
                for (int tick=previous+1;tick<=age;tick++) Advance(seeds,tick,basis,unit,gravity,positions,stride);
                previous=age;
                Build(mesh,scale);
            }

            /// <summary>Records the strips into a pass that draws the effect itself.</summary>
            public void Draw(UnityEngine.Rendering.CommandBuffer command,Mesh mesh,Matrix4x4 matrix)
            {
                for (int i=0;i<strips;i++)
                {
                    renderer.GetPropertyBlock(properties,i);
                    command.DrawMesh(mesh,matrix,material,i,0,properties);
                }
            }

            void Advance(ParticleBatch.Mote[] seeds,int tick,Matrix4x4 basis,float unit,Vector3 gravity,Vector3[] positions,int stride)
            {
                for (int i=trails.Count-1;i>=0;i--)
                {
                    var trail=trails[i];
                    var seed=seeds[trail.Seed];
                    int now=tick-trail.Start;
                    // A slot can be taken by its next particle while the last one's strip is still running out.
                    if (trail.Released || now>=seed.Life || seed.Start!=trail.Start)
                    {
                        if (!trail.Released && alive.TryGetValue(trail.Seed,out var current) && current==trail) alive.Remove(trail.Seed);
                        trail.Time++;
                        trail.Release(now%framed==0);
                        if (trail.Count==0) trails.RemoveAt(i);
                    }
                }
                for (int index=0;index<seeds.Length;index++)
                {
                    var seed=seeds[index];
                    int now=tick-seed.Start;
                    if (now<0 || now>=seed.Life) continue;
                    if (!alive.TryGetValue(index,out var trail))
                    {
                        trails.Add(trail=alive[index]=new TrinityParticles.StripeTrail(profile,index,seed.Start) {
                            Life=seed.Life, Random=new(seed.Random.x,seed.Random.y,seed.Random.z,seed.Random.w)
                        });
                        while (births.Count<=index) births.Add(default);
                        births[index]=basis;
                    }
                    int updates=source.Updates(now,seed.Life);
                    Vector3 point;
                    if (positions!=null) point=positions[index*stride+updates];
                    else
                    {
                        var travel=source.TravelAt(updates);
                        point=seed.Position+(seed.Velocity*travel.velocity+Fall(source,gravity,source.Start+seed.Start,updates))*seed.Dynamics;
                    }
                    point+=seed.Ride(now);
                    // The emitter moves only the particles that follow it; the others keep the pose they were born under,
                    // or its axes alone.
                    var pose=source.FollowKind==0 ? basis : births[index];
                    if (source.FollowKind==2) pose.SetColumn(3,basis.GetColumn(3));
                    var axis=profile.WorldAxis ? Vector3.up : basis.MultiplyVector(Vector3.up)/unit;
                    float random=seed.Random.x;
                    trail.Time=now;
                    trail.Push(Numeric(pose.MultiplyPoint3x4(point)),Numeric(axis),
                        (seed.Sized ? 1 : source.InitialScale.x)*seed.Scale.x*source.StripeWidth(now,seed.Life,random),now%framed==0);
                    trail.Color0=Colour(source.StripeColor(0,now,seed.Life,random));
                    trail.Color1=Colour(source.StripeColor(1,now,seed.Life,random));
                }
            }

            static System.Numerics.Vector3 Numeric(Vector3 v)=>new(v.x,v.y,v.z);
            static System.Numerics.Vector4 Colour((float r,float g,float b,float a) c)=>new(c.r,c.g,c.b,c.a);
            static Vector4 Row(System.Numerics.Vector3 v,float w)=>new(v.X,v.Y,v.Z,w);
            static Vector4 Row(System.Numerics.Vector4 v)=>new(v.X,v.Y,v.Z,v.W);

            void Build(Mesh mesh,float scale)
            {
                vertices.Clear();
                foreach (var input in inputs) input.Clear();
                foreach (var list in indices) list.Clear();
                int used=0, blades=profile.Cross ? 2 : 1;
                foreach (var trail in trails)
                {
                    int length=trail.Length;
                    if (length==0) continue;
                    if (vertices.Count+2L*length>1000000) throw new InvalidDataException("Excess stripe vertices");
                    int first=vertices.Count;
                    for (int i=0;i<length;i++)
                    {
                        var v=trail.Sample(i);
                        for (int side=1;side>=-1;side-=2)
                        {
                            vertices.Add(Vector3.zero);
                            inputs[0].Add(Row(v.Position,side*v.Width*scale));
                            if (!profile.Extended)
                            {
                                inputs[1].Add(Row(v.Tangent,v.Texture0));
                                inputs[2].Add(Row(v.Axis,v.Along));
                                continue;
                            }
                            inputs[1].Add(Row(v.Tangent,v.Along));
                            // Attribute 2 is the direction the ribbon runs in; a program without it reads attributes 3
                            // and 4 one slot earlier.
                            var across=new Vector4(v.Texture0,v.Texture1,v.Texture2,0);
                            if (explicitDirection) { inputs[2].Add(across); inputs[3].Add(Row(v.Axis,0)); }
                            // A mode 3 ribbon carries its own twisting frame, which is not worked out here.
                            else { inputs[2].Add(profile.Mode==3 ? new Vector4(0,1,0,0) : Row(v.Tangent,0)); inputs[3].Add(across); }
                        }
                    }
                    while (indices.Count<used+blades) indices.Add(new List<int>());
                    Grow(used+blades);
                    for (int blade=0;blade<blades;blade++,used++)
                    {
                        var list=indices[used];
                        for (int i=0,v=first;i<length-1;i++,v+=2)
                        {
                            list.Add(v); list.Add(v+1); list.Add(v+2);
                            list.Add(v+2); list.Add(v+1); list.Add(v+3);
                        }
                        var block=rows[used/BlocksPerBuffer];
                        int at=used%BlocksPerBuffer*BlockRows;
                        block[at]=Row(trail.Random);
                        block[at+1]=new Vector4(profile.AlphaStart,profile.AlphaEnd,profile.Extended ? profile.WidthStart : 0,
                            profile.Extended ? profile.WidthEnd : 0);
                        block[at+2]=Row(trail.Color0);
                        block[at+3]=Row(trail.Color1);
                        block[at+4]=new Vector4(trail.Time,length,blade,trail.Life);
                        block[at+5]=Row(trail[0].Position,0);
                    }
                }
                mesh.Clear();
                strips=0;
                if (vertices.Count==0) return;
                for (int i=0;i*BlocksPerBuffer<used;i++) buffers[i].SetData(rows[i]);
                mesh.SetVertices(vertices);
                for (int i=0;i<(profile.Extended ? 4 : 3);i++) mesh.SetUVs(i,inputs[i]);
                // A renderer draws the last submesh again for every material past it: keep one submesh per material.
                mesh.subMeshCount=slots;
                for (int i=0;i<slots;i++) mesh.SetTriangles(i<used ? indices[i] : none,i,false);
                strips=used;
                mesh.bounds=new Bounds(Vector3.zero,Vector3.one*boundsSize);
            }
        }

        // Gravity's share of a particle's travel after `tick` updates. A CPU
        // emitter with an EAGV curve takes each update's keyed magnitude
        // along the static direction (TrinityParticles.KeyedFall).
        static Vector3 Fall(TrinityParticles.Emitter source,Vector3 gravity,int birthFrame,int tick)
        {
            if (!source.KeyedGravity) return gravity*source.TravelAt(tick).gravity;
            var a=source.Acceleration;
            return new Vector3(-a.x,a.y,a.z)*source.FallAt(birthFrame,tick);
        }

        // The curl-noise table the National Dex import read from the game's
        // executable (CurlTable.Import). Without it (a layer from before
        // output version 4) a curl-noise emitter moves without that field.
        static CurlTable curlTable;
        // Violet's CPU fields over ticks done+1..through of a particle's
        // path (path[done] holds the last position). mirror: the sign that
        // takes the seed's X to the bank's. Returns the curl velocity left.
        struct Contacts
        {
            internal int Count,End;
            internal TrinityParticles.FloorFrame Birth;
        }
        /// <summary>The way of one particle that the effect's fields move, for the ticks after done up to through.
        /// path[done] is its last known place. Returns the velocity left over, which the next part takes back as curled,
        /// so a way can be worked out in any number of parts. The path, gravity, velocities and the floor use the
        /// caller's axes. The fields and the returned velocity use the bank's, whose x is mirror times the caller's.</summary>
        // Every field works on what the ones before it left, and a changed velocity moves the particle from the next
        // tick on: the order of the calls is part of the look. Runs for every particle in every frame: no allocations.
        static (float x,float y,float z) FieldSteps(ParticleBatch.Mote seed,TrinityParticles.Emitter source,Vector3 gravity,
            float size,float mirror,CurlTable curlTable,Span<Vector3> path,int done,int through,(float x,float y,float z) curled,
            TrinityParticles.GravityPath[] paths=null,int index=0,System.Numerics.Vector3 force=default,
            System.Numerics.Vector3 targetOffset=default,Contacts[] contacts=null,TrinityParticles.FloorFrame floor=default,
            Vector3[] velocities=null)
        {
            // With PositionFirst this is all of the particle's velocity, otherwise only what the curl has added.
            bool wholeVelocity=source.PositionFirst;
            var velocity=wholeVelocity && done==0
                ? new System.Numerics.Vector3(mirror*seed.Velocity.x,seed.Velocity.y,seed.Velocity.z)
                : new System.Numerics.Vector3(curled.x,curled.y,curled.z);
            if (done>=through) return (velocity.X,velocity.Y,velocity.Z);

            // The fields' keys run over the emitter's nominal life, not over this particle's.
            int life=source.Life, birthFrame=source.Start+seed.Start;
            float drag=source.Drag, dynamics=seed.Dynamics, chance=seed.Random.x;
            (float x,float y,float z) random=(seed.Random.x,seed.Random.y,seed.Random.z);
            bool keyed=source.KeyedGravity, detached=!source.ChildUsesParentBasis;
            int clockStart=wholeVelocity ? birthFrame : seed.Start;

            var noise=source.Noise;
            var spin=source.Spin;
            var curl=source.Curl;
            var magnet=source.Magnet;
            var converge=source.Converge;
            var impulse=source.ImpulseRows==null ? null : source.Impulse;
            var addition=source.Addition;
            if (addition!=null && addition.World) addition=null;
            // A world floor needs the frame that comes with the contacts.
            var collision=wholeVelocity ? source.Collision : null;
            if (collision!=null && collision.World && contacts==null) collision=null;
            int hits=collision!=null && contacts!=null ? contacts[index].Count : 0;

            // The pull does not change between the ticks of one call, apart from its keyed strength.
            var pull=System.Numerics.Vector3.Zero;
            if (wholeVelocity)
            {
                if (paths!=null) pull=paths[index].Force(detached,force);
                else if (keyed)
                {
                    var (x,y,z)=source.Acceleration;
                    pull=new System.Numerics.Vector3(-x,y,z);
                }
                else pull=new System.Numerics.Vector3(gravity.x,gravity.y,gravity.z);
                pull.X*=mirror;
            }

            bool flies=!wholeVelocity && paths==null;
            // Each tick needs the flight before it too: keep the last one instead of working out both.
            var flown=flies ? Flight(seed,source,gravity,birthFrame,done) : default;
            var place=new System.Numerics.Vector3(mirror*path[done].x,path[done].y,path[done].z);

            for (int tick=done+1;tick<=through;tick++)
            {
                int age=source.SampleAge(tick), clock=clockStart+age;

                if (wholeVelocity)
                {
                    var before=velocity;
                    place+=velocity*dynamics;
                    velocity=velocity*drag+(keyed ? pull*Math.Max(0,source.GravityAt(birthFrame+tick-1)) : pull);

                    if (collision!=null)
                    {
                        // The floor is given in the caller's axes.
                        place.X*=mirror;
                        velocity.X*=mirror;
                        bool ends=collision.Step(ref place,ref velocity,ref hits,floor,size);
                        if (ends)
                        {
                            // It lies where it hit for the rest of the ticks.
                            path.Slice(tick,through-tick+1).Fill(new Vector3(place.X,place.Y,place.Z));
                            if (contacts!=null)
                            {
                                contacts[index].Count=hits;
                                contacts[index].End=tick;
                            }
                            return (before.X,before.Y,before.Z);
                        }
                        place.X*=mirror;
                        velocity.X*=mirror;
                    }
                }
                else
                {
                    if (flies)
                    {
                        var flight=Flight(seed,source,gravity,birthFrame,tick);
                        place+=new System.Numerics.Vector3(mirror*(flight.x-flown.x),flight.y-flown.y,flight.z-flown.z);
                        flown=flight;
                    }
                    else
                    {
                        // The path is a struct in the array and has to advance there.
                        paths[index].Advance(tick,drag,detached,force,keyed ? source : null,birthFrame);
                        var fall=paths[index].Step;
                        float share=source.TravelAt(tick).deltaVelocity;
                        place+=new System.Numerics.Vector3(mirror*(seed.Velocity.x*share+fall.X),
                            seed.Velocity.y*share+fall.Y,seed.Velocity.z*share+fall.Z)*dynamics;
                    }
                    if (curl!=null)
                    {
                        place+=velocity;
                        velocity*=drag;
                    }
                }

                if (noise!=null)
                {
                    var (x,y,z)=noise.Step(age,clock,drag,life,random);
                    place+=new System.Numerics.Vector3(x,y,z)*size;
                }
                if (impulse!=null)
                {
                    // Sample moves its cursor on. The schedule is shared, so it gets a copy.
                    ushort row=source.ImpulseRows[seed.ImpulseOffset+age];
                    velocity+=impulse.Sample(age,life,chance,ref row)*size;
                }
                if (magnet!=null) velocity=magnet.Step(age,life,chance,place,velocity,size,dynamics);
                if (spin!=null)
                {
                    var (x,y,z)=spin.Step(age,life,chance,(place.X,place.Y,place.Z),size,dynamics);
                    place=new System.Numerics.Vector3(x,y,z);
                }
                if (converge!=null)
                    place=converge.Step(age,life,chance,place,System.Numerics.Vector3.Zero,size,dynamics,targetOffset);
                if (curl!=null && size!=0)
                {
                    var (x,y,z)=curl.Step(curlTable,(place.X/size,place.Y/size,place.Z/size),clock,chance);
                    velocity+=new System.Numerics.Vector3(x,y,z)*size;
                }
                if (addition!=null) place+=addition.Sample(age,life,chance,dynamics)*size;

                path[tick]=new Vector3(mirror*place.X,place.Y,place.Z);
                if (velocities!=null) velocities[tick]=new Vector3(mirror*velocity.X,velocity.Y,velocity.Z);
            }

            if (collision!=null && contacts!=null) contacts[index].Count=hits;
            return (velocity.X,velocity.Y,velocity.Z);

            // How far the particle's own velocity and the gravity have carried it after this many ticks.
            static Vector3 Flight(in ParticleBatch.Mote seed,TrinityParticles.Emitter source,Vector3 gravity,int birthFrame,int tick) =>
                (seed.Velocity*source.TravelAt(tick).velocity+Fall(source,gravity,birthFrame,tick))*seed.Dynamics;
        }

        // Null when the layer has no usable table: logged once, and the
        // curl field is left out of the effect rather than failing the battle.
        static CurlTable CurlNoise()
        {
            if (curlTable!=null || curlMissing) return curlTable;
            curlTable=CurlTable.TryLoad(PcMods.ModFilePath(CurlTable.LayerPath),out string problem);
            if (curlTable==null)
            {
                curlMissing=true;
                Debug.LogWarning("[Particles] Curl noise table: "+problem+".");
            }
            return curlTable;
        }
        static bool curlMissing;

        // A dynamic particle mesh keeps what changes in vertex streams of its
        // own. The per-channel setters rewrite and re-upload the whole
        // interleaved vertex buffer for any change; here the moved positions
        // (and directions) upload each tick for the live particles only, and
        // attributes written at birth upload for the particles born.
        // Streams of more vertices share slots when that saves a quarter.
        const int SharedSlotVertices=1<<18;
        // Draw limits per particle mesh. Shared slots hold Violet's live
        // pool (an endless mesh stream, e.g. Max Knuckle's 1290-vertex smoke
        // at ~1100 alive) and keep only birth values on the CPU.
        const long MaxVertices=1000000, MaxSharedVertices=1<<21;
        const long MaxIndices=6000000, MaxSharedIndices=1<<24;

        // Where a particle mesh's run-time values go: vertex streams of one mesh copy per particle, or the
        // rows of an instanced draw (one mesh copy, one row set per particle).
        interface IParticleStreams
        {
            void Fill(int channel,Vector4 value,int from,int count);
            void Copy(int channel,Vector4[] values,int source,int from,int count);
            void Moved(int channel,int from,int to);
            void Flush();
            void Upload();
        }

        // Instanced mesh particles: each particle's per-particle inputs as rows of a structured buffer, in the
        // order of the program's instance inputs (ShaderStage.InstanceInputs). "Vertices" here are particles.
        sealed class InstanceStreams : IParticleStreams
        {
            readonly GraphicsBuffer buffer;
            readonly Vector4[] rows;
            readonly int stride, particles;
            readonly int[] column=new int[12];
            readonly Vector4[][] motion=new Vector4[12][];
            int low=int.MaxValue, high=-1;

            public InstanceStreams(GraphicsBuffer buffer,int particles,IReadOnlyList<int> channels,IReadOnlyList<(int channel,Vector4[] values)> motionChannels)
            {
                this.buffer=buffer;
                this.particles=particles;
                stride=channels.Count;
                if (stride==0 || buffer.count!=checked(particles*stride) || buffer.stride!=16)
                    throw new InvalidDataException("Unexpected particle instance buffer");
                rows=new Vector4[particles*stride];
                Array.Fill(column,-1);
                for (int k=0;k<stride;k++)
                {
                    int channel=channels[k];
                    if (channel<0 || channel>=12 || column[channel]>=0) throw new InvalidDataException("Invalid particle instance channel "+channel);
                    column[channel]=k;
                }
                foreach (var (channel,values) in motionChannels)
                {
                    Column(channel);
                    if (values.Length!=particles) throw new InvalidDataException("Particle motion is not per instance");
                    motion[channel]=values;
                }
            }

            int Column(int channel) => channel>=0 && channel<12 && column[channel]>=0 ? column[channel]
                : throw new InvalidDataException("Particle channel "+channel+" has no instance row");

            void Mark(int from,int to)
            {
                low=Math.Min(low,from);
                high=Math.Max(high,to);
            }

            public void Fill(int channel,Vector4 value,int from,int count)
            {
                int k=Column(channel);
                for (int i=from;i<from+count;i++) rows[i*stride+k]=value;
                Mark(from,from+count);
            }

            public void Copy(int channel,Vector4[] values,int source,int from,int count)
            {
                int k=Column(channel);
                for (int j=0;j<count;j++) rows[(from+j)*stride+k]=values[source+j];
                Mark(from,from+count);
            }

            public void Moved(int channel,int from,int to)
            {
                int k=Column(channel);
                var values=motion[channel] ?? throw new InvalidDataException("Particle channel "+channel+" is not a motion row");
                for (int i=from;i<to;i++) rows[i*stride+k]=values[i];
                Mark(from,to);
            }

            public void Flush()
            {
                if (high>low) buffer.SetData(rows,low*stride,low*stride,(high-low)*stride);
                low=int.MaxValue; high=-1;
            }

            public void Upload()
            {
                for (int channel=0;channel<12;channel++)
                    if (motion[channel]!=null) Moved(channel,0,particles);
                buffer.SetData(rows);
                low=int.MaxValue; high=-1;
            }
        }

        sealed class VertexStreams : IParticleStreams
        {
            const UnityEngine.Rendering.MeshUpdateFlags Quiet=UnityEngine.Rendering.MeshUpdateFlags.DontValidateIndices|
                UnityEngine.Rendering.MeshUpdateFlags.DontResetBoneBounds|UnityEngine.Rendering.MeshUpdateFlags.DontNotifyMeshUsers|
                UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds;
            readonly Mesh mesh;
            readonly int vertices;
            readonly int[] streamOf=new int[12], offsetOf=new int[12], dims=new int[12];
            readonly int[] stride=new int[4];
            // Interleaved streams (the static one and the birth one), or one
            // channel's own array (the motion streams).
            readonly float[][] packed=new float[4][];
            readonly Vector4[][] whole=new Vector4[4][];
            readonly List<(int from,int count)>[] runs=new List<(int,int)>[4];
            readonly int[] low=new int[4], high=new int[4];

            // channels: every input's values; motion: the channels that change
            // each tick (their arrays are kept and uploaded in place); births:
            // the channels written per particle at birth.
            // channels: every input channel. The caller writes the static and
            // birth values with Copy, then calls Upload once. keepStatic keeps
            // the static stream's copy for later rewrites (beams); without it
            // the copy is dropped after Upload.
            public VertexStreams(Mesh mesh,int vertices,IEnumerable<int> channels,
                IReadOnlyList<(int channel,Vector4[] values)> motion,ICollection<int> births,bool keepStatic)
            {
                this.mesh=mesh;
                this.vertices=vertices;
                this.keepStatic=keepStatic;
                Array.Fill(streamOf,-1);
                var all=new HashSet<int>(channels);
                // Unity needs a position; procedural quads have none.
                all.Add(0);
                if (all.Any(c=>c<0 || c>=12) || motion.Count>2 || motion.Any(m=>m.channel<2 || !all.Contains(m.channel)) || births.Any(c=>c<2))
                    throw new InvalidDataException("Unexpected particle vertex streams");
                int next=0, statics=next++;
                int birth=all.Any(births.Contains) ? next++ : -1;
                foreach (var (channel,values) in motion)
                {
                    whole[next]=values;
                    streamOf[channel]=next++;
                }
                foreach (int channel in all)
                    if (streamOf[channel]<0) streamOf[channel]=births.Contains(channel) ? birth : statics;
                var layout=new List<UnityEngine.Rendering.VertexAttributeDescriptor>();
                foreach (int channel in all.OrderBy(c=>c))
                {
                    int stream=streamOf[channel];
                    dims[channel]=channel<2 ? 3 : 4;
                    offsetOf[channel]=stride[stream];
                    stride[stream]+=dims[channel];
                    layout.Add(new UnityEngine.Rendering.VertexAttributeDescriptor((UnityEngine.Rendering.VertexAttribute)channel,
                        UnityEngine.Rendering.VertexAttributeFormat.Float32,dims[channel],stream));
                }
                mesh.SetVertexBufferParams(vertices,layout.ToArray());
                streams=next;
                for (int stream=0;stream<next;stream++)
                {
                    runs[stream]=new List<(int,int)>();
                    low[stream]=int.MaxValue;
                    if (whole[stream]!=null) continue;
                    packed[stream]=new float[checked(vertices*stride[stream])];
                }
            }
            readonly bool keepStatic;
            readonly int streams;

            // The first upload of every stream.
            public void Upload()
            {
                for (int stream=0;stream<streams;stream++)
                {
                    if (whole[stream]!=null) mesh.SetVertexBufferData(whole[stream],0,0,vertices,stream,Quiet);
                    else mesh.SetVertexBufferData(packed[stream],0,0,packed[stream].Length,stream,Quiet);
                    runs[stream].Clear();
                    low[stream]=int.MaxValue; high[stream]=0;
                }
                if (!keepStatic) packed[0]=null;
            }

            float[] Kept(int channel)
            {
                if (channel<0 || channel>=12 || streamOf[channel]<0 || whole[streamOf[channel]]!=null)
                    throw new InvalidDataException("Particle channel "+channel+" is not a packed stream");
                return packed[streamOf[channel]] ?? throw new InvalidDataException("Particle channel "+channel+" was not kept after upload");
            }

            public bool Holds(int channel) => channel>=0 && channel<12 && streamOf[channel]>=0;

            // One value for vertices [from, from+count) of a packed channel.
            public void Fill(int channel,Vector4 value,int from,int count)
            {
                var data=Kept(channel);
                int stream=streamOf[channel], step=stride[stream], at=from*step+offsetOf[channel];
                if (dims[channel]==3)
                    for (int i=0;i<count;i++,at+=step) { data[at]=value.x; data[at+1]=value.y; data[at+2]=value.z; }
                else
                    for (int i=0;i<count;i++,at+=step) { data[at]=value.x; data[at+1]=value.y; data[at+2]=value.z; data[at+3]=value.w; }
                runs[stream].Add((from,count));
            }

            // Vertices [from, from+count) of a packed channel from values,
            // starting at values[source].
            public void Copy(int channel,Vector4[] values,int source,int from,int count)
            {
                var data=Kept(channel);
                int stream=streamOf[channel], step=stride[stream], at=from*step+offsetOf[channel];
                bool three=dims[channel]==3;
                for (int i=source;i<source+count;i++,at+=step)
                {
                    var v=values[i];
                    data[at]=v.x; data[at+1]=v.y; data[at+2]=v.z;
                    if (!three) data[at+3]=v.w;
                }
                runs[stream].Add((from,count));
            }

            // A motion channel changed on vertices [from, to).
            public void Moved(int channel,int from,int to)
            {
                int stream=streamOf[channel];
                if (whole[stream]==null) throw new InvalidDataException("Particle channel "+channel+" is not a motion stream");
                low[stream]=Math.Min(low[stream],from);
                high[stream]=Math.Max(high[stream],to);
            }

            public void Flush()
            {
                for (int stream=0;stream<streams;stream++)
                {
                    if (whole[stream]!=null)
                    {
                        if (high[stream]>low[stream])
                            mesh.SetVertexBufferData(whole[stream],low[stream],low[stream],high[stream]-low[stream],stream,Quiet);
                        low[stream]=int.MaxValue; high[stream]=0;
                        continue;
                    }
                    var list=runs[stream];
                    if (list==null || list.Count==0) continue;
                    list.Sort((a,b)=>a.from.CompareTo(b.from));
                    int start=list[0].from, end=start+list[0].count, step=stride[stream];
                    void Send()
                    {
                        mesh.SetVertexBufferData(packed[stream],start*step,start*step,(end-start)*step,stream,Quiet);
                    }
                    foreach (var (from,count) in list)
                    {
                        if (from>end) { Send(); start=from; }
                        end=Math.Max(end,from+count);
                    }
                    Send();
                    list.Clear();
                }
            }
        }

        sealed class MeshProgram
        {
            public ComputeBuffer Emitter;
            // The emitter age of the set's fade request (a Particle/Stop with
            // Fade), or int.MaxValue. The request's tick is its first update.
            public int FadeAge=int.MaxValue;
            // A child's parent emitter (ParticleBatch.Parent), or null.
            public TrinityParticles.Emitter Parent;
            float FadeAt(int age,TrinityParticles.Emitter source) =>
                FadeAge==int.MaxValue || age<FadeAge ? 1 : source.FadeLevel(age-FadeAge+1);
            public bool FadedOut(int age,TrinityParticles.Emitter source) => FadeAt(age,source)<0;
            public StripeStream Stripe;
            public ComputeBuffer BoxBuffer;
            public Vector4[] BoxRows;
            public bool ActorSpace, AnimateEmitter, MoveEmitter, ParentFrame, FadeFromCreation;
            public float PositionUnit;
            public float StretchTicks;
            public Matrix4x4 ActorBasis;
            public int Lifetime;
            public Mesh Geometry;
            public IParticleStreams Streams;
            // Instanced draws (PcMegaSequence.DrawInstanced): Geometry is one mesh copy drawn this many times.
            public int Instances;
            public readonly List<(int channel,int row)> BirthRows=new();
            public ParticleBatch.Mote[] Seeds;
            public TrinityParticles.GravityPath[] GravityPaths;
            TrinityParticles.TargetFrame targetFrame;
            TrinityParticles.TargetFrame[] targetBirths;
            System.Numerics.Vector3 targetOrigin;
            public int Stride, PositionChannel=-1, DifferenceChannel=-1;
            public Vector4[] Positions, Differences;
            readonly Vector4[][] rows=new Vector4[3][];
            int nextBirth;
            // The emitter's own motion: Violet keeps the last world
            // position and stores this frame's move in emitter axes.
            // It is added, times a factor, to each new particle's velocity.
            // Distance emitters birth along the move instead.
            public float Inherit;
            public int DistanceTicks=-1;
            // See ParticleBatch.Period: births repeat after this many ticks.
            public int Period;
            public (float step,float min,float max,float threshold) Spacing;
            public int LocalPosChannel=-1, LocalVecChannel=-1;
            // Per particle (slot): the last LocalPos and LocalVec written.
            public Vector4[] LocalPos, LocalVec;
            public ParticleBatch.Mote[] Pool;
            // Shared draw slots (TrinityParticles.ShareSlots): every birth of
            // the stream by slot, then birth; Queue[QueueNext[i]] is slot i's
            // next particle, up to QueueEnd[i].
            public ParticleBatch.Mote[] Queue;
            public int[] QueueNext, QueueEnd;
            // A new particle in a shared slot rewrites the slot's
            // per-particle attributes: (channel, one slot's values, fill them).
            public readonly List<(int channel,Vector4[] values,Action<ParticleBatch.Mote,Vector4[],int> fill)> SlotAttributes=new();
            Vector3 lastOrigin;
            int lastAge=-1, lastBirthAge=-1;
            float carry;
            int ring;
            public readonly Vector4[] Values=new Vector4[16];

            // Each slot's path so far: positions through fieldDone (-1 before
            // its birth), and the curl state to go on from there. A path grows
            // with the tick, so a burst of births does not integrate whole
            // lives at once. One buffer holds every slot's path, made when the
            // program binds (PrepareFieldPaths): a burst then allocates nothing
            // mid-move (851's ring dust: 16000 paths in one tick, and the
            // collection that followed took 25 ms).
            Vector3[] fieldBuffer;
            int fieldStride;
            int[] fieldDone;
            Contacts[] contacts;
            TrinityParticles.FloorFrame floor;
            (float x,float y,float z)[] fieldCurled;
            public void PrepareContacts(int count)=>contacts=new Contacts[count];
            public void PrepareFieldPaths()
            {
                if (fieldBuffer!=null || Seeds==null) return;
                int longest=0;
                foreach (var seed in Seeds) longest=Math.Max(longest,seed.Life);
                if (Pool!=null) foreach (var seed in Pool) longest=Math.Max(longest,seed.Life);
                if (Queue!=null) foreach (var seed in Queue) longest=Math.Max(longest,seed.Life);
                fieldBuffer=new Vector3[TrinityParticles.FieldCapacity(Seeds.Length,longest)];
                fieldStride=longest+1;
                fieldDone=new int[Seeds.Length];
                Array.Fill(fieldDone,-1);
                fieldCurled=new (float x,float y,float z)[Seeds.Length];
            }


            // Violet integrates the velocity first, then applies the
            // CPU fields to the position, once per frame from birth. The
            // fields work in the bank's axes; seeds outside the actor frame
            // carry a mirrored X. FCLN changes the velocity instead, so its
            // part moves the particle from the next update on and slows
            // with the drag like the rest of the velocity.
            public CurlTable Curl;
            Span<Vector3> FieldPath(int index,TrinityParticles.Emitter source,Vector3 gravity,float size,int through,System.Numerics.Vector3 force)
            {
                PrepareFieldPaths();
                var seed=Seeds[index];
                if (seed.Life<0 || seed.Life>=fieldStride) throw new InvalidDataException("Particle life beyond its field path");
                var path=fieldBuffer.AsSpan(index*fieldStride,seed.Life+1);
                if (fieldDone[index]<0)
                {
                    path[0]=seed.Position;
                    fieldDone[index]=0;
                    fieldCurled[index]=default;
                }
                through=Math.Min(through,path.Length-1);
                if (fieldDone[index]>=through || contacts!=null && contacts[index].End!=0) return path;
                float mirror=ActorSpace ? 1 : -1;
                var offset=source.Converge?.RelativeToEmitter==true
                    ? (targetBirths==null ? targetFrame : targetBirths[index]).Offset(targetOrigin,mirror) : default;
                fieldCurled[index]=FieldSteps(seed,source,gravity,size,mirror,Curl,path,fieldDone[index],through,fieldCurled[index],
                    GravityPaths,index,force,offset,contacts,
                    contacts!=null && !source.ChildUsesParentBasis ? contacts[index].Birth : floor);
                fieldDone[index]=through;
                return path;
            }

            // As in Z-A and Violet,
            // compose the mount, parent and local rotations independently of
            // emitter scale. Normalizing the final matrix loses that property
            // when an emitter rotates underneath a nonuniform mount.
            Matrix4x4 DirectionBasis(Transform node,int age,float size,TrinityParticles.Emitter source)
            {
                var mount=node.parent ? node.parent.localToWorldMatrix : Matrix4x4.identity;
                for (int i=0;i<3;i++)
                {
                    var axis=mount.GetColumn(i);
                    var unit=TrinityParticles.DirectionColumn(axis.x,axis.y,axis.z);
                    mount.SetColumn(i,new Vector4(unit.x,unit.y,unit.z,0));
                }
                // Galar's centimetre conversion is part of the Unity mount.
                // Removing scale from its axes leaves offsets in centimetres.
                Vector3 local=node.localPosition*PositionUnit;
                if (Parent!=null)
                {
                    // Mega uses a shared stage, with a scene offset applied at
                    // draw time. The parent's rotation must not rotate it.
                    if (!MoveEmitter)
                    {
                        var t=source.Translation;
                        var translation=new Vector3(-t.x,t.y,t.z)*size;
                        mount*=Matrix4x4.Translate(local-translation);
                        local=translation;
                    }
                    // Child and parent draws are siblings in the Unity scene.
                    // Parent follow type 1 bypasses the parent's basis entirely.
                    if (!Parent.ChildUsesParentBasis) mount=Matrix4x4.identity;
                    else
                    {
                        int tick=age+Parent.Start;
                        var p=MoveEmitter ? Parent.TranslationAt(tick) : Parent.Translation;
                        var r=MoveEmitter ? Parent.RotationDegreesAt(tick) : Parent.EmitterRotation;
                        float degrees=MoveEmitter ? 1f : Mathf.Rad2Deg;
                        var rotation=EmitterRotation(r.x*degrees,r.y*degrees,r.z*degrees,MoveEmitter);
                        mount*=Matrix4x4.TRS(new Vector3(-p.x,p.y,p.z)*(size*PositionUnit),rotation,Vector3.one);
                    }
                }
                return mount*Matrix4x4.TRS(local,node.localRotation,Vector3.one);
            }

            public void Sample(Transform node,int age,float size,TrinityParticles.Emitter source)
            {
                if (AnimateEmitter)
                {
                    int frame=age+source.Start;
                    // Draw has already applied the static displacement and
                    // the scene's offset. Replace just the former, before
                    // the shader captures the birth transform for this tick.
                    var p=source.TranslationAt(frame);
                    var origin=source.Translation;
                    node.localPosition+=new Vector3(origin.x-p.x,p.y-origin.y,p.z-origin.z)*size;
                    var r=source.RotationDegreesAt(frame);
                    node.localRotation=EmitterRotation(r.x,r.y,r.z,true);
                    var axes=source.ScaleAt(frame);
                    node.localScale=new Vector3(axes.x,axes.y,axes.z);
                }
                for (int i=0;i<2;i++)
                {
                    var color=source.Multiplier(i,age+source.Start);
                    Values[i]=new Vector4(color.r,color.g,color.b,color.a);
                }
                Values[2]=new Vector4(age,0,0,StretchTicks);
                // The vertex programs normalize the emitter basis before
                // rotating geometry. Pass the timeline scale separately.
                // Violet writes row 3 yzw as the fade level times the
                // emitter set's scale: the emitter's own
                // scale (EAES) sits only in the matrix rows below and
                // moves birth points, not sprite size. So the node's own
                // scale stays out of it (with it, Court Change's streaks and
                // 748's splash rings filled the screen).
                var scale=(node.parent ? node.parent.lossyScale : Vector3.one)*size;
                // The level rises from the emitter's creation, through its start delay (it grows on
                // every update, and the delay counts only for births): 26 of 120 ticks, not 6, for the light behind
                // the Terastal crystal six ticks after its first particle.
                int FadeInAge(TrinityParticles.Emitter emitter)=>age+1+(FadeFromCreation ? emitter.Start : 0);
                float fade=FadeAt(age,source), fadeIn=source.FadeInLevel(FadeInAge(source));
                float alpha=(source.FadesAlpha ? fade : 1)*(source.FadesInAlpha ? fadeIn : 1);
                if (Parent!=null && source.FollowsParentFade)
                    alpha*=(Parent.FadesInAlpha ? Parent.FadeInLevel(FadeInAge(Parent)) : 1)*(Parent.FadesAlpha ? FadeAt(age,Parent) : 1);
                scale*=(source.FadesScale ? fade : 1)*(source.FadesInScale ? fadeIn : 1);
                Values[3]=new Vector4(alpha,scale.x,scale.y,scale.z);
                var matrix=node.localToWorldMatrix;
                if (ParentFrame && Parent!=null && Parent.ChildUsesParentBasis)
                {
                    // A child renderer is a sibling in Unity. Shield multiplies
                    // the parent's full affine basis into both the live rows
                    // and the rows captured at birth.
                    // Without it Stuff Cheeks' trail goes up in world space.
                    // Violet ends the same way: the child's frame is
                    // the parent's frame times its own local rows (Psyblade's
                    // slash sits under an emitter turned half round).
                    var (p,q,a)=Parent.ParentPose(age,size);
                    var parent=Matrix4x4.TRS(new Vector3(p.X,p.Y,p.Z),new Quaternion(q.X,q.Y,q.Z,q.W),new Vector3(a.X,a.Y,a.Z));
                    matrix=node.parent.localToWorldMatrix*parent*Matrix4x4.TRS(node.localPosition,node.localRotation,node.localScale);
                }
                var direction=DirectionBasis(node,age,size,source);
                if (ActorSpace)
                {
                    var origin=matrix.GetColumn(3);
                    // Apply the actor frame to directions only. The timeline
                    // has already positioned the emitter at its world anchor.
                    matrix=ActorBasis*matrix;
                    matrix.SetColumn(3,origin);
                    var center=direction.GetColumn(3);
                    direction=ActorBasis*direction;
                    direction.SetColumn(3,center);
                }
                // The emitter's move since the last tick, in the axes the
                // shader applies to birth offsets and velocities.
                Vector3 here=matrix.GetColumn(3);
                var linear=matrix;
                linear.SetColumn(3,new Vector4(0,0,0,1));
                var toLocal=linear.inverse;
                Vector3 step=Vector3.zero;
                if (lastAge>=0 && age>lastAge) step=toLocal.MultiplyVector(here-lastOrigin)/(size*(age-lastAge));
                bool advanced=age!=lastAge;
                var previousOrigin=lastAge>=0 ? lastOrigin : here;
                lastOrigin=here;
                lastAge=age;
                // Detached particles use the transform at emission. The
                // trainer and battle mounts are positioned after mesh import.
                var force=GravityPaths!=null ? ProjectGravity(source,source.ChildUsesParentBasis ? direction : matrix) : default;
                static System.Numerics.Vector3 Point(Vector3 v) => new(v.x,v.y,v.z);
                TrinityParticles.TargetFrame FrameAt(Vector3 at) =>
                    new(Point(matrix.GetColumn(0)),Point(matrix.GetColumn(1)),Point(matrix.GetColumn(2)),Point(at));
                if (source.Converge?.RelativeToEmitter==true)
                {
                    targetOrigin=Point(direction.GetColumn(3));
                    if (source.ChildUsesParentBasis) targetFrame=FrameAt(here);
                    else targetBirths??=new TrinityParticles.TargetFrame[Seeds.Length];
                }
                if (source.Collision?.World==true)
                    floor=new TrinityParticles.FloorFrame(Point(matrix.GetColumn(0)),Point(matrix.GetColumn(1)),
                        Point(matrix.GetColumn(2)),here.y);
                bool attributes=false;
                if (DistanceTicks>=0)
                {
                    nextBirth=Seeds.Length;
                    // This runs once a tick. Replay skipped ticks
                    // on equal parts of the move.
                    int gap=age>lastBirthAge && lastBirthAge>=0 ? age-lastBirthAge : 1;
                    for (int tick=1;advanced && tick<=gap;tick++)
                    {
                        int born=age-gap+tick;
                        if (born<0 || born>=DistanceTicks) continue;
                        var from=Vector3.Lerp(previousOrigin,here,(tick-1)/(float)gap);
                        var to=Vector3.Lerp(previousOrigin,here,tick/(float)gap);
                        var births=TrinityParticles.DistanceBirths(step.magnitude,carry,Spacing);
                        carry=births.carry;
                        foreach (float fraction in births.fractions)
                        {
                            int slot=-1;
                            for (int k=0;k<Seeds.Length && slot<0;k++)
                            {
                                int j=(ring+k)%Seeds.Length;
                                if (Seeds[j].Start==ParticleBatch.Unborn || born-Seeds[j].Start>Seeds[j].Life) slot=j;
                            }
                            if (slot<0) break;
                            ring=(slot+1)%Seeds.Length;
                            var point=Vector3.Lerp(to,from,fraction);
                            // A reused slot starts again from its sampled values.
                            Seeds[slot]=Pool[slot];
                            Seeds[slot].Start=born;
                            Seeds[slot].Velocity+=step*Inherit;
                            if (BirthRows.Count==0)
                                Seeds[slot].Position+=toLocal.MultiplyVector(point-here)/size;
                            Born(slot,slot+1,point);
                        }
                    }
                    if (advanced) lastBirthAge=age;
                }
                else
                {
                    int first=nextBirth;
                    while (nextBirth<Seeds.Length && Seeds[nextBirth].Start<=age)
                        nextBirth++;
                    if (Inherit!=0 && advanced)
                        for (int i=first;i<nextBirth;i++) Seeds[i].Velocity+=step*Inherit;
                    if (first!=nextBirth) Born(first,nextBirth,here);
                    // A repeated period births each slot again from its
                    // sampled values; the period outlasts every life.
                    for (int i=0;Period>0 && advanced && i<Seeds.Length;i++)
                    {
                        int origin=Pool[i].Start;
                        if (age<origin) continue;
                        int born=origin+(age-origin)/Period*Period;
                        if (born==Seeds[i].Start) continue;
                        Seeds[i]=Pool[i];
                        Seeds[i].Start=born;
                        if (Inherit!=0) Seeds[i].Velocity+=step*Inherit;
                        Born(i,i+1,here);
                    }
                    // A shared slot takes its next particle once that is born;
                    // the one before it has died by then.
                    for (int i=0;Queue!=null && advanced && i<nextBirth;i++)
                    {
                        int k=QueueNext[i];
                        if (k>=QueueEnd[i] || Queue[k].Start>age) continue;
                        while (k+1<QueueEnd[i] && Queue[k+1].Start<=age) k++;
                        QueueNext[i]=k+1;
                        Seeds[i]=Queue[k];
                        if (Inherit!=0) Seeds[i].Velocity+=step*Inherit;
                        foreach (var (channel,values,fill) in SlotAttributes)
                        {
                            fill(Seeds[i],values,0);
                            Streams.Copy(channel,values,0,i*Stride,Stride);
                        }
                        if (LocalPos!=null && !source.InfiniteLife) LocalPos[i].w=Seeds[i].Life;
                        Born(i,i+1,here);
                    }
                }
                void Born(int from,int to,Vector3 at)
                {
                    if (GravityPaths!=null) for (int i=from;i<to;i++) GravityPaths[i].Born(force);
                    if (fieldDone!=null) for (int i=from;i<to;i++) fieldDone[i]=-1;
                    if (contacts!=null)
                        Array.Fill(contacts,new Contacts { Birth=floor },from,to-from);
                    if (targetBirths!=null) Array.Fill(targetBirths,FrameAt(at),from,to-from);
                    foreach (var (channel,row) in BirthRows)
                    {
                        var values=rows[row] ??= new Vector4[Seeds.Length];
                        // The shader transforms birth offsets and travel with
                        // this basis. Values[3] scales the quad separately.
                        var basis=matrix.GetRow(row);
                        basis.x*=size; basis.y*=size; basis.z*=size;
                        basis.w=at[row];
                        // A slot born again under the same basis keeps it.
                        for (int i=from;i<to;i++)
                        {
                            if (values[i].Equals(basis)) continue;
                            values[i]=basis;
                            Streams.Fill(channel,basis,i*Stride,Stride);
                        }
                    }
                    if (LocalPos==null && LocalVec==null) return;
                    for (int i=from;i<to;i++)
                    {
                        var seed=Seeds[i];
                        if (LocalPos!=null)
                        {
                            var local=LocalPos[i]=new Vector4(seed.Position.x,seed.Position.y,seed.Position.z,LocalPos[i].w);
                            if (LocalPosChannel!=PositionChannel) Streams.Fill(LocalPosChannel,local,i*Stride,Stride);
                        }
                        if (LocalVec!=null)
                        {
                            var travel=LocalVec[i]=new Vector4(seed.Velocity.x,seed.Velocity.y,seed.Velocity.z,seed.Start);
                            Streams.Fill(LocalVecChannel,travel,i*Stride,Stride);
                        }
                    }
                    attributes=true;
                }
                // Positions follow the tick: a repeated tick (a frame faster
                // than the update rate) keeps them.
                if (PositionChannel>=0 && (advanced || attributes))
                {
                    // The streak shader orients geometry from local displacement.
                    // Position and velocity carry lifetime and birth in w.
                    var gravity=ParticleAcceleration(source);
                    int lowest=int.MaxValue, highest=-1;
                    for (int i=0;i<nextBirth;i++)
                    {
                        var seed=Seeds[i];
                        int tick=age-seed.Start;
                        if (tick<0 || tick>seed.Life) continue;
                        tick=source.Updates(tick,seed.Life);
                        lowest=Math.Min(lowest,i); highest=i;
                        Vector4 position,delta;
                        if (source.HostField)
                        {
                            var path=FieldPath(i,source,gravity,size,tick,force);
                            if (contacts!=null && contacts[i].End>0) tick=Math.Min(tick,contacts[i].End);
                            position=path[tick];
                            delta=tick>0 ? path[tick]-path[tick-1] : seed.Velocity*seed.Dynamics;
                        }
                        else
                        {
                            var t=source.TravelAt(tick);
                            int birthFrame=source.Start+seed.Start;
                            Vector3 fall,fallen;
                            if (GravityPaths!=null)
                            {
                                ref var path=ref GravityPaths[i];
                                path.Advance(tick,source.Drag,!source.ChildUsesParentBasis,force,
                                    source.KeyedGravity ? source : null,birthFrame);
                                var p=path.Displacement;
                                var d=path.Step;
                                fall=new Vector3(p.X,p.Y,p.Z);
                                fallen=new Vector3(d.X,d.Y,d.Z);
                            }
                            else
                            {
                                fall=Fall(source,gravity,birthFrame,tick);
                                fallen=source.KeyedGravity ? fall-Fall(source,gravity,birthFrame,tick-1) : gravity*t.deltaGravity;
                            }
                            position=seed.Position+(seed.Velocity*t.velocity+fall)*seed.Dynamics;
                            delta=(seed.Velocity*t.deltaVelocity+fallen)*seed.Dynamics;
                            // The vertex program moves the others itself: only their parent's ride is added here.
                            if (seed.Host!=null && Differences==null && !source.CpuMotion && !source.HasRandomField) position=seed.Position;
                        }
                        position+=(Vector4)seed.Ride(age-seed.Start);
                        position.w=contacts!=null && contacts[i].End>0 ? source.SampleAge(contacts[i].End) : seed.Life;
                        Array.Fill(Positions,position,i*Stride,Stride);
                        // The programs turn a streak along its last step and add a millionth to the step's third axis
                        // against a zero length. Shield's steps are centimetres: in metres that millionth is as long as the
                        // smallest authored step (a ten-thousandth, only there to give a beam its direction) and turns it.
                        if (Differences!=null) Array.Fill(Differences,delta/PositionUnit,i*Stride,Stride);
                    }
                    if (highest>=lowest)
                    {
                        Streams.Moved(PositionChannel,lowest*Stride,(highest+1)*Stride);
                        if (Differences!=null) Streams.Moved(DifferenceChannel,lowest*Stride,(highest+1)*Stride);
                    }
                }
                Streams?.Flush();
                // Z-A, Violet, Shield
                // and Legends Arceus upload different bases here.
                // Reusing the scaled rows cancels a pitched beam's length.
                TrinityParticles.EmitterBases(Values,matrix.GetRow(0),matrix.GetRow(1),matrix.GetRow(2),
                    direction.GetRow(0),direction.GetRow(1),direction.GetRow(2),new Vector4(0,0,0,1));
                if (Stripe!=null)
                {
                    // A ribbon reads old points in reverse order. Advance each
                    // particle once, then use the recorded path for the history.
                    if (fieldBuffer!=null)
                        for (int i=0;i<nextBirth;i++)
                            FieldPath(i,source,ParticleAcceleration(source),size,source.Updates(age-Seeds[i].Start,Seeds[i].Life),force);
                    Stripe.Sample(Geometry,Seeds,age,matrix,scale.x,PositionUnit,fieldBuffer,fieldStride);
                }
                Emitter.SetData(Values);
            }
        }

        // Emitter angles apply X, then Y, then Z (TrinityParticles.EulerXyz).
        static Quaternion EmitterRotation(float x,float y,float z,bool mirrorX)
        {
            var q=TrinityParticles.EulerXyz(x,y,z,mirrorX);
            return new Quaternion(q.x,q.y,q.z,q.w);
        }

        /// <summary>The texture an emitter samples at a slot, made on first use and shared through images (keyed by texture
        /// and address modes); made says whether this call made it. A deferred move bank makes its textures as steps of
        /// their own before the emitter binds (PcMovePlayback.MoveBankSteps), so no binding step also carries them.</summary>
        Texture2D EmitterImage(TrinityParticles.Emitter source,int slot,Dictionary<ulong,TrinityTexture> textures,TrinityParticles bank,
            Dictionary<(ulong,int,int,bool),Texture2D> images,out bool made)
        {
            made=false;
            ulong id=source.Texture(slot);
            if (!textures.TryGetValue(id,out var image)) throw new InvalidDataException("Missing texture for "+source.Name);
            var (u,v,point)=source.Sampler(slot);
            if (images.TryGetValue((id,u,v,point),out var texture)) return texture;
            bool encoded=bank.SrgbTextures.Contains(id);
            var format=(encoded || image.Signed) && SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf)
                ? TextureFormat.RGBAHalf : TextureFormat.RGBA32;
            texture=Own(new Texture2D(image.Width,image.Height,format,image.MipCount,true));
            // Violet maps the two axes independently
            // through the same table.
            texture.filterMode=point ? FilterMode.Point : image.MipCount>1 ? FilterMode.Trilinear : FilterMode.Bilinear;
            TextureWrapMode Wrap(int mode) => mode switch {
                0=>TextureWrapMode.Mirror, 1=>TextureWrapMode.Repeat, 2=>TextureWrapMode.Clamp, 3=>TextureWrapMode.MirrorOnce,
                _=>throw new InvalidDataException("Invalid particle sampler address mode")
            };
            texture.wrapModeU=Wrap(u);
            texture.wrapModeV=Wrap(v);
            for (int mip=0;mip<image.MipCount;mip++)
            {
                var rgba=image.Mip(mip);
                if (format==TextureFormat.RGBAHalf)
                {
                    // (written in a kept array, then copied in one block: a NativeArray written element by element took twice as long)
                    var halves=Scratch(ref scratchHalves,rgba.Length,KeepBytes/2);
                    HalfSamples(rgba,bank.Components[id],halves,image.Signed);
                    Unity.Collections.NativeArray<ushort>.Copy(halves,0,texture.GetPixelData<ushort>(mip),0,rgba.Length);
                }
                else if (encoded)
                {
                    var linear=TrinityParticles.LinearSamples(rgba,bank.Components[id]);
                    var pixels=new Color[linear.Length/4];
                    for (int i=0,j=0;i<pixels.Length;i++,j+=4)
                        pixels[i]=new Color(linear[j],linear[j+1],linear[j+2],linear[j+3]);
                    texture.SetPixels(pixels,mip);
                }
                else if (bank.Components[id]==0x05040302) texture.SetPixelData(rgba,mip);
                else
                {
                    var bytes=Scratch(ref scratchBytes,rgba.Length,KeepBytes);
                    SwizzleInto(rgba,bank.Components[id],bytes);
                    Unity.Collections.NativeArray<byte>.Copy(bytes,0,texture.GetPixelData<byte>(mip),0,rgba.Length);
                }
            }
            texture.Apply(false,true);
            images.Add((id,u,v,point),texture);
            made=true;
            return texture;
        }

        // TrinityParticles.LinearSamples as half floats into result's first rgba.Length entries, for the RGBAHalf texture (a
        // 1024 x 1024 image went through float and Color arrays and SetPixels in ~18 ms, and allocated ~40 MB). The
        // tables hold the same decoded values: the colour channels' (sRGB) and alpha's (linear) for each byte.
        static ushort[] halfColour,halfAlpha,halfSigned;
        static void HalfSamples(byte[] rgba,int selectors,ushort[] result,bool signed)
        {
            if (signed) halfSigned??=Enumerable.Range(0,256).Select(i=>Mathf.FloatToHalf(TrinityTexture.SignedSample((byte)i))).ToArray();
            if (halfColour==null)
            {
                var ramp=new byte[1024];
                for (int i=0;i<1024;i++) ramp[i]=(byte)(i>>2);
                var linear=TrinityParticles.LinearSamples(ramp,0x05040302);
                halfAlpha=Enumerable.Range(0,256).Select(i=>Mathf.FloatToHalf(linear[i*4+3])).ToArray();
                halfColour=Enumerable.Range(0,256).Select(i=>Mathf.FloatToHalf(linear[i*4])).ToArray();
            }
            for (int channel=0;channel<4;channel++)
            {
                int source=(selectors>>(8*channel))&255;
                if (source>5) throw new InvalidDataException("Invalid particle texture component");
                if (source<2)
                {
                    ushort constant=Mathf.FloatToHalf(source);
                    for (int i=channel;i<rgba.Length;i+=4) result[i]=constant;
                    continue;
                }
                var table=signed ? halfSigned : source==5 ? halfAlpha : halfColour;
                int from=source==5 ? 3 : source-2;
                for (int i=0;i<rgba.Length;i+=4) result[i+channel]=table[rgba[i+from]];
            }
        }

        /// <summary>TrinityParticles.Swizzle into result's first rgba.Length bytes.</summary>
        static void SwizzleInto(byte[] rgba,int selectors,byte[] result)
        {
            for (int channel=0;channel<4;channel++)
            {
                int source=(selectors>>(8*channel))&255;
                if (source>5) throw new InvalidDataException("Invalid particle texture component");
                for (int i=0;i<rgba.Length;i+=4)
                    result[i+channel]=source<2 ? (byte)(source*255) : rgba[i+source-2];
            }
        }

        // One mesh channel from the first n rows (the bounds are set with the triangles, so the setters leave them).
        static void SetChannel(Mesh mesh,int channel,Vector4[] rows,int n)
        {
            const UnityEngine.Rendering.MeshUpdateFlags keepBounds=UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds;
            switch (channel)
            {
                case 0 or 1:
                    var points=Scratch(ref scratchPoints,n,KeepBytes/12);
                    for (int i=0;i<n;i++) points[i]=rows[i];
                    if (channel==0) mesh.SetVertices(points,0,n,keepBounds);
                    else mesh.SetNormals(points,0,n,keepBounds);
                    break;
                case 2: mesh.SetTangents(rows,0,n,keepBounds); break;
                case 3:
                    var colors=Scratch(ref scratchColors,n,KeepBytes/16);
                    for (int i=0;i<n;i++) colors[i]=rows[i];
                    mesh.SetColors(colors,0,n,keepBounds);
                    break;
                default: mesh.SetUVs(channel-4,rows,0,n,keepBounds); break;
            }
        }

        MeshProgram BindMesh(Effect effect,Shader shader,TrinityParticles.Shape shape,
            (TrinityParticles.ShaderStage vertex,TrinityParticles.ShaderStage fragment) program,
            Dictionary<ulong,TrinityTexture> textures,TrinityParticles bank,Dictionary<(ulong,int,int,bool),Texture2D> images,ParticleBatch batch)
        {
            foreach (int _ in BindMeshSteps(effect,shader,shape,program,textures,bank,images,batch)) { }
            return effect.Program;
        }

        /// <summary>BindMesh as binding steps (a deferred move bank, PcMovePlayback.MoveBankSteps): it yields after the
        /// material, after the particle slots, after each input's per-vertex values and each mesh channel, and before the
        /// triangles, so one big emitter no longer binds in a single step. effect.Program is set at the end.</summary>
        IEnumerable<int> BindMeshSteps(Effect effect,Shader shader,TrinityParticles.Shape shape,
            (TrinityParticles.ShaderStage vertex,TrinityParticles.ShaderStage fragment) program,
            Dictionary<ulong,TrinityTexture> textures,TrinityParticles bank,Dictionary<(ulong,int,int,bool),Texture2D> images,ParticleBatch batch)
        {
            var source=effect.Source;
            // Draw solid surfaces before their translucent skins, even across banks.
            var mat=Own(new Material(shader){renderQueue=TrinityTimeline.BankQueue(0,source.ShaderIndex,source.BlendEnabled)});
            // Mesh particle programs declare the instance rows; a stream drawn per vertex binds an empty set.
            bool instanceable=shader.passCount>0 &&
                shader.FindPassTagValue(0,new UnityEngine.Rendering.ShaderTagId(TrinityParticles.InstanceTag)).name=="1";
            if (instanceable)
            {
                instanceDummy??=new GraphicsBuffer(GraphicsBuffer.Target.Structured,1,16);
                mat.SetBuffer(TrinityParticles.InstanceBuffer,instanceDummy);
                mat.SetFloat(TrinityParticles.InstanceStride,0);
            }
            var rotation=source.EmitterRotation;
            var axes=source.EmitterScale;
            var node=effect.Renderer.transform;
            // SV's target frame mirrors X. Conjugate the local emitter
            // rotation as well as reflecting its offset and mesh vertices.
            node.localRotation=EmitterRotation(rotation.x*Mathf.Rad2Deg,rotation.y*Mathf.Rad2Deg,rotation.z*Mathf.Rad2Deg,moveTrack!=null);
            node.localScale=new Vector3(axes.x,axes.y,axes.z);
            var birth=Matrix4x4.Rotate(node.rotation);
            var data=new MeshProgram {
                MoveEmitter=moveTrack!=null,
                ParentFrame=galarUnits || violetMove,
                FadeFromCreation=violetMove,
                PositionUnit=TrinityParticles.MoveUnit(galarUnits),
                // Emitter keys (EAET / EAER / EAES), evaluated as Violet
                // does: linear in the emitter frame, the key replaces the value.
                AnimateEmitter=moveTrack!=null && source.AnimatedTransform
            };
            void Bind(string name,ComputeBuffer buffer) => mat.SetConstantBuffer(name,buffer,0,buffer.count*buffer.stride);
            void Upload(string name,int bytes,byte[] raw)
            {
                if (raw==null || raw.Length>bytes) throw new InvalidDataException("Invalid particle data for "+name);
                var buffer=AllocateBlock(bytes);
                var words=new uint[bytes/4];
                Buffer.BlockCopy(raw,0,words,0,raw.Length);
                buffer.SetData(words);
                Bind(name,buffer);
            }
            foreach (string key in program.vertex.Buffers.Keys.Union(program.fragment.Buffers.Keys))
            {
                switch (key)
                {
                    case "sysViewUniformBlock":
                        Bind(key,viewBuffer??=AllocateBlock(512));
                        break;
                    case "sysEmitterPluginUniformBlock":
                        if (source.CameraBox!=null)
                        {
                            Bind(key,data.BoxBuffer=AllocateBlock(192));
                            data.BoxRows=new Vector4[12];
                        }
                        else data.Stripe=new StripeStream(AllocateBlock,effect.Renderer,mat,source,program.vertex.ExplicitStripeDirection,galarUnits);
                        break;
                    case "sysEmitterStaticUniformBlock":
                        var uniforms=source.MoveUniforms(moveTrack!=null && galarUnits,program.vertex.Inputs.ContainsKey("sysLocalDiffAttr"));
                        if (moveTrack!=null && TrinityParticles.MirrorsSpin(source.Orientation))
                            TrinityParticles.Emitter.MirrorSpin(uniforms);
                        if (moveTrack!=null && program.fragment.Samplers.ContainsKey("sysFrameBufferTexture"))
                            TrinityParticles.Emitter.SetRefractionExtent(uniforms,battleCamera.pixelWidth,battleCamera.pixelHeight);
                        Upload(key,0x750,uniforms);
                        break;
                    case "sysEmitterDynamicUniformBlock":
                        data.Emitter=AllocateBlock(256);
                        Bind(key,data.Emitter);
                        break;
                    case "sysCustomShaderReservedUniformBlockParam": Upload(key,512,source.Custom); break;
                    case "sysCustomShaderUniformBlock0":
                        Bind(key,lightBuffer??=AllocateBlock(512));
                        break;
                    case "sysCustomShaderUniformBlock1":
                        if (screenBuffer==null)
                        {
                            screenBuffer=AllocateBlock(512);
                            var screen=new Vector4[32];
                            screen[1]=Vector4.one;
                            screenBuffer.SetData(screen);
                        }
                        Bind(key,screenBuffer);
                        break;
                    case "sysCustomShaderUniformBlock2":
                        var game=AllocateBlock(16);
                        game.SetData(new[]{new Vector4(1,0,0,0)});
                        Bind(key,game);
                        break;
                    default: throw new InvalidDataException("Missing particle parameter "+key);
                }
            }
            // Fragment programs without constants have no block to bind.
            // Unity rejects zero-sized buffers before the first draw.
            if (program.fragment.Constants.Length!=0)
                Upload("VfxConstants",program.fragment.Constants.Length,program.fragment.Constants);
            foreach (var slot in program.fragment.Samplers)
            {
                if (slot.Value>=3) continue;
                ulong id=source.Texture(slot.Value);
                // An unused sampler is explicitly marked with an all-ones
                // handle. Leave its default binding intact.
                if (id==ulong.MaxValue) continue;
                mat.SetTexture(slot.Key,EmitterImage(source,slot.Value,textures,bank,images,out _));
            }
            // Share the volume sampler with the sprite path, then let the
            // source program evaluate each particle's flight and curves.
            yield return 0;
            var seeds=batch.Seeds;
            bool hasFields=source.PositionFirst && (source.WorldGravity || source.HostField) && seeds.Length!=0;
            int copies=seeds.Length;
            shape=bank.DrawShape(shape,program.vertex.Inputs);
            shape?.RequireAttributes(program.vertex.Inputs);
            int count=shape==null ? 4 : shape.Positions.Count/3;
            data.Lifetime=seeds.Max(m=>checked(m.Start+m.Life));
            // A stream too big for one mesh, or a big one mostly dead at any
            // time, draws from slots shared by particles whose lives do not
            // overlap (as Violet's pool does).
            // A big mesh stream draws one mesh copy instanced, its per-particle inputs as rows (Violet draws its
            // mesh particles instanced from its pool too).
            var instanceInputs=instanceable && shape!=null && data.Stripe==null ? program.vertex.InstanceInputs : Array.Empty<int>();
            int[] slotOf=null;
            int slots=copies;
            bool needsPool=copies>TrinityParticles.ChildSlots && batch.Parent!=null;
            if (needsPool || ((long)copies*count>SharedSlotVertices && data.Stripe==null && batch.DistanceTicks<0 && batch.Period==0))
            {
                slotOf=TrinityParticles.ShareSlots(seeds.Select(m=>(m.Start,m.Life)).ToArray(),out slots,needsPool ? TrinityParticles.ChildSlots : int.MaxValue);
                bool rewritable=program.vertex.Inputs.Where(p=>p.Key is "sysScaleAttr" or "sysRandomAttr" or "sysColor0Attr" or "sysColor1Attr")
                    .All(p=>p.Value<0 || program.vertex.Channel(p.Value)>=2);
                if (needsPool && !rewritable && instanceInputs.Length==0)
                    throw new InvalidDataException("Particle program cannot refresh shared slot attributes");
                if (!needsPool && (long)copies*count<=MaxVertices && (slots*4L>copies*3L || !rewritable && instanceInputs.Length==0)) slotOf=null;
            }
            if (hasFields)
            {
                int longest=seeds.Max(m=>m.Life);
                if (needsPool) TrinityParticles.QueueFieldCapacity(copies,slots,longest);
                else TrinityParticles.FieldCapacity(copies,longest);
            }
            if (slotOf!=null)
            {
                var order=Enumerable.Range(0,seeds.Length).OrderBy(i=>slotOf[i]).ThenBy(i=>seeds[i].Start).ToArray();
                data.Queue=order.Select(i=>seeds[i]).ToArray();
                data.QueueNext=new int[slots];
                data.QueueEnd=new int[slots];
                var first=new ParticleBatch.Mote[slots];
                for (int k=order.Length-1;k>=0;k--)
                {
                    int slot=slotOf[order[k]];
                    if (data.QueueEnd[slot]==0) data.QueueEnd[slot]=k+1;
                    data.QueueNext[slot]=k+1;
                    first[slot]=data.Queue[k];
                }
                seeds=first;
                copies=slots;
            }
            bool instanced=instanceInputs.Length!=0 && (data.Queue!=null || (long)copies*count>SharedSlotVertices);
            if (!instanced && (long)copies*count>(data.Queue!=null ? MaxSharedVertices : MaxVertices))
                throw new InvalidDataException($"Excess particle vertices: {source.Name}, {copies} particles of {count} vertices ({shape?.Name ?? "quad"})"+
                    (data.Queue!=null ? " alive at once" : ""));
            // Per-vertex run-time arrays: one entry per particle when instanced.
            int total=instanced ? copies : count*copies;
            yield return 0;
            var mesh=Own(new Mesh { name=shape?.Name ?? source.Name });
            data.Geometry=mesh;
            if (source.Collision!=null) data.PrepareContacts(copies);
            data.Parent=batch.Parent;
            if (data.Stripe!=null)
            {
                data.Seeds=seeds;
                if (source.PositionFirst && (source.WorldGravity || source.HostField))
                {
                    if (source.WorldGravity) data.GravityPaths=new TrinityParticles.GravityPath[seeds.Length];
                    data.PrepareFieldPaths();
                    if (source.Curl!=null) data.Curl=CurlNoise();
                }
                data.Lifetime=checked(data.Lifetime+source.Stripe.History*(galarUnits ? 2 : 1));
                mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.MarkDynamic();
                effect.Renderer.GetComponent<MeshFilter>().sharedMesh=mesh;
                effect.Material=mat;
                effect.Program=data;
                yield break;
            }
            data.Stride=instanced ? 1 : count;
            if (source.Curl!=null) data.Curl=CurlNoise();
            bool directionInput=program.vertex.Inputs.ContainsKey("sysLocalDiffAttr");
            data.StretchTicks=TrinityParticles.Emitter.StretchTicks(galarUnits,directionInput,source.Stretch);
            // CPU emitters draw the position the runtime moved
            // them to, so they take it from the per-tick loop as the fields do;
            // a birth position alone would leave them where they were born.
            if (directionInput || (moveTrack!=null && source.HasRandomField || source.HostField || source.CpuMotion || seeds.Any(m=>m.Host!=null)) &&
                program.vertex.Inputs.ContainsKey("sysLocalPosAttr"))
            {
                (data.PositionChannel,data.DifferenceChannel)=program.vertex.MotionChannels(!directionInput);
                mesh.MarkDynamic();
                data.Positions=new Vector4[total];
                if (source.PositionFirst && source.WorldGravity)
                    data.GravityPaths=new TrinityParticles.GravityPath[copies];
                if (directionInput) data.Differences=new Vector4[total];
            }
            if ((instanced ? count : total)>65535) mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            if (shape==null) mesh.vertices=new Vector3[total];
            // Mesh emitters aligned to the actor use the rig's handedness.
            // Reflect the authored local X axis and preserve the front face.
            // One that faces the camera never meets that frame: its X runs to
            // the right of the picture in both. Reflected, the light behind a
            // Terastal crystal showed Violet's rays the wrong way round.
            bool reflect=shape!=null && !(violetMove && moveTrack!=null && !TrinityParticles.MirrorsSpin(source.Orientation)) && (moveTrack!=null ||
                sequence!=null && sequence.Placements.TryGetValue(effect.Attachment,out var mount) && mount.FaceActor);
            // Only the staged shot needs an actor frame. Short effects
            // already follow the field attachment and orient to the camera.
            data.ActorSpace=effect.Attachment is "charge_shell01" or "charge_impact01";
            if (data.ActorSpace)
            {
                data.ActorBasis=Matrix4x4.TRS(Vector3.zero,Quaternion.LookRotation(direction),new Vector3(-1,1,1));
                // ParticleBatch already mirrors CPU samples. Restore their
                // local coordinates before the shared basis reflects them.
                // Keep motion samples and the initial upload in the same space.
                seeds=(ParticleBatch.Mote[])seeds.Clone();
                for (int i=0;i<seeds.Length;i++)
                {
                    seeds[i].Position.x=-seeds[i].Position.x;
                    seeds[i].Velocity.x=-seeds[i].Velocity.x;
                }
                for (int i=0;data.Queue!=null && i<data.Queue.Length;i++)
                {
                    data.Queue[i].Position.x=-data.Queue[i].Position.x;
                    data.Queue[i].Velocity.x=-data.Queue[i].Velocity.x;
                }
            }
            data.Inherit=batch.Root ? source.InheritVelocity : 0;
            data.DistanceTicks=batch.DistanceTicks;
            data.Period=batch.Period;
            data.Spacing=source.DistanceSpacing;
            bool runtimeBirths=data.Inherit!=0 || data.DistanceTicks>=0 || data.Period>0 || data.Queue!=null;
            // Run-time births change their own copy of the stream.
            if (runtimeBirths && seeds==batch.Seeds) seeds=(ParticleBatch.Mote[])seeds.Clone();
            // An unbounded window keeps the stream alive.
            if (data.DistanceTicks>=0)
                data.Lifetime=(int)Math.Min(int.MaxValue,(long)data.DistanceTicks+(seeds.Length==0 ? 0 : seeds.Max(m=>m.Life))+1);
            if (data.Period>0) data.Lifetime=int.MaxValue;
            data.Seeds=seeds;
            if (data.DistanceTicks>=0 || data.Period>0) data.Pool=(ParticleBatch.Mote[])seeds.Clone();
            // At move load, not at the first burst.
            if (source.HostField) data.PrepareFieldPaths();
            float sign=reflect ? -1 : 1;
            var init=source.InitialRotation;
            if (moveTrack!=null && TrinityParticles.MirrorsSpin(source.Orientation))
                init=(init.x,-init.y,-init.z);
            var staticScale=source.InitialScale;
            bool packed=program.vertex.PackedScale>=0;
            float Paint(int i)
            {
                int Byte(int k)=>Mathf.RoundToInt(Mathf.Clamp01(shape.Colors[i*4+k])*255);
                return Byte(0) | Byte(1)<<8 | Byte(2)<<16;
            }
            float Second(int i)=>i<shape.UV2.Count ? shape.UV2[i] : 0;
            // One particle's values of an input, from `at` on.
            void Fill(string key,ParticleBatch.Mote m,Vector4[] values,int at)
            {
                var scale=m.Sized ? (x:1f,y:1f,z:1f) : key=="sysScaleAttr" && moveTrack!=null
                    ? source.InitialScaleAt(m.Start) : staticScale;
                var pos=m.Position;
                var vel=m.Velocity;
                var tint=Vector4.one;
                if (key is "sysColor0Attr" or "sysColor1Attr")
                {
                    var rgb=source.TrailTint(m.Palette,key=="sysColor0Attr" ? 0 : 1);
                    tint=new Vector4(rgb.r,rgb.g,rgb.b,1);
                }
                // Values one particle shares across its vertices.
                Vector4? shared=key switch {
                    "sysEmtMat0Attr"=>birth.GetRow(0),
                    "sysEmtMat1Attr"=>birth.GetRow(1),
                    "sysEmtMat2Attr"=>birth.GetRow(2),
                    "sysLocalPosAttr"=>new Vector4(pos.x,pos.y,pos.z,source.InfiniteLife ? effect.Stop-effect.Start : m.Life),
                    "sysColor0Attr" or "sysColor1Attr"=>tint,
                    "sysLocalDiffAttr"=>Vector4.zero,
                    "sysLocalVecAttr"=>new Vector4(vel.x,vel.y,vel.z,m.Start),
                    "sysScaleAttr" when !packed=>new Vector4(scale.x*m.Scale.x,scale.y*m.Scale.y,scale.z*m.Scale.z,m.Dynamics),
                    "sysRandomAttr"=>m.Random,
                    "sysInitRotateAttr"=>new Vector4(init.x,init.y,init.z,0),
                    _=>null
                };
                if (shared is Vector4 one)
                {
                    Array.Fill(values,one,at,count);
                    return;
                }
                for (int i=0;i<count;i++)
                {
                    Vector4 value=key switch {
                        "sysPosAttr"=>new Vector4(sign*shape.Positions[i*3],shape.Positions[i*3+1],shape.Positions[i*3+2],1),
                        "sysNormalAttr"=>new Vector4(sign*shape.Normals[i*3],shape.Normals[i*3+1],shape.Normals[i*3+2],0),
                        "sysTexCoordAttr"=>new Vector4(shape.UV[2*i],shape.UV[2*i+1],packed ? Paint(i) : Second(2*i),packed ? 0 : Second(2*i+1)),
                        "sysVertexColor0Attr"=>new Vector4(shape.Colors[i*4],shape.Colors[i*4+1],shape.Colors[i*4+2],shape.Colors[i*4+3]),
                        "sysEmtMat0Attr"=>birth.GetRow(0),
                        "sysEmtMat1Attr"=>birth.GetRow(1),
                        "sysEmtMat2Attr"=>birth.GetRow(2),
                        "sysLocalPosAttr"=>new Vector4(pos.x,pos.y,pos.z,source.InfiniteLife ? effect.Stop-effect.Start : m.Life),
                        "sysColor0Attr" or "sysColor1Attr"=>tint,
                        "sysLocalDiffAttr"=>Vector4.zero,
                        "sysLocalVecAttr"=>new Vector4(vel.x,vel.y,vel.z,m.Start),
                        "sysScaleAttr"=>new Vector4(scale.x*m.Scale.x,scale.y*m.Scale.y,scale.z*m.Scale.z,packed ? shape.Colors[i*4+3] : m.Dynamics),
                        "sysRandomAttr"=>m.Random,
                        // The vertex program centers sysRandomAttr at 0.5 and
                        // applies the range in static row 113. Pre-rotating
                        // here doubles the spread and shifts the centre.
                        "sysInitRotateAttr"=>new Vector4(init.x,init.y,init.z,0),
                        _=>throw new InvalidDataException("Missing particle vertex input "+key)
                    };
                    values[at+i]=value;
                }
            }
            var inputs=program.vertex.Inputs.OrderBy(p=>p.Value).Where(p=>p.Value>=0 && !(packed && p.Value==3))
                .Select(p=>(key:p.Key,channel:program.vertex.Channel(p.Value))).ToArray();
            foreach (var (key,channel) in inputs)
            {
                // Run-time mirrors hold one value per particle (slot).
                if (runtimeBirths && key=="sysLocalPosAttr") { data.LocalPos=new Vector4[copies]; data.LocalPosChannel=channel; }
                if (runtimeBirths && key=="sysLocalVecAttr") { data.LocalVec=new Vector4[copies]; data.LocalVecChannel=channel; }
                if (data.Queue!=null && key is "sysScaleAttr" or "sysRandomAttr" or "sysColor0Attr" or "sysColor1Attr")
                {
                    if (channel<2 && !instanced) throw new InvalidDataException($"Shared particle slots cannot rewrite {key} of {source.Name}");
                    data.SlotAttributes.Add((channel,new Vector4[count],(m,values,at)=>Fill(key,m,values,at)));
                }
                int row=key switch { "sysEmtMat0Attr"=>0, "sysEmtMat1Attr"=>1, "sysEmtMat2Attr"=>2, _=>-1 };
                if ((channel==2 || channel>=4) && row>=0) data.BirthRows.Add((channel,row));
            }
            // Anything written after binding goes through vertex streams,
            // which upload only the changed vertices of the changed channels.
            bool streamed=runtimeBirths || data.PositionChannel>=0 || data.BirthRows.Count>0;
            if (instanced)
            {
                var rowChannels=instanceInputs.Select(l=>program.vertex.Channel(l)).ToArray();
                var motion=new List<(int,Vector4[])>();
                if (data.PositionChannel>=0) motion.Add((data.PositionChannel,data.Positions));
                if (data.Differences!=null) motion.Add((data.DifferenceChannel,data.Differences));
                var rows=new GraphicsBuffer(GraphicsBuffer.Target.Structured,checked(copies*rowChannels.Length),16);
                instanceBuffers.Add(rows);
                var streams=new InstanceStreams(rows,copies,rowChannels,motion);
                data.Streams=streams;
                data.Instances=copies;
                // The mesh: one copy of its own inputs, uploaded once.
                var shapeStreams=new VertexStreams(mesh,count,inputs.Where(p=>Array.IndexOf(rowChannels,p.channel)<0).Select(p=>p.channel),
                    Array.Empty<(int,Vector4[])>(),Array.Empty<int>(),keepStatic:true);
                var one=new Vector4[count];
                foreach (var (key,channel) in inputs)
                {
                    if (Array.IndexOf(rowChannels,channel)<0)
                    {
                        Fill(key,seeds[0],one,0);
                        shapeStreams.Copy(channel,one,0,0,count);
                        continue;
                    }
                    for (int copy=0;copy<copies;copy++)
                    {
                        Fill(key,seeds[copy],one,0);
                        if (channel==data.PositionChannel) data.Positions[copy]=one[0];
                        else if (channel==data.DifferenceChannel && data.Differences!=null) data.Differences[copy]=one[0];
                        else streams.Copy(channel,one,0,copy,1);
                        if (key=="sysLocalPosAttr" && data.LocalPos!=null) data.LocalPos[copy]=one[0];
                        if (key=="sysLocalVecAttr" && data.LocalVec!=null) data.LocalVec[copy]=one[0];
                    }
                    yield return 0;
                }
                shapeStreams.Upload();
                streams.Upload();
                instancedEffects.Add(effect);
                mat.SetBuffer(TrinityParticles.InstanceBuffer,rows);
                mat.SetFloat(TrinityParticles.InstanceStride,rowChannels.Length);
            }
            else if (streamed)
            {
                mesh.MarkDynamic();
                var motion=new List<(int,Vector4[])>();
                if (data.PositionChannel>=0) motion.Add((data.PositionChannel,data.Positions));
                if (data.Differences!=null) motion.Add((data.DifferenceChannel,data.Differences));
                var births=new HashSet<int>(data.BirthRows.Select(r=>r.channel).Concat(data.SlotAttributes.Select(a=>a.channel)));
                if (data.LocalPosChannel>=0 && data.LocalPosChannel!=data.PositionChannel) births.Add(data.LocalPosChannel);
                if (data.LocalVecChannel>=0) births.Add(data.LocalVecChannel);
                // Shared slots are the big streams: their static values are
                // not rewritten, so their CPU copy is dropped after upload.
                data.Streams=new VertexStreams(mesh,total,inputs.Select(p=>p.channel),motion,births,keepStatic:data.Queue==null);
                var one=new Vector4[count];
                foreach (var (key,channel) in inputs)
                {
                    for (int copy=0;copy<copies;copy++)
                    {
                        Fill(key,seeds[copy],one,0);
                        if (channel==data.PositionChannel) Array.Copy(one,0,data.Positions,copy*count,count);
                        else if (channel==data.DifferenceChannel && data.Differences!=null) Array.Copy(one,0,data.Differences,copy*count,count);
                        else data.Streams.Copy(channel,one,0,copy*count,count);
                        if (key=="sysLocalPosAttr" && data.LocalPos!=null) data.LocalPos[copy]=one[0];
                        if (key=="sysLocalVecAttr" && data.LocalVec!=null) data.LocalVec[copy]=one[0];
                    }
                    yield return 0;
                }
                data.Streams.Upload();
            }
            else
                foreach (var (key,channel) in inputs)
                {
                    // filled and set in the same step, so the shared scratch array is free again after it
                    var attrs=Scratch(ref scratchRows,total,KeepBytes/16);
                    for (int copy=0;copy<copies;copy++) Fill(key,seeds[copy],attrs,copy*count);
                    SetChannel(mesh,channel,attrs,total);
                    yield return 0;
                }
            yield return 0;
            // Changing the render target orientation also reverses winding.
            // Keep authored front/back culling, including the shell's inner face.
            var indices=shape?.Indices.ToArray() ?? new[]{0,1,2,2,1,3};
            bool reflectedBasis=data.ActorSpace && shape!=null && TrinityParticles.ActorFrameKeepsWinding(source.Orientation);
            // (moves: the source's front face through the mirrored move frame, TrinityParticles.ReverseMoveTriangles)
            // An unreflected mesh keeps the source's winding, as a generated quad facing the camera does.
            bool reverse=moveTrack!=null ? TrinityParticles.ReverseMoveTriangles(shape==null || !reflect,source.Orientation) : reflect;
            if (SystemInfo.graphicsUVStartsAtTop ^ reverse ^ reflectedBasis)
                for (int i=0;i<indices.Length;i+=3)
                    (indices[i],indices[i+1])=(indices[i+1],indices[i]);
            if (!instanced && (long)indices.Length*copies>(data.Queue!=null ? MaxSharedIndices : MaxIndices))
                throw new InvalidDataException("Excess particle triangle indices");
            if (copies>1 && !instanced)
            {
                int length=checked(indices.Length*copies);
                var all=Scratch(ref scratchIndices,length,KeepBytes/4);
                for(int copy=0;copy<copies;copy++)
                    for(int i=0;i<indices.Length;i++) all[copy*indices.Length+i]=copy*count+indices[i];
                mesh.SetTriangles(all,0,length,0,false);
            }
            else mesh.SetTriangles(indices,0,false);
            mesh.bounds=new Bounds(Vector3.zero,Vector3.one*TrinityParticles.ParticleBoundsSize(galarUnits));
            // An instanced stream draws through DrawInstanced; its renderer keeps visibility, layer and queue
            // for that draw and shows an empty mesh itself.
            effect.Renderer.GetComponent<MeshFilter>().sharedMesh=instanced ? Own(new Mesh { name=mesh.name+" (instanced)", bounds=mesh.bounds }) : mesh;
            effect.Renderer.sharedMaterial=effect.Material=mat;
            effect.Program=data;
        }
    }
}
#endif
