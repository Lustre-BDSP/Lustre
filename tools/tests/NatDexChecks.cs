// Authored fixtures for the real converter. No Unity installation or game files required.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using Row = System.Collections.Generic.Dictionary<string,object>;

internal static class NatDexChecks
{
    // Another game's take on BDSP's skeleton (public issue 5): BDSP's split joints, a flyer's height, names that moved to another joint.
    static void TakesOnOtherSkeletons()
    {
        static TrinityModel Rig(params (string name,int parent,double x,double y)[] joints)
        {
            var model=new TrinityModel();
            foreach (var (name,parent,x,y) in joints)
                model.Bones.Add(new TrinityModel.Bone{Name=name,Parent=parent,Rotation=new double[]{0,0,0,1},Translation=new double[]{x,y,0}});
            return model;
        }
        // The body goes from "from" to "to" (metres) and is stretched.
        static TrinityMotion Take(string joint,float from,float to,float size,string slot=null)
        {
            var motion=new TrinityMotion(31) { Slot=slot };
            var at=new float[93]; var turn=new float[124]; var scale=new float[93];
            for (int i=0;i<31;i++)
            {
                at[3*i+1]=from+(to-from)*i/30;
                turn[4*i+2]=(float)Math.Sin(.01*i); turn[4*i+3]=(float)Math.Cos(.01*i);
                scale[3*i]=scale[3*i+1]=scale[3*i+2]=size;
            }
            motion.Bones[joint]=new TrinityMotion.Track[]{new(scale,3),new(turn,4),new(at,3)};
            return motion;
        }
        static float Y(TrinityMotion m,string joint,int track,float frame)
        {
            var v=new float[4];
            m.Bones[joint][track].Sample(frame,v);
            return v[1];
        }
        // A take shows and hides the shapes BDSP's clip would, whatever its game calls them; one that does not tell stays out.
        {
            static TrinityMotion Shows(params (string name,int frames)[] shapes)
            {
                var motion=new TrinityMotion(16);
                foreach (var (name,frames) in shapes) motion.Visibility[name]=new[]{(byte)((1<<Math.Min(frames,8))-1),(byte)(frames>8 ? 255 : 0)};
                return motion;
            }
            static int Count(TrinityMotion m,string name)=>!m.Visibility.TryGetValue(name,out var bits) ? -1 :
                Enumerable.Range(0,m.Frames).Count(f=>(bits[f>>3]>>(f&7)&1)!=0);
            var starly=new TrinityModel(); starly.Switches.Add("pm0396_00_00_BodyBSkin",null);
            var shut=Shows(("pm0396_00_00_body_b_mesh_shape",16),("pm0396_00_00_body_a_mesh_shape",16));
            var falls=Shows(("pm0396_00_00_body_b_mesh_shape",4),("pm0396_00_00_body_a_mesh_shape",16));
            var silent=Shows(); var named=Shows();
            var unknown=ShapeSwitches.Fit(new[]{("ba10_waitA01",shut),("ba41_down01",falls),("extra.archive",silent),("kw50_eatA01",named)},starly);
            if (Count(shut,"pm0396_00_00_BodyBSkin")!=16 || Count(falls,"pm0396_00_00_BodyBSkin")!=4 || falls.Visibility.Count!=1 ||
                unknown.Count!=1 || !unknown.Contains(silent) || named.Visibility.Count!=0) throw new Exception("Folded wings of a take");
            var staravia=new TrinityModel(); staravia.Switches.Add("pm0397_00_00_BodyBSkin",null);
            falls=Shows(("pm0397_00_00_wing_mesh_shape",4),("pm0397_00_00_eye_mesh_shape",8));
            ShapeSwitches.Fit(new[]{("ba41_down01",falls)},staravia);
            if (Count(falls,"pm0397_00_00_BodyBSkin")!=4) throw new Exception("Folded wings by another word");
            var ball=new TrinityModel(); ball.Switches.Add("pm0028_00_00_BodySkin",null); ball.Switches.Add("pm0028_00_00_BallSkin",null);
            var rolled=Shows(("pm0028_00_BodySkin",0)); var stands=Shows(("pm0028_00_BallSkin",0));
            ShapeSwitches.Fit(new[]{("fi21_run01",rolled),("extra.notice",stands)},ball);
            if (Count(rolled,"pm0028_00_00_BallSkin")!=16 || Count(rolled,"pm0028_00_00_BodySkin")!=0 || Count(stands,"pm0028_00_00_BodySkin")!=16)
                throw new Exception("A shape without a track shows");
            var smoke=new TrinityModel(); smoke.Switches.Add("SmokeCoreSkin",null); smoke.Switches.Add("SmokeMaskSkin",null);
            var puff=Shows(("smoke_mask_shape",4));
            ShapeSwitches.Fit(new[]{("ba10_waitA01",puff)},smoke);
            if (puff.Visibility.Count!=0) throw new Exception("Half a cloud");
        }
        var donor=Rig(("Origin",-1,0,0),("Waist",0,0,30),("Jaw",1,0,10));
        var split=Rig(("Origin",-1,0,0),("trWaist",0,0,30),("Waist",1,0,0),("Jaw",1,0,10));
        var map=MotionVariants.Map(donor,split);
        if (map.GetValueOrDefault("Waist")!="trWaist" || map.GetValueOrDefault("Jaw")!="Jaw") throw new Exception("Split joint not matched by its upper part");
        var take=Take("Waist",.3f,.5f,2);
        take.Retarget(donor,split,1,map);
        if (take.Bones["trWaist"][0]!=null || take.Bones["trWaist"][1]==null || Math.Abs(Y(take,"trWaist",2,30)-.5f)>1e-4 ||
            take.Bones["Waist"][1]!=null || take.Bones["Waist"][2]!=null || Math.Abs(Y(take,"Waist",0,9)-2)>1e-4 || Math.Abs(Y(take,"Jaw",2,9)-.2f)>1e-4)
            throw new Exception("The body's movement did not reach what hangs on the upper joint, or its stretch did");
        if (TrinityMotion.Splits(split,split).Count!=0) throw new Exception("A split the source has too was joined");

        // It flies at 2 m, the donor's game keeps its clips at half a metre.
        var bird=Rig(("Origin",-1,0,0),("Waist",0,0,30),("Head",1,0,20),("Foot",1,0,-20));
        var own=new[]{Take("Waist",2,2,1,"ba10_waitA01"),Take("Waist",2,.3f,1,"ba41_down01")};
        List<(string slot,int rig,TrinityMotion motion)> Donors() => new(){("extra.notice",0,Take("Waist",.5f,.7f,1)),("ba41_down01",0,Take("Waist",.5f,.2f,1)),("extra.eat",0,Take("Waist",.5f,.4f,1))};
        var low=Donors();
        var away=new HashSet<TrinityMotion>();
        FlightHeight.Align(low,bird,1,own.ToList(),away);
        if (Math.Abs(Y(low[0].motion,"Waist",2,0)-2)>1e-3 || Math.Abs(Y(low[0].motion,"Waist",2,30)-2.2f)>1e-3 || away.Contains(low[0].motion))
            throw new Exception("A take did not get the flyer's height");
        if (Math.Abs(Y(low[1].motion,"Waist",2,30)-.3f)>1e-3) throw new Exception("A flyer does not faint onto the ground");
        // One that also has takes at the right height is left alone; what sits on the ground there is not for its page.
        var sits=("extra.rest",0,Take("Waist",.3f,.3f,1));
        var right=new List<(string slot,int rig,TrinityMotion motion)>{("extra.notice",0,Take("Waist",2,2,1)),sits};
        FlightHeight.Align(right,bird,1,own.ToList(),away);
        if (Math.Abs(Y(sits.Item3,"Waist",2,0)-.3f)>1e-4 || !away.Contains(sits.Item3) || away.Contains(right[0].motion))
            throw new Exception("A take on the ground was lifted, or would show on the page");

        // The same two names, the other way round.
        var pores=Rig(("Waist",-1,0,30),("FeelerA",0,30,0),("FeelerB",0,-30,0));
        var letters=Rig(("waist",-1,0,30),("feeler_a",0,-30,0),("feeler_b",0,30,0));
        var by=MotionVariants.Map(letters,pores);
        if (by.GetValueOrDefault("feeler_a")!="FeelerB" || by.GetValueOrDefault("feeler_b")!="FeelerA") throw new Exception("A pore went to the place of another");
    }

    static void AnimationVariants()
    {
        // Same cases evaluated with Python clip_compare.anim_likeness. The rest-offset
        // remaster correlates at 0.9999996, the reversed action at -1.
        static TrinityMotion Take(int frames,int fps,int sign,float rest)
        {
            var motion=new TrinityMotion(frames,fps);
            var values=new float[4*frames];
            for (int i=0;i<frames;i++)
            {
                double a=(rest+sign*Math.Sin(Math.PI*i/(frames-1))*.4)/2;
                values[i*4]=(float)Math.Sin(a);
                values[i*4+3]=(float)Math.Cos(a);
            }
            foreach (var name in new[]{"Head","Tail"})
                motion.Bones[name]=new TrinityMotion.Track[]{null,new(values,4),null};
            return motion;
        }
        var a=Take(31,30,1,0);
        var b=Take(61,60,1,.4f);
        var c=Take(31,30,-1,0);
        var d=Take(34,30,1,0);
        var sig=new MotionSignature(a);
        if (!sig.Same(new MotionSignature(b)) || sig.Same(new MotionSignature(c)) || sig.Same(new MotionSignature(d)))
            throw new Exception("Motion comparison disagrees with Python");
        var rig=new TrinityModel();
        foreach (string key in a.Bones.Keys)
            rig.Bones.Add(new TrinityModel.Bone{Name=key,Rotation=new double[]{0,0,0,1},Translation=new double[3]});
        static TrinityModel Skeleton(string joint)
        {
            var model=new TrinityModel();
            foreach (string name in new[]{"Root",joint,"Eye","RightArm","EffTail"})
                model.Bones.Add(new TrinityModel.Bone{Name=name,Parent=name=="Root" ? -1 : 0,
                    Rotation=new double[]{0,0,0,1},Translation=new double[]{name==joint ? 12 : 0,0,0}});
            return model;
        }
        var mapped=MotionVariants.Map(Skeleton("Fin"),Skeleton("Pectoral"));
        if (mapped.GetValueOrDefault("Fin")!="Pectoral" || mapped.ContainsKey("EffTail") ||
            mapped.GetValueOrDefault("RightArm")!="RightArm")
            throw new Exception("Renamed bone lost its parent or displaced an exact match");
        if (MotionVariants.Map(Skeleton("UpperLip"),Skeleton("Pectoral")).ContainsKey("UpperLip"))
            throw new Exception("Facial joint matched a body joint by position");
        var paired=new MotionVariants();
        paired.Add(MotionVariants.Damage,a);
        paired.Add(MotionVariants.SecondDamage,b);
        if (paired.Reaction(1)!=a || paired.Reaction(2)!=b)
            throw new Exception("Correlated reaction slots collapsed into one");
        var takes=new MotionVariants();
        var origins=new Dictionary<TrinityMotion,TrinityModel>();
        foreach (var take in new[]{a,b,c,c})
            if (takes.Add("idle",take,origins)) origins.Add(take,rig);
        if (origins.Count!=2 || origins.ContainsKey(a) || takes.Groups["idle"][0]!=b)
            throw new Exception("Duplicate replacement lost the better motion");
        using var stream=new MemoryStream();
        takes.Write(stream,origins);
        stream.Position=0;
        var read=MotionVariants.Read(stream,rig,1,new[]{a});
        if (read.Groups["idle"].Count!=1 || !new MotionSignature(c).Same(new MotionSignature(read.Groups["idle"][0])))
            throw new Exception("Installed motion returned in variant pool");
        // Clips stored up to format 4 hold the games' own UV offsets; the surfaces' and later clips' are negated.
        rig.Surfaces["Eye"]=new TrinityModel.Surface();
        c.ColorTranslation["Eye"]=(new float[c.Frames],Enumerable.Repeat(-.25f,c.Frames).ToArray());
        foreach (int format in new[]{5,4})
        {
            using var stored=new MemoryStream();
            takes.Write(stored,origins);
            stored.Position=0;
            using var plain=new MemoryStream();
            using (var zip=new System.IO.Compression.DeflateStream(stored,System.IO.Compression.CompressionMode.Decompress)) zip.CopyTo(plain);
            var raw=plain.ToArray();
            if (raw[0]!=5) throw new Exception("Variant format");
            raw[0]=(byte)format;
            using var again=new MemoryStream();
            using (var zip=new System.IO.Compression.DeflateStream(again,System.IO.Compression.CompressionLevel.Fastest,true)) zip.Write(raw);
            again.Position=0;
            if (MotionVariants.Read(again,rig,1,new[]{a}).Groups["idle"][0].ColorTranslation["Eye"].v[0]!=(format==5 ? -.25f : .25f))
                throw new Exception("Variant clip lost the direction of its UV offsets");
        }
        if (MotionVariants.Slot("pm0025_00_00_ba10_waitA01")!="ba10_waitA01" ||
            MotionVariants.Slot("ba10_waitB01")!="ba10_waitB01")
            throw new Exception("Base animation slot was not resolved");
        // SV locators BDSP's sequence points lack map to BDSP's own locators by name (audit5 round 14).
        var joints=new[]{"EffAttack01_01","EffAttack02_01","EffEye01","EffEye02","EffShoot01_01","EffShoot02_01","EffMouth01"};
        if (TrinityTimeline.BdspJoint("eff_rangeattack02",joints)!="EffShoot02_01" || TrinityTimeline.BdspJoint("eff_attack02",joints)!="EffAttack02_01" ||
            TrinityTimeline.BdspJoint("eff_eye02",joints)!="EffEye02" || TrinityTimeline.BdspJoint("eff_centor01",joints)!=null ||
            TrinityTimeline.BdspJoint("waist_c",joints)!=null) throw new Exception("BDSP locator by name");
        if (TrinityTimeline.FamilyFirst("eff_rangeattack02")!="eff_rangeattack01" || TrinityTimeline.FamilyFirst("eff_mouth01")!=null ||
            TrinityTimeline.FamilyFirst("head")!=null || !TrinityTimeline.ActorNode("DEF") || TrinityTimeline.ActorNode("eff_center01"))
            throw new Exception("SV locator family fallback");
        if (TrinityTimeline.OneLetter("eff_centor01",TrinityTimeline.NativeJointNames)!="eff_center01" ||
            TrinityTimeline.OneLetter("eff_hand03",TrinityTimeline.NativeJointNames)!=null || TrinityTimeline.FamilyFirst("eff_hand03")!=null ||
            TrinityTimeline.OneLetter("eff_eye01",TrinityTimeline.NativeJointNames)!=null) throw new Exception("SV locator spelling");
        if (!TrinityTimeline.CollapsedView(.02f,.3f,-.01f,0) || TrinityTimeline.CollapsedView(.6f,.1f,.2f,0) ||
            TrinityTimeline.CollapsedView(0,5,0,-1) || !TrinityTimeline.CollapsedView(-.005f,0,.235f,.999f)) throw new Exception("Menu camera clearance");
        if (!TrinityTimeline.CollapsedView(0,0,0,0) || !TrinityTimeline.CollapsedView(-.01f,0,-.04f,1) ||
            TrinityTimeline.CollapsedView(-2.08f,.89f,5.03f,.03f)) throw new Exception("Replacement camera clearance");
        if (MotionVariants.Extra("sleep01_loop")!=null || MotionVariants.Extra("jumpdown01_start")!=null ||
            MotionVariants.Extra("eye01")!=null || MotionVariants.Extra("wildshot02")!="extra.wildshot02")
            throw new Exception("Partial clip entered the standalone pool");
        if (MotionVariants.Eligible("ba10_waitA01","extra.sleep",false) ||
            MotionVariants.Eligible("attack","extra.rest",true) ||
            MotionVariants.Eligible("ba10_waitA01","kw50_eatC01",true) ||
            MotionVariants.Eligible("ba10_waitA01","extra.stance.extra.notice",false) ||
            !MotionVariants.Eligible("ba10_waitA01","extra.sleep",true) ||
            !MotionVariants.Eligible("ba10_waitB01","extra.search",false))
            throw new Exception("Extra action escaped its context");
        // A clip without an action that shows the rest pose is no take, neither while importing nor from an older import.
        {
            var body=new TrinityModel();
            for (int i=0;i<6;i++) body.Bones.Add(new TrinityModel.Bone{Name="Joint"+i,Parent=i-1,Rotation=new double[]{0,0,0,1},Translation=new double[3]});
            // every joint turned from the given share of the clip on
            TrinityMotion From(int frames,float share)
            {
                var motion=new TrinityMotion(frames,30);
                foreach (var bone in body.Bones)
                {
                    var values=new float[frames*4];
                    for (int i=0;i<frames;i++)
                    {
                        double half=i>=share*(frames-1) ? .3+.05*Math.Sin(i) : 0;
                        values[i*4]=(float)Math.Sin(half); values[i*4+3]=(float)Math.Cos(half);
                    }
                    motion.Bones[bone.Name]=new TrinityMotion.Track[]{null,new(values,4),null};
                }
                return motion;
            }
            var idle=From(61,0);
            foreach (var (slot,clip,stays) in new[]{("extra.archive",From(81,.9f),false),("extra.handheld",From(71,.6f),false),
                ("extra.archive",From(166,.1f),false),("extra.archive",From(82,.2f),true),("extra.archive",From(83,0),true),
                ("kw01_wait01",From(84,.9f),true),("extra.face01",From(85,0),false)})
                foreach (bool statue in new[]{false,true})
                {
                    var own=statue ? From(61,2) : idle;
                    bool kept=!MotionVariants.TestClip(slot,clip.Frames,MotionVariants.Posed(clip,body),MotionVariants.Posed(own,body).open);
                    var one=new MotionVariants();
                    one.Add(slot,clip);
                    using var file=new MemoryStream();
                    one.Write(file,new Dictionary<TrinityMotion,TrinityModel>{{clip,body}});
                    file.Position=0;
                    var again=MotionVariants.Read(file,body,1,new[]{own});
                    if (kept!=(stays || statue && slot!="extra.face01") || again.Groups.ContainsKey(slot)!=kept || again.Rested.Contains(slot)==kept)
                        throw new Exception($"{slot}, {clip.Frames} frames, statue {statue}: a take lost or a test clip kept");
                }
            if (MotionVariants.Extra("face01")!=null) throw new Exception("A face layer entered the standalone pool");
        }
        var sequence=Take(31,30,1,0);
        sequence.Next=Take(31,60,-1,.1f);
        sequence.Next.Next=Take(16,30,1,.2f);
        sequence.Next.Visibility["fin"]=new byte[]{1,2,3,4};
        var actions=new MotionVariants();
        if (!actions.Add("extra.eat",sequence) || !actions.Add("idle",a) || actions.Add("extra.eat",sequence))
            throw new Exception("Action lost a shared intro or duplicated a sequence");
        using var multi=new MemoryStream();
        actions.Write(multi,new Dictionary<TrinityMotion,TrinityModel>{{sequence,rig},{a,rig}});
        multi.Position=0;
        var restored=MotionVariants.Read(multi,rig,1,new[]{a}).Groups["extra.eat"].Single();
        var middle=restored.Section(1.25,out var midFrame);
        var end=restored.Section(1.5,out var endFrame);
        if (restored.Duration!=2 || middle!=restored.Next || middle.Visibility["fin"][2]!=3 ||
            midFrame!=15 || end!=middle.Next || endFrame!=0 || end.Next!=null)
            throw new Exception("Multipart action section, frame rate or visibility");
        var reactions=new MotionVariants();
        reactions.Add(MotionVariants.Damage,sequence);
        reactions.Add(MotionVariants.SecondDamage,c);
        if (reactions.Reaction(1)?.Sections().Count()!=3 || reactions.Reaction(2)!=c ||
            MotionVariants.Eligible("ba10_waitA01",MotionVariants.SecondDamage,true) ||
            !MotionVariants.Eligible(MotionVariants.Damage,MotionVariants.SecondDamage,false) ||
            MotionVariants.Eligible(MotionVariants.Damage,"extra.stun",false))
            throw new Exception("Damage cues must preserve compound reactions and isolate stun");
        reactions.Groups[MotionVariants.Damage].Insert(0,a);
        var hit=reactions.StartHisuiHit();
        if (reactions.Reaction(1)!=a || hit==null || hit.Sample(.5,out var hf)!=sequence || hf!=15 ||
            hit.Sample(3.25,out hf)!=sequence.Next || hf!=15 || hit.Done(10))
            throw new Exception("Hisui hit must select and hold the phased reaction across multiple loops");
        hit.Release(3.25);
        hit.Release(3.5);
        if (hit.Sample(3.5,out hf)!=sequence.Next.Next || hf!=7.5f || hit.Done(3.5) || !hit.Done(3.75))
            throw new Exception("Hisui release must enter the end take once at its own frame rate");
        var secondHit=reactions.StartHisuiHit();
        secondHit.Release(.25);
        if (secondHit.Sample(.75,out hf)!=sequence || secondHit.Sample(1,out hf)!=sequence.Next.Next || hf!=0 ||
            !secondHit.Done(1.5) || !hit.Done(3.75) || new MotionVariants().StartHisuiHit()!=null)
            throw new Exception("Early release must finish the start and never reuse an earlier hit clock");
        var stepVariants=new MotionVariants();
        stepVariants.Add("extra.step",a);
        if (stepVariants.StartHisuiHit(true)!=null || !stepVariants.Add(MotionVariants.StepOut,sequence) ||
            stepVariants.Add("extra.step",sequence) || stepVariants.StartHisuiHit()!=null ||
            MotionVariants.HisuiStep[1]!="0146_stepout01_loop")
            throw new Exception("A step-in or damage take cannot substitute for the phased step-out");
        var stepTake=stepVariants.StartHisuiHit(true);
        if (stepTake==null || stepTake.Sample(1.25,out hf)!=sequence.Next || hf!=15)
            throw new Exception("Step-out must hold the middle section while stepout_bool is set");
        stepTake.Release(1.25);
        if (stepTake.Sample(1.5,out hf)!=sequence.Next.Next || hf!=7.5f || !stepTake.Done(1.75))
            throw new Exception("Clearing stepout_bool must release the step-out once");
        var cycle=new MotionCycle(new Random(44));
        int last=-1;
        for (int pass=0;pass<10;pass++)
        {
            var seen=new HashSet<int>();
            for (int i=0;i<4;i++)
            {
                int pick=cycle.Pick("idle",4);
                if (pick==last || pick<0 || pick>=4 || !seen.Add(pick)) throw new Exception("Variant repeated early");
                last=pick;
                cycle.Pick("attack",2);
            }
        }
    }

    static void CrystalImport()
    {
        var typeSounds=new HashSet<string>();
        for (int move=622;move<=656;move+=2)
        {
            string path=UltraEffects.ZSoundName(move);
            if (!typeSounds.Add(path) || path!=UltraEffects.ZSoundName(move+1))
                throw new Exception("Wrong elemental Z soundtrack pairing");
        }
        if (!typeSounds.Contains("zelectric.bin")) throw new Exception("Lost existing Electric Z imports");
        // One tick ends between stereo frames. The attack must continue
        // exactly where the predecoded trainer portion stopped.
        using (var mix=new MemoryStream())
        {
            using (var pcm=new BinaryWriter(mix,System.Text.Encoding.UTF8,true))
                for (int i=0;i<2133;i++) { pcm.Write((short)i); pcm.Write((short)-i); }
            mix.Position=0;
            var intro=UltraEffects.ReadZGestureAudio(mix,1);
            var next=new float[2];
            UltraEffects.ReadZSamples(mix,next);
            if (intro.Length!=2132 || intro[^2]!=1065/32768f || intro[^1]!=-1065/32768f ||
                next[0]!=1066/32768f || next[1]!=-1066/32768f || mix.Position!=1067*4)
                throw new Exception("Prewarmed Z audio switched channels or skipped a stereo frame");
            var calledAudio=UltraEffects.ReadZGestureAudio(mix,2,1);
            if (calledAudio.Length!=2134 || calledAudio[0]!=next[0] || calledAudio[1]!=next[1] ||
                calledAudio[^2]!=2132/32768f || mix.Position!=mix.Length)
                throw new Exception("Called Z audio did not start at the absolute attack tick");
        }
        if (UltraEffects.ZScenePair(726,1)!=(990,991) || !UltraEffects.PlayableZCuts().Contains((726,1)) ||
            UltraEffects.ZSoundName(726)==UltraEffects.ZSoundName(726,1))
            throw new Exception("Totem Mimikyu needs its own cut and sound mix");
        if (UltraEffects.SignatureZVariant(726,778,1)!=0 || UltraEffects.SignatureZVariant(726,778,0)!=0 ||
            UltraEffects.SignatureZVariant(726,778,2)!=1 || UltraEffects.SignatureZVariant(726,778,3)!=1 ||
            UltraEffects.SignatureZVariant(726,25,2)!=0)
            throw new Exception("Busted Mimikyu plays the disguised Z seqs; only the Totem forms use 990/991");
        // Battle.cro's Z table: every signature Z-Move has a cut (Extreme Evoboost's is 968/969); the form picks
        // Necrozma's, Lycanroc's and Totem Kommo-o's own pairs.
        foreach (int move in new[]{698,700,702,703,719,724,725,727,728})
            if (!UltraEffects.PlayableZScene(move) || !UltraEffects.PlayableZCuts().Contains((move,0)))
                throw new Exception("Signature Z-Move "+move+" has no cut");
        if (UltraEffects.PlayableZScene(723) || UltraEffects.ZScenePair(702)!=(968,969) ||
            UltraEffects.ZScenePair(724,UltraEffects.SignatureZVariant(724,800,1))!=(1008,1009) ||
            UltraEffects.ZScenePair(724,UltraEffects.SignatureZVariant(724,791,0))!=(1006,1007) ||
            UltraEffects.ZScenePair(725,UltraEffects.SignatureZVariant(725,800,2))!=(1004,1005) ||
            UltraEffects.ZScenePair(727,UltraEffects.SignatureZVariant(727,745,2))!=(1000,1001) ||
            UltraEffects.ZScenePair(727,UltraEffects.SignatureZVariant(727,745,1))!=(998,999) ||
            UltraEffects.ZScenePair(728,UltraEffects.SignatureZVariant(728,784,1))!=(994,995) ||
            UltraEffects.ZScenePair(728,UltraEffects.SignatureZVariant(728,784,0))!=(992,993) ||
            UltraEffects.PlayableZCuts().Count()!=UltraEffects.PlayableZCuts().Distinct().Count() ||
            UltraEffects.PlayableZCuts().Any(c=>UltraEffects.PlayableZCuts().Any(d=>d!=c && UltraEffects.ZScenePair(c.move,c.variant)==UltraEffects.ZScenePair(d.move,d.variant))))
            throw new Exception("Signature Z cut does not follow Battle.cro's Z table");
        foreach (int move in UltraEffects.PlayableZScenes().Where(m=>m>657))
            if (!typeSounds.Add(UltraEffects.ZSoundName(move)))
                throw new Exception("Signature sound aliased another move");

        // Four nibbles use predictor zero and the next frame uses a
        // different gain. Verify signed high nibble, initial state and tail.
        var wave=new byte[54];
        wave[1]=8; wave[34]=5;
        wave[39]=0x1f; wave[40]=0x8f;
        wave[46]=0x11; wave[47]=0xf0;
        var samples=UltraEffects.DspSamples(wave,38,15,0);
        if (samples[0]!=6 || samples[1]!=5 || samples[2]!=-3 || samples[3]!=-4 || samples[14]!=-2)
            throw new Exception("Wrong Z sound predictor, nibble or frame boundary");
        wave[38]=0x80;
        try { UltraEffects.DspSamples(wave,38,15,0); throw new Exception("Bad DSP predictor accepted"); }
        catch (InvalidDataException) {}
        try { UltraEffects.DspSamples(wave,40,15,0); throw new Exception("Truncated DSP frame accepted"); }
        catch (InvalidDataException) {}
        // Audio cue IDs and unrelated scalar values are not bank indices.
        using var timeline=new MemoryStream();
        using var writer=new BinaryWriter(timeline);
        writer.Write(0x44534553); writer.Write(3); writer.Write(0); writer.Write(70);
        void Command(int code,int side,params int[] words)
        {
            writer.Write(2); writer.Write(50); writer.Write(side<<16); writer.Write(code<<16);
            foreach (var word in words) writer.Write(word);
        }
        Command(41,21,500,501,0,0,0,0,0,0,0,0,0);
        Command(71,0); // Optional effect group cleared before its first assignment.
        Command(69,0,6000,0,0,0);
        Command(10,0,1,1);
        Command(88,0,6001,1,0);
        Command(86,0,0x656d616e,0,0,0,0,0,0,0,4,0,0,0,0x3f800000);
        Command(91,0,39,0x656d616e,0,0,0,0,0,0,0,0);
        Command(50,0,6002,0,0,0,0);
        Command(51,0);
        Command(180,0,6000);
        Command(104,0,0xc0001,0,90,0,0,0);
        Command(167,0,0x694,0);
        Command(16,0,0,6001,6002,6003,6004,0,0);
        writer.Write(-1);
        var bytes=timeline.ToArray();
        var keys=new SortedSet<int>();
        UltraEffects.CollectZBanks(bytes,keys);
        if (UltraEffects.ZCommands(bytes)[0].Side!=21 ||
            !keys.SequenceEqual(new[]{500,501,6000,6001,6002,6003,6004}))
            throw new Exception("Lost or duplicated Z resource");
        try { UltraEffects.ZCommands(bytes.Take(bytes.Length-4).ToArray()); throw new Exception("Missing SESD terminator accepted"); }
        catch (InvalidDataException) {}
        if (UltraEffects.ZScenePair(622)!=(929,948) || UltraEffects.ZScenePair(623)!=(929,948) ||
            UltraEffects.ZScenePair(723)!=(1010,1011) || UltraEffects.ZScenePair(727,2)!=(1000,1001))
            throw new Exception("Wrong Z cut-in/attack selection");
        try { UltraEffects.ZScenePair(723,1); throw new Exception("Unknown rig accepted"); }
        catch (InvalidDataException) {}
        using var archive=new MemoryStream();
        using var packWriter=new BinaryWriter(archive);
        packWriter.Write(1); packWriter.Write(83);
        for (int id=929;id<=1011;id++)
        {
            packWriter.Write(id); packWriter.Write(bytes.Length); packWriter.Write(bytes);
        }
        packWriter.Write(keys.Count);
        foreach (int id in keys)
        {
            packWriter.Write(id); packWriter.Write(4); packWriter.Write(id);
        }
        archive.Position=0;
        using var reader=new BinaryReader(archive);
        var scene=new UltraEffects.ZScene(reader,723);
        var plan=new UltraEffects.ZTimeline(scene.Trainer,scene.Attack);
        var gestureOnly=new UltraEffects.ZTimeline(scene.Trainer,scene.Attack,true);
        if (!plan.PrewarmBanks().SequenceEqual(new[]{(69,6000),(50,6002)}) ||
            !gestureOnly.PrewarmBanks().SequenceEqual(plan.PrewarmBanks()))
            throw new Exception("Z gesture prefetch included an attack, effect child or inactive side");
        if (gestureOnly.Duration!=plan.AttackStart || gestureOnly.SoundDuration!=plan.Duration ||
            gestureOnly.StatusTextTick!=2 || gestureOnly.StartTick!=0 ||
            gestureOnly.Events.Count!=plan.Events.Count(c=>!c.AttackScript) || gestureOnly.Events.Any(c=>c.AttackScript))
            throw new Exception("A status Z gesture must retain the trainer cues and stop before the attack");
        var follow=new UltraEffects.ZTimeline(scene.Trainer,scene.Attack,called:true);
        if (follow.Events.Any(c=>!c.AttackScript && c.Code is 50 or 69) ||
            !follow.PrewarmBanks().SequenceEqual(new[]{(69,6000),(50,6002)}))
            throw new Exception("Called attack kept expired gesture media or lost its attack banks");
        timeline.Position=timeline.Length-4;
        Command(41,0,500,501,0,0,0,0,0,0,0,0,0);
        Command(41,0,500,502,0,0,0,0,0,0,0,0,0);
        writer.Write(-1);
        var heldCamera=new UltraEffects.ZTimeline(timeline.ToArray(),bytes,called:true);
        if (!heldCamera.PrewarmBanks().SequenceEqual(new[]{(41,502),(69,6000),(50,6002)}) ||
            heldCamera.FirstVisible(1)!=2)
            throw new Exception("Called Z attack lost the incoming camera or visibility state");
        if (follow.StartTick!=plan.AttackStart || follow.SoundDuration!=plan.Duration ||
            follow.Duration!=plan.Duration || plan.StartTick!=0 ||
            !follow.Events.Any(c=>c.AttackScript && c.Start==follow.StartTick+2))
            throw new Exception("A called Z attack must skip the gesture without shifting its sound or cue clocks");
        var models=plan.Events.Where(c=>c.Code==69).ToArray();
        var particles=plan.Events.Where(c=>c.Code==50).ToArray();
        if (plan.FirstVisible(1)!=2 || plan.AttackStart!=70 || plan.Duration!=140 || plan.Events.Any(c=>c.Side==21) ||
            models.Length!=2 || particles.Length!=2 || !models[0].Keys.Select(k=>k.Code).SequenceEqual(new[]{88,86,91}) ||
            models[1].Keys[1].Socket!="name" || models[1].Keys[1].Number(12)!=1 ||
            models[1].Keys[2].Socket!="name" ||
            models[1].Keys.Any(k=>k.Start!=72) || particles[0].Keys.Single().Code!=51 ||
            particles[1].Start!=72 || particles[1].End!=120 || particles[1].Keys.Single().Start!=72)
            throw new Exception("Z cut leaked a group, side or clock");
        if (UltraEffects.ZScenePair(646)!=(941,960) || UltraEffects.ZScenePair(647)!=(941,960))
            throw new Exception("Electric damage classes diverged");
        if (BitConverter.ToInt32(scene.Bank(6003),0)!=6003 || !scene.Attack.SequenceEqual(bytes))
            throw new Exception("Incorrect bank seek");
        using (var reopened=new BinaryReader(new MemoryStream(archive.ToArray())))
        {
            var prepared=new UltraEffects.ZScene(reopened,scene);
            if (BitConverter.ToInt32(prepared.Bank(6004),0)!=6004 || reopened.BaseStream.Position==0 ||
                !prepared.Trainer.SequenceEqual(bytes) || !prepared.Attack.SequenceEqual(bytes))
                throw new Exception("Prewarmed Z index did not use the new scene stream");
        }
        archive.SetLength(archive.Length-1);
        archive.Position=0;
        try { new UltraEffects.ZScene(reader,723); throw new Exception("Truncated dependency accepted"); }
        catch (InvalidDataException) {}
        var basic=new byte[84];
        var alternate=new byte[84];
        var empty=new byte[84];
        basic[32]=2;
        BitConverter.GetBytes((ushort)810).CopyTo(basic,28);
        BitConverter.GetBytes((ushort)794).CopyTo(alternate,76);
        BitConverter.GetBytes((ushort)27).CopyTo(alternate,78);
        BitConverter.GetBytes((ushort)695).CopyTo(alternate,80);
        byte[] Personal(int index)=>index==42 ? basic : index==810 ? alternate : empty;
        var signatures=UltraEffects.Signatures(Personal);
        if (signatures.Count!=1 || signatures[0].Species!=42 || signatures[0].Form!=1 ||
            signatures[0].Item!=794 || signatures[0].Move!=27 || signatures[0].Result!=695)
            throw new Exception("Signature move leaked to the base form");
        foreach (int bad in new[]{795,807,65535})
        {
            BitConverter.GetBytes((ushort)bad).CopyTo(alternate,76);
            try { UltraEffects.Signatures(Personal); throw new Exception("Non-crystal slot accepted"); }
            catch (InvalidDataException) {}
        }
        // One synthetic pair exercises both damage classes with independently
        // stored power values. A status move has only a Z effect byte.
        const int moves=729, start=8+4*moves;
        var pack=new byte[start+40*moves];
        pack[0]=(byte)'W'; pack[1]=(byte)'D';
        BitConverter.GetBytes((ushort)moves).CopyTo(pack,2);
        for (int i=0;i<=moves;i++) BitConverter.GetBytes(start+40*i).CopyTo(pack,4+4*i);
        for (int i=0;i<2;i++)
        {
            int attack=start+40*(i+1),upgrade=start+40*(622+i);
            pack[attack+2]=pack[upgrade+2]=(byte)(1+i);
            BitConverter.GetBytes((ushort)622).CopyTo(pack,attack+30);
            pack[attack+32]=(byte)(130+i);
            pack[upgrade+3]=pack[upgrade+5]=1;
        }
        pack[start+40*3+33]=5;
        var status=new System.Collections.Generic.List<(int move,int effect)>();
        if (!UltraEffects.ZPowers(pack,status).SequenceEqual(new[]{(1,622,130),(2,623,131)}))
            throw new Exception("Damage and status Z metadata must remain distinct");
        if (!status.SequenceEqual(new[]{(3,5)})) throw new Exception("Lost status Z effect");
        pack[start+40*3+33]=31;
        try { UltraEffects.ZPowers(pack); throw new Exception("Unknown status effect accepted"); }
        catch (InvalidDataException) {}
        pack[start+40*3+33]=5;
        pack[start+40*623+2]=1;
        try { UltraEffects.ZPowers(pack); throw new Exception("Wrong category accepted"); }
        catch (InvalidDataException) {}
        if (UltraEffects.ReadSignatures(null).Count!=0)
            throw new Exception("Missing companion archive must leave crystals untouched");
    }

    // A break right after a tag: BDSP ends the line with an empty text word, never on the tag word itself.
    static void TagLineBreak()
    {
        ushort[] line = { 16, 2, 0x102, 0, ' ', 'x', ' ', 16, 2, 0x107, 1, '\n', 'y', 0 };
        var template = new System.Collections.Generic.Dictionary<string, object>();
        var row = MegaMessages.ConvertLine(line, "TEST", 0, template, 10);
        var words = ((System.Collections.Generic.List<object>)row["wordDataArray"]).ConvertAll(w => (System.Collections.Generic.Dictionary<string, object>)w);
        string shape = string.Join(" ", words.ConvertAll(w => $"{w["patternID"]}/{w["eventID"]}/{w["str"]}"));
        if (shape != "5/0/ 0/0/ x  5/0/ 7/1/ 0/7/y")
            throw new Exception("Line break after a tag word: " + shape);
    }

    // A line's control codes, in made-up text: 0xBE00 before a break scrolls, 0xBE01 at the end is dropped, 0xBD06 makes the line one the
    // window may join; a furigana mark gives the reading in kana and the kanji elsewhere; 0x1102 has four endings.
    static void LineControl()
    {
        (string text, int joined) Shape(ushort[] line, bool kana = false, int grammar = 0)
        {
            var template = new System.Collections.Generic.Dictionary<string, object> {
                ["styleInfo"] = new System.Collections.Generic.Dictionary<string, object> { ["controlID"] = 0 } };
            var row = MegaMessages.ConvertLine(line, "TEST", 0, template, 10, grammar: grammar, kana: kana);
            var tags = (System.Collections.Generic.List<object>)row["tagDataArray"];
            string text = string.Concat(((System.Collections.Generic.List<object>)row["wordDataArray"]).ConvertAll(o =>
            {
                var w = (System.Collections.Generic.Dictionary<string, object>)o;
                var endings = (int)w["patternID"] != 5 ? "" : string.Join("|", (System.Collections.Generic.List<object>)
                    ((System.Collections.Generic.Dictionary<string, object>)tags[(int)w["tagIndex"]])["tagWordArray"]);
                return endings + w["str"] + "<" + w["eventID"] + ">";
            }));
            return (text, (int)((System.Collections.Generic.Dictionary<string, object>)row["styleInfo"])["controlID"]);
        }
        var got = (Shape(new ushort[] { 16, 2, 0xbd06, 0, 'a', '\n', 'b', 16, 1, 0xbe00, '\n', 'c', 16, 1, 0xbe01, 0 }),
            Shape(new ushort[] { 16, 7, 0xff01, 1, 3, 'K', 'x', 'y', 'z', 'K', 'e', 0 }, kana: true),
            Shape(new ushort[] { 16, 7, 0xff01, 1, 3, 'K', 'x', 'y', 'z', 'K', 'e', 0 }),
            Shape(new ushort[] { 16, 2, 0x102, 0, 16, 4, 0x1102, 0, 0x0101, 0x0201, 'p', 'q', 'r', 's', 't', '!', 0 }, grammar: 0x15));
        if (got != (("a<1>b<4>c<7>", 1), ("xyze<7>", 0), ("Ke<7>", 0), ("<0>p|q|r|st<0>!<7>", 0)))
            throw new Exception("Line control codes: " + got);

        ushort[] turned = { 16, 2, 0x102, 1, 16, 2, 0x1900, 1, 'a', 16, 2, 0x102, 0, 0 }, right = { 16, 2, 0x102, 0, 'a', 16, 2, 0x102, 1, 0 };
        MegaMessages.TatsugiriFirst(turned);
        MegaMessages.TatsugiriFirst(right);
        if (turned[3] != 0 || turned[7] != 0 || turned[12] != 1 || right[3] != 0 || right[8] != 1) throw new Exception("Commander's two names");

        // two rows a page: soft breaks are joined and the line is filled again with the widest names (here 100 a name, 10 a letter, 960 a row);
        // a language without them scrolls its third row where it stands
        System.Collections.Generic.Dictionary<string, object> Tall(int first)
        {
            var words = new System.Collections.Generic.List<object>();
            void Word(int tag, string str, int e) => words.Add(new System.Collections.Generic.Dictionary<string, object> {
                ["patternID"] = tag < 0 ? 0 : 5, ["eventID"] = e, ["tagIndex"] = tag, ["tagValue"] = 0f, ["str"] = str, ["strWidth"] = tag < 0 ? 10.0 * str.Length : -1.0 });
            Word(0, "", 0); Word(-1, new string('a', first), 1); Word(-1, "b", 1); Word(-1, "c", 1); Word(-1, new string('d', 60), 1); Word(-1, new string('e', 60), 7);
            return new System.Collections.Generic.Dictionary<string, object> { ["labelName"] = "T", ["wordDataArray"] = words,
                ["styleInfo"] = new System.Collections.Generic.Dictionary<string, object> { ["controlID"] = 0 },
                ["tagDataArray"] = new System.Collections.Generic.List<object> { new System.Collections.Generic.Dictionary<string, object> {
                    ["groupID"] = 1, ["tagID"] = 2, ["tagWordArray"] = new System.Collections.Generic.List<object>() } } };
        }
        // (a mark that French sets apart goes with its word: 94 letters would leave room for " !" only on the next row)
        var french = Tall(30);
        ((System.Collections.Generic.List<object>)french["wordDataArray"]).RemoveRange(1, 5);
        foreach (string str in new[] { new string('a', 40), new string('b', 24) + " !" })
            ((System.Collections.Generic.List<object>)french["wordDataArray"]).Add(new System.Collections.Generic.Dictionary<string, object> {
                ["patternID"] = 0, ["eventID"] = str[0] == 'a' ? 1 : 7, ["tagIndex"] = -1, ["tagValue"] = 0f, ["str"] = str, ["strWidth"] = 10.0 * str.Length });
        MegaMessages.FitRows(new System.Collections.Generic.List<object> { french }, "French", new System.Collections.Generic.Dictionary<int, double> { [2] = 300 },
            new System.Collections.Generic.HashSet<string> { "T" });
        string marks = string.Concat(((System.Collections.Generic.List<object>)french["wordDataArray"]).ConvertAll(o => {
            var w = (System.Collections.Generic.Dictionary<string, object>)o; return w["str"] + ((int)w["eventID"] == 1 ? "/" : ""); }));
        if (marks != new string('a', 40) + "/" + new string('b', 24) + " !") throw new Exception("A mark on the row of its word: " + marks);
        foreach (var (language, want) in new[] { ("English", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaa b c<1>D<4>E<7>"), ("JPN", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaa<1>b<4>c<4>D<4>E<7>") })
        {
            var row = Tall(30);
            if (MegaMessages.Rows(row) != 5) throw new Exception("Rows of a page");
            MegaMessages.FitRows(new System.Collections.Generic.List<object> { row }, language, new System.Collections.Generic.Dictionary<int, double> { [2] = 300 });
            string text = string.Concat(((System.Collections.Generic.List<object>)row["wordDataArray"]).ConvertAll(o => {
                var w = (System.Collections.Generic.Dictionary<string, object>)o; return w["str"] + ((int)w["eventID"] == 0 ? "" : "<" + w["eventID"] + ">"); }));
            text = text.Replace(new string('d', 60), "D").Replace(new string('e', 60), "E");
            if (text != want || MegaMessages.Rows(row) > 2) throw new Exception("Two rows a page, " + language + ": " + text);
        }
    }

    // Grammar variables become BDSP's grammar tags, as its own labels encode them: a French article (0x14xx) and the form
    // 0x1002 forces, a plural form (0x11xx) with its endings, a Korean particle (0x1900). Made-up text.
    static void GrammarTags()
    {
        string Shape(ushort[] line, int grammar)
        {
            var template = new System.Collections.Generic.Dictionary<string, object>();
            var row = MegaMessages.ConvertLine(line, "TEST", 0, template, 10, grammar: grammar);
            var tags = ((System.Collections.Generic.List<object>)row["tagDataArray"]).ConvertAll(t => (System.Collections.Generic.Dictionary<string, object>)t);
            var words = ((System.Collections.Generic.List<object>)row["wordDataArray"]).ConvertAll(w => (System.Collections.Generic.Dictionary<string, object>)w);
            return string.Join(" ", words.ConvertAll(w =>
            {
                if ((int)w["patternID"] != 5) return (string)w["str"];
                var t = tags[(int)w["tagIndex"]];
                return $"{{{t["groupID"]}/{t["tagID"]}/{t["tagIndex"]}/{t["tagPatternID"]}/{t["forceArticle"]}/{t["tagParameter"]}/{t["forceGrmID"]}/" +
                    string.Join("|", (System.Collections.Generic.List<object>)t["tagWordArray"]) + "}";
            }));
        }
        ushort[] french = { 16, 1, 0x1002, 16, 2, 0x1401, 0, 16, 2, 0x102, 0, ' ', 'a', 16, 3, 0x1101, 0, 0x0300, 'b', 'c', 'd', 'e', 0 };
        string got = Shape(french, MegaMessages.GrammarGroup("French"));
        if (got != "{20/4/-1/5/1/0/3/} {1/2/0/0/0/0/3/}  a {20/1/-1/5/0/0/0/|bcd} e")
            throw new Exception("French article lost: " + got);
        ushort[] korean = { 16, 2, 0x102, 0, 16, 2, 0x1900, 3, ' ', 'a', 0 };
        got = Shape(korean, MegaMessages.GrammarGroup("Korean"));
        if (got != "{1/2/0/0/0/0/0/} {25/0/-1/5/0/3/0/}  a")
            throw new Exception("Korean particle lost: " + got);
    }

    // Lustre extension (option mega.znew): the base power -> Z power steps and the groups come from Ultra Sun's own rows.
    static void ZStepDerivation()
    {
        const int moves=729, start=8+4*moves;
        var pack=new byte[start+40*moves];
        pack[0]=(byte)'W'; pack[1]=(byte)'D';
        BitConverter.GetBytes((ushort)moves).CopyTo(pack,2);
        for (int i=0;i<=moves;i++) BitConverter.GetBytes(start+40*i).CopyTo(pack,4+4*i);
        int upgrade=start+40*622;
        pack[upgrade+2]=pack[upgrade+3]=pack[upgrade+5]=1;
        void Move(int id,int basis,int z,int hits=0)
        {
            int at=start+40*id;
            pack[at+2]=1; pack[at+3]=(byte)basis; pack[at+7]=(byte)hits; pack[at+32]=(byte)z;
            BitConverter.GetBytes((ushort)622).CopyTo(pack,at+30);
        }
        Move(10,40,100); Move(11,40,100); Move(12,40,120);      // one 40 off the steps (Mega Drain's case)
        Move(13,60,120); Move(14,65,120); Move(15,90,175); Move(16,90,175);
        Move(17,180,220);                                         // a lone base power above the next ones (V-create's case)
        Move(18,200,200); Move(19,250,200);
        Move(20,25,140,0x52); Move(21,25,140,0x52);               // 2-5 hits, one answer
        Move(22,50,100,0x22); Move(23,50,180,0x22);               // 2 hits, two answers
        Move(378,1,190); Move(462,1,190);                         // Hard Press's group agrees
        Move(162,1,100); Move(717,1,160);                         // Ruination's does not
        var derived=new UltraEffects.ZSteps();
        UltraEffects.DeriveZSteps(pack,UltraEffects.ZPowers(pack),derived);
        string log=string.Join("\n",derived.Log);
        if (!derived.Steps.SequenceEqual(new[]{(40,100),(60,120),(90,175),(200,200)}) || derived.Step(25)!=100 ||
            derived.Step(85)!=120 || derived.Step(180)!=175 || derived.Step(255)!=200)
            throw new Exception("Z steps: "+string.Join(" ",derived.Steps));
        if (!derived.Hits.SequenceEqual(new[]{(25,2,5,140)}) || !derived.Variable.SequenceEqual(new[]{(912,190)}))
            throw new Exception("Z groups: "+string.Join(" ",derived.Hits)+" / "+string.Join(" ",derived.Variable));
        foreach (string expected in new[]{"move 12, base power 40, Z power 120","move 17, base power 180, Z power 220",
                     "move 23, base power 50, 2-2 hits, Z power 180","group 50 x 2-2 has no single Z power","Ruination (877) has no Z-Move",
                     "Pika Papow (732) has no Z-Move"})
            if (!log.Contains(expected)) throw new Exception("Z step log misses \""+expected+"\":\n"+log);
        // The newest values win: a row on the steps follows its move's power now, a multi-hit row its group's value for the new
        // power per hit; Ultra Sun's exceptions, variable-power rows and unchanged moves keep their value.
        var now=new Dictionary<int,int>{ [10]=60, [12]=90, [17]=120, [20]=25, [21]=50, [13]=60, [378]=80 };
        var rebased=UltraEffects.Rebase(UltraEffects.ZPowers(pack),derived,id=>now.GetValueOrDefault(id))
            .ToDictionary(r=>r.move,r=>r.power);
        if (rebased[10]!=120 || rebased[12]!=120 || rebased[17]!=220 || rebased[13]!=120 || rebased[20]!=140 ||
            rebased[21]!=140 || rebased[378]!=190 || rebased[11]!=100)
            throw new Exception("Z rebase: "+string.Join(" ",rebased.OrderBy(p=>p.Key).Select(p=>p.Key+"="+p.Value)));
        if (!string.Join("\n",derived.Log).Contains("Move 10: power 40 in Ultra Sun, 60 now; Z power 100 -> 120"))
            throw new Exception("Z rebase log:\n"+string.Join("\n",derived.Log));
        // Later multi-hit moves: the agreeing group (matched), else the step per hit; only damaging moves above 728, no Max Move.
        if (derived.MultiHit(25,2,5,out bool matched)!=140 || !matched || derived.MultiHit(50,2,2,out matched)!=100 || matched ||
            derived.MultiHit(20,3,3,out matched)!=100 || matched)
            throw new Exception("Multi-hit: match, else plain step");
        int before=derived.Log.Count;
        derived.LogMultiHit(new[]{(799,1,25,2,5),(751,1,50,2,2),(760,1,10,2,2),(901,0,0,2,2),(42,1,25,2,5),(879,2,100,0,0)});
        if (!derived.Log.Skip(before).SequenceEqual(new[]{"Multi-hit move 751 (50 x 2-2): Z power 100, step",
                "Multi-hit move 799 (25 x 2-5): Z power 140, matched"}))
            throw new Exception("Multi-hit log: "+string.Join(" | ",derived.Log.Skip(before)));
    }

    // No title is required: each transformation comes from the first supplied title that has it (Z-A, Ultra Sun, Let's Go).
    static void MegaMerge()
    {
        MegaRule Rule(int species, int to, int item) => new MegaRule { Species = species, To = to, Item = item, Values = new int[13] };
        var merged = MegaSources.Merge(null, new() { Rule(6, 1, 660), Rule(6, 2, 678), Rule(382, 1, 535) }, new() { Rule(6, 1, 1), Rule(3, 1, 659) });
        if (string.Join(" ", merged.ConvertAll(r => $"{r.Species}/{r.To}:{r.Item}")) != "6/1:660 6/2:678 382/1:535 3/1:659")
            throw new Exception("Mega rules across titles");
        if (MegaSources.Merge(null, null).Count != 0 || UltraEffects.UltraMega(null).Count != 0)
            throw new Exception("Mega rules without a title");
    }

    // A cosmetic form (official stats, types and abilities equal to its base's) follows its base form where Luminescent left the
    // form's group alone; an edit made on the form itself stays; a form that differs officially is not cosmetic.
    static void CosmeticForms()
    {
        string[] stats = NatDexTables.Stats;
        Row Mon(int id,int s,int[] st,int[] types,int[] ab,int max=1,int index=0)
        {
            var r = new Row { ["id"]=id, ["monsno"]=s, ["gra_no"]=s, ["form_max"]=max, ["form_index"]=index, ["valid_flag"]=1, ["formNo"]=0,
                ["ar"]=Array.Empty<ushort>() };
            for (int j=0;j<6;j++) r[stats[j]]=st[j];
            r["type1"]=types[0]; r["type2"]=types[1];
            r["tokusei1"]=ab[0]; r["tokusei2"]=ab[1]; r["tokusei3"]=ab[2];
            return r;
        }
        int[] S(int x) => Enumerable.Repeat(x,6).ToArray();
        var data = new Dictionary<string,Row>();
        foreach (var t in MegaImport.Aligned)
        {
            var rows = Enumerable.Range(0,494).Select(i=>(object)Mon(i,i,S(1),new[]{0,0},new[]{1,1,1})).ToList();
            // base: Luminescent changed its abilities and level-up list
            rows[2] = Mon(2,2,S(50),new[]{12,12},new[]{9,31,206},4,494);
            // cosmetic, left alone: Shield's abilities
            rows.Add(Mon(494,2,S(50),new[]{12,12},new[]{9,9,31}));
            // cosmetic, its type and (empty) level-up list edited on the form itself
            rows.Add(Mon(495,2,S(50),new[]{12,9},new[]{9,9,31}));
            // officially different (other stats)
            rows.Add(Mon(496,2,S(70),new[]{12,12},new[]{9,9,31}));
            ((Row)rows[2])["ar"] = new List<object>{1,33,5,84};
            ((Row)rows[494])["ar"] = new List<object>{1,33};
            data[t.table] = new Row { [t.rows]=rows };
        }
        data["ItemTable"] = new Row { ["WazaMachine"]=new List<object>() };
        var tables = new NatDexTables(data,new(),new());
        OfficialRow Off(int x,int[] types) => new OfficialRow { Stats=S(x), Types=types, Abilities=new[]{9,9,31},
            LevelUp=new List<(int,int)>{(1,33)} };
        var shield = new Dictionary<(int,int),OfficialRow> {
            [(2,0)]=Off(50,new[]{12,12}), [(2,1)]=Off(50,new[]{12,12}), [(2,2)]=Off(50,new[]{12,12}), [(2,3)]=Off(70,new[]{12,12}) };
        var log = tables.Newest(new Dictionary<(int,int),OfficialRow>(),shield);
        int Get(int i,string k) => NatDexTables.N(tables.Personal(i),k);
        string Moves(int i) => string.Join(",",((System.Collections.IEnumerable)((Row)((List<object>)data["WazaOboeTable"]["WazaOboe"])[i])["ar"]).Cast<object>());
        if (Get(494,"tokusei2")!=31 || Get(494,"tokusei3")!=206 || Moves(494)!="1,33,5,84" || Get(495,"type2")!=9 ||
            Get(495,"tokusei3")!=206 || Moves(495)!="" || Get(496,"tokusei3")!=31 || Get(496,"basic_hp")!=70 ||
            !log.SequenceEqual(new[]{"#2/1 cosmetic form follows #2/0: abilities level-up","#2/2 cosmetic form follows #2/0: abilities"}))
            throw new Exception("Cosmetic forms: "+string.Join(" | ",log));
        shield[(2,3)].Height=170;
        shield[(2,3)].Weight=1200;
        tables.Apply(new[]{(2,1),(2,3)},shield);
        if (Get(496,"height")!=170 || Get(496,"weight")!=1200 || tables.Personal(494).ContainsKey("height"))
            throw new Exception("A form's own height and weight");
    }

    // Male Basculegion takes Violet's stats and abilities, each only while it still equals Luminescent's Basculin.
    static void BasculinsRow()
    {
        string[] abilities = { "tokusei1","tokusei2","tokusei3" };
        int[] basculin = { 1,2,3,4,5,6, 10,10, 21,22,23 };
        var violet = new OfficialRow { Stats=new[]{9,8,7,6,5,4}, Types=new[]{10,7}, Abilities=new[]{31,22,23} };
        Row Mon(int[] stats,int[] own)
        {
            var r = new Row { ["type1"]=10, ["type2"]=7, ["height"]=300 };
            for (int j=0;j<6;j++) r[NatDexTables.Stats[j]] = stats[j];
            for (int j=0;j<3;j++) r[abilities[j]] = own[j];
            return r;
        }
        string Show(Row r) => string.Join(",",NatDexTables.Stats.Concat(abilities).Append("type2").Append("height").Select(k=>NatDexTables.N(r,k)));
        var same = basculin.Take(6).ToArray(); var theirs = basculin.Skip(8).ToArray();
        var slip = Mon(same,theirs); var stats = Mon(new[]{1,2,3,4,5,7},theirs); var fixedRow = Mon(new[]{9,8,7,6,5,4},new[]{31,22,23});
        if (NatDexTables.StillBasculin(slip,basculin,violet)!="stats and abilities" || Show(slip)!="9,8,7,6,5,4,31,22,23,7,300" ||
            NatDexTables.StillBasculin(stats,basculin,violet)!="abilities" || Show(stats)!="1,2,3,4,5,7,31,22,23,7,300" ||
            NatDexTables.StillBasculin(fixedRow,basculin,violet)!=null)
            throw new Exception("Male Basculegion: "+Show(slip)+" | "+Show(stats));
    }

    // Luminescent-style stats for rows it does not have (the analysis rebalance.py reference's outputs).
    static void LumiStyleBuff()
    {
        foreach (var (o,want) in new[]{
            (new[]{48,72,48,72,48,48}, new[]{58,92,53,92,53,83}),
            (new[]{60,79,92,52,86,35}, new[]{65,94,97,52,91,50}),
            (new[]{100,100,100,100,100,100}, new[]{100,100,100,100,100,100}),
            (new[]{250,10,10,10,10,10}, new[]{255,35,20,35,20,50}) })
        {
            var got = NatDexTables.Buff(o);
            if (!got.SequenceEqual(want)) throw new Exception("Luminescent-style buff "+string.Join(" ",got));
        }
        // who: final evolutions under 580 with a catch rate above 3; never Terapagos (Normal), Palafin (Zero) or the exempt species
        if (!NatDexTables.GetsBuff(918,0,45,404,false) || !NatDexTables.GetsBuff(900,0,45,579,false) ||
            NatDexTables.GetsBuff(900,0,45,580,false) || NatDexTables.GetsBuff(900,0,3,400,false) ||
            NatDexTables.GetsBuff(917,0,45,400,true) || NatDexTables.GetsBuff(900,0,45,400,null) ||
            NatDexTables.GetsBuff(1024,0,255,450,false) || NatDexTables.GetsBuff(964,0,45,457,false) ||
            !NatDexTables.GetsBuff(1024,1,255,450,false) || NatDexTables.GetsBuff(132,0,35,288,false))
            throw new Exception("Luminescent-style buff selection");
    }

    static void RegistryRecovery()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        string data=Path.Combine(root,"data");
        Directory.CreateDirectory(root);
        try
        {
            DataPlaces.Cache=data;
            File.WriteAllText(data,"blocked");
            try { using (GpuProgramIds.Hold()) { } throw new Exception("Invalid registry directory accepted"); }
            catch (IOException) { }
            File.Delete(data);
            string path=Path.Combine(data,GpuProgramIds.FileName);
            bool Free() { try { using (File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) return true; } catch (IOException) { return false; } }
            using (GpuProgramIds.Hold())
            {
                GpuProgramIds.Claim(10,1);
                using (GpuProgramIds.Hold()) { }                     // (an import inside a job that holds it)
                if (Free()) throw new Exception("Another window could add numbers this one would not know");
            }
            if (!Free()) throw new Exception("The registry stays open after the import: another window cannot import");
            // another window has it: told in words, and nothing is held after that
            using (File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                try { using (GpuProgramIds.Hold()) { } throw new Exception("A registry in use by another window was opened"); }
                catch (IOException x) when (x.Message.Contains("another window")) { }
            using (var stream=File.Open(path,FileMode.Append)) stream.WriteByte(2);
            using (GpuProgramIds.Hold())
                if (GpuProgramIds.Claim(10,2) || !GpuProgramIds.Claim(20,3))
                    throw new Exception("Incomplete registry record lost the prior claim");
            if (new FileInfo(path).Length!=24) throw new Exception("Torn registry record not truncated");
        }
        finally { Directory.Delete(root,true); }
    }

    static void StreamedOutfit()
    {
        var bundle=new UnityFs();
        bundle.Entries.Add(new ArchiveEntry{Name="mesh.resS",Data=new byte[]{1,2,3,4}});
        var stream=new Row{["path"]="archive:/mesh/mesh.resS",["offset"]=1UL,["size"]=2U};
        var mesh=new Row{["m_StreamData"]=stream,["m_VertexData"]=new Row{["m_DataSize"]=Array.Empty<byte>()}};
        if (!TrainerSkin.VertexBytes(mesh,bundle).SequenceEqual(new byte[]{2,3}))
            throw new Exception("Wrong trainer vertex stream");
        stream["offset"]=long.MaxValue;
        try { TrainerSkin.VertexBytes(mesh,bundle); throw new Exception("Invalid vertex range accepted"); }
        catch (InvalidDataException) { }
    }

    // The names the import adds stand on the place of their number, with and without a row that is no move at the end (Luminescent's Cancel).
    static void NameTables()
    {
        static Row Name(int at,string label,string text) => new() { ["labelIndex"]=at, ["arrayIndex"]=at, ["labelName"]=label, ["text"]=text };
        foreach (int cancels in new[]{0,1,2})
        {
            var names=Enumerable.Range(0,827).Select(i=>(object)Name(i,"WAZANAME_"+i.ToString("D3"),"old "+i)).ToList();
            for (int i=0;i<cancels;i++) names.Add(Name(names.Count,"WAZANAME_CANCEL"+(i==0 ? "" : "_"+i+"X"),"Cancel"));
            var models=new List<string>();
            NatDexMoves.Extend(names,"wazaname",919,(id,label,model)=>{ models.Add((string)model["labelName"]); return Name(id,label,"new "+id); });
            if (names.Count!=920+cancels || models.Count!=93 || models[0]!="WAZANAME_826") throw new Exception("Move names: "+names.Count+" rows, first after "+models[0]);
            for (int i=0;i<names.Count;i++)
            {
                var row=(Row)names[i];
                string want=i<827 ? "old "+i : i<920 ? "new "+i : "Cancel";
                if ((string)row["text"]!=want || i<920 && (string)row["labelName"]!="WAZANAME_"+i.ToString("D3") ||
                    i>=920 && !((string)row["labelName"]).StartsWith("WAZANAME_CANCEL",StringComparison.Ordinal) ||
                    Convert.ToInt32(row["arrayIndex"])!=i || Convert.ToInt32(row["labelIndex"])!=i)
                    throw new Exception("Move name "+i+" with "+cancels+" other rows: "+row["labelName"]+" "+row["text"]);
            }
            NatDexMoves.Extend(names,"wazaname",919,(id,_,_)=>throw new Exception("Move name "+id+" added twice"));
        }
    }

    internal static void Run()
    {
        RegistryRecovery();
        StreamedOutfit();
        CrystalImport();
        ZStepDerivation();
        ZMoveChecks.Run();
        ZMoveChecks.NewMoves();
        GimmickChoiceChecks.Run();
        TagLineBreak();
        LineControl();
        // the ability tables' labels skip a number, a move description's have an extra line: the first go by place, the others by label
        var abilities = NatDexLabels.Numbered(new[] { "TOKUSEI_000", "TOKUSEI_001", "TOKUSEI_003", "msg_tokusei_max" }, null, true);
        var moves = NatDexLabels.Numbered(new[] { "WAZAINFO_000", "WAZAINFO_000_01", "WAZAINFO_001" }, null, false);
        if (abilities.Count != 3 || abilities[(2, -1)] != 2 || moves[(0, -1)] != 0 || moves[(0, 1)] != 1 || moves[(1, -1)] != 2)
            throw new Exception("Lines by place or by label");
        GrammarTags();
        MegaMerge();
        for (int mask=0;mask<4;mask++)
        {
            string body=$"pm1120_{11+mask}_00";
            var active=NatDexMoveMedia.ActiveMaskFolder(1017,mask,body);
            if (active!=$"pm1120_{15+mask}_00" ||
                !NatDexMoveMedia.LocatorPath(active).EndsWith($"/locators/{active}_00000_eff.trskl",StringComparison.Ordinal) ||
                NatDexMoveMedia.ActiveMaskFolder(1017,mask+4,body)!=null ||
                NatDexMoveMedia.ActiveMaskFolder(1017,mask,"pm1120_11_99")!=null ||
                NatDexMoveMedia.ActiveMaskFolder(1024,mask,body)!=null)
                throw new Exception("An active mask needs its own effect rig and the correct body");
        }
        CosmeticForms();
        LumiStyleBuff(); BasculinsRow();
        AnimationVariants();
        TakesOnOtherSkeletons();
        if (!TrinityParticles.EffectPart("mesh","mesh__VFXshader") ||
            TrinityParticles.EffectPart("mesh","helper__plain") ||
            TrinityParticles.EffectPart("mesh","mesh2__VFXshader"))
            throw new Exception("Wrong draw surface");
        if (!TrinityTimeline.MoveCondition("PokeAnimeState","Poke2Water",true,false,targetStance:1) ||
            TrinityTimeline.MoveCondition("PokeAnimeState","Poke2Ground",true,false,targetStance:2) ||
            TrinityTimeline.MoveCondition("PokeAnimeState","Poke2Sky",true,false))
            throw new Exception("Defender stance condition");
        if (!NatDexMoveMedia.TimelinePath(865,2).EndsWith("_3.trtml",StringComparison.Ordinal) ||
            NatDexMoveMedia.TimelinePath(865,3)!=null)
            throw new Exception("Hit timeline selection");
        if (NatDexMoveMedia.TimelinePath(864,0)!="effect/battle_ew/ew0864/ew0864.trtml" ||
            NatDexMoveMedia.TimelinePath(864,0,residual:true)!="effect/battle_ew/ew0864/ew0864_turn.trtml" ||
            NatDexMoveMedia.TimelinePath(903,0)!="effect/battle_ew/ew0903/ew0903.trtml" ||
            NatDexMoveMedia.TimelinePath(903,0,residual:true)!="effect/battle_ew/ew0903/ew0903_turn.trtml" ||
            NatDexMoveMedia.TimelinePath(903,0,rareSyrup:true)!="effect/battle_ew/ew0903/ew0903_rare.trtml" ||
            NatDexMoveMedia.TimelinePath(903,0,residual:true,rareSyrup:true)!="effect/battle_ew/ew0903/ew0903_turn_rare.trtml" ||
            NatDexMoveMedia.TimelinePath(802,0,residual:true)!=null ||
            !NatDexMoveMedia.RareSyrup(1011,true) || !NatDexMoveMedia.RareSyrup(1019,true) ||
            NatDexMoveMedia.RareSyrup(1011,false) || NatDexMoveMedia.RareSyrup(1019,false) || NatDexMoveMedia.RareSyrup(132,true))
            throw new Exception("Violet turn and shiny syrup scenes crossed cast or species boundaries");
        {
            if (NatDexMoveMedia.VioletImpact(802)!="effect/battle_ew/ew0802/ew0802_bomb.trtml" ||
                NatDexMoveMedia.VioletImpact(803)!=null || NatDexMoveMedia.VioletImpact(805)!=null)
                throw new Exception("Misty Explosion impact path leaked into a single-stage scene");
            // Synthetic cue with just start and end, on a nonzero track.
            var key=new TrinityTable(new byte[] {
                16,0,0,0, 12,0,12,0, 0,0,0,0, 4,0,8,0,
                12,0,0,0, 7,0,0,0, 13,0,0,0
            });
            var opening=new TrinityTimeline(31);
            var impact=new TrinityTimeline(17);
            impact.Events.Add(new TrinityTimeline.Cue(4,1,key).WithTarget("DEF01"));
            var joined=new TrinityTimeline(opening,impact);
            var shifted=joined.Events.Single();
            if (joined.Duration!=48 || joined.SceneEnd(30)!=31 || joined.SceneEnd(31)!=48 ||
                shifted.Start!=38 || shifted.End!=44 || shifted.Target!="DEF01" || shifted.Track!=4 ||
                shifted.SizeClass!=1 || impact.Events.Single().Start!=7 || opening.Events.Count!=0)
                throw new Exception("Violet impact lost its local track, relative clock or field cutoff");
        }
        if (!TrinityTimeline.KeepPostedVoice(10,10,false,false) ||
            !TrinityTimeline.KeepPostedVoice(10,20,true,false) ||
            !TrinityTimeline.KeepPostedVoice(10,20,false,true) ||
            TrinityTimeline.KeepPostedVoice(10,20,false,false))
            throw new Exception("Move audio must survive the posting frame and pause, then release on completion");
        if (new TrinityTimeline(272).WithRecovery(219,70d/60)!=289 ||
            new TrinityTimeline(351).WithRecovery(250,70d/60)!=351)
            throw new Exception("A camera reset truncated the standing animation or delayed the next turn");
        if (new TrinityTimeline(149,hisui:true).Tick(3.4f)!=102 || new TrinityTimeline(300).Tick(3.4f)!=204)
            throw new Exception("Hisui and 60 Hz move clocks must remain independent");
        // A Hisui script tick is two particle ticks; the other games' scripts already count at the particle rate.
        var arceus=new TrinityTimeline(149,hisui:true);
        if (arceus.ParticleRate!=2 || arceus.ParticleTick(3.4f)!=204 || new TrinityTimeline(300).ParticleRate!=1)
            throw new Exception("Particle banks must run at 60 ticks per second");
        if (TrinityBattleModel.AttackRole(1)!=TrinityBattleModel.Role.Strike ||
            TrinityBattleModel.AttackRole(2)!=TrinityBattleModel.Role.Strike2 ||
            TrinityBattleModel.AttackRole(3)!=TrinityBattleModel.Role.Special ||
            TrinityBattleModel.AttackRole(10)!=TrinityBattleModel.Role.RangeStart ||
            TrinityBattleModel.AttackRole(0)!=null ||
            TrinityBattleModel.MoveClips.Select(x=>x.role).Distinct().Count()!=11)
            throw new Exception("Distinct strike and sustained range attack bindings");
        if (TrinityBattleModel.DirectionRole(0)!=null || TrinityBattleModel.DirectionRole(4)!=null ||
            TrinityBattleModel.DirectionRole(1)!=TrinityBattleModel.Role.Direction1 ||
            TrinityBattleModel.DirectionRole(2)!=TrinityBattleModel.Role.Direction2 ||
            TrinityBattleModel.DirectionRole(3)!=TrinityBattleModel.Role.Direction3)
            throw new Exception("Directional signature indices must be separate from ordinary attacks");
        foreach (var (move,owner) in new[]{(862,998),(870,908),(871,911),(872,914),(874,1000),
            (878,1007),(879,1008),(893,959),(907,1019),(908,1020),(910,1022),(911,1023),(919,1025)})
        {
            if (!NatDexMoveMedia.OwnerScene(move,owner,0,false,_=>true) ||
                NatDexMoveMedia.OwnerScene(move,owner,0,false,_=>false) ||
                NatDexMoveMedia.OwnerScene(move,132,0,false,_=>true))
                throw new Exception("An owner scene must require its own rig and clips: "+move);
        }
        string[] masks={"grass","water","fire","rock"};
        for (int form=0;form<8;form++)
            if (!NatDexMoveMedia.OwnerScene(904,1017,form,false,r=>r==TrinityBattleModel.Role.Direction1) ||
                NatDexMoveMedia.TimelinePath(904,0,ownRange:true,ownerForm:form)!="effect/battle_ew/ew0904/ew0904_"+masks[form%4]+".trtml")
                throw new Exception("Ivy Cudgel should follow Ogerpon's mask, Terastallized or not: "+form);
        string[] bulls={"","_barrierbreak","_fighting","_fighting_barrierbreak","_fire","_fire_barrierbreak","_water","_water_barrierbreak"};
        for (int k=0;k<8;k++)
            if (NatDexMoveMedia.RagingBullScene(new[]{0,1,9,10}[k/2],k%2==1)!=k ||
                NatDexMoveMedia.TimelinePath(873,0,scene:k)!="effect/battle_ew/ew0873/ew0873"+bulls[k]+".trtml")
                throw new Exception("Raging Bull's scene should follow its type and a broken screen: "+k);
        if (NatDexMoveMedia.OwnerScene(904,132,0,false,_=>true) || NatDexMoveMedia.OwnerScene(904,1017,0,false,_=>false) ||
            NatDexMoveMedia.TimelinePath(904,0)!="effect/battle_ew/ew0904/ew0904.trtml" || NatDexMoveMedia.RagingBullScene(12,false)!=0)
            throw new Exception("Other users keep the plain Ivy Cudgel and Raging Bull scenes");
        if (!NatDexMoveMedia.OwnerScene(906,1024,1,false,TrinityBattleModel.RangePhase) ||
            NatDexMoveMedia.OwnerScene(906,1024,1,false,r=>r!=TrinityBattleModel.Role.RangeLoop) ||
            !NatDexMoveMedia.OwnerScene(906,1024,2,false,r=>r==TrinityBattleModel.Role.Special) ||
            NatDexMoveMedia.OwnerScene(906,1024,2,false,TrinityBattleModel.RangePhase) ||
            NatDexMoveMedia.OwnerScene(906,132,2,false,_=>true) ||
            !NatDexMoveMedia.TimelinePath(906,0,ownRange:true,ownerForm:1).EndsWith("ew0906_poke_only_1.trtml") ||
            !NatDexMoveMedia.TimelinePath(906,0,ownRange:true,ownerForm:2).EndsWith("ew0906_poke_only_2.trtml") ||
            !NatDexMoveMedia.TimelinePath(906,0,teraType:19,ownerForm:2).EndsWith("ew0906_1.trtml"))
            throw new Exception("Starstorm should select each form's own clips and reserve the spread shot for Stellar Form");
        if (NatDexMoveMedia.OwnerScene(878,1007,0,false,r=>r!=TrinityBattleModel.Role.Direction2) ||
            NatDexMoveMedia.OwnerScene(907,1019,0,true,r=>r!=TrinityBattleModel.Role.Direction3) ||
            !NatDexMoveMedia.OwnerScene(907,1019,0,false,TrinityBattleModel.RangePhase) ||
            !NatDexMoveMedia.OwnerScene(907,1019,0,true,r=>r is TrinityBattleModel.Role.Direction1 or
                TrinityBattleModel.Role.Direction2 or TrinityBattleModel.Role.Direction3) ||
            !NatDexMoveMedia.TimelinePath(911,1,false,false,true).EndsWith("ew0911_poke_only_2.trtml"))
            throw new Exception("Signature stages must follow the selected branch and hit");
        if (NatDexMoveMedia.Move("arc/effectbattle_ewew0827example.trpak")!=827 ||
            NatDexMoveMedia.Move("arc/effectbattle_ewew0919_1.trpak")!=919 ||
            NatDexMoveMedia.Move("arc/effectbattle_ewew09x9")!=-1 ||
            NatDexMoveMedia.Move("arc/effectbattle_ejej0827")!=-1)
            throw new Exception("Move pack selection must include companion packs only for the requested move");
        if (TrinityBattleModel.VisibilityKey("ew0919_chain_shape1")!=TrinityBattleModel.VisibilityKey("ew0919_chain01") ||
            TrinityBattleModel.VisibilityKey("ew0919_chain10")==TrinityBattleModel.VisibilityKey("ew0919_chain01") ||
            TrinityBattleModel.VisibilityKey("ew0919_chain01")==TrinityBattleModel.VisibilityKey("ew919_chain01"))
            throw new Exception("Visibility tracks may pad only the terminal mesh index");
        const string path="effect/battle_ew/ew0851_18/ew0851_18_test.ptcl";
        if (!NatDexMoveMedia.TimelinePath(851,0).EndsWith("ew0851_00.trtml",StringComparison.Ordinal) ||
            NatDexMoveMedia.MatchesParticle(851,path) ||
            !NatDexMoveMedia.MatchesParticle(851,"effect/ew0851_00_test.ptcl") ||
            !NatDexMoveMedia.MatchesParticle(907,"effect/ew0907_test.ptcl"))
            throw new Exception("Tera Blast must bind the non-Tera particle set only");
        if (!NatDexMoveMedia.TimelinePath(907,0).EndsWith("ew0907_1.trtml",StringComparison.Ordinal) ||
            !NatDexMoveMedia.TimelinePath(907,0,boosted:true).EndsWith("ew0907_2.trtml",StringComparison.Ordinal))
            throw new Exception("Fickle Beam must follow its damage roll");
        // Synthetic status row with a generic rank category and a rank effect.
        // The engine rejects an empty rank command before either event can run.
        var statusRow=new byte[68];
        statusRow[0]=48;
        statusRow[4]=42;
        statusRow[6]=20;
        statusRow[8]=4;
        statusRow[14]=6;
        statusRow[44]=8;
        statusRow[48]=44;
        statusRow[54]=2;
        statusRow[56]=8;
        statusRow[57]=1;
        statusRow[58]=100;
        Row Status(int id)
        {
            BitConverter.GetBytes((ushort)id).CopyTo(statusRow,52);
            return NatDexMoves.Read(new TrinityTable(statusRow));
        }
        var cheerRow=Status(913);
        if ((int)cheerRow["category"]!=13 || (int)cheerRow["rankEffType1"]!=0 ||
            (int)cheerRow["rankEffValue1"]!=0 || (int)cheerRow["rankEffPer1"]!=0 ||
            (int)Status(914)["category"]!=2 || (int)Status(914)["rankEffType1"]!=8)
            throw new Exception("Dragon Cheer must use the ally handler instead of an empty rank command");
        if (!TrinityTimeline.MoveCondition("TargetMulti","DEF02",true,true,1,1,913) ||
            TrinityTimeline.MoveCondition("TargetMulti","DEF01",true,true,1,1,913) ||
            TrinityTimeline.MoveCondition("TargetMulti","DEF02",true,true,1,1,911))
            throw new Exception("Dragon Cheer requires the other active ally");
        ulong actual=TrinityArchive.Hash("effect/battle_ew/ew0851/ew0851_18_test.ptcl");
        var available=new HashSet<ulong>{actual};
        if (NatDexMoveMedia.Resolve(path,available)!=actual)
            throw new Exception("Variant particle path did not resolve");
        available.Add(TrinityArchive.Hash(path));
        if (NatDexMoveMedia.Resolve(path,available)!=TrinityArchive.Hash(path))
            throw new Exception("Exact variant must take precedence");
        try { NatDexMoveMedia.Resolve(path+"x",available); throw new Exception("Missing variant accepted"); }
        catch (InvalidDataException) {}
        var paths=System.Text.Encoding.ASCII.GetBytes("data:/bin/battle/waza/particle/demo/a.ptcl\0"+
            "data:/bin/battle/waza/particle/../other.ptcl\0data:/bin/battle/waza/model/test.gfbmdl\0");
        if (!NatDexMoveMedia.GalarResources(paths).SequenceEqual(new[]{"particle/demo/a.ptcl","model/test.gfbmdl"}) ||
            NatDexMoveMedia.SafeResource("C:/bad.ptcl") || NatDexMoveMedia.SafeResource("/bad.ptcl"))
            throw new Exception("Move dependencies must stay inside the selected source");
        if (!NatDexMoveMedia.TimelinePath(905,0).EndsWith("/ew0905.trtml",StringComparison.Ordinal) ||
            !NatDexMoveMedia.TimelinePath(905,0,true).EndsWith("_attack.trtml",StringComparison.Ordinal) ||
            NatDexMoveMedia.TimelinePath(860,10)!=null || !NatDexMoveMedia.TimelinePath(860,9).EndsWith("_10.trtml",StringComparison.Ordinal))
            throw new Exception("Damage and hit-specific timelines");
        // Double Shock and the Violet routes for Steel Roller, Teatime and Fiery Wrath.
        if (TrinityTimeline.TranslationAnchor("DEF","",2)!="DEF" ||
            TrinityTimeline.TranslationAnchor("DEF","",1)!="DEF" ||
            TrinityTimeline.TranslationAnchor("DEF01","",2)!="DEF01" ||
            TrinityTimeline.TranslationAnchor("DEF01","DEF01",1)!="DEF01" ||
            TrinityTimeline.TranslationAnchor("DEF01","",0)!="" ||
            TrinityTimeline.TranslationAnchor("ATK","DEF01",2)!="DEF01" ||
            TrinityTimeline.TranslationAnchor("point","",2)!="")
            throw new Exception("Relative translations must follow their actor without inventing a marker");
        if (!TrinityTimeline.DefenderNode("DEF01") || !TrinityTimeline.ActorNode("DEF01") ||
            TrinityTimeline.DefenderNode("ATK") || TrinityTimeline.ActorNode("DEF02") ||
            TrinityTimeline.AnimationRate(140,140,200,0)!=0 || TrinityTimeline.AnimationRate(200,140,200,0)!=1)
            throw new Exception("Dragon Energy holds the first defender only during the stop");
        if (TrinityTimeline.AnimationRate(35,36,60,0)!=1 || TrinityTimeline.AnimationRate(36,36,60,0)!=0 ||
            TrinityTimeline.AnimationRate(59,36,60,.5f)!=.5f || TrinityTimeline.AnimationRate(60,36,60,0)!=1)
            throw new Exception("Actor speed escaped the hit stop interval");
        if (!TrinityTimeline.MoveCondition("PokeAnimeState","Poke1Ground",true,false,3,1,908) ||
            TrinityTimeline.MoveCondition("PokeAnimeState","Poke1Sky",true,false,3,1,908))
            throw new Exception("Burning Bulwark selected more than one stance");
        var sounds=System.Text.Encoding.ASCII.GetBytes("Play_demo\0Play_../bad\0Stop_demo\0");
        if (!NatDexMoveMedia.GalarSounds(sounds).SequenceEqual(new[]{"Play_demo"}))
            throw new Exception("Only local Play events should be staged");
        foreach (int move in new[]{888,911})
            if (!NatDexMoveMedia.TimelinePath(move,0).EndsWith("_1.trtml",StringComparison.Ordinal) ||
                !NatDexMoveMedia.TimelinePath(move,1).EndsWith("_2.trtml",StringComparison.Ordinal) ||
                NatDexMoveMedia.TimelinePath(move,2)!=null || NatDexMoveMedia.TimelinePath(move,-1)!=null)
                throw new Exception("Multi-hit scene order");
        var stripe=new TrinityParticles.ShaderStage();
        stripe.Inputs.Add("sysEmitterPluginAttr0",0);
        if (stripe.Channel(0)!=4 || stripe.Channel(3)!=7) throw new Exception("Stripe lost its fourth component");
        var parameters=new byte[100];
        BitConverter.GetBytes(12f).CopyTo(parameters,24);
        BitConverter.GetBytes(4).CopyTo(parameters,40);
        BitConverter.GetBytes(.25f).CopyTo(parameters,36);
        BitConverter.GetBytes(.5f).CopyTo(parameters,96);
        var profile=new TrinityParticles.StripeProfile(parameters,0,100,true);
        if (profile.History!=12 || profile.Divisions!=4 || profile.AlphaEnd!=.25f || profile.WidthEnd!=.5f)
            throw new Exception("Extended stripe header");
        try { new TrinityParticles.StripeProfile(parameters,0,99,true); throw new Exception("Short plugin accepted"); }
        catch (InvalidDataException) {}
        BitConverter.GetBytes(8f).CopyTo(parameters,20);
        // Word 4 divides an EP02 strip; word 6 is not its divisions.
        BitConverter.GetBytes(1f).CopyTo(parameters,16);
        BitConverter.GetBytes(4f).CopyTo(parameters,24);
        BitConverter.GetBytes(0f).CopyTo(parameters,40);
        var basic=new TrinityParticles.StripeProfile(parameters,0,44,false);
        if (basic.History!=8 || basic.Divisions!=1 || basic.WidthEnd!=1 || basic.Cross)
            throw new Exception("Basic stripe header");
        // A strip draws from its third point, keeps its history's length and then runs out from the tail.
        var trail=new TrinityParticles.StripeTrail(basic,0,0);
        for (int i=0;i<2;i++) trail.Push(new(i,0,0),new(0,1,0),1+i,true);
        if (trail.Length!=0) throw new Exception("Two points drew a strip");
        for (int i=2;i<12;i++) trail.Push(new(i,0,0),new(0,1,0),1+i,true);
        if (trail.Count!=8 || trail.Length!=15 || trail[0].Position.X!=11 || trail[7].Position.X!=4 || trail[0].Tangent.X!=1)
            throw new Exception("Strip history");
        // Halfway between two points of a straight run; the width belongs to the newer one.
        var middle=trail.Sample(5);
        if (Math.Abs(middle.Position.X-8.5f)>1e-5f || middle.Width!=10 || Math.Abs(middle.Texture0-5/14f)>1e-6f || middle.Along!=5 ||
            Math.Abs(trail.Sample(14).Position.X-4)>1e-5f || trail.Sample(14).Texture0!=1)
            throw new Exception("Strip samples");
        trail.Push(new(11.5f,0,0),new(0,1,0),20,false);
        if (trail.Count!=8 || trail[0].Position.X!=11.5f || trail[1].Position.X!=10) throw new Exception("A tick between frames laid a point");
        trail.Release(true); trail.Release(false);
        if (trail.Count!=7 || !trail.Released || trail[0].Position.X!=11.5f) throw new Exception("Released strip");
        stripe.Buffers.Add("sysEmitterPluginUniformBlock",9);
        stripe.Inputs.Add("sysEmitterPluginAttr1",1);
        stripe.Inputs.Add("sysEmitterPluginAttr2",2);
        stripe.CheckMoveLayout(basic);
        stripe.Inputs.Add("sysEmitterPluginAttr3",3);
        stripe.CheckMoveLayout(profile);
        stripe.Inputs.Remove("sysEmitterPluginAttr2");
        stripe.Inputs["sysEmitterPluginAttr3"]=2;
        stripe.Inputs.Add("sysEmitterPluginAttr4",3);
        stripe.CheckMoveLayout(profile);
        if (!stripe.ExplicitStripeDirection) throw new Exception("Missing directed trail");
        stripe.Inputs["sysEmitterPluginAttr4"]=2;
        try { stripe.CheckMoveLayout(profile); throw new Exception("Overlapping channels accepted"); }
        catch (InvalidDataException) {}
        var unmatched=new TrinityParticles.ShaderStage();
        unmatched.Buffers.Add("sysEmitterPluginUniformBlock",9);
        try { unmatched.CheckMoveLayout(null); throw new Exception("Unknown plugin treated as a stripe"); }
        catch (InvalidDataException) {}
        foreach (int scaleSlot in new[]{6,7})
        {
            var meshStage=new TrinityParticles.ShaderStage();
            int lastSlot=scaleSlot==7 ? 12 : 13;
            for (int slot=0;slot<=lastSlot;slot++)
            {
                if (lastSlot==13 && slot==2) continue;
                meshStage.Inputs.Add(slot==1 ? "sysTexCoordAttr" : slot==3 ? "sysVertexColor0Attr" :
                    slot==scaleSlot ? "sysScaleAttr" : slot==lastSlot ? "sysEmtMat2Attr" : "other"+slot,slot);
            }
            if (meshStage.PackedScale!=scaleSlot || meshStage.Channel(3)!=-1 ||
                meshStage.Channel(scaleSlot)!=3 || meshStage.Channel(lastSlot)!=scaleSlot ||
                meshStage.Inputs.Values.Select(meshStage.Channel).Distinct().Count()!=13)
                throw new Exception("Packed color must leave room for the complete birth matrix");
        }
        var sparse=new TrinityParticles.ShaderStage();
        sparse.Inputs.Add("sysEmtMat2Attr",12);
        if (sparse.Channel(12)!=2) throw new Exception("Sparse birth matrix lost its last row");
        sparse.Inputs.Add("sysNormalAttr",2);
        if (sparse.Channel(12)==2) throw new Exception("Birth matrix overwrites a normal");
        var record=new byte[84];
        for (int i=0;i<8;i++) record[i]=(byte)(i+1);
        record[24]=10;
        BitConverter.GetBytes((ushort)923).CopyTo(record,76);
        var burstRules=MegaSources.UltraBurst(record);
        if (!burstRules.Select(r=>r.From).SequenceEqual(new[]{1,2}) ||
            burstRules.Any(r=>r.Species!=800 || r.Kind!="ultra" || r.To!=3 || r.Item!=923 || r.Move!=0 ||
                !r.Values.Skip(5).Take(6).SequenceEqual(new[]{1,2,3,5,6,4})))
            throw new Exception("Ultra Burst must accept both fusions without requiring a move");
        record[76]=0;
        try { MegaSources.UltraBurst(record); throw new Exception("Invalid crystal accepted"); }
        catch (InvalidDataException) {}
        var data = new Dictionary<string,Row>();
        foreach (var t in MegaImport.Aligned)
        {
            var rows = new List<object>();
            for (int i=0; i<=495; i++)
                rows.Add(new Row { ["id"]=i, ["monsno"]=i, ["gra_no"]=i, ["form_max"]=1, ["form_index"]=0,
                    ["valid_flag"]=1, ["formNo"]=0, ["ar"]=Array.Empty<ushort>() });
            data[t.table] = new Row { [t.rows]=rows };
        }
        data["ItemTable"] = new Row { ["WazaMachine"]=new List<object>() };
        var personal = (List<object>)data["PersonalTable"]["Personal"];
        Row At(int i) => (Row)personal[i];
        At(495)["monsno"] = 494;
        At(494)["form_index"] = 495;
        At(494)["form_max"] = 2;
        var tables = new NatDexTables(data,new(),new());
        tables.Apply(new[]{(494,0),(494,3),(494,3)});
        int Get(int i,string key) => NatDexTables.N(At(i),key);
        if (tables.Last!=494 || Get(494,"form_index")!=496 || Get(494,"form_max")!=4 ||
            Get(495,"valid_flag")!=0 || Get(496,"valid_flag")!=1 || Get(497,"valid_flag")!=0 ||
            Get(498,"valid_flag")!=1 || tables.Enabled.Count!=2) throw new Exception("Form relocation");
        foreach (var t in MegaImport.Aligned)
        {
            var rows = (List<object>)data[t.table][t.rows];
            if (rows.Count!=499 || NatDexTables.N((Row)rows[498],"formNo")!=3 ||
                NatDexTables.N((Row)rows[498],"id")!=498) throw new Exception(t.table);
        }
        Row Pair(int id) => new Row { ["UniqueID"]=id, ["MonsNo"]=id/10000, ["FormNo"]=0, ["Rare"]=id%10 };
        var info = new Row {
            ["Catalog"]=new List<object>{Pair(4950000),Pair(4940001),Pair(4940000)},
            ["Trearuki"]=new List<object>{"next","rare","normal"}
        };
        tables.Catalog(info,new());
        if (!((List<object>)info["Catalog"]).Cast<Row>().Select(r=>NatDexTables.N(r,"UniqueID"))
            .SequenceEqual(new[]{4940000,4940001,4940300,4940301,4950000}) ||
            string.Join(",",(List<object>)info["Trearuki"])!="normal,rare,normal,rare,next")
            throw new Exception("Paired catalog sort");
        // Expanding the same species again must preserve the earlier
        // form, the intentionally empty slot and the paired follower rows.
        data["ItemTable"]["Item"] = Enumerable.Range(0,700).Select(i=>(object)new Row {
            ["no"]=i, ["iconid"]=i, ["type"]=1, ["flags0"]=0u, ["fld_pocket"]=2, ["battle_func"]=0
        }).ToList();
        var rules = new List<MegaRule> { new MegaRule { Species=494, To=4, Values=Enumerable.Repeat(17,13).ToArray() } };
        var inventory=(List<object>)data["ItemTable"]["Item"];
        for (int i=inventory.Count;i<=933;i++)
            inventory.Add(new Row { ["no"]=i,["iconid"]=i,["type"]=i==MegaItems.ZPowerRing ? 1 : 3,["flags0"]=0x80000008u,["fld_pocket"]=0,["battle_func"]=4 });
        MegaImport.ApplyForms(data,rules,new List<UltraEffects.Signature> { new(42,1,794,27,695) },typeCrystals:true);
        for (int i=776;i<=807;i++)
        {
            var entry=(Row)inventory[i];
            bool held=i<=794;
            if (Convert.ToUInt32(entry["flags0"])!=(held ? 8u : 0x80000008u) ||
                NatDexTables.N(entry,"type")!=(held ? 1 : 3) || NatDexTables.N(entry,"fld_pocket")!=(held ? MegaItems.CrystalPocket : 0) ||
                NatDexTables.N(entry,"battle_func")!=(held ? 0 : 4))
                throw new Exception("Wrong held crystal activation "+i);
        }
        MegaItemChecks.Run(inventory);
        NameTables();
        // A Mega Evolution from a form that is always a female is one too; from a male one it keeps its own.
        foreach (var (from,after) in new[]{(254,254),(0,31)})
        {
            int start=Get(494,"form_index")+3-1, evolved=start+1;
            At(start)["sex"]=from; At(evolved)["sex"]=31;
            MegaImport.ApplyForms(data,new List<MegaRule> { new MegaRule { Species=494, From=3, To=4, Values=Enumerable.Repeat(17,13).ToArray() } });
            if (Get(evolved,"sex")!=after) throw new Exception("Sex of a Mega Evolution from a form of one sex");
        }
        MegaImport.Catalog(info,rules);
        if (Get(494,"form_index")!=499 || Get(494,"form_max")!=5 ||
            Get(500,"valid_flag")!=0 || Get(501,"valid_flag")!=1 || Get(502,"basic_hp")!=17 ||
            string.Join(",",(List<object>)info["Trearuki"])!="normal,rare,normal,rare,normal,rare,next")
            throw new Exception("Mega overlay lost an existing form");
        // A Mega follows its balanced base: the base as the table has it plus the official difference, 1-255; a placeholder
        // species row (gra_no not its own number) keeps the official values.
        foreach (var k in new[]{"basic_hp","basic_atk","basic_def","basic_spatk","basic_spdef","basic_agi"}) At(494)[k]=50;
        At(494)["basic_atk"]=250;
        At(494)["gra_no"]=494;
        var mega = Enumerable.Repeat(17,13).ToArray();
        mega[5]=60; mega[6]=100; mega[7]=1;
        var balanced = new List<MegaRule> { new MegaRule { Species=494, To=4, Values=mega, Base=new[]{40,40,40,40,40,40} } };
        var notes = new List<string>();
        MegaImport.ApplyForms(data,balanced,log:notes);
        if (Get(502,"basic_hp")!=70 || Get(502,"basic_atk")!=255 || Get(502,"basic_def")!=11 || Get(502,"basic_spatk")!=27 ||
            Get(502,"type1")!=17 || notes.Count!=1 || !notes[0].StartsWith("mega 494/4: base 40 40 40 40 40 40 -> 50 250 50 50 50 50",StringComparison.Ordinal))
            throw new Exception("Mega on the balanced base: "+string.Join(" | ",notes));
        At(494)["gra_no"]=1;
        notes.Clear();
        MegaImport.ApplyForms(data,balanced,log:notes);
        if (Get(502,"basic_hp")!=60 || Get(502,"basic_atk")!=100 || notes.Count!=0) throw new Exception("Placeholder Mega base");
        foreach (var t in MegaImport.Aligned)
            if (((List<object>)data[t.table][t.rows]).Count!=503) throw new Exception("Unaligned combined rows");
        ((List<object>)data["EvolveTable"]["Evolve"]).RemoveAt(0);
        try { new NatDexTables(data,new(),new()); throw new Exception("Misalignment accepted"); }
        catch (InvalidDataException) { }
        // A hand-authored tile catches channel reversal, origin and Morton order.
        var tile=new byte[128+8*8*3];
        BitConverter.GetBytes(0x15041213).CopyTo(tile,0);
        tile[40]=(byte)'x';
        tile[104]=tile[106]=8;
        tile[108]=3;
        for (int p=0;p<64;p++) tile[128+3*p]=(byte)p;
        var rgba=AlolaModel.Textures(new[]{tile})["x"].Pixels;
        if (rgba[2]!=42 || rgba[3]!=255 || rgba[4*57+2]!=1 || rgba[4*63+2]!=21)
            throw new Exception("Alola texture layout");
        tile[104]=16;
        try { AlolaModel.Textures(new[]{tile}); throw new Exception("Truncated texture accepted"); }
        catch (InvalidDataException) { }
        // Synthetic stereo block. Check predictor direction, nibble order,
        // channel interleave and the exponent change across the first byte.
        var wem=new byte[124];
        BitConverter.GetBytes(24).CopyTo(wem,16);
        BitConverter.GetBytes((ushort)0x8311).CopyTo(wem,20);
        wem[22]=2;
        BitConverter.GetBytes(24000).CopyTo(wem,24);
        BitConverter.GetBytes(0x61746164).CopyTo(wem,44);
        wem[48]=72;
        wem[52]=2; wem[54]=4; wem[56]=3; wem[57]=0x98;
        wem[88]=10; wem[90]=10; wem[92]=2; wem[93]=0x77;
        var stereo=NatDexVoice.DecodeChannels(wem);
        if (stereo.channels!=2 || stereo.rate!=24000 || stereo.pcm.Length!=128 ||
            !stereo.pcm.Take(6).SequenceEqual(new short[]{2,10,4,10,10,8}))
            throw new Exception("Move audio must preserve the original stereo interleave");
        var audio=NatDexVoice.Decode(wem);
        if (audio.rate!=24000 || audio.samples.Length!=64 ||
            !audio.samples.Take(4).SequenceEqual(new double[]{6,7,9,13.5}))
            throw new Exception("Cry prediction");
        // One Gen 6 root and a three-frame linear X translation. The packed
        // codes start after two control entries and omit rotation and scale.
        using var buffer=new MemoryStream();
        using var writer=new BinaryWriter(buffer);
        writer.Write(2); writer.Write(12); writer.Write(44);
        writer.Write((byte)1); writer.Write(new byte[31]);
        writer.Write((ushort)7); writer.Write((ushort)2);
        writer.Write((6<<6)|(1<<15)|(1<<18));
        writer.Write(1f); writer.Write(5f);
        var rig=new TrinityModel();
        rig.Bones.Add(new TrinityModel.Bone { Name="Origin", Translation=new double[3] });
        var clip=BchMotion.Read(buffer.ToArray(),rig,new[]{0})[0];
        var sample=new float[3];
        clip.Bones["Origin"][2].Sample(1,sample);
        if (clip.Frames!=3 || sample[0]!=3 || sample[1]!=0 || sample[2]!=0)
            throw new Exception("Packed motion interpolation");
        CheckHostRepair();
        CheckPrimitive();
        CheckProjection();
        CheckVisibility();
        CheckShapesOfOtherGames();
        CheckLids();
        CheckEyes();
        CheckSurfaces();
        Console.Write("aligned");
    }

    static void CheckHostRepair()
    {
        Row Entry(int species,int form,int rare,string name)=>new Row {
            ["MonsNo"]=species, ["FormNo"]=form, ["Rare"]=rare, ["AssetBundleName"]=name
        };
        var normal=Entry(905,0,0,"pm0905_missing");
        var rare=Entry(905,1,1,"pm0905_rare");
        var regional=Entry(128,1,0,"pm0128_alt");
        var available=Entry(905,1,0,"pm0905_valid");
        var original=Entry(128,0,0,"pm0128_base");
        var uninstalled=Entry(494,0,0,"pm0494_missing");
        var table=new Row { ["Catalog"]=new List<object> {
            Entry(132,0,0,"host"),Entry(132,0,1,"rare"),normal,rare,available,regional,original,uninstalled
        }};
        NatDexTables.RepairHosts(table,new(){(905,0),(905,1),(128,1),(128,0)},s=>s=="pm0905_valid");
        if ((string)normal["AssetBundleName"]!="host" || (string)rare["AssetBundleName"]!="rare" ||
            (string)regional["AssetBundleName"]!="host" || (string)original["AssetBundleName"]!="pm0128_base" ||
            (string)available["AssetBundleName"]!="pm0905_valid" || (string)uninstalled["AssetBundleName"]!="pm0494_missing")
            throw new Exception("Battle host repair replaced the wrong prefab");
    }

    static void CheckPrimitive()
    {
        var raw=new byte[204];
        void Word(int pos,int value)=>BitConverter.GetBytes(value).CopyTo(raw,pos);
        Word(8,3); Word(12,3); Word(40,3); Word(44,2); Word(56,3);
        Word(60,96); Word(76,144); Word(80,192);
        Word(112,BitConverter.SingleToInt32Bits(2.5f));
        Word(180,BitConverter.SingleToInt32Bits(.75f));
        Word(196,2); Word(200,1);
        var shape=TrinityParticles.ReadPrimitive(raw,0,raw.Length);
        if (shape.Positions.Count!=9 || shape.Positions[3]!=2.5f || shape.UV.Count!=6 ||
            shape.UV[5]!=.75f || !shape.Indices.SequenceEqual(new[]{0,2,1}))
            throw new Exception("Inline primitive stride or winding");
        var layout=new Dictionary<string,int>{{"sysTexCoordAttr",1}};
        shape.RequireAttributes(layout);
        shape.UV.RemoveRange(4,2);
        shape.RequireAttributes(new Dictionary<string,int>());
        try { shape.RequireAttributes(layout); throw new Exception("Textured draw accepted a missing UV pair"); }
        catch (InvalidDataException) {}
        shape.UV.AddRange(new[]{0f,.75f});
        shape.Positions[0]=float.NaN;
        try { shape.RequireAttributes(layout); throw new Exception("NaN vertex accepted"); }
        catch (InvalidDataException) {}
        shape.Positions[0]=0;
        shape.Indices.RemoveAt(2);
        try { shape.RequireAttributes(layout); throw new Exception("Partial triangle accepted"); }
        catch (InvalidDataException) {}
        try { TrinityParticles.ReadPrimitive(raw,0,raw.Length-1); throw new Exception("Read past section"); }
        catch (InvalidDataException) {}
        Word(196,3);
        try { TrinityParticles.ReadPrimitive(raw,0,raw.Length); throw new Exception("Accepted out-of-range index"); }
        catch (InvalidDataException) {}
    }

    // Ultra Sun's surfaces that keep their combiner program.
    static void CheckSurfaces()
    {
        UltraWeather.WaterProgram Program(int blend,params (int source,int operand,int mode,int constant,int scale)[] stages)
        {
            var p=new UltraWeather.WaterProgram { Blend=blend, AlphaThreshold=-1 };
            for (int i=0;i<6;i++)
            {
                // an unused stage hands the previous one on
                var (source,operand,mode,constant,scale)=i<stages.Length ? stages[i] : (0x000f000f,0,0,0,0);
                p.Stages[i,0]=source; p.Stages[i,1]=operand; p.Stages[i,2]=mode; p.Stages[i,3]=constant; p.Stages[i,4]=scale;
            }
            return p;
        }
        static bool Near(float[] a,params float[] b) => a.Zip(b,(x,y)=>Math.Abs(x-y)).All(d=>d<.003f);
        var red=new[]{new[]{.5f,.25f,.1f,.5f},null,null};
        // texture times constant, doubled | alpha of the texture
        var tint=Program(UltraSurfaces.Blended,(0x000300e3,0,0x00000001,unchecked((int)0xff00ff80),1));
        if (!Near(UltraSurfaces.Run(tint,red),.502f,.5f,0,.5f)) throw new Exception("Surface program: product and scale");
        // mix(constant, texture, inverted alpha of the texture) into the buffer, which is read two stages on
        var mix=Program(UltraSurfaces.Blended,(0x000f03e3,0x300,4,0x000000ff,0),(0x000e000e,0,0,0,0),(0x000f000d,0,0,0,0));
        mix.BufferMask=0x100;
        if (!Near(UltraSurfaces.Run(mix,red),.75f,.125f,.05f,0)) throw new Exception("Surface program: mix and buffer");

        // Baked over the mesh's own UVs: unit 0 repeats twice, unit 1 once and half a turn on.
        var sheets=new Dictionary<string,TrinityTexture> {
            ["a"]=new TrinityTexture(2,1,new byte[]{255,0,0,255, 0,255,0,255}), ["b"]=new TrinityTexture(2,1,new byte[]{255,255,255,255, 0,0,0,255}) };
        var pair=Program(UltraSurfaces.Opaque,(0x00030043,0,0x00000001,0,0));
        pair.Maps[0]=("a",2,1,0,0,0,2,2); pair.Maps[1]=("b",1,1,0,.5f,0,2,2);
        var baked=UltraSurfaces.Bake(pair,key=>sheets[key]);
        var row=Enumerable.Range(0,8).Select(x=>baked.Pixels[4*x]*2+baked.Pixels[4*x+1]).ToArray();
        if (baked.Width!=8 || !row.SequenceEqual(new[]{0,0,0,0,510,510,255,255})) throw new Exception("Baked surface placement");

        // Where unit 1 reads, from UVs that unit 0 has scaled by two and moved by a quarter.
        var place=UltraSurfaces.Place(new UltraWeather.WaterProgram { Maps={ [0]=("a",2,1,0,.25f,0,2,2), [1]=("b",4,1,0,0,.5f,2,2) } },1,0,.5f);
        const float raw=.4f;
        if (Math.Abs(2*(raw-.25f)*place.su+place.ou-4*raw)>1e-5 || Math.Abs(raw*place.sv+place.ov-(raw-.5f))>1e-5) throw new Exception("Second unit placement");

        // Kept: what is blended, tested by stencil or not a plain sheet. A stencil value nobody asks for does not count.
        var body=new TrinityModel();
        var programs=new Dictionary<string,UltraWeather.WaterProgram>();
        void Add(string name,UltraWeather.WaterProgram p,string image,int stencil=0)
        {
            p.Maps[0]=(image,1,1,0,0,0,2,2); p.StencilTest=stencil; programs[name]=p;
            body.Parts.Add(new TrinityModel.Part { Material=name }); body.Surfaces[name]=new TrinityModel.Surface();
        }
        Add("Body",Program(UltraSurfaces.Opaque),"sheet",unchecked((int)0xff40ff11));
        Add("Core",Program(UltraSurfaces.Opaque),"sheet",unchecked((int)0xff78ff11));
        Add("Flame",Program(UltraSurfaces.Opaque),"mask",unchecked((int)0xff78ff21));
        Add("Cell",Program(UltraSurfaces.Blended),"sheet");
        Add("LIris",Program(UltraSurfaces.Blended),"sheet");
        Add("Masked",Program(UltraSurfaces.Opaque,(0x00020023,0,1,0,0)),"mask");
        Add("Shifting",Program(UltraSurfaces.Opaque,(0x00020023,0,1,0,0)),"mask");
        var kept=UltraSurfaces.Choose(body,programs,new(){ ["sheet"]=3, ["mask"]=37 },new HashSet<string>(),new HashSet<string>{"Shifting"});
        if (string.Join(" ",kept.OrderBy(k=>k.Key,StringComparer.Ordinal).Select(k=>k.Key+"="+k.Value))!="Cell=Run Core=Run Flame=Run Masked=Bake Shifting=Run")
            throw new Exception("Surfaces that keep their program: "+string.Join(" ",kept.Select(k=>k.Key+"="+k.Value)));
    }

    static void CheckEyes()
    {
        var model=new TrinityModel();
        model.Surfaces["Eye"]=new TrinityModel.Surface { ColorTransform=new[]{2f,1,0,1,0} };
        // Scale U precedes the translation. A missing U translation holds rest.
        using var bytes=new MemoryStream();
        using var w=new BinaryWriter(bytes);
        foreach (int word in new[]{0x60000,2,0,4,32,3,36,36,2,1,4,1}) w.Write(word);
        w.Write("Eye");
        w.Write(0); w.Write(3|(3<<12)); w.Write(8); w.Write(2f); w.Write(.25f);
        var data=bytes.ToArray();
        var track=AlolaMotion.Read(data,model).ColorTranslation["Eye"];
        if (track.u.Length!=3 || track.u[0]!=1 || track.v[2]!=-.25f)
            throw new Exception("Eye animation lost its unit transform");
        // the other eye's clip behind the first one
        model.Surfaces["Lid"]=model.Surfaces["Eye"];
        var pair=(byte[])data.Clone();
        int at=pair.AsSpan().IndexOf(new[]{(byte)'E',(byte)'y',(byte)'e'});
        new[]{(byte)'L',(byte)'i',(byte)'d'}.CopyTo(pair,at);
        var joined=AlolaMotion.Join(data,pair);
        var eyes=AlolaMotion.Read(joined,model);
        AlolaMotion.Companion(joined,model,eyes);
        if (eyes.ColorTranslation.Count!=2 || eyes.ColorTranslation["Lid"].v[2]!=-.25f || AlolaMotion.Join(data,null)!=data)
            throw new Exception("Second eye lost its clip");
        // The alpha of the iris material's third unit opens the sheet over the iris, through the maps' own placements.
        var white=new TrinityModel.Surface { ColorTransform=new[]{2f,1,0,-1,0} };
        var pupil=new TrinityModel.Surface { ColorTransform=new[]{4f,4,0,-1,0} };
        pupil.Maps["NormalMap"]=("mask",TrinityModel.Address.Repeat,TrinityModel.Address.Repeat);
        foreach (var (key,value) in new[]{("NormalU",.25f),("NormalV",.25f),("NormalX",.5f),("NormalY",.75f)}) pupil.Scalars[key]=value;
        var opening=AlolaModel.IrisWindow(white,pupil,1,2,_=>new TrinityTexture(2,2,new byte[]{0,0,0,0,0,0,0,255,0,0,0,0,0,0,0,0}));
        if (!opening.Pixels.SequenceEqual(new byte[]{0,0,0,255,0,0,0,0}) ||
            AlolaModel.IrisWindow(white,pupil,1,2,_=>null)!=null) throw new Exception("Iris window");
        data[24]--;
        try { AlolaMotion.Read(data,model); throw new Exception("Material track crossed its section"); }
        catch (InvalidDataException) { }

        // hash (ends in 6), length 5, "a.tga", unit 0: the 6 spans the length and the same name
        var unit=new byte[48];
        new byte[]{9,9,9,6,5,(byte)'a',(byte)'.',(byte)'t',(byte)'g',(byte)'a'}.CopyTo(unit,0);
        if (AlolaModel.TextureName(unit,3,unit.Length) || !AlolaModel.TextureName(unit,4,unit.Length) ||
            AlolaModel.TextureName(unit,4,39)) throw new Exception("A hash byte passed for a texture name's length");

        model.Parts.Add(new TrinityModel.Part { Material="Eye", Position=new[]{0f,0,0,2,0,0},
            UV=new float[4], Indices=new[]{0,1} });
        model.Parts.Add(new TrinityModel.Part { Material="Iris", Position=new[]{.2f,0,0},
            UV=new[]{.25f,.75f}, Indices=new[]{0} });
        var maps=new Dictionary<string,TrinityTexture> {
            ["Eye"]=new TrinityTexture(2,1,new byte[]{255,255,255,255,10,20,30,0}),
            ["Iris"]=new TrinityTexture(1,1,new byte[]{255,0,0,128})
        };
        var unmatched=new TrinityModel.Part { Material="Iris", Position=new[]{10f,0,0},
            UV=new[]{.25f,.75f}, Indices=new[]{0} };
        model.Parts.Add(unmatched);
        AlolaModel.LayerEyes(model,maps);
        if (model.Parts.Count!=3 || model.Parts[0].IrisUV!=null || maps["Iris"].Pixels[3]!=128)
            throw new Exception("Incomplete iris transfer altered the original layers");
        model.Parts.Remove(unmatched);
        AlolaModel.LayerEyes(model,maps);
        if (!model.Parts.Single().IrisUV.SequenceEqual(new[]{.25f,.75f,.5f,.5f}) ||
            maps["Eye"].Pixels[3]!=0 || maps["Eye"].Pixels[7]!=255 ||
            !maps["Iris"].Pixels.SequenceEqual(new byte[]{255,127,127,255}))
            throw new Exception("Eye mask or iris correspondence lost");
    }

    // A take of another game says nothing about a second eye its model does not have: the idle does (Greninja's went black).
    static void CheckShapesOfOtherGames()
    {
        static TrinityModel Rig(params string[] names)
        {
            var rig=new TrinityModel();
            foreach (string name in names) rig.Bones.Add(new TrinityModel.Bone { Name=name,Parent=-1,
                Translation=new double[3],Rotation=new double[]{0,0,0,1} });
            return rig;
        }
        var idle=new TrinityMotion(9);
        idle.Visibility["open"]=new byte[]{255,1};
        idle.Visibility["shut"]=new byte[]{0,0};
        var model=Rig("Head","Eye");
        TrinityMotion Take(TrinityModel source)
        {
            var take=new TrinityMotion(40);
            take.Visibility["open"]=new byte[]{0,0,0,0,1};
            take.Retarget(source,model,1);
            return take;
        }
        void Expect(TrinityMotion take,bool swordShield,string shape,byte[] bits,int at)
        {
            int frame=32;
            if (take.ShapeBits(shape,idle,swordShield,ref frame)!=bits || frame!=at)
                throw new Exception("Shape "+shape+" of a take, Sword/Shield "+swordShield);
        }
        var own=Take(Rig("Head","Eye"));
        var other=Take(Rig("Head"));
        Expect(other,false,"shut",idle.Visibility["shut"],0);
        Expect(other,true,"shut",idle.Visibility["shut"],0);
        Expect(own,false,"shut",idle.Visibility["shut"],0);
        Expect(own,true,"shut",null,32);
        Expect(other,true,"open",other.Visibility["open"],32);
        Expect(other,false,"tail",null,32);
    }

    static void CheckLids()
    {
        void Expect(bool good,string what) { if (!good) throw new Exception("Eyelid picture: "+what); }
        var sheet=new TrinityTexture(2,1,new byte[]{255,255,255,255, 9,9,9,0});
        TrinityModel.Surface Eye(params string[] maps)
        {
            var eye=new TrinityModel.Surface();
            foreach (string map in maps) eye.Maps[map]=("lid",TrinityModel.Address.Clamp,TrinityModel.Address.Clamp);
            eye.Colors["BaseColorLayer8"]=new double[]{1,.25,0,1};
            return eye;
        }
        Expect(TrinityTexture.Lid(Eye(),_=>sheet)==null,"an eye without one");
        Expect(TrinityTexture.Lid(Eye("UpperEyelidColorMap","LowerEyelidColorMap"),_=>sheet)==null,"an eye with two");
        Expect(TrinityTexture.Lid(Eye("LowerEyelidColorMap"),_=>new TrinityTexture(1,1,new byte[4]))==null,"one that covers nothing");
        var lid=TrinityTexture.Lid(Eye("LowerEyelidColorMap"),_=>sheet);
        Expect(lid.Pixels.Take(4).SequenceEqual(new byte[]{255,136,0,255}) && lid.Pixels[7]==0,"its layer's colour and what it leaves open");
        // Over a blue eye: the covered half, then moved by half its width, mirrored and held at the edge.
        var blue=new TrinityTexture(4,1,Enumerable.Repeat(new byte[]{0,0,200,255},4).SelectMany(x=>x).ToArray());
        string Row(float shift,TrinityModel.Address wrap)
        {
            var all=blue.Under(lid,(u,v)=>(u+shift,v),wrap,wrap);
            return string.Concat(Enumerable.Range(0,all.Width).Select(x=>all.Pixels[4*x]==255 ? 'L' : all.Pixels[4*x+2]==200 ? '.' : '?'));
        }
        Expect(Row(0,TrinityModel.Address.Repeat)=="LL..","over the eye");
        Expect(Row(.5f,TrinityModel.Address.Repeat)=="..LL","repeated");
        Expect(Row(.5f,TrinityModel.Address.Clamp)=="....","held at its edge");
        Expect(Row(1,TrinityModel.Address.Mirror)=="..LL","mirrored");
    }

    static void CheckVisibility()
    {
        // A visibility-only clip with the final key in the next byte.
        using var bytes=new MemoryStream();
        using var w=new BinaryWriter(bytes);
        foreach (int word in new[]{0x60000,2,0,4,32,6,14,36,8,1,4}) w.Write(word);
        w.Write("fin");
        w.Write((ushort)0x102);
        var data=bytes.ToArray();
        var clip=AlolaMotion.Read(data,new TrinityModel());
        if (clip.Frames!=9 || !clip.Visibility["fin"].SequenceEqual(new byte[]{2,1}))
            throw new Exception("Visibility track frame packing");
        data[24]=13;
        try { AlolaMotion.Read(data,new TrinityModel()); }
        catch (InvalidDataException) { return; }
        throw new Exception("Visibility data crossed a section boundary");
    }

    static void CheckProjection()
    {
        var seam=new TrinityTexture(2,1,new byte[]{0,0,0,255,40,0,0,255});
        float Boundary(TrinityModel.Address mode)=>NatDexSurface.Sample(seam,System.Numerics.Vector2.Zero,
            mode,TrinityModel.Address.Clamp).X;
        if (Boundary(TrinityModel.Address.Repeat)!=20 || Boundary(TrinityModel.Address.Clamp)!=0 ||
            Boundary(TrinityModel.Address.Mirror)!=0) throw new Exception("Wrong donor seam addressing");
        var mesh=new TrinityModel();
        mesh.Surfaces["cloth"]=new TrinityModel.Surface();
        mesh.Surfaces["cloth"].Maps["BaseColorMap"]=("ink",TrinityModel.Address.Repeat,TrinityModel.Address.Clamp);
        mesh.Parts.Add(new TrinityModel.Part {
            Material="cloth", Position=new float[]{0,0,0,1,0,0,0,1,0},
            UV=new float[]{1,0,2,0,1,1}, Indices=new[]{0,1,2}
        });
        var surface=mesh.Surfaces["cloth"];
        surface.Maps["AOMap"]=("occlusion",TrinityModel.Address.Repeat,TrinityModel.Address.Clamp);
        surface.Scalars["NormalU"]=surface.Scalars["NormalV"]=1;
        surface.Scalars["NormalX"]=surface.Scalars["NormalY"]=0;
        mesh.Parts[0].Normal=new float[]{0,0,1,0,0,1,0,0,1};
        var normals=NatDexSurface.TangentMap(mesh,"cloth",new TrinityTexture(2,2,
            Enumerable.Repeat(new byte[]{225,128,200,255},4).SelectMany(x=>x).ToArray()));
        if (!normals.Pixels.Take(4).SequenceEqual(new byte[]{255,127,127,225}))
            throw new Exception("Tangent axes or normal packing");
        var donor=new NatDexSurface(mesh,new Dictionary<string,TrinityTexture>{
            ["cloth"]=new TrinityTexture(1,1,new byte[]{11,12,13,255})
        },new Dictionary<string,TrinityTexture>{
            ["occlusion"]=new TrinityTexture(1,1,new byte[]{90,90,90,255})
        });
        var src=Enumerable.Repeat((byte)10,128*8*4).ToArray();
        var maps=new Dictionary<string,TrinityTexture>{["cloth"]=new TrinityTexture(128,8,src)};
        if (donor.Upgrade(mesh,maps)==0 || maps["cloth"].Width!=512 ||
            !maps["cloth"].Pixels.Take(4).SequenceEqual(new byte[]{10,10,10,10}) || maps["cloth"].Pixels[^4]!=10)
            throw new Exception("Projected detail must preserve flat recipient colour and alpha");
        if (!maps["Ambient:cloth"].Pixels.Take(4).SequenceEqual(new byte[]{0,165,128,255}))
            throw new Exception("Projected ambient channel");
        maps.Remove("Ambient:cloth");
        Array.Fill(src,(byte)220);
        maps["cloth"]=new TrinityTexture(128,8,src);
        if (donor.Upgrade(mesh,maps)!=0 || maps["cloth"].Width!=128)
            throw new Exception("Distinct markings should survive projection");
    }
}
