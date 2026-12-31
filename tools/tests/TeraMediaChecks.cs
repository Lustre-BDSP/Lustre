using System;
using System.Linq;
using System.IO;
using PcConvert;

static class TeraMediaChecks
{
    static void MaskResources()
    {
        // A yawed and pitched bone with a compensating scene socket must
        // register the particle face on the same landmark as the rig.
        var bone=TrinityModel.Rotation(new[]{-Math.PI/2,-Math.PI/2,0d});
        var socket=TeraMedia.SceneSocketRotation(new[]{0d,Math.PI/2,Math.PI/2});
        static System.Numerics.Quaternion RotationOf(double[] q) =>
            new System.Numerics.Quaternion((float)q[0],(float)q[1],(float)q[2],(float)q[3]);
        var landmark=new System.Numerics.Vector3(.3f,.8f,-.5f);
        var aligned=System.Numerics.Vector3.Transform(landmark,RotationOf(bone)*RotationOf(socket));
        if (!(System.Numerics.Vector3.Distance(aligned,landmark)<1e-5f) ||
            !TeraMedia.SceneSocketRotation(new double[3]).SequenceEqual(new[]{0d,0d,0d,1d}))
            throw new Exception("Crystal mask socket rotation must preserve gem registration");
        var pose=RotationOf(TeraMedia.SceneSocketRotation(new[]{.2d,-.8d,.4d}));
        var ordered=System.Numerics.Matrix4x4.CreateRotationZ(.4f)*
            System.Numerics.Matrix4x4.CreateRotationX(.2f)*System.Numerics.Matrix4x4.CreateRotationY(-.8f);
        if (!(System.Numerics.Vector3.Distance(System.Numerics.Vector3.Transform(landmark,pose),
            System.Numerics.Vector3.Transform(landmark,ordered))<1e-5f))
            throw new Exception("Apply the socket's scene axes in Z, X, Y order");

        // A synthetic 8x8 half-float cube has one 512-byte tile per face.
        var file=new byte[128+6*512];
        void Word(int offset,int value)=>BitConverter.GetBytes(value).CopyTo(file,offset);
        Word(0,0x49545242);
        Word(22,1);
        Word(28,0x1505);
        Word(36,8);
        Word(40,8);
        Word(48,6);
        Word(80,6*512);
        Word(88,0x05040302);
        Word(112,120);
        Word(120,128);
        for (int i=0;i<6;i++) Array.Fill(file,(byte)(1+i),128+512*i,512);
        var cube=TrinityTexture.MaskTexture(file,true);
        if (cube.side!=8 || cube.images.Length!=6 ||
            cube.images.Where((face,i)=>face.Length!=512 || face.Any(v=>v!=i+1)).Any())
            throw new Exception("Mask reflection faces changed order");
        Word(120,129);
        try { TrinityTexture.MaskTexture(file,true); throw new Exception("Truncated mask probe accepted"); }
        catch (System.IO.InvalidDataException) { }
        var motion=new TrinityMotion(3,60);
        motion.LayerTranslation[("body_c",3)]=(new float[]{0,2,4},new float[]{1,3,7});
        if (TeraMask.Offset(motion,1.5f)!=(3f,5f) || TeraMask.Offset(motion,2)!=(4f,7f))
            throw new Exception("Mask displacement key interpolation");
    }

    static void OrbCoreSocket()
    {
        // Synthetic SceneObject with a socket string and nested local SRT.
        var data=new byte[96];
        void Int(int offset,int value)=>BitConverter.GetBytes(value).CopyTo(data,offset);
        void Floats(int offset,params float[] values)=>Buffer.BlockCopy(values,0,data,offset,4*values.Length);
        Int(0,20);
        Buffer.BlockCopy(new short[]{14,12,0,4,0,0,8},0,data,4,14);
        Int(20,16); Int(24,20); Int(28,56);
        Buffer.BlockCopy(new short[]{10,40,4,16,28},0,data,32,10);
        Int(44,12);
        Floats(48,.5f,.25f,.125f,0,0,MathF.PI/2,1,2,-3);
        Int(84,4);
        System.Text.Encoding.UTF8.GetBytes("test").CopyTo(data,88);
        var core=new TeraScene.OrbCore(new TrinityTable(data));
        if (core.Socket!="test" || !core.Scale.SequenceEqual(new[]{.5,.25,.125}) ||
            !core.Position.SequenceEqual(new[]{1d,2d,-3d}) || !(Math.Abs(core.Rotation[2]-Math.Sqrt(.5))<1e-5))
            throw new Exception("Tera orb core must follow the scene socket with local scale, rotation and offset");
        if (!TeraMedia.LocatorTranslation(new TrinityTable(data)).SequenceEqual(new[]{1d,2d,-3d}) ||
            TeraMedia.CrownObject(19,true)==TeraMedia.CrownObject(19,false))
            throw new Exception("The Stellar and Terapagos camera locators come from separate scenes");
        Floats(72,float.PositiveInfinity);
        try { TeraMedia.LocatorTranslation(new TrinityTable(data)); throw new Exception("Infinite locator accepted"); }
        catch (InvalidDataException) { }
        Floats(72,1);
        Floats(48,float.NaN);
        try { _=new TeraScene.OrbCore(new TrinityTable(data)); throw new Exception("Invalid core scale accepted"); }
        catch (InvalidDataException) { }
    }

    static void GemMounts()
    {
        // A synthetic row with separate model/effect placements and distinct slots 0 and 18.
        var data=new byte[896];
        void Int(int at,int n)=>BitConverter.GetBytes(n).CopyTo(data,at);
        void Text(int at,int target,string text)
        {
            Int(at,target-at);
            Int(target,text.Length);
            System.Text.Encoding.ASCII.GetBytes(text).CopyTo(data,target+4);
        }
        void Pose(int at,params float[] values)=>Buffer.BlockCopy(values,0,data,at,values.Length*4);
        Int(0,12);
        Buffer.BlockCopy(new short[]{6,8,4},0,data,4,6);
        Int(12,8); Int(16,4); Int(20,1); Int(24,32);
        Buffer.BlockCopy(new short[]{18,608,4,8,36,40,572,576,604},0,data,28,18);
        Int(56,28);
        Text(60,768,"0037_0_07");
        Pose(64,0,0,0,0,0,0,1);
        Text(92,800,"fallback");
        Pose(96,1,2,3,4,5,6,.5f);
        Pose(96+28*18,7,8,9,10,11,12,.25f);
        Int(628,84);
        Pose(632,2,3,4,5,6,7,2);
        Text(660,816,"parts");
        var nodes=new short[21];
        nodes[0]=42; nodes[1]=12; nodes[2]=4; nodes[20]=8;
        Buffer.BlockCopy(nodes,0,data,668,42);
        Int(712,44);
        Text(716,832,"ordinary"); Text(720,848,"stellar");
        var numbers=new System.Collections.Generic.Dictionary<int,int>{{37,405}};
        var row=new TrinityTable(data).Child(0,0);
        row.ReplaceText(0,TeraMedia.NationalGemKey(row.Text(0),numbers));
        if (row.Text(0)!="0405_0_07" || TeraMedia.NationalGemKey("_defult",numbers)!="_defult")
            throw new Exception("Gem key conversion must retain sex, form, and the default row");
        // (a table can name Pokemon this copy of the game lacks: two of them must not end as one row)
        if (TeraMedia.NationalGemKey("1011_0_00",numbers)!="B011_0_00" || TeraMedia.NationalGemKey("0011_0_00",numbers)!="A011_0_00")
            throw new Exception("A placement key without its Pokemon must stay distinct and match none");
        var (ordinary,parts)=TeraMedia.GemPlacement(data,405,1,7,0);
        var (stellar,_)=TeraMedia.GemPlacement(TeraMedia.IndexGems(data),405,0,7,19);
        if (ordinary.Node!="ordinary" || ordinary.Scale!=.5f || stellar.Node!="stellar" || stellar.Scale!=.25f ||
            !stellar.Position.SequenceEqual(new float[]{7,8,9}) || !stellar.Rotation.SequenceEqual(new float[]{10,11,12}) ||
            parts.Node!="parts" || parts.Scale!=2 || !parts.Position.SequenceEqual(new float[]{2,3,4}) ||
            Enumerable.Range(0,18).Any(t=>TeraMedia.GemSlot(t)!=t))
            throw new Exception("Gem model and effect mounts must be selected independently by form and Tera type");
        var missing=new System.Collections.Generic.Dictionary<string,TrinityTable>{{"_defult",row}};
        if (TeraMedia.GemPlacement(missing,711,1,4,19).model.Node!="stellar" ||
            TeraMedia.NativeGemBone(272,0,"feeler_a_02")!=TrinityMotion.Canon("FeelerA2"))
            throw new Exception("A missing species uses the source default and native numbered bones retain their index");
        if (TeraMedia.NativeGemBone(3,0,"center_feeler")!="FeelerA2" ||
            TeraMedia.NativeGemBone(71,0,"feeler_c")!="Feeler2" ||
            TeraMedia.NativeGemBone(102,0,"spine_a")!="WaistA2" ||
            TeraMedia.NativeGemBone(103,0,"head_a")!="Head" ||
            TeraMedia.NativeGemBone(103,1,"head_a")!="heada" ||
            TeraMedia.NativeGemBone(102,0,"head_a")!="heada")
            throw new Exception("Native gem aliases are specific to the matching species, form and original joint");
        Array.Clear(data,38,4);
        if (TeraMedia.GemPlacement(data,405,0,7,0).model.Node!="fallback")
            throw new Exception("Missing individual gem settings must fall back to the model settings");
        try { row.ReplaceText(0,"bad"); throw new Exception("Invalid gem key width accepted"); }
        catch (InvalidDataException) { }
    }

    static void ColorLut()
    {
        // Synthetic light. The first two channels exercise Violet's strict
        // comparisons at and just outside its float overshoot boundaries.
        var rows=new System.Collections.Generic.Dictionary<string,double[]>();
        foreach (string band in new[]{"Global","Shadow","Midtone","Highlight"})
        foreach (string key in new[]{"Saturation","Contrast","Gamma","Gain","Offset"})
            rows["PfxCg"+key+band]=key=="Offset" ? new double[4] : new double[]{1,1,1,1};
        rows["PfxCgGainGlobal"]=new double[]{1.1f,1.10001f,1,1};
        rows["PfxCgOffsetGlobal"]=new double[]{-.1f,-.10001f,0,0};
        rows["PfxCgGammaGlobal"][2]=.5;
        rows["PfxCgOffsetShadow"][2]=.25;
        rows["PfxCgGainHighlight"][1]=.5;
        var lut=SvColorLut.Build(.125f,.25f,rows);
        if (lut==null || lut.Length!=32*32*32*4 || Array.Exists(lut,x=>!float.IsFinite(x)))
            throw new Exception("Missing or invalid colour volume");
        double Axis(int i)=>.18*(Math.Pow(2,(i/31.0-.386036009)/.0734997839)-.047996);
        void Check(int r,int g,int b,double red,double green,double blue)
        {
            int p=4*(r+32*(g+32*b));
            if (Math.Abs(lut[p]-red)>1e-5 || Math.Abs(lut[p+1]-green)>1e-5 ||
                Math.Abs(lut[p+2]-blue)>1e-5 || lut[p+3]!=1)
                throw new Exception($"Incorrect grading at ({r},{g},{b})");
        }
        Check(0,0,0,-.1,0,.25);
        Check(12,15,17,Axis(12)*1.1-.1,Axis(15),Math.Pow(Axis(17),2));
        Check(18,18,18,Axis(18)*1.1-.1,Axis(18)*.5,Math.Pow(Axis(18),2));
        rows["PfxCgSaturationGlobal"][0]=.75;
        if (SvColorLut.Build(.125f,.25f,rows)!=null)
            throw new Exception("A nonseparable grade must not use the neutral saturation path");
    }

    static void FaintScreen()
    {
        if (TeraFaintActions.TrainerLimit(10,21,0,100)!=31 ||
            TeraFaintActions.TrainerLimit(10,21,6,100)!=36 ||
            TeraFaintActions.TrainerLimit(10,21,6,32)!=32)
            throw new Exception("Await the end clip and optional idle blend only until the authored deadline");
        var visibility=new[]{(3,false),(3,false),(13,true),(14,true)};
        if (!TeraFaintActions.ShowOthers(visibility,2) || TeraFaintActions.ShowOthers(visibility,10) ||
            !TeraFaintActions.ShowOthers(visibility,13) || !TeraFaintActions.ShowOthers(visibility,18))
            throw new Exception("Faint visibility keys must restore on the first release, including skipped ticks");
        var post=new SvScreenPost();
        void Key(string field,int at,float value)=>post.FieldRamp("Pfx"+field,at,at+1,0,null,value);
        Key("RadialBlurPositionX",0,.5f);
        Key("RadialBlurIntensity",0,.25f);
        Key("ChromaticAberrationIntensity",0,1.5f);
        post.FieldRamp("PfxRadialBlurOffset",1,1,0,null,1);
        post.FieldRamp("PfxRadialBlurPositionY",4,14,0,.5f,1);
        Key("RadialBlurEnable",4,1);
        Key("ChromaticAberrationEnable",4,1);
        Key("RadialBlurEnable",14,0);
        Key("ChromaticAberrationEnable",20,0);
        var both=post.Sample(9,default);
        var one=post.Sample(16,default);
        if (!both.Blur || !both.Aberration || both.CentreX!=.5f || both.CentreY!=.25f ||
            both.BlurIntensity!=.25f || both.BlurOffset!=1 || both.AberrationIntensity!=1.5f ||
            one.Blur || !one.Aberration || post.Sample(100,default).Any || post.Sample(2,default).Any)
            throw new Exception("Faint screen channels must release independently on skipped frames and rewind");
    }

    static void FaintLighting()
    {
        var light=new SvFaintLighting(4,8,4,2);
        light.Ramp(SvFaintLighting.Mask,10,20,0,null,1);
        light.Ramp(SvFaintLighting.Ball,10,20,0,null,4);
        light.Ramp("Global",10,20,0,null,1);
        light.Reset(30,40,0);
        if (light.Sample(SvFaintLighting.Mask,35)!=(.625f,.75f) ||
            light.Sample(SvFaintLighting.Ball,25)!=(.5f,.5f) ||
            light.Sample(SvFaintLighting.Shell,25)!=(1f,.5f) ||
            light.Sample(SvFaintLighting.Mask,25)!=(.25f,.5f) ||
            light.Sample(SvFaintLighting.Mask,50)!=(1f,1f) ||
            light.Sample(SvFaintLighting.Mask,-1)!=(1f,1f) ||
            light.Sample(SvFaintLighting.Mask,15)!=(.625f,.75f))
            throw new Exception("Faint lighting must reset on skipped frames without dimming the shell's direct light");
        // a cue on the first tick does not become the reference
        light=new SvFaintLighting(4,8,4,2);
        light.Ramp(SvFaintLighting.Mask,0,1,0,null,2);
        light.Reset(30,31,0);
        if (light.Sample(SvFaintLighting.Mask,10)!=(.5f,1f) || light.Sample(SvFaintLighting.Mask,40)!=(1f,1f))
            throw new Exception("A faint light cue on tick zero changed its own reference");
    }

    static void FieldBloom()
    {
        float Read(string key)=>key switch {
            "PfxBloomEnable"=>1, "PfxBloomIntensity"=>.5f, "PfxBloomThreshold"=>.25f,
            "PfxBloomIntensityMax"=>20, "BlurRadius"=>1.5f, _=>throw new Exception(key)
        };
        if (SvBloom.Controls(Read)!=(true,.5f,.25f,20f,.75f) ||
            SvBloom.Controls(k=>k=="BlurRadius" ? 0:Read(k))!=(true,.5f,.25f,20f,0f) ||
            SvBloom.Controls(k=>k=="PfxBloomEnable" ? 0:Read(k)).enabled ||
            SvBloom.Controls(k=>k=="PfxBloomThreshold" ? 11:Read(k)).threshold!=10)
            throw new Exception("Violet field bloom controls must survive the move and crown paths");
        try {
            SvBloom.Controls(k=>k=="PfxBloomIntensity" ? float.NaN:Read(k));
            throw new Exception("Invalid Violet field bloom intensity accepted");
        } catch (InvalidDataException) { }
    }

    static void FieldOrbit()
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        using var reader=new BinaryReader(stream);
        new NatDexMoveMedia.ZaFieldOrbit(3,6,2,45).Write(writer);
        stream.Position=0;
        var orbit=NatDexMoveMedia.ZaFieldOrbit.Read(reader);
        if (orbit.EyeOffset(0,1)!=(0f,3f,-6f) || orbit.EyeOffset(-1,0)!=(6f,3f,0f) ||
            orbit.LookHeight!=2 || orbit.Fov!=45)
            throw new Exception("Z-A orbit must preserve field yaw and independent eye and look heights");
        void Reject()
        {
            stream.Position=0;
            try { NatDexMoveMedia.ZaFieldOrbit.Read(reader); }
            catch (InvalidDataException) { return; }
            throw new Exception("Invalid field camera data accepted");
        }
        stream.Position=4;
        writer.Write(float.NaN);
        Reject();
        stream.SetLength(12);
        Reject();
    }

    internal static void Run()
    {
        FieldOrbit();
        GalarSignatureChecks.Run();
        GalarGlareChecks.Run();
        ColorLut();
        FaintLighting();
        FieldBloom();
        FaintScreen();
        MaskResources();
        OrbCoreSocket();
        GemMounts();
        var folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            // Moves borrow the crown's grade and radial passes. Regenerate
            // that bundle without dropping otherwise current move shaders.
            string natdex=Path.Combine(folder,"mod","NatDex");
            string crown=Path.Combine(natdex,"Tera"), move=Path.Combine(natdex,"Moves","851");
            foreach (string pack in new[]{crown,move})
            {
                Directory.CreateDirectory(pack);
                File.WriteAllText(Path.Combine(pack,"particles.bundle"),"pre-HDR");
            }
            if (SvScreenPost.BlurExtent(1280)!=640 || SvScreenPost.BlurExtent(721)!=360 ||
                SvScreenPost.BlurExtent(1)!=1 || !SvScreenPost.HalfBlur(1366f/768) || SvScreenPost.HalfBlur(1.6f) || SvScreenPost.HalfBlur(21f/9))
                throw new Exception("Violet radial viewport must halve and truncate each axis");
            // 26 concerns every move and Tera folder; the Mega scene pack keeps its bundle from 15 on.
            string galar=Path.Combine(natdex,"Moves","Galar"), hisui=Path.Combine(natdex,"Moves","Hisui"), za=Path.Combine(natdex,"Moves","ZA");
            foreach (string pack in new[]{galar,hisui,za})
            {
                Directory.CreateDirectory(pack);
                File.WriteAllText(Path.Combine(pack,"particles.bundle"),"other game");
            }
            var packs=new[]{crown,move,galar,hisui,za};
            void Stamp(string pack,int version)=>
                File.WriteAllText(Path.Combine(pack,MoveBundleUpgrade.StampFile),version+" "+MoveBundleUpgrade.BundleDigest(pack));
            string[] Old()=>MoveBundleUpgrade.Stale(Directory.GetDirectories(folder)).Select(x=>x.folder).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            foreach (int version in new[]{14,15,22,24,25})
            {
                foreach (string pack in packs) Stamp(pack,version);
                if (!Old().SequenceEqual(packs.OrderBy(x=>x,StringComparer.Ordinal)))
                    throw new Exception("Every move and Tera bundle is made again from v"+version);
            }
            foreach (string pack in packs) Stamp(pack,27);
            if (!Old().SequenceEqual(new[]{crown})) throw new Exception("From v27 only the Tera folder is made again, for its crystal");
            foreach (string pack in packs) MoveBundleUpgrade.WriteStamp(pack);
            if (Old().Length!=0) throw new Exception("Current bundles unnecessarily rebuilt");
            Stamp(galar,25);
            if (!Old().SequenceEqual(new[]{galar})) throw new Exception("Only the old Shield bundle is made again");

            string wem=Path.Combine(folder,NatDexVoice.Hash("test").ToString("x8")+".wem");
            File.WriteAllBytes(wem,Array.Empty<byte>());
            if (TeraScene.SoundFile(folder,"test")!=wem) throw new Exception("ADPCM cue missing");
            string wav=Path.ChangeExtension(wem,"wav");
            File.WriteAllBytes(wav,Array.Empty<byte>());
            if (TeraScene.SoundFile(folder,"test")!=wav) throw new Exception("Decoded Vorbis cue ignored");
        }
        finally { Directory.Delete(folder,true); }
        // The Stellar close-up starts centered, then moves off-axis. Values
        // below use the Violet camera's 16:9 design frame and 40 degree lens.
        if (!TrinityTimeline.AdjustsEmitter(2,0,2,0,"ATK") || TrinityTimeline.TargetScale(3)!=1.6f ||
            TrinityTimeline.AdjustsEmitter(2,0,3,66,"ATK") || TrinityTimeline.AdjustsEmitter(2,1,2,0,"ATK") ||
            TrinityTimeline.AdjustsEmitter(2,0,2,0,"DEF"))
            throw new Exception("Nihil Light must scale the ready ring without rescaling its muzzle or beam");
        var lens=TrinityTimeline.CompositionLens(0);
        var head=TrinityTimeline.CompositionSlope(.4f,.3f,lens);
        var mirror=TrinityTimeline.CompositionSlope(.6f,.3f,lens);
        var front=TrinityTimeline.CompositionSlope(.5f,.66f,lens);
        if (lens!=40 || TrinityTimeline.CompositionSlope(.5f,.5f,lens)!=(0f,0f) ||
            Math.Abs(head.x+.11536868f)>1e-6f || Math.Abs(head.y-.14054083f)>1e-6f ||
            Math.Abs(head.x+mirror.x)>1e-6f || mirror.y!=head.y ||
            front.x!=0 || Math.Abs(front.y+.11216797f)>1e-6f)
            throw new Exception("Violet composition must shift the view on the authored axes");
        if (!Enumerable.Range(0,4).Select(TeraMedia.CrownScale).SequenceEqual(new[]{.55f,1f,1.75f,2f}) ||
            TeraMedia.CrownScale(-1) != 1f)
            throw new Exception("Jewel size categories");
        if (TeraMedia.FramePull(0,4,5,.5f,2)!=3 || TeraMedia.FramePull(-8,0,5,.5f,2)!=3 ||
            TeraMedia.FramePull(0,1,5,.5f,2)!=0 || TeraMedia.FramePull(0,4,5,0,2)!=0)
            throw new Exception("Only extend the wait shot when the jewel crosses a frustum plane");
        // A tail one unit behind the eye must clear the near plane even
        // when the goal is a deliberately cropped close-up.
        if (TrinityTimeline.ApproachPull(.5f,1,4,1.25f)!=1.25f ||
            TrinityTimeline.ApproachPull(.5f,5,4,1.25f)!=3 ||
            TrinityTimeline.ApproachPull(.5f,1,4,0)!=0 ||
            TrinityTimeline.ApproachPull(0,4,0,2)!=0 || TrinityTimeline.ApproachPull(1,4,0,2)!=0)
            throw new Exception("Only the initial move tween may retreat, preserving its endpoint framing");
        if (TeraMedia.FaintFit(1,5,1,.5f,2)!=(2f,6f) || TeraMedia.FaintFit(4,1,3,.5f,1)!=(-1f,8f) ||
            TeraMedia.FaintFit(1,1,1,1,3)!=(0f,3f))
            throw new Exception("Faint camera must fit asymmetric heights, wide bodies and near-plane clearance");
        if (TeraScene.OtherType("c03_crystal02",9) || TeraScene.OtherType("c04_flash01_09",9) ||
            !TeraScene.OtherType("c04_flash01_10",9) || !TeraScene.OtherType("c07_last_shock01_99",9) ||
            TeraScene.OtherType("c07_last_shock02_99",19) || TeraScene.OtherType("c07_last_shock02_18",19))
            throw new Exception("Keep shared cues and only the selected type's burst and shockwave");
        var raise=new TrinityMotion(9,60);
        var hold=new TrinityMotion(5,60);
        var toss=new TrinityMotion(7,60);
        (TrinityMotion,float) Sample(float frame) => TeraScene.Trainer.Sample(frame,4,22,raise,hold,toss);
        if (Sample(0)!=(raise,0f) || Sample(11.5f)!=(raise,7.5f) || Sample(12)!=(hold,0f) ||
            Sample(21.5f)!=(hold,1.5f) || Sample(22)!=(toss,0f) || Sample(40)!=(toss,6f))
            throw new Exception("Trainer hold must loop until the release cue, then throw once");
        if (TeraScene.Trainer.Sample(22,4,22,raise,hold,toss,1.86f)!=(toss,1.86f) ||
            TeraScene.Trainer.Sample(30,4,22,raise,hold,toss,1.86f)!=(toss,6f))
            throw new Exception("The throw enters its clip at the release transition's offset");
        var keys=new[]{1,0,3,1,0,4,1,2,4}.SelectMany(BitConverter.GetBytes).ToArray();
        if (TeraScene.Trainer.FindProgram(keys,new[]{1,0,4})!=1 ||
            TeraScene.Trainer.FindProgram(keys,new[]{1,2,4})!=2)
            throw new Exception("Orb binding must include the second static and dynamic shader words");
        try { TeraScene.Trainer.FindProgram(keys,new[]{1,2,3}); throw new Exception("Missing orb program"); }
        catch (System.IO.InvalidDataException) { }
        try { TeraScene.Trainer.FindProgram(keys,new[]{1,0}); throw new Exception("Wrong orb stride"); }
        catch (System.IO.InvalidDataException) { }
        var sound=new byte[31];
        var actor=new byte[17];
        var actors=new System.Collections.Generic.Dictionary<uint,(byte,byte[])> { [2]=(7,actor) };
        var buses=new System.Collections.Generic.Dictionary<uint,(byte,byte[])> { [3]=(8,new byte[8]) };
        sound[27]=2;
        actor[9]=3;
        if (TeraScene.Audible(sound,actors,buses)) throw new Exception("Do not play vibration over speakers");
        BitConverter.GetBytes(NatDexVoice.Hash("Master Audio Bus")).CopyTo(actor,9);
        if (!TeraScene.Audible(sound,actors,buses)) throw new Exception("Lost master-routed Tera sound");
        var star=new SvScreenPost();
        const string intensity="PfxBloomStarIntensity";
        star.StarRamp(intensity,-1,0,0,null,.25f);
        star.StarRamp(intensity,10,20,0,null,.75f);
        star.StarRamp(intensity,20,21,0,1,0);
        if (star.Star(intensity,21)!=0 || star.Star(intensity,15)!=.5f ||
            star.Star(intensity,10)!=.25f || star.Star("PfxBloomStarEnable",15)!=0)
            throw new Exception("Star light ramps must survive skipped and out-of-order frames");
        try { star.StarRamp(intensity,1,3,0,null,float.NaN); throw new Exception("Invalid star key accepted"); }
        catch (System.IO.InvalidDataException) { }
        var paths = TeraMedia.Resources().ToArray();
        // A copy from before the expansion keeps the 18 types: what came later is told apart by its files.
        var parts = paths.GroupBy(TeraMedia.PartOf).ToDictionary(g=>g.Key,g=>g.ToArray());
        if (parts.Count!=4 || Enumerable.Range(0,18).Any(t=>TeraMedia.PartOf(TeraMedia.Crown(t))!=TeraMedia.Part.Common || TeraMedia.PartOf(TeraMedia.Jewel(t))!=TeraMedia.Part.Common) ||
            TeraMedia.PartOf(TeraMedia.Crown(19))!=TeraMedia.Part.Stellar || TeraMedia.PartOf(TeraMedia.Jewel(19))!=TeraMedia.Part.Stellar ||
            TeraMedia.PartOf(TeraMedia.Crown(5,true))!=TeraMedia.Part.Mask || TeraMedia.PartOf(TeraMedia.MaskTimeline)!=TeraMedia.Part.Mask ||
            TeraMedia.PartOf(TeraMedia.TurtleTimeline)!=TeraMedia.Part.Turtle || TeraMedia.PartOf(TeraMedia.Vanish(19,true))!=TeraMedia.Part.Turtle ||
            TeraMedia.PartOf(TeraMedia.FaintTimeline)!=TeraMedia.Part.Common || TeraMedia.PartOf(TeraMedia.GemTable)!=TeraMedia.Part.Common)
            throw new Exception("The expansion's Tera files must be told from those every copy has");
        // Double Shock selects the shared Electric hit only on the matching
        // attacker. Stellar overrides the selector with the move type.
        bool Hit(int tera,int attack)
        {
            int gem=TeraHit.Resolve(tera,attack);
            return TrinityTimeline.MoveCondition("PokeGem","AtkGem",false,true,move:892,gemType:gem) &&
                TrinityTimeline.MoveCondition("PokeGemType","Electric",false,true,move:892,gemType:gem);
        }
        if (!Hit(12,-1) || Hit(10,12) || Hit(-1,12) || !Hit(19,12) || Hit(19,10) || Hit(19,19) ||
            !TrinityTimeline.MoveCondition("PokeGem","AtkNotGem",true,false) ||
            TeraHit.Mount(5)==TeraHit.Mount(6) || !TeraHit.IsMount(TeraHit.Mount(5)) ||
            TeraHit.Scene(12)!="effect/battle_ej/ej_hitparts/ej_hitparts12_0.trsot" ||
            TeraHit.Bank(12)!="effect/battle_ej/ej_hitparts/ej_hitparts12.ptcl")
            throw new Exception("Violet attack jewel selection");
        for (int type=0;type<18;type++)
            if (!paths.Contains(TeraHit.Scene(type)) || !paths.Contains(TeraHit.Bank(type)) ||
                TeraHit.Resolve(type,-1)!=type || TeraHit.Resolve(19,type)!=type)
                throw new Exception("Missing typed hitparts scene");
        if (!paths.Contains(TeraMedia.StarLight) || !paths.Contains(TeraMedia.StarProgram+"trsha") ||
            !paths.Contains(TeraMedia.StarProgram+"bnsh")) throw new Exception("Missing star shader inputs");
        // The original 255 resources plus three OutDead timelines and the appear/fade pair for each mask.
        if (TeraFaintActions.PoseTicks(27,5,10,20,.5f,2f)!=24f ||
            TeraFaintActions.PoseTicks(3,5,10,20,.5f,2f)!=0 ||
            TeraFaintActions.PoseTicks(20,5,10,20,.5f,2f)!=10)
            throw new Exception("Faint pose speed must be integrated across the release cue");
        if (TeraFaintBall.Stem(0)!=null || TeraFaintBall.Stem(27)!=null ||
            !TeraFaintBall.Stem(4).EndsWith("/ob0204_monsterball/ob0204_00") ||
            Enumerable.Range(1,26).Select(TeraFaintBall.Stem).Distinct().Count()!=26)
            throw new Exception("Map only ball IDs with a matching source object");
        // The camera background is size-specific. A native return selects
        // the free camera, but the legacy four-bank path stays unchanged.
        var sizes=new[]{"AtkSizeS","AtkSizeM","AtkSizeL","AtkSizeLL"};
        for (int size=0;size<sizes.Length;size++)
            if (sizes.Single(v=>TeraFaintLayers.Select("PokeSizeCategory",v,true,size,false))!=sizes[size])
                throw new Exception("Ambiguous faint background");
        foreach (bool full in new[]{false,true})
            foreach (bool legacy in new[]{false,true})
            {
                bool Select(string camera)=>TeraFaintLayers.Select("Camera",camera,full,2,legacy);
                if (Select("BattleCamera")!=(full || legacy) || Select("BattleCamera")==Select("FreeCamera"))
                    throw new Exception("Incorrect faint camera branch");
            }
        if (!TeraFaintLayers.Select("TargetPosition","AttackerForward",true,0,false) ||
            TeraFaintLayers.Select("TargetPosition","AttackerBack",true,0,false))
            throw new Exception("Wrong player-side faint effect orientation");
        if (TeraFaintLayers.AuraSocket(TeraMedia.MaskTimeline)!="eff_mask_center01" ||
            TeraFaintLayers.AuraSocket(TeraMedia.TurtleTimeline)!="eff_center01" ||
            TeraFaintLayers.AuraSocket(TeraMedia.FaintTimeline)!="eff_center01")
            throw new Exception("OutDead aura must follow the scene's actual socket");
        var layers=TeraFaintLayers.Resources().ToArray();
        if (layers.Length!=14 || layers.Count(p=>p.EndsWith(".ptcl"))!=11 || !layers.All(paths.Contains))
            throw new Exception("Faint layer scene and linked banks");
        if (TeraFaintRecall.Resources().Count()!=4 || !TeraFaintRecall.Resources().All(paths.Contains) ||
            paths.Length != 255+3+4*2+layers.Length+3+4+36 || !paths.Contains(TeraMedia.FaintTimeline) || !paths.Contains(TeraMedia.GemTable) ||
            !paths.Contains(TeraMedia.MaskTimeline) || !paths.Contains(TeraMedia.TurtleTimeline) ||
            paths.Any(p => p.Contains("probemain_")) || paths.Select(TeraMedia.FileName).Distinct().Count() != paths.Length)
            throw new Exception("Missing or ambiguous jewel components");
        foreach (int type in new[]{5,9,10,11})
        {
            if (!TeraMedia.MaskScene(type,1017) || TeraMedia.MaskScene(type,1024) || TeraMedia.MaskScene(8,1017))
                throw new Exception("Ogerpon mask scene selection");
            string suffix=TeraMedia.Suffix(type);
            if (TeraScene.Typed(type,true)!=$"effect/battle_ej/ej_transform_start{suffix}_mask/ej_transform_start{suffix}_mask_0.trsot" ||
                TeraScene.Typed(type)!=$"effect/battle_ej/ej_transform_start{suffix}/ej_transform_start{suffix}_0.trsot" ||
                TeraScene.MaskTimeline!="demo/ej/ej_transform01_mask/ej_transform01_mask.trtml")
                throw new Exception("Ogerpon activation must include ordinary and mask-specific banks");
            foreach (int other in new[]{5,9,10,11})
            foreach (string cue in new[]{"appear01_","appear02_","c04_flash01_","c07_last_shock02_"})
                if (TeraScene.OtherType(cue+TeraMedia.Suffix(other),type)!=(other!=type))
                    throw new Exception("Keep only the current mask's appearances, sounds and flashes");
            if (!paths.Contains(TeraMedia.MaskObject(type)) ||
                !TeraMedia.MaskObject(type).EndsWith($"/ej_{type:D2}_mask_0.trsot"))
                throw new Exception("Missing source mask mount");
            var mask=new[]{TeraMedia.Crown(type,true),TeraMedia.Prism(type,true),TeraMedia.Parts(type,true),
                TeraMedia.Vanish(type,mask:true),TeraMedia.Appear(type,mask:true).Single()};
            if (mask.Distinct().Count()!=5 || mask.Any(p=>!paths.Contains(p) || !p.Contains("_mask/")))
                throw new Exception("Missing mask-specific particle bank");
        }
        if (TeraScene.TurtleTimeline!="demo/ej/ej_transform01_trtl/ej_transform01_trtl.trtml" ||
            !TeraScene.Objects(19,false,true).SequenceEqual(new[]{TeraScene.Common,
                "effect/battle_ej/ej_transform_start99_trtl/ej_transform_start99_trtl_0.trsot"}) ||
            !TeraScene.Objects(19,false,false).SequenceEqual(new[]{TeraScene.Common,TeraScene.Typed(19)}) ||
            !TeraScene.Objects(9,true,false).SequenceEqual(new[]{TeraScene.Common,TeraScene.Typed(9),TeraScene.Typed(9,true)}))
            throw new Exception("Separate Terapagos' activation from the standard Stellar and Ogerpon banks");
        try { TeraScene.Objects(9,false,true); throw new Exception("Non-Stellar Terapagos activation"); }
        catch (System.IO.InvalidDataException) { }
        try { TeraScene.Objects(19,true,true); throw new Exception("Simultaneous mask and Terapagos activation"); }
        catch (System.IO.InvalidDataException) { }
        if (!paths.Contains(TeraMedia.Vanish(19)) || !TeraMedia.Vanish(19).EndsWith("ej_transform_down99_fade.ptcl") ||
            !paths.Contains(TeraMedia.Debris(8)) || TeraMedia.Appear(8).Any(p => !paths.Contains(p)))
            throw new Exception("Crown appear, vanish and debris banks");
        if (!paths.Contains(TeraMedia.Vanish(19,true)) || !TeraMedia.Vanish(19,true).EndsWith("ej_transform_down99_trtl_fade.ptcl") ||
            TeraMedia.Appear(19,true).Count() != 2 || TeraMedia.Appear(19,true).Any(p => p.EndsWith("_core.ptcl")) ||
            !TeraMedia.TerapagosScene(19,1024) || TeraMedia.TerapagosScene(0,1024) || TeraMedia.TerapagosScene(19,25))
            throw new Exception("Terapagos' Stellar scene (ej_99_trtl)");
        if (!paths.Contains(TeraMedia.Prism(8)) || !paths.Contains(TeraMedia.Parts(19)) || !paths.Contains(TeraMedia.Core(0)) ||
            !TeraMedia.Prism(8).EndsWith("ej_08/ej_prism08.ptcl"))
            throw new Exception("Prism, parts and core banks");
        if (!paths.Contains(TeraMedia.Crown(9)) || !paths.Contains(TeraMedia.Crown(9,true)) ||
            !paths.Contains(TeraMedia.Jewel(19)) || paths.Any(p => p.EndsWith("cover_crown99.ptcl")))
            throw new Exception("Typed crown variants");
        if (TeraMedia.ReceivesShell("Standard",0) || !TeraMedia.ReceivesShell("Eye",null) ||
            TeraMedia.ReceivesShell("EyeClearCoat",null) || !TeraMedia.ReceivesShell("Transparent",1))
            throw new Exception("Material flag must override technique default");
        if (!TeraMedia.BodyPass("PokeDefaultShader",null,"Body") ||
            !TeraMedia.BodyPass("IkCharacter",null,"body_a") ||
            TeraMedia.BodyPass("IkCharacter",0,"body_a") ||
            TeraMedia.BodyPass("PokeDefaultShader",null,"REye") ||
            TeraMedia.BodyPass("PokeDefaultShaderNone",null,"Body") ||
            TeraMedia.BodyPass("PokeFireMaskShader1",null,"Body") ||
            TeraMedia.BodyPass("IkCharacterTransparent",null,"body_a") ||
            TeraMedia.BodyPass("Eye",1,"face"))
            throw new Exception("Tera body must preserve non-body materials across games");
        try { TeraMedia.Crown(18); throw new Exception("Null type has no crown"); }
        catch (ArgumentOutOfRangeException) { }
        Console.Write("ok");
    }
}
