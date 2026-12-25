// The measured size of imported battle models and the PokemonInfo columns that follow it (TrueSize), on a made-up two-bone body.
using System;
using System.Collections.Generic;
using System.Linq;
using PcConvert;
using Row = System.Collections.Generic.Dictionary<string, object>;

static class TrueSizeChecks
{
    static void Expect(bool ok,string what) { if (!ok) throw new Exception("True size: "+what); }
    static bool Near(float a,float b) => Math.Abs(a-b)<1e-4f;

    static TrinityModel.Bone Bone(string name,int parent,double y,double scale=1) => new() {
        Name=name, Parent=parent, Translation=new[]{0,y,0}, Rotation=new[]{0d,0,0,1}, Scale=new[]{scale,scale,scale} };

    // A box of the given corners in centimetres, bound to one bone.
    static TrinityModel.Part Box(string shape,int bone,float width,float low,float high,float depth)
    {
        var at=new List<float>();
        for (int i=0;i<8;i++) at.AddRange(new[]{(i&1)==0 ? -width/2 : width/2,(i&2)==0 ? low : high,(i&4)==0 ? -depth/2 : depth/2});
        return new TrinityModel.Part { Shape=shape, Material="m", Position=at.ToArray(), Indices=Enumerable.Range(0,8).Append(0).ToArray(),
            Joints=Enumerable.Range(0,32).Select(i=>i%4==0 ? bone : 0).ToArray(), Weights=Enumerable.Range(0,32).Select(i=>i%4==0 ? 1f : 0).ToArray() };
    }

    static Row Entry(int species,int form,float compare=1,int sex=0) => new() { ["UniqueID"]=species*10000+form*100+sex*10, ["MonsNo"]=species, ["FormNo"]=form, ["Sex"]=sex,
        ["BattleScale"]=1f, ["BattleAjustHeight"]=175, ["BodySize"]=0f, ["ContestSize"]=1, ["CompareScale"]=compare };

    internal static void Run()
    {
        var model=new TrinityModel();
        model.Bones.Add(Bone("root",-1,0));
        model.Bones.Add(Bone("body",0,100));
        model.Parts.Add(Box("body_shape",1,80,0,200,300));
        model.Parts.Add(Box("fire_shape",1,900,0,900,900));
        var idle=new TrinityMotion(1);
        idle.Visibility["fire_shape"]=new byte[]{0};
        var size=TrueSize.Measure(model,idle,1);
        Expect(Near(size.Width,.8f) && Near(size.Height,2) && Near(size.Depth,3) && Near(size.Length,3) && Near(size.Low,0),"centimetres, or a hidden part");
        // The same lift of half a metre in the units of both motion formats.
        foreach (float unit in new[]{1f,.01f})
        {
            idle.Bones["body"]=new TrinityMotion.Track[]{null,null,new(new[]{0,1.5f/unit,0},3)};
            size=TrueSize.Measure(model,idle,unit);
            Expect(Near(size.Height,2) && Near(size.Low,.5f),"motion unit "+unit);
        }
        // A scaled parent moves its child without resizing it; the bone's own scale resizes it.
        idle.Bones.Clear();
        idle.Bones["root"]=new TrinityMotion.Track[]{new(new[]{2f,2,2},3),null,null};
        size=TrueSize.Measure(model,idle,1);
        Expect(Near(size.Height,2) && Near(size.Low,1),"parent scale");
        idle.Bones["body"]=new TrinityMotion.Track[]{new(new[]{.5f,.5f,.5f},3),null,null};
        Expect(Near(TrueSize.Measure(model,idle,1).Height,1),"own scale");

        // Luminescent's own rows: Pikachu, Ivysaur, Lucario, Garchomp, Arceus, Lugia, Wailord.
        foreach (var (height,value) in new[]{(.46f,75),(.9f,100),(1.26f,125),(1.95f,150),(2.6f,175),(3.33f,250),(5.68f,275),(5.91f,275)})
            Expect(TrueSize.AdjustHeight(height)==value,"effect size at "+height);
        Expect(TrueSize.BodySize(.2f)==.3f && TrueSize.BodySize(1)==.6f && TrueSize.BodySize(9)==1.5f,"follower distance");
        Expect(TrueSize.SizeClass(.5f)==1 && TrueSize.SizeClass(1.8f)==2 && TrueSize.SizeClass(3.3f)==3,"size class");

        var large=new TrueSize.Extent(new(-1,0,-1),new(1,3.8f,1));
        var small=new TrueSize.Extent(new(-.1f,0,-.1f),new(.1f,.2f,.1f));
        var long_=new TrueSize.Extent(new(-1,0,-6),new(1,2,6));
        Expect(TrueSize.CompareFactor(large)==.5f && TrueSize.CompareFactor(small)==1 && Near(TrueSize.CompareFactor(long_),.35f),"comparison factor");
        var rows=new List<object>{Entry(900,0),Entry(38,1),Entry(38,2),Entry(6,1),Entry(321,0),Entry(130,0,.585f),Entry(900,0,1,1),Entry(38,1,1,1)};
        ((Row)rows[1])["BattleAjustHeight"]=125;
        var known=new HashSet<int>{9000000,380100,3210000,1300000};
        var factors=new Dictionary<int,float>();
        int count=TrueSize.Fill(new Row{["Catalog"]=rows},new() { [(900,0)]=(large,false), [(900,SexLooks.Female)]=(small,false), [(38,1)]=(small,false), [(38,2)]=(small,false), [(6,1)]=(large,true) },
            known,new() { [3210000]=.262f, [1300000]=.585f },factors);
        object At(int row,string key) => ((Row)rows[row])[key];
        Expect(count==5 && (int)At(0,"BattleAjustHeight")==250 && (float)At(0,"BodySize")==1.1f && (int)At(0,"ContestSize")==3,"a species Luminescent only lists");
        Expect((int)At(1,"BattleAjustHeight")==125 && (int)At(2,"BattleAjustHeight")==75,"finished rows stay, new forms are filled");
        Expect((int)At(3,"BattleAjustHeight")==250 && (float)At(3,"CompareScale")==1 && !factors.ContainsKey(60100),"a Mega form");
        Expect((float)At(0,"CompareScale")==.5f && factors[9000000]==.5f && factors[380100]==1,"both sides of the comparison");
        Expect((int)At(6,"BattleAjustHeight")==75 && factors[9000010]==1 && (int)At(7,"BattleAjustHeight")==75,"a female of her own size, and one of the male's");
        Expect((float)At(4,"CompareScale")==.262f && (float)At(5,"CompareScale")==.585f,"the comparison of Luminescent's own large Pokemon");
        Expect(rows.Cast<Row>().All(r=>(float)r["BattleScale"]==1),"no drawn scale changes");
        var player=new List<object>{new Row{["UniqueID"]=9010000,["PlayerScaleFactor"]=1f,["PlayerOffset"]="side"},new Row{["UniqueID"]=9020000,["PlayerScaleFactor"]=1f}};
        player=TrueSize.Compare(player,new() { [9010100]=.6f, [9020000]=.4f, [9990000]=.5f });
        Expect(player.Cast<Row>().Select(r=>((int)r["UniqueID"],(float)r["PlayerScaleFactor"])).SequenceEqual(new[]{(9010000,1f),(9010100,.6f),(9020000,.4f)})
            && (string)((Row)player[1])["PlayerOffset"]=="side","a form without its own comparison row");

        // Luminescent's filler lines of No. 906 to 1010; a form Violet has no line for keeps its own.
        ushort[] Line(string text) => text.Select(c=>(ushort)c).ToArray();
        Row Label(string name,int at) => new() { ["labelName"]=name, ["labelIndex"]=at, ["arrayIndex"]=at, ["tagDataArray"]=new List<object>(),
            ["wordDataArray"]=new List<object>{new Row{["str"]="5'07"}}, ["styleInfo"]=new Row() };
        string Words(Row row) => string.Concat(((List<object>)row["wordDataArray"]).Cast<Row>().Select(w=>(string)w["str"]));
        var labels=new List<object>{Label("ZKN_HEIGHT_977_000",7),Label("ZKN_HEIGHT_978_001",8)};
        int lines=NatDexLabels.Replace(labels,"ZKN_HEIGHT",true,new() { [(977,0)]=Line("39'04") },new[]{(977,0),(978,1),(979,0)},1);
        Expect(lines==1 && Words((Row)labels[0])=="39'04" && Words((Row)labels[1])=="5'07" && (int)((Row)labels[0])["labelIndex"]==7,"Pokedex heights");
    }

    static bool Vector3Near(System.Numerics.Vector3 a,System.Numerics.Vector3 b) => (a-b).Length()<1e-4f;

    // The step back of the battle camera: a view from 4 m behind a battler, along +Z, on a 16:9 picture.
    internal static void Camera()
    {
        static System.Numerics.Vector3 V(float x,float y,float z)=>new(x,y,z);
        static System.Numerics.Vector3[] Body(float wide,float high,float deep,float x=0,float z=4) =>
            Enumerable.Range(0,8).Select(i=>V(x+((i&1)==0 ? -wide/2 : wide/2),(i&2)==0 ? 0 : high,z+((i&4)==0 ? -deep/2 : deep/2))).ToArray();
        float slope=MathF.Tan(MathF.PI/180*18);
        var floor=new LargeFraming.Stage(V(0,0,8),4);
        LargeFraming.Lens View(float pitch=0) => new(V(0,1.2f,0),V(1,0,0),V(0,MathF.Cos(pitch),-MathF.Sin(pitch)),V(0,MathF.Sin(pitch),MathF.Cos(pitch)),slope,16f/9,.1f);
        float Pull(float share,params System.Numerics.Vector3[][] bodies) => LargeFraming.Pull(bodies,View(),share,floor);
        Expect(!LargeFraming.Large(1.95f,3.2f) && LargeFraming.Large(3.1f,4.3f) && LargeFraming.Large(1.5f,11.7f),"which battlers are large");
        Expect(Pull(LargeFraming.Field)==0 && Pull(LargeFraming.Field,Body(1,1,1,0,-6))==0 && Pull(LargeFraming.Field,Body(2,3,2,0,30))==0,
            "nothing, a body behind the eye or a whole one keeps the shot");
        Expect(Pull(LargeFraming.Field,Body(4,4,14,0,-5))==0 && Pull(LargeFraming.Field,Body(4,4,14,0,-.5f))>4,"a body that reaches past the eye");
        float one=Pull(LargeFraming.Field,Body(5,4.7f,9.7f)),move=Pull(LargeFraming.Move,Body(5,4.7f,9.7f)),two=Pull(LargeFraming.Field,Body(5,4.7f,9.7f),Body(13,10.7f,22,0,14));
        Expect(one>4 && one<=LargeFraming.Furthest && move>0 && move<one && two>10,"step back "+one+" / "+move+" / "+two);
        var near=LargeFraming.Step(View(),4,floor,out _);
        var wide=LargeFraming.Step(View(),one,floor,out var turn);
        Expect(near.Eye==V(0,1.2f,-4) && near.Slope==slope && wide.Eye.Z>=8-LargeFraming.Room-.01f && wide.Slope>slope && wide.Slope<=LargeFraming.Widest
            && turn.IsIdentity && LargeFraming.Crowd(Body(5,4.7f,9.7f),wide)<=LargeFraming.Field,"walk first, then widen: "+wide.Eye+" "+wide.Slope);
        // Looking up, the eye stays above the floor and turns to what it looked at.
        var up=LargeFraming.Step(View(.5f),5,floor,out _);
        var aim=View(.5f).Eye+View(.5f).Forward*4;
        Expect(up.Eye.Y==.35f && Vector3Near(System.Numerics.Vector3.Normalize(aim-up.Eye),up.Forward) && Math.Abs(System.Numerics.Vector3.Dot(up.Forward,up.Up))<1e-4f
            && LargeFraming.Step(View(.5f),0,floor,out _).Eye.Y==1.2f,"above the floor");
        // A shot that goes on: no jump as the camera glides past, and an even way back.
        float last=-1;
        for (float side=0;side<6;side+=.1f)
        {
            float pull=Pull(LargeFraming.Field,Body(5,4.7f,9.7f,side));
            Expect(last<0 || Math.Abs(pull-last)<2,"steady at "+side+": "+last+" to "+pull);
            last=pull;
        }
        Expect(LargeFraming.Ease(0,8,1/30f) is >0 and <2 && LargeFraming.Ease(8,0,2)<.02f && LargeFraming.Ease(3,3,.1f)==3,"ease");
        Expect(LargeFraming.Cut(4,0,0,1/30f) && LargeFraming.Cut(0,40,0,1/30f) && !LargeFraming.Cut(.5f,5,1,1/30f) && !LargeFraming.Cut(1.5f,20,0,.1f),"cuts");
        var outline=Enumerable.Repeat(new System.Numerics.Vector3(float.NaN),LargeFraming.Directions.Length).ToArray();
        LargeFraming.Outline(Body(2,3,4).Append(V(0,1,4)),outline);
        Expect(outline.Max(p=>p.Y)==3 && outline.Min(p=>p.X)==-1 && !outline.Contains(V(0,1,4)),"outline");
    }
}
