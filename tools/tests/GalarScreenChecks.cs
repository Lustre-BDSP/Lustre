// PC platform layer: synthetic Shield battle effect controls.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;

internal static class GalarScreenChecks
{
    internal static void Run()
    {
        ParticleMipChecks.Run();
        if (!GalarScreen.LinearEmitter(4,false) || GalarScreen.LinearEmitter(4,true) ||
            GalarScreen.LinearEmitter(0,false) || GalarScreen.LinearEmitter(1,false) ||
            !GalarScreen.LinearEmitter(3,false) || !GalarScreen.LinearEmitter(5,false) || GalarScreen.LinearEmitter(5,true))
            throw new Exception("Shield draws paths 3, 4 and 5 in its linear scene");
        string decode=Lustre.ShaderConvert.ParticleTarget.ShieldTransfer(false);
        string encode=Lustre.ShaderConvert.ParticleTarget.ShieldTransfer(true);
        if (!decode.Contains("vec3(2.2)") || decode.Contains("min(") || !decode.Contains("scene.a") ||
            !encode.Contains("min(pow(max(scene.rgb,vec3(0)),vec3(1.0/2.2)),vec3(1))") || !encode.Contains("scene.a"))
            throw new Exception("Shield gamma transfers must preserve alpha and end at the 8 bit target's range");
        var screen=new GalarScreen();
        var keys=new List<(int frame,Action run)>();
        var curves=new List<(int start,int end,Action<float> sample)>();
        void At(int frame,Action run)=>keys.Add((frame,run));
        void Curve(int start,int end,Action<float> sample)
        {
            if (end==start) sample(1);
            else curves.Add((start,end,sample));
        }
        static int Bits(float value)=>BitConverter.SingleToInt32Bits(value);
        // Thunder Cage and Glacial Lance use animation rotation even
        // when the ordinary owner-rotation bit is clear.
        var named=new int[16];
        named[10]=Bits(200); named[11]=Bits(-50); named[15]=1;
        static byte[] Pack(int[] words)=>words.SelectMany(BitConverter.GetBytes).ToArray();
        // A keyed rim light: the colour eases from its own start value, the power is set, and removing them turns it off.
        var rim=new GalarRim();
        static byte[] MaterialKey(string name,params int[] values)
        {
            var bytes=new byte[44+4*values.Length];
            bytes[4]=1;
            System.Text.Encoding.ASCII.GetBytes(name).CopyTo(bytes,12);
            Buffer.BlockCopy(values,0,bytes,44,4*values.Length);
            return bytes;
        }
        bool Key(string command,int start,int end,byte[] payload)=>rim.Add(TrinityArchive.Hash(command),payload,start,end,At,Curve);
        if (!Key("EffFixParamSetVector",10,30,MaterialKey("RimColor",Bits(1),0,0,Bits(3),Bits(2),0,0,0)) ||
            !Key("EffFixParamSetFloat",10,10,MaterialKey("RimPower",0,Bits(5),0,0)) ||
            !Key("EffFixParamSetVector",10,30,MaterialKey("OutLineCol",0,0,0,0,0,0,0,0)) ||
            !Key("EffFixParamRemoveVector",40,40,MaterialKey("RimColor")) || rim.Add(1,Pack(named),0,0,At,Curve))
            throw new Exception("Shield material keys");
        var light=rim.Battlers[0];
        if (curves.Count!=0 || light.On || light.Power!=GalarRim.DefaultPower)
            throw new Exception("A keyed rim light showed before its first frame");
        foreach (var k in keys.Where(k=>k.frame==10).ToList()) { k.run(); keys.Remove(k); }
        curves[0].sample(.5f);
        if (!light.On || light.Colour!=new System.Numerics.Vector3(2,1,0) || light.Power!=5) throw new Exception("Keyed rim light");
        keys.Single().run();
        if (light.On) throw new Exception("The rim light outlived its last key");
        keys.Clear(); curves.Clear();
        var attach=new GalarAttachment(Pack(named),true,true);
        if (attach.Rotation!=GalarAttachment.Orientation.AnimatedJoint ||
            attach.Offset!=(-2f,-.5f,0f) || attach.InheritScale)
            throw new Exception("Galar named particle lost its animated orientation or world offset");
        named[13]=named[14]=1;
        if (new GalarAttachment(Pack(named),true,true).Rotation!=GalarAttachment.Orientation.AnimatedJoint)
            throw new Exception("Owner rotation overrode the joint");
        var prop=new GalarAttachment(Pack(named.Take(15).ToArray()),true,false);
        if (prop.Rotation!=GalarAttachment.Orientation.Actor || !prop.InheritScale)
            throw new Exception("Galar model consumed the particle-only flag");
        try { _=new GalarAttachment(new byte[60],true,true); throw new Exception("Short attachment accepted"); }
        catch (InvalidDataException) { }
        var model=new int[19];
        model[9]=model[10]=model[11]=1;
        model[12]=Bits(100); model[14]=Bits(-200);
        model[15]=Bits(30); model[17]=Bits(-100);
        var follow=new GalarModelAttachment(Pack(model),true);
        if (!follow.Position || !follow.Rotation || !follow.OwnerScale || follow.JointScale ||
            follow.Offset!=(-1f,0f,-2f) || follow.Angles!=(30f,0f,100f))
            throw new Exception("Shield model follow did not separate world offsets, rotation and owner scale");
        model[18]=1;
        follow=new GalarModelAttachment(Pack(model),true);
        if (follow.OwnerScale || !follow.JointScale ||
            !new GalarModelAttachment(Pack(model.Take(18).ToArray()),false).OwnerScale)
            throw new Exception("Shield particle joint scale or model scale selection");
        try { _=new GalarModelAttachment(new byte[72],true); throw new Exception("Missing joint scale accepted"); }
        catch (InvalidDataException) { }
        if (GalarModelAttachment.ReleaseAt(55,218)!=219 ||
            GalarModelAttachment.ReleaseAt(12,132)!=134 || GalarModelAttachment.ReleaseAt(12,12)!=14)
            throw new Exception("Shield prop was hidden on its final sample");
        if (GalarModelAttachment.VisualScale(false,2)!=2 || GalarModelAttachment.VisualScale(true,2)!=.02f)
            throw new Exception("Shield visual adjustment lost the model scale or converted it twice");
        float nativeSpeed=1;
        int writes=0;
        var motion=new GalarMotionRate(()=>nativeSpeed,speed=>{nativeSpeed=speed; writes++;});
        motion.Restore();
        nativeSpeed=.75f;
        motion.Set(0);
        if (nativeSpeed!=0) throw new Exception("Glacial Lance failed to pause the native defender");
        motion.Set(.5f);
        motion.Restore();
        if (nativeSpeed!=.75f || writes!=3) throw new Exception("Shield cancellation lost the original native rate");
        nativeSpeed=.25f;
        motion.Restore();
        if (nativeSpeed!=.25f || writes!=3) throw new Exception("A completed move reset its successor's clock");
        var links=new GalarFollows();
        int source=5,locator=0,dust=0;
        links.Set(2,true,()=>dust=locator+1);
        links.Set(2,false,()=>locator=source);
        source=10;
        links.Sample();
        if (dust!=11) throw new Exception("Shield particle followed a stale model pose");
        links.Set(2,true,()=>dust=locator);
        source=12;
        links.Sample();
        links.Set(2,true,null);
        source=16;
        links.Sample();
        if (dust!=12 || locator!=16) throw new Exception("Shield rebind or detach lost the held transform");
        if (GalarModelAttachment.Turn(45,-270,true,.5f)!=-90 ||
            GalarModelAttachment.Turn(45,-270,false,.5f)!=-112.5f ||
            NatDexMoveMedia.GalarTaskEnd(71,104)!=103)
            throw new Exception("Shield particle turn lost the long arc or the two-tick boundary");
        void Bind(string key,int start,int end,params int[] data)
        {
            var bytes=data.SelectMany(BitConverter.GetBytes).ToArray();
            if (!screen.Add(TrinityArchive.Hash(key),bytes,start,end,At,Curve))
                throw new Exception("Unrecognised Shield screen key");
        }
        int publications=0,releases=0;
        screen.Publish=restore=>{if (restore) releases++; else publications++;};
        void Sample(int frame)
        {
            foreach (var c in curves) c.sample(Math.Min(1,(frame-c.start)/(float)(c.end-c.start)));
            curves.RemoveAll(c=>c.end<=frame);
            foreach (var k in keys) if (k.frame==frame) k.run();
            screen.Draw();
        }

        var radial=new GalarRadial();
        void Radial(string command,int start,int end,params int[] data)
        {
            if (!radial.Add(TrinityArchive.Hash(command),Pack(data),start,end,At,Curve))
                throw new Exception("Unrecognised Shield radial key");
        }
        Radial("EffRadialBlurFlg",120,143,1,0);
        Radial("EffRadialBlurSet",120,128,0,0,Bits(.2f),Bits(1),-1,0,0);
        Radial("EffRadialBlurSet",130,136,Bits(.5f),0,Bits(.5f),Bits(1),10,0,0);
        Radial("EffRadialBlurFlg",134,134,0,1);
        Sample(120);
        if (!radial.Enabled || radial.Plan(60,1280,720).passes!=0)
            throw new Exception("Shield radial switch must start with zero shutter");
        Sample(124);
        if (radial.Shutter!=.5f || radial.Samples!=-1)
            throw new Exception("Shield radial interpolation");
        Sample(128);
        var plan=radial.Plan(60,1280,720);
        float travel=1-MathF.Tan(24*MathF.PI/180)/MathF.Tan(MathF.PI/6);
        if (plan.passes!=4 || plan.taps!=4 || plan.last!=3 || Math.Abs(plan.step*191-travel)>1e-5)
            throw new Exception("Shield radial frustum, automatic taps or reduced last pass");
        Sample(130); Sample(133);
        if (radial.Samples!=4 || radial.X!=.25f) throw new Exception("Shield radial tap truncation");
        Sample(134); Sample(136);
        if (radial.Plan(60,1280,720).taps!=8) throw new Exception("Shield sample limit or camera selection");
        Sample(142);
        if (radial.Enabled || radial.Samples!=-1 || radial.Shutter!=0 || radial.X!=0 || radial.Zoom!=.2f)
            throw new Exception("Shield timed radial reset");
        Radial("EffRadialBlurSet",144,144,0,0,Bits(1),Bits(1),0,0,0);
        Sample(144);
        plan=radial.Plan(60,1280,720);
        if (plan.taps!=3 || plan.passes!=6 || plan.last!=3)
            throw new Exception("Shield direct radial key or one-height cap");
        try { Radial("EffRadialBlurSet",200,200,0,0,Bits(float.NaN),0,0,0,0); throw new Exception("Non-finite radial key accepted"); }
        catch (InvalidDataException) { }
        keys.Clear();

        Bind("EffMagnificationFlg",1,12,1,0);
        Bind("EffMagnificationSet",1,1,Bits(.2f),Bits(.1f),0,0);
        Bind("EffMagnificationSet",3,12,0,0,0,0);
        Bind("EffFeedbackEffectFlg",2,12,1,0);
        Bind("EffFeedbackEffectSet",3,7,Bits(.6f),Bits(2),Bits(1.1f),Bits(1),Bits(.8f),Bits(.9f),Bits(1.2f),0,0);
        Bind("EffMagnificationFlg",4,4,0,1);
        Sample(1);
        if (!screen.Dispersing || screen.Dispersion!=(.2f,.1f) || screen.OwnsFeedback)
            throw new Exception("Shield dispersion switch or independent channel ownership");
        Sample(2); Sample(3); Sample(4); Sample(7);
        var f=screen.Feedback;
        if (!screen.Dispersing || screen.Dispersion!=(.1f,.05f) || !screen.FeedingBack ||
            f!=(.6f,2f,1.1f,1f,.8f,.9f,1.2f))
            throw new Exception("Shield camera routing, feedback envelope or independent dispersion ramp");
        Sample(11);
        if (screen.Dispersing || !screen.FeedingBack) throw new Exception("Shield odd switch duration");
        Sample(12);
        if (screen.FeedingBack || screen.Feedback!=(0f,0f,1f,0f,1f,1f,1f))
            throw new Exception("Shield history switch retained prior grading");
        Bind("EffFeedbackEffectSet",14,14,Bits(.5f),0,Bits(1),0,Bits(1),Bits(1),Bits(1),0,0);
        Sample(14);
        if (!screen.FeedingBack || screen.Feedback.weight!=.5f || publications==0)
            throw new Exception("Standalone history key failed");
        screen.Release(); screen.Release();
        if (releases!=1 || screen.Publish!=null) throw new Exception("Interrupted Shield move leaked effects");
        try { Bind("EffMagnificationSet",20,20,0); throw new Exception("Short screen key accepted"); }
        catch (InvalidDataException) { }
        try { Bind("EffMagnificationSet",20,20,Bits(float.NaN),0,0,0); throw new Exception("Non-finite screen key accepted"); }
        catch (InvalidDataException) { }
    }
}
