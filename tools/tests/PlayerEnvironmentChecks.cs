// Authored host for the real player option, argument, picker and conversion-GC code; no game or Unity runtime inputs.
using System;
using System.IO;
using System.Linq;
using PcPlatform;

namespace UnityEngine
{
    public enum RuntimePlatform { Android, LinuxPlayer, OSXPlayer, IPhonePlayer }
    public enum RuntimeInitializeLoadType { SubsystemRegistration, BeforeSceneLoad }
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType value) { } }
    public static class Application
    {
        public static RuntimePlatform platform = RuntimePlatform.LinuxPlayer;
        public static string persistentDataPath, identifier = "org.lustre.authored.environment";
        public static bool isEditor, isMobilePlatform;
        public static void LowMemory() => lowMemory?.Invoke();
        public static event Action lowMemory;
        public static void Quit(int code) => throw new Exception("Unexpected Quit");
    }
    public static class Debug { public static void Log(object value) { } public static void LogWarning(object value) { } }
}
namespace UnityEngine.Scripting
{
    public static class GarbageCollector
    {
        public enum Mode { Enabled, Disabled, Manual }
        public static Mode GCMode = Mode.Enabled;
        public static ulong incrementalTimeSliceNanoseconds = 123;
    }
}
namespace UnityEngine.Profiling
{
    public static class Profiler
    {
        public static ulong GetMonoHeapSizeLong() => 0;
        public static ulong GetMonoUsedSizeLong() => 0;
    }
}
namespace PcPlatform
{
    static class PcStageLog { public static (string What, string Where)? Stopped => null; }
    static class PcTarget { public static bool Phone => UnityEngine.Application.platform is UnityEngine.RuntimePlatform.Android or UnityEngine.RuntimePlatform.IPhonePlayer; }
    public static class PcMainThread { public static T Run<T>(Func<T> action, T fallback) => action(); public static void Post(Action action) => action(); }
}
public static class PlayerEnvironmentChecks
{
    static string Value() => PcEnvironment.Get("MANAGED_ENV_TEST") is string value ? "VALUE:" + value : "UNSET";
    static void GalarLocatorChecks()
    {
        // Equal rest position, different joint basis. The translated
        // attachment must land at the same point in both model spaces.
        PcConvert.TrinityModel.Bone Bone(string name,int parent,double x,double y,double angle=0)=>
            new() { Name=name,Parent=parent,Translation=new[]{x,y,0d},
                Rotation=PcConvert.TrinityModel.Rotation(new[]{0d,0d,angle}) };
        var source=new PcConvert.TrinityModel();
        source.Bones.Add(Bone("Spine2",-1,0,40,Math.PI/2));
        source.Bones.Add(Bone("EffCenter01",0,5,0));
        source.Bones.Add(Bone("EffFront01",0,2,0));
        var target=new PcConvert.TrinityModel();
        target.Bones.Add(Bone("spine_02",-1,0,40));
        var packet=PcConvert.GalarLocators.Capture(source,1.5f).Encode();
        var donor=PcConvert.GalarLocators.Decode(packet);
        var points=donor.Bind(target);
        if (points.Count!=2 || points["EffCenter01"].parent!=0 ||
            (points["EffCenter01"].offset-new System.Numerics.Vector3(0,5,0)).Length()>1e-5f ||
            (points["EffFront01"].offset-new System.Numerics.Vector3(0,2,0)).Length()>1e-5f ||
            PcConvert.NatDexMoveMedia.SignatureFit(donor.Ratio,1.5f)!=1 ||
            PcConvert.NatDexMoveMedia.SignatureFit(donor.Ratio,.5f)!=3 ||
            PcConvert.GalarLocators.Name(3)!="EffCenter01" || PcConvert.GalarLocators.Name(15)!="EffCenter01" ||
            PcConvert.GalarLocators.Name(5)!="EffFront01" || PcConvert.GalarLocators.Name(1)!=null)
            throw new Exception("Shield locators must retain authored offsets and apply the battle ratio only once");
        var min=new System.Numerics.Vector3(-7,-2,-4);
        var max=new System.Numerics.Vector3(9,12,8);
        var front=new System.Numerics.Vector3(3,4,5);
        if (PcConvert.GalarLocators.Box(30,min,max,front)!=new System.Numerics.Vector3(3,4,8) ||
            PcConvert.GalarLocators.Box(31,min,max,null)!=new System.Numerics.Vector3(1,5,8) ||
            PcConvert.GalarLocators.Box(32,min,max,null)!=new System.Numerics.Vector3(1,5,2) ||
            PcConvert.GalarLocators.Box(33,min,max,null)!=new System.Numerics.Vector3(0,-2,0) ||
            PcConvert.GalarLocators.Box(34,min,max,null)!=new System.Numerics.Vector3(1,-2,8) ||
            PcConvert.GalarLocators.Box(30,min,max,null)!=null || donor.Box(31,null)!=null)
            throw new Exception("Shield front and ground anchors must preserve the source box axes");
        target.Bones.Add(Bone("Spine2",-1,0,40));
        if (donor.Bind(target).Count!=0) throw new Exception("Ambiguous Shield parents must not bind");
        target.Bones.RemoveAt(1);
        target.Bones[0].Translation[1]=41;
        if (donor.Bind(target).Count!=0) throw new Exception("Unrelated Shield rest poses must not bind");
        try { PcConvert.GalarLocators.Decode(packet[..^1]); throw new Exception("Truncated Shield locator accepted"); }
        catch (EndOfStreamException) {}
        BitConverter.GetBytes(float.NaN).CopyTo(packet,4);
        try { PcConvert.GalarLocators.Decode(packet); throw new Exception("Bad Shield scale accepted"); }
        catch (InvalidDataException) {}
    }

    static void GalarFieldScales()
    {
        // Synthetic PRMB with separate node, value and field-name arrays.
        byte[] b=new byte[1400];
        int pos=4;
        void Word(int at,int value)=>BitConverter.GetBytes(value).CopyTo(b,at);
        int Table(int at,params int[] values)
        {
            int n=values.Length;
            int start=pos+4+2*n;
            Word(at,start-at);
            Word(pos,(4+2*n)|((4+4*n)<<16));
            Word(start,start-pos);
            for (int i=0;i<n;i++)
            {
                BitConverter.GetBytes((short)(4+4*i)).CopyTo(b,pos+4+2*i);
                Word(start+4+4*i,values[i]);
            }
            pos=start+4+4*n;
            return start+4;
        }
        int Vector(int at,int count)
        {
            Word(at,pos-at);
            Word(pos,count);
            int first=pos+4;
            pos=first+4*count;
            return first;
        }
        // Synthetic four-metre bind box with an authored two-metre
        // reference height, to distinguish geometry from source scale.
        Table(0,0,0,0,0,0,0,0,0,BitConverter.SingleToInt32Bits(200f),BitConverter.SingleToInt32Bits(150f));
        if (PcConvert.NatDexMoveMedia.GalarSignatureFit(b,true,1,4)!=.75f ||
            PcConvert.NatDexMoveMedia.GalarSignatureFit(b,true,.5f,4)!=1.5f ||
            PcConvert.NatDexMoveMedia.GalarSignatureFit(b,false,.5f,4)!=.75f)
            throw new Exception("Shield signature actors must compensate parent scale exactly once");
        var travel=new byte[60];
        travel[9*4]=1;
        if (PcConvert.NatDexMoveMedia.GalarTravelFlags(travel)!=(false,true))
            throw new Exception("Shield travel must rotate a relative offset independently of facing");
        travel[9*4]=0;
        travel[8*4]=travel[10*4]=1;
        if (PcConvert.NatDexMoveMedia.GalarTravelFlags(travel)!=(true,false))
            throw new Exception("Shield travel must not rotate the offset when only facing changes");
        try { PcConvert.NatDexMoveMedia.GalarTravelFlags(travel[..^1]); throw new Exception("Truncated travel accepted"); }
        catch (InvalidDataException) {}
        pos=4;
        var root=Table(0,0,0,0);
        int nodes=Vector(root,7),values=Vector(root+4,6),schema=Vector(root+8,1);
        int row=Table(nodes,-1,0,-1,0);
        int columns=Vector(row+4,6),names=Vector(Table(schema,0,0)+4,6);
        var keys=new[]{"monsno","formno","sex","gType","adjustScale","camAdjustScale"};
        int[] fields={19,3,0,0,BitConverter.SingleToInt32Bits(2.5f),BitConverter.SingleToInt32Bits(1.75f)};
        for (int i=0;i<6;i++)
        {
            Word(columns+i*4,i+1);
            Table(nodes+(i+1)*4,0,0,i,-1);
            Table(Table(values+i*4,i<4 ? 1 : 2,0)+4,fields[i]);
            BitConverter.GetBytes(PcConvert.TrinityArchive.Hash(keys[i])).CopyTo(b,Table(names+i*4,0,0));
        }
        var split=PcConvert.GalarScale.Overrides(b)[(19,3)];
        if (PcConvert.GalarScale.Factors(2f)!=(1.5f,1.5f) ||
            PcConvert.GalarScale.Factors(2f,split.effect,split.camera)!=(2.5f,1.75f) ||
            PcConvert.GalarScale.Factors(2f,-1,split.camera)!=(1.5f,1.75f))
            throw new Exception("Shield must resolve independent camera and actor scale overrides");
        // Opposing actors at diagonal marks must face each other. Cross
        // zero by the short path but retain the scripted extra revolution.
        if (Math.Abs(PcConvert.GalarScale.FaceNode(180,1,-1,0)-135)>1e-4f ||
            Math.Abs(PcConvert.GalarScale.FaceNode(0,-1,1,0)+45)>1e-4f ||
            Math.Abs(PcConvert.GalarScale.FaceNode(350,1,1,0)-405)>1e-4f ||
            Math.Abs(PcConvert.GalarScale.FaceNode(180,1,-1,360)+225)>1e-4f)
            throw new Exception("Shield target yaw lost the nearest heading or an explicit revolution");
        var pivot=System.Numerics.Vector3.UnitY;
        var turn=PcConvert.GalarScale.NodeTurn(default,new System.Numerics.Vector3(-20,0,0),true,true,pivot,.5f);
        var raised=System.Numerics.Vector3.Transform(pivot,turn.rotation);
        if ((raised+turn.shift-pivot).Length()>1e-5f || Math.Abs(raised.Z-MathF.Sin(MathF.PI/18))>1e-5f)
            throw new Exception("Shield relative turn must mirror pitch and hold the named pivot");
        var facing=new System.Numerics.Vector3(0,180,0);
        var sweep=PcConvert.GalarScale.NodeTurn(facing,new System.Numerics.Vector3(0,15,0),true,false,default,1);
        var slash=PcConvert.GalarScale.NodeTurn(facing,new System.Numerics.Vector3(0,185,0),false,true,default,1);
        if (sweep.shift!=default || slash.shift!=default ||
            Math.Abs(System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ,sweep.rotation).X-MathF.Sin(MathF.PI/12))>1e-5f ||
            Math.Abs(System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ,slash.rotation).X-MathF.Sin(MathF.PI/36))>1e-5f)
            throw new Exception("Shield origin turn must distinguish relative yaw from absolute impact facing");
        var begin=PcConvert.GalarScale.Orbit(3,4,-60,9,0);
        var quarter=PcConvert.GalarScale.Orbit(0,1,-60,9,.25f);
        var end=PcConvert.GalarScale.Orbit(3,4,-60,9,1.1f);
        if (begin!=(3f,4f) || Math.Abs(quarter.x+MathF.Sin(MathF.PI/48))>1e-5f ||
            Math.Abs(end.x-(1.5f-2*MathF.Sqrt(3)))>1e-5f || Math.Abs(end.z-(2+1.5f*MathF.Sqrt(3)))>1e-5f ||
            PcConvert.NatDexMoveMedia.GalarTaskEnd(123,200)!=199)
            throw new Exception("Shield orbit must preserve aim and radius through the last whole task tick");
        Word(columns,100);
        try { PcConvert.GalarScale.Overrides(b); throw new Exception("Invalid Shield parameter index accepted"); }
        catch (InvalidDataException) {}
        var packet=new byte[20];
        using (var output=new BinaryWriter(new MemoryStream(packet)))
        {
            output.Write(1); output.Write(1); output.Write((ushort)19); output.Write((ushort)3);
            output.Write(split.effect); output.Write(split.camera);
        }
        if (PcConvert.GalarScale.Find(packet,19,3)!=split || PcConvert.GalarScale.Find(packet,19,0)!=null ||
            PcConvert.GalarScale.Find(packet[..^1],19,3)!=null)
            throw new Exception("Shield scale packet must match the exact form and reject a partial record");

        // Distinct grids for singles, doubles and opposite sides.
        b=new byte[8192];
        pos=4;
        int rules=Vector(Table(0,0,0,0)+8,2);
        int Bits(float value)=>BitConverter.SingleToInt32Bits(value);
        int[] grids={Table(rules,0,0,0),Table(rules+4,0,0,0)};
        for (int rule=0;rule<2;rule++)
        for (int field=0;field<3;field++)
        {
            int rows=Vector(grids[rule]+4*field,6);
            for (int near=0;near<6;near++)
            {
                int cols=Vector(Table(rows+4*near,0),6);
                for (int far=0;far<6;far++)
                {
                    int cell=cols+4*far;
                    if (field==2) Word(cell,Bits(20+60*rule+10*near+far));
                    else Table(cell,Bits(100*near),Bits(100*far),Bits(100*(field+1)));
                }
            }
        }
        var legacy=new byte[32];
        packet.CopyTo(legacy,0);
        BitConverter.GetBytes(2).CopyTo(legacy,4);
        packet[8..].CopyTo(legacy,20);
        legacy[22]=4;
        var placed=PcConvert.GalarScale.WithResetViews(legacy,new byte[]{1,3},b);
        var home=PcConvert.GalarScale.ResetView(placed,19,3,19,4,true);
        var away=PcConvert.GalarScale.ResetView(placed,19,3,19,4,false);
        if (home?.eye!=new System.Numerics.Vector3(-1,3,1) || home?.aim!=new System.Numerics.Vector3(-1,3,2) ||
            home?.lens!=33 || away?.lens!=51 || away?.eye!=new System.Numerics.Vector3(-3,1,1) ||
            PcConvert.GalarScale.Find(placed,19,4)!=split)
            throw new Exception("Shield reset must index near then far and convert camera points exactly once");
        if (PcConvert.GalarScale.ResetView(legacy,19,3,19,4,true)!=null ||
            PcConvert.GalarScale.ResetView(placed,19,3,19,0,true)!=null ||
            PcConvert.GalarScale.ResetView(placed[..^1],19,3,19,4,true)!=null)
            throw new Exception("Unresolved Shield resets must retain the host view");
        var rivals=new[]{(0,0),(19,3)};
        var singles=placed[..^(36*28)];
        singles[0]=2;
        if (PcConvert.GalarScale.ResetView(placed,19,3,19,4,true,rivals)?.lens!=111 ||
            PcConvert.GalarScale.ResetView(placed,19,3,19,4,false,rivals)?.lens!=93 ||
            PcConvert.GalarScale.ResetView(placed,19,3,19,3,true,new[]{(19,4),(19,3)})?.lens!=93 ||
            PcConvert.GalarScale.ResetView(placed,19,3,19,4,true,new[]{(0,0),(0,0)})?.lens!=111 ||
            PcConvert.GalarScale.ResetView(placed,19,3,19,4,true,new[]{(19,0),(0,0)})!=null ||
            PcConvert.GalarScale.ResetView(singles,19,3,19,4,true,rivals)!=null ||
            PcConvert.GalarScale.ResetView(singles,19,3,19,4,true)?.lens!=33)
            throw new Exception("Coaching must use the largest visible class per side in the doubles grid");
        // The slot geometry is independent of the camera grid.
        b=new byte[4096];
        pos=4;
        rules=Vector(Table(0,0),2);
        for (int rule=0;rule<2;rule++)
        {
            int fieldSlots=Table(rules+rule*4,0,0);
            int marks=Vector(fieldSlots,2+2*rule);
            int bearings=Vector(fieldSlots+4,2+2*rule);
            for (int i=0;i<2+2*rule;i++)
            {
                Word(bearings+4*i,12+i+rule);
                int positions=Vector(Table(marks+4*i,0),6);
                for (int k=0;k<6;k++) Table(positions+k*4,Bits(i*100),Bits(k*100),Bits((1-i+rule)*100));
            }
        }
        var slots=PcConvert.GalarScale.WithBattleMarks(placed,b);
        var nearMark=PcConvert.GalarScale.BattleMark(slots,19,3,0,false);
        var farMark=PcConvert.GalarScale.BattleMark(slots,19,4,1,false);
        var partnerMark=PcConvert.GalarScale.BattleMark(slots,19,4,2,true);
        if (partnerMark?.position!=new System.Numerics.Vector3(-2,3,0) || partnerMark?.yaw!=-15 ||
            PcConvert.GalarScale.BattleMark(slots,19,4,2,false)!=null ||
            PcConvert.GalarScale.BattleMark(slots,19,4,4,true)!=null ||
            PcConvert.GalarScale.DoublesView(slots,new[]{(19,3),(0,0),(19,4),(19,3)})?.lens!=111 ||
            PcConvert.GalarScale.DoublesView(slots,new[]{(0,0),(19,3),(19,3),(19,4)})?.lens!=93)
            throw new Exception("Shield doubles needs per-slot marks and the larger class on each side");
        if (nearMark?.position!=new System.Numerics.Vector3(0,1,1) || nearMark?.yaw!=-12 ||
            farMark?.position!=new System.Numerics.Vector3(-1,3,0) || farMark?.yaw!=-13 ||
            PcConvert.GalarScale.BattleMark(placed,19,3,0,false)!=null ||
            PcConvert.GalarScale.BattleMark(slots[..^1],19,3,0,false)!=null ||
            PcConvert.GalarScale.ResetView(slots,19,3,19,4,true)!=home)
            throw new Exception("Shield must place and face each size class independently of the camera");

        var cup=new byte[280];
        cup[260]=1;
        byte[] recipient={1,0,0,0,5,0,0,0};
        var teaEvents=new (int,int,ulong,ReadOnlyMemory<byte>,int,bool)[]{
            (0,60,PcConvert.TrinityArchive.Hash("ParticleCreate"),new byte[280],0,false),
            (1,60,PcConvert.TrinityArchive.Hash("ParticleCreate"),cup,5,false),
            (1,1,PcConvert.TrinityArchive.Hash("ParticleMoveRelativePoke"),recipient,5,false),
            (1,1,PcConvert.TrinityArchive.Hash("ParticleRotatePoke"),recipient,5,false),
            (2,3,PcConvert.TrinityArchive.Hash("ParticleScale"),new byte[20],5,false),
            (2,3,PcConvert.TrinityArchive.Hash("PokemonSpMoveShake"),new byte[28],5,false)};
        var tea=PcConvert.NatDexMoveMedia.TeatimeTargets(teaEvents);
        var teaPairs=PcConvert.NatDexMoveMedia.TeatimeTargets(teaEvents,new[]{2,5});
        if (teaPairs.Count!=18 || teaPairs.Select(k=>k.group).Distinct().Count()!=5 ||
            !teaPairs.Where(k=>k.command==PcConvert.TrinityArchive.Hash("ParticleMoveRelativePoke"))
                .Select(k=>BitConverter.ToInt32(k.payload.Span)).OrderBy(x=>x).SequenceEqual(new[]{0,1,2,5}))
            throw new Exception("Teatime missed a partner or repeated shared effects");
        if (tea.Count!=10 || tea.Count(k=>k.group==~5)!=4 || recipient[0]!=1 ||
            tea[4].payload.Span[0]!=0 || tea[4].payload.Span[4]!=5 || tea[6].payload.Span[0]!=0)
            throw new Exception("Teatime needs both cup targets, one background and no duplicated actor shake");
        if (PcConvert.GalarScale.CutLens(0,49,false,home?.lens)!=33 ||
            PcConvert.GalarScale.CutLens(0,49,true,home?.lens)!=49 ||
            PcConvert.GalarScale.CutLens(0,49,false,null)!=49 ||
            PcConvert.GalarScale.CutLens(28,49,false,home?.lens)!=28)
            throw new Exception("Only the opening zero-lens cut inherits the stage lens");
        placed[32]=6;
        if (PcConvert.GalarScale.ResetView(placed,19,3,19,4,true)!=null)
            throw new Exception("Invalid Shield camera size must not alias another row");
    }
    // Synthetic light record with separate scalar and colour vectors. Exercise the actual
    // reader too: testing Block with an already populated dictionary missed the empty tints.

    static void ZaPostColours()
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(20);
        foreach (short n in new short[]{14,12,0,0,0,4,8,0}) w.Write(n);
        w.Write(16); w.Write(8); w.Write(0);
        void Bank(params (string key, float[] values)[] rows)
        {
            w.Write(rows.Length);
            long slot = stream.Position;
            foreach (var row in rows) w.Write(0);
            foreach (var (key, values) in rows)
            {
                long header = stream.Position;
                stream.Position = slot;
                w.Write(checked((int)(header + 8 - slot)));
                slot += 4;
                stream.Position = header;
                w.Write((short)8); w.Write((short)(8 + 4 * values.Length)); w.Write((short)4); w.Write((short)8);
                w.Write(8); w.Write(4 + 4 * values.Length);
                foreach (float f in values) w.Write(f);
                w.Write(key.Length); w.Write(System.Text.Encoding.ASCII.GetBytes(key)); w.Write((byte)0);
                while (stream.Position % 4 != 0) w.Write((byte)0);
            }
        }
        // Patch the second vector offset after writing the first bank.
        Bank(("PfxLensFlareIntensity", new[]{3f}), ("ScreenCircleInPos", new[]{.7f}));
        long colours = stream.Position;
        stream.Position = 28;
        w.Write(checked((int)(colours - 28)));
        stream.Position = colours;
        Bank(("PfxLensFlareTintOverall", new[]{1f, .25f, 0f, .5f}),
             ("PfxLensFlareTintColor6", new[]{.1f, .2f, .3f, .4f}),
             ("ScreenCircleInColor", new[]{.4f, .3f, .2f, .1f}),
             ("ScreenCircleOutColor", new[]{.15f, .35f, .55f, .75f}));
        var block = PcConvert.ZaPostChain.Block(PcConvert.ZaPostChain.ReadGlobal(new PcConvert.TrinityTable(stream.ToArray())));
        void Check(int offset, params float[] expected)
        {
            for (int i=0; i<expected.Length; i++)
                if (BitConverter.ToSingle(block, offset + i*4) != expected[i])
                    throw new Exception($"Z-A light colour mismatch at {offset:x}, lane {i}");
        }
        Check(0x320, .4f, .3f, .2f, .7f);
        Check(0x330, .15f, .35f, .55f, .75f);
        Check(0x380, 1f, .25f, 0f, 1.5f);
        Check(0x3f0, .1f, .2f, .3f, .4f);
    }

    static void GalarAudioBanks()
    {
        static string[] Candidates(string name)=>PcConvert.NatDexMoveMedia.GalarEventBanks(name).ToArray();
        if (!Candidates("Play_eg701_007_shock").SequenceEqual(new[]{"eg701_007","eg701_007_Ri","eg701","eg701_Ri"}) ||
            !Candidates("Play_eg701_0192_Ally_Ri").Contains("eg701_0192_Ri") ||
            !Candidates("Play_ew321_Ally_3d").SequenceEqual(new[]{"ew321","ew321_Ri"}) ||
            Candidates("Play_ew_fog_on").Single()!="Battle_System_Flow" ||
            Candidates("Play_eg_wall").Single()!="Battle_System_Flow" ||
            Candidates("Play_eg../701_8").Any() || Candidates("Play_ew12/3_bad").Any() ||
            Candidates("Other_eg701_12").Any())
            throw new Exception("Galar sound events must retain their own bank family and original numeric spelling");
    }

    static void GalarColour()
    {
        if (Math.Abs(PcConvert.NatDexMoveMedia.GalarAxis(1,6,120,true)-7)>.0001f ||
            PcConvert.NatDexMoveMedia.GalarAxis(1,6,120,false)!=1 ||
            PcConvert.NatDexMoveMedia.GalarAxis(1,6,-100,true)!=-4)
            throw new Exception("Galar relative axis mask / signed rate");
        // Owner sequences 778 and 781 queue pans before a reset at tick zero.
        if (!PcConvert.NatDexMoveMedia.GalarResetKeepsTween(0,0,PcConvert.NatDexMoveMedia.GalarTaskEnd(0,75)) ||
            !PcConvert.NatDexMoveMedia.GalarResetKeepsTween(0,0,PcConvert.NatDexMoveMedia.GalarTaskEnd(0,49)) ||
            PcConvert.NatDexMoveMedia.GalarResetKeepsTween(0,0,0) ||
            PcConvert.NatDexMoveMedia.GalarResetKeepsTween(74,74,74) ||
            PcConvert.NatDexMoveMedia.GalarResetKeepsTween(2,8,74))
            throw new Exception("Shield instant resets must not cancel an active camera task");
        if (PcConvert.NatDexMoveMedia.GalarEyeOffset(3,-1,2,.25f,true)!=-.75f ||
            PcConvert.NatDexMoveMedia.GalarEyeOffset(3,-1,2,.25f,false)!=-1 ||
            PcConvert.NatDexMoveMedia.GalarEyeOffset(1,2,2,.25f,true)!=2)
            throw new Exception("Galar ground flag / final eye height after shake");
        // Group numbers do not narrow the actor selectors. The last two
        // slots are inclusive ranges, including a one-element range.
        var stencil=new PcConvert.GalarStencil(new[]{1,99,99,2,98,98,3,4,4,4,7,9}
            .SelectMany(BitConverter.GetBytes).ToArray());
        if (!stencil.Matches(1,0) || !stencil.Matches(2,1) || stencil.Matches(3,3) || !stencil.Matches(3,4) ||
            stencil.Matches(3,5) || !stencil.Matches(4,7) || !stencil.Matches(4,9) || stencil.Matches(4,10) ||
            default(PcConvert.GalarStencil).Matches(1) || stencil.Matches(0))
            throw new Exception("Shield background stencil selectors");
        // A particle range remains active for banks created after Enable
        // (Shield). It must neither mark adjacent charge banks nor
        // restrict an actor selector to its first two slots in doubles.
        var active=new PcConvert.GalarStencil(new[]{1,0,1,4,13,15,0,0,96,0,0,0}
            .SelectMany(BitConverter.GetBytes).ToArray());
        var banks=new[]{22,6,20,12,13,14};
        if (!Enumerable.Range(0,4).All(slot=>active.Matches(1,slot)) || active.Matches(2) ||
            !banks.Where(group=>active.Matches(4,group)).SequenceEqual(new[]{13,14}) ||
            !active.Matches(4,15) || active.Matches(4,16) || active.Matches(3,14))
            throw new Exception("Shield actor coverage and delayed particle selection");
        try { _=new PcConvert.GalarStencil(new byte[44]); throw new Exception("Short stencil selector accepted"); }
        catch (InvalidDataException) { }

        // Synthetic SESD payload, independent of any supplied battle data.
        var values=new[]{3f,4f,5f,.25f,.5f,-.25f,2f,.5f,.25f,4000f,.5f};
        byte[] payload=new byte[60];
        Buffer.BlockCopy(values,0,payload,0,44);
        BitConverter.GetBytes(1).CopyTo(payload,44);
        var key=PcConvert.GalarCorrection.Parse(payload);
        var original=new PcConvert.GalarCorrection((1,1,1),(0,0,0),1,1,1,6000,0,false);
        var mid=original.Sample(key.value,original,key.reset,key.ease,.5f);
        if (!mid.Invert || mid.Scale!=(2f,2.5f,3f) || mid.Bias!=(.125f,.25f,-.125f) ||
            mid.Brightness!=1.5f || mid.Saturation!=.75f || mid.Contrast!=.625f || mid.Temperature!=5000 || mid.Sepia!=.25f ||
            !original.Sample(key.value,original,false,0,0).Invert)
            throw new Exception("Shield correction must invert immediately and interpolate each channel independently");
        BitConverter.GetBytes(1).CopyTo(payload,56);
        key=PcConvert.GalarCorrection.Parse(payload);
        var reset=mid.Sample(key.value,original,key.reset,key.ease,.5f);
        if (reset.Invert || reset.Brightness!=1.25f || reset.Temperature!=5500 ||
            !mid.Sample(key.value,original,key.reset,key.ease,1).Equals(original) ||
            PcConvert.NatDexMoveMedia.GalarTaskEnd(9,16)!=15 || PcConvert.NatDexMoveMedia.GalarTaskEnd(9,10)!=9)
            throw new Exception("Shield reset must interpolate to the scene values in whole two-tick frames");
        // Independent CIE xyY -> XYZ -> Rec.709 matrix reference points.
        (float r,float g,float b) Scale(float kelvin)=>new PcConvert.GalarCorrection(
            (1,1,1),(0,0,0),1,1,1,kelvin,0,false).RenderScale();
        var warm=Scale(3000);
        var blue=Scale(25000);
        if (Scale(6500)!=(1f,1f,1f) || Scale(0)!=Scale(2000) || Scale(50000)!=blue ||
            Math.Abs(warm.r-1.770089f)>.00001f || Math.Abs(warm.g-.845913f)>.00001f ||
            Math.Abs(warm.b-.257964f)>.00001f || Math.Abs(blue.r-.671507f)>.00001f ||
            Math.Abs(blue.g-1.006099f)>.00001f || Math.Abs(blue.b-1.908258f)>.00001f ||
            Math.Abs(Scale(4500).b-.612318f)>.00001f || Math.Abs(mid.RenderScale().r-2*Scale(5000).r)>.00001f)
            throw new Exception("Galar temperature must multiply the authored scale once, including both clamp limits");
        try { PcConvert.GalarCorrection.Parse(new byte[56]); throw new Exception("Short correction accepted"); }
        catch (InvalidDataException) { }
        BitConverter.GetBytes(float.NaN).CopyTo(payload,4);
        try { PcConvert.GalarCorrection.Parse(payload); throw new Exception("Invalid correction accepted"); }
        catch (InvalidDataException) { }
    }

    static void CheckParticleRetry()
    {
        string mods=Path.Combine(Path.GetTempPath(),"lustre_retry_"+Guid.NewGuid().ToString("N"));
        string pack=Path.Combine(mods,"m","NatDex","Moves","851");
        string bundle=Path.Combine(pack,"particles.bundle");
        Directory.CreateDirectory(pack);
        try
        {
            // Cover an import predating coverage reports, then a prior success.
            foreach (bool previous in new[]{false,true})
            {
                File.WriteAllText(bundle,"previous");
                PcConvert.MoveBundleUpgrade.WriteStamp(pack);
                if (previous)
                    PcConvert.TrinityPresentation.WriteShaderReport(bundle,new[]{"Moves/851/particles.bundle: 7/7 programs converted"});
                PcConvert.TrinityPresentation.BeginShaderBundle(bundle);
                try
                {
                    _=new PcConvert.TrinityParticles(new byte[4]);
                    throw new Exception("Short particle archive accepted");
                }
                catch (InvalidDataException) { }
                var report=PcConvert.TrinityPresentation.CoverageReport(mods).ToArray();
                if (File.Exists(bundle) || PcConvert.MoveBundleUpgrade.StampOf(pack)!=0 ||
                    PcConvert.MoveBundleUpgrade.Stale(System.IO.Directory.GetDirectories(mods)).Single().folder!=pack ||
                    report.Length!=2 || !report[0].Contains("shader conversion incomplete") || !report[1].Contains("1 incomplete"))
                    throw new Exception("Invalid bank lost its retry marker or kept its old coverage");
            }
            File.WriteAllText(bundle,"rebuilt");
            PcConvert.TrinityPresentation.WriteShaderReport(bundle,new[]{"Moves/851/particles.bundle: 2/2 programs converted"});
            PcConvert.MoveBundleUpgrade.WriteStamp(pack);
            if (PcConvert.MoveBundleUpgrade.Stale(System.IO.Directory.GetDirectories(mods)).Count!=0 ||
                PcConvert.TrinityPresentation.CoverageReport(mods).Last()!="Shader coverage total: 2/2 programs converted in 1 packs")
                throw new Exception("Successful conversion did not replace incomplete coverage");
        }
        finally { Directory.Delete(mods,true); }
    }

    public static void Main(string[] args)
    {
        PcConvert.TrinityColorFits.Folder = () => Environment.GetEnvironmentVariable("COLOUR_FITS");
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);   // (the test reads UTF-8 whatever the console code page)
        switch (args[0])
        {
            case "type-starts":
            {
                // the values a type starts with, one type after the other: a class in several files must not count on their order
                int types=0;
                foreach (var type in typeof(PcConvert.NatDexImport).Assembly.GetTypes())
                {
                    if (type.Namespace!="PcConvert" || type.TypeInitializer==null || type.ContainsGenericParameters) continue;
                    types++;
                    System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                }
                Console.Write(types>50 ? "ok" : "only "+types+" types");
                break;
            }
            case "save_import": SaveRecoveryChecks.OtherWindow(args[1], args[2], int.Parse(args[3])); return;
            case "save_endless": SaveRecoveryChecks.Endless(args[1], int.Parse(args[2])); return;
            case "save_after": SaveRecoveryChecks.AfterKill(args[1], int.Parse(args[2])); return;
            case "save_recovery": SaveRecoveryChecks.Run(args[1]); return;
            case "pace": PaceChecks.Run(); Console.Write("ok"); return;
            case "progress": ProgressChecks.Go(); Console.Write("ok"); return;
            case "alpha": AlphaChecks.Run(); Console.Write("ok"); return;
            case "rifts": Console.Write(RiftChecks.Run()); return;
            case "lively": Console.Write(LivelyChecks.Run(args[1])); return;
            case "trainer_outfit":
            {
                const string mesh = "trainer_02_baseSkin";
                string key = PcConvert.TrainerSkin.PrefetchKey("a", mesh);
                if (PcConvert.TrainerSkin.BundleName(mesh) != "trainer_02" ||
                    key == PcConvert.TrainerSkin.PrefetchKey("b", mesh) ||
                    key == PcConvert.TrainerSkin.PrefetchKey("a", "trainer_03_baseSkin"))
                    throw new Exception("Outfit prefetch must match the resolved bundle and mesh");
                foreach (string bad in new[] { "_baseSkin", "trainer", "../trainer_baseSkin", "a/b_baseSkin" })
                {
                    try { PcConvert.TrainerSkin.BundleName(bad); }
                    catch (InvalidDataException) { continue; }
                    throw new Exception("Invalid outfit accepted");
                }
                Console.Write("ok");
                return;
            }
            case "linux_audio_recovery":
                LinuxAudioChecks.Run();
                Console.Write("ok");
                return;
            case "battle_scratch":
                PcMegaSequence.CheckScratch();
                return;
            case "tera_media":
                {
                    var selectCut=("Camera_trtl","Camera/SelectThis",2);
                    if (PcConvert.TeraScene.CameraRelease(new[]{selectCut,("CAM","Camera/SelectThis",19)},20)!=19 ||
                        PcConvert.TeraScene.CameraRelease(new[]{selectCut,("CAM","Title/Battle/ResetBattleCamera",14)},20)!=14 ||
                        PcConvert.TeraScene.CameraRelease(new[]{selectCut,("CAM","CameraAnimation/Unload",16)},20)!=20)
                        throw new Exception("Tera camera must release on the field selection or reset, independently of clip length");
                    var actor=new PcConvert.TeraFaintActions.RecallVisibility();
                    if (actor.Changed(true,false,41,40) || actor.Changed(true,true,39,40) ||
                        !actor.Changed(true,true,40,40) || !actor.Hidden ||
                        actor.Changed(true,true,120,40) || actor.Changed(true,false,-1,40) || !actor.Hidden)
                        throw new Exception("ATK hide must persist through trainer await and sequence teardown only for Violet recall");
                    if (!actor.Changed(false,false,-1,40) || actor.Hidden ||
                        actor.Changed(true,false,60,40) || !actor.Changed(true,true,60,40) || !actor.Hidden)
                        throw new Exception("Release recall on replacement or revival and handle skipped visibility ticks");
                }
                TeraMediaChecks.Run();
                return;
            case "particle_engine":
                ParticleEngineChecks.Run();
                Console.Write("ok");
                return;
            case "natdex_pair_sync":
                NatDexPairChecks.Run();
                Console.Write("ok");
                return;
            case "tera_battle":
                for (int type=-1;type<=17;type++)
                {
                    string variant=Math.Max(type,0).ToString("D2",System.Globalization.CultureInfo.InvariantCulture);
                    if (!PcConvert.NatDexMoveMedia.TimelinePath(851,0,teraType:type).EndsWith("_"+variant+".trtml") ||
                        !PcConvert.NatDexMoveMedia.MatchesParticle(851,"ew0851_"+variant+"_hit01.ptcl",type) ||
                        PcConvert.NatDexMoveMedia.MatchesParticle(851,"ew0851_99_hit01.ptcl",type))
                        throw new Exception("Mixed Tera Blast timeline and particle bank");
                }
                TeraBattleChecks.Run();
                TeraTypeChecks.Run();
                return;
            case "natdex":
                NatDexChecks.Run();
                TrueSizeChecks.Run();
                SexLooksChecks.Run();
                MpRuleChecks.Run();
                KrakenChecks.Run();
                SourceFileChecks.Run();
                ImportRecoveryChecks.Run();
                WwiseSoundChecks.Run();
                TrueSizeChecks.Camera();
                return;
            case "natdex_memory":
                NatDexMemoryChecks.Run();
                return;
            case "forms":
                try
                {
                    Console.Write(string.Join("|", PcConvert.MegaSources.FromLetsGo(args[1]).Select(r =>
                        $"{r.To}/{r.Item}/" + string.Join(",", r.Values.Skip(5).Take(6)))));
                }
                catch (InvalidDataException) { Console.Write("invalid"); }
                return;
            case "companion":
            {
                var stored=new byte[]{0xcc,6,1,2,3};
                if (!PcConvert.TrinityArchive.IsKrakenBlock(stored,3) || PcConvert.TrinityArchive.IsKrakenBlock(stored,4)
                    || PcConvert.TrinityArchive.IsKrakenBlock(new byte[]{0xcc,0,1},1))
                    throw new Exception("Invalid stored block validation");
                foreach (byte tried in new byte[]{6,10})
                    if (!PcConvert.TrinityArchive.Stored(new byte[]{0xcc,tried,1,2,3},3).SequenceEqual(new byte[]{1,2,3}))
                        throw new Exception("A stored block is not read");
                if (PcConvert.TrinityArchive.Stored(stored,4)!=null || PcConvert.TrinityArchive.Stored(new byte[]{0xcc,0,1},1)!=null
                    || PcConvert.TrinityArchive.Stored(new byte[]{0x8c,6,1,2,3},3)!=null)
                    throw new Exception("Something else is read as a stored block");
                static byte[] Bits(int kind,byte[] times,byte value) =>
                    PcConvert.TrinityBattleModel.VisibilityBits(10,kind,times,new byte[]{value});
                if (!Bits(1,Array.Empty<byte>(),1).SequenceEqual(new byte[]{255,3}) ||
                    !Bits(2,Array.Empty<byte>(),5).SequenceEqual(new byte[]{5,0}) ||
                    !Bits(2,Array.Empty<byte>(),128).SequenceEqual(new byte[]{128,3}) ||
                    !Bits(3,new byte[]{2,0,8,0},1).SequenceEqual(new byte[]{252,0}) ||
                    !Bits(4,new byte[]{0,2,2,9},5).SequenceEqual(new byte[]{255,1}))
                    throw new Exception("Shape visibility lost a held or duplicate key");
                var sampleMap=new PcConvert.TrinityTexture(1,1,new byte[]{128,40,0,255});
                if (!sampleMap.IsMetal() || !sampleMap.SurfaceMap(true).Pixels.SequenceEqual(new byte[]{255,40,40,128}) ||
                    !sampleMap.SurfaceMap(false).Pixels.SequenceEqual(new byte[]{0,127,128,255}))
                    throw new Exception("Metal, tangent or ambient packing");
                foreach (var shaderName in new[]{"Transparent","IkCharacterTransparent"})
                {
                    var lens=new PcConvert.TrinityModel.Surface { Shader=shaderName };
                    lens.Maps["BaseColorMap"]=("base",default,default);
                    lens.Maps["LayerMaskMap"]=("layer",default,default);
                    lens.Colors["BaseColor"]=new double[]{1,1,1,.2};
                    lens.Colors["BaseColorLayer1"]=new double[]{1,1,1,1};
                    if (!lens.Transparent || PcConvert.TrinityTexture.Bake(lens,_=>sampleMap).Pixels[3]!=153 ||
                        PcConvert.TrinityTexture.Bake(lens,_=>sampleMap,true).Pixels[3]!=51)
                        throw new Exception("Lens opacity");
                }
                // The fifth layer colour has its own mask, OpacityMap1. FresnelBlend uses the same name for a rim colour.
                foreach (var (shaderName,red) in new[]{("IkCharacter",0),("Standard",0),("FresnelBlend",255)})
                {
                    var back=new PcConvert.TrinityModel.Surface { Shader=shaderName };
                    back.Maps["BaseColorMap"]=("base",default,default);
                    back.Maps["LayerMaskMap"]=("none",default,default);
                    back.Maps["OpacityMap1"]=("base",default,default);
                    back.Colors["BaseColorLayer1"]=new double[]{1,0,0,1};
                    back.Colors["BaseColorLayer5"]=new double[]{0,0,0,1};
                    var baked=PcConvert.TrinityTexture.Bake(back,name=>new PcConvert.TrinityTexture(1,1,
                        name=="base" ? new byte[]{255,255,255,255} : new byte[4]));
                    if (baked.Pixels[0]!=red) throw new Exception("Fifth layer colour on "+shaderName);
                }
                var steps=new[]{(0f,0f),(2f,.3f),(5f,.7f),(8f,0f)};
                if (PcConvert.TrinityBattleModel.MaterialClip.Hold(steps,4.99f)!=.3f ||
                    PcConvert.TrinityBattleModel.MaterialClip.Hold(steps,5)!=.7f ||
                    PcConvert.TrinityBattleModel.MaterialClip.Hold(steps,12)!=0)
                    throw new Exception("Eye sheet must hold each expression");
                var panel=new PcConvert.TrinityModel.Surface { Shader="InsideEmissionParallax" };
                if (!PcConvert.TrinityBattleModel.Emissive(485,panel) || !PcConvert.TrinityBattleModel.Emissive(718,panel))
                    throw new Exception("Parallax materials outside the Paradox family");
                panel.Maps["LayerMaskMap"]=("mask",default,default);
                panel.Maps["InsideEmissionParallaxIntensityMap"]=("noise",default,default);
                panel.Colors["EmissionColorLayer1"]=new double[]{1,1,0,1};
                panel.Scalars["EmissionIntensityLayer1"]=2;
                var dark=new PcConvert.TrinityTexture(1,1,new byte[]{0,0,0,83});
                var (lit,particles)=dark.Panel(panel,_=>sampleMap);
                if (lit.Pixels[0]!=128 || particles.Pixels[3]!=255 ||
                    !dark.Pixels.SequenceEqual(new byte[]{186,186,0,83}))
                    throw new Exception("Panel emission or opacity");
                var stripes=new PcConvert.TrinityTexture(2,1,new byte[]{240,150,70,88,240,150,70,99});
                PcConvert.TrinityHomeGrade.WingContrast(stripes,new byte[]{255,0,0,0,0,255,0,0});
                if (!stripes.Pixels.SequenceEqual(new byte[]{240,150,70,88,217,93,14,99}))
                    throw new Exception("Wing stripe contrast must preserve the field and both alpha values");
                using var panelData=new MemoryStream();
                const string blueprint="""
                    {"position_match":{"glass":"pane","trim":"inlay","engine":"core"},"clips":{"test_loop01":{"fps":2,"frames":3,"tracks":{
                      "CusAnimMat_Inlay_F_EmissionMaskVal":{"xyz":[[-0.01,0,0],[0,0,0],[-0.01,0,0]]},
                      "CusAnimMat_Core_UV_ColorUVTranslate":{"xyz":[[0,0,0],[0,0.005,0],[0,0,0]]},
                      "CusAnimMat_Core_F_ConstantAlpha":{"xyz":[[-0.01,0,0],[-0.005,0,0],[-0.01,0,0]]},
                      "CusAnimMat_Pane_F_ParallaxIntensity_L1":{"xyz":[[0,0,0],[0.0002,0,0],[0,0,0]]},
                      "CusAnimMat_Pane_UV_Layer1UVTranslate":{"xyz":[[0,0,0],[0.005,0.0025,0],[0,0,0]]},
                      "CusAnimMat_Pane_F_EmissionMaskVal":{"xyz":[[0,0,0],[-0.01,0,0],[0,0,0]]},
                      "CusAnimMat_Pane_F_Layer1OverLerpValue":{"xyz":[[-0.01,0,0],[0,0,0],[-0.01,0,0]]}
                    }}}}
                    """;
                if (!PcConvert.TrinityBattleModel.PanelLoop.Prepare(blueprint,panelData))
                    throw new Exception("Missing position-matched panel");
                panelData.Position=0;
                var panelClips=PcConvert.TrinityBattleModel.PanelLoop.Read(panelData);
                var loop=panelClips["glass"];
                if (Math.Abs(loop.Sample(.25).Height+.01f)>.00001f ||
                    panelClips["trim"].Sample(.5).Emission!=0 || panelClips["engine"].Sample(.5).V!=.5f ||
                    panelClips["engine"].Sample(.5).Fade!=.5f || !float.IsNaN(panelClips["trim"].Sample(.5).Height))
                    throw new Exception("Lost height, independent emission or base-layer animation");
                foreach (int id in new[]{990,991,992,993,994,995,1006,1008,1010,1022,1023})
                    if (!PcConvert.TrinityBattleModel.HasPanels(id)) throw new Exception("Missing electronic panel");
                var coat=new PcConvert.TrinityModel.Surface { Shader="EyeClearCoat" };
                coat.Maps["LayerMaskMap"]=("mask",default,default);
                coat.Scalars["EmissionIntensityLayer1"]=1;
                if (PcConvert.TrinityBattleModel.Emissive(984,coat)) throw new Exception("Dormant eye glow");
                coat.Shader="SSS";
                if (!PcConvert.TrinityBattleModel.Emissive(1005,coat)) throw new Exception("Missing glowing inlay");
                if (PcConvert.TrinityBattleModel.Emissive(718,coat,true)) throw new Exception("Absent layer colour");
                coat.Colors["EmissionColorLayer1"]=new double[]{0,1,0,1};
                if (!PcConvert.TrinityBattleModel.Emissive(718,coat,true) ||
                    PcConvert.TrinityBattleModel.Emissive(718,coat)) throw new Exception("Z-A layer eligibility");
                coat.Scalars["EmissionIntensityLayer1"]=0;
                if (PcConvert.TrinityBattleModel.Emissive(718,coat,true)) throw new Exception("Inactive layer");
                coat.Colors["EmissionColorLayer5"]=new double[]{1,0,1,1};
                coat.Scalars["EmissionIntensityLayer5"]=1;
                if (PcConvert.TrinityBattleModel.HasInset(coat)) throw new Exception("Unmasked inset");
                coat.Maps["OpacityMap1"]=("inset",default,default);
                if (!PcConvert.TrinityBattleModel.HasInset(coat)) throw new Exception("Independent fifth emission layer");
                coat.Scalars["EmissionIntensityLayer5"]=0;
                if (PcConvert.TrinityBattleModel.HasInset(coat)) throw new Exception("Dormant inset");
                coat.Shader="InsideEmissionParallaxTransparent";
                if (!coat.InnerLight || !coat.Transparent) throw new Exception("Lost transparent panel");
                var half=loop.Sample(.25);
                if (half.Emission!=.5f || half.Fade!=.5f || half.U!=0 || half.V!=0 ||
                    loop.Sample(.5).U!=-.5f || loop.Sample(.5).V!=.25f || loop.Sample(1).Emission!=0)
                    throw new Exception("Panel loop must hold cells while interpolating glow and wrap at its duplicate key");
                var screen=new PcConvert.TrinityModel.Surface { Shader="Unlit" };
                if (screen.MoveRim || coat.MoveRim ||
                    !new PcConvert.TrinityModel.Surface { Shader="Standard" }.MoveRim ||
                    !new PcConvert.TrinityModel.Surface { Shader="EyeClearCoat" }.MoveRim)
                    throw new Exception("Move rims must light the body and eyes without painting the effect sheets");
                screen.Maps["OpacityMap"]=("mask",default,default);
                screen.Maps["OpacityMap1"]=("pupil",default,default);
                screen.Colors["UVScaleOffset1"]=new double[]{2,1,0,0};
                var white=new PcConvert.TrinityTexture(2,1,new byte[]{255,0,0,0,255,0,0,0});
                if (screen.OverlayQueue <= new PcConvert.TrinityModel.Surface { Shader="Transparent" }.OverlayQueue)
                    throw new Exception("Display hidden behind lens");
                var sheet=PcConvert.TrinityTexture.Bake(screen,_=>white);
                if (!sheet.Pixels.SequenceEqual(new byte[]{0,0,0,255,0,0,0,255}))
                    throw new Exception("Screen pupil was not repeated across frames");
                var z=new float[9];
                Array.Fill(z,float.NegativeInfinity);
                var points=new System.Numerics.Vector3[]{new(0,0,1),new(.2f,0,1),new(0,.2f,1),
                    new(0,0,2),new(.2f,0,2),new(0,.2f,2)};
                PcConvert.TrinityFace.Raster(points,new[]{3,4,5,0,1,2},0,0,3,3,z);
                if (z[0]!=2 || z[4]!=2 || !float.IsNegativeInfinity(z[8]))
                    throw new Exception("Face depth lost the front triangle or included pixels outside it");
                var color=new PcConvert.TrinityTexture(1,1,new byte[]{255,0,0,128});
                var overlay=new PcConvert.TrinityTexture(1,1,new byte[]{0,0,255,255});
                if (!PcConvert.TrinityTexture.Composite(color,overlay,true).Pixels.SequenceEqual(new byte[]{128,0,127,255})
                    || !PcConvert.TrinityTexture.Composite(color,overlay,false).Pixels.SequenceEqual(overlay.Pixels))
                    throw new Exception("Body overlay alpha or priority changed");
                var uv=new[]{.25f,.5f,.75f,1f};
                var layer=PcConvert.GfModel.LayerUV(uv,new[]{.5f,.25f,-.25f,.5f,.25f,.125f});
                // the translation is subtracted before the scale, and an eye sheet's second row comes with a quarter
                if (!layer.SequenceEqual(new[]{.5f,.875f,.75f,.75f}) || uv[1]!=.5f ||
                    PcConvert.GfModel.LayerUV(new[]{.25f,.875f},new[]{2f,1f,0f,.25f,-.5f,0f})[1]!=.375f)
                    throw new Exception("Layer did not retain independent atlas coordinates");
                var frames=new float[6];
                var raw=BitConverter.GetBytes(.5f).Concat(BitConverter.GetBytes(0f)).ToArray();
                PcConvert.GfModel.SampleUV(frames,raw,new byte[]{1,0,3,0},2);
                if (!frames.SequenceEqual(new[]{.5f,.5f,.25f,0,0,0})) throw new Exception("Bad UV timing");
                PcConvert.GfModel.SampleUV(frames,raw,null,1);
                if (!frames.SequenceEqual(new[]{.5f,0,0,0,0,0})) throw new Exception("Bad dense UV endpoint");
                Console.Write("ok");
                return;
            }
            case "emission":
            {
                var resting=new PcConvert.TrinityModel.Surface();
                resting.Scalars["EmissionIntensityLayer3"]=0;
                resting.Colors["EmissionColorLayer3"]=new double[]{0,0,0,1};
                if (PcConvert.TrinityBattleModel.HasDormantLight(resting))
                    throw new Exception("Opaque black is not an emission tint");
                resting.Colors["EmissionColorLayer3"][1]=1;
                if (!PcConvert.TrinityBattleModel.HasDormantLight(resting))
                    throw new Exception("Missing mask for charge-only light");
                byte[] mask = {0,0,0,0,255,0,0,128};
                if (PcConvert.TrinityBattleModel.EmissionMask(mask,0,4)!=255 ||
                    PcConvert.TrinityBattleModel.EmissionMask(mask,1,4)!=0 ||
                    PcConvert.TrinityBattleModel.EmissionMask(mask,1,0)!=127 ||
                    PcConvert.TrinityBattleModel.EmissionMask(mask,1,3)!=128)
                    throw new Exception("Emission must follow layered mask coverage");
                var keys = new[] { (2f, 0f), (6f, 2f), (7f, 1f) };
                Console.Write(string.Join("|", new[] { 0, 4, 6, 12 }.Select(frame =>
                    PcConvert.TrinityBattleModel.MaterialClip.Interpolate(keys, frame))));
                return;
            }
            case "camera":
            {
                if (Math.Abs(PcConvert.TrinityTimeline.MoveShake(12,10,18,.1f,.3f,0,1)-.15f)>.0001f ||
                    Math.Abs(PcConvert.TrinityTimeline.MoveShake(16,10,18,.1f,.3f,0,1)+.25f)>.0001f ||
                    PcConvert.TrinityTimeline.MoveShake(9,10,18,1,1,.25f,.5f)!=0 ||
                    PcConvert.TrinityTimeline.MoveShake(18,10,18,1,1,0,.25f)!=0 ||
                    PcConvert.TrinityTimeline.MoveShake(10,10,10,1,1,0,.25f)!=0)
                    throw new Exception("Move shake must preserve the signed envelope and release on its last tick");
                // Violet's one-point camera solver, independently evaluated for
                // the limits in 832 (asymmetric Y), 892 (depth) and 872 (a
                // collapsed limit rectangle). The final distance is clamped
                // only after the more restrictive of the two axes is known.
                if (Math.Abs(PcConvert.TrinityTimeline.CompositionLength(0,-.9f,-1,40,.65f,.5f,0,1,0,.7f,6,8)-6.481824)>.00001 ||
                    PcConvert.TrinityTimeline.CompositionLength(0,.9f,-1,40,.65f,.5f,0,1,0,.7f,6,8)!=6 ||
                    PcConvert.TrinityTimeline.CompositionLength(0,-2,0,40,.65f,.5f,0,1,0,.7f,6,8)!=8 ||
                    Math.Abs(PcConvert.TrinityTimeline.CompositionLength(2,0,-1,40,.7f,.55f,0,1,0,1,5,6.5f)-5.901520)>.00001 ||
                    Math.Abs(PcConvert.TrinityTimeline.CompositionLength(2,0,1,40,.7f,.55f,0,1,0,1,4,6.5f)-4.523441)>.00001 ||
                    Math.Abs(PcConvert.TrinityTimeline.CompositionLength(0,0,0,40,.5f,.5f,1,1,1,1,1,10)-1.373739)>.00001 ||
                    Math.Abs(PcConvert.TrinityTimeline.CompositionLength(1,0,0,20,.5f,.5f,0,1,0,1,1,10)-3.190096)>.00001)
                    throw new Exception("Secondary target depth must use the shared Violet constraint solver");
                var history=new PcConvert.TrinityTimeline.FeedbackTrack();
                history.Enable(10,35);
                history.Ramp(10,20,4,null,.5f); // 4 = quad in (source easing order)
                history.Ramp(20,30,0,null,.3f);
                history.Ramp(30,35,0,.6f,.1f);
                if (!history.Active || history.Sample(9)!=0 || history.Sample(15)!=.125f ||
                    Math.Abs(history.Sample(25)-.4f)>.0001f || history.Sample(30)!=.6f ||
                    history.Sample(35)!=0 || history.Sample(20)!=.5f)
                    throw new Exception("Move feedback must honor cue windows, inherited ramps and seeks");
                var box=new byte[80];
                foreach (int pos in new[]{16,20,24,60}) BitConverter.GetBytes(1f).CopyTo(box,pos);
                BitConverter.GetBytes(-1.5f).CopyTo(box,40);
                if (new PcConvert.TrinityParticles.CameraVolume(box,0).Offset.z!=-1.5f)
                    throw new Exception("Camera relative particle offset lost");
                Array.Clear(box,16,4);
                try { new PcConvert.TrinityParticles.CameraVolume(box,0); throw new Exception("Allowed zero extent"); }
                catch (InvalidDataException) {}
                // Distinguish the local direction from CPU world gravity. Two
                // successive emitter orientations should still accelerate down.
                var gravityBlock=new byte[0xac0];
                gravityBlock[0x8b8]=20;
                BitConverter.GetBytes(-1f).CopyTo(gravityBlock,0xb4);
                BitConverter.GetBytes(.25f).CopyTo(gravityBlock,0xbc);
                BitConverter.GetBytes(-1f).CopyTo(gravityBlock,0x81c);
                BitConverter.GetBytes(.125f).CopyTo(gravityBlock,0x814);
                var gravityEmitter=new PcConvert.TrinityParticles.Emitter(gravityBlock,0);
                var gx=System.Numerics.Vector3.UnitX;
                var gy=System.Numerics.Vector3.UnitY;
                var gz=System.Numerics.Vector3.UnitZ;
                if (gravityEmitter.WorldGravity || gravityEmitter.AccelerationInFrame(gx,gz,-gy)!=-.25f*gy)
                    throw new Exception("Local gravity must stay in the emitter's own frame");
                // Contact takes effect strictly below the plane and only
                // through the configured limit. A new slot starts fresh.
                {
                    var frn=new byte[0x900];
                    const int impulseAt=0x800;
                    void FrnU(int where,uint value)=>BitConverter.GetBytes(value).CopyTo(frn,where);
                    void FrnF(int where,float value)=>BitConverter.GetBytes(value).CopyTo(frn,where);
                    PcConvert.ParticleImpulse ReadImpulse(int available=0xa4)=>
                        PcConvert.ParticleImpulse.Read(frn,impulseAt,available,0);
                    FrnU(impulseAt+12,2);
                    FrnF(impulseAt,1); FrnF(impulseAt+4,1); FrnF(impulseAt+8,1);
                    var impulse=ReadImpulse();
                    ushort frnCursor=impulse.InitialCursor(0xabc00000,7);
                    if (frnCursor!=0 ||
                        impulse.Sample(0,10,0,ref frnCursor)!=new System.Numerics.Vector3(-.86916852f,-.60039401f,.87868452f) ||
                        impulse.Sample(1,10,0,ref frnCursor)!=default || frnCursor!=1 ||
                        impulse.Sample(2,10,0,ref frnCursor)!=new System.Numerics.Vector3(-.88826585f,-.97445631f,.34863424f) ||
                        frnCursor!=2 || PcConvert.ParticleImpulse.Sample(512)!=PcConvert.ParticleImpulse.Sample(0))
                        throw new Exception("FRN1 must use independent signed XYZ, skip direction triples, and advance only on due ticks");
                    var ordered=impulse.Schedule(new[]{(0,3),(0,2),(2,1)},65534);
                    if (ordered.rows[0]!=0 || ordered.rows[3]!=1 || ordered.rows[2]!=3 || ordered.rows[5]!=4)
                        throw new Exception("FRN1 cursor must count successful births before active updates");
                    frn[0x757]=1;
                    FrnU(impulseAt+12,0);
                    FrnU(impulseAt+0x10,1);
                    FrnU(impulseAt+0x1c,1);
                    FrnF(impulseAt+0x24,2);
                    impulse=ReadImpulse();
                    frnCursor=impulse.InitialCursor(0,0xabcdffff);
                    if (frnCursor!=65535 ||
                        impulse.Sample(0,10,0,ref frnCursor)!=new System.Numerics.Vector3(1.85119772f,0,0) ||
                        impulse.Sample(1,10,0,ref frnCursor)!=default || frnCursor!=0)
                        throw new Exception("FRN1 set seed, keyed amplitude, cursor wrap or zero interval");
                    frn[0x757]=2;
                    FrnU(0x760,1);
                    if (ReadImpulse().InitialCursor(0,0)!=0x1c35) throw new Exception("FRN1 authored seed");
                    void InvalidImpulse(int available)
                    {
                        try { ReadImpulse(available); }
                        catch (System.IO.InvalidDataException) { return; }
                        throw new Exception("Invalid FRN1 record accepted");
                    }
                    InvalidImpulse(0x13);
                    InvalidImpulse(0xa3);
                    frn[0x757]=3;
                    InvalidImpulse(0xa4);
                    frn[0x757]=0;
                    FrnU(impulseAt+0x10,0);
                    FrnF(impulseAt,float.NaN);
                    InvalidImpulse(0xa4);
                }
                var childBlock=new byte[0xac0];
                childBlock[0x8b8]=10;
                childBlock[0x7f0]=1;
                childBlock[0x7f8]=25;
                childBlock[0x7fc]=2;
                childBlock[0x7f4]=7;
                var childProbe=new PcConvert.TrinityParticles.Emitter(childBlock,0);
                if (childProbe.ChildWindow(10,true)!=(2,4) || childProbe.ChildWindow(10,false)!=(7,9))
                    throw new Exception("Shared child clock");
                if (childProbe.RidesParentParticle) throw new Exception("Shared child followed one parent particle");
                childBlock[0x7e4]=1;
                childBlock[0x753]=1;
                bool released=!childProbe.RidesParentParticle;
                childBlock[0x753]=0;
                if (!released || !childProbe.RidesParentParticle) throw new Exception("Dedicated child must follow its parent particle");
                if (childProbe.ChildWindow(10,true)!=(3,5) || childProbe.ChildWindow(10,false)!=(2,4))
                    throw new Exception("Dedicated child clock");
                childBlock[0x7f0]=0;
                if (childProbe.ChildWindow(10,true)!=(3,10)) throw new Exception("Dedicated lifetime");
                var contactData=new byte[20];
                BitConverter.GetBytes(.5f).CopyTo(contactData,8);
                BitConverter.GetBytes(1).CopyTo(contactData,12);
                BitConverter.GetBytes(.25f).CopyTo(contactData,16);
                var floorContact=PcConvert.TrinityParticles.CollisionField.Read(contactData,0,20);
                var contactPos=gx;
                var contactVel=4*gx-8*gy;
                int contactCount=0;
                if (floorContact.Step(ref contactPos,ref contactVel,ref contactCount,default,1) || contactCount!=0)
                    throw new Exception("No collision at the plane");
                contactPos-=gy;
                if (floorContact.Step(ref contactPos,ref contactVel,ref contactCount,default,1) ||
                    contactPos!=gx || contactVel!=gx+gy || contactCount!=1)
                    throw new Exception("Local bounce and retention");
                contactPos-=gy;
                floorContact.Step(ref contactPos,ref contactVel,ref contactCount,default,1);
                if (contactPos!=gx-gy || contactCount!=1) throw new Exception("Collision count exhausted");
                contactData[1]=1;
                BitConverter.GetBytes(15f).CopyTo(contactData,4);
                var shieldFloor=PcConvert.TrinityParticles.CollisionField.Read(contactData,0,20,.01f);
                var cmFrame=new PcConvert.TrinityParticles.FloorFrame(.01f*gx,.01f*gy,.01f*gz,.1f);
                contactPos=gx;
                contactCount=0;
                shieldFloor.Step(ref contactPos,ref contactVel,ref contactCount,cmFrame,1);
                if (contactCount!=1 || Math.Abs(contactPos.Y-5)>.0001f)
                    throw new Exception("A 15 cm Shield plane above a 10 cm mount must clamp at 5 local units");
                BitConverter.GetBytes(0f).CopyTo(contactData,4);
                var rotatedPlane=new PcConvert.TrinityParticles.FloorFrame(2*gy,-gx,gz,2);
                var worldContact=PcConvert.TrinityParticles.CollisionField.Read(contactData,0,20);
                contactPos=-2*gx;
                contactVel=-8*gx+4*gz;
                contactCount=0;
                if (worldContact.Step(ref contactPos,ref contactVel,ref contactCount,rotatedPlane,1) ||
                    contactPos!= -gx || contactVel!=gx+gz || contactCount!=1)
                    throw new Exception("World bounce must be reflected through the scaled basis");
                contactData[0]=1;
                contactCount=0;
                var expireContact=PcConvert.TrinityParticles.CollisionField.Read(contactData,0,20);
                contactPos=-2*gx;
                if (!expireContact.Step(ref contactPos,ref contactVel,ref contactCount,rotatedPlane,1) ||
                    contactVel!=gx+gz || contactCount!=0) throw new Exception("Contact must end life without a bounce");
                try { PcConvert.TrinityParticles.CollisionField.Read(contactData,0,19); throw new Exception("Short collision"); }
                catch (System.IO.InvalidDataException) { }
                var padData=new byte[0xa4];
                void PutPad(int i,float x)=>BitConverter.GetBytes(x).CopyTo(padData,i);
                PutPad(4,3); PutPad(8,-1);
                var localPad=PcConvert.ParticlePositionField.Read(padData,0,padData.Length);
                if (localPad.World || localPad.Sample(1,4,0,.5f)!=1.5f*gx-.5f*gy) throw new Exception("FPAD static");
                padData[0]=padData[16]=1; padData[28]=2;
                PutPad(36,2); PutPad(52,6); PutPad(60,4); PutPad(64,1);
                var worldPad=PcConvert.ParticlePositionField.Read(padData,0,padData.Length);
                if (!worldPad.World || worldPad.Sample(2,4,0,.25f)!=gx+.5f*gz) throw new Exception("FPAD keyed world");
                try { PcConvert.ParticlePositionField.Read(padData,0,20); throw new Exception("FPAD truncated"); }
                catch (System.IO.InvalidDataException) { }
                BitConverter.GetBytes(1f).CopyTo(gravityBlock,0xc0);
                foreach (byte motionMode in new byte[]{0,2})
                {
                    gravityBlock[0x752]=motionMode;
                    var localHost=gravityEmitter.MoveHost();
                    var localForce=localHost.AccelerationInFrame(gx,gz,-gy);
                    if (localHost.Updates(0,3)!=1 || localHost.Updates(2,3)!=3 || localHost.Updates(3,3)!=3 ||
                        localHost.SampleAge(1)!=0 || localHost.SampleAge(3)!=2 || gravityEmitter.Updates(0,3)!=0 ||
                        localHost.GravityAt(0)!=.125f || localForce!=-.125f*gy || localHost.WorldGravity || !localHost.PositionFirst ||
                        gravityEmitter.PositionFirst || gravityEmitter.TravelAt(1).gravity!=.5f)
                        throw new Exception("Violet CPU timing must preserve local axes and leave the cached bank unchanged");
                    var childFall=new PcConvert.TrinityParticles.FallCursor();
                    var simulated=new PcConvert.TrinityParticles.GravityPath();
                    simulated.Born(localForce);
                    for (int age=0;age<=6;age++)
                    {
                        if (age>0) childFall.Step(1,1,localHost.PositionFirst);
                        simulated.Advance(age,1,false,localForce);
                        var motion=localHost.TravelAt(age);
                        if (motion.velocity!=age || motion.gravity!=age*(age-1)*.5f ||
                            motion.deltaGravity!=Math.Max(0,age-1) ||
                            motion.gravity!=childFall.Current || motion.gravity*localForce!=simulated.Displacement ||
                            motion.deltaGravity*localForce!=simulated.Step)
                            throw new Exception("Birth, first update and continuing CPU flight must agree with child motion");
                    }
                }
                gravityBlock[0x752]=1;
                if (gravityEmitter.MoveHost().TravelAt(1).gravity!=.5f)
                    throw new Exception("Shader-only motion must retain its analytic half step");
                gravityBlock[0x752]=0;
                gravityBlock[0x7f1]=1;
                var g1=gravityEmitter.AccelerationInFrame(gx,gz,-gy);
                var g2=gravityEmitter.AccelerationInFrame(-gx,-gy,gz);
                if (!gravityEmitter.WorldGravity || g1!=.125f*gz || g2!=.125f*gy)
                    throw new Exception("World gravity must oppose world up through pitch and inverted roll");
                var falling=new PcConvert.TrinityParticles.GravityPath();
                falling.Born(g1);
                falling.Advance(1,.5f,false,g1);
                falling.Advance(2,.5f,false,g2);
                falling.Advance(3,.5f,false,g2);
                if (falling.Step!=.5f*g1+g2 || falling.Displacement!=1.5f*g1+g2)
                    throw new Exception("A new basis must not rotate gravity integrated on previous ticks");
                gravityBlock[0x753]=1;
                if (gravityEmitter.AccelerationInFrame(gx,2*gz,-3*gy)!=g1)
                    throw new Exception("Stretching a detached birth axis must not amplify gravity");
                falling.Born(g1);
                falling.Advance(3,.5f,true,g2);
                if (falling.Displacement!=2.5f*g1)
                    throw new Exception("An emitter turn must not bend an already detached trajectory");
                gravityBlock[0x752]=1;
                if (gravityEmitter.WorldGravity) throw new Exception("The shader owns GPU gravity");
                var parentBlock=new byte[0xac0];
                parentBlock[0x8b8]=100;
                parentBlock[0x754]=1;
                var sourcePoint=new PcConvert.TrinityParticles.Emitter(parentBlock,0);
                if (sourcePoint.DrawParticles || sourcePoint.Life!=100)
                    throw new Exception("A hidden parent must keep its lifetime without drawing a billboard");
                BitConverter.GetBytes(.75f).CopyTo(parentBlock,0x7e8);
                if (sourcePoint.ParentSpeed!=0)
                    throw new Exception("A disabled child channel must not carry its parent's velocity");
                parentBlock[0x7d8]=1;
                if (sourcePoint.ParentSpeed!=.75f)
                    throw new Exception("An enabled child channel must keep its authored speed ratio");
                parentBlock[0x750]=1;
                if (!new PcConvert.TrinityParticles.Emitter(parentBlock,0).DrawParticles)
                    throw new Exception("A visible emitter must submit geometry");
                var emitterFixture=new byte[0xac0+44];
                emitterFixture[0x8b8]=100;
                BitConverter.GetBytes(MathF.PI/2).CopyTo(emitterFixture,0x788);
                BitConverter.GetBytes(3f).CopyTo(emitterFixture,0x774);
                BitConverter.GetBytes(2f).CopyTo(emitterFixture,0x7a0);
                var animatedEmitter=new PcConvert.TrinityParticles.Emitter(emitterFixture,0);
                if (animatedEmitter.AnimatedTransform || Math.Abs(animatedEmitter.RotationDegreesAt(1).x-90f)>.001f)
                    throw new Exception("Static emitter angles must remain in radians on disk");
                emitterFixture[0xac0]=1;
                emitterFixture[0xac4]=2;
                BitConverter.GetBytes(45f).CopyTo(emitterFixture,0xac0+20);
                BitConverter.GetBytes(2f).CopyTo(emitterFixture,0xac0+24);
                BitConverter.GetBytes(-15f).CopyTo(emitterFixture,0xac0+36);
                BitConverter.GetBytes(8f).CopyTo(emitterFixture,0xac0+40);
                animatedEmitter.ReadCurve(5,0xac0,emitterFixture.Length);
                if (!animatedEmitter.AnimatedTransform || animatedEmitter.RotationDegreesAt(5).z!=15f ||
                    animatedEmitter.RotationDegreesAt(11).z!=-15f || animatedEmitter.TranslationAt(5).y!=3 ||
                    animatedEmitter.ScaleAt(5).x!=2)
                    throw new Exception("Animated emitter axes must interpolate at the source tick and retain static tracks");
                BitConverter.GetBytes(6f).CopyTo(emitterFixture,0x9c0);
                if (animatedEmitter.InitialScaleAt(3).x!=6f)
                    throw new Exception("Unkeyed particle scale should retain its initial size");
                BitConverter.GetBytes(1f).CopyTo(emitterFixture,0xac0+12);
                BitConverter.GetBytes(4f).CopyTo(emitterFixture,0xac0+28);
                animatedEmitter.ReadCurve(7,0xac0,emitterFixture.Length);
                if (animatedEmitter.InitialScaleAt(0).x!=1f || animatedEmitter.InitialScaleAt(5).x!=2.5f ||
                    animatedEmitter.InitialScaleAt(10).x!=4f || animatedEmitter.ScaleAt(5).x!=2f)
                    throw new Exception("Particle birth scale must be independent of the emitter transform");
                // EAGV can be the only gravity magnitude. The two keys are
                // 1 and 4 on frames 0 and 10, with a zero static acceleration.
                BitConverter.GetBytes(0f).CopyTo(emitterFixture,0xac0+24);
                BitConverter.GetBytes(10f).CopyTo(emitterFixture,0xac0+40);
                emitterFixture[0x7f1]=1;
                BitConverter.GetBytes(-1f).CopyTo(emitterFixture,0x81c);
                animatedEmitter.ReadCurve(13,0xac0,emitterFixture.Length);
                var keyedDown=animatedEmitter.AccelerationInFrame(gx,gz,-gy);
                if (!animatedEmitter.WorldGravity || keyedDown!=gz)
                    throw new Exception("A zero static gain must not mask keyed world gravity");
                falling.Born(keyedDown);
                falling.Advance(3,1,false,keyedDown,animatedEmitter,5);
                if (Math.Abs(falling.Displacement.Z-7.8f)>.0001f || Math.Abs(falling.Step.Z-5.3f)>.0001f)
                    throw new Exception("Skipped steps must sample each gravity key on the emitter clock");
                var phased=new PcConvert.TrinityParticles.GravityPath();
                phased.Born(keyedDown);
                for (int tick=1;tick<=3;tick++) phased.Advance(tick,1,false,keyedDown,animatedEmitter,5);
                if (phased.Displacement!=falling.Displacement || phased.Step!=falling.Step)
                    throw new Exception("CPU fields and ribbon histories must follow the same per-tick gravity path");
                emitterFixture[0x7f1]=0;
                if (animatedEmitter.WorldGravity)
                    throw new Exception("A local EAGV curve must retain its original reference frame");
                BitConverter.GetBytes(1f).CopyTo(emitterFixture,0xc0);
                var keyedLocal=animatedEmitter.MoveHost();
                if (keyedLocal.FallAt(5,0)!=0 || keyedLocal.FallAt(5,1)!=0 ||
                    keyedLocal.FallAt(5,2)!=2.5f || Math.Abs(keyedLocal.FallAt(5,3)-7.8f)>.0001f)
                    throw new Exception("Local EAGV uses the emitter clock and accelerates after displacement");
                phased.Born(gy);
                phased.Advance(1,1,true,gz);
                if (phased.Step!=default || phased.Displacement!=default)
                    throw new Exception("Reusing a particle slot must clear its prior field history");
                try { phased.Advance(int.MaxValue,1,true,gz); throw new Exception("Unbounded gravity replay"); }
                catch (InvalidDataException) {}
                try { PcConvert.TrinityParticles.FieldCapacity(16000,16000); throw new Exception("Unbounded cumulative particle work"); }
                catch (InvalidDataException) {}
                if (PcConvert.TrinityParticles.FieldCapacity(2,10)!=22)
                    throw new Exception("Field history includes the initial position");
                var targetBlock=new byte[0xac0+200];
                targetBlock[0x8b8]=10;
                targetBlock[0x752]=2;
                targetBlock[0xac1]=1;
                BitConverter.GetBytes(.25f).CopyTo(targetBlock,0xac4);
                BitConverter.GetBytes(5f).CopyTo(targetBlock,0xac8);
                var computeEmitter=new PcConvert.TrinityParticles.Emitter(targetBlock,0) { MagnetBlock=(0xac0,200) };
                var hostView=computeEmitter.MoveHost();
                if (!hostView.HostField || !hostView.CpuMotion || computeEmitter.CpuMotion || computeEmitter.HostField ||
                    hostView.Magnet.Step(1,10,0,gx,gy,1,.5f)!=gx+gy)
                    throw new Exception("Local FMAG steers enabled velocity axes without changing the cached bank");
                targetBlock[0x752]=1;
                if (computeEmitter.MoveHost().HostField)
                    throw new Exception("Shader-integrated emitters cannot receive a second position update");
                targetBlock[0x752]=0;
                targetBlock[0xac1]=0;
                computeEmitter.MagnetBlock=default;
                computeEmitter.ConvergeBlock=(0xac0,200);
                Array.Clear(targetBlock,0xac4,16);
                BitConverter.GetBytes(4f).CopyTo(targetBlock,0xacc);
                BitConverter.GetBytes(.5f).CopyTo(targetBlock,0xad0);
                if (computeEmitter.MoveHost().Converge.Step(1,10,0,default,gy,1,.5f)!=gz)
                    throw new Exception("FCOV moves the position using the particle dynamics multiplier");
                targetBlock[0xad4]=1;
                targetBlock[0xae0]=2;
                BitConverter.GetBytes(1f).CopyTo(targetBlock,0xaf8);
                BitConverter.GetBytes(1f).CopyTo(targetBlock,0xb04);
                if (computeEmitter.MoveHost().Converge.Step(5,10,0,default,gy,1,1)!=2*gz)
                    throw new Exception("Target gain must follow the authored field curve");
                targetBlock[0xac0]=1;
                var fieldFrame=new PcConvert.TrinityParticles.TargetFrame(2*gx,3*gz,-gy,gy);
                var originDelta=fieldFrame.Offset(2*gx+gy+3*gz,-1);
                var attachedField=computeEmitter.MoveHost().Converge;
                if (!attachedField.RelativeToEmitter || originDelta!=gy-gx ||
                    attachedField.Step(10,10,0,default,default,1,1,originDelta)!=4*gz+originDelta)
                    throw new Exception("FCOV must add the transformed emitter origin to the authored local target");
                fieldFrame=new PcConvert.TrinityParticles.TargetFrame(gx,gy,gz,2*gx+gy+3*gz);
                if (fieldFrame.Offset(2*gx+gy+3*gz,-1)!=default ||
                    new PcConvert.TrinityParticles.TargetFrame(gx,gy,default,gz).Offset(gx,1)!=default)
                    throw new Exception("A fresh birth or singular frame cannot carry an old target offset");
                targetBlock[0xac0]=0;
                computeEmitter.ConvergeBlock=(0xac0,24);
                try { computeEmitter.MoveHost(); throw new Exception("Accepted truncated convergence curve"); }
                catch (InvalidDataException) {}
                var layered=new PcConvert.TrinityModel.Surface();
                layered.Scalars["MetallicLayer1"]=1;
                bool Reflects(byte r,byte g=0,byte b=0) => PcConvert.TrinityBattleModel.LayerMetal(layered,
                    new PcConvert.TrinityTexture(1,1,new byte[]{r,g,b,0}));
                if (Reflects(255)) throw new Exception("Metal paint needs a reflection probe");
                layered.Maps["LocalReflectionMap"]=("metal.bntx",default,default);
                if (Reflects(127) || !Reflects(128) || Reflects(255,255,255) ||
                    PcConvert.TrinityBattleModel.LayerMetal(layered,null))
                    throw new Exception("Normalize overlapping metal layers and include unpainted area");
                layered.Scalars["Metallic"]=.5f;
                if (!PcConvert.TrinityBattleModel.LayerMetal(layered,null))
                    throw new Exception("Uniform metal needs no layer mask");
                if (!PcConvert.TrinityTimeline.MoveCondition("Mode","NoRaid",true,false) ||
                    !PcConvert.TrinityTimeline.MoveCondition("Mode","Trainer",false,true) ||
                    PcConvert.TrinityTimeline.MoveCondition("Mode","Trainer",true,false) ||
                    PcConvert.TrinityTimeline.MoveCondition("Mode","Raid",true,true) ||
                    PcConvert.TrinityTimeline.MoveCondition("Camera","FreeCamera",true,false))
                    throw new Exception("Move timelines must select only the current battle tracks");
                // Enemy Glaive Rush has a NoRaid + Self defender track too.
                // Spectator/other-user playback is a different condition from
                // trainer ownership or which side is taking the current turn.
                foreach (bool playerAttacks in new[]{true,false})
                foreach (bool trainerFight in new[]{true,false})
                {
                    bool SelectedTrack(string field,string value)=>PcConvert.TrinityTimeline.MoveCondition(
                        field,value,playerAttacks,trainerFight,move:862);
                    if (!SelectedTrack("BattleMode","CommandBattle") || !SelectedTrack("SelfOther","Self") ||
                        SelectedTrack("SelfOther","Other") || !SelectedTrack("Mode","NoRaid") ||
                        SelectedTrack("BattleMode","OutCommOtherUser") || SelectedTrack("BattleMode","InCommOtherUser") ||
                        SelectedTrack("Mode","Trainer")!=trainerFight || SelectedTrack("Mode","Wild")==trainerFight)
                        throw new Exception("Both sides must retain Self reaction tracks during normal command battles");
                }
                // Doubles still uses the two-opponent camera when only one hit
                // survives. The target tracks, unlike the camera, follow hits.
                static bool Matcha(string field,string value,int hits) =>
                    PcConvert.TrinityTimeline.MoveCondition(field,value,true,true,move:902,doubleTargets:hits);
                if (!Matcha("Rule","Single",0) || Matcha("Rule","NoSingle",0) ||
                    !Matcha("Rule","NoSingle",1) || Matcha("Rule","Single",1) ||
                    !Matcha("Rule","Double",2) || Matcha("Rule","NoDouble",2) ||
                    !Matcha("TargetMulti","DEF01",1) || Matcha("TargetMulti","DEF02",1) ||
                    !Matcha("TargetMulti","DEF01",2) || !Matcha("TargetMulti","DEF02",2) ||
                    Matcha("TargetMulti","DEF03",2) ||
                    PcConvert.TrinityTimeline.MoveCondition("TargetMulti","DEF02",true,false,move:856,doubleTargets:1) ||
                    !PcConvert.TrinityTimeline.MoveCondition("TargetMulti","DEF02",false,true,move:913))
                    throw new Exception("Matcha Gotcha doubles must dispatch exactly the successful target tracks");
                for (int variant=0;variant<3;variant++)
                {
                    if (!PcConvert.NatDexMoveMedia.CommanderSurface(978,variant,variant) ||
                        PcConvert.NatDexMoveMedia.CommanderSurface(977,variant,variant) ||
                        PcConvert.NatDexMoveMedia.CommanderSurface(978,(variant+1)%3,variant) ||
                        PcConvert.NatDexMoveMedia.CommanderSurface(978,variant,-1))
                        throw new Exception("Order Up must borrow the matching partner surface");
                    var order=PcConvert.NatDexMoveMedia.TimelinePath(856,0,commanderForm:variant);
                    if (!order.EndsWith($"ew0856_poke_only{variant+1}.trtml",StringComparison.Ordinal))
                        throw new Exception("Order Up must select the actual Commander partner form");
                }
                if (!PcConvert.NatDexMoveMedia.TimelinePath(856,0).EndsWith("/ew0856.trtml",StringComparison.Ordinal) ||
                    !PcConvert.NatDexMoveMedia.TimelinePath(856,0,commanderForm:3).EndsWith("/ew0856.trtml",StringComparison.Ordinal))
                    throw new Exception("Order Up must not display a partner without an active Commander form");
                // Dragon Cheer: a local attacker faces +Z even when its ally
                // is at +X. The same length key frames L and M differently.
                var cheerEye=PcConvert.TrinityTimeline.CompositionActorOffset(System.Numerics.Quaternion.Identity,0,30);
                if (Math.Abs(cheerEye.X-.5f)>1e-5f || Math.Abs(cheerEye.Z-MathF.Sqrt(.75f))>1e-5f ||
                    4*PcConvert.TeraMedia.ActorSizeScale("ATK",2,1,null)!=7 ||
                    4*PcConvert.TeraMedia.ActorSizeScale("ATK",1,2,null)!=4)
                    throw new Exception("Dragon Cheer must follow the user, independent of its partner");
                // Glaive Rush: sample a pitched actor during the turn. The
                // local yaw must precede the actor rotation, including pitch.
                var rushEye=PcConvert.TrinityTimeline.CompositionActorOffset(
                    System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitX,MathF.PI/6),-5,70);
                float fiveDegrees=MathF.PI/36;
                if (Math.Abs(rushEye.Y-(MathF.Sin(fiveDegrees)*MathF.Sqrt(.75f)-
                        .5f*MathF.Cos(fiveDegrees)*MathF.Cos(14*fiveDegrees)))>1e-5f ||
                    Math.Abs(rushEye.Length()-1)>1e-5f)
                    throw new Exception("Glaive Rush must capture its turning actor's full rotation");
                // Springtide Storm and Electro Shot turn their subject toward the
                // opponent even though the marker sits on the defender's side.
                if (PcConvert.TrinityTimeline.CompositionAxis("CenterPosition",0,-1,(0,1))!=(0f,1f) ||
                    PcConvert.TrinityTimeline.CompositionAxis("point_def",0,-1,(2,0))!=(1f,0f) ||
                    PcConvert.TrinityTimeline.CompositionAxis("point_def",0,-1,null)!=(0f,-1f) ||
                    PcConvert.TrinityTimeline.CompositionAxis("point_sky",0,-1,(0,-1))!=(0f,-1f) ||
                    PcConvert.TrinityTimeline.CompositionAxis("DEF",0,-1,(0,0))!=(0f,-1f) ||
                    PcConvert.TrinityTimeline.CompositionAxis("ATK",0,-1,null)!=(0f,1f))
                    throw new Exception("Camera markers must follow their own current rotation without changing formation shots");
                // A player-side target mirrors its composition unless FlipReverce; an opponent mirrors with it.
                if (!PcConvert.TrinityTimeline.CompositionFlip(true,false,true) || PcConvert.TrinityTimeline.CompositionFlip(true,true,true) ||
                    !PcConvert.TrinityTimeline.CompositionFlip(true,true,false) || PcConvert.TrinityTimeline.CompositionFlip(true,false,false) ||
                    PcConvert.TrinityTimeline.CompositionFlip(false,false,true))
                    throw new Exception("Composition flip must follow the target's side and FlipReverce");
                var sources=PcConvert.NatDexMoveMedia.MotionSources("alternate","base").ToArray();
                if (sources.Length!=6 || sources[2]!=("alternate",2) || sources[3]!=("base",0) ||
                    PcConvert.NatDexMoveMedia.MotionSources("base","base").Count()!=3 ||
                    PcConvert.NatDexMoveMedia.LocatorStance("pm1234_01_00",0,p=>p.EndsWith("_20000_eff.trskl"))!=2 ||
                    PcConvert.NatDexMoveMedia.LocatorStance("pm1234_01_00",1,p=>true)!=1 ||
                    PcConvert.NatDexMoveMedia.LocatorStance("pm1234_01_00",2,p=>false)!=2)
                    throw new Exception("Alternate form motions and joints take precedence over the base rig");
                // A partial action on two stances must not produce a hybrid collapse.
                const string downForm="pm1234_01_00", downBase="pm1234_00_00";
                bool PartialDown(string p)=>p.EndsWith(".trskl") || p.EndsWith("_00520_down01_start.tranm") ||
                    p.EndsWith("_10521_down01_loop.tranm") || p.EndsWith("_10522_down01_end.tranm");
                var downSource=PcConvert.NatDexMoveMedia.DownSource(downForm,downBase,2,
                    p=>PartialDown(p) || p.Contains("/"+downBase+"/"));
                if (PcConvert.NatDexMoveMedia.DownSource(downForm,null,0,PartialDown)!=null ||
                    !downSource.HasValue || !downSource.Value.stem.EndsWith("/"+downBase) || downSource.Value.mode!=2 ||
                    PcConvert.NatDexMoveMedia.DownSource(downForm,downBase,1,p=>true)?.mode!=1 ||
                    PcConvert.TrinityBattleModel.DownClips.Select(x=>x.role).Distinct().Count()!=3 ||
                    PcConvert.TrinityBattleModel.DownClips.Any(x=>PcConvert.TrinityBattleModel.MoveClips.Any(m=>m.role==x.role)))
                    throw new Exception("Faint start, loop and end need one complete source take");
                if (PcConvert.NatDexMoveMedia.LocatorPath("pm1234_00_00",1)!=
                    "pokemon/data/pm1234/pm1234_00_00/locators/pm1234_00_00_10000_eff.trskl")
                    throw new Exception("Effect attachments must follow the selected stance");
                if (!PcConvert.TrinityTimeline.MoveCondition("PokeNushi","DefNoNushi",true,false) ||
                    PcConvert.TrinityTimeline.MoveCondition("DanBoss","DefDanCar",true,false) ||
                    !PcConvert.TrinityTimeline.MoveCondition("DanBoss","DefNoDanCar",false,true))
                    throw new Exception("Only ordinary opponent tracks should drive a projectile");
                {
                    if (PcConvert.HisuiPost.Tint(.2f,.5f,1,.7f)!=(8/255f,54/255f,1f,178/255f))
                        throw new Exception("Hisui object tint requires ordinary RGBA8, independent of the rim HDR multiplier");
                    var edge=PcConvert.HisuiPost.Rim(1,.5f,0,.5f,5);
                    if (edge.r!=127/255f*2 || edge.g!=27/255f*2 || edge.b!=0 ||
                        edge.alpha!=127/255f || edge.power!=32767/6553.5f ||
                        PcConvert.HisuiPost.Rim(2,5,5,1,5).g<=1)
                        throw new Exception("Hisui light must preserve the packed linear HDR colour and quantized exponent");
                    var hisuiPost=new PcConvert.HisuiPost();
                    var keys=new System.Collections.Generic.Dictionary<int,Action>();
                    Action<float> sample=null;
                    void Key(int frame,Action apply)=>keys[frame]=keys.TryGetValue(frame,out var old) ? old+apply : apply;
                    void Ramp(int first,int last,Action<float> apply)=>sample=apply;
                    hisuiPost.Add(138,43,58,true,0,null,Key,Ramp);
                    hisuiPost.Add(139,43,45,false,0,new[]{.5f,.5f,.4f,3f},Key,Ramp);
                    hisuiPost.Add(139,51,58,false,0,new[]{.5f,.5f,0,10f},Key,Ramp);
                    keys[43](); sample(.5f);
                    if (!hisuiPost.Radial || hisuiPost.Blur[2]!=.2f || hisuiPost.Blur[3]!=1.5f)
                        throw new Exception("Lunar Blessing must grow its radial strength and radius together");
                    sample(1); keys[51](); sample(.5f);
                    if (hisuiPost.Blur[2]!=.2f || hisuiPost.Blur[3]!=6.5f || keys.ContainsKey(58))
                        throw new Exception("Hisui radial release must start from the held peak and include the final frame");
                    sample(1); keys[59]();
                    hisuiPost.Add(142,60,60,true,0,null,Key,Ramp);
                    hisuiPost.Add(143,60,61,false,0,new[]{.3f,0,1.03f,0,0,0,1f},Key,Ramp);
                    hisuiPost.Add(142,68,68,false,0,null,Key,Ramp);
                    keys[60](); sample(1);
                    if (!hisuiPost.Feedback || hisuiPost.Radial || hisuiPost.Blur[3]!=10 || hisuiPost.InvScale!=1/1.03f ||
                        hisuiPost.History[4]!=0 || hisuiPost.History[5]!=0 || keys.ContainsKey(61))
                        throw new Exception("Victory Dance must retain its history until the explicit stop");
                    keys[68]();
                    if (hisuiPost.Feedback || hisuiPost.History[0]!=.3f)
                        throw new Exception("A history flag must retain its parameter values while disabled");
                }
                {
                    var rocking=new PcConvert.HisuiShake(43);
                    rocking.Start(6,13,new System.Numerics.Vector3(0,.1f,0),.12f,2,0,default);
                    if (rocking.Sample(5)!=default || Math.Abs(rocking.Sample(6).Y-.12f)>1e-6f ||
                        Math.Abs(rocking.Sample(7).Y+.12f)>1e-6f || rocking.Sample(7)!=rocking.Sample(7))
                        throw new Exception("Hisui camera axis must be normalized, alternating and shared across cameras");
                    rocking.Fade(8,4,0,false);
                    if (Math.Abs(rocking.Sample(8).Y-.12f)>1e-6f ||
                        Math.Abs(rocking.Sample(10).Y-.06f)>1e-6f || rocking.Sample(12)!=default)
                        throw new Exception("Hisui fades must update subsequent endpoints even across skipped ticks");
                    var jitter=new PcConvert.HisuiShake(17);
                    jitter.Start(44,99,default,.01f,20,12,new System.Numerics.Vector3(.03f,.015f,0));
                    var drawn=jitter.Sample(48);
                    if (drawn==default || Math.Abs(drawn.X)>.03f || Math.Abs(drawn.Y)>.015f ||
                        drawn.Z!=0 || jitter.Sample(48)!=drawn)
                        throw new Exception("Random shake must be bounded per axis and roll once per source tick");
                    jitter.Fade(50,30,0,false);
                    if (jitter.Sample(101)!=default)
                        throw new Exception("Hisui shake leaked beyond its release");
                }
                if (PcConvert.NatDexMoveMedia.HisuiTurn(-30,360,true,22,.5f)!=150 ||
                    PcConvert.NatDexMoveMedia.HisuiTurn(-30,720,true,15,.5f)!=645 ||
                    PcConvert.NatDexMoveMedia.HisuiTurn(60,-90,false,7,.5f)!=-15 ||
                    PcConvert.NatDexMoveMedia.HisuiStateRole("idle_emotion_int",3)!=PcConvert.TrinityBattleModel.Role.Roar ||
                    PcConvert.NatDexMoveMedia.HisuiStateRole("one_attack_int",4)!=PcConvert.TrinityBattleModel.Role.Roar)
                    throw new Exception("Hisui Victory Dance and Lunar Blessing lost their turns or graph cues");
                // Lunar Blessing's shrink is cubic-in. The relative 360°
                // spin retains the full turn and position can overshoot.
                if (PcConvert.NatDexMoveMedia.HisuiParticleEase(2,.5f)!=.125f ||
                    360*PcConvert.NatDexMoveMedia.HisuiParticleEase(1,.5f)!=315 ||
                    PcConvert.NatDexMoveMedia.HisuiParticleEase(26,.5f)!=-.375f ||
                    PcConvert.NatDexMoveMedia.HisuiParticleEase(26,1)!=1 ||
                    Math.Abs(PcConvert.NatDexMoveMedia.HisuiParticleEase(32,.5f)-.28125f)>1e-5f ||
                    PcConvert.NatDexMoveMedia.HisuiParticleEase(32,.75f)!=.52734375f ||
                    Math.Abs(PcConvert.NatDexMoveMedia.HisuiParticleEase(5,.5f)-.2928932f)>1e-5f)
                    throw new Exception("Hisui particle curves must use the source ease lookup and allow overshoot");
                if (Math.Abs(PcConvert.NatDexMoveMedia.ScriptEase(1,.5f)-.2928932f)>1e-5f ||
                    PcConvert.NatDexMoveMedia.ScriptEase(5,.5f)!=.75f ||
                    PcConvert.NatDexMoveMedia.ScriptEase(8,.5f)!=.875f ||
                    PcConvert.NatDexMoveMedia.ScriptEase(9,.25f)!=.0625f)
                    throw new Exception("SESD easing family shifted");
                foreach (bool galar in new[]{false,true})
                {
                    float particleSize=PcConvert.TrinityParticles.ParticleBoundsSize(galar);
                    if (particleSize!=(galar ? 10000f : 100f) ||
                        particleSize*PcConvert.TrinityParticles.MoveUnit(galar)!=100f)
                        throw new Exception("Particle culling bounds must cover the same world span in metres and centimetres");
                }
                for (int orientation=0;orientation<8;orientation++)
                    if (PcConvert.TrinityParticles.ReverseMoveTriangles(true,orientation)!=(orientation==0) ||
                        PcConvert.TrinityParticles.ReverseMoveTriangles(false,orientation)!=(orientation!=0))
                        throw new Exception("Move triangles keep the source's front face: camera-facing generated quads and the other meshes and primitives are reversed (E17)");
                if (PcConvert.TrinityParticles.Emitter.StretchTicks(true,true,10f)!=1f ||
                    PcConvert.TrinityParticles.Emitter.StretchTicks(false,true,10f)!=0f ||
                    PcConvert.TrinityParticles.Emitter.StretchTicks(true,false,10f)!=0f ||
                    PcConvert.TrinityParticles.Emitter.StretchTicks(true,true,0f)!=0f)
                    throw new Exception("Galar stretch must use the transformed one-tick displacement only when supplied");
                var emitterRows=new byte[0x750];
                foreach (int at in new[]{256,260,264}) BitConverter.GetBytes(1f).CopyTo(emitterRows,at);
                PcConvert.TrinityParticles.Emitter.SetRefractionExtent(emitterRows,960,540);
                if (BitConverter.ToSingle(emitterRows,256)!=1f/960 || BitConverter.ToSingle(emitterRows,260)!=1f/540 ||
                    BitConverter.ToSingle(emitterRows,264)!=1f)
                    throw new Exception("Move distortion must use the horizontal and vertical texel sizes");
                foreach (float depth in new[]{20f,-2f,0f})
                {
                    BitConverter.GetBytes(1f).CopyTo(emitterRows,13*16+4);
                    BitConverter.GetBytes(depth).CopyTo(emitterRows,13*16+8);
                    BitConverter.GetBytes(6f).CopyTo(emitterRows,94*16);
                    BitConverter.GetBytes(.5f).CopyTo(emitterRows,94*16+8);
                    BitConverter.GetBytes(5f).CopyTo(emitterRows,95*16);
                    BitConverter.GetBytes(200f).CopyTo(emitterRows,95*16+4);
                    PcConvert.TrinityParticles.Emitter.ConvertDepthBias(emitterRows);
                    if (Math.Abs(BitConverter.ToSingle(emitterRows,13*16+8)-depth/100f)>1e-6f ||
                        BitConverter.ToSingle(emitterRows,13*16+4)!=1f)
                        throw new Exception("View-space particle bias must use metres without changing the pivot");
                    if (Math.Abs(BitConverter.ToSingle(emitterRows,94*16)-.06f)>1e-6f ||
                        BitConverter.ToSingle(emitterRows,94*16+8)!=.5f ||
                        BitConverter.ToSingle(emitterRows,95*16)!=5f ||
                        BitConverter.ToSingle(emitterRows,95*16+4)!=2f)
                        throw new Exception("Convert Galar depth cutoff and softness without altering alpha or stretch");
                }
                var block=new byte[16];
                block[0]=0xe3;
                var bc2Pixels=PcConvert.Bc.Decode(block,0,4,4,PcConvert.Bc.DXT3);
                if (bc2Pixels[3]!=51 || bc2Pixels[7]!=238)
                    throw new Exception("BC2 explicit alpha nibble order");
                var wave=new byte[48];
                void Put(int index,int value)=>BitConverter.GetBytes(value).CopyTo(wave,index);
                Put(0,0x46464952); Put(4,40); Put(8,0x45564157); Put(12,0x20746d66);
                Put(16,16); Put(24,48000); Put(36,0x61746164); Put(40,4); Put(44,0x0001ffff);
                foreach (int channels in new[]{1,2})
                {
                    Put(20,1|(channels<<16)); Put(28,96000*channels); Put(32,(16<<16)|2*channels);
                    var soundData=PcConvert.NatDexMoveMedia.Wave(wave);
                    if (soundData.rate!=48000 || soundData.channels!=channels || !soundData.pcm.SequenceEqual(new short[]{-1,1}))
                        throw new Exception("PCM16 move audio layout");
                }
                Put(40,2);
                try
                {
                    PcConvert.NatDexMoveMedia.Wave(wave);
                    throw new Exception("Truncated stereo sample accepted");
                }
                catch (System.IO.InvalidDataException) { }
                GalarAudioBanks();
                // Synthetic Wwise switch with two sound variations. A shared
                // recording is safe to extract, two different ones are not.
                string bankFile=Path.GetTempFileName();
                try
                {
                    using (var writer=new BinaryWriter(File.Create(bankFile)))
                    {
                        writer.Write(0x44484b42); writer.Write(4); writer.Write(128);
                        writer.Write(0x58444944); writer.Write(12);
                        writer.Write(44); writer.Write(0); writer.Write(12);
                        writer.Write(0x41544144); writer.Write(12);
                        writer.Write(0x46464952); writer.Write(4); writer.Write(0x45564157);
                    }
                    var audioBank=new PcConvert.NatDexVoice.Bank(bankFile);
                    byte[] Node(uint key,byte kind,int length)
                    {
                        var data=new byte[length];
                        BitConverter.GetBytes(key).CopyTo(data,0);
                        audioBank.Nodes.Add(key,(kind,data));
                        return data;
                    }
                    var play=Node(PcConvert.NatDexVoice.Hash("test"),4,9);
                    play[4]=1; play[5]=12;
                    var actionNode=Node(12,3,10);
                    actionNode[4]=3; actionNode[5]=4; actionNode[6]=13;
                    var sw=Node(13,6,54);
                    sw[5]=41; sw[9]=22; sw[14]=2; sw[18]=14; sw[22]=15; sw[26]=2;
                    sw[30]=21; sw[34]=1; sw[38]=14;
                    sw[42]=22; sw[46]=1; sw[50]=15;
                    var firstSound=Node(14,2,13);
                    var defaultSound=Node(15,2,13);
                    firstSound[9]=defaultSound[9]=44;
                    if (audioBank.SkillParts("test").Single().sound!=defaultSound)
                        throw new Exception("Switch lost its default sound parameters");
                    firstSound[9]=45;
                    try
                    {
                        audioBank.SkillParts("test");
                        throw new Exception("Different switch media collapsed");
                    }
                    catch (InvalidDataException) { }
                }
                finally { File.Delete(bankFile); }
                var bankCue=(2,"test/burst.ptcl");
                var soundCue=(150,"PLAY_TEST");
                var dummyCue=(2,"cmn_collision/cmn_collision_dummy.ptcl");
                var pair=new[]{bankCue,soundCue};
                if (!PcConvert.NatDexMoveMedia.HisuiReady(new[]{bankCue},_=>true) ||
                    PcConvert.NatDexMoveMedia.HisuiReady(new[]{dummyCue},_=>true) ||
                    PcConvert.NatDexMoveMedia.HisuiReady(pair,path=>path.EndsWith(".wav")) ||
                    PcConvert.NatDexMoveMedia.HisuiReady(pair,path=>path.EndsWith(".ptcl")) ||
                    !PcConvert.NatDexMoveMedia.HisuiReady(pair,path=>
                        path==PcConvert.TrinityArchive.Hash(bankCue.Item2).ToString("x16")+".ptcl" ||
                        path==Path.Combine("Audio",PcConvert.NatDexVoice.Hash(soundCue.Item2).ToString("x8")+"_00.wav")))
                    throw new Exception("Hisui media fallback");
                (bool,bool,bool) Mask(byte x,byte y,byte z,bool present=true)
                {
                    var bytes=new byte[44];
                    BitConverter.GetBytes(36).CopyTo(bytes,0);
                    BitConverter.GetBytes((ushort)26).CopyTo(bytes,4);
                    BitConverter.GetBytes((ushort)8).CopyTo(bytes,6);
                    if (present) BitConverter.GetBytes((ushort)4).CopyTo(bytes,28);
                    BitConverter.GetBytes(32).CopyTo(bytes,36);
                    bytes[40]=x; bytes[41]=y; bytes[42]=z;
                    return PcConvert.NatDexMoveMedia.HisuiAxes(new PcConvert.TrinityTable(bytes));
                }
                if (Mask(1,0,1)!=(true,false,true) || Mask(0,1,0)!=(false,true,false) ||
                    Mask(0,0,0)!=(false,false,false) || Mask(0,0,0,false)!=(true,true,true))
                    throw new Exception("Hisui independent movement axes");
                string Script(int id,int species,int form)=>PcConvert.NatDexMoveMedia.HisuiScript(id,species,form);
                if (Script(827,903,0)!="ew827_pokeonly" || Script(828,899,0)!="ew828_pokeonly" ||
                    Script(831,905,0)!="ew831_pokeonly" || Script(831,905,1)!="ew831_pokeonly_1" ||
                    Script(837,549,1)!="ew837_pokeonly" || Script(837,549,0)!="ew837" ||
                    Script(838,901,1)!="ew838_pokeonly" || Script(840,628,1)!="ew840_pokeonly" ||
                    Script(843,724,1)!="ew843_pokeonly" || Script(843,724,0)!="ew843" || Script(845,503,1)!="ew845_pokeonly" ||
                    Script(830,900,0)!="ew830" || Script(836,713,1)!="ew836" || Script(844,157,1)!="ew844" || Script(827,235,0)!="ew827")
                    throw new Exception("Legends Arceus owner scripts must follow the game's own table");
                // One Global light table with four scalars, then the chain's rules at those values.
                var look=new PcConvert.HisuiLook(.2f,.2f,.865f,2);
                if (Enumerable.Range(2,5).Any(level=>look.Taps(level)!=2) || new PcConvert.HisuiLook(1,1,1,1).Taps(2)!=5 ||
                    Math.Abs(look.Share(2)-.8f/6)>1e-6f || Math.Abs(look.Share(3)-.18f)>1e-6f || look.Share(4)!=.25f ||
                    Math.Abs(look.Share(5)-1/3f)>1e-6f || look.Share(6)!=.5f ||
                    look.Rolloff(.5f)!=1 || Math.Abs(2*look.Rolloff(2)-1)>1e-6f || new PcConvert.HisuiLook(.2f,.2f,1,1).Rolloff(3)!=1 ||
                    PcConvert.HisuiLook.Halvings(720)!=1 || PcConvert.HisuiLook.Halvings(1080)!=1 || PcConvert.HisuiLook.Halvings(2160)!=2)
                    throw new Exception("Legends Arceus glow levels or highlight roll-off changed");
                // A 50 degree lens stands at the source's own distance; a narrower one further back.
                if (Math.Abs(PcConvert.HisuiFraming.Distance(MathF.Tan(25*MathF.PI/180))-4.6098f)>.001f ||
                    PcConvert.HisuiFraming.Distance(.2f)<=PcConvert.HisuiFraming.Distance(.4f))
                    throw new Exception("Legends Arceus viewing distance changed");
                PcConvert.HisuiFraming.Box Body(float x,float y,float half,float depth)
                {
                    var box=default(PcConvert.HisuiFraming.Box);
                    box.Add(x-half,y-half,depth,.5f,2);
                    box.Add(x+half,y+half,depth,.5f,2);
                    return box;
                }
                if (Body(0,0,1,5).Large || !Body(0,0,2,5).Large || !Body(0,0,1,5).Hides(Body(.2f,0,.5f,10)) ||
                    Body(0,0,1,5).Hides(Body(6,0,.5f,10)))
                    throw new Exception("Legends Arceus crowded view test changed");
                var starTeams=Enumerable.Range(896,5).Select(PcConvert.NatDexMoveMedia.StarTeam).ToArray();
                var starNames=new System.Collections.Generic.Dictionary<string,int>();
                if (starTeams.Select(t=>t.rider).Distinct().Count()!=5 || starTeams.Select(t=>t.paint).Distinct().Count()!=5 ||
                    PcConvert.TrinityMotion.BindingName("motor",starNames)!="motor" ||
                    PcConvert.TrinityMotion.BindingName("motor",starNames)!="motor#1" ||
                    PcConvert.TrinityMotion.BindingName("motor",null)!="motor")
                    throw new Exception("Starmobile team or duplicate motor identity lost");
                var starClips=new System.Collections.Generic.Dictionary<string,PcConvert.TrinityMotion>{
                    ["start"]=new(4),["loop"]=new(7),["end"]=new(27),["idle"]=new(76)
                };
                foreach (var (tick,key,sample) in new[]{(25,"idle",12.5f),(26,"start",0f),(32,"loop",0f),
                    (44,"loop",0f),(55,"loop",5.5f),(56,"end",0f),(108,"idle",0f)})
                {
                    var pose=PcConvert.NatDexMoveMedia.StarPose(starClips,tick,26,56);
                    if (pose.motion!=starClips[key] || Math.Abs(pose.sample-sample)>.001f)
                        throw new Exception("Starmobile startup, loop, exit or idle clock at "+tick);
                }
                var starSpeaker=new System.Collections.Generic.Dictionary<string,PcConvert.TrinityMotion>{
                    ["attack"]=new(151),["idle"]=new(76)
                };
                if (PcConvert.NatDexMoveMedia.StarPose(starSpeaker,86,26,87).sample!=30 ||
                    PcConvert.NatDexMoveMedia.StarPose(starSpeaker,87,26,87).motion!=starSpeaker["idle"])
                    throw new Exception("Starmobile accessory exited on the chassis cue");
                foreach (var (moveId,ownerId,ownerForm) in new[]{(781,888,1),(782,889,1),(794,865,0),(795,890,0),
                    (801,80,2),(824,898,1),(826,199,1)})
                    if (!PcConvert.NatDexMoveMedia.SignatureOwner(moveId,ownerId,ownerForm) ||
                        PcConvert.NatDexMoveMedia.SignatureOwner(moveId,ownerId,ownerForm+1))
                        throw new Exception("Galar owner timeline crossed a form boundary");
                if (PcConvert.NatDexMoveMedia.SignatureSlot(9)!="to_ba20_buturi02" ||
                    PcConvert.NatDexMoveMedia.SignatureSlot(12)!="to_ba21_tokusyu01" ||
                    PcConvert.NatDexMoveMedia.SignatureSlot(13)!="to_ba21_tokusyu02" ||
                    PcConvert.NatDexMoveMedia.SignatureSlot(31)!=null ||
                    !PcConvert.NatDexMoveMedia.SignatureActions(898,2).SequenceEqual(new[]{"to_ba21_tokusyu01"}) ||
                    !PcConvert.NatDexMoveMedia.SignatureActions(890,1).SequenceEqual(new[]{"to_ba50_wideuse01","to_ba50_wideuse02"}) ||
                    !PcConvert.NatDexMoveMedia.SignatureActions(890,0).Contains("to_ba50_wideuse03") ||
                    !PcConvert.NatDexMoveMedia.SignatureState("to_ba50_wideuse03") ||
                    PcConvert.NatDexMoveMedia.SignatureState("to_ba50_wideuse04") ||
                    !PcConvert.NatDexMoveMedia.SignatureOwner(744,890,0) ||
                    PcConvert.NatDexMoveMedia.SignatureOwner(744,890,1) ||
                    !PcConvert.NatDexMoveMedia.SignatureOwner(825,898,2) ||
                    PcConvert.NatDexMoveMedia.SignatureOwner(825,898,1) ||
                    !PcConvert.NatDexMoveMedia.SignatureOwner(816,893,1) ||
                    PcConvert.NatDexMoveMedia.SignatureOwner(816,151,0) ||
                    PcConvert.NatDexMoveMedia.SignatureOwner(817,892,1) ||
                    !PcConvert.NatDexMoveMedia.SignatureOwner(818,892,1) ||
                    PcConvert.NatDexMoveMedia.SignatureOwner(823,145,0))
                    throw new Exception("Galar signature route must match both species and form");
                var script=new byte[76];
                void Word(int offset,int value) => BitConverter.GetBytes(value).CopyTo(script,offset);
                System.Text.Encoding.ASCII.GetBytes("SESD").CopyTo(script,0);
                Word(4,4); Word(16,1); Word(20,1);
                Word(24,123); Word(32,4);
                Word(36,8); Word(40,13); Word(44,7); Word(56,1); Word(60,123); Word(68,456); Word(72,-1);
                var record=PcConvert.NatDexMoveMedia.GalarCues(script).Single();
                if (record.group!=7 || !record.conditional || record.start!=8 || record.end!=13 || record.command!=123 ||
                    BitConverter.ToInt32(record.payload.Span)!=456)
                    throw new Exception("Galar cue dictionary alignment");
                if (!PcConvert.NatDexMoveMedia.GalarCues(script,true).Single().conditional)
                    throw new Exception("Unknown Galar selector accepted");
                BitConverter.GetBytes(0xce454976f69f0033UL).CopyTo(script,48);
                foreach (bool local in new[]{true,false})
                    if (PcConvert.NatDexMoveMedia.SingleSlot(local ? 4 : 3,local)!=1 ||
                        PcConvert.NatDexMoveMedia.SingleSlot(local ? 3 : 4,local)!=0 ||
                        PcConvert.NatDexMoveMedia.SingleSlot(1,local)!=1)
                        throw new Exception("Galar absolute slot must follow the defender on either side");
                foreach (bool local in new[]{true,false})
                    if (PcConvert.NatDexMoveMedia.SingleSlot(0,local)!=0)
                        throw new Exception("Galar attacker slot must stay the attacker");
                // Move targets (Pml.WazaData.WazaTarget) that bind the move to its user alone.
                if (!new[]{6,7,8,10}.All(PcConvert.NatDexMoveMedia.SelfTarget) ||
                    new[]{0,1,2,3,4,5,9,11,12,13}.Any(PcConvert.NatDexMoveMedia.SelfTarget))
                    throw new Exception("Self-target moves must follow the move's target field");
                CheckParticleRetry();
                // Converter version stamp: an unstamped or older bundle is stale, a current one is not, and a move that
                // cannot be compiled again (model effects without effect.bnsh) is kept.
                {
                    string mods=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"lustre_stamp_"+Guid.NewGuid().ToString("N"));
                    try
                    {
                        string moves=System.IO.Path.Combine(mods,"m","NatDex","Moves");
                        foreach (string f in new[]{"851","880","Galar","notes"})
                        {
                            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(moves,f));
                            System.IO.File.WriteAllText(System.IO.Path.Combine(moves,f,"particles.bundle"),"");
                        }
                        System.IO.File.WriteAllText(System.IO.Path.Combine(moves,"880","a.effect"),"");
                        string weather=System.IO.Path.Combine(mods,"m","Mega","Weather");
                        System.IO.Directory.CreateDirectory(weather);
                        // A failed compile leaves only its coverage report: the folder is still compiled again.
                        System.IO.File.WriteAllText(System.IO.Path.Combine(weather,"water"+PcConvert.TrinityPresentation.ShaderCoverage),"");
                        var kept=new System.Collections.Generic.List<string>();
                        var stale=PcConvert.MoveBundleUpgrade.Stale(System.IO.Directory.GetDirectories(mods),kept).Select(x=>System.IO.Path.GetFileName(x.folder)).ToArray();
                        if (!stale.SequenceEqual(new[]{"851","Galar","Weather"}) || kept.Count!=1 || !kept[0].EndsWith("880"))
                            throw new Exception("Unstamped bundles must be rebuilt, except a move without its effect programs");
                        // Only the compile's own stamp (version + digest of the bundles it wrote) marks a bundle current: a bare
                        // current number (hand-written, or from before the digest) does not, and neither does a stamp whose
                        // bundle was replaced afterwards (copied in from other data).
                        string galar=System.IO.Path.Combine(moves,"Galar");
                        System.IO.File.WriteAllText(System.IO.Path.Combine(moves,"851","particles.bundle"),"compiled");
                        PcConvert.MoveBundleUpgrade.WriteStamp(System.IO.Path.Combine(moves,"851"));
                        System.IO.File.WriteAllText(System.IO.Path.Combine(galar,PcConvert.MoveBundleUpgrade.StampFile),
                            PcConvert.MoveBundleUpgrade.ConverterVersion+"\n");
                        System.IO.File.WriteAllText(System.IO.Path.Combine(moves,"notes","particles.bundle"),"compiled");
                        PcConvert.MoveBundleUpgrade.WriteStamp(System.IO.Path.Combine(moves,"notes"));
                        System.IO.File.WriteAllText(System.IO.Path.Combine(moves,"notes","particles.bundle"),"copied in");
                        System.IO.File.WriteAllText(System.IO.Path.Combine(weather,PcConvert.MoveBundleUpgrade.StampFile),"0\n");
                        stale=PcConvert.MoveBundleUpgrade.Stale(System.IO.Directory.GetDirectories(mods)).Select(x=>System.IO.Path.GetFileName(x.folder)).ToArray();
                        if (!stale.SequenceEqual(new[]{"Galar","Weather"}) ||
                            PcConvert.MoveBundleUpgrade.StampOf(System.IO.Path.Combine(moves,"851"))!=PcConvert.MoveBundleUpgrade.ConverterVersion ||
                            PcConvert.MoveBundleUpgrade.StampOf(galar)!=0 ||
                            PcConvert.MoveBundleUpgrade.StampOf(System.IO.Path.Combine(moves,"notes"))!=0)
                            throw new Exception("Only the compile's own stamp may keep its bundle; a bare number or a replaced bundle is stale");
                        // A compile that left no bundle (only its coverage report) is not stamped.
                        PcConvert.MoveBundleUpgrade.WriteStamp(weather);
                        if (System.IO.File.Exists(System.IO.Path.Combine(weather,PcConvert.MoveBundleUpgrade.StampFile)))
                            throw new Exception("A compile without a bundle must leave no stamp");
                    }
                    finally { if (System.IO.Directory.Exists(mods)) System.IO.Directory.Delete(mods,true); }
                }
                // gpuProgramIDs: a registry among the working files keeps an ID from another pass also in a later process (here: the
                // registry read again), a pass with the same content gets its ID back, and without a registry the first use
                // marks the IDs of its converted bundles taken (none here).
                {
                    string root=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"lustre_ids_"+Guid.NewGuid().ToString("N"));
                    try
                    {
                        PcConvert.DataPlaces.Cache=root;
                        using (PcConvert.GpuProgramIds.Hold())
                            if (!PcConvert.GpuProgramIds.Claim(0x12345678,7) || PcConvert.GpuProgramIds.Claim(0x12345678,8) ||
                                !PcConvert.GpuProgramIds.Claim(0x12345678,7))
                                throw new Exception("A gpuProgramID must stay with the pass that took it");
                        using (PcConvert.GpuProgramIds.Hold())
                            if (PcConvert.GpuProgramIds.Claim(0x12345678,8) || !PcConvert.GpuProgramIds.Claim(0x12345678,7) ||
                                new System.IO.FileInfo(System.IO.Path.Combine(root,PcConvert.GpuProgramIds.FileName)).Length!=12)
                                throw new Exception("The gpuProgramID registry must outlive the process");
                    }
                    finally
                    {
                        if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root,true);
                    }
                }
                GalarFieldScales();
                GalarLocatorChecks();
                if (PcConvert.NatDexMoveMedia.BattleRatio(400,100)!=.25f ||
                    PcConvert.NatDexMoveMedia.BattleRatio(25,50)!=2f)
                    throw new Exception("Galar signature scale did not use battle / model height");
                // The scene fits the drawn battler to Galar's battle height once (Eternatus: 3.2 m drawn at 4.5 m),
                // and leaves an unknown size alone.
                if (Math.Abs(PcConvert.NatDexMoveMedia.SignatureFit(3.2f,4.5f)-.7111111f)>1e-6f ||
                    PcConvert.NatDexMoveMedia.SignatureFit(3.2f,3.2f)!=1f ||
                    PcConvert.NatDexMoveMedia.SignatureFit(0,4.5f)!=1f || PcConvert.NatDexMoveMedia.SignatureFit(3.2f,0)!=1f ||
                    PcConvert.NatDexMoveMedia.SignatureFit(66f,3.2f)!=66f/3.2f)
                    throw new Exception("Galar signature scale must fit the drawn height once");
                // Violet's cue scale: a battler's size class (S user .55, LL target 2, unknown 1); another object's
                // stored AdjustScale factor, or 1 without one.
                if (PcConvert.TeraMedia.ActorSizeScale("ATK",0,3,null)!=.55f || PcConvert.TeraMedia.ActorSizeScale("DEF01",0,3,null)!=2f ||
                    PcConvert.TeraMedia.ActorSizeScale("DEF",1,-1,.5f)!=1f || PcConvert.TeraMedia.ActorSizeScale("ATK",2,1,null)!=1.75f ||
                    PcConvert.TeraMedia.ActorSizeScale("hit01",0,0,1.75f)!=1.75f || PcConvert.TeraMedia.ActorSizeScale("hit01",0,0,null)!=1f)
                    throw new Exception("Move cue size scale must follow Violet's actor and stored-object rules");
                static bool Near(float a,float b)=>Math.Abs(a-b)<1e-4f;
                if (!Near(PcConvert.TrinityTimeline.ShakeAmplitude(.1f,.2f,5,.5f,5,.5f),.1f) ||
                    !Near(PcConvert.TrinityTimeline.ShakeAmplitude(.1f,2.75f,5,.5f,5,.5f),.05f) ||
                    PcConvert.TrinityTimeline.ShakeAmplitude(.1f,5.5f,15,.5f,5,.5f)!=0 ||
                    PcConvert.TrinityTimeline.ShakeAmplitude(.4f,6f,5,.5f,20,.5f)!=0 ||
                    !Near(PcConvert.TrinityTimeline.ShakeAmplitude(.2f,0,5,.5f,5,1/6f),.1f) ||
                    PcConvert.TrinityTimeline.ShakeAmplitude(.2f,0,5,.5f,5,0)!=0 ||
                    // CameraShakeFade 910: StartValue .12, EndValue 0 -> slope -.12
                    !Near(PcConvert.TrinityTimeline.ShakeAmplitude(.12f,-.12f,0,10,5,15,.5f),.06f) ||
                    !Near(PcConvert.TrinityTimeline.ShakeAmplitude(.12f,-.12f,0,10,5,15,1/6f),.05f))
                    throw new Exception("SV camera shake must follow Violet's squared-range fall-off and sin(pi t) weight");
                // The same linear pass handles the HDR impact, the blue
                // flare and both red Matcha targets before bloom.
                {
                    var shot=PcConvert.TrinityTimeline.ObjectBlendLinear(5,5,.9f,.5f);
                    var flare=PcConvert.TrinityTimeline.ObjectBlendLinear(.2f,.5f,1,.5f);
                    var spray=PcConvert.TrinityTimeline.ObjectBlendLinear(1,0,0,.5f);
                    if (shot!=(2.5f,2.5f,.45f,.5f) || flare!=(.1f,.25f,.5f,.5f) ||
                        spray!=(.5f,0f,0f,.5f) || PcConvert.TrinityTimeline.ObjectBlendLinear(5,5,.9f,0)!=(0f,0f,0f,0f) ||
                        PcConvert.TrinityTimeline.ObjectBlendLinear(5,5,.9f,1)!=(5f,5f,.9f,1f))
                        throw new Exception("SV ObjectBlendColor must preserve premultiplied linear HDR");
                }
                // Legacy ObjectBlendColor is a linear-space mix: black at .8 keeps .2 of the linear colour, so an sRGB .5 surface
                // (linear .214) ends near sRGB .229 (the gamma-space mix gave .1), exactly over black and white; an orange
                // tint keeps its hue; white (2,2,2) at full alpha is a white-out; alpha 0 draws nothing.
                {
                    static float Srgb(float c)=>c<=.0031308f ? 12.92f*c : 1.055f*MathF.Pow(c,1/2.4f)-.055f;
                    static float Linear(float c)=>c<=.04045f ? c/12.92f : MathF.Pow((c+.055f)/1.055f,2.4f);
                    static float Over(float dst,float c,float a)=>c*a+dst*(1-a);
                    var black=PcConvert.TrinityTimeline.ObjectBlendOverlay(0,0,0,.8f);
                    var orange=PcConvert.TrinityTimeline.ObjectBlendOverlay(1,.3f,0,.5f);
                    var white=PcConvert.TrinityTimeline.ObjectBlendOverlay(2,2,2,1);
                    bool near=black.r==0 && Math.Abs(Over(1,0,black.a)-Srgb(.2f))<1e-3f;
                    foreach (float d in new[]{.25f,.5f,.75f})
                        near&=Math.Abs(Over(d,0,black.a)-Srgb(.2f*Linear(d)))<.025f;
                    float cr=Over(.5f,orange.r,orange.a), cg=Over(.5f,orange.g,orange.a), cb=Over(.5f,orange.b,orange.a);
                    if (!near || !(cr>cg && cg>cb && cb<.5f) || !(white.r>.999f && white.g>.999f && white.b>.999f && white.a>.999f) ||
                        PcConvert.TrinityTimeline.ObjectBlendOverlay(1,1,1,0)!=(0f,0f,0f,0f))
                        throw new Exception("ObjectBlendColor must follow Violet's linear-space mix of the shaded colour");
                }
                // Arena probe maths (PcSceneProbe, SV-8): the cube's texels cover the sphere once, face centres point along their axes,
                // a uniform sky gives the same diffuse everywhere, a sky lit only from above gives full light up and none down, and
                // the ambient term makes the effect program's probeGain() exactly 1.
                {
                    const int n=16;
                    float total=0;
                    for (int y=0;y<n;y++) for (int x=0;x<n;x++) total+=6*PcConvert.SceneProbeMath.TexelAngle(x,y,n);
                    var axes=new[]{System.Numerics.Vector3.UnitX,-System.Numerics.Vector3.UnitX,System.Numerics.Vector3.UnitY,
                        -System.Numerics.Vector3.UnitY,System.Numerics.Vector3.UnitZ,-System.Numerics.Vector3.UnitZ};
                    bool ok=Math.Abs(total-4*MathF.PI)<.05f;          // (texel-centre sum, 0.1 % over at 16)
                    for (int f=0;f<6;f++)
                        ok&=System.Numerics.Vector3.Distance(PcConvert.SceneProbeMath.Direction(f,n/2,n/2,n+1),axes[f])<1e-4f;
                    // +Z face, rows top to bottom: the top row looks up, the right column looks toward +X
                    ok&=PcConvert.SceneProbeMath.Direction(4,n/2,0,n).Y>.6f && PcConvert.SceneProbeMath.Direction(4,n-1,n/2,n).X>.6f;
                    var uniform=new System.Numerics.Vector3[6][];
                    var sky=new System.Numerics.Vector3[6][];
                    for (int f=0;f<6;f++)
                    {
                        uniform[f]=new System.Numerics.Vector3[n*n];
                        sky[f]=new System.Numerics.Vector3[n*n];
                        for (int y=0;y<n;y++) for (int x=0;x<n;x++)
                        {
                            uniform[f][y*n+x]=new(.3f,.5f,.7f);
                            sky[f][y*n+x]=PcConvert.SceneProbeMath.Direction(f,x,y,n).Y>0 ? System.Numerics.Vector3.One : System.Numerics.Vector3.Zero;
                        }
                    }
                    var flat=PcConvert.SceneProbeMath.Project(uniform,n);
                    foreach (var d in axes.Append(System.Numerics.Vector3.Normalize(new(1,1,1))))
                        ok&=System.Numerics.Vector3.Distance(PcConvert.SceneProbeMath.DiffuseAt(flat,d),new(.3f,.5f,.7f))<.01f;
                    var lit=PcConvert.SceneProbeMath.Project(sky,n);
                    float up=PcConvert.SceneProbeMath.DiffuseAt(lit,System.Numerics.Vector3.UnitY).X, down=PcConvert.SceneProbeMath.DiffuseAt(lit,-System.Numerics.Vector3.UnitY).X,
                        side=PcConvert.SceneProbeMath.DiffuseAt(lit,System.Numerics.Vector3.UnitX).X;
                    ok&=Math.Abs(up-1)<.1f && down<.1f && Math.Abs(side-.5f)<.05f;
                    var ambient=PcConvert.SceneProbeMath.Ambient(flat);
                    var sum=axes.Aggregate(System.Numerics.Vector3.Zero,(a,d)=>a+PcConvert.SceneProbeMath.DiffuseAt(flat,d));
                    ok&=System.Numerics.Vector3.Distance(ambient*(6*MathF.PI)/sum,System.Numerics.Vector3.One)<1e-4f;
                    ok&=Math.Abs(PcConvert.SceneProbeMath.Linear(1)-1)<1e-5f && Math.Abs(PcConvert.SceneProbeMath.Linear(.5f)-.214f)<.001f;
                    if (!ok) throw new Exception("Arena probe maths");
                }
                // PLA and the native sequence editor use different ordinals.
                if (PcConvert.NatDexMoveMedia.HisuiNode(2)!="eff_attack02" ||
                    PcConvert.NatDexMoveMedia.HisuiNode(3)!="eff_rangeattack01" ||
                    PcConvert.NatDexMoveMedia.HisuiNode(4)!="eff_rangeattack02" ||
                    PcConvert.NatDexMoveMedia.HisuiNode(5)!="eff_center01" ||
                    PcConvert.NatDexMoveMedia.HisuiNode(6)!="eff_front01" ||
                    PcConvert.NatDexMoveMedia.HisuiNode(8)!="eff_overhead01" ||
                    PcConvert.NatDexMoveMedia.HisuiNode(19)!="origin")
                    throw new Exception("Hisui anchors must resolve before native fallback");
                // Duplicate animation lanes write a single trigger per tick.
                // Text clears and a single gauge event must not start an
                // attack or collapse several distinct reactions into one.
                var hisuiActions=PcConvert.NatDexMoveMedia.HisuiActions(new[]{
                    (31,1,0,0),(32,4,0,0),(32,4,0,0),(33,6,0,0),(34,8,0,0),
                    (37,11,1,1),(37,12,1,2),(37,14,1,1),(37,15,0,1),(37,17,1,1),
                    (175,18,0,0),(170,21,0,0),(170,21,0,0)
                });
                if (!hisuiActions.SequenceEqual(new[]{
                    (1,PcConvert.TrinityBattleModel.Role.Strike),(4,PcConvert.TrinityBattleModel.Role.Strike2),
                    (6,PcConvert.TrinityBattleModel.Role.Special),(8,PcConvert.TrinityBattleModel.Role.RangeStart),
                    (11,PcConvert.TrinityBattleModel.Role.Damage),(14,PcConvert.TrinityBattleModel.Role.Damage),
                    (17,PcConvert.TrinityBattleModel.Role.Damage)
                })) throw new Exception("Hisui attack, message and damage trigger separation");
                // Legends Arceus loop attack n is the form's rangeattack0n start/loop/end (animation graph states).
                if (string.Join(",",PcConvert.NatDexMoveMedia.HisuiLoopAttack(1))!="0450_rangeattack01_start,0451_rangeattack01_loop,0452_rangeattack01_end" ||
                    string.Join(",",PcConvert.NatDexMoveMedia.HisuiLoopAttack(2))!="0460_rangeattack02_start,0461_rangeattack02_loop,0462_rangeattack02_end" ||
                    System.IO.Path.GetFileName(PcConvert.NatDexMoveMedia.HisuiMotionFile("m",628,1,2))!="628_1_2.lmotion")
                    throw new Exception("Legends Arceus loop attacks must map to the form's rangeattack0n phases");
                static byte[] GfMaterial(string name,int priority,int layer)
                {
                    var body=new System.Collections.Generic.List<byte>();
                    foreach (var n in new[]{name,"s","v","f"}) { body.AddRange(new byte[4]); body.Add((byte)n.Length); body.AddRange(System.Text.Encoding.ASCII.GetBytes(n)); }
                    body.AddRange(new byte[168]); body.AddRange(BitConverter.GetBytes(1));
                    body.AddRange(new byte[4]); body.Add(5); body.AddRange(System.Text.Encoding.ASCII.GetBytes("a.tga")); body.AddRange(new byte[42]);
                    while (body.Count%16!=0) body.Add(0);
                    foreach (int word in new[]{16,priority,0,layer}) body.AddRange(BitConverter.GetBytes(word));
                    body.AddRange(new byte[16]);
                    var head=new System.Collections.Generic.List<byte>(System.Text.Encoding.ASCII.GetBytes("material"));
                    head.AddRange(BitConverter.GetBytes(body.Count)); head.AddRange(BitConverter.GetBytes(-1));
                    return head.Concat(body).ToArray();
                }
                var typeCutPack=GfMaterial("ground",1,1).Concat(GfMaterial("dome",0,1)).Concat(GfMaterial("mist",1,1)).ToArray();
                var gesturePack=GfMaterial("lines",0,1).Concat(GfMaterial("base",0,0)).ToArray();
                if (!PcConvert.UltraDrawOrder.Ranks(typeCutPack,new[]{"mist","ground","dome","ground"}).SequenceEqual(new[]{1,2,0,3}) ||
                    !PcConvert.UltraDrawOrder.Ranks(gesturePack,new[]{"lines","base"}).SequenceEqual(new[]{1,0}))
                    throw new Exception("Ultra Sun pack parts must draw by material layer, then priority, then mesh order");
                try
                {
                    PcConvert.NatDexMoveMedia.BattleRatio(0,100);
                    throw new Exception("Invalid Galar height accepted");
                }
                catch (System.IO.InvalidDataException) { }
                if (PcConvert.NatDexMoveMedia.SpecialSide(0)!=0 ||
                    PcConvert.NatDexMoveMedia.SpecialSide(1)!=1 || PcConvert.NatDexMoveMedia.SpecialSide(2)!=1)
                    throw new Exception("Galar field position misplaced an impact on the attacker");
                GalarColour();
                GalarScreenChecks.Run();
                var targetStage=(byte[])script.Clone();
                BitConverter.GetBytes(PcConvert.TrinityArchive.Hash("GaugeDamage")).CopyTo(targetStage,24);
                BitConverter.GetBytes(PcConvert.TrinityArchive.Hash("GaugeDamage")).CopyTo(targetStage,60);
                var combined=PcConvert.NatDexMoveMedia.GalarPlayback(script,802,0,true,1,1,targetStage);
                if (combined.Length!=2 || combined[0].end!=13 || combined[1].start!=22 || combined[1].end!=27)
                    throw new Exception("Misty Explosion must append its target stage after the blast");
                foreach (int side in new[]{1,2})
                {
                    Word(56,side);
                    if (PcConvert.NatDexMoveMedia.GalarCues(script,side==1).Single().conditional ||
                        PcConvert.NatDexMoveMedia.GalarCues(script,side!=1).Any() ||
                        !PcConvert.NatDexMoveMedia.GalarCues(script).Single().conditional)
                        throw new Exception("Ally and enemy keys must remain distinct");
                }
                BitConverter.GetBytes(0x086f0614a7ca4f16UL).CopyTo(script,48);
                Word(56,100);
                if (!PcConvert.NatDexMoveMedia.GalarCues(script,true,2,0).Any() ||
                    PcConvert.NatDexMoveMedia.GalarCues(script,true,1,2).Any() ||
                    !PcConvert.NatDexMoveMedia.GalarCues(script,true).Single().conditional)
                    throw new Exception("Galar size selection must use the correct battler");
                // BDSP's GetSize()==Size.L: an XL (3) attacker is neither L nor under M.
                if (PcConvert.NatDexMoveMedia.GalarCues(script,true,3,0).Any())
                    throw new Exception("Galar size L must be exactly L");
                Word(56,101);
                if (!PcConvert.NatDexMoveMedia.GalarCues(script,true,1,0).Any() || PcConvert.NatDexMoveMedia.GalarCues(script,true,3,0).Any())
                    throw new Exception("Galar size under M must exclude L and XL");
                BitConverter.GetBytes(0x9bc53d11f9eb957bUL).CopyTo(script,48);
                Word(56,60);
                if (!PcConvert.NatDexMoveMedia.GalarCues(script,true,rare:true).Any() ||
                    PcConvert.NatDexMoveMedia.GalarCues(script,true,rare:false).Any() ||
                    !PcConvert.NatDexMoveMedia.GalarCues(script,true).Single().conditional)
                    throw new Exception("Galar shiny selection must follow the attacker's rare flag");
                BitConverter.GetBytes(0x48fc95125c069b9dUL).CopyTo(script,48);
                Word(56,4);
                if (!PcConvert.NatDexMoveMedia.GalarCues(script,true,doubles:true).Any() ||
                    PcConvert.NatDexMoveMedia.GalarCues(script,true).Any())
                    throw new Exception("Galar not-single keys must play only in doubles");
                {
                    // ew813's SpecialChainAttakDefine: 0-52, 54-118, 120-190, three empty pairs.
                    var chainTable=new byte[48];
                    int[] chainPairs={0,52,54,118,120,190};
                    for (int i=0;i<chainPairs.Length;i++) BitConverter.GetBytes(chainPairs[i]).CopyTo(chainTable,4*i);
                    var chainKeys=new[]{(0,0,PcConvert.TrinityArchive.Hash("SpecialChainAttakDefine"),new ReadOnlyMemory<byte>(chainTable),0,false)};
                    var chainWindows=PcConvert.NatDexMoveMedia.ChainWindows(chainKeys);
                    if (chainWindows==null || chainWindows.Length!=3 || chainWindows[1]!=(54,118) || chainWindows[2]!=(120,190) ||
                        PcConvert.NatDexMoveMedia.ChainWindows(chainKeys.Take(0))!=null)
                        throw new Exception("Galar strikes must split at SpecialChainAttakDefine's windows");
                }
                BitConverter.GetBytes(0x0f61e7d2fdc48d05UL).CopyTo(script,48);
                Word(56,66);
                if (!PcConvert.NatDexMoveMedia.GalarCues(script,true,0,0,true).Any() ||
                    PcConvert.NatDexMoveMedia.GalarCues(script,true,0,0).Any())
                    throw new Exception("Max branch leaked into an ordinary attack");
                BitConverter.GetBytes(0x48fc95125c069b9dUL).CopyTo(script,48);
                Word(56,2);
                if (!PcConvert.NatDexMoveMedia.GalarPlayback(script,811,0,true,1,1).Any() ||
                    PcConvert.NatDexMoveMedia.GalarPlayback(script,753,0,true,1,1).Any())
                    throw new Exception("Coaching must use its doubles camera");
                Word(32,5);
                try
                {
                    PcConvert.NatDexMoveMedia.GalarCues(script).ToArray();
                    throw new Exception("SESD payload consumed terminator");
                }
                catch (System.IO.InvalidDataException) { }
                if (PcConvert.NatDexMoveMedia.HitBackTicks(true)!=28 ||
                    PcConvert.NatDexMoveMedia.HitBackTicks(false)!=12 ||
                    Math.Abs(PcConvert.NatDexMoveMedia.HitBackAmount(true,6f/28)-1)>.0001f ||
                    Math.Abs(PcConvert.NatDexMoveMedia.HitBackAmount(true,17f/28)-.5f)>.0001f ||
                    PcConvert.NatDexMoveMedia.HitBackAmount(true,1)!=0 ||
                    PcConvert.NatDexMoveMedia.HitBackAmount(false,.5f)!=.875f ||
                    PcConvert.NatDexMoveMedia.HitBackAmount(false,1)!=1)
                    throw new Exception("Shield defender recoil duration, return or held pose");
                // Steel Roller's ball and prop end above their shared floor locator.
                float held=PcConvert.NatDexMoveMedia.ShakeOffset(450,450,.25f,.45f,1);
                if (Math.Abs(PcConvert.NatDexMoveMedia.ShakeOffset(100,0,0,.5f,.5f)-.5f)>.0001f ||
                    Math.Abs(held-1.39058f)>.0001f ||
                    PcConvert.NatDexMoveMedia.ShakeOffset(1,20,0,.5f,1)!=0)
                    throw new Exception("Galar additive translation lost the last phase");
                float jump=PcConvert.NatDexMoveMedia.ShakeOffset(400,400,0,.2f,1);
                var landing=PcConvert.NatDexMoveMedia.GalarShakeAxis((1,jump,2),1,
                    PcConvert.NatDexMoveMedia.ShakeOffset(0,0,0,0,1),0);
                if (Math.Abs(jump-3.804226f)>.0001f || landing!=(1f,0f,2f))
                    throw new Exception("Thunderous Kick must hold through its explicit landing key");
                var lift=PcConvert.NatDexMoveMedia.GalarShakeAxis(default,1,held,0);
                var sideways=PcConvert.NatDexMoveMedia.GalarShakeAxis(lift,3,2,90);
                var advance=PcConvert.NatDexMoveMedia.GalarShakeAxis(sideways,4,3,90);
                if (sideways.y!=held || Math.Abs(sideways.z-2)>.0001f || Math.Abs(sideways.x)>.0001f ||
                    advance.y!=held || Math.Abs(advance.x-3)>.0001f || Math.Abs(advance.z)>.0001f ||
                    PcConvert.NatDexMoveMedia.GalarShakeAxis((1,2,3),0,4,0)!=(-4f,2f,3f))
                    throw new Exception("Galar shake overwrote another axis or ignored yaw");
                const string motionPath="model/anm/test.gfbanmcfg";
                if (PcConvert.NatDexMoveMedia.PropReady(motionPath,path=>path==motionPath,null) ||
                    !PcConvert.NatDexMoveMedia.PropReady(motionPath,path=>path==motionPath || path=="model/anm/test.gfbanm",null) ||
                    PcConvert.NatDexMoveMedia.PropReady("model/../test.gfbmdl",_=>true,null))
                    throw new Exception("Incomplete animation imports must leave the alternate timeline available");
                var propNames=System.Text.Encoding.ASCII.GetBytes("\u0005\0\0\0spark\0\u000b\0\0\0jump.gfbanm\0");
                foreach (string leaf in new[]{"spark.bntx","spark.bnsh_vsh","spark.bnsh_fsh","jump.gfbanm"})
                    if (!PcConvert.NatDexMoveMedia.GalarCompanion(propNames,leaf))
                        throw new Exception("Missing Galar prop dependency "+leaf);
                foreach (string leaf in new[]{"ark.bntx","spark.txt","../spark.bntx","jump.bntx","jump.gfbanmcfg"})
                    if (PcConvert.NatDexMoveMedia.GalarCompanion(propNames,leaf))
                        throw new Exception("Unrelated Galar prop file "+leaf);
                if (PcConvert.NatDexMoveMedia.LooseMove("ew819_poke_only.bseq")!=819 ||
                    PcConvert.NatDexMoveMedia.LooseMove("ew843.wbin")!=843 ||
                    PcConvert.NatDexMoveMedia.LooseMove("ew843bad.wbin")!=-1 ||
                    PcConvert.NatDexMoveMedia.GalarMove(776) || PcConvert.NatDexMoveMedia.GalarMove(791) ||
                    !PcConvert.NatDexMoveMedia.GalarMove(826) ||
                    PcConvert.NatDexMoveMedia.LooseMove("eg757_0006_shock.bseq")!=757 ||
                    PcConvert.NatDexMoveMedia.LooseMove("eg843.bseq")!=-1 ||
                    PcConvert.NatDexMoveMedia.LegendsTimeline(920)!="ik_effect/data/battle/ew09/ew0920/ew0920.trtml")
                    throw new Exception("Alternate move source names and variants must keep their own IDs");
                // The last DLC waza table is needed for Hisui and Gen 9 rules.
                // Base and DLC Galar moves can still play earlier Violet packs.
                if (!PcConvert.NatDexMoveMedia.VioletMove(751,new System.Collections.Generic.HashSet<int>()) ||
                    !PcConvert.NatDexMoveMedia.VioletMove(826,new System.Collections.Generic.HashSet<int>()) ||
                    PcConvert.NatDexMoveMedia.VioletMove(776,new System.Collections.Generic.HashSet<int>()) ||
                    PcConvert.NatDexMoveMedia.VioletMove(791,System.Linq.Enumerable.ToHashSet(System.Linq.Enumerable.Range(827,93))) ||
                    PcConvert.NatDexMoveMedia.VioletMove(827,new System.Collections.Generic.HashSet<int>()) ||
                    !PcConvert.NatDexMoveMedia.VioletMove(827,System.Linq.Enumerable.ToHashSet(System.Linq.Enumerable.Range(827,93))) ||
                    PcConvert.NatDexMoveMedia.VioletMove(919,new System.Collections.Generic.HashSet<int>()) ||
                    !PcConvert.NatDexMoveMedia.VioletMove(919,System.Linq.Enumerable.ToHashSet(System.Linq.Enumerable.Range(827,93))) ||
                    PcConvert.NatDexMoveMedia.VioletMove(920,System.Linq.Enumerable.ToHashSet(System.Linq.Enumerable.Range(827,93))))
                    throw new Exception("Violet move media crossed the available battle table boundary");
                // Without Galar the two Dragon Darts strikes live in separate
                // Violet scenes. There is no unsuffixed presentation to load.
                if (PcConvert.NatDexMoveMedia.TimelinePath(751,0)!="effect/battle_ew/ew0751/ew0751_1.trtml" ||
                    PcConvert.NatDexMoveMedia.TimelinePath(751,1)!="effect/battle_ew/ew0751/ew0751_2.trtml" ||
                    PcConvert.NatDexMoveMedia.TimelinePath(751,2)!=null ||
                    PcConvert.NatDexMoveMedia.TimelinePath(751,-1)!=null)
                    throw new Exception("Each Dragon Darts strike requires its numbered Violet fallback");
                if (!PcConvert.NatDexMoveMedia.TimelinePath(813,2).EndsWith("ew0813_3.trtml") ||
                    PcConvert.NatDexMoveMedia.TimelinePath(814,2)!=null ||
                    !PcConvert.NatDexMoveMedia.TimelinePath(800,0,true).EndsWith("ew0800_attack.trtml") ||
                    !PcConvert.NatDexMoveMedia.TimelinePath(799,4).EndsWith("ew0799_5.trtml") ||
                    PcConvert.NatDexMoveMedia.TimelinePath(895,0)!="effect/battle_ew/ew0895/ew0895.trtml" ||
                    PcConvert.NatDexMoveMedia.TimelinePath(860,0)!="effect/battle_ew/ew0860/ew0860_1.trtml" ||
                    PcConvert.NatDexMoveMedia.TimelinePath(860,9)!="effect/battle_ew/ew0860/ew0860_10.trtml" ||
                    PcConvert.NatDexMoveMedia.TimelinePath(860,-1)!=null ||
                    PcConvert.NatDexMoveMedia.TimelinePath(860,10)!=null)
                    throw new Exception("Select only the requested strike in a numbered timeline");
                if (!PcConvert.TrinityTimeline.MoveCondition("PokeSizeCategory","AtkSizeS",true,false,0,3) ||
                    PcConvert.TrinityTimeline.MoveCondition("PokeSizeCategory","AtkNoSizeS",true,false,0,3) ||
                    !PcConvert.TrinityTimeline.MoveCondition("PokeSizeCategory","DefSizeLL",true,false,0,3) ||
                    PcConvert.TrinityTimeline.MoveCondition("PokeSizeCategory","DefNoSizeLL",true,false,0,3) ||
                    PcConvert.TrinityTimeline.MoveCondition("PokeSizeCategory","DefNoSizeLL",true,false))
                    throw new Exception("Move size variants require the matching source actor");
                if (!PcConvert.TrinityTimeline.MoveCondition("TargetMulti","DEF01",true,false) ||
                    PcConvert.TrinityTimeline.MoveCondition("TargetMulti","DEF02",true,false) ||
                    !PcConvert.TrinityTimeline.MoveCondition("TargetPosition","AttackerForward",true,false) ||
                    PcConvert.TrinityTimeline.MoveCondition("TargetPosition","AttackerBack",true,false))
                    throw new Exception("Only one forward-facing single battle shot should play");
                // Violet near/far view slots select the camera and particle
                // branch independently of battle type and number of targets.
                foreach (int sideMove in new[]{825,831,843,846,847,848,851,871,872,878,882,902,904,905,906,917,918})
                foreach (bool isTrainer in new[]{true,false})
                foreach (int sideHits in sideMove==902 ? new[]{0,1,2} : new[]{0})
                {
                    bool SideTrack(bool nearSide,string sideValue)=>PcConvert.TrinityTimeline.MoveCondition(
                        "TargetPosition",sideValue,nearSide,isTrainer,move:sideMove,doubleTargets:sideHits);
                    if (!SideTrack(true,"AttackerForward") || SideTrack(true,"AttackerBack") ||
                        SideTrack(false,"AttackerForward") || !SideTrack(false,"AttackerBack"))
                        throw new Exception("Only the attacker's authored side track should play for "+sideMove);
                }
                if (!PcConvert.NatDexMoveMedia.HammerOwner(893,959,0) ||
                    PcConvert.NatDexMoveMedia.HammerOwner(893,958,0) ||
                    PcConvert.NatDexMoveMedia.HammerOwner(887,959,0) ||
                    !PcConvert.NatDexMoveMedia.TimelinePath(893,0,false,false,true).EndsWith("ew0893_poke_only.trtml") ||
                    !PcConvert.NatDexMoveMedia.TimelinePath(893,0).EndsWith("ew0893.trtml") ||
                    PcConvert.TrinityBattleModel.AttackRole(PcConvert.TrinityBattleModel.HammerMotion(4))!=PcConvert.TrinityBattleModel.Role.Special ||
                    PcConvert.TrinityBattleModel.AttackRole(PcConvert.TrinityBattleModel.HammerMotion(5))!=PcConvert.TrinityBattleModel.Role.Strike2)
                    throw new Exception("Gigaton Hammer needs its owner's wind-up and jumping second strike");
                if (!PcConvert.NatDexMoveMedia.RangeOwner(874,1000,0) ||
                    PcConvert.NatDexMoveMedia.RangeOwner(874,999,0) ||
                    !PcConvert.NatDexMoveMedia.TimelinePath(874,0,false,false,true).EndsWith("ew0874_poke_only.trtml") ||
                    !PcConvert.NatDexMoveMedia.RangeOwner(901,901,1) ||
                    !PcConvert.NatDexMoveMedia.RangeOwner(901,901,0) ||
                    !PcConvert.NatDexMoveMedia.RangeOwner(902,1013,1) ||
                    PcConvert.NatDexMoveMedia.RangeOwner(902,1012,0) ||
                    !PcConvert.NatDexMoveMedia.RangeOwner(909,1021,0) ||
                    !PcConvert.NatDexMoveMedia.RangeOwner(905,1018,0) ||
                    !PcConvert.NatDexMoveMedia.TimelinePath(905,0,true,false,true).EndsWith("ew0905_poke_only_attack.trtml") ||
                    !PcConvert.NatDexMoveMedia.TimelinePath(905,0,false,false,true).EndsWith("ew0905_poke_only.trtml"))
                    throw new Exception("Match signature range timelines to the actual user and turn");
                if (PcConvert.TrinityTimeline.LengthScale(3,2,true,false,true)!=(1.5f,1f,1.5f) ||
                    PcConvert.TrinityTimeline.LengthScale(0,1,false,true,false)!=(1f,0f,1f))
                    throw new Exception("Arc lengths must respect the source length and enabled axes");
                if (PcConvert.TrinityTimeline.BankQueue(4,0,true)<=PcConvert.TrinityTimeline.BankQueue(0,3,true) ||
                    PcConvert.TrinityTimeline.BankQueue(4,1,true)<=PcConvert.TrinityTimeline.BankQueue(4,0,true))
                    throw new Exception("Later translucent banks must follow earlier smoke layers");
                var depthOffsets=PcConvert.TrinityTimeline.DepthOffsets(new[]{2f,20f,2f},new[]{16,3,4});
                if (depthOffsets[1]!=0 || depthOffsets[0]!=3 || depthOffsets[2]!=19)
                    throw new Exception("Galar banks must draw farthest first and keep creation order at equal depth");
                if (Math.Abs(PcConvert.TrinityTimeline.ChargeLift(2,2,.5f,90)-.5f)>.001f ||
                    PcConvert.TrinityTimeline.ChargeLift(1,2,.5f,90)!=0 ||
                    PcConvert.TrinityTimeline.ChargeLift(1,-2,.5f,90)!=0)
                    throw new Exception("Charge framing should correct only visible rim overflow");
                // Three metres of eye height over a 20 degree upward view: backing out keeps every edge inside.
                {
                    float sine=MathF.Sin(20*MathF.PI/180),cosine=MathF.Cos(20*MathF.PI/180),lens=MathF.Tan(25*MathF.PI/180);
                    float retreat=PcConvert.TrinityTimeline.FloorRetreat(.4f,.3f,.2f,lens,sine,-.1f);
                    float Left(float y,float z,float sign)=>sign*(y+.1f*cosine-retreat*sine)-(z+.1f*sine+retreat*cosine)*lens;
                    if (Left(.3f,0,1)>1e-4f || Left(-.2f,0,-1)>1e-4f || .4f-(.1f*sine+retreat*cosine)*lens>1e-4f || retreat>3 ||
                        PcConvert.TrinityTimeline.FloorRetreat(-1,-1,-1,lens,sine,0)!=0)
                        throw new Exception("An upward view should back out over the floor until the battler fits");
                }
                var elevated=PcConvert.TrinityTimeline.Aim(0,1,1,0,10,0).Value;
                var level=PcConvert.TrinityTimeline.Aim(1,2,0,1,0,100).Value;
                if (Math.Abs(elevated.pitch+55)>.001f || Math.Abs(level.yaw+10)>.001f ||
                    level.pitch!=0 || PcConvert.TrinityTimeline.Aim(0,1,0,1,0,0)!=null ||
                    PcConvert.TrinityTimeline.Aim(0,1,0,0,0,0).Value.pitch!=-90)
                    throw new Exception("Projectile turns must preserve elevation, axis locks and mirrored offsets");
                // Order Up chooses its offset by defender size, then applies that
                // same defender's scale before the floor ray. Do not scale the anchor.
                float smallDefender=PcConvert.TeraMedia.ActorSizeScale("DEF",3,0,null);
                var tableOffset=PcConvert.TrinityTimeline.TranslationOffset((0f,0f,1.3f),true,smallDefender);
                if (Math.Abs(tableOffset.z-.715f)>1e-6f ||
                    PcConvert.TrinityTimeline.TranslationOffset((1f,2f,-3f),true,2f)!=(-2f,4f,-6f) ||
                    PcConvert.TrinityTimeline.TranslationOffset((1f,2f,-3f),false,2f)!=(-1f,2f,-3f))
                    throw new Exception("Move offsets must respect IsAdjustScale and the source coordinate system");
                if (!PcConvert.TrinityTimeline.ReachesFloor(5,-20,1) ||
                    !PcConvert.TrinityTimeline.ReachesFloor(1,-20,1) ||
                    PcConvert.TrinityTimeline.ReachesFloor(5,-2,1) ||
                    PcConvert.TrinityTimeline.ReachesFloor(0,-20,1))
                    throw new Exception("Only downward rays spanning the battle floor can project a move marker");
                // Violet owner cuts: Matcha Gotcha's 107-tick zoom and Electro
                // Shot's 77-tick zoom both end before their next subject cut.
                if (PcConvert.TrinityTimeline.CompositionWeight(2,60,167,163)>=1 ||
                    PcConvert.TrinityTimeline.CompositionWeight(2,60,167,164)!=1 ||
                    PcConvert.TrinityTimeline.CompositionWeight(2,50,127,123)>=1 ||
                    PcConvert.TrinityTimeline.CompositionWeight(2,50,127,124)!=1 ||
                    PcConvert.TrinityTimeline.CompositionWeight(2,50,127,171)!=1)
                    throw new Exception("Composition cameras must hold the completed zoom until the next key");
                // The point_def camera cut in Electro Shot keeps Archaludon
                // and the defender. A doubles hit also keeps the second target.
                bool OtherSlot(string actor,bool targetless=false) =>
                    PcConvert.TrinityTimeline.Bystander(actor,"user","def","def2",targetless);
                if (OtherSlot("user") || OtherSlot("def") || OtherSlot("def2") ||
                    !OtherSlot("partner") || OtherSlot(null) || !OtherSlot("def",true) || OtherSlot("user",true))
                    throw new Exception("Camera focus must not replace the actual battle participant list");
                if (!PcConvert.TrinityTimeline.MoveField("Title/PostEffect/FieldColorParam","outdoor_env.lightapplier") ||
                    PcConvert.TrinityTimeline.MoveField("Title/PostEffect/FieldColorParam","ATK") ||
                    PcConvert.TrinityTimeline.MoveField("Light/ResetDirectApplier","outdoor_env.lightapplier"))
                    throw new Exception("Only authored field keys can change arena colors");
                if (PcConvert.TrinityTimeline.NativeJoint("eff_attack01")!=1 ||
                    PcConvert.TrinityTimeline.NativeJoint("eff_headcenter01")!=6 ||
                    PcConvert.TrinityTimeline.NativeJoint("head")!=6 ||
                    PcConvert.TrinityTimeline.NativeJoint("eff_hand01")!=11 ||
                    PcConvert.TrinityTimeline.NativeJoint("eff_hand02")!=12 ||
                    PcConvert.TrinityTimeline.NativeJoint("eff_center01")!=15 ||
                    PcConvert.TrinityTimeline.NativeJoint("eff_attack02")!=-1 ||
                    PcConvert.TrinityTimeline.NativeJoint("unknown")!=-1)
                    throw new Exception("Only exact native move joint equivalents may be queried");
                if (!PcConvert.TrinityTimeline.AttachedOrigin("0","0",default) ||
                    PcConvert.TrinityTimeline.AttachedOrigin("0","0",(0f,1f,0f)) ||
                    PcConvert.TrinityTimeline.AttachedOrigin("0","eff_center01",default) ||
                    PcConvert.TrinityTimeline.AttachedOrigin("DEF","0",default))
                    throw new Exception("Only the explicit local zero can retain a move attachment unchanged");
                if (!PcConvert.TrinityTimeline.RotationAttachment(10,"ball","eff_center01",10,"ball","eff_center01") ||
                    PcConvert.TrinityTimeline.RotationAttachment(10,"ball","eff_center01",11,"ball","eff_center01") ||
                    PcConvert.TrinityTimeline.RotationAttachment(10,"ball","eff_center01",10,"hit","eff_center01") ||
                    PcConvert.TrinityTimeline.RotationAttachment(10,"ball","ATK",10,"ball","eff_center01"))
                    throw new Exception("A joint rotation must use the attachment on the same mount and frame");
                if (!PcConvert.TrinityTimeline.ValidComposition(.4f,-.1f,4.2f) ||
                    PcConvert.TrinityTimeline.ValidComposition(.4f,float.NaN,4.2f) ||
                    PcConvert.TrinityTimeline.ValidComposition(.4f,.5f,0))
                    throw new Exception("Composition can leave the screen but needs a finite camera ray and positive distance");
                foreach (float ratio in new[]{-.1f,.1f,.5f,.6f,.65f,.9f,1.1f})
                {
                    var (x,y)=PcConvert.TrinityTimeline.CompositionSlope(.6f,ratio,50);
                    double half=25*Math.PI/180;
                    if (Math.Abs(Math.Atan(y)-(1-2*ratio)*half)>.00001 ||
                        Math.Abs(Math.Atan(x)-.2*Math.Atan(Math.Tan(half)*16/9))>.00001)
                        throw new Exception("Move camera lost its angular composition");
                }
                var painted=new PcConvert.TrinityParticles.Shape(0,"mixed");
                painted.FinishPartColors(0,2);
                painted.Colors.AddRange(new[]{.1f,.2f,.3f,.4f});
                painted.FinishPartColors(2,1);
                painted.FinishPartColors(3,1);
                // The second UV set stays aligned when only a later part has one.
                painted.FinishPartUV(0,3);
                painted.UV2.AddRange(new[]{.25f,.75f});
                painted.FinishPartUV(3,1);
                if (!painted.UV2.SequenceEqual(new[]{0f,0,0,0,0,0,.25f,.75f})) throw new Exception("Second particle UV set lost its vertices");
                if (painted.Colors.Count!=16 || painted.Colors[7]!=1 || painted.Colors[8]!=.1f ||
                    painted.Colors[11]!=.4f || painted.Colors[12]!=1)
                    throw new Exception("Particle part colors shifted");
                var volume=new PcConvert.TrinityParticles.Shape(1,"volume");
                volume.Positions.AddRange(new float[]{1,2,3});
                try
                {
                    volume.RequireUV();
                    throw new Exception("A textured draw cannot use a volume-only mesh");
                }
                catch (System.IO.InvalidDataException) {}
                volume.UV.AddRange(new float[]{0,1});
                volume.RequireUV();
                var ramp=new byte[64+512];
                BitConverter.TryWriteBytes(ramp.AsSpan(0x1c),0x701);
                BitConverter.TryWriteBytes(ramp.AsSpan(0x24),4);
                BitConverter.TryWriteBytes(ramp.AsSpan(0x28),1);
                new byte[]{0,248,224,7,31,0,16,132}.CopyTo(ramp,64);
                var decodedRamp=new PcConvert.TrinityTexture(ramp,0,64,ramp.Length);
                if (!System.Linq.Enumerable.SequenceEqual(decodedRamp.Pixels,
                    new byte[]{255,0,0,255,0,255,0,255,0,0,255,255,131,129,131,255}))
                    throw new Exception("RGB565 move ramps must preserve channel order and normalization");
                var rows=new byte[128];
                BitConverter.TryWriteBytes(rows.AsSpan(16),.75f);
                BitConverter.TryWriteBytes(rows.AsSpan(28),.5f);
                PcConvert.TrinityParticles.ExtendKeys(rows,2);
                for (int i=2;i<8;i++)
                    if (BitConverter.ToSingle(rows,i*16)!=.75f || BitConverter.ToSingle(rows,i*16+12)!=.5f+i)
                        throw new Exception("Unused particle keys must hold the last value with distinct times");
                var fixedRows=(byte[])rows.Clone();
                PcConvert.TrinityParticles.ExtendKeys(rows,0);
                PcConvert.TrinityParticles.ExtendKeys(rows,8);
                if (!rows.SequenceEqual(fixedRows) || BitConverter.ToSingle(rows,28)!=.5f)
                    throw new Exception("Constant or fully populated particle table was modified");
                // Signed normalized wing and trail coordinates have two encodings for -1.
                var signed = new byte[]{0,128,1,128,255,127,129,127};
                float Vertex(int offset, int format) => PcConvert.TrinityParticles.VertexValue(signed,offset,format);
                if (Vertex(0,0x1202)!=-1 || Vertex(2,0x1202)!=-1 || Vertex(4,0x1202)!=1 ||
                    Vertex(1,0x902)!=-1 || Vertex(7,0x902)!=1 || Vertex(1,0xb02)!=-1 || Vertex(6,0xb02)!=-1 || Vertex(7,0xb02)!=1 ||
                    Vertex(4,0xb01)!=1 || Vertex(0,0x1201)<=.5f)
                    throw new Exception("Signed and unsigned particle streams were mixed");
                foreach (float drag in new[]{0f,.7f,.99999f,1f})
                {
                    // At unit drag the first displacement includes half
                    // a tick of acceleration, as in the vertex program.
                    float position=0,velocity=drag==1 ? 2-.0625f : 2;
                    for (int tick=1;tick<=40;tick++)
                    {
                        position+=velocity;
                        var t=PcConvert.TrinityParticles.Travel(tick,drag);
                        if (Math.Abs(position-(2*t.velocity-.125f*t.gravity))>.001f ||
                            Math.Abs(velocity-(2*t.deltaVelocity-.125f*t.deltaGravity))>.0001f)
                            throw new Exception("Particle position or motion vector diverged from step simulation");
                        velocity=velocity*drag-.125f;
                    }
                }
                if (!PcConvert.TrinityPresentation.ExposureProfile(1,.2f,.7f,.1f).SequenceEqual(new[]{.2f,.7f,.1f,0f}) ||
                    PcConvert.TrinityPresentation.ExposureProfile(0,.2f,.7f,.1f)[2]!=0)
                    throw new Exception("Exposure limits or adaptation disabled flag");
                try {
                    PcConvert.TrinityPresentation.ExposureProfile(1,.8f,.1f,.3f);
                    throw new Exception("Reversed exposure limits accepted");
                } catch (System.IO.InvalidDataException) { }
                if (PcConvert.TrinityTimeline.ParticleTicks("charge_ground01")!=2 ||
                    PcConvert.TrinityTimeline.ParticleTicks("ring03")!=2 || PcConvert.TrinityTimeline.ParticleTicks("charge_shell01")!=2)
                    throw new Exception("Every Mega bank runs on Z-A's particle clock, two ticks per timeline frame");
                foreach (float toe in new[]{.4f,.9f})
                {
                    string curve=Lustre.ShaderConvert.ParticleTarget.Filmic(.8f,toe,.2f,0,.25f);
                    if (curve.Contains("NaN") || curve.Contains("Infinity") || !curve.Contains("displayLight"))
                        throw new Exception("Invalid filmic join");
                }
                try {
                    Lustre.ShaderConvert.ParticleTarget.Filmic(float.NaN,.4f,.2f,0,.25f);
                    throw new Exception("Invalid slope accepted");
                } catch (System.IO.InvalidDataException) {}
                ZaPostColours();
                // Z-A post chain option: the piecewise power tone curve (Hable's public reference formulas; synthetic
                // parameters only) must join its three segments, rise monotonically and end at 1 at the white point.
                foreach (var (toeS,toeL,shS,shL,angle,gamma) in new[]{(.5f,.5f,.5f,2f,0f,1f),(.3f,.7f,.8f,4f,.5f,1.4f),(.2f,.1f,.1f,1f,0f,1f)})
                {
                    float[] curve=PcConvert.ZaPostChain.Curve(toeS,toeL,shS,shL,angle,gamma,.25f);
                    float white=1/curve[0];
                    if (curve.Length!=28 || curve.Any(v=>!float.IsFinite(v)) || curve[3]!=.25f)
                        throw new Exception("Z-A tone curve layout");
                    if (Math.Abs(PcConvert.ZaPostChain.Evaluate(curve,white)-1)>1e-3f || Math.Abs(PcConvert.ZaPostChain.Evaluate(curve,0))>1e-3f)
                        throw new Exception("Z-A tone curve end points");
                    foreach (float join in new[]{curve[1],curve[2]})
                        if (join>0 && join<1 && Math.Abs(PcConvert.ZaPostChain.Evaluate(curve,join*white*(1-1e-5f))-
                                PcConvert.ZaPostChain.Evaluate(curve,join*white*(1+1e-5f)))>2e-3f)
                            throw new Exception("Z-A tone curve segments do not join");
                    float last=-1;
                    for (int i=0;i<=400;i++)
                    {
                        float y=PcConvert.ZaPostChain.Evaluate(curve,white*i/400f);
                        if (y<last-1e-5f) throw new Exception("Z-A tone curve falls");
                        last=y;
                    }
                }
                {
                    var options=new System.Collections.Generic.List<(string,int[])>{("A",new[]{0,1}),("B",new[]{0,2,3}),("C",new[]{0,1})};
                    if (PcConvert.ZaPostChain.Variation(options,new System.Collections.Generic.Dictionary<string,int>{{"A",1},{"B",3}},12)!=5 ||
                        PcConvert.ZaPostChain.Variation(options,new System.Collections.Generic.Dictionary<string,int>{{"C",1}},12)!=6)
                        throw new Exception("Z-A post variation: mixed radix over value positions, first option lowest");
                    foreach (var (chosen,count) in new[]{(new System.Collections.Generic.Dictionary<string,int>{{"B",1}},12),(new System.Collections.Generic.Dictionary<string,int>{{"D",0}},12),
                                                          (new System.Collections.Generic.Dictionary<string,int>{{"C",1}},6)})
                        try {
                            PcConvert.ZaPostChain.Variation(options,chosen,count);
                            throw new Exception("Z-A post variation accepted an unknown value, option or index");
                        } catch (System.IO.InvalidDataException) { }
                    float[] matrix=PcConvert.ZaPostChain.ColorMatrix(.5f,1,1,0,0);
                    for (int i=0;i<16;i++)
                        if (Math.Abs(matrix[i]-(i%5==0 ? 1 : 0))>3e-3f) throw new Exception("Z-A neutral colour matrix is not the identity");
                }
                if (PcConvert.TrinityPresentation.BloomProfile(0,2,.5f,8,3)[0]!=0 ||
                    !PcConvert.TrinityPresentation.BloomProfile(1,2,.5f,8,3).SequenceEqual(new float[]{2,.5f,8,3}))
                    throw new Exception("Bloom enable and HDR profile order");
                try {
                    PcConvert.TrinityPresentation.BloomProfile(1,1,float.NaN,1,2);
                    throw new Exception("Invalid bloom threshold accepted");
                } catch (System.IO.InvalidDataException) { }
                if (PcConvert.TrinityTimeline.ParticleStop(68,156,false,true)!=(68,false,true) ||
                    PcConvert.TrinityTimeline.ParticleStop(68,156,true,true)!=(68,true,false) ||
                    PcConvert.TrinityTimeline.ParticleStop(68,156,false,false)!=(156,false,false))
                    throw new Exception("Nihil Light must preserve the emitter fade unless a kill overrides it");
                if (PcConvert.TrinityTimeline.ZaAttackTick(66,67,60)!=132 ||
                    PcConvert.TrinityTimeline.ZaAttackTick(67,67,60)!=134 ||
                    PcConvert.TrinityTimeline.ZaAttackTick(68,67,60)!=256 ||
                    PcConvert.TrinityTimeline.ZaAttackTick(68,67,0)!=136)
                    throw new Exception("The Z-A attack wait must delay the muzzle stop, never the projectile launch");
                if (PcConvert.TrinityTimeline.ZaBeamScale(0,72,18,3)!=(1.6f,1f,1.6f) ||
                    PcConvert.TrinityTimeline.ZaBeamScale(5,72,18,0)!=(.8f,6f,.8f) ||
                    PcConvert.TrinityTimeline.ZaBeamScale(10,72,18,2)!=(1.4f,12f,1.4f) ||
                    PcConvert.TrinityTimeline.ZaBeamScale(60,72,18,3)!=(1.6f,18f,1.6f) ||
                    PcConvert.TrinityTimeline.ZaBeamScale(60,72,18,-1)!=(1f,18f,1f))
                    throw new Exception("Z-A size correction must leave longitudinal beam travel independent of girth");
                if (PcConvert.TrinityTimeline.ZaBeamAimY(6,1,0,2,3)!=3.2f ||
                    PcConvert.TrinityTimeline.ZaBeamAimY(4,3,2,2,3)!=4 ||
                    PcConvert.TrinityTimeline.ZaBeamAimY(6,5,0,2,3)!=5 ||
                    PcConvert.TrinityTimeline.ZaBeamAimY(2,5,0,2,3)!=5 ||
                    PcConvert.TrinityTimeline.ZaBeamAimY(6,1,0,0,3)!=1)
                    throw new Exception("Z-A beam height must clear low targets without lowering high locks");
                var muzzle=(x:1f,y:5f,z:1f);
                var lockPoint=(x:4f,y:1f,z:5f);
                var fired=new PcConvert.TrinityTimeline.ZaBeamLaunch(muzzle,lockPoint,0,5,1,100);
                muzzle.y=13;
                lockPoint.x=10;
                var moved=new PcConvert.TrinityTimeline.ZaBeamLaunch(muzzle,lockPoint,0,5,1,100);
                if (fired.Target!=(4f,5f,5f) || fired.Distance!=5 || fired.TravelTicks!=3 ||
                    moved.Target.x!=10 || moved.TravelTicks!=8)
                    throw new Exception("Nihil Light must time impact from the launch pose and retain its initial lock");
                using (var shotData=new MemoryStream())
                {
                    using var shotReader=new BinaryReader(shotData);
                    if (PcConvert.NatDexMoveMedia.ReadBeamShape(shotReader,out var beamRadius)!=null || beamRadius!=0)
                        throw new Exception("Legacy shots have no range extension");
                    using (var shotWriter=new BinaryWriter(shotData,System.Text.Encoding.UTF8,true))
                    {
                        shotWriter.Write(0x314D424E);
                        shotWriter.Write(18f);
                    }
                    shotData.Position=0;
                    if (PcConvert.NatDexMoveMedia.ReadBeamShape(shotReader,out beamRadius)!=18 || beamRadius!=0)
                        throw new Exception("Height-only Z-A shot was misread");
                    shotData.Position=0;
                    using (var shotWriter=new BinaryWriter(shotData,System.Text.Encoding.UTF8,true))
                        PcConvert.NatDexMoveMedia.WriteBeamShape(shotWriter,18,1.25f);
                    shotData.Position=0;
                    if (PcConvert.NatDexMoveMedia.ReadBeamShape(shotReader,out beamRadius)!=18 || beamRadius!=1.25f)
                        throw new Exception("Z-A beam dimensions lost on import");
                    shotData.SetLength(8);
                    shotData.Position=0;
                    try
                    {
                        PcConvert.NatDexMoveMedia.ReadBeamShape(shotReader,out _);
                        throw new Exception("Truncated Z-A beam shape mistaken for height-only data");
                    }
                    catch (InvalidDataException) { }
                }
                if (PcConvert.TrinityParticles.MoveEnd(false,true,194,317)!=194 ||
                    PcConvert.TrinityParticles.MoveEnd(true,false,194,317)!=194 ||
                    PcConvert.TrinityParticles.MoveEnd(false,false,194,317)!=317)
                    throw new Exception("A stopped infinite projectile survived impact or a finite trail was culled");
                if (PcConvert.TrinityBattleModel.Reaction(2,true)!=PcConvert.TrinityBattleModel.Role.Damage2 ||
                    PcConvert.TrinityBattleModel.Reaction(2,false)!=PcConvert.TrinityBattleModel.Role.Damage ||
                    PcConvert.TrinityBattleModel.Reaction(1,true)!=PcConvert.TrinityBattleModel.Role.Damage ||
                    PcConvert.TrinityBattleModel.MoveClips.Count(k=>PcConvert.TrinityBattleModel.RangePhase(k.role))!=3)
                    throw new Exception("Optional damage clips must not become prerequisites for looping attacks");
                if (PcConvert.TrinityTimeline.CompositionLens(20)!=20 ||
                    PcConvert.TrinityTimeline.CompositionLens(0)!=40)
                    throw new Exception("Composition must resolve zero against the Violet wait camera");
                if (PcConvert.TrinityTimeline.CompositionWeight(2,167,187,166)!=0 ||
                    Math.Abs(PcConvert.TrinityTimeline.CompositionWeight(2,167,187,167)-.02447174f)>1e-6 ||
                    Math.Abs(PcConvert.TrinityTimeline.CompositionWeight(2,167,187,176)-.5f)>1e-6 ||
                    PcConvert.TrinityTimeline.CompositionWeight(2,167,187,185)!=1 ||
                    PcConvert.TrinityTimeline.CompositionWeight(0,241,242,241)!=1 ||
                    PcConvert.TrinityTimeline.CompositionWeight(30,0,9,2)!=.5f ||
                    PcConvert.TrinityTimeline.CompositionWeight(7,154,243,196)!=.875f ||
                    PcConvert.TrinityTimeline.CompositionWeight(22,0,8,2)<=1)
                    throw new Exception("Violet composition cuts, 30 Hz easing, odd durations or overshoot");
                if (PcConvert.TrinityParticles.EmissionTicks(1,130,false)!=130 ||
                    PcConvert.TrinityParticles.EmissionTicks(1,65,false)!=65 ||
                    PcConvert.TrinityParticles.BurstCount(65,6,65)!=10 ||
                    PcConvert.TrinityParticles.EmissionTicks(1,130,true)!=1 ||
                    PcConvert.TrinityParticles.BurstCount(130,6,130)!=19)
                    throw new Exception("An emitter without the finite flag must stop births only at the stop cue");
                if (PcConvert.TrinityParticles.InstanceSeed(123,0)!=123 ||
                    Enumerable.Range(0,4).Select(i=>PcConvert.TrinityParticles.InstanceSeed(123,i*5)).Distinct().Count()!=4)
                    throw new Exception("Particle mounts must have independent lifetime streams");
                var streams=from bank in Enumerable.Range(0,4) from bolt in Enumerable.Range(0,2)
                            select PcConvert.TrinityParticles.InstanceSeed(123,PcConvert.TrinityParticles.EmitterStream(bank*4,bolt));
                if (streams.Select(x=>new System.Random(x).Next()).Distinct().Count()!=8)
                    throw new Exception("Sibling bolts sharing a texture must not pulse in lockstep");
                if (!Enumerable.Range(0,5).Select(i=>PcConvert.TrinityParticles.ChildBurst(1.6f,i)).SequenceEqual(new[]{1,2,1,2,2}) ||
                    Enumerable.Range(0,8).Sum(i=>PcConvert.TrinityParticles.ChildBurst(.25f,i))!=2 ||
                    PcConvert.TrinityParticles.ChildBurst(10f,0)!=10)
                    throw new Exception("Child launches must preserve fractional rates per parent");
                if (PcConvert.TrinityParticles.ParticleCount(12, 1, 5, 40)!=12 ||
                    PcConvert.TrinityParticles.ParticleCount(1, 50, 4, 40)!=8 ||
                    PcConvert.TrinityParticles.ParticleCount(1, 50, 4, 5)!=1 ||
                    PcConvert.TrinityParticles.ParticleCount(1, 1, 9, 40)!=1 ||
                    PcConvert.TrinityParticles.ParticleCount(12, 1, 5, 0)!=0)
                    throw new Exception("Particle streams must include singleton mesh births");
                try {
                    PcConvert.TrinityParticles.ParticleCount(int.MaxValue, 2, 0, 2);
                    throw new Exception("Excess particle count accepted");
                } catch (System.IO.InvalidDataException) { }
                if (PcConvert.TrinityParticles.BurstCount(50,3,122)!=13 ||
                    PcConvert.TrinityParticles.BurstCount(40,0,22)!=22 ||
                    PcConvert.TrinityParticles.BurstCount(45,9,40)!=4 ||
                    PcConvert.TrinityParticles.BurstCount(1,0,0)!=0)
                    throw new Exception("Particle cadence or stop window");
                if (Lustre.ShaderConvert.ParticleTarget.NativeResolution(
                    "support_buffer.render_scale[temp_0]+support_buffer.render_scale[0]+support_buffer.other[0]")!=
                    "1.0+1.0+support_buffer.other[0]")
                    throw new Exception("Native framebuffer scale should apply to indexed attachments only");
                var projector=new PcConvert.TrinityParticles.ShaderStage();
                projector.Samplers["Stencil"]=28;
                projector.Samplers["sysDepthBufferTexture"]=4;
                var exclusions=new byte[192];
                void Exclude(int slot,float value)=>BitConverter.GetBytes(value).CopyTo(exclusions,160+slot*4);
                for (int i=0;i<8;i++) Exclude(i,i<4 ? 4+i : -2);
                if (!projector.FieldDecal(exclusions) || projector.FieldDecal(exclusions.AsSpan(0,188)))
                    throw new Exception("Field decals need a complete actor exclusion mask");
                projector.Samplers["sysFrameBufferTexture"]=3;
                if (projector.FieldDecal(exclusions)) throw new Exception("Refracting volumes need their colour grab");
                projector.Samplers.Remove("sysFrameBufferTexture");
                Exclude(1,3); Exclude(2,0); Exclude(3,1);
                if (projector.FieldDecal(exclusions)) throw new Exception("Mixed stencil classes are not field-only");
                for (int i=0;i<8;i++) Exclude(i,i<4 ? -2 : i);
                projector.Samplers.Remove("sysDepthBufferTexture");
                if (projector.FieldDecal(exclusions)) throw new Exception("Stencil alone does not project onto terrain");
                var motionStage=new PcConvert.TrinityParticles.ShaderStage();
                motionStage.Inputs["gl_VertexID"]=-1;
                motionStage.Inputs["sysLocalPosAttr"]=0;
                if (motionStage.MotionChannels(true)!=(2,-1)) throw new Exception("Field sprite without direction attribute");
                motionStage.Inputs["sysLocalDiffAttr"]=2;
                if (motionStage.MotionChannels()!=(2,4)) throw new Exception("Billboard movement channels");
                motionStage.Inputs.Remove("gl_VertexID");
                motionStage.Inputs["sysPosAttr"]=0;
                motionStage.Inputs["sysEmtMat0Attr"]=8;
                // The impact dissolve sphere (type 3, per-particle rows), the
                // rigid shell (type 3) and the skins (type 0) keep their winding
                // in the actor frame; the wind ribbons (type 7) and the crack
                // dust (type 1) come out reversed.
                if (!PcConvert.TrinityParticles.ActorFrameKeepsWinding(3) || !PcConvert.TrinityParticles.ActorFrameKeepsWinding(0))
                    throw new Exception("Polygon mesh lost its emitter basis");
                if (PcConvert.TrinityParticles.ActorFrameKeepsWinding(7) || PcConvert.TrinityParticles.ActorFrameKeepsWinding(1))
                    throw new Exception("Camera-facing ribbon reversed twice");
                // A world-mounted plain billboard mesh keeps its authored front face (907's smoke): the E17 rule draws a
                // move mesh at display type 0 unreversed, and polygons and Y-billboards reversed.
                if (PcConvert.TrinityParticles.ReverseMoveTriangles(false,0) || !PcConvert.TrinityParticles.ReverseMoveTriangles(false,3) ||
                    !PcConvert.TrinityParticles.ReverseMoveTriangles(false,1))
                    throw new Exception("World billboard mesh winding rule");
                motionStage.Inputs["sysLocalPosAttr"]=3;
                motionStage.Inputs["sysLocalDiffAttr"]=5;
                if (motionStage.MotionChannels()!=(3,5)) throw new Exception("Projectile position in float color channel");
                motionStage.Inputs["sysLocalPosAttr"]=4;
                motionStage.Inputs["sysLocalDiffAttr"]=6;
                if (motionStage.MotionChannels()!=(4,6)) throw new Exception("Mesh streak movement channels");
                motionStage.Inputs["sysLocalDiffAttr"]=4;
                try { motionStage.MotionChannels(); throw new Exception("Aliased movement channels"); }
                catch (InvalidDataException) { }
                const string bias = "fma(a * vp_c9.data[13].z, (0.0 - (b)), vp_c9.data[13].z)";
                const string vertex = "float signZ = vp_c8.data[18].w; float d = " + bias + ";";
                string fixedVertex = Lustre.ShaderConvert.ParticleTarget.Vertex(vertex);
                if (fixedVertex != vertex.Replace(", vp_c9.data[13].z)", ", (vp_c8.data[18].w < 0.0 ? 0.0 : vp_c9.data[13].z))") ||
                    Lustre.ShaderConvert.ParticleTarget.Vertex(bias) != bias ||
                    Lustre.ShaderConvert.ParticleTarget.Vertex(fixedVertex) != fixedVertex)
                    throw new Exception("Soft particle depth bias must follow the active Z convention exactly once");
                // A stripe program keeps the depth ratio and the bias apart (Shield's Poltergeist).
                const string stripe = "uniform _vp_c8 z=a+(0.0 - (fma(a * (1.0 / w), (0.0 - (vp_c9.data[13].z)), vp_c9.data[13].z)));";
                if (Lustre.ShaderConvert.ParticleTarget.Vertex(stripe)!=
                    stripe.Replace(", vp_c9.data[13].z)", ", (vp_c8.data[18].w < 0.0 ? 0.0 : vp_c9.data[13].z))"))
                    throw new Exception("A stripe's depth bias must follow the active Z convention");
                string lookup=Lustre.ShaderConvert.ParticleTarget.DepthLookup("void main() { a=texture(d, uv).x; b=texture(c, uv).x; e=texelFetch(d, p, 0).x; }","d");
                if (!lookup.Contains("a=sampleDepth(d, uv).x; b=texture(c, uv).x; e=texelFetch(d, p, 0).x;") || !lookup.Contains("1.0-uv.y"))
                    throw new Exception("A soft particle reads the depth copy the right way up");
                // Window depth halves clip Z for a -1..1 clip space; screen Y in the same form stays.
                const string window = "uniform _vp_c8 gl_Position.z = temp_1;\ngl_Position.w = temp_2;\n"+
                    "out_attr3.y = fma(temp_2, 0.5, fma(temp_9, 0.5, temp_3));\nout_attr3.z = fma(temp_2, 0.5, fma(temp_1, 0.5, temp_3));";
                string ranged=Lustre.ShaderConvert.ParticleTarget.Vertex(window);
                if (ranged!=window.Replace("z = fma(temp_2, 0.5, fma(temp_1, 0.5,",
                        "z = fma(temp_2, (vp_c8.data[18].w < 0.0 ? 0.0 : 0.5), fma(temp_1, (vp_c8.data[18].w < 0.0 ? 1.0 : 0.5),") ||
                    Lustre.ShaderConvert.ParticleTarget.Vertex(ranged)!=ranged)
                    throw new Exception("A fragment's depth must share the depth buffer's range");
                if (Lustre.ShaderConvert.ParticleTarget.LocalFieldDimension("_PcLinearTarget")!=1 ||
                    Lustre.ShaderConvert.ParticleTarget.LocalFieldDimension("_EdgeColor")!=4 ||
                    Lustre.ShaderConvert.ParticleTarget.LocalFieldDimension("_EdgeShape")!=4)
                    throw new Exception("The rim must bind the same scalar linear-target switch as the particle programs");
                const string pixel = "void main () { if (skip) return; out_attr0 = color; }";
                string movePixel=Lustre.ShaderConvert.ParticleTarget.Fragment(pixel,false);
                if (!movePixel.Contains("pow(rgb") || movePixel.Contains("rgb *= clamp(out_attr0.a"))
                    throw new Exception("Source-alpha move blending needs unweighted encoded RGB");
                string add = Lustre.ShaderConvert.ParticleTarget.Fragment(pixel, true);
                int coverageAt = add.IndexOf("rgb *= clamp(out_attr0.a", StringComparison.Ordinal);
                if (coverageAt < 0 || coverageAt < add.IndexOf("particle_main();", StringComparison.Ordinal) ||
                    coverageAt > add.IndexOf("pow(rgb", StringComparison.Ordinal) || !add.Contains("12.92 * rgb") ||
                    Lustre.ShaderConvert.ParticleTarget.Fragment(pixel,true,true).Contains("rgb *= clamp(out_attr0.a"))
                    throw new Exception("Apply additive coverage once in linear light before encoding");
                const string covered = "void main() { out_attr0.x = t * max(0.,r); out_attr0.y = t * max(0.,g); " +
                    "out_attr0.z = t * max(0.,b); out_attr0.w = t; }";
                string srcAlpha=Lustre.ShaderConvert.ParticleTarget.Fragment(covered,false,restoreStraight:true);
                int recover=srcAlpha.IndexOf("out_attr0.rgb / out_attr0.a",StringComparison.Ordinal);
                if (recover<srcAlpha.IndexOf("particle_main();",StringComparison.Ordinal) ||
                    recover>srcAlpha.IndexOf("pow(rgb",StringComparison.Ordinal) ||
                    !srcAlpha.Contains("out_attr0.a > 0.0") || srcAlpha.Contains("rgb *= clamp(out_attr0.a"))
                    throw new Exception("Move SrcAlpha requires straight colour before display encoding");
                if (!Lustre.ShaderConvert.ParticleTarget.Fragment(pixel,false,false,true).Contains("rgb *= clamp(out_attr0.a") ||
                    Lustre.ShaderConvert.ParticleTarget.Fragment(covered,false,true,true).Contains("rgb *= clamp(out_attr0.a") ||
                    Lustre.ShaderConvert.ParticleTarget.Coverage(covered)!=(true,false) ||
                    Lustre.ShaderConvert.ParticleTarget.Coverage(covered.Replace("w = t","w = 0.0"))!=(true,true) ||
                    Lustre.ShaderConvert.ParticleTarget.Coverage(covered.Replace("x = t","x = s"))!=(false,false) ||
                    Lustre.ShaderConvert.ParticleTarget.Coverage(pixel)!=(false,false) ||
                    Lustre.ShaderConvert.ParticleTarget.Fragment(covered,false,true).Contains("out_attr0.a") ||
                    !Lustre.ShaderConvert.ParticleTarget.Fragment(covered,false,true).Contains("12.92 * rgb") ||
                    !Lustre.ShaderConvert.ParticleTarget.Fragment(covered.Replace("w = t","w = 0.0"),true,true).Contains("12.92 * rgb"))
                    throw new Exception("Particle coverage applied twice or zero-alpha glow suppressed");
                if (!Lustre.ShaderConvert.ParticleTarget.ZeroAlpha(covered.Replace("w = t","w = 0.0")) ||
                    !Lustre.ShaderConvert.ParticleTarget.ZeroAlpha("out_attr0.w = intBitsToFloat(t);\nreturn;\nout_attr0.w = 0.0;") ||
                    Lustre.ShaderConvert.ParticleTarget.ZeroAlpha("out_attr0.w = 0.0;\nreturn;\nout_attr0.w = t;") ||
                    Lustre.ShaderConvert.ParticleTarget.ZeroAlpha(covered))
                    throw new Exception("A light layer is one whose drawn path exports zero alpha");
                // A refraction layer: the picture behind it times its coverage, as the last write only.
                string refracted="void main() { out_attr0.x = 0.0; out_attr0.w = 0.0; return; "+string.Concat("xyz".Select(c=>
                    $"out_attr0.{c} = t * p{c};\n"))+"out_attr0.w = t;\nout_attr1.x = t; }";
                if (!Lustre.ShaderConvert.ParticleTarget.Premultiplied(refracted) || !Lustre.ShaderConvert.ParticleTarget.Premultiplied(covered) ||
                    Lustre.ShaderConvert.ParticleTarget.Premultiplied(refracted.Replace("y = t *","y = u *")) ||
                    Lustre.ShaderConvert.ParticleTarget.Premultiplied(refracted.Replace("z = t * pz","z = t * pz + q")) ||
                    Lustre.ShaderConvert.ParticleTarget.Premultiplied(refracted.Replace("w = t","w = 0.0")))
                    throw new Exception("Refraction coverage not recognised");
                string decalSubtract="void main(){"+string.Concat("xyz".Select(c=>
                    $"out_attr0.{c} = fma(t, (0.0 - (max(0.0, {c}))), -0.0);\n"))+"out_attr0.w = 0.0;\nreturn;\n}";
                if (!Lustre.ShaderConvert.ParticleTarget.NegativeDecal(decalSubtract) ||
                    Lustre.ShaderConvert.ParticleTarget.NegativeDecal(decalSubtract.Replace("w = 0.0","w = t")) ||
                    Lustre.ShaderConvert.ParticleTarget.NegativeDecal(decalSubtract.Replace("y = fma(t","y = fma(u")) ||
                    Lustre.ShaderConvert.ParticleTarget.NegativeDecal(covered) ||
                    !Lustre.ShaderConvert.ParticleTarget.Fragment(decalSubtract,false,negativeDecal:true)
                        .Contains("max(-out_attr0.rgb, vec3(0.0))"))
                    throw new Exception("A signed field decal needs positive light for reverse subtraction");
                if (!Enumerable.Range(0,PcConvert.TrinityParticles.Emitter.DrawPathNames.Length)
                        .Where(PcConvert.TrinityParticles.Emitter.PremultipliedPath).SequenceEqual(new[]{1,2,5,10,11}))
                    throw new Exception("Violet's fast draw paths blend premultiplied light, the others as the bank asks");
                // The shared factor comes back as alpha, so the soft edges are not encoded as light.
                string light=covered.Replace("w = t","w = 0.0"), tail=System.Text.RegularExpressions.Regex.Replace(light,@"= (\w+) \* (max\([^;]*);","= $2 * $1;");
                if (tail==light || !Lustre.ShaderConvert.ParticleTarget.LightCoverage(light).Contains("w = clamp(t, 0.0, 1.0);") ||
                    !Lustre.ShaderConvert.ParticleTarget.LightCoverage(tail).Contains("w = clamp(t, 0.0, 1.0);") ||
                    !Lustre.ShaderConvert.ParticleTarget.LightCoverage(decalSubtract).Contains("w = clamp(t, 0.0, 1.0);") ||
                    Lustre.ShaderConvert.ParticleTarget.LightCoverage(light.Replace("y = t","y = s"))!=null ||
                    Lustre.ShaderConvert.ParticleTarget.LightCoverage(covered)!=null)
                    throw new Exception("A zero-alpha light layer hands back the coverage its lanes share");
                // The Z-A post chain option's linear blending: the switch only chooses between the unchanged encode and linear light.
                string linearAdd=Lustre.ShaderConvert.ParticleTarget.Fragment(pixel,true,linearTarget:"fp_c9.data[0].x");
                const string linear="\n    if (fp_c9.data[0].x > 0.5) out_attr0.rgb = fp_c9.data[0].x > 1.5 ? mix(out_attr0.rgb, vec3(0.0), isnan(out_attr0.rgb)) : rgb; else";
                if (linearAdd.Replace(linear,"")!=add || !linearAdd.Contains(linear+"\n    out_attr0.rgb = mix(1.055"))
                    throw new Exception("The linear-target switch must leave the display encode unchanged when off");
                // The signed form (switch at 2) is not for a decal, whose sign its blend state holds.
                if (Lustre.ShaderConvert.ParticleTarget.Fragment(pixel,false,linearTarget:"on",negativeDecal:true).Contains("1.5"))
                    throw new Exception("A negative decal must keep positive light on every target");
                var stops = new[] { (80, true), (1, true), (97, false) };
                if (PcConvert.TrinityPresentation.Sequence.EmissionWindow(2, 170, false, stops)!=(80,true) ||
                    PcConvert.TrinityPresentation.Sequence.EmissionWindow(16, 32, false, stops)!=(32,false) ||
                    PcConvert.TrinityPresentation.Sequence.EmissionWindow(81, 170, true, stops)!=(97,false))
                    throw new Exception("Particle stop must respect birth, loop cutoff and fade mode");
                if (PcConvert.TrinityParticles.BurstSize(2,1,8,0)!=8 ||
                    PcConvert.TrinityParticles.BurstSize(2,1,8,1)!=1 ||
                    PcConvert.TrinityParticles.EmissionTicks(1,120,false)!=120 ||
                    PcConvert.TrinityParticles.EmissionTicks(1,120,true)!=1)
                    throw new Exception("Spray repeats until stop without repeating the opening ring");
                if (PcConvert.TrinityPresentation.RimTransition(6,2,.8f,-1)!=(6,0) ||
                    PcConvert.TrinityPresentation.RimTransition(6,2,.8f,.25f)!=(5,.2f) ||
                    PcConvert.TrinityPresentation.RimTransition(6,2,.8f,1.5f)!=(2,.8f))
                    throw new Exception("Rim width and opacity must follow the same transition");
                if (PcConvert.TrinityPresentation.RimShape(5.5f,1,.35f)!=(5.5f,1,1/(1-.35f)) ||
                    PcConvert.TrinityPresentation.RimShape(120,-1,0)!=(100,0,1) ||
                    PcConvert.TrinityPresentation.RimShape(2,.5f,1)!=(2,.5f,10000))
                    throw new Exception("A Z-A rim record must clamp like Z-A and scale 1-N.V by 1/(1-RimOffset)");
                // TMs 101-104 on Luminescent's own species: the newest title with the species that teaches the move by TM decides.
                if (PcConvert.NatDexTables.NewestTeacher(new[]{(true,true,false),(true,true,true),(true,true,true)})!=0 ||
                    PcConvert.NatDexTables.NewestTeacher(new[]{(true,false,false),(true,true,true),(true,true,false)})!=1 ||
                    PcConvert.NatDexTables.NewestTeacher(new[]{(false,true,true),(false,true,true),(true,true,true)})!=2 ||
                    PcConvert.NatDexTables.NewestTeacher(new[]{(true,false,false),(false,true,false),(true,false,false)})!=-1)
                    throw new Exception("A TM's compatibility must come from the newest title that has the species and teaches the move by TM");
                {
                    // Sword/Shield item.dat: count N at 0, machines (200) at 6, (item, move) pairs after 0x44 + 2N bytes
                    var item=new byte[0x44+2*3+4*200];
                    BitConverter.GetBytes((ushort)3).CopyTo(item,0);
                    BitConverter.GetBytes((ushort)200).CopyTo(item,6);
                    for (int k=0;k<200;k++) BitConverter.GetBytes((ushort)(k+1)).CopyTo(item,0x44+6+4*k+2);
                    var machines=PcConvert.OfficialRow.ShieldMachines(item);
                    if (machines==null || machines.Length!=200 || machines[0]!=1 || machines[199]!=200 ||
                        PcConvert.OfficialRow.ShieldMachines(new byte[0x44])!=null)
                        throw new Exception("Sword/Shield's machine list must be read from item.dat's (item, move) pairs");
                }
                var lighting=new PcConvert.TrinityPresentation.LightTrack(
                    new (int,int,int,float?,float?)[]{(2,6,0,null,.25f),(6,9,0,.25f,.25f)},9,13);
                if (lighting.Sample(1,1)!=1 || lighting.Sample(4,1)!=.625f ||
                    lighting.Sample(7,1)!=.25f || lighting.Sample(9,1)!=.25f ||
                    lighting.Sample(11,1)!=.625f || lighting.Sample(13,1)!=1 ||
                    lighting.Sample(4,.75f)!=.5f)
                    throw new Exception("Stage lighting must enter from and restore the current arena");
                var post = new PcConvert.TrinityPresentation.PostTrack(new[] {
                    (12,16,5,0f,true), (10,12,4,4f,true), (20,21,0,1f,false) }); // 5 quad out, 4 quad in
                if (post.Sample(9,out _)!=0 || post.Sample(11,out bool mark)!=1 || !mark ||
                    post.Sample(12,out _)!=4 || post.Sample(14,out _)!=1 ||
                    post.Sample(19,out _)!=0 || post.Sample(21,out mark)!=1 || mark)
                    throw new Exception("Post track ordering, ease or reset");
                // Z-A's screen attenuation of a radial blur on the mark (StartScreenAtten .5, EndScreenAtten 2 in the scenes)
                if (PcConvert.TrinityPresentation.PostTrack.ScreenAtten(.05f,.4f,.5f,2)!=.05f ||
                    Math.Abs(PcConvert.TrinityPresentation.PostTrack.ScreenAtten(.06f,1,.5f,2)-.04f)>1e-6f ||
                    PcConvert.TrinityPresentation.PostTrack.ScreenAtten(.05f,3,.5f,2)!=0 ||
                    PcConvert.TrinityPresentation.PostTrack.ScreenAtten(.05f,1,1,1)!=.05f)
                    throw new Exception("Radial blur screen attenuation");
                if (!PcConvert.TrinityViewFits.TryGet(1000,0,false,5,out float fitted,out float yFit) ||
                    fitted!=.96210134f || yFit!=-.006f ||
                    !PcConvert.TrinityViewFits.TryGet(991,0,false,9,out fitted,out yFit) ||
                    fitted!=2.1565692f || yFit!=-.5408792f ||
                    PcConvert.TrinityViewFits.TryGet(1000,99,false,5,out _,out _) ||
                    PcConvert.TrinityViewFits.TryGet(1000,0,false,0,out _,out _))
                    throw new Exception("Viewer fit or fallback");
                if (Math.Abs(PcConvert.TrinityTimeline.SphereDistance(2,60)-2)>1e-5)
                    throw new Exception("Shell framing must use the tangent");
                // Z-A's megaevo_data names each form's Full and Short scene; shared scenes are written per form.
                var oyabun = new PcConvert.MegaRule { Species = 248, To = 1, Demo = "m_shinka_pm_oyabun_grow", DemoShort = "m_shinka_growshort" };
                if (!PcConvert.TrinityPresentation.SceneFiles(oyabun).SequenceEqual(new[] {
                        ("m_shinka_form_248_1.trtml", "ik_demo/ee/m_shinka_pm_oyabun_grow/m_shinka_pm_oyabun_grow.trtml"),
                        ("m_short_form_248_1.trtml", "ik_demo/ee/m_shinka_growshort/m_shinka_growshort.trtml") }) ||
                    PcConvert.TrinityPresentation.SceneFiles(new PcConvert.MegaRule { Species = 382, To = 1, Primal = true, Demo = "x" }).Any() ||
                    PcConvert.TrinityPresentation.SceneFiles(new PcConvert.MegaRule { Species = 6, To = 2 }).Any())
                    throw new Exception("Per-form scenes must follow megaevo_data");
                try { PcConvert.TrinityPresentation.SceneFiles(new PcConvert.MegaRule { Species = 6, To = 1, Demo = "../x" }).ToArray(); throw new Exception("Scene name accepted"); }
                catch (System.IO.InvalidDataException) { }
                // Short reveal: the visibility key after the hide (pcshort: hide 27, shown 32, appeal 3), else the
                // last appeal (m_short_poke: hide 29, appeals 3 and 31).
                if (PcConvert.TrinityPresentation.Sequence.BriefReveal(27, new[] { 32 }, new[] { 3 }) != 32 ||
                    PcConvert.TrinityPresentation.Sequence.BriefReveal(29, Array.Empty<int>(), new[] { 3, 31 }) != 31 ||
                    PcConvert.TrinityPresentation.Sequence.BriefReveal(29, new[] { 5 }, new[] { 3, 31 }) != 31)
                    throw new Exception("Short reveal frame");
                var shake = new PcConvert.TrinityTimeline.Shake(17, 27, 1, .5f, 3, 2, 0);
                if (shake.Sample(16) != 0 || shake.Sample(17) != 0 || shake.Sample(27) != 0 ||
                    Math.Abs(shake.Sample(19.5f) - .75f) > 1e-6 ||
                    Math.Abs(shake.Sample(24.5f) + .25f) > 1e-6 ||
                    Math.Abs(shake.Sample(19.5f) - .75f) > 1e-6)
                    throw new Exception("Camera shake phase, gain, fractional time or repeated camera pass");
                var burstTerms=new[] {
                    shake,
                    new PcConvert.TrinityTimeline.Shake(17,27,0,.25f,3,1,0,true),
                    new PcConvert.TrinityTimeline.Shake(17,27,2,.125f,3,1,0,true),
                    new PcConvert.TrinityTimeline.Shake(23,26,1,.5f,3,1,0)
                };
                var burstShake=PcConvert.TrinityTimeline.Shake.Translation(burstTerms,19.5f);
                if (Math.Abs(burstShake.x-.375f)>1e-6 || Math.Abs(burstShake.y-.75f)>1e-6 ||
                    Math.Abs(burstShake.z-.1875f)>1e-6 ||
                    PcConvert.TrinityTimeline.Shake.Translation(burstTerms,23)!=(0f,0f,0f) ||
                    PcConvert.TrinityTimeline.Shake.Translation(burstTerms,26)!=(0f,0f,0f))
                    throw new Exception("Z-A camera additions must use the shared gain and clear at the next reset");
                if (PcConvert.TrinityTimeline.FieldClearance(0,3,1,1,.5f,12,1,0)!=4 ||
                    PcConvert.TrinityTimeline.FieldClearance(3,0,0,0,.5f,12,1,0)!=6 ||
                    PcConvert.TrinityTimeline.FieldClearance(0,-1,-1,0,.5f,12,.5f,.5f)!=3 ||
                    PcConvert.TrinityTimeline.FieldClearance(0,-1,-1,0,.5f,12,1,0)!=0)
                    throw new Exception("Short handoff lost clearance or retained a stale camera offset");
                {
                    var waitFit=new PcConvert.TrinityTimeline.WaitFit(.5f,2,.25f);
                    waitFit.Include(2,1,2);
                    if (waitFit.Offset()!=(0f,0f)) throw new Exception("An already framed body moved the wait camera");
                    waitFit.Include(0,5,2);
                    waitFit.Include(0,-1,0);
                    if (waitFit.Offset()!=(1.5f,5f))
                        throw new Exception("Wait camera must fit the head and feet together");
                    waitFit.Include(-6,0,-2);
                    if (waitFit.Offset()!=(0f,8f))
                        throw new Exception("A wing behind the eye must clear the side plane without excess lift");
                    var idle=new PcConvert.TrinityTimeline.WaitFit(.5f,2,.25f);
                    var folded=idle;
                    folded.Include(1,1,2);
                    idle.IncludePose(folded);
                    var raisedWing=idle;
                    raisedWing.Include(2,4,2);
                    idle.IncludePose(raisedWing);
                    if (idle.Offset()!=(1.5f,3f)) throw new Exception("A later upstroke escaped the first idle pose");
                    var loweredWing=new PcConvert.TrinityTimeline.WaitFit(.5f,2,.25f);
                    loweredWing.Include(1,-2,2);
                    idle.IncludePose(loweredWing);
                    if (idle.Offset()!=(1f,4f)) throw new Exception("Downstroke displaced the prior upstroke");
                    idle.IncludePose(folded);
                    idle.IncludePose(waitFit);
                    if (idle.Offset()!=(0f,8f)) throw new Exception("A spread wing escaped the stationary view");
                    idle.IncludePose(folded);
                    var bad=new PcConvert.TrinityTimeline.WaitFit(.5f,2,.25f);
                    bad.Include(20,float.NaN,1);
                    idle.IncludePose(bad);
                    if (idle.Offset()!=(0f,8f)) throw new Exception("A folded or invalid pose lost wing clearance");
                    var nearFit=new PcConvert.TrinityTimeline.WaitFit(.5f,1,.25f);
                    nearFit.Include(0,0,-1);
                    if (nearFit.Offset()!=(0f,1.25f))
                        throw new Exception("Wait camera left the body inside its near clip");
                    nearFit.Include(0,float.NaN,0);
                    if (nearFit.Offset()!=(0f,0f)) throw new Exception("A corrupt pose moved the wait camera");
                }
                // The override weight is independent of alpha. The deferred pass
                // interpolates the gain-scaled colour and the power before Fresnel.
                {
                    var fieldRim=new PcConvert.SvRimProfile((.25f,.5f,.75f,.25f),6,.75f);
                    if (fieldRim.Sample(1,0,1,1,2,8,0)!=(.25f,.5f,.75f,.25f,6f) ||
                        fieldRim.Sample(1,0,1,1,2,8,.5f)!=(4.125f,.25f,4.375f,.625f,4f) ||
                        fieldRim.Sample(1,0,1,1,2,8,1)!=(8f,0f,8f,1f,2f) ||
                        fieldRim.Sample(1,0,1,.5f,2,8,1).alpha!=127f/255)
                        throw new Exception("Violet rim lost the base light or mixed after evaluating Fresnel");
                }
                if (PcConvert.TrinityTimeline.RimChannel(.1f)!=25f/255 ||
                    PcConvert.TrinityTimeline.RimChannel(.3f)!=76f/255 ||
                    PcConvert.TrinityTimeline.RimChannel(.7f)!=178f/255 ||
                    PcConvert.TrinityTimeline.RimChannel(.5f)!=127f/255 ||
                    PcConvert.TrinityTimeline.RimScalar(1.0009f)!=1 ||
                    PcConvert.TrinityTimeline.RimScalar(10)!=10 ||
                    PcConvert.TrinityTimeline.RimScalar(float.PositiveInfinity)!=0)
                    throw new Exception("Character rim packing must truncate rather than round");
                if (PcConvert.TrinityTimeline.ReturnWeight(39, 40, 70) != 1 ||
                    PcConvert.TrinityTimeline.ReturnWeight(55, 40, 70) != .5f ||
                    PcConvert.TrinityTimeline.ReturnWeight(69.5f, 40, 70) > .0001f ||
                    PcConvert.TrinityTimeline.ReturnWeight(70, 40, 70) != 0 ||
                    PcConvert.TrinityTimeline.Ease(6, 0, 4, 1) != .125f ||
                    PcConvert.TrinityTimeline.Ease(6, 0, 4, 3) != .875f ||
                    Math.Abs(PcConvert.TrinityTimeline.Ease(1, 0, 4, 2) - .2928932f) > 1e-5f ||
                    Math.Abs(PcConvert.TrinityTimeline.Ease(20, 0, 4, 2) - .8660254f) > 1e-5f)
                    throw new Exception("Camera fit must return smoothly to the original battle pose");
                foreach (float fov in new[]{ 25f, 60f, 90f })
                {
                    float distance = PcConvert.TrinityTimeline.SphereDistance(3, fov);
                    float wide = PcConvert.TrinityTimeline.SphereFov(1.5f, distance, 16f/9);
                    float tall = PcConvert.TrinityTimeline.SphereFov(1.5f, distance, 9f/16);
                    if (Math.Abs(wide-fov)>1e-4 || Math.Abs(Math.Tan(tall*Math.PI/360)*9/16-Math.Tan(fov*Math.PI/360))>1e-5)
                        throw new Exception("The entire short charge must fit the narrower camera axis");
                }
                if (PcConvert.TrinityTimeline.Ease(9,0,4,1)!=.0625f ||
                    PcConvert.TrinityTimeline.Ease(12,0,4,3)!=.96875f)
                    throw new Exception("Camera acceleration must match both halves of the curve");
                if (PcConvert.TrinityTimeline.OpensReveal(76,77,75) ||
                    PcConvert.TrinityTimeline.OpensReveal(57,76,76) ||
                    !PcConvert.TrinityTimeline.OpensReveal(104,124,76) ||
                    !PcConvert.TrinityTimeline.OpensReveal(90,110,78))
                    throw new Exception("Preserve the close-up until the reveal camera moves");
                // Short ATK changes form between the shell and impact, unlike the two
                // actors in Full. The boss timeline reverses the incoming/outgoing roles.
                if (PcConvert.TrinityTimeline.IncomingAnchor(false,30,"ATK",24) ||
                    !PcConvert.TrinityTimeline.IncomingAnchor(false,30,"ATK",32) ||
                    PcConvert.TrinityTimeline.IncomingAnchor(false,35,"ATK",2) ||
                    !PcConvert.TrinityTimeline.IncomingAnchor(false,35,"ATK",36) ||
                    PcConvert.TrinityTimeline.IncomingAnchor(false,0,"ATK",75) ||
                    !PcConvert.TrinityTimeline.IncomingAnchor(false,0,"DEF",75) ||
                    PcConvert.TrinityTimeline.IncomingAnchor(true,198,"DEF",198) ||
                    !PcConvert.TrinityTimeline.IncomingAnchor(true,198,"ATK",198))
                    throw new Exception("The shell and burst must use the rig named by each placement cue");
                if (PcConvert.TrinityTimeline.ConcealTick(70,64)!=64 ||
                    PcConvert.TrinityTimeline.ConcealTick(29,46)!=46 ||
                    PcConvert.TrinityTimeline.ConcealTick(70,-1)!=140 ||
                    PcConvert.TrinityTimeline.ConcealTick(70,155)!=140)
                    throw new Exception("Closed shell must cover the outgoing rig");
                if (PcConvert.TrinityTimeline.StagePose(1.5f,1,0,2.6f)!=(1.5f,0f) ||
                    PcConvert.TrinityTimeline.StagePose(1.5f,.5f,2.5f,4.5f)!=(.75f,3.5f) ||
                    PcConvert.TrinityTimeline.StagePose(1,1,0,2.6f)!=(1f,0f))
                    throw new Exception("Root scaling moved the ground or lost the animated pivot");
                byte[] bounds={14,0,0,0,10,0,12,0,0,0,4,0,8,0,10,0,0,0,0,0,0,0,0,0,0,0};
                // The table starts at byte 14, after its three field offsets.
                BitConverter.GetBytes(.5f).CopyTo(bounds,18);
                BitConverter.GetBytes(1f).CopyTo(bounds,22);
                if (PcConvert.TrinityTimeline.StageSize(bounds)!=.75f)
                    throw new Exception("Wrong average transformation scale");
                BitConverter.GetBytes(float.NaN).CopyTo(bounds,18);
                try {
                    PcConvert.TrinityTimeline.StageSize(bounds);
                    throw new Exception("Invalid size range accepted");
                } catch (System.IO.InvalidDataException) { }
                // Omitted medium and explicit small have different encodings.
                byte[] config = {12,0,0,0,6,0,5,0,0,0,0,0,8,0,0,0,0};
                if (PcConvert.TrinityTimeline.ActorSize(config)!=1 || PcConvert.TrinityTimeline.StageSize(config)!=1) throw new Exception("size default");
                config[8]=4;
                foreach (byte size in new byte[]{0,1,2,3})
                {
                    config[16]=size;
                    if (PcConvert.TrinityTimeline.ActorSize(config)!=size) throw new Exception("size field");
                }
                config[16]=4;
                try { PcConvert.TrinityTimeline.ActorSize(config); throw new Exception("invalid size accepted"); }
                catch (System.IO.InvalidDataException) { }
                if (PcConvert.TrinityTimeline.TargetScale(-1)!=1 || PcConvert.TrinityTimeline.TargetScale(1)!=1 ||
                    PcConvert.TrinityTimeline.TargetScale(0)>=1 || PcConvert.TrinityTimeline.TargetScale(2)<=1 ||
                    PcConvert.TrinityTimeline.TargetScale(3)<=PcConvert.TrinityTimeline.TargetScale(2))
                    throw new Exception("Target scale must follow the actor category");
                // Two cuts meet at the shared endpoint, including a single-frame pullback.
                var frames = new[] { 9f, 10f, 12f, 14f, 15f };
                foreach (float frame in frames)
                    Console.Write((int)(16 * PcConvert.TrinityTimeline.Ease(10, 10, 14, frame)) + "|");
                Console.Write((int)(8 * PcConvert.TrinityTimeline.Ease(8, 10, 14, 12)) + "|");
                Console.Write((int)PcConvert.TrinityTimeline.Ease(7, 14, 15, 15));
                return;
            }
            case "z-gesture":
            {
                // Same encoded value, different rotations on adjacent joints.
                // An Euler quarter turn and a half-angle vector must not agree.
                var motion=new byte[72];
                void Key(int at,int n) => BitConverter.GetBytes(n).CopyTo(motion,at);
                Key(0,0x60000); Key(4,2); Key(16,32); Key(20,1); Key(28,36);
                Key(32,1); Key(36,2); Key(40,4);
                motion[44]=motion[46]=1; motion[45]=65; motion[47]=66;
                var rig=new PcConvert.TrinityModel();
                for (int j=0;j<2;j++)
                {
                    rig.Bones.Add(new PcConvert.TrinityModel.Bone { Name=j==0 ? "A" : "B",
                        Translation=new double[3], Rotation=new double[]{0,0,0,1} });
                    Key(48+12*j,(j==0 ? int.MinValue : 0) | (3<<9) | (1<<12) | (1<<15));
                    Key(52+12*j,4); Key(56+12*j,BitConverter.SingleToInt32Bits((float)Math.PI/2));
                }
                var clip=PcConvert.AlolaMotion.Read(motion,rig);
                var sample=new float[4];
                clip.Bones["A"][1].Sample(0,sample);
                if (Math.Abs(sample[0]-.70710678)>1e-5 || Math.Abs(sample[3]-.70710678)>1e-5)
                    throw new Exception("Wrong Euler joint rotation");
                clip.Bones["B"][1].Sample(0,sample);
                if (Math.Abs(sample[0]-1)>1e-5 || Math.Abs(sample[3])>1e-5)
                    throw new Exception("Wrong axis-angle joint rotation");
                // Handheld translations are centimetres. Add the native
                // bind offset in metres before applying the target unit.
                Key(48,(3<<18)|(1<<21)|(1<<24)); Key(56,BitConverter.SingleToInt32Bits(50f));
                var nativeRig=new PcConvert.TrinityModel();
                nativeRig.Bones.Add(new PcConvert.TrinityModel.Bone { Name="a",Translation=new double[]{25,0,0},
                    Rotation=new double[]{0,0,0,1} });
                var pose=PcConvert.AlolaMotion.Signature(motion,rig,nativeRig,1);
                pose.Bones["a"][2].Sample(0,sample);
                if (pose.Bones.Count!=1 || Math.Abs(sample[0]-.75f)>1e-6)
                    throw new Exception("Signature animation lost native rest offset");
                try { PcConvert.AlolaMotion.Signature(motion,rig,new PcConvert.TrinityModel(),1); throw new Exception("Empty signature rig"); }
                catch (InvalidDataException) { }
                // A body surface's unit-1 UV track moves the target's Layer1 from the layer's rest; eyes, other units and
                // surfaces without a layer are left alone.
                var layered=new PcConvert.TrinityMotion(3);
                layered.LayerTranslation[("BodyA",1)]=(new float[3],new[]{0f,.25f,.5f});
                layered.LayerTranslation[("BodyA",2)]=(new float[3],new[]{0f,1f,1f});
                layered.LayerTranslation[("Eye",1)]=(new float[3],new[]{0f,.5f,.5f});
                layered.LayerTranslation[("Mouth",1)]=(new[]{0f,.5f,.5f},new float[3]);
                var owner=new PcConvert.TrinityModel();
                foreach (string name in new[]{"BodyA","Eye","Mouth"})
                    owner.Surfaces[name]=new PcConvert.TrinityModel.Surface { ColorTransform=new[]{2f,-1f,0f,0f,0f} };
                foreach (string name in new[]{"BodyA","Eye"})
                {
                    owner.Surfaces["Layer1:"+name]=new PcConvert.TrinityModel.Surface { ColorTransform=new[]{1f,-1f,0f,0f,.1f} };
                    owner.Surfaces[name].IrisSources=new[]{"Layer1:"+name};
                }
                PcConvert.AlolaMotion.LayersToLayer(layered,owner);
                if (!layered.ColorTranslation.TryGetValue("Layer1:BodyA",out var bodyLayer) || Math.Abs(bodyLayer.v[2]-.6f)>1e-6 ||
                    bodyLayer.u[2]!=0 || layered.ColorTranslation.Count!=1)
                    throw new Exception("Texture unit 1 must move only a body surface's Layer1");
                var pack=new byte[]{80,67,2,0,16,0,0,0,17,0,0,0,19,0,0,0,7,8,9};
                var first=PcConvert.UltraEffects.PackSlot(pack,0x4350,0);
                var second=PcConvert.UltraEffects.PackSlot(pack,0x4350,1);
                Console.Write($"{first.Single()}|{second[0]}|{second[1]}");
                pack[12]=20;
                try { PcConvert.UltraEffects.PackSlot(pack,0x4350,1); throw new Exception("Bad slot accepted"); }
                catch (InvalidDataException) { Console.Write("|range"); }

                var data=new byte[64];
                void Put(int at,int n) => BitConverter.GetBytes(n).CopyTo(data,at);
                Put(0,0x60000); Put(4,2); Put(16,32); Put(20,9); Put(24,28); Put(28,36);
                Put(32,5); Put(36,1); Put(44,(3<<6)|(3<<27)); Put(52,8);
                Put(56,BitConverter.SingleToInt32Bits(1));
                Put(60,BitConverter.SingleToInt32Bits(82));
                var shot=PcConvert.UltraEffects.TrainerCamera(data);
                Console.Write($"|{shot[2].Length}|{shot[2][5]}|{shot[9][0]}");
                var basicShot=data;
                data=new byte[80];
                Array.Copy(basicShot,data,20);
                Put(4,3); Put(16,44); Put(20,6); Put(24,4); Put(28,48);
                Put(32,9); Put(36,28); Put(40,52); Put(44,5);
                Array.Copy(basicShot,36,data,52,28);
                if (PcConvert.UltraEffects.TrainerCamera(data)[9][0]!=82)
                    throw new Exception("Camera missed a preceding key section");
                data=basicShot;
                Put(56,BitConverter.SingleToInt32Bits(float.NaN));
                try { PcConvert.UltraEffects.TrainerCamera(data); throw new Exception("Bad FOV accepted"); }
                catch (InvalidDataException) { Console.Write("|lens"); }
                float Haze(float t)=>PcConvert.UltraWeather.HazeBlue(t);
                if (Haze(0)!=Haze(.1f) || Haze(.4f)<=Haze(0) || Haze(.4f)!=Haze(.5f) ||
                    Haze(1)>=Haze(.5f) || Haze(1)<0 || Haze(.5f)>1)
                    throw new Exception("Invalid impact highlight envelope");
                var waveProgram=new PcConvert.UltraWeather.WaterProgram();
                waveProgram.Blend=0x08040000;
                if (waveProgram.BlendFactors!=(2,0)) throw new Exception("Lost multiplicative shadow");
                waveProgram.Blend=0x11710000;
                if (waveProgram.BlendFactors!=(1,10)) throw new Exception("Lost premultiplied glow");
                waveProgram.Blend=0x76160000;
                if (waveProgram.BlendFactors!=(5,1)) throw new Exception("Alpha factors replaced RGB blend");
                waveProgram.Stages[0,3]=unchecked((int)0xff204080);
                var rgbaKeys=new[]{new[]{0f,.25f},new[]{.125f},new[]{.5f},new[]{1f,.75f}};
                if (waveProgram.StageColor(0,0,null)!=(128/255f,64/255f,32/255f,1f) ||
                    waveProgram.StageColor(0,3,rgbaKeys)!=(.25f,.125f,.5f,.75f))
                    throw new Exception("Combiner register must retain authored RGB and alpha independently");
                using (var pcmStream=new MemoryStream())
                {
                    using (var pcmWriter=new BinaryWriter(pcmStream,System.Text.Encoding.UTF8,true))
                        for (int i=0;i<8195;i++) { pcmWriter.Write((short)(i-32768)); pcmWriter.Write((short)(32767-i)); }
                    pcmStream.Position=0;
                    var pcmBlock=new float[8195*2];
                    PcConvert.UltraEffects.ReadZSamples(pcmStream,pcmBlock.AsSpan(0,16384));
                    PcConvert.UltraEffects.ReadZSamples(pcmStream,pcmBlock.AsSpan(16384));
                    for (int i=0;i<8195;i++)
                        if (pcmBlock[2*i]!=(i-32768)/32768f || pcmBlock[2*i+1]!=(32767-i)/32768f)
                            throw new Exception("Z soundtrack channel or chunk boundary");
                    try { PcConvert.UltraEffects.ReadZSamples(pcmStream,pcmBlock.AsSpan(0,2)); throw new Exception("Missing stereo frame accepted"); }
                    catch (EndOfStreamException) {}
                }
                {
                    var relative=new PcConvert.UltraEffects.ZCue { Code=33,Start=2,End=6,Args=new int[9] };
                    relative.Args[7]=3;
                    relative.Args[8]=1;
                    var curved=relative.CameraWeights(3);
                    if (!relative.RelativeCamera || Math.Abs(curved.move-.1464466f)>1e-6 || curved.lens!=.25f)
                        throw new Exception("Z camera relative flag and curve must be independent of lens progress");
                    var pan=new PcConvert.UltraEffects.ZCue { Code=34,Start=2,End=6,Args=new int[15] };
                    pan.Args[9]=80;
                    if (pan.RelativeCamera || Math.Abs(pan.CameraWeights(4).move-.4f)>1e-6 ||
                        Math.Abs(pan.CameraWeights(6).move-.8f)>1e-6 || pan.CameraWeights(6).lens!=1)
                        throw new Exception("Z shot percentage must blend both points without shortening the lens track");
                    PcConvert.UltraEffects.ZCue Axis(int axis,float strength) => new PcConvert.UltraEffects.ZCue {
                        Code=40,Start=2,End=6,Args=new[]{BitConverter.SingleToInt32Bits(strength),
                            BitConverter.SingleToInt32Bits(strength),BitConverter.SingleToInt32Bits(1f),axis}
                    };
                    var axes=new System.Collections.Generic.List<PcConvert.UltraEffects.ZCue>{
                        Axis(0,3),Axis(2,5),Axis(1,2),Axis(0,7)
                    };
                    if (PcConvert.UltraEffects.CameraShake(axes,3)!=(7f,2f,5f) ||
                        PcConvert.UltraEffects.CameraShake(axes,6)!=(0f,0f,0f))
                        throw new Exception("Z shake must replace the keyed axis, preserve the other axes and end on time");
                }
                var scaleTrack=new System.Collections.Generic.List<PcConvert.UltraEffects.ZCue>();
                void ScaleAt(int tick,int actor,float amount)
                {
                    int raw=BitConverter.SingleToInt32Bits(amount);
                    scaleTrack.Add(new PcConvert.UltraEffects.ZCue{Code=5,Start=tick,Args=new[]{actor,raw,raw,raw,0}});
                }
                ScaleAt(0,0,1.25f);
                ScaleAt(10,1,.5f);
                ScaleAt(500,0,1);
                if (PcConvert.UltraEffects.GestureScale(scaleTrack,240)!=1.25f ||
                    PcConvert.UltraEffects.GestureScale(scaleTrack,499)!=1.25f ||
                    PcConvert.UltraEffects.GestureScale(scaleTrack,500)!=1 ||
                    PcConvert.UltraEffects.GestureScale(null,240)!=1)
                    throw new Exception("Z owner scale must outlast the trainer cut");
                int Z(int frame)=>PcConvert.UltraEffects.ZFrame(frame);
                if (Enumerable.Range(0,30).Sum(i=>PcConvert.UltraWeather.Emitter.BurstCount(5.5f,i))!=165 ||
                    PcConvert.UltraWeather.Emitter.BurstCount(5.5f,1)!=6)
                    throw new Exception("Lost fractional particle emissions");
                if (Enumerable.Range(0,462).Any(i=>Z(i)!=i) ||
                    Enumerable.Range(0,13).Any(i=>Z(461+i)!=461+3*i) ||
                    Enumerable.Range(0,897).Any(i=>Z(474+i)!=500+i))
                    throw new Exception("Only the pre-title settling pose can skip frames in Light That Burns the Sky");
                if (PcConvert.UltraEffects.ZTick(PcConvert.UltraEffects.GestureFrames)!=1370 ||
                    PcConvert.UltraEffects.LegacyZFrame(508)!=500 ||
                    PcConvert.UltraEffects.LegacyZFrame(PcConvert.UltraEffects.LegacyGestureTicks)!=1396)
                    throw new Exception("Z gesture soundtrack length disagrees with playback");
                for (int cueFrame=0;cueFrame<=PcConvert.UltraEffects.GestureFrames;cueFrame++)
                {
                    int onset=PcConvert.UltraEffects.ZTick(cueFrame);
                    if (Z(onset)<cueFrame || (onset>0 && Z(onset-1)>=cueFrame))
                        throw new Exception("Z sound cue did not start on its first visible tick");
                }
                if (PcConvert.UltraWeather.TrainerFlash(155)!=1 ||
                    Enumerable.Range(0,240).Count(i=>PcConvert.UltraWeather.TrainerFlash(i)>0)!=5)
                    throw new Exception("Trainer flash outlasted the burst");
                // A long launch streak can straddle the origin at birth.
                // Keep its leading edge on the correct side on either axis.
                if (PcConvert.UltraWeather.Emitter.RayTravel(60,200,-.5f,18)!=18 ||
                    PcConvert.UltraWeather.Emitter.RayTravel(60,200,-.25f,80)!=10 ||
                    PcConvert.UltraWeather.Emitter.RayTravel(20,200,-.25f,0)!=-30)
                    throw new Exception("Launch streak crossed its focus");
                // One group owns both a mesh and a particle. Their stop and
                // animation commands must never be applied to each other.
                using var scene=new MemoryStream();
                using var writer=new BinaryWriter(scene);
                void Words(params int[] values) { foreach (int value in values) writer.Write(value); }
                Words(0x44534553,3,0,896);
                Words(1,20,7,50<<16,123,0,0,1,0);
                Words(2,22,7,69<<16,456,0,0,0);
                Words(2,2,7,88<<16,111,1,0);
                int FloatBits(float n)=>BitConverter.SingleToInt32Bits(n);
                Words(2,2,7,57<<16,FloatBits(.25f),FloatBits(.5f),FloatBits(.125f),0);
                Words(2,4,7,57<<16,FloatBits(4),FloatBits(3),FloatBits(2),1);
                Words(2,2,7,75<<16,FloatBits(2),FloatBits(2),FloatBits(2),1);
                Words(3,5,7,75<<16,FloatBits(2.5f),FloatBits(2.5f),FloatBits(2.5f),1);
                Words(3,3,7,51<<16);
                Words(4,4,7,52<<16);
                Words(5,5,7,71<<16);
                Words(6,9,(21<<16)|7,50<<16,789,0,0,0,0);
                Words(680,680,7,14<<16,0,16,0);
                Words(682,682,(21<<16)|7,14<<16,1,16,0);
                Words(686,686,7,14<<16,1,16,0);
                Words(750,750,7,116<<16,1,1,0);
                Words(882,882,7,14<<16,1,0,0);
                Words(-1);
                var packed=scene.ToArray();
                var cues=PcConvert.UltraEffects.Attack(packed);
                if (cues.Count!=3 || cues[0].End!=4 || cues[1].End!=5 ||
                    cues[0].Keys.Last().Code!=51 || cues[1].Keys.First().Args[0]!=111)
                    throw new Exception("Attack group collision");
                if (cues[0].ScaleAt(3)!=(.625f,1f,.1875f) || cues[0].ScaleAt(4)!=(1f,1.5f,.25f) ||
                    cues[1].ScaleAt(5)!=(5f,5f,5f) || cues[1].ScaleAt(4)!=(3.5f,3.5f,3.5f))
                    throw new Exception("Relative SESD scales must multiply the value at the start of their own key");
                if (!cues[2].ReactionCrossed(685,686) || !cues[2].ReactionCrossed(684,688) ||
                    cues[2].ReactionCrossed(680,685) || cues[2].ReactionCrossed(686,686) || cues[2].ReactionCrossed(686,750))
                    throw new Exception("Z attack lost or repeated its defender reaction");
                var display=new PcConvert.UltraEffects.ZCue { Start=750,Code=116,Args=new[]{1,1,0} };
                if (cues[2].ReactionCrossed(685,687,false,true) ||
                    display.ReactionCrossed(749,751,false,false) || display.ReactionCrossed(749,751,true,true) ||
                    !display.ReactionCrossed(749,751,true,false) || display.ReactionCrossed(750,751,true,false))
                    throw new Exception("Z cut must skip substitute hits and use a damage display only when no motion was authored");
                Array.Resize(ref packed,packed.Length-1);
                try { PcConvert.UltraEffects.Attack(packed); throw new Exception("Truncated attack accepted"); }
                catch (InvalidDataException) { }
                break;
            }
            case "bond-motion":
            {
                // A synthetic two-key material offset. The curve is flat at
                // both endpoints and crosses half of its range at frame 30.
                var bytes = new byte[96];
                void Put(int at, int n) => BitConverter.GetBytes(n).CopyTo(bytes,at);
                Put(0,0x60000); Put(4,2); Put(16,32); Put(32,60);
                Put(20,1); Put(28,36);
                if (PcConvert.UltraWeather.WaterMotion(bytes).Count!=0)
                    throw new Exception("Skeletal-only clip acquired spurious texture animation");
                Put(20,3); Put(28,36);
                Put(36,1); Put(40,4); Put(44,1);
                bytes[48]=1; bytes[49]=(byte)'a';
                Put(56,0x4200); Put(60,32);
                Put(64,2); bytes[69]=60;
                Put(72,BitConverter.SingleToInt32Bits(2));
                Put(92,65535);
                var (u,v) = PcConvert.UltraWeather.WaterMotion(bytes)["a"];
                Console.Write($"{u[30]}|{v[0]}|{v[30]}|{v[60]}");
                // Zoom precedes translation in the same texture unit.
                var zoomClip=new byte[104];
                Array.Copy(bytes,zoomClip,64);
                Array.Copy(bytes,64,zoomClip,72,32);
                BitConverter.GetBytes(0x421b).CopyTo(zoomClip,56);
                BitConverter.GetBytes(40).CopyTo(zoomClip,60);
                BitConverter.GetBytes(2f).CopyTo(zoomClip,64);
                BitConverter.GetBytes(3f).CopyTo(zoomClip,68);
                var zoom=new System.Collections.Generic.Dictionary<(string,int),(float[] u,float[] v)>();
                var offset=PcConvert.UltraWeather.WaterMotion(zoomClip,null,zoom)["a"];
                if (zoom[("a",0)].u[0]!=2 || zoom[("a",0)].v[60]!=3 || Math.Abs(offset.v[30]-1)>1e-5)
                    throw new Exception("UV zoom displaced translation keys");
                // Long backdrop clips carry little-endian 16-bit times.
                var longClip=(byte[])bytes.Clone();
                BitConverter.GetBytes(400).CopyTo(longClip,32);
                BitConverter.GetBytes(400<<16).CopyTo(longClip,68);
                var longV=PcConvert.UltraWeather.WaterMotion(longClip)["a"].v;
                if (longV.Length!=401 || Math.Abs(longV[200]-1)>1e-5 || longV[400]!=2)
                    throw new Exception("Backdrop UV time truncated");
                BitConverter.GetBytes(4096).CopyTo(longClip,32);
                try { PcConvert.UltraWeather.WaterMotion(longClip); throw new Exception("Oversized clip accepted"); }
                catch (InvalidDataException) { }
                // A single PICA tile with distinct RGBA nibbles. A short
                // tile must fail before consuming any of the following bank.
                var tile=new byte[128];
                tile[0]=0x38; tile[1]=0xf7;
                int cursor=0;
                var pixel=new PcConvert.UltraWeather.Image(tile,ref cursor,8,8,4).Rgba;
                if (cursor!=128 || pixel[0]!=255 || pixel[1]!=119 || pixel[2]!=51 || pixel[3]!=136)
                    throw new Exception("Packed RGBA4 channels");
                cursor=1;
                try { _=new PcConvert.UltraWeather.Image(tile,ref cursor,8,8,4); throw new Exception("Short tile accepted"); }
                catch (InvalidDataException) { if (cursor!=1) throw; }
                // Reuse the synthetic curve as alpha on constant register five.
                var constants=(byte[])bytes.Clone();
                void Set(int at,int n) => BitConverter.GetBytes(n).CopyTo(constants,at);
                Set(20,5); Set(24,60); Set(52,5); Set(56,1 | (2<<3) | (1<<6) | (4<<9));
                var rgba=PcConvert.UltraWeather.WaterColors(constants,61)[("a",5)];
                if (rgba[0][0]!=0 || rgba[1][0]!=1 || rgba[2][0]!=0 ||
                    Math.Abs(rgba[3][30]-1)>1e-5 || rgba[3][60]!=2)
                    throw new Exception("Incorrect material constant or fade curve");
                var prismModel=new PcConvert.TrinityModel();
                prismModel.Prism=new();
                var clip=PcConvert.AlolaMotion.Read(constants,prismModel);
                if (clip.Constants[("a",5)][3][60]!=2 || PcConvert.AlolaMotion.Read(constants,new PcConvert.TrinityModel()).Constants!=null)
                    throw new Exception("Prism constants are not scoped to the imported program");
                var la=new byte[128];
                la[0]=74; la[1]=191;
                var pixels=PcConvert.AlolaModel.Pixels(la,0,8,8,2,true).Pixels;
                if (pixels[224]!=191 || pixels[225]!=191 || pixels[226]!=191 || pixels[227]!=74)
                    throw new Exception("Lost independent mask intensity and coverage");
                // A single GF effect can combine a fixed locator, an upright
                // pillar, a full billboard and a camera-facing parent joint.
                var gfFlags=new byte[176+4*40];
                BitConverter.GetBytes(0x15122117).CopyTo(gfFlags,0);
                gfFlags[160]=4;
                for (int j=0;j<4;j++)
                {
                    int at=176+j*40;
                    gfFlags[at]=1;
                    gfFlags[at+1]=(byte)('a'+j);
                    gfFlags[at+3]=new byte[]{3,7,11,10}[j];
                }
                if (!PcConvert.AlolaModel.Load(gfFlags,true).Bones.Select(b=>b.Billboard).SequenceEqual(new byte[]{0,1,2,2}))
                    throw new Exception("Lost per-joint GF effect facing");
                var neon=new PcConvert.UltraWeather.WaterProgram { Reflection=new byte[1024], Inputs=0x02300000 };
                neon.Maps[0]=("base",2,1,0,0,0,2,2);
                neon.Maps[1]=("glow",1,1,0,0,0,2,2);
                neon.Stages[0,0]=0x00000342;
                neon.Stages[0,2]=9;
                string pass=Lustre.ShaderConvert.ParticleTarget.WaterFragment(neon);
                if (!pass.Contains("min(secondary.rgb+tex1.rgb,1.0)*tex0.rgb") ||
                    !pass.Contains("angles[0]") || !pass.Contains("angles[1]") || !pass.Contains("uv0*vec2(0.5,1)"))
                    throw new Exception("Lost the light lookup, secondary UV scale or add-multiply saturation");
                var plain=new PcConvert.UltraWeather.WaterProgram();
                plain.Maps[0]=("base",2,1,0,0,0,2,2);
                plain.Stages[0,0]=0x00000003;
                string encoded=Lustre.ShaderConvert.ParticleTarget.WaterFragment(plain);
                string switched=Lustre.ShaderConvert.ParticleTarget.WaterFragment(plain,false,true);
                if (encoded.Contains("pow(") || !switched.Contains("_Flow2,_PcLinearTarget;") ||
                    !switched.Contains("if(false||f._PcLinearTarget.x>0.5) prev.rgb=mix(") ||
                    Lustre.ShaderConvert.ParticleTarget.WaterFragment(neon,false,true)!=pass)
                    throw new Exception("PICA colours: decode only behind the linear-target switch, never for the prism");
                Set(60,31);
                try {
                    PcConvert.UltraWeather.WaterColors(constants,61);
                    throw new Exception("Truncated material constant accepted");
                } catch (InvalidDataException) { }
                using (var memory=new MemoryStream())
                {
                    using var w=new BinaryWriter(memory);
                    w.Write(0x44534553); w.Write(3); w.Write(0); w.Write(45);
                    void Cue(int frame,int end,int code,params int[] args)
                    {
                        w.Write(frame); w.Write(end); w.Write(1); w.Write(code<<16);
                        foreach (int arg in args) w.Write(arg);
                    }
                    int Float(float x) => BitConverter.SingleToInt32Bits(x);
                    Cue(0,0,34,0,15,0,0,Float(120),0,0,0,0,0,0,0,0,0,0);
                    Cue(0,10,34,0,15,0,0,Float(90),0,Float(20),0,Float(60),0,0,0,0,0,0);
                    Cue(10,20,34,0,16,0,0,Float(80),0,Float(30),0,0,0,0,0,0,0,1);
                    Cue(12,16,40,Float(1),Float(5),Float(1),1);
                    Cue(12,16,40,Float(3),Float(3),Float(1),2);
                    for (int j=0;j<7;j++) Cue(j,40,50,1420+j,0,0,0,0);
                    Cue(6,6,53,0,0,Float(8),0);
                    Cue(6,6,57,Float(2),Float(2),Float(2),0);
                    Cue(6,10,57,Float(3),Float(3),Float(3),1);
                    Cue(9,9,51);
                    for (int j=0;j<4;j++)
                    {
                        Cue(j,30,69,4329+j,0,0,0);
                        Cue(j,j,88,4333+j,0,0);
                        Cue(j,j,75,Float(j+1),Float(j+1),Float(j+1),0);
                        if (j==2) Cue(j,j,72,0,0,Float(6),0);
                        if (j==3) Cue(j,j+8,75,Float(1.5f),Float(1.5f),Float(1.5f),1);
                    }
                    Cue(10,10,10,0,0); Cue(11,11,172,0,0);
                    Cue(25,25,10,0,1); Cue(26,26,14,0,7,0);
                    w.Write(-1);
                    var raw=memory.ToArray();
                    var scene=new PcConvert.UltraEffects.BondScene(raw);
                    if (scene.Exchange!=11 || scene.Hide!=10 || scene.Reveal!=25 || scene.Appeal!=26 ||
                        scene.AppealSlot!=7 || scene.StopEmission[1426]!=9 ||
                        scene.ParticleScale(1426,8)!=4 || scene.ParticleScale(1426,10)!=6 || scene.ScreenDepth[1426]!=8 ||
                        scene.ModelScale(4332,7)!=5 || scene.ModelScale(4332,11)!=6 ||
                        scene.Scale[4330]!=2 || scene.WipeDepth!=6 || scene.Duration!=45 || scene.Motions[4330]!=4334 || scene.Eye(5,30,10)!=(105f,10f,20f,45f) ||
                        scene.Eye(10,30,10)!=(90f,10f,30f,60f) || scene.Eye(20,30,10)!=(80f,0f,30f,60f) ||
                        scene.Shake(13)!=(0f,2f,3f) || scene.Shake(16)!=(0f,0f,0f) ||
                        Math.Abs(PcConvert.UltraEffects.BondScene.Ramp(1,.4f)-.8f)>.00001f ||
                        Math.Abs(PcConvert.UltraEffects.BondScene.Ramp(2,.6f)-.2f)>.00001f ||
                        Math.Abs(PcConvert.UltraEffects.BondScene.Ramp(3,1f/3)-.25f)>.00001f)
                        throw new Exception("Incorrect Battle Bond event, motion pairing or camera");
                    // A separate cut can exchange at the exact hide frame.
                    // The two animated wind meshes do not have a water wipe.
                    memory.SetLength(16);
                    memory.Position=16;
                    Cue(0,0,34,0,4,0,Float(2),Float(80),0,0,0,0,0,0,0,0,0,0);
                    Cue(0,0,156,0);
                    for (int j=0;j<14;j++) Cue(j,40,50,j==13 ? 1539 : 1445+j,0,0,0,0);
                    Cue(0,0,54,0,0,0,Float(8),0,0,0,0,0,0,0);
                    foreach (var (bank,motion) in new[]{(4350,4352),(4648,4655)})
                    {
                        Cue(0,30,69,bank,0,1,0);
                        Cue(0,0,88,motion,0,0);
                        Cue(0,0,75,Float(6),Float(6),Float(6),0);
                        Cue(0,8,75,Float(2),Float(2),Float(2),0);
                    }
                    Cue(11,11,10,0,0); Cue(11,11,172,0,0);
                    Cue(14,14,10,0,1); Cue(14,14,14,0,7,0);
                    Cue(34,40,126,0,Float(255),Float(255),Float(255));
                    Cue(40,40,156,1); Cue(40,45,125,0); w.Write(-1);
                    var burst=new PcConvert.UltraEffects.BondScene(memory.ToArray(),true);
                    if (burst.FadeOpacity(37)!=.5f || burst.FadeOpacity(40)!=1 || burst.FadeOpacity(45)!=0 ||
                        !burst.Burst || burst.Hide!=burst.Exchange || burst.Reveal!=14 || burst.RestoreTrainers!=40 ||
                        burst.Height[1539]!=8 || burst.ModelScale(4350,4)!=4 || burst.ModelScale(4648,12)!=2)
                        throw new Exception("Incorrect Ultra Burst reveal, attachment or mesh scale");
                    try {
                        _=new PcConvert.UltraEffects.BondScene(memory.ToArray());
                        throw new Exception("Ultra Burst accepted as Battle Bond");
                    } catch (InvalidDataException) {}
                    raw[30]=255;
                    try {
                        _=new PcConvert.UltraEffects.BondScene(raw);
                        throw new Exception("Unknown sequence record accepted");
                    } catch (InvalidDataException) { }
                }
                var units=new System.Collections.Generic.Dictionary<(string,int),(float[] u,float[] v)>();
                Put(52,2);
                PcConvert.UltraWeather.WaterMotion(bytes,units);
                if (units.ContainsKey(("a",0)) || units[("a",2)].v[30]!=1)
                    throw new Exception("Water UV animation was assigned to the wrong sampler");
                // Burst uses longer tracks and a literal half-width atlas offset.
                foreach (int length in new[] {90,120})
                {
                    var burst=(byte[])bytes.Clone();
                    BitConverter.GetBytes(length).CopyTo(burst,32);
                    BitConverter.GetBytes((3<<9)|(1<<12)).CopyTo(burst,56);
                    BitConverter.GetBytes(4).CopyTo(burst,60);
                    BitConverter.GetBytes(.5f).CopyTo(burst,64);
                    var uv=PcConvert.UltraWeather.WaterMotion(burst)["a"];
                    if (uv.u.Length!=length+1 || uv.u[length]!=.5f || uv.v[0]!=0)
                        throw new Exception("Lost Ultra Burst atlas offset");
                }
                var shader=new PcConvert.UltraWeather.WaterProgram { BufferMask=0x100 };
                shader.Maps[0]=("map",1,1,0,0,0,2,2);
                shader.Stages[0,0]=0x00300003;
                shader.Stages[0,2]=4;
                shader.Stages[1,0]=0x000d000e;
                var fragment=Lustre.ShaderConvert.ParticleTarget.WaterFragment(shader);
                if (!fragment.Contains("mix(primary.rgb,tex0.rgb,primary.rgb)") ||
                    !fragment.Contains("pending.rgb=prev.rgb") || !fragment.Contains("f._Stage1.rgb") ||
                    !fragment.Contains("buf.a")) throw new Exception("Material combiner stages lost");
                var linear=Lustre.ShaderConvert.ParticleTarget.WaterFragment(shader,true);
                if (fragment.Contains("prev.rgb=mix") || !linear.Contains("if(f._Flow2.w>0.5) prev.rgb=mix(prev.rgb/12.92") ||
                    linear.IndexOf("prev.rgb=mix")<linear.LastIndexOf("prev=vec4("))
                    throw new Exception("Z colors must be decoded once after the last PICA stage");
                var sceneProgram=new PcConvert.UltraWeather.WaterProgram {
                    Reflection=new byte[1024], SceneReflection=true, Inputs=0x3330000
                };
                // Scene LUT RGB uses the view normal independently of vertex
                // colour. The third operand is unused for signed addition.
                sceneProgram.Stages[0,2]=3;
                sceneProgram.Stages[0,0]=0x402;
                var reflected=Lustre.ShaderConvert.ParticleTarget.WaterFragment(sceneProgram,true);
                if (!reflected.Contains("secondary.rgb+primary.rgb-.5") ||
                    !reflected.Contains("dot(facing.yzw,f._Light.xyz)") ||
                    !reflected.Contains("secondary[2]=texture(_Reflection"))
                    throw new Exception("Scene reflection or signed addition lost");
                shader.AlphaThreshold=128;
                if (!Lustre.ShaderConvert.ParticleTarget.WaterFragment(shader).Contains("<=128.0/255.0"))
                    throw new Exception("Cutout alpha threshold lost");
                // A texture unit the material does not bind reads zero (converter 7), and the coverage report names it.
                shader.Stages[0,0]=4;
                if (!Lustre.ShaderConvert.ParticleTarget.WaterFragment(shader).Contains("vec4(0.0)") ||
                    Lustre.ShaderConvert.ParticleTarget.UnboundUnits(shader)!="1")
                    throw new Exception("Missing water sampler must read zero and be named");
                bytes[69]=0;
                try { PcConvert.UltraWeather.WaterMotion(bytes); }
                catch (InvalidDataException) { Console.Write("|times"); }
                var mask = new byte[32];
                mask[0]=0x73;
                int pos=0;
                var image = new PcConvert.UltraWeather.Image(mask,ref pos,8,8,10);
                Console.Write($"|{image.Rgba[0]}|{image.Rgba[4]}|{pos}");
                return;
            }
            case "weather":
            {
                // Two emitters share a tiled luminance texture. A one-frame
                // burst and continuous emission both accept a zero interval.
                const int pixels = 3200;
                var bytes = new byte[pixels + 64 + 404];
                void Put(int at, int n) => BitConverter.GetBytes(n).CopyTo(bytes, at);
                Put(0, 0x44425053);
                Put(4, 51);
                Put(20, pixels);
                Put(24, 64);
                Put(88, 2);
                for (int i = 0; i < 2; i++)
                {
                    int p = 256 + 1400*i;
                    Put(100 + 8*i, p-80);
                    Put(p-16, 8 | 8 << 16);
                    Put(p+0x5c, 23);
                    Put(p+0x60, 64);
                    Put(p+0x27c, i+1);
                    Put(p+0x2cc, 5);
                    Put(p+0x470,BitConverter.SingleToInt32Bits(1));
                    Put(p+0x474,BitConverter.SingleToInt32Bits(-1));
                    Put(p+0x478,20); Put(p+0x47c,80);
                    Put(p+0x488,-127); Put(p+0x48c,50);
                    Put(p+0x494,BitConverter.SingleToInt32Bits(32));
                    Put(p+0x49c,BitConverter.SingleToInt32Bits(1));
                    Put(p+0x4ac,BitConverter.SingleToInt32Bits(-1));
                    Put(p+0x314,i);
                    Put(p+0x318, BitConverter.SingleToInt32Bits(i==1 ? 2 : 1));
                    Put(p+0x31c, BitConverter.SingleToInt32Bits(1));
                }
                for (int i = 0; i < 64; i++) bytes[pixels+i] = (byte)i;
                Put(256+0x2cc,int.MaxValue);
                Put(256+0x274,BitConverter.SingleToInt32Bits(1));
                if (PcConvert.UltraWeather.Particles(bytes)[0].Life!=int.MaxValue)
                    throw new Exception("Permanent single sprite lost");
                Put(256+0x27c,2);
                try { PcConvert.UltraWeather.Particles(bytes); throw new Exception("Unbounded emitter accepted"); }
                catch (InvalidDataException) { }
                Put(256+0x27c,1);
                Put(256+0x2cc,5);
                Put(256+0x274,0);
                var layers = PcConvert.UltraWeather.Particles(bytes);
                if (layers[0].MirrorU || !layers[1].MirrorU || layers[1].MirrorV)
                    throw new Exception("Only a doubled axis with mirror addressing should unfold");
                if (layers[0].Opacity(.1f)!=.5f || layers[0].Opacity(.7f)!=1 ||
                    layers[0].Opacity(.9f)!=.5f || layers[0].Size(.75f).x!=16)
                    throw new Exception("Particle opacity and size have separate hold intervals");
                Console.Write($"{layers.Length}|{layers[0].Texture.Rgba[4]}|{layers[1].Texture.Rgba[32]}|{layers[0].Interval}");
                // A shared sprite program can be referenced from more than
                // one emitter. Its address is not relative to the texture.
                int mat=pixels+64;
                Put(64,mat); Put(68,404);
                Put(mat,0x4354414d);
                Put(mat+20,0x71160000); Put(mat+24,0xf0101);
                Put(mat+52,0xf50); Put(mat+56,0xf0107);
                Put(mat+388,0x300); Put(mat+392,0x200e0);
                for (int j=0;j<6;j++)
                    Put(mat+248+j*24,unchecked((int)0x804f00c0)+8*j+(j>=4 ? 16 : 0));
                int One(float x)=>BitConverter.SingleToInt32Bits(x);
                Put(256+0x440,10); Put(256+0x448,50); Put(256+0x450,90);
                Put(256+0x3d8,2); Put(256+0x3dc,1);
                Put(256+0x3f0,One(1)); Put(256+0x408,One(1));
                Put(256+0x424,One(1)); Put(mat+244+24,0x0ff00fef); Put(256+0x118,2);
                bytes[256+0x130]=1; Put(256+0x124,1);
                Put(256+0x6c,8 | 8<<16); Put(256+0xd8,23); Put(256+0xdc,64);
                Put(256+0x390,One(1)); Put(256+0x394,One(1));
                Put(256+0x318,One(.5f));
                bytes[256+0x2ed]=2; bytes[256+0x2f2]=2; bytes[256+0x2f5]=1;
                var sprites=PcConvert.UltraWeather.Particles(bytes,true);
                // The charge emits one sprite every three frames. Advancing
                // the frame by three must not lock all births to blue.
                int palette=0;
                for (int birth=0;birth<99;birth+=3)
                {
                    int seed=birth*7;
                    int choice=PcConvert.UltraWeather.Emitter.PaletteKey(1449,seed);
                    palette|=1<<choice;
                    if (birth>=24 && birth<=75 && choice==2)
                        throw new Exception("Cool core during the gold charge");
                    if (sprites[0].Tint(0,seed,true,1449)!=sprites[0].Tint(.9f,seed,true,1449))
                        throw new Exception("Random tint changed within a particle lifetime");
                }
                if (palette!=7) throw new Exception("Emission interval locked the charge palette");
                if (sprites[0].Mask==null || sprites[1].Mask!=null || sprites[0].Program.Maps.Count!=2 ||
                    sprites[1].Program.Blend!=0x71160000 || sprites[0].Program.Depth!=0xf50 ||
                    sprites[0].Tile(1,0)!=0 || sprites[0].Tile(2,0)!=1 ||
                    sprites[0].Tint(.5f,1,true)!=(0f,1f,0f) || !sprites[0].Program.DualTint ||
                    sprites[0].Tint(.5f)!=(1f,0f,0f) || sprites[0].Tint(.7f)!=(.5f,0f,.5f))
                    throw new Exception("Sprite material, animation or secondary sampler lost");
                // The same material can be driven by opposite palette selectors.
                Put(256+0x120,1); Put(256+0x124,0);
                var swapped=PcConvert.UltraWeather.Particles(bytes,true)[0];
                if (swapped.Tint(.5f,1)!=(0f,1f,0f) || swapped.Tint(.7f,1,true)!=(.5f,0f,.5f))
                    throw new Exception("Emitter palette selectors lost");
                bytes[256+0x130]=0;
                if (PcConvert.UltraWeather.Particles(bytes,true)[0].Tint(.5f,1)!=(1f,0f,0f))
                    throw new Exception("Disabled material used a stale palette selector");
                bytes[256+0x130]=1; Put(256+0x120,0); Put(256+0x124,1);
                // Two cycles in eleven ticks give integer five-tick periods. Keys at 10%, 50%, 90%
                // are ticks 0, 2, 4. With a one-tick period the final key wins immediately.
                {
                    if (PcConvert.UltraWeather.Particles(bytes,true)[0].TintAt(0,int.MaxValue,1)!=(0f,0f,1f))
                        throw new Exception("Permanent emitter key multiplication must use signed 32-bit ticks");
                    Put(256+0x458,2);
                    var cycling=PcConvert.UltraWeather.Particles(bytes,true)[0];
                    if (cycling.TintAt(1,11,1)!=(.5f,0f,0f) ||
                        cycling.TintAt(2,11,1)!=(1f,0f,0f) ||
                        cycling.TintAt(4,11,1)!=(0f,0f,1f) ||
                        cycling.TintAt(5,11,1)!=cycling.TintAt(0,11,1) ||
                        cycling.TintAt(7,11,1)!=cycling.TintAt(2,11,1) ||
                        cycling.TintAt(0,3,1)!=(0f,0f,1f))
                        throw new Exception("Particle palette cycle or integer key timing changed");
                    Put(256+0x120,1); Put(256+0x124,0);
                    var constantCycle=PcConvert.UltraWeather.Particles(bytes,true)[0];
                    if (constantCycle.TintAt(7,11,1,true)!=(1f,0f,0f))
                        throw new Exception("Constant palette did not cycle independently");
                    Put(256+0x120,0); Put(256+0x124,1); Put(256+0x458,0);
                }
                // The emitter's stage mask (record 0x118) names the constant stages the game writes at draw time: stage 0
                // opaque white, the others the particle colour (the Guardian of Alola dust drew black with zero there).
                {
                    Put(256+0x118,3);
                    var dust=PcConvert.UltraWeather.SpriteProgram(bytes,256);
                    if (dust.Stages[0,3]!=-1 || dust.ReadsTint(0) || !dust.ReadsTint(1) || dust.ReadsTint(2) || !dust.DualTint)
                        throw new Exception("Constant stage mask lost");
                    Put(256+0x118,1);
                    dust=PcConvert.UltraWeather.SpriteProgram(bytes,256);
                    if (dust.Stages[0,3]!=-1 || dust.DualTint) throw new Exception("Stage 0 white needs no particle colour");
                    Put(256+0x118,64);
                    try { PcConvert.UltraWeather.SpriteProgram(bytes,256); throw new Exception("Mask past stage 5 accepted"); }
                    catch (InvalidDataException) { }
                    Put(256+0x118,2);
                    string fragment=Lustre.ShaderConvert.ParticleTarget.WaterFragment(new PcConvert.UltraWeather.WaterProgram {
                        ConstantStages=3,Stages={ [0,0]=0x0e430e4e,[0,2]=0x10001,[0,3]=-1,[1,0]=0x0ff00fef,[1,2]=0x10001 } });
                    if (!fragment.Contains("prev.rgb*vec4(uv2,1.0).rgb") || fragment.Split("vec4(uv2").Length!=2)
                        throw new Exception("Constant stage shader reads the wrong register");
                }
                // Opaque MATC omits two register pairs before the depth
                // command. Its final program is exactly 388 bytes long.
                var compact=(byte[])bytes.Clone();
                Array.Copy(bytes,mat+52,compact,mat+36,404-52);
                BitConverter.GetBytes(388).CopyTo(compact,68);
                if (PcConvert.UltraWeather.SpriteProgram(compact,256).Depth!=0xf50)
                    throw new Exception("Lost compact sprite depth");
                BitConverter.GetBytes(387).CopyTo(compact,68);
                try { PcConvert.UltraWeather.SpriteProgram(compact,256); throw new Exception("Short MATC accepted"); }
                catch (InvalidDataException) {}
                Put(256+0x108,1);
                try {
                    PcConvert.UltraWeather.Particles(bytes,true);
                    throw new Exception("Out-of-range sprite material accepted");
                } catch (InvalidDataException) { }
                Put(256+0x108,0);
                Put(256+0x64, 1);
                try { PcConvert.UltraWeather.Particles(bytes); }
                catch (InvalidDataException) { Console.Write("|offset"); }
                Put(256+0x64, 0);
                Put(256+0x60, 63);
                try { PcConvert.UltraWeather.Particles(bytes); }
                catch (InvalidDataException) { Console.Write("|size"); }
                return;
            }
            case "ultra":
            {
                foreach (var compressed in new byte[][]
                {
                    new byte[] { 17,4,0,0,64,42,32,0 },
                    new byte[] { 17,18,0,0,64,42,0,0,0 },
                    new byte[] { 17,18,1,0,64,42,16,0,0,0 },
                    new byte[] { 17,4,0,0,64,42,32,1 },
                    new byte[] { 17,4,0,0,64,42,32 },
                    new byte[] { 17,3,0,0,64,42,32,0 }
                })
                {
                    try
                    {
                        var result = PcConvert.UltraEffects.Expand(compressed);
                        Console.Write((result.Length == 4 ? "" : "|") + result.Count(b => b == 42));
                    }
                    catch (InvalidDataException) { Console.Write("|invalid"); }
                }
                return;
            }
            case "particles":
            {
                // Synthetic section chain with a two-key red ramp, looping every four ticks.
                const int payload = 128;
                var bytes = new byte[payload + 0xac0];
                void Put(int at, int n) => BitConverter.GetBytes(n).CopyTo(bytes, at);
                void Number(int at, float n) => BitConverter.GetBytes(n).CopyTo(bytes, payload + at);
                void Tag(int at, string s) => System.Text.Encoding.ASCII.GetBytes(s).CopyTo(bytes, at);
                Tag(0, "VFXB");
                bytes[10] = 22;
                bytes[22] = 32;
                Tag(32, "ESTA");
                Tag(64, "ESET");
                Tag(96, "EMTR");
                for (int section = 32; section <= 96; section += 32)
                {
                    Put(section + 12, -1);
                    if (section == 96) continue;
                    Put(section + 8, 32);
                    Put(section + 28, 1);
                }
                Put(100, 32+0xac0);
                Put(112, -1);
                Put(116, 32);
                Put(payload + 0x8b8, 12);
                Put(payload + 0x60, 2);
                Put(payload + 0x8d8, 1);
                Put(payload + 0x8e4, 4);
                Number(0x3d0, 8);
                Number(0x3dc, 1);
                Number(0x9c0, 3);
                bytes[payload + 0x99c] = 2;
                Number(0x9a0, 9);
                Number(0x9ac, .75f);
                Number(0x9b4, 4);
                Number(0x9bc, .125f);
                bytes[payload+0x9f9]=2;
                bytes[payload+0xa39]=1;
                Number(0x350,.5f);
                var emitter = new PcConvert.TrinityParticles(bytes).Emitters.Single();
                var gpu = emitter.StaticData;
                var decoded=PcConvert.TrinityParticles.LinearSamples(new byte[]{128,10,255,128},0x02050304);
                if (decoded[0]!=1 || Math.Abs(decoded[1]-.00303527f)>1e-7 ||
                    decoded[2]!=128/255f || Math.Abs(decoded[3]-.2158605f)>1e-6)
                    throw new Exception("Decode sRGB before swizzling, preserving linear alpha");
                if (!PcConvert.TrinityParticles.Swizzle(new byte[]{17,42,0,255},0x03020202)
                        .SequenceEqual(new byte[]{17,17,17,42}))
                    throw new Exception("Particle alpha must follow the texture component mapping");
                // Violet writes the repeat count of option 0xA54 whatever
                // the address mode: mirrored or not, option 0 repeats once.
                if (BitConverter.ToSingle(gpu, 0x300) != 1 || BitConverter.ToSingle(gpu, 0x304) != 1 ||
                    BitConverter.ToSingle(gpu, 0x350) != 1 || BitConverter.ToSingle(gpu, 0x354) != 1 ||
                    BitConverter.ToSingle(gpu, 0x3a4) != 1 || BitConverter.ToSingle(bytes,payload+0x300)!=0)
                    throw new Exception("UV repeat must follow option 0xA54 without changing the bank");
                if (emitter.InitialScale.x != 3 || BitConverter.ToSingle(gpu, 0x3c0) != 0 ||
                    BitConverter.ToSingle(gpu, 0x3d0) != 8 || BitConverter.ToSingle(gpu, 0x440) != .75f ||
                    BitConverter.ToSingle(gpu, 0x4c4) != 4 || BitConverter.ToSingle(gpu, 0x540) != .125f ||
                    BitConverter.ToSingle(bytes, payload + 0x440) != 0)
                    throw new Exception("Particle constant or animated channel was lost");
                var row = new float[25];
                emitter.Sample(6, 2, row);
                Console.Write($"{row[0]}|{row[3]}|{row[4]}");
                try { emitter.Sample(12, 2, row); }
                catch (ArgumentOutOfRangeException) { Console.Write("|end"); }
                try { _ = new PcConvert.TrinityParticles(bytes.Take(bytes.Length - 1).ToArray()); }
                catch (InvalidDataException) { Console.Write("|short"); }
                // A trail is emitted by its parent, never as a second root.
                int child = bytes.Length;
                Array.Resize(ref bytes, child + 32 + 0xac0);
                Buffer.BlockCopy(bytes, 96, bytes, child, 32 + 0xac0);
                Put(96 + 8, child - 96);
                Put(96 + 28, 1);
                bytes[child + 32 + 0x7e4] = 1;
                Put(child + 32 + 0x7f8, 25);
                var trail = new PcConvert.TrinityParticles(bytes).Emitters.Single().Children.Single();
                Console.Write($"|trail={trail.ChildStart(emitter.Life)}");
                if (trail.TrailTint(3)!=(1f,1f,1f)) throw new Exception("Neutral trail multiplier");
                bytes[child + 32 + 0x99c]=3;
                if (trail.TrailTint(3)!=(8f,0f,0f)) throw new Exception("Parent index must wrap in the child palette");
                if (trail.TrailTint(3,1)!=(1f,1f,1f)) throw new Exception("Independent second color multiplier");
                bytes[child+32+0x99d]=3;
                Put(child+32+0x68,1);
                Put(child+32+0x4c0,BitConverter.SingleToInt32Bits(.25f));
                if (trail.TrailTint(3,1)!=(.25f,0f,0f)) throw new Exception("Secondary palette offset");
                int curve=bytes.Length;
                Array.Resize(ref bytes,curve+32+44);
                Put(112,curve-96);
                Tag(curve,"EAA0");
                Put(curve+4,32+44);
                Put(curve+12,-1);
                Put(curve+20,32);
                bytes[curve+32]=1;
                Put(curve+36,2);
                Number(curve+56-payload,2);
                Number(curve+60-payload,1);
                Number(curve+72-payload,6);
                bytes[payload+0x8a8]=1;
                var shell=new PcConvert.TrinityParticles(bytes).Emitters.Single();
                if (!shell.InfiniteLife || shell.Multiplier(0,1).a!=0 ||
                    shell.Multiplier(0,4).a!=.5f || shell.Multiplier(0,100).a!=1)
                    throw new Exception("Persistent shell must follow emitter opacity until stop");
                Put(curve+36,3);
                try { _=new PcConvert.TrinityParticles(bytes); throw new Exception("Truncated curve accepted"); }
                catch (InvalidDataException) { }
                Put(curve+36,2);
                // CSDP includes the section header in its length. A following
                // record must never bleed into the shader parameter buffer.
                Tag(curve,"CSDP");
                foreach (int constants in new[]{80,128,160,192,200})
                {
                    int nextHeader=curve+32+constants;
                    Array.Resize(ref bytes,nextHeader+32);
                    Put(curve+4,32+constants);
                    Put(curve+12,32+constants);
                    bytes[nextHeader-1]=0x5a;
                    Tag(nextHeader,"TEST");
                    Put(nextHeader+4,32);
                    Put(nextHeader+12,-1);
                    var block=new PcConvert.TrinityParticles(bytes).Emitters.Single().Custom;
                    if (block.Length!=constants || block[^1]!=0x5a)
                        throw new Exception("Custom shader block leaked or lost material parameters");
                }
                Put(curve+4,32+204);
                try { _=new PcConvert.TrinityParticles(bytes); throw new Exception("Overlapping attribute accepted"); }
                catch (InvalidDataException) {}
                Put(curve+4,32+200);
                Put(44, 0);
                try { _ = new PcConvert.TrinityParticles(bytes); }
                catch (InvalidDataException) { Console.Write("|cycle"); }
                return;
            }
            case "motion":
            {
                var src=new PcConvert.TrinityModel();
                var dst=new PcConvert.TrinityModel();
                var donor=new PcConvert.TrinityMotion(1);
                foreach (var (from,to,x) in new[]{("left_arm_02","LForeArm",1),("LLeg","LLeg",2),("LLeg2","LLeg2",3)})
                {
                    src.Bones.Add(new PcConvert.TrinityModel.Bone { Name=from,Translation=new[]{10d,0,0},Rotation=new[]{0d,0,0,1} });
                    dst.Bones.Add(new PcConvert.TrinityModel.Bone { Name=to,Translation=new[]{15d,0,0},Rotation=new[]{0d,0,1,0} });
                    donor.Bones.Add(from,new PcConvert.TrinityMotion.Track[]{null,new(new[]{0f,0,0,1},4),new(new[]{(float)x,0,0},3)});
                }
                donor.Retarget(src,dst,.01f);
                var sample=new float[4];
                int expected=105;
                foreach (var bone in dst.Bones)
                {
                    var channels=donor.Bones[bone.Name];
                    channels[1].Sample(0,sample);
                    if (sample[2]!=1) throw new Exception("Lost rest rotation");
                    channels[2].Sample(0,sample);
                    if (Math.Abs(sample[0]-expected)>.001f) throw new Exception("Retarget changed the wrong joint or units");
                    expected+=100;
                }
                {
                    // Same bind pose, but the target's unskinned middle bone
                    // carries a 90 degree live rest. The skinned end bone must
                    // still deform exactly as in the source.
                    static System.Numerics.Quaternion Axis(float x,float y,float z,float degrees)=>
                        System.Numerics.Quaternion.CreateFromAxisAngle(new System.Numerics.Vector3(x,y,z),degrees*MathF.PI/180);
                    static double[] D(System.Numerics.Quaternion q)=>new double[]{q.X,q.Y,q.Z,q.W};
                    var up=Axis(0,0,1,90);
                    var side=Axis(0,1,0,90);
                    var chainSource=new PcConvert.TrinityModel();
                    var chainTarget=new PcConvert.TrinityModel();
                    string[] names={"Waist","Spine1","Head"};
                    var sourceRests=new[]{up,System.Numerics.Quaternion.Identity,System.Numerics.Quaternion.Identity};
                    var targetRests=new[]{up,side,System.Numerics.Quaternion.Inverse(side)};
                    var keys0=new[]{Axis(1,0,0,-90)*up,Axis(1,0,0,30),Axis(0,1,0,20)};
                    var chain=new PcConvert.TrinityMotion(1);
                    for (int i=0;i<3;i++)
                    {
                        chainSource.Bones.Add(new PcConvert.TrinityModel.Bone{Name=names[i],Parent=i-1,Translation=new[]{i*30d,0,0},Rotation=D(sourceRests[i])});
                        chainTarget.Bones.Add(new PcConvert.TrinityModel.Bone{Name=names[i],Parent=i-1,Translation=new[]{i*30d,0,0},Rotation=D(targetRests[i])});
                        var k=keys0[i];
                        chain.Bones.Add(names[i],new PcConvert.TrinityMotion.Track[]{null,new(new[]{k.X,k.Y,k.Z,k.W},4),null});
                    }
                    chain.Retarget(chainSource,chainTarget,1,null,true);
                    var world=System.Numerics.Quaternion.Identity;
                    for (int i=0;i<3;i++)
                    {
                        chain.Bones[names[i]][1].Sample(0,sample);
                        world*=new System.Numerics.Quaternion(sample[0],sample[1],sample[2],sample[3]);
                    }
                    var wanted=keys0[0]*keys0[1]*keys0[2];
                    if (MathF.Abs(System.Numerics.Quaternion.Dot(System.Numerics.Quaternion.Normalize(world),wanted))<.9999f)
                        throw new Exception("World-rest retarget must keep a skinned bone's deformation across live-pose rests");
                }
                var keys = new float[] { 4,0,0, 6,0,0, 8,0,0, 12,0,0 };
                var bytes = new byte[keys.Length * 4];
                Buffer.BlockCopy(keys, 0, bytes, 0, bytes.Length);
                var track = new PcConvert.TrinityMotion.Track(bytes, new[] { 0, 3, 3, 7 }, false);
                var xyz = new float[3];
                Console.Write(string.Join("|", new[] { -1, 3, 5, 20 }.Select(frame =>
                {
                    track.Sample(frame, xyz);
                    return (int)xyz[0];
                })));
                return;
            }
            case "color-table":
            {
                // The file the player ships: every record is read, and each number is the double its text names.
                byte[] file = File.ReadAllBytes(Path.Combine(Environment.GetEnvironmentVariable("COLOUR_FITS"), PcConvert.TrinityColorFits.FileName));
                int forms = 0, materials = 0;
                foreach (string line in System.Text.Encoding.ASCII.GetString(file).Split('\n'))
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    var c = line.Split('\t');
                    if (c.Length != 7) throw new Exception("A colour fit has seven columns");
                    bool shiny = c[1] == "shiny", own = c[2] != "*";
                    if (c[4] == "-") forms++; else materials++;
                    if (!own && shiny) { c[2] = "1011"; c[3] = "0"; }
                    int species = c[2] == "*" ? 30000 : int.Parse(c[2]), form = c[3] == "*" ? 0 : int.Parse(c[3]);
                    var fit = c[4] == "-" ? shiny ? PcConvert.TrinityColorFits.Shiny(c[0],species,form) : PcConvert.TrinityColorFits.Select(c[0],species,form)
                        : PcConvert.TrinityColorFits.Parts(c[0],species,form,shiny).Where(p => p.material == c[4]).Select(p => (p.matrix,p.residuals)).Single();
                    if (!fit.matrix.SequenceEqual(c[5].Split(' ').Select(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture))) ||
                        c[6] != (fit.residuals == null ? "-" : string.Join(" ", fit.residuals)))
                        throw new Exception("Colour fit misread: " + string.Join(" ", c.Take(5)));
                    // a game's 17 cubed grid, or a form's width and anchors of six numbers (TrinityHomeGrade.Correct)
                    if (fit.residuals != null && (own ? fit.residuals.Length % 6 != 1 || fit.residuals[0] <= 0 : !shiny && fit.residuals.Length != 17*17*17*3))
                        throw new Exception("Colour fit with a wrong number of residuals: " + string.Join(" ", c.Take(5)));
                }
                if (PcConvert.TrinityColorFits.Count(file) != (forms, materials)) throw new Exception("Colour fits read twice or not at all");
                const string good = "za\tnormal\t1\t0\t-\t1 0 0 0 0 1 0 0 0 0 1 -0.25\t-";
                foreach (string bad in new[] { good+"\n"+good, good.Replace("\t-\t1 0","\t-\t1"), good.Replace("normal","rare"), good.Replace("-0.25","x"), good+" 5", good.Replace("\t1\t0","\t1") })
                    try { PcConvert.TrinityColorFits.Count(System.Text.Encoding.ASCII.GetBytes(bad)); throw new Exception("A damaged colour table was read"); }
                    catch (InvalidDataException) { }
                if (PcConvert.TrinityColorFits.Count(System.Text.Encoding.ASCII.GetBytes("# x\r\n"+good+"\r\n")) != (1,0)) throw new Exception("Windows line ends in the colour table");
                Console.Write("ok");
                return;
            }
            case "color-sources":
                foreach (var source in new[] { ("sv",194,0), ("sv",194,1), ("sv",194,99), ("usum",658,2), ("za",384,1) })
                {
                    var fit = PcConvert.TrinityColorFits.Select(source.Item1,source.Item2,source.Item3);
                    int rgb = PcConvert.TrinityHomeGrade.Correct(73,161,193,fit);
                    Console.Write($"{rgb&255},{(rgb>>8)&255},{rgb>>16}|");
                }
                return;
            case "retail-color":
            {
                // Shiny fits use the shiny surface only. A form HOME has no shiny of (Mega Floette) must not fall back to another.
                var bulb = PcConvert.TrinityColorFits.Shiny("za",1,0);
                if (bulb.matrix == null || PcConvert.TrinityHomeGrade.Correct(73,161,193,bulb) != (116 | 155<<8 | 219<<16) ||
                    PcConvert.TrinityColorFits.Shiny("za",670,6).matrix != null)
                    throw new Exception("Incorrect imported shiny colour fit or fallback");
                var rare = PcConvert.TrinityColorFits.Shiny("za",658,0);
                if (PcConvert.TrinityHomeGrade.Correct(73,161,193,rare) != (109 | 207<<8 | 221<<16) ||
                    PcConvert.TrinityColorFits.Shiny("za",658,2).matrix != null)
                    throw new Exception("Shiny fits must stay specific to the source and form");
                // Anchors shift the colours near them and leave the rest to the matrix.
                var bent = (new double[]{1,0,0,0, 0,1,0,0, 0,0,1,0},new short[]{70, 200,40,40,-300,200,0, 40,60,200,0,0,-150});
                if (PcConvert.TrinityHomeGrade.Correct(200,40,40,bent) != (127 | 89<<8 | 40<<16) ||
                    PcConvert.TrinityHomeGrade.Correct(40,60,200,bent) != (40 | 60<<8 | 164<<16) ||
                    PcConvert.TrinityHomeGrade.Correct(30,250,30,bent) != (30 | 250<<8 | 30<<16))
                    throw new Exception("Incorrect palette anchors");
                var source = PcConvert.TrinityHomeGrade.CommonModel(@"Pokemon Database\pokemons\common\pm0025_00_01");
                if (source != (25,0,true) || PcConvert.TrinityHomeGrade.CommonModel("pokemons/statue/pm0025_00_00") != null ||
                    PcConvert.TrinityHomeGrade.CommonModel("pokemons/common/pm0025_00") != null ||
                    !PcConvert.TrinityHomeGrade.IsAlbedo("Body_col_rare") || PcConvert.TrinityHomeGrade.IsAlbedo("Body_amb"))
                    throw new Exception("Incorrect colour bundle selection");
                var maps = new System.Collections.Generic.Dictionary<string,PcConvert.TrinityTexture> {
                    ["Eye_col_rare"] = new PcConvert.TrinityTexture(2,1,new byte[] {73,161,193,123,255,255,255,99}),
                    ["Body_col_rare"] = new PcConvert.TrinityTexture(1,1,new byte[] {73,161,193,255})
                };
                PcConvert.TrinityHomeGrade.ApplyCommon(source.Value,maps);
                if (!maps["Body_col_rare"].Pixels.SequenceEqual(new byte[]{73,161,193,255}))
                    throw new Exception("Standard fit leaked into shiny palette");
                // Mega Banette's zip has its own fit: the same grey ends up in two colours. Plain black stays black.
                var doll = new PcConvert.TrinityModel();
                var cloth = new System.Collections.Generic.Dictionary<string,PcConvert.TrinityTexture>();
                foreach (string name in new[]{"body_a","body_b_02","sheet"})
                {
                    doll.Parts.Add(new PcConvert.TrinityModel.Part { Shape=name, Material=name });
                    cloth[name] = new PcConvert.TrinityTexture(1,1,name=="sheet" ? new byte[]{0,0,0,255} : new byte[]{90,90,100,255});
                }
                PcConvert.TrinityHomeGrade.Apply(doll,cloth,("za",354,1));
                if (cloth["body_a"].Pixels.SequenceEqual(cloth["body_b_02"].Pixels) || cloth["sheet"].Pixels[0] != 0 ||
                    PcConvert.TrinityColorFits.Parts("za",354,0,false).Length != 0)
                    throw new Exception("Material fits must serve their own material only");
                // Tepig's black eyeballs keep their colour, Gimmighoul's coin eyes take the body's grade.
                foreach (var (piglet,graded) in new[]{(498,false),(999,true)})
                {
                    var head = new PcConvert.TrinityModel();
                    head.Parts.Add(new PcConvert.TrinityModel.Part { Shape="body", Material="body_a" });
                    head.Parts.Add(new PcConvert.TrinityModel.Part { Shape="eye", Material="l_eye" });
                    byte[] paint={150,110,60,255};
                    var skin = new System.Collections.Generic.Dictionary<string,PcConvert.TrinityTexture> {
                        ["body_a"]=new PcConvert.TrinityTexture(1,1,(byte[])paint.Clone()),
                        ["l_eye"]=new PcConvert.TrinityTexture(1,1,(byte[])paint.Clone()) };
                    PcConvert.TrinityHomeGrade.Apply(head,skin,("za",piglet,0));
                    if (skin["body_a"].Pixels.SequenceEqual(paint) || skin["l_eye"].Pixels.SequenceEqual(paint) == graded)
                        throw new Exception("Eyeballs of species "+piglet);
                }
                // Nosepass' shiny eye panel has a fit of its own, named by the end of the texture's name.
                var stone = new System.Collections.Generic.Dictionary<string,PcConvert.TrinityTexture> {
                    ["pm0299_00_00_Body_col_rare"] = new PcConvert.TrinityTexture(1,1,new byte[] {180,60,60,255}),
                    ["pm0299_00_00_Eye_col_rare"] = new PcConvert.TrinityTexture(1,1,new byte[] {180,60,60,255}) };
                PcConvert.TrinityHomeGrade.ApplyCommon((299,0,true),stone);
                if (!stone["pm0299_00_00_Eye_col_rare"].Pixels.SequenceEqual(new byte[]{155,98,47,255}))
                    throw new Exception("Eye panel fit");
                // Luminescent's packed bundles hold both variants, each takes its own fit.
                if (PcConvert.TrinityHomeGrade.PackedModel("pokemons/common/pm0025_00") != (25,0) ||
                    PcConvert.TrinityHomeGrade.PackedModel("pokemons/common/pm0025_00_01") != null ||
                    PcConvert.TrinityHomeGrade.PackedModel("pokemons/battle/pm0025_00") != null)
                    throw new Exception("Packed colour bundle selection");
                var both = new System.Collections.Generic.Dictionary<string,PcConvert.TrinityTexture> {
                    ["pm0025_00_00_BodyA_col"] = new PcConvert.TrinityTexture(1,1,new byte[] {73,161,193,255}),
                    ["pm0025_00_00_BodyA_col_rare"] = new PcConvert.TrinityTexture(1,1,new byte[] {73,161,193,255}) };
                PcConvert.TrinityHomeGrade.ApplyPacked((25,0),both);
                if (both["pm0025_00_00_BodyA_col"].Pixels.SequenceEqual(both["pm0025_00_00_BodyA_col_rare"].Pixels) ||
                    !both["pm0025_00_00_BodyA_col_rare"].Pixels.SequenceEqual(new byte[]{73,161,193,255}))
                    throw new Exception("Packed variants must not share a fit");
                PcConvert.TrinityHomeGrade.ApplyCommon((25,0,false),maps);
                Console.Write(string.Join(",",maps["Body_col_rare"].Pixels.Concat(maps["Eye_col_rare"].Pixels)));
                return;
            }
            case "color-fit":
            {
                var model = new PcConvert.TrinityModel();
                model.Parts.Add(new PcConvert.TrinityModel.Part { Shape="torso", Material="skin" });
                model.Parts.Add(new PcConvert.TrinityModel.Part { Shape="eye", Material="face" });
                var maps = new System.Collections.Generic.Dictionary<string,PcConvert.TrinityTexture> {
                    ["skin"] = new PcConvert.TrinityTexture(1,1,new byte[] { 73,161,193,255 }),
                    ["face"] = new PcConvert.TrinityTexture(2,1,new byte[] { 73,161,193,123, 255,255,255,99 })
                };
                PcConvert.TrinityHomeGrade.Apply(model,maps);
                Console.Write(string.Join(",",maps["skin"].Pixels.Concat(maps["face"].Pixels)));
                return;
            }
            case "probe":
            {
                var bytes = new byte[512*7];
                void Put(int offset, int value) => BitConverter.GetBytes(value).CopyTo(bytes, offset);
                Put(0,0x49545242);
                Put(22,8);
                Put(28,0x1f05);
                Put(36,128);
                Put(40,128);
                Put(48,6);
                Put(80,512*6);
                Put(112,128);
                Put(160,512);
                for (int face = 0; face < 6; face++)
                    for (int block = 0; block < 4; block++)
                        bytes[512*(face+1)+16*block] = (byte)(4*face+block);
                var probe = PcConvert.TrinityTexture.MetalProbe(bytes);
                Console.Write(string.Join(",",probe.Where((_,i) => i % 16 == 0)));
                try { PcConvert.TrinityTexture.MetalProbe(bytes.Take(bytes.Length-1).ToArray()); }
                catch (InvalidDataException) { Console.Write("|truncated"); }
                return;
            }
            case "surface":
            {
                var bytes = new byte[88];
                void Put(int offset, int value) => BitConverter.GetBytes(value).CopyTo(bytes, offset);
                Put(0, 0x49545242);
                Put(0x1c, 0x1a06);
                Put(0x24, 4);
                Put(0x28, 4);
                Put(56, 0x44545242);
                Put(72, 65535); // Uniform white DXT1 block.
                var image = new PcConvert.TrinityTexture(bytes);
                var surface = new PcConvert.TrinityModel.Surface();
                surface.Maps["BaseColorMap"] = ("white", default, default);
                surface.Colors["BaseColor"] = new[] { 1d, 0d, 0d, 1d };
                var tinted = PcConvert.TrinityTexture.Bake(surface, _ => image);
                Console.Write(string.Join("|", tinted.Pixels.Take(4)));
                try { _ = new PcConvert.TrinityTexture(bytes.Take(79).ToArray()); }
                catch (InvalidDataException) { Console.Write("|truncated"); }
                return;
            }
            case "trinity":
                // Vtable after the object, a missing field and a vector extending past EOF.
                var table = new PcConvert.TrinityTable(new byte[] {
                    4,0,0,0, 244,255,255,255, 210,4,0,0, 12,0,0,0,
                    8,0,12,0, 4,0,8,0, 1,0,0,0 });
                Console.Write($"{table.U16(0)}|{table.U16(2)}|");
                try { table.Count(1); }
                catch (InvalidDataException) { Console.Write("truncated"); }
                return;
            case "lookup": Console.Write(Value()); break;
            case "picker":
                var request = PcFilePicker.PickSave("authored");
                Console.Write(request.Done + "|" + (request.Path ?? "CANCEL") + "|" + request.Tool + "|" + request.Problem);
                break;
            case "gc":
                PcPrepareGc.Begin(2);
                try
                {
                    Console.Write(PcPrepareGc.Describe + "|" + UnityEngine.Scripting.GarbageCollector.GCMode + "|" +
                                  UnityEngine.Scripting.GarbageCollector.incrementalTimeSliceNanoseconds);
                }
                finally { PcPrepareGc.End(); }
                Console.Write("|restored:" + (UnityEngine.Scripting.GarbageCollector.GCMode == UnityEngine.Scripting.GarbageCollector.Mode.Enabled &&
                                             UnityEngine.Scripting.GarbageCollector.incrementalTimeSliceNanoseconds == 123));
                break;
            case "android": case "desktop":
                UnityEngine.Application.platform = args[0] == "android" ? UnityEngine.RuntimePlatform.Android : UnityEngine.RuntimePlatform.LinuxPlayer;
                UnityEngine.Application.persistentDataPath = args[1];
                Console.Write(PcArgs.Get("--data") + "|" + Value() + "|sets:" + PcArgs.All("--set").Count +
                              "|foreign:" + (Environment.GetEnvironmentVariable("AUTHORED_FOREIGN_OPTION") ?? "UNSET"));
                break;
            default: throw new Exception("Unknown fixture mode");
        }
    }
}

namespace UnityEngine
{
    public struct Vector4 { public float x,y,z,w; }
    public struct Color { public float r,g,b,a; }
    public struct Vector3 { public float x,y,z; }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene { public string name; }
    public static class SceneManager
    {
        public static event Action<Scene,Scene> activeSceneChanged;
        public static event Action<Scene> sceneUnloaded;
        public static void Change() => activeSceneChanged(default,default);
        public static void Unload(string name) => sceneUnloaded(new Scene { name=name });
    }
}
namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        internal static void CheckScratch()
        {
            long Payload() => (scratchRows?.Length ?? 0)*16L + (scratchPoints?.Length ?? 0)*12L +
                (scratchColors?.Length ?? 0)*16L + (scratchIndices?.Length ?? 0)*4L +
                (scratchHalves?.Length ?? 0)*2L + (scratchBytes?.Length ?? 0);
            Scratch(ref scratchRows,KeepBytes/16,KeepBytes/16);
            Scratch(ref scratchPoints,KeepBytes/12,KeepBytes/12);
            Scratch(ref scratchColors,KeepBytes/16,KeepBytes/16);
            Scratch(ref scratchIndices,KeepBytes/4,KeepBytes/4);
            Scratch(ref scratchHalves,KeepBytes/2,KeepBytes/2);
            var kept=Scratch(ref scratchBytes,KeepBytes,KeepBytes);
            UnityEngine.SceneManagement.SceneManager.Unload("Unrelated");
            if (Scratch(ref scratchBytes,1,KeepBytes)!=kept || Scratch(ref scratchBytes,KeepBytes+1,KeepBytes)==kept ||
                scratchBytes!=kept) throw new Exception("Battle reuse or oversize bypass failed");
            Console.Write(Payload()+"->");
            UnityEngine.SceneManagement.SceneManager.Change();
            Console.Write(Payload());
            Scratch(ref scratchBytes,32,KeepBytes);
            UnityEngine.SceneManagement.SceneManager.Unload("Battle");
            if (Payload()!=0) throw new Exception("Battle unload retained buffers");
            Scratch(ref scratchRows,32,KeepBytes/16);
            UnityEngine.Application.LowMemory();
            if (Payload()!=0) throw new Exception("Low memory retained buffers");
        }
    }
}
