// Synthetic checks of the shared particle-engine rules (emission, emitter angles, static block setup).
// Only formula constants and hand-made emitter blocks: no game data.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;

static class ParticleEngineChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    static byte[] Block()
    {
        var block = new byte[0xac0];
        BitConverter.GetBytes(30).CopyTo(block, 0x8b8);
        return block;
    }

    static float F(byte[] data, int at) => BitConverter.ToSingle(data, at);

    // Unity's normal channel (1) holds three numbers, every other channel but the position four.
    static void MeshChannels()
    {
        static TrinityParticles.ShaderStage Stage(params string[] inputs)
        {
            var stage=new TrinityParticles.ShaderStage();
            foreach (string input in inputs)
            {
                var parts=input.Split(':');
                stage.Inputs.Add("sys"+parts[0]+"Attr",int.Parse(parts[1]));
            }
            return stage;
        }
        void Layout(string what,TrinityParticles.ShaderStage stage,string third)
        {
            int uv=stage.Inputs["sysTexCoordAttr"];
            Check(stage.Channel(uv)>=2,what+": the second UV set loses its V");
            Check(stage.Channel(stage.Inputs[third])==(third=="PosAttr" ? 0 : 1),what+": the normal channel is not "+third+"'s");
            var used=stage.Inputs.Values.Select(stage.Channel).ToArray();
            Check(used.Distinct().Count()==used.Length && used.All(c=>c>=0 && c<12),what+": two inputs share a channel");
        }
        Layout("Mesh with a normal",Stage("Pos:0","TexCoord:1","Normal:2","VertexColor0:3","LocalPos:4","LocalVec:5","Scale:6","Random:7"),"sysNormalAttr");
        Layout("Mesh with a birth matrix",Stage("Pos:0","TexCoord:1","VertexColor0:3","LocalPos:4","LocalVec:5","Scale:6","Random:7",
            "InitRotate:8","Color0:9","EmtMat0:10","EmtMat1:11","EmtMat2:12"),"sysInitRotateAttr");
        var plain=Stage("Pos:0","TexCoord:1","VertexColor0:3","LocalPos:4","LocalVec:5","Scale:6","Random:7");
        Check(plain.Channel(1)==2 && plain.Channel(3)==3 && plain.Channel(7)==7,"Mesh without a normal: the UV takes the free tangent");
        var close=Stage("Pos:0","TexCoord:1","LocalPos:2","LocalVec:3","Scale:4","Random:5");
        Check(close.Channel(1)==1 && close.Channel(2)==2,"The particle's life keeps its fourth number");
    }

    // Violet's own sequence for an emitter that authors its seed.
    static void AuthoredSeed()
    {
        var block=Block();
        block[0x757]=2;
        block[0x7f0]=1;
        BitConverter.GetBytes(2).CopyTo(block,0x760);
        BitConverter.GetBytes(1f).CopyTo(block,0x800);
        TrinityParticles.Emitter Violet()=>new TrinityParticles.Emitter(block,0);
        var seed=ParticleSeed.For(Violet());
        Check(seed!=null,"An authored seed on a steady point emitter is Violet's");
        var values=new float[64];
        uint state=ParticleSeed.Authored(2);
        for (int i=0;i<values.Length;i++) { values[i]=state*2.3283064e-10f; state=unchecked(state*0x41c64e6du+0x3039u); }
        // Pose 6, rate, burst, speed, size, dynamics, life, then the four
        // inputs of the vertex program. The next interval closes the event.
        for (int birth=0;birth<4;birth++)
        {
            var r=seed.Draw(true,true).Random;
            int at=12+11*birth;
            Check(r==(values[at],values[at+1],values[at+2],values[at+3]),"Birth "+birth+" takes other random numbers than Violet's");
        }
        Check(MathF.Abs(values[12]-.70168215f)<1e-6f && MathF.Abs(values[13]-.66802353f)<1e-6f,"The authored seed starts another sequence");
        BitConverter.GetBytes(10f).CopyTo(block,0x9cc);
        seed=ParticleSeed.For(Violet());
        Check(seed.Draw(true,true).Random.x==values[14],"Sizes that vary per axis draw three times");
        block[0x838]=1;
        Check(ParticleSeed.For(Violet())==null,"A shape draws its own points first");
        block[0x838]=0; block[0x757]=0;
        Check(ParticleSeed.For(Violet())==null,"An unseeded emitter stays free");
    }

    public static void Run()
    {
        Emission();
        AuthoredSeed();
        MeshChannels();
        RateCarry();
        Angles();
        DirectionBasis();
        UvRepeat();
        DisabledAxes();
        MirroredSpin();
        Flags();
        GalarDistances();
        Shapes();
        Fields();
        ShaderBindings();
        var light = new TrinityPresentation.LightTrack(
            new (int,int,int,float?,float?)[]{(0,2,0,1,.5f)}, 5, 9);
        Check(light.Sample(4,1)==.5f && light.Sample(5,1)==.5f && light.Sample(7,1)==.75f,
            "A completed light key holds until the reset starts");
    }

    static void ShaderBindings()
    {
        var a = new TrinityParticles.Emitter(Block(),0);
        var bytes = Block();
        bytes[0x89f] = 1;
        var b = new TrinityParticles.Emitter(bytes,0);
        var c = new TrinityParticles.Emitter(bytes,0);
        TrinityParticles.AssignShaderVariants(new[]{a,b,c});
        Check(a.ShaderName("bank")=="bank_0" && b.ShaderName("bank")!=a.ShaderName("bank") &&
            b.ShaderName("bank")==c.ShaderName("bank"), "Shader identity includes culling state");
        var water = new UltraWeather.WaterProgram();
        water.Maps.Add(2,default);
        water.Maps.Add(0,default);
        string glsl = Lustre.ShaderConvert.ParticleTarget.WaterFragment(water);
        Check(glsl.Contains("binding=1) uniform sampler2D _Water2;") && glsl.Contains("tex2=texture(_Water2,uv2+") &&
            !glsl.Contains("_Water1"), "Sparse water map keys survive compact descriptor assignment");
    }

    // E6: FRND steps telescope to the change of the sine sum; FSPN turns about its axis and pushes outward.
    static void Fields()
    {
        var noise = new byte[0x3c];
        noise[2] = 1;                                              // drag warp, inactive at drag 1
        BitConverter.GetBytes(.5f).CopyTo(noise, 4); BitConverter.GetBytes(1f).CopyTo(noise, 8); BitConverter.GetBytes(2f).CopyTo(noise, 12);
        BitConverter.GetBytes(100).CopyTo(noise, 0x10);
        var field = new TrinityParticles.NoiseField(noise, 0, noise.Length);
        float k = 2 * MathF.PI / 100, r = .3f;
        float Sum(float x) => 4 * MathF.Sin(k * x / .6f) + 3 * MathF.Sin(k * x / .42f) + 2 * MathF.Sin(k * x / .23f) + 1.5f * MathF.Sin(k * x / .15f);
        float y = 0;
        for (int age = 1; age <= 40; age++) y += field.Step(age, age, 1, 60, (r, r, r)).y;
        Check(MathF.Abs(y - (Sum(41 + r * 100) - Sum(1 + r * 100))) < 1e-3f, "Random field steps must add up to the sine sum's change");
        var z = field.Step(5, 5, 1, 60, (r, r, r));
        Check(MathF.Abs(z.z - 2 * z.y) < 1e-5f && MathF.Abs(z.x - .5f * z.y) < 1e-5f, "Each axis scales the same step by its amplitude");
        Check(field.Step(5, 5, .9f, 60, (r, r, r)).y != z.y, "Drag slows the field's phase when +2 is set");

        var spin = new byte[0x10];
        BitConverter.GetBytes(MathF.PI / 2).CopyTo(spin, 0);
        BitConverter.GetBytes(1).CopyTo(spin, 4);                  // Y axis
        var turn = new TrinityParticles.SpinField(spin, 0, spin.Length);
        var p = turn.Step(1, 60, 0, (1, 5, 0), 1);
        Check(MathF.Abs(p.x) < 1e-5f && p.y == 5 && MathF.Abs(p.z - 1) < 1e-5f, "FSPN about Y takes +X to +Z by a quarter turn");
        BitConverter.GetBytes(.5f).CopyTo(spin, 8);
        p = new TrinityParticles.SpinField(spin, 0, spin.Length).Step(1, 60, 0, (2, 0, 0), 2);
        Check(MathF.Abs(p.z - 3) < 1e-5f, "Diffusion pushes the turned point away from the axis, in scene units");
        p = new TrinityParticles.SpinField(spin, 0, spin.Length).Step(1, 60, 0, (2, 0, 0), 2, .5f);
        Check(MathF.Abs(p.x - MathF.Sqrt(2) * 1.25f) < 1e-4f && MathF.Abs(p.z - MathF.Sqrt(2) * 1.25f) < 1e-4f,
            "The dynamics multiplier scales FSPN's turn and push");

        // E7: distance emission. Spacing .5, a 1.2 move:
        // two births, 0.7 and 0.2 back from where the emitter is now (the
        // fraction counts from now towards the last frame), 0.2 carried.
        var walk = TrinityParticles.DistanceBirths(1.2f, 0, (.5f, 0, 10, 0));
        Check(walk.fractions.Count == 2 && MathF.Abs(walk.fractions[0] - .7f / 1.2f) < 1e-5f &&
            MathF.Abs(walk.fractions[1] - .2f / 1.2f) < 1e-5f && MathF.Abs(walk.carry - .2f) < 1e-5f,
            "Distance births step back from the emitter along its move");
        // Below the threshold the move counts as the minimum; above the maximum it is clamped.
        Check(TrinityParticles.DistanceBirths(.05f, 0, (.1f, .25f, 10, .1f)).fractions.Count == 2 &&
            TrinityParticles.DistanceBirths(.05f, 0, (.1f, 0, 10, .1f)).fractions.Count == 0 &&
            TrinityParticles.DistanceBirths(100, 0, (1, 0, 3, 0)).fractions.Count == 3,
            "Distance births clamp one frame's move");
        // E7: the speed random only slows a particle: 1 - u*r.
        Check(TrinityParticles.SpeedFactor(.4f, 0) == 1 && MathF.Abs(TrinityParticles.SpeedFactor(.4f, 1) - .6f) < 1e-6f,
            "Speed random spans 1-r..1");
        // E7: spread cone (+0x978): a uniform cap of y in [1-cone/90, 1] turned onto the direction.
        var up = TrinityParticles.ConeDirection((0, 2, 0), 30, 1, .3f);
        Check(MathF.Abs(up.x) < 1e-6f && MathF.Abs(up.y - 1) < 1e-6f && MathF.Abs(up.z) < 1e-6f, "The cap's top is the direction");
        var rim = TrinityParticles.ConeDirection((0, 1, 0), 90, 0, .25f);
        Check(MathF.Abs(rim.y) < 1e-6f && MathF.Abs(rim.z - 1) < 1e-5f, "A 90 degree cone reaches the horizon");
        var side = TrinityParticles.ConeDirection((1, 0, 0), 60, 0, 0);
        Check(MathF.Abs(side.x - (1 - 60 / 90f)) < 1e-5f && MathF.Abs(side.x * side.x + side.y * side.y + side.z * side.z - 1) < 1e-5f,
            "The cap turns onto +X and stays unit length");
        var down = TrinityParticles.ConeDirection((0, -1, 0), 10, 1, 0);
        Check(MathF.Abs(down.y + 1) < 1e-6f, "A downward direction turns the cap over");
        // E7: random velocity (+0x980..+0x988), per axis.
        var kicked = Block();
        BitConverter.GetBytes(.02f).CopyTo(kicked, 0x980); BitConverter.GetBytes(.005f).CopyTo(kicked, 0x984);
        var rv = new TrinityParticles.Emitter(kicked, 0).RandomVelocity;
        Check(rv.x == .02f && rv.y == .005f && rv.z == 0, "Random velocity reads one range per axis");
        // E7: dynamics random 1+r(1-2u), in the scale attribute's w.
        Check(TrinityParticles.Dynamics(.5f, 0) == 1.5f && TrinityParticles.Dynamics(.5f, 1) == .5f &&
              TrinityParticles.Dynamics(0, .3f) == 1, "Dynamics random spans 1-r..1+r");
        var block = Block();
        BitConverter.GetBytes(20f).CopyTo(block, 0x9cc); BitConverter.GetBytes(20f).CopyTo(block, 0x9d0); BitConverter.GetBytes(50f).CopyTo(block, 0x9d4);
        Check(!new TrinityParticles.Emitter(block, 0).ScaleRandomPerAxis, "Equal X and Y scale randoms draw once for every axis");
        BitConverter.GetBytes(30f).CopyTo(block, 0x9d0);
        var axes = new TrinityParticles.Emitter(block, 0);
        Check(axes.ScaleRandomPerAxis && axes.ScaleRandomAxes == (.2f, .3f, .5f), "Different X and Y scale randoms draw per axis");
    }

    // E1: +0x7F0 0 emits until stopped; same-divide bursts follow +0x874.
    static void Emission()
    {
        Check(TrinityParticles.EmissionTicks(1, 90, false) == 90 && TrinityParticles.EmissionTicks(180, 90, false) == 90,
            "An emitter without the finite flag must emit for its whole cue window");
        Check(TrinityParticles.EmissionTicks(1, 90, true) == 1 && TrinityParticles.EmissionTicks(12, 90, true) == 12,
            "A finite emitter must stop after its duration");
        Check(TrinityParticles.ChildEmissionEnd(10, 5, 40, false) == 40 && TrinityParticles.ChildEmissionEnd(10, 5, 40, true) == 15 &&
              TrinityParticles.ChildEmissionEnd(10, 50, 40, true) == 40,
            "A child over its parent's life emits until the parent dies unless finite");
        var block = Block();
        var emitter = new TrinityParticles.Emitter(block, 0);
        Check(!emitter.FiniteEmission, "Flag 0x7F0 clear must read as emit-until-stopped");
        block[0x7f0] = 1;
        Check(emitter.FiniteEmission, "Flag 0x7F0 set must read as finite");
        // Outward speed: along the birth's own way from the axis, in a drawn direction when it is on the axis.
        var drawn=new Queue<float>(new[]{1f,.5f});
        var (outX,outZ)=TrinityParticles.Outward(3,-4,()=>throw new Exception("An off-axis birth has a direction of its own"));
        Check(Math.Abs(outX-.6f)<1e-6f && Math.Abs(outZ+.8f)<1e-6f && TrinityParticles.Outward(0,0,drawn.Dequeue)==(1f,0f) && drawn.Count==0,
            "Outward speed");
        Check(TrinityParticles.BurstSize(2, 3, 5, 0) == 15 && TrinityParticles.BurstSize(13, 2, 4, 0) == 8 &&
              TrinityParticles.BurstSize(2, 1, 5, 1) == 1 && TrinityParticles.BurstSize(2, 3, 5, 2) == 3 &&
              TrinityParticles.BurstSize(1, 2, 9, 0) == 2 && TrinityParticles.BurstSize(4, 0, 0, -1) == 1,
            "Same-divide bursts: every division rate times only for sequence 0 of types 2 and 13");
        Check(TrinityParticles.DivisionIndex(0, 7, 15, 5, .5f) == 7 && TrinityParticles.DivisionIndex(0, 16, 15, 5, .5f) == 1 &&
              TrinityParticles.DivisionIndex(2, 7, 1, 5, .5f) == 2 && TrinityParticles.DivisionIndex(1, 7, 1, 5, .999f) == 4 &&
              TrinityParticles.DivisionIndex(1, 7, 1, 5, 0f) == 0,
            "Division index: burst order, advancing counter or random division");
        BitConverter.GetBytes(2).CopyTo(block, 0x874);
        block[0x838] = 2;
        BitConverter.GetBytes(5).CopyTo(block, 0x880);
        BitConverter.GetBytes(7).CopyTo(block, 0x888);
        Check(emitter.DivideSequence == 2 && emitter.SameDivisions == 5, "Circle same-divide keeps its sequence and +0x880");
        BitConverter.GetBytes(40).CopyTo(block, 0x884);
        Check(emitter.CircleDivisions(.75f)==5, "Advancing sequences ignore Shield circle reduction");
        BitConverter.GetBytes(0).CopyTo(block, 0x874);
        int divisions=emitter.CircleDivisions(.75f);
        Check(emitter.CircleDivisions(.25f)==5 && divisions==4 && TrinityParticles.BurstSize(2,4,divisions,0)==16,
            "Shield subtracts whole divisions before multiplying by rate");
        BitConverter.GetBytes(2*MathF.PI).CopyTo(block, 0x840);
        var axis=emitter.Birth(1,16,0,()=>0f,(1f,1f,1f),divisions).direction;
        Check(MathF.Abs(axis.x+1)<.0001f && MathF.Abs(axis.z)<.0001f,
            "The reduced ring keeps the same draw for angular spacing");
        BitConverter.GetBytes(0).CopyTo(block, 0x884);
        Check(emitter.CircleDivisions(.99f)==5, "Zero reduction keeps the full circle");
        BitConverter.GetBytes(2).CopyTo(block, 0x874);
        block[0x838] = 13;
        Check(emitter.DivideSequence == 2 && emitter.SameDivisions == 7, "Line same-divide reads +0x888");
        BitConverter.GetBytes(3f).CopyTo(block, 0x800);
        Check(emitter.Rate == 3, "A sequence keeps the authored rate");
        BitConverter.GetBytes(0).CopyTo(block, 0x874);
        Check(emitter.Rate == 1, "Every division once per tick");
        block[0x838] = 5; block[0x83c] = 5;
        Check(emitter.Rate == 12, "Divided sphere table");
        block[0x838] = 6; block[0x83d] = 40;
        Check(emitter.Rate == 40, "Divided sphere count");
        block[0x838] = 15; emitter.VolumePoints = 90;
        Check(emitter.Rate == 90, "A mesh shape emits every point");
        BitConverter.GetBytes(1).CopyTo(block, 0x874);
        Check(emitter.Rate == 3, "Random mesh points keep the authored rate");
        emitter.VolumePoints = 0;
        Check(emitter.Rate == 1, "A missing mesh emits one");
        block[0x838] = 4;
        Check(emitter.DivideSequence == -1 && emitter.Rate == 3, "The runtime forces -1 outside mask 0xA064");
    }

    // E9: Rz*Ry*Rx, X applied first; the X mirror keeps X and negates Y and Z.
    static void DirectionBasis()
    {
        // Tilt the muzzle about X. The projectile stretches Y before the
        // particle's quarter turn, so its forward axis must retain unit gain.
        var up=TrinityParticles.DirectionColumn(0,18,24);
        var forward=TrinityParticles.DirectionColumn(0,-4,3);
        float rowZ=MathF.Sqrt(up.z*up.z+forward.z*forward.z);
        Check(MathF.Abs(30*forward.z/rowZ-18)<.0001f && MathF.Abs(30*forward.y/rowZ+24)<.0001f,
            "A tilted projectile loses axial length in shader row normalization");
        Check(TrinityParticles.DirectionColumn(-2,0,0)==(-1f,0f,0f) &&
              TrinityParticles.DirectionColumn(0,0,0)==(0f,0f,0f),"Reflected and collapsed emitter axes");
        // A translated decal projects its centre and a corner by inverting
        // the second matrix, while the first still carries emitter scale.
        var rows=new System.Numerics.Vector4[16];
        TrinityParticles.EmitterBases(rows,new(2,0,0,1),new(0,3,0,2),new(0,0,4,3),
            new(1,0,0,1),new(0,1,0,2),new(0,0,1,3),new(0,0,0,1));
        System.Numerics.Matrix4x4 Basis(int i)=>new(
            rows[i].X,rows[i+1].X,rows[i+2].X,rows[i+3].X,
            rows[i].Y,rows[i+1].Y,rows[i+2].Y,rows[i+3].Y,
            rows[i].Z,rows[i+1].Z,rows[i+2].Z,rows[i+3].Z,
            rows[i].W,rows[i+1].W,rows[i+2].W,rows[i+3].W);
        Check(Basis(4).GetDeterminant()==24 && System.Numerics.Matrix4x4.Invert(Basis(8),out var projector) &&
            System.Numerics.Vector3.Transform(new(1,2,3),projector)==System.Numerics.Vector3.Zero &&
            System.Numerics.Vector3.Transform(new(1.5f,2,2.5f),projector)==new System.Numerics.Vector3(.5f,0,-.5f),
            "An incomplete emitter matrix loses projected ground effects");
        var block=Block();
        Check(new TrinityParticles.Emitter(block,0).ChildUsesParentBasis,"Parent orientation omitted");
        // The child's target is on local Y. A pitched parent turns it
        // toward -Z before the mount converts centimetres into metres.
        void Store(int index,float value)=>BitConverter.GetBytes(value).CopyTo(block,index);
        Store(0x770,2); Store(0x774,3); Store(0x788,-MathF.PI/2);
        Store(0x7a0,1); Store(0x7a4,2); Store(0x7a8,1);
        System.Numerics.Vector3 ChildPosition()
        {
            var (p,q,s)=new TrinityParticles.Emitter(block,0).ParentPose(0,1);
            return (p+System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitY*20*s,q))*.01f;
        }
        Check(System.Numerics.Vector3.Distance(ChildPosition(),new(-.02f,.03f,-.4f))<.00001f,
            "A child lost the parent's rotation or applied the mount scale twice");
        // A mirrored mesh turns by the mirrored angles: M R(x,y,z) = R(x,-y,-z) M.
        var angles=TrinityParticles.EulerXyz(20,30,-160,false);
        var mirrored=TrinityParticles.EulerXyz(20,-30,160,false);
        var corner=new System.Numerics.Vector3(1,2,3);
        var drawn=System.Numerics.Vector3.Transform(corner*new System.Numerics.Vector3(-1,1,1),
            new System.Numerics.Quaternion(mirrored.x,mirrored.y,mirrored.z,mirrored.w));
        var authored=System.Numerics.Vector3.Transform(corner,
            new System.Numerics.Quaternion(angles.x,angles.y,angles.z,angles.w))*new System.Numerics.Vector3(-1,1,1);
        Check(System.Numerics.Vector3.Distance(drawn,authored)<.0001f && TrinityParticles.MirrorsSpin(4) && !TrinityParticles.MirrorsSpin(0),
            "A mirrored mesh particle keeps its unmirrored tilt");
        var spin=new byte[0x750];
        BitConverter.GetBytes(.5f).CopyTo(spin,114*16); BitConverter.GetBytes(.25f).CopyTo(spin,114*16+4); BitConverter.GetBytes(-1f).CopyTo(spin,114*16+8);
        TrinityParticles.Emitter.MirrorSpin(spin);
        Check(BitConverter.ToSingle(spin,114*16)==.5f && BitConverter.ToSingle(spin,114*16+4)==-.25f && BitConverter.ToSingle(spin,114*16+8)==1,
            "A mirrored mesh particle spins the wrong way");
        block[0x753]=1;
        Check(!new TrinityParticles.Emitter(block,0).ChildUsesParentBasis,"Detached child inherited orientation");
        Check(System.Numerics.Vector3.Distance(ChildPosition(),new(0,.2f,0))<.00001f,
            "A detached parent applied its orientation twice");
    }

    static void Angles()
    {
        double[,] Rot(int axis, double degrees)
        {
            double a = degrees * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
            return axis switch {
                0 => new[,] { { 1, 0, 0 }, { 0, c, -s }, { 0, s, c } },
                1 => new[,] { { c, 0, s }, { 0, 1, 0 }, { -s, 0, c } },
                _ => new[,] { { c, -s, 0 }, { s, c, 0 }, { 0, 0, 1 } }
            };
        }
        double[,] Mul(double[,] a, double[,] b)
        {
            var r = new double[3, 3];
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) for (int k = 0; k < 3; k++) r[i, j] += a[i, k] * b[k, j];
            return r;
        }
        double[,] FromQ((float x, float y, float z, float w) q) => new double[,] {
            { 1 - 2 * (q.y * q.y + q.z * q.z), 2 * (q.x * q.y - q.z * q.w), 2 * (q.x * q.z + q.y * q.w) },
            { 2 * (q.x * q.y + q.z * q.w), 1 - 2 * (q.x * q.x + q.z * q.z), 2 * (q.y * q.z - q.x * q.w) },
            { 2 * (q.x * q.z - q.y * q.w), 2 * (q.y * q.z + q.x * q.w), 1 - 2 * (q.x * q.x + q.y * q.y) } };
        float x = 30, y = 45, z = 60;
        var source = Mul(Rot(2, z), Mul(Rot(1, y), Rot(0, x)));
        double cy = Math.Cos(y * Math.PI / 180), sy = Math.Sin(y * Math.PI / 180), cz = Math.Cos(z * Math.PI / 180), sz = Math.Sin(z * Math.PI / 180);
        Check(Math.Abs(source[0, 0] - cz * cy) < 1e-9 && Math.Abs(source[1, 0] - sz * cy) < 1e-9 && Math.Abs(source[2, 0] + sy) < 1e-9,
            "Reference matrix must have the first column of Violet's");
        var mirror = new double[,] { { -1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        foreach (bool mirrored in new[] { false, true })
        {
            var expect = mirrored ? Mul(mirror, Mul(source, mirror)) : source;
            var got = FromQ(TrinityParticles.EulerXyz(x, y, z, mirrored));
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++)
                Check(Math.Abs(got[i, j] - expect[i, j]) < 1e-5, "Emitter angles must apply X, then Y, then Z" + (mirrored ? " under the X mirror" : ""));
        }
        // The old Unity order (Ry*Rx*Rz) differs whenever two axes turn.
        var unity = Mul(Rot(1, y), Mul(Rot(0, x), Rot(2, z)));
        Check(Math.Abs(unity[2, 0] - source[2, 0]) > .1, "Fixture must distinguish the two orders");
    }

    // E7: the rate's carry, its random part and the missed-attempt tick.
    static void RateCarry()
    {
        string Text(System.Collections.Generic.List<(int start, int count)> b) => string.Join(" ", b.ConvertAll(x => x.start + ":" + x.count));
        Check(Text(TrinityParticles.RootBursts(3, 0, 4, 10, () => throw new Exception())) == "0:3 4:3 8:3",
            "A whole rate emits on every attempt and draws no random");
        Check(Text(TrinityParticles.RootBursts(.5f, 0, 4, 20, () => 0)) == "0:1 9:1 18:1",
            "A half rate emits every other attempt, a tick late after each empty one");
        Check(Text(TrinityParticles.RootBursts(2.5f, 0, 1, 3, () => 0)) == "0:2 1:2 2:3",
            "A fractional rate carries its remainder");
        Check(Text(TrinityParticles.RootBursts(10, 50, 1, 3, () => 1)) == "0:10 1:5 2:5" &&
              Text(TrinityParticles.RootBursts(10, 50, 1, 2, () => 0)) == "0:10 1:10",
            "The rate random removes up to its percentage of the rate after the first burst");
        Check(Text(TrinityParticles.RootBursts(1, 1, 5, 12, () => 1)) == "0:1 11:1",
            "A one-percent random on a single particle skips one attempt");
        Check(TrinityParticles.RootBursts(4, 0, 2, 0, () => 0).Count == 0, "No ticks, no bursts");
        bool excess = false;
        try { TrinityParticles.RootBursts(5, 0, 24, int.MaxValue, () => 0); }
        catch (System.IO.InvalidDataException) { excess = true; }
        Check(excess, "An unbounded window stops at the pool limit instead of filling memory");
        Check(TrinityParticles.EmissionPeriod(100, 0, 24) == 120 && TrinityParticles.EmissionPeriod(100, .5f, 1) == 151 &&
              TrinityParticles.EmissionPeriod(0, 0, 3) == 3,
            "A repeated emission period is whole steps that outlast the longest life");
        // 874: a stream too big for one mesh shares slots by live count.
        var shared = TrinityParticles.ShareSlots(new[] { (0, 10), (5, 10), (11, 3), (16, 2), (16, 0) }, out int slotCount);
        // Recycle only expired generations. A burst on the last live
        // tick still needs a separate slot.
        var generations = Enumerable.Range(0,54000).Select(i=>(i/540*2,45)).ToArray();
        var childSlots = TrinityParticles.ShareSlots(generations,out int concurrent,TrinityParticles.ChildSlots);
        Check(concurrent==12420 && childSlots.Length==54000 && childSlots.Max()==concurrent-1,
            "A finite child stream keeps all generations within the simultaneous draw budget");
        TrinityParticles.QueueFieldCapacity(generations.Length,concurrent,45);
        foreach (var limits in new[] { (54000,12420,90), (65000,1000,100) })
        {
            bool rejected=false;
            try { TrinityParticles.QueueFieldCapacity(limits.Item1,limits.Item2,limits.Item3); }
            catch (System.IO.InvalidDataException) { rejected=true; }
            Check(rejected,"Both resident histories and cumulative queued updates must be bounded");
        }
        bool crowded=false;
        try { TrinityParticles.ShareSlots(new[] { (0,2), (2,1) },out _,1); }
        catch (System.IO.InvalidDataException) { crowded=true; }
        Check(crowded,"A slot cannot be reused on the last live tick");
        var touching = TrinityParticles.ShareSlots(new[] { (0, 10), (10, 1) }, out int touchingSlots);
        Check(slotCount == 2 && shared.SequenceEqual(new[] { 0, 1, 0, 0, 1 }) && touchingSlots == 2 && touching[1] == 1,
            "Shared particle slots take a birth only after the last life has passed");
        Check(TrinityParticles.Emitter.DrawPathNames[TrinityParticles.Emitter.BeforeUiPath] == "Vfx2DBeforeUI" &&
              TrinityParticles.Emitter.DrawPathNames.Length == 13,
            "Draw path 9 is Vfx2DBeforeUI among the 13 path names");
        float half = TrinityParticles.Emitter.FadeLevel(5, 10), first = TrinityParticles.Emitter.FadeLevel(1, 10);
        Check(TrinityParticles.Emitter.FadeLevel(0, 0) == 1 && TrinityParticles.Emitter.FadeLevel(1, 0) == -1 &&
              System.Math.Abs(half - .5f) < 1e-5f && System.Math.Abs(first - .9f) < 1e-5f && TrinityParticles.Emitter.FadeLevel(11, 10) == -1,
            "A fade request lowers the level by 1/+0x768 per update and removes the emitter below 0, or at once without fade ticks");
        foreach (float drag in new[] { 0f, .65f, .99f, 1f })
        {
            var cursor = new TrinityParticles.FallCursor();
            float SampleGravity(int j) => (j % 11 - 3) * .125f;
            for (int tick = 1; tick <= 240; tick++)
            {
                float previous = cursor.Current;
                cursor.Step(drag, SampleGravity(tick-1));
                float reference = TrinityParticles.KeyedFall(tick, drag, SampleGravity);
                Check(cursor.Tick == tick && cursor.Previous == previous &&
                      System.Math.Abs(reference-cursor.Current) <= 2e-6f*System.Math.Max(1f,reference),
                      "Sequential child gravity must match the full history");
            }
        }
        float constant = TrinityParticles.KeyedFall(12, .9f, j => .5f), closed = .5f * TrinityParticles.Travel(12, .9f).gravity;
        float late = TrinityParticles.KeyedFall(3, 1, j => j < 2 ? -1f : 2f);
        Check(System.Math.Abs(constant - closed) < 1e-4f && System.Math.Abs(late - 2f * (TrinityParticles.Travel(1, 1).gravity)) < 1e-5f,
            "Keyed gravity sums each update's share; a constant key gives the closed form and keys at or below 0 add nothing");
        Check(TrinityParticles.Emitter.FadeInLevel(0, 4) == 0 && TrinityParticles.Emitter.FadeInLevel(2, 4) == 0.5f &&
              TrinityParticles.Emitter.FadeInLevel(5, 4) == 1 && TrinityParticles.Emitter.FadeInLevel(1, 0) == 1,
            "Fade-in level: starts at 0, adds 1/ticks per update, stops at 1, and is 1 at once when ticks < 1");
        var follower = Block();
        follower[0x7de] = 1;
        bool alone = new TrinityParticles.Emitter(follower, 0).FollowsParentFade;
        follower[0x7e2] = 1;
        bool paired = new TrinityParticles.Emitter(follower, 0).FollowsParentFade;
        var crossed = Block();
        crossed[0x7de] = 1; crossed[0x7e3] = 1;
        var second = Block();
        second[0x7df] = 1; second[0x7e3] = 1;
        Check(!alone && paired && !new TrinityParticles.Emitter(crossed, 0).FollowsParentFade && new TrinityParticles.Emitter(second, 0).FollowsParentFade,
            "A child takes its parent's fade with +0x7DE and +0x7E2, or +0x7DF and +0x7E3, set");
        // Instanced mesh particles: the per-particle inputs are every input but the mesh's own, in location order.
        var meshStage = new TrinityParticles.ShaderStage();
        foreach (var (key, location) in new[] { ("sysPosAttr", 0), ("sysTexCoordAttr", 1), ("sysNormalAttr", 2), ("sysVertexColor0Attr", 3),
                     ("sysScaleAttr", 7), ("sysLocalPosAttr", 5), ("sysRandomAttr", 4), ("sysUnused", -1) })
            meshStage.Inputs[key] = location;
        bool rows = meshStage.InstanceInputs.SequenceEqual(new[] { 4, 5, 7 });
        meshStage.Inputs["gl_VertexID"] = 8;
        Check(rows && meshStage.InstanceInputs.Length == 0,
            "Instance rows: the per-particle inputs in location order; none for generated vertices");
        foreach (var (scaleSlot,lastRow) in new[]{(6,12),(7,12),(6,13)})
        {
            var layout=new TrinityParticles.ShaderStage();
            for (int i=0;i<=lastRow;i++)
            {
                if (lastRow==13 && i==2) continue;
                layout.Inputs[i==lastRow ? "sysEmtMat2Attr" : i==scaleSlot ? "sysScaleAttr" :
                    i==1 ? "sysTexCoordAttr" : i==3 ? "sysVertexColor0Attr" : "slot"+i]=i;
            }
            layout.CheckMoveLayout(null);
            Check(layout.PackedScale==scaleSlot && layout.Channel(lastRow)==scaleSlot && layout.Channel(3)==-1 &&
                layout.Channel(scaleSlot)==3 && layout.InstanceInputs.Length==0,
                "The last birth row must occupy the channel vacated by the packed scale");
        }
        Check(PcConvert.TrinityTimeline.BankQueue(950, 0, false) < PcConvert.TrinityTimeline.BankQueue(0, 0, true) &&
              PcConvert.TrinityTimeline.BankQueue(120, 3, false) > PcConvert.TrinityTimeline.BankQueue(120, 2, false) &&
              PcConvert.TrinityTimeline.BankQueue(0, 0, false) == 3100,
            "Particle queues: opaque programs stay below every blended one, in bank order");
        // A synthetic 4^3 table (no game data): +-127 alternating along x, so cell vectors are easy to name.
        var cube = new byte[4 * 4 * 4 * 3];
        for (int i = 0; i < 64; i++)
        {
            int x = i / 16;
            cube[3 * i] = unchecked((byte)(sbyte)(x % 2 == 0 ? 127 : -127));
            cube[3 * i + 1] = unchecked((byte)(sbyte)((i % 2 == 0) ? 90 : -90));
            cube[3 * i + 2] = unchecked((byte)(sbyte)((i / 4 % 2 == 0) ? 60 : -60));
        }
        var curl = new CurlTable(4, cube);
        Check(curl.Nearest(0.9f, 0, 0).x == 1 && curl.Nearest(1.2f, 0, 0).x == -1 && curl.Nearest(-1.5f, 0, 0).x == -1 &&
              curl.Nearest(5.1f, 0, 0).x == -1 && System.Math.Abs(curl.Smooth(0.5f, 0, 0).x) < 1e-6f &&
              System.Math.Abs(curl.Smooth(-0.25f, 0, 0).x - 1.5f) < 1e-5f && CurlTable.Load(curl.Save()).Nearest(1, 0, 0).x == -1,
            "Curl table: |trunc(c)| mod size per axis, trilinear weights c - trunc(c) (negative below 0), and the layer file round trip");
        // E19: children sharing a texture take their own streams; the first keeps its stream.
        var used = new System.Collections.Generic.HashSet<int> { TrinityParticles.InstanceSeed(7, 3) };
        int fireSub = TrinityParticles.UniqueStream(used, 7, 3), other = TrinityParticles.UniqueStream(used, 8, 3);
        Check(fireSub != 3 && TrinityParticles.InstanceSeed(7, fireSub) != TrinityParticles.InstanceSeed(7, 3) && other == 3 &&
              TrinityParticles.UniqueStream(used, 7, 3) != fireSub && used.Count == 4,
            "Child streams: a texture already seeded in the bank moves to the next instance, others keep theirs");
        // A distance emitter's pool is its own number, not a Lustre bound from the clamp and the life.
        var pooled = Block();
        pooled[0x7f2] = 1;
        BitConverter.GetBytes(100).CopyTo(pooled, 0x834);
        var flower = new TrinityParticles.Emitter(pooled, 0);
        Check(flower.DistanceEmission && flower.DistancePool == 100, "A distance emitter's pool is +0x834");
        // A layer from before output version 4 has no table: battle loads never throw, and the field is left out.
        string noTable = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lustre_no_curl_" + Guid.NewGuid().ToString("N") + ".bin");
        var missing = CurlTable.TryLoad(noTable, out string why);
        System.IO.File.WriteAllBytes(noTable, new byte[] { 1, 2, 3 });
        var damaged = CurlTable.TryLoad(noTable, out string why2);
        System.IO.File.WriteAllBytes(noTable, curl.Save());
        var good = CurlTable.TryLoad(noTable, out string why3);
        System.IO.File.Delete(noTable);
        var fieldBytes = new byte[0x24];
        BitConverter.TryWriteBytes(fieldBytes.AsSpan(0x10, 4), 2f);
        BitConverter.TryWriteBytes(fieldBytes.AsSpan(0x1C, 4), 1f);
        var field = new CurlField(fieldBytes, 0, fieldBytes.Length);
        Check(missing == null && why.Contains("output version 4") && why.Contains("imported again") && CurlTable.TryLoad(null, out _) == null &&
              damaged == null && why2.Contains("unreadable") && good != null && why3 == null &&
              field.Step(null, (0.9f, 0, 0), 0, 0) == (0f, 0f, 0f) && field.Step(curl, (0.9f, 0, 0), 0, 0).x == 2,
            "Missing curl table: TryLoad returns null with the re-import named (missing or damaged), and a field step without it adds nothing");
        // A synthetic NSO: the install code in text, the table in rodata (uncompressed segments).
        var plausible = new byte[4 * 4 * 4 * 3];
        var rng = new System.Random(5);
        // Second half = minus the first, so each axis averages 0 as the real table nearly does.
        for (int i = 0; i < plausible.Length / 2; i++)
        {
            int v = i % 7 == 0 ? 127 : rng.Next(-90, 91);
            plausible[i] = unchecked((byte)(sbyte)v);
            plausible[i + plausible.Length / 2] = unchecked((byte)(sbyte)(-v));
        }
        var nso = new byte[0x100 + 0x1000 + 0x1000];
        void W(int at, uint v) => BitConverter.TryWriteBytes(nso.AsSpan(at, 4), v);
        W(0, 0x304F534E);
        W(0x10, 0x100); W(0x14, 0); W(0x18, 0x1000);           // text: file, address, size
        W(0x20, 0x1100); W(0x24, 0x2000); W(0x28, 0x1000);     // rodata at 0x2000
        int code = 0x100 + 0x40;
        W(code, 0x52800088);                                    // mov w8, #4
        W(code + 4, 0xD000000A);                                // adrp x10, page + 2 (immlo 2) = 0x2000
        W(code + 8, 0x9100814A);                                // add x10, x10, #0x20
        W(code + 12, 0xB9000128);                               // str w8, [x9]
        W(code + 16, 0xF900052A);                               // str x10, [x9, #8]
        Buffer.BlockCopy(plausible, 0, nso, 0x1100 + 0x20, plausible.Length);
        var found = CurlTable.FromExecutable(nso, out string note);
        Check(found != null && found.Size == 4 && System.Math.Abs(found.Nearest(0, 0, 0).x - (sbyte)plausible[0] / 127f) < 1e-6f,
            "Curl table install site: mov size, adrp+add address, str size, str address at +8 -> the rodata table (" + note + ")");
        // E7: a whole random part is added to each interval.
        var units = new System.Collections.Generic.Queue<float>(new[] { .99f, 0f, .5f, 0f });
        Check(Text(TrinityParticles.RootBursts(1, 0, 2, 12, () => 0, 4, () => units.Dequeue())) == "0:1 5:1 7:1 11:1",
            "Interval random adds 0..r-1 ticks per emission");
        units = new System.Collections.Generic.Queue<float>(new[] { .99f, .99f });
        Check(Text(TrinityParticles.RootBursts(.5f, 0, 2, 14, () => 0, 4, () => units.Dequeue())) == "0:1 11:1",
            "An attempt that emits nothing keeps the drawn interval and draws no new one");
        // E7: EATR keys the rate; the random part keeps scaling the static rate.
        Check(Text(TrinityParticles.RootBursts(1, t => t < 2 ? 1 : 3, 0, 1, 4, () => 0, 0, null)) == "0:1 1:1 2:3 3:3",
            "The keyed rate drives each emission");
        Check(Text(TrinityParticles.RootBursts(2, t => 10, 50, 1, 2, () => 1, 0, null)) == "0:10 1:9",
            "The rate random scales the static rate, not the keyed one");
        var keyed = new byte[0xac0 + 12 + 32];
        BitConverter.GetBytes(30).CopyTo(keyed, 0x8b8);
        BitConverter.GetBytes(1f).CopyTo(keyed, 0x800);
        keyed[0xac0] = 1; BitConverter.GetBytes(2).CopyTo(keyed, 0xac0 + 4);
        BitConverter.GetBytes(2f).CopyTo(keyed, 0xac0 + 12); BitConverter.GetBytes(0f).CopyTo(keyed, 0xac0 + 24);
        BitConverter.GetBytes(6f).CopyTo(keyed, 0xac0 + 28); BitConverter.GetBytes(10f).CopyTo(keyed, 0xac0 + 40);
        var rated = new TrinityParticles.Emitter(keyed, 0);
        rated.ReadCurve(8, 0xac0, keyed.Length);
        Check(rated.RateAt(5) == 4 && rated.RateCarry, "EATR interpolates the rate over the emitter's time");
        keyed[0x838] = 5;
        Check(new TrinityParticles.Emitter(keyed, 0).RateAt(5) == 2, "Volumes 5 and 6 keep the static rate, here the table's");
        var block = Block();
        BitConverter.GetBytes(1.5f).CopyTo(block, 0x800);
        BitConverter.GetBytes(25).CopyTo(block, 0x804);
        var emitter = new TrinityParticles.Emitter(block, 0);
        Check(emitter.Rate == 1.5f && emitter.RateRandom == 25 && emitter.RateCarry, "Rate, rate random and carry path");
        block[0x7f2] = 1;
        Check(!emitter.RateCarry, "+0x7F2 takes the other emission path");
        block[0x7f2] = 0;
        BitConverter.GetBytes(0f).CopyTo(block, 0x800);
        Check(!emitter.RateCarry, "A zero rate keeps the whole-rate path");
    }

    // E2: UV repeat from +0xA54 (+0x10 per slot), whatever the address mode.
    static void UvRepeat()
    {
        Check(TrinityParticles.Emitter.UvRepeat(0) == (1, 1) && TrinityParticles.Emitter.UvRepeat(1) == (2, 1) &&
              TrinityParticles.Emitter.UvRepeat(2) == (1, 2) && TrinityParticles.Emitter.UvRepeat(3) == (2, 2) &&
              TrinityParticles.Emitter.UvRepeat(4) == (0, 0) && TrinityParticles.Emitter.UvRepeat(-1) == (0, 0),
            "UV repeat tables {1,2,1,2} and {1,1,2,2}");
        var block = Block();
        block[0x9f8] = 0; block[0x9f9] = 0;          // slot 0 mirrored
        block[0xa64] = 3;                            // slot 1 repeat 2x2
        block[0x9f8 + 32] = 1; block[0x9f9 + 32] = 1; // slot 1 repeat address
        block[0x9fa + 32]=1;
        block[0x9f8 + 64]=3;
        block[0x9f9 + 64]=2;
        var textured=new TrinityParticles.Emitter(block,0);
        Check(textured.Sampler(0)==(0,0,false) && textured.Sampler(1)==(1,1,true) &&
              textured.Sampler(2)==(3,2,false), "Particle slots select independent wrap modes and filters");
        block[0x9fa + 64]=2;
        try { textured.Sampler(2); throw new Exception("Accepted an invalid particle sampler index"); }
        catch (System.IO.InvalidDataException) { }
        block[0x9fa + 64]=0;
        block[0xa74] = 0xff;                         // slot 2: no table entry, the bank value stays
        BitConverter.GetBytes(.5f).CopyTo(block, 0x3a0);
        var data = new TrinityParticles.Emitter(block, 0).StaticData;
        Check(F(data, 0x300) == 1 && F(data, 0x304) == 1, "A mirrored slot with option 0 repeats once");
        Check(F(data, 0x350) == 2 && F(data, 0x354) == 2, "Option 3 repeats twice on both axes");
        Check(F(data, 0x3a0) == .5f, "An option outside the table keeps the bank's extent");
    }

    // E4: a disabled axis carries no initial angle, random, spin or spin random.
    static void DisabledAxes()
    {
        var block = Block();
        block[0x8b0] = 1; block[0x8b2] = 1;
        foreach (int row in new[] { 0x700, 0x710, 0x720, 0x730 })
            for (int a = 0; a < 3; a++) BitConverter.GetBytes(.25f + a).CopyTo(block, row + 4 * a);
        var emitter = new TrinityParticles.Emitter(block, 0);
        var data = emitter.StaticData;
        foreach (int row in new[] { 0x700, 0x710, 0x720, 0x730 })
            Check(F(data, row) == .25f && F(data, row + 4) == 0 && F(data, row + 8) == 2.25f, "Only the disabled Y axis must be cleared");
        var init = emitter.InitialRotation;
        Check(init.x == .25f && init.y == 0 && init.z == 2.25f, "Initial rotation input must drop the disabled axis");
        var sample = new float[25];
        emitter.Sample(3, 1, sample);
        Check(sample[8] == 0 && sample[7] != 0 && sample[9] != 0, "The CPU sample must not spin a disabled axis");
    }

    // A particle in a mirrored frame turns the other way about Y and Z, and keeps its turn about X.
    static void MirroredSpin()
    {
        var block = Block();
        for (int a = 0; a < 3; a++) block[0x8b0 + a] = 1;
        for (int a = 0; a < 4; a++) BitConverter.GetBytes(1f + a).CopyTo(block, 0x720 + 4 * a);
        var data = new TrinityParticles.Emitter(block, 0).MoveUniforms();
        TrinityParticles.Emitter.MirrorSpin(data);
        Check(F(data, 0x720) == 1 && F(data, 0x724) == -2 && F(data, 0x728) == -3 && F(data, 0x72c) == 4, "Mirrored spin");
        Check(!TrinityParticles.MirrorsSpin(0) && TrinityParticles.MirrorsSpin(3), "Camera-facing particles keep their spin");
    }

    // E3: the two flag words and the random-pattern table.
    static void Flags()
    {
        var block = Block();
        Check(TrinityParticles.Emitter.RuntimeFlags(block, 0) == (0x20000001, 0x200),
            "Defaults: wave bit 1, 0x8AC 0 and follow type 0");
        block[0x7f1] = 1; block[0x9e7] = 16; block[0xa50] = 4; block[0xa60] = 2; block[0xa70] = 1;
        block[0x8ad] = 1; block[0x8af] = 1; block[0xa55] = 1; block[0xa66] = 1; block[0xa77] = 1;
        block[0x8b3] = 1; block[0x8ac] = 1; block[0x8b4] = 1; block[0x753] = 2;
        var (first, second) = TrinityParticles.Emitter.RuntimeFlags(block, 2 | 0x80);
        Check(first == (8 | 2 | 0x80 | 0x200 | 0x1000 | 0x10000 | 0x40000 | 0x80000 | 0x400000 | 0x8000000 | 0x10000000 | 0x40000000),
            "Flag word 0x50 bit for bit: " + first.ToString("x"));
        Check(second == (1 | 2 | 0x80 | 0x400), "Flag word 0x54: 0x8B4, fields and follow type 2: " + second.ToString("x"));
        block[0x9e7] = 0x30; block[0x8ac] = 2; block[0x753] = 0xff;
        (first, second) = TrinityParticles.Emitter.RuntimeFlags(block, 0);
        Check((first & 7) == 0 && (first & 0x60000000) == 0 && (second & 0xe00) == 0, "Out-of-table selectors set nothing");
        BitConverter.GetBytes(3f).CopyTo(block, 0x118);
        BitConverter.GetBytes(9).CopyTo(block, 0x124);
        var data = new TrinityParticles.Emitter(block, 0).StaticData;
        Check(F(data, 0x110) == 3 && BitConverter.ToInt32(data, 0x120) == 0 && BitConverter.ToInt32(data, 0x124) == 1 &&
              BitConverter.ToInt32(data, 0x128) == 2 && BitConverter.ToInt32(data, 0x12c) == 0,
            "A random pattern numbers its table and uses every entry");
        Check(BitConverter.ToInt32(data, 0x50) == first && BitConverter.ToInt32(data, 0x54) == second,
            "The static block carries both runtime words");
    }

    // E10: Galar's eye-distance fade (row 93) and size compensation (row 116) are centimetres.
    static void GalarDistances()
    {
        var rows = new byte[0x750];
        foreach (int at in new[] { 93 * 16, 93 * 16 + 4, 116 * 16, 116 * 16 + 4, 116 * 16 + 8 })
            BitConverter.GetBytes(50f).CopyTo(rows, at);
        TrinityParticles.Emitter.ConvertDepthBias(rows);
        Check(F(rows, 93 * 16) == .5f && F(rows, 93 * 16 + 4) == .5f && F(rows, 116 * 16) == .5f && F(rows, 116 * 16 + 4) == .5f,
            "Galar camera-distance fade and size compensation must use metres");
        Check(F(rows, 116 * 16 + 8) == 50f, "Unrelated lanes stay");
    }

    // E5: Violet's birth shapes.
    static void Shapes()
    {
        Func<float> Draws(params float[] values) { int i = 0; return () => values[i++ % values.Length]; }
        bool Near((float x, float y, float z) a, float x, float y, float z) =>
            Math.Abs(a.x - x) < 1e-4f && Math.Abs(a.y - y) < 1e-4f && Math.Abs(a.z - z) < 1e-4f;
        var block = Block();
        var emitter = new TrinityParticles.Emitter(block, 0);
        void Set(int at, float value) => BitConverter.GetBytes(value).CopyTo(block, at);
        var One = (1f, 1f, 1f);
        Set(0x85c, 2); Set(0x860, 3); Set(0x864, 4);

        // Same-divide circle: a burst (sequence 0) of five on a half arc
        // reaches both ends. The advancing counter (2) wraps at count - 1 on
        // a partial arc, so it never reaches the far end.
        block[0x838] = 2;
        BitConverter.GetBytes(5).CopyTo(block, 0x880);
        Set(0x840, MathF.PI);
        Check(Near(emitter.Birth(0, 5, 0, Draws(0), One).position, -2, 0, 0) && Near(emitter.Birth(2, 5, 0, Draws(0), One).position, 0, 0, 4) &&
              Near(emitter.Birth(4, 5, 0, Draws(0), One).position, 2, 0, 0) && Near(emitter.Birth(4, 5, 0, Draws(0), One).direction, 1, 0, 0),
            "A divided half arc runs from -90 to +90 degrees through +Z");
        BitConverter.GetBytes(2).CopyTo(block, 0x874);
        Check(Near(emitter.Birth(4, 1, 0, Draws(0), One).position, -2, 0, 0) && Near(emitter.Birth(3, 1, 0, Draws(0), One).position, 2 * MathF.Sin(MathF.PI / 4), 0, 4 * MathF.Cos(MathF.PI / 4)),
            "The advancing counter wraps at count - 1 on a partial arc");
        BitConverter.GetBytes(4).CopyTo(block, 0x880);
        Set(0x840, 2 * MathF.PI);
        Check(Near(emitter.Birth(0, 1, 0, Draws(.5f), One).position, 0, 0, -4) && Near(emitter.Birth(1, 1, 0, Draws(.5f), One).position, -2, 0, 0) &&
              Near(emitter.Birth(5, 1, 0, Draws(.5f), One).position, -2, 0, 0),
            "A divided ring starts opposite +Z and wraps after its count");
        Set(0x84c, .25f);
        Check(Near(emitter.Birth(0, 1, 0, Draws(.5f, 1), One).position, 2 * MathF.Sin(.25f - MathF.PI), 0, 4 * MathF.Cos(.25f - MathF.PI)),
            "Division jitter +0x84C spreads each division by up to its angle");
        Set(0x84c, 0);

        // Plain and filled circles and cylinders; +0x850 is the filled share.
        block[0x838] = 1;
        Check(Near(emitter.Birth(0, 1, 0, Draws(.5f), One).position, 0, 0, 4) && Near(emitter.Birth(0, 1, 0, Draws(.75f), One).position, 2, 0, 0),
            "A circle's arc is centred on its start angle");
        block[0x838] = 3;
        Set(0x850, 1);
        Check(Near(emitter.Birth(0, 1, 0, Draws(.5f, .25f), One).position, 0, 0, 2), "A filled disc takes radius sqrt(u)");
        Set(0x850, 0);
        Check(Near(emitter.Birth(0, 1, 0, Draws(.5f, .25f), One).position, 0, 0, 4), "A disc with no fill keeps its rim");
        Check(Near(emitter.Birth(0, 1, 0, Draws(.75f, .25f), One).direction, 1, 0, 0), "A disc launches along its ellipse normal");
        block[0x838] = 9;
        Set(0x850, 1);
        Check(Near(emitter.Birth(0, 1, 0, Draws(.5f, .25f, 1), One).position, 0, 3, 2), "A filled cylinder adds a height draw");

        // Spheres: the latitude cap and axis turn, the fill radius.
        block[0x838] = 7;
        Check(Near(emitter.Birth(0, 1, 0, Draws(.5f, 1, .25f), One).position, 0, 3 * .5f, 0), "A filled sphere takes radius 1 - fill + fill*sqrt(u)");
        Set(0x850, .5f);
        Check(Near(emitter.Birth(0, 1, 0, Draws(.5f, 1, .25f), One).position, 0, 3 * .75f, 0), "Half fill keeps the outer half of the radius");
        block[0x838] = 4;
        block[0x83a] = 1;
        block[0x83e] = 4;
        Set(0x844, MathF.PI / 2);
        Check(Near(emitter.Birth(0, 1, 0, Draws(.25f, 0), One).direction, 0, 0, 1), "A capped sphere turns its pole onto +Z");
        Check(Near(emitter.Birth(0, 1, 0, Draws(.25f, .999999f), One).direction, 1, 0, 0) || Math.Abs(emitter.Birth(0, 1, 0, Draws(.25f, .999999f), One).direction.z) < 1e-3f,
            "A half-sphere cap stops at its equator");
        (float, float, float)[] axes = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
        for (int axis = 0; axis < 6; axis++)
        {
            var x = TrinityParticles.AxisTurn(axis, (1, 0, 0));
            var y = TrinityParticles.AxisTurn(axis, (0, 1, 0));
            var z = TrinityParticles.AxisTurn(axis, (0, 0, 1));
            var cross = (x.y * y.z - x.z * y.y, x.z * y.x - x.x * y.z, x.x * y.y - x.y * y.x);
            Check(y == axes[axis] && Near(cross, z.x, z.y, z.z), "Axis " + axis + " must turn +Y onto its axis without a mirror");
        }
        block[0x83a] = 0;

        // Box surface and fill, rectangle, lines, point.
        block[0x838] = 10;
        Check(Near(emitter.Birth(0, 1, 0, Draws(.1f, .7f, 1, .5f, .5f), One).position, 2, 0, -4) &&
              Near(emitter.Birth(0, 1, 0, Draws(.9f, .2f, 0, .5f, 1), One).position, 2, 0, 4) &&
              Near(emitter.Birth(0, 1, 0, Draws(.5f, .7f, 0, .5f, 1), One).position, -2, -3, 4),
            "Box births pick a face, then a side");
        block[0x838] = 11;
        Set(0x850, 1);
        Check(Near(emitter.Birth(0, 1, 0, Draws(.5f, .5f, .25f, .75f, .9f, .9f, .9f), One).position, 1, .75f, 3), "A full box fill is the whole box");
        Set(0x850, 0);
        var shell = emitter.Birth(0, 1, 0, Draws(.5f, .5f, .5f, .5f, .9f, .9f, .9f), One).position;
        Check(Math.Abs(shell.x) > 1.99f || Math.Abs(shell.y) > 2.99f || Math.Abs(shell.z) > 3.99f, "No fill keeps births on the box surface");
        block[0x838] = 14;
        Check(Near(emitter.Birth(0, 1, 0, Draws(.2f, .6f, 1, 0), One).position, 2, 0, -4) && Near(emitter.Birth(0, 1, 0, Draws(.6f, .1f, 0, 0), One).position, 2, 0, -4),
            "A rectangle births on its XZ outline");
        block[0x838] = 12;
        Set(0x858, 2);
        Set(0x854, .5f);
        Check(Near(emitter.Birth(0, 1, 0, Draws(0), One).position, 0, 0, -1.5f) && Near(emitter.Birth(0, 1, 0, Draws(1), One).position, 0, 0, .5f) &&
              Near(emitter.Birth(0, 1, 0, Draws(0), One).direction, 0, 0, 1),
            "A line runs on Z and +0x854 moves its centre");
        Check(Near(emitter.Birth(0, 1, 0, Draws(0), (1f, 1f, 2f)).position, 0, 0, -3f),
            "The shape scale (EASS, static 0x868) lengthens the line before its centre moves");
        block[0x838] = 14;
        Check(Near(emitter.Birth(0, 1, 0, Draws(.2f, .6f, 1, 0), (3f, 1f, .5f)).position, 6, 0, -2),
            "The shape scale multiplies each extent");
        Set(0x868, 1); Set(0x86c, 2); Set(0x870, 3);
        Check(emitter.ShapeScaleAt(40) == (1f, 2f, 3f), "Without EASS keys the shape scale is static 0x868");
        block[0x838] = 12;
        block[0x838] = 13;
        Set(0x854, 0);
        BitConverter.GetBytes(5).CopyTo(block, 0x888);
        Check(Near(emitter.Birth(0, 1, 0, Draws(0), One).position, 0, 0, -1) && Near(emitter.Birth(3, 1, 0, Draws(0), One).position, 0, 0, .5f) &&
              Near(emitter.Birth(4, 1, 0, Draws(0), One).position, 0, 0, 1),
            "A divided line spaces its divisions end to end");
        block[0x838] = 0;
        var point = emitter.Birth(0, 1, 0, Draws(.3f, .6f), One);
        Check(Near(point.position, 0, 0, 0) && Math.Abs(point.direction.x * point.direction.x + point.direction.y * point.direction.y +
              point.direction.z * point.direction.z - 1) < 1e-4f, "A point births at the centre with a random unit direction");
    }
}
