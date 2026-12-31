// PC platform layer: resolve Violet transformation scene clips from the local archive.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    // A type's scene object supplies the particle components for its own
    // tracks. Loading all matching names in the timeline stacks every type.
    internal sealed class TeraScene
    {
        const string Start="effect/battle_ej/ej_transform_start";
        internal const string Common=Start+"/ej_transform_start_0.trsot";
        internal static string Typed(int type,bool mask=false)
        {
            string id=TeraMedia.Suffix(type)+(mask ? "_mask" : "");
            return Start+id+"/ej_transform_start"+id+"_0.trsot";
        }

        // Full plays the whole of ej_transform01. Short (TERASTAL_RESEARCH 5.4) plays its own frames from the orb burst
        // (c03_item_flash) to the gem exchange on BDSP's battle camera, then lets the shatter run out; Violet's shorter
        // ej_transform04 is still a 10.6 s cut with its own cameras, so it is not used.
        internal const string Timeline="demo/ej/ej_transform01/ej_transform01.trtml";

        const string MaskDir="demo/ej/ej_transform01_mask/";
        internal const string MaskTimeline=MaskDir+"ej_transform01_mask.trtml";
        internal const string TurtleTimeline="demo/ej/ej_transform01_trtl/ej_transform01_trtl.trtml";
        internal const string TurtleObject=Start+"99_trtl/ej_transform_start99_trtl_0.trsot";
        internal static string[] Objects(int type,bool mask,bool turtle)
        {
            if (turtle && (mask || type!=19) || mask && !TeraMedia.MaskScene(type,1017))
                throw new InvalidDataException("Wrong Tera activation type");
            return mask ? new[]{Common,Typed(type),Typed(type,true)} :
                turtle ? new[]{Common,TurtleObject} : new[]{Common,Typed(type)};
        }
        internal readonly bool Mask,Turtle;
        internal readonly int TurtleScaleAt;
        internal readonly TrinityTimeline.Cue Form,MaskCamera;

        // Tball_core has no transform keys. Its scene socket supplies the
        // transform throughout the grip, throw and landing.
        internal sealed class OrbCore
        {
            internal readonly string Socket;
            internal readonly double[] Scale,Rotation,Position;
            internal OrbCore(TrinityTable node)
            {
                Socket=node.Text(4);
                var pose=node.Table(1);
                Scale=pose.Floats(0,3,1);
                var angles=pose.Floats(1,3);
                Position=pose.Floats(2,3);
                if (string.IsNullOrEmpty(Socket) || Scale.Any(x=>!(x>0 && x<=float.MaxValue)) ||
                    angles.Any(x=>!double.IsFinite(x)) || Position.Any(x=>!double.IsFinite(x)))
                    throw new InvalidDataException("Invalid Tera orb core attachment");
                Rotation=TeraMedia.SceneSocketRotation(angles);
            }
        }
        internal OrbCore Core { get; private set; }

        internal sealed class Camera
        {
            internal readonly int Start,Frames;
            internal readonly string Path;
            internal readonly TrinityMotion.Track Rotation,Position,Fov;
            internal Camera(int start,string path,byte[] bytes)
            {
                Start=start;
                Path=path;
                var root=new TrinityTable(bytes);
                var header=root.Table(0);
                var camera=root.Table(1);
                var lens=camera.Table(1);
                var pose=camera.Table(2);
                Frames=header.Int(1);
                // Unlike the Z-A gesture camera these clips animate the lens.
                if (Frames<=0 || Frames>100000 || header.Int(2)!=60)
                    throw new InvalidDataException("Invalid Tera camera duration");
                // The mask shots hold a constant lens, and their form-change
                // hold has only one inline sample for each transform channel.
                byte[] Channel(TrinityTable source,int key,int width)
                {
                    var samples=source.Table(key+1);
                    return source.U8(key) switch {
                        1=>samples.Inline(0,width),
                        2 when samples.Count(0,width)==Frames=>samples.Elements(0,width),
                        _=>throw new InvalidDataException("Invalid Tera camera tracks")
                    };
                }
                Rotation=new TrinityMotion.Track(Channel(pose,0,6),null,true);
                Position=new TrinityMotion.Track(Channel(pose,2,12),null,false);
                var values=Channel(lens,4,4);
                var fov=new float[values.Length/4];
                Buffer.BlockCopy(values,0,fov,0,values.Length);
                if (fov.Any(x=>!(x>0 && x<MathF.PI)) || Position.values.Any(x=>!float.IsFinite(x)))
                    throw new InvalidDataException("Invalid Tera camera sample");
                Fov=new TrinityMotion.Track(fov,1);
            }
        }

        internal readonly TrinityTimeline Track;
        internal readonly TrinityTimeline.Cue[] Field;
        internal readonly TrinityTimeline.Cue Reset;
        internal readonly int Change,Roar,FinalBurst;
        // The frames played: [First, Last). Full: the whole timeline. Short: orb burst to the end of the shatter.
        internal readonly int First,Last;
        internal readonly bool Brief;
        // Where the orb lands at the attacker (its last flight key before the burst). Short has no orb to carry the burst.
        internal readonly TrinityTimeline.Cue Landing;
        internal readonly List<Camera> Cameras=new();
        // The scene can outlive the selected camera. Mask uses a reset,
        // while the other cuts explicitly reselect the field camera.
        internal readonly int CameraEnd;
        internal static int CameraRelease(IEnumerable<(string target,string command,int tick)> keys,int end)
        {
            foreach (var key in keys)
                if (key.target=="CAM" && key.command is "Camera/SelectThis" or "Title/Battle/ResetBattleCamera")
                    end=Math.Min(end,key.tick);
            return end;
        }
        internal readonly Dictionary<string,string> Banks=new(StringComparer.Ordinal);
        // Emitters a Short window with the throw opens on: emitted before the window and not stopped by its start,
        // the orb's charge in the hand. They keep their source emit tick, so they show the age they have in Violet.
        internal readonly HashSet<string> Live=new(StringComparer.Ordinal);

        internal TeraScene(Func<string,byte[]> read,int type,bool brief,bool water=false,bool floating=false,bool toss=false,bool mask=false,bool turtle=false)
        {
            Brief=brief;
            var objects=Objects(type,mask,turtle);
            Mask=mask;
            Turtle=turtle;
            Track=new TrinityTimeline(read(mask ? MaskTimeline : turtle ? TurtleTimeline : Timeline),(field,value)=>field switch
            {
                "PlayerRide"=>value=="NoRide",
                "PokeAnimeState"=>water && value=="Poke1Water",
                "PokeGroundState"=>floating && value=="Poke2Float",
                _=>false
            });
            var events=Track.Events.OrderBy(c=>c.Start).ToArray();
            CameraEnd=CameraRelease(events.Select(c=>(c.Target,c.Command,c.Start)),Track.Duration);
            // The trainer cut darkens the arena, then holds the same tint.
            // A second fade from white after the first key would flash.
            Field=events.Where(c=>TrinityTimeline.MoveField(c.Command,c.Target)).ToArray();
            if (Field.Length==0) throw new InvalidDataException("No Tera arena light");
            for (int i=1;i<Field.Length;i++)
                if (Field[i-1].End!=Field[i].Start+(mask ? 1 : 0) || Field[i-1].Target!=Field[i].Target)
                    throw new InvalidDataException("Discontinuous Tera arena light");
            Reset=events.Only(c=>c.Command=="Light/ResetDirectApplier" &&
                c.Target==Field[0].Target && c.Start==Field.Last().End+(mask ? 1 : 0));
            if (mask || turtle)
            {
                // The ordinary ChangeGem command is absent. FormChange runs
                // behind the crystal, then the actor and gem become visible together.
                Form=events.Only(c=>c.Command=="Title/Battle/FormChange" && c.Target=="ATK");
                if (turtle)
                    TurtleScaleAt=events.Only(c=>c.Target=="cam_adjust_scale" && c.Command=="Title/Battle/AdjustScaleTarget").Start;
                else MaskCamera=events.Only(c=>c.Target=="Camera_mask" && c.Command=="GameObject/AttachTransform" &&
                    c.Name("Target")=="cam_offset");
                Change=events.Only(c=>c.Command=="Title/Battle/SetGemObjectVisible" && c.Target=="ATK" &&
                    c.Flag("CrownVisible") && c.Flag("ShaderVisible")).Start;
                if (Form.End>Change || mask && !events.Any(c=>c.Target=="ATK" && c.Command=="Animation/SetBool" &&
                    c.Name("Name")=="takara_form_enabled" && c.Flag("Param") && c.Start==Form.End) ||
                    !events.Any(c=>c.Start==Change && c.Command=="Model/SetVisibility" && c.Target=="ATK" && c.Flag("Visibility")))
                    throw new InvalidDataException("Invalid Tera form exchange");
            }
            else Change=events.Only(c=>c.Command=="Title/Battle/ChangeGem" && c.Target=="ATK").Start;
            if (Change<=0 || Change>=Track.Duration) throw new InvalidDataException("Invalid gem exchange");
            // The monster action graph uses one_attack selector 4 for roar01.
            // SetInt follows SetTrigger at the same tick, so resolve the pair
            // before dispatch. MotionType 4 would select a different animation.
            Roar=events.Only(c=>c.Target=="ATK" && c.Command=="Animation/SetTrigger" &&
                c.Name("Trigger")=="one_attack_trigger").Start;
            if (!events.Any(c=>c.Start==Roar && c.Target=="ATK" && c.Command=="Animation/SetInt" &&
                c.Name("Name")=="one_attack_int" && c.Integer("Param")==4))
                throw new InvalidDataException("Unknown Tera release pose");
            FinalBurst=events.Only(c=>c.Command=="Particle/Emit" &&
                c.Target=="c07_last_shock01_"+(turtle ? "trtl" : TeraMedia.Suffix(type))).Start;
            if (Roar<=Change || FinalBurst<Roar || FinalBurst>=Track.Duration)
                throw new InvalidDataException("Invalid Tera release timing");
            First=0;
            Last=Track.Duration;
            var burst=events.Only(c=>c.Target=="c03_item_flash" && c.Command=="Particle/Emit").Start;
            Landing=events.Where(c=>c.Target=="Tball" && c.Command=="GameObject/SetTranslation" && c.Name("Target")=="ATK" &&
                c.Start<burst).OrderBy(c=>c.Start).LastOrDefault();
            if (brief)
            {
                // The shatter (c04_flash01_NN) starts just before the exchange and is stopped together at its end.
                var shatter=events.Where(c=>c.Command=="Particle/Stop" && c.Start>=Change &&
                    c.Target.StartsWith("c04_flash01_",StringComparison.Ordinal)).Select(c=>c.Start).DefaultIfEmpty(-1).Min();
                if (burst>=Change || shatter<0 || Landing.Command==null) throw new InvalidDataException("Invalid Tera short window");
                // With the trainer's throw the window opens at the throw trigger (TERASTAL_RESEARCH, Short mode).
                First=toss ? events.Only(c=>c.Target=="TR" && c.Command=="Animation/SetTrigger" &&
                    c.Name("Trigger")=="ej_transform01_c02_trigger").Start : burst;
                Last=shatter;
            }
            var loaded=new Dictionary<string,string>();
            foreach (var cue in events)
            {
                if (cue.Command=="CameraAnimation/Load") loaded[cue.Target]=cue.Name("FilePath");
                if (cue.Command!="CameraAnimation/Play") continue;
                loaded.TryGetValue(cue.Target,out string camera);
                if (mask && cue.Target=="Camera_mask")
                {
                    // The first load brings in the whole mask camera pack.
                    // The hold's event still uses its story-scene name. Its
                    // constant SRT matches both neighbouring clip endpoints.
                    camera=cue.Name("fileName") switch {
                        "ej_transform01_mask_cam_c005"=>camera,
                        "ej_transform_lastmask_cam_05_loop"=>MaskDir+"ej_transform01_mask_cam_c005_loop.trcma",
                        "ej_transform01_mask_cam_c006"=>MaskDir+"ej_transform01_mask_cam_c006.trcma",
                        _=>throw new InvalidDataException("Unknown mask camera")
                    };
                }
                if (camera==null || !camera.StartsWith("demo/ej/",StringComparison.Ordinal) ||
                    !camera.EndsWith(".trcma",StringComparison.Ordinal))
                    throw new InvalidDataException("Missing Tera camera");
                Cameras.Add(new Camera(cue.Start,camera,read(camera)));
                loaded.Remove(cue.Target);
            }
            // The mask cut resets to the battle camera before the last clip ends.
            if (Cameras.Count==0 || Cameras.Last().Start+Cameras.Last().Frames<Track.Duration ||
                !mask && Cameras.Last().Start+Cameras.Last().Frames!=Track.Duration)
                throw new InvalidDataException("Incomplete Tera camera sequence");

            if (brief && (toss || turtle || mask))
                foreach (var emit in events.Where(c=>c.Command=="Particle/Emit" && c.Start<First &&
                    (toss || c.Target=="c03_fade")))
                    if (!events.Any(c=>c.Target==emit.Target && c.Command=="Particle/Stop" && c.Start>=emit.Start &&
                        c.Start<First && TrinityTimeline.StopActs(c))) Live.Add(emit.Target);
            var wanted=events.Where(c=>c.Command=="Particle/Emit" && (!brief || c.Start>=First && c.Start<=(mask ? Last : Change)))
                .Select(c=>c.Target).Concat(Live).ToHashSet();
            void Collect(TrinityTable node,string target,int depth)
            {
                if (depth>64) throw new InvalidDataException("Invalid Tera scene depth");
                string kind=node.Text(0);
                if (kind=="trinity_SceneObject")
                {
                    var obj=new TrinityTable(node.Blob(1));
                    if (target=="Tball" && obj.Text(0)=="Tball_core") Core=new OrbCore(obj);
                    target=obj.Text(0);
                }
                if (kind=="trinity_ParticleComponent" && wanted.Contains(target))
                {
                    string path=new TrinityTable(node.Blob(1)).Text(0);
                    if (!path.StartsWith(Start,StringComparison.Ordinal) ||
                        !path.EndsWith(".ptcl",StringComparison.Ordinal) || (!Banks.TryAdd(target,path) && Banks[target]!=path))
                        throw new InvalidDataException("Invalid Tera emitter "+target);
                }
                foreach (var child in node.Children(2)) Collect(child,target,depth+1);
            }
            foreach (string scene in objects)
                foreach (var node in new TrinityTable(read(scene)).Children(4)) Collect(node,"",0);
            foreach (string target in wanted)
                if (!Banks.ContainsKey(target) && !OtherType(target,type))
                    throw new InvalidDataException("Unresolved Tera emitter "+target);
        }

        internal static bool OtherType(string target,int type)
        {
            if (!(target.StartsWith("appear01_",StringComparison.Ordinal) ||
                  target.StartsWith("appear02_",StringComparison.Ordinal) ||
                  target.StartsWith("c04_flash01_",StringComparison.Ordinal) ||
                  target.StartsWith("c07_last_shock01_",StringComparison.Ordinal) ||
                  target.StartsWith("c07_last_shock02_",StringComparison.Ordinal))) return false;
            string id=target.Substring(target.LastIndexOf('_')+1);
            return id!=TeraMedia.Suffix(type) && (id=="99" || id.Length==2 && int.TryParse(id,out int n) && (uint)n<18);
        }

        // Bind the unmounted trainer's graph, not every clip in the player archive.
        // The start state chains to a loop. Only the second timeline trigger throws.
        internal sealed class Trainer
        {
            const string Motion="chara/motion_pc/base/";
            internal const string OrbDir=Start+"/ob0228_takaraball/";
            const string Orb=OrbDir+"ob0228_00";
            internal readonly TrinityModel Rig=new(),Ball;
            internal readonly TrinityMotion Raise,Hold,Throw,OrbMotion;
            internal readonly int Begin,Release,Detach,Hide;
            // Frames into the throw clip where the release transition enters it, and its cross-fade in frames.
            internal readonly float ThrowStart,ThrowFade;
            internal readonly string Socket,LandingNode;
            internal readonly (float x,float y,float z) GripRotation;
            readonly TrinityTimeline.Cue launch,land,spin,stop;
            internal readonly List<(string material,string shader,int index)> Programs=new();

            // A Standard key spans three words. Transparent needs two.
            // CharacterJewel has no options and exactly one program. Resolve
            // the file's field indices rather than assuming static/dynamic
            // options occupy a single word each.
            internal static int Program(TrinityTable shader,TrinityTable pass,byte[] bank)
            {
                if (bank.Length<136 || BitConverter.ToUInt32(bank,0)!=0x48534e42 ||
                    BitConverter.ToInt32(bank,28)!=bank.Length || shader.Text(0)!=pass.Text(0))
                    throw new InvalidDataException("Invalid Tera orb program bank");
                int count=BitConverter.ToInt32(bank,124);
                int size=shader.Count(4);
                if (count<1 || count>bank.Length/64 || size%count!=0 || size/count>3)
                    throw new InvalidDataException("Invalid Tera orb variant count");
                if (size==0)
                {
                    if (count==1 && !shader.Children(2).Any() && !shader.Children(3).Any()) return 0;
                    throw new InvalidDataException("Missing Tera orb variant keys");
                }
                var words=new int[size/count];
                var options=pass.Children(1).ToDictionary(k=>k.Text(0),k=>k.Text(1));
                foreach (var field in shader.Children(2).Concat(shader.Children(3)))
                {
                    int word=field.U8(4),shift=field.U8(5),mask=field.Int(6),value=field.U8(2);
                    if (options.TryGetValue(field.Text(0),out var setting))
                        value=field.Children(1).Select(c=>c.Text(0)).ToList().IndexOf(setting);
                    if (word>=words.Length || shift>31 || value<0 || mask==0 ||
                        (((long)value<<shift)&~(long)(uint)mask)!=0)
                        throw new InvalidDataException("Invalid Tera orb option "+field.Text(0));
                    words[word]|=value<<shift;
                }
                return FindProgram(shader.Elements(4,4),words);
            }

            internal static int FindProgram(byte[] keys,int[] words)
            {
                if (words.Length is <1 or >3 || keys.Length%(words.Length*4)!=0)
                    throw new InvalidDataException("Invalid orb key stride");
                int count=keys.Length/(4*words.Length);
                for (int i=0;i<count;i++)
                {
                    int j=0;
                    while (j<words.Length && words[j]==BitConverter.ToInt32(keys,4*(words.Length*i+j))) j++;
                    if (j==words.Length) return i;
                }
                throw new InvalidDataException("Unavailable Tera orb shader variant");
            }
            internal readonly Dictionary<string,float[]> BallColors=new();

            internal Trainer(Func<string,byte[]> read,TrinityTimeline timeline)
            {
                var events=timeline.Events;
                int Trigger(string name)=>events.Only(c=>c.Target=="TR" && c.Command=="Animation/SetTrigger" &&
                    c.Name("Trigger")==name).Start;
                Begin=Trigger("ej_transform01_c01_trigger");
                Release=Trigger("ej_transform01_c02_trigger");
                var attach=events.Only(c=>c.Target=="Tball" && c.Command=="GameObject/AttachTransform" && c.Name("Target")=="TR");
                Detach=attach.End;
                Socket=attach.Name("Node");
                Hide=events.Only(c=>c.Target=="Tball" && c.Command=="Model/SetVisibility" && !c.Flag("Visibility")).Start;
                GripRotation=events.Only(c=>c.Target=="Tball" && c.Start==Begin &&
                    c.Command=="GameObject/SetRotation").Vector("Rotation");
                // The camera cut at detach restarts the prop in the attacker's
                // coordinate system. Do not lerp across that cut from the hand.
                TrinityTimeline.Cue OrbKey(int frame,string command)=>events.Only(c=>c.Target=="Tball" &&
                    c.Start==frame && c.Command==command && c.Name("Target")=="ATK");
                launch=OrbKey(Detach,"GameObject/SetTranslation");
                land=OrbKey(launch.End,"GameObject/SetTranslation");
                spin=OrbKey(Detach,"GameObject/SetRotationByTarget");
                stop=OrbKey(spin.End,"GameObject/SetRotationByTarget");
                LandingNode=launch.Name("Node");
                if (LandingNode.Length==0 || LandingNode!=land.Name("Node") ||
                    launch.Integer("TransformType")!=2 || land.Integer("TransformType")!=2 ||
                    land.End<=land.Start || stop.End<=stop.Start || land.End>Hide || stop.End>Hide)
                    throw new InvalidDataException("Invalid orb flight keys");
                Rig.Skeleton(new TrinityTable(read("chara/model_pc_base/model/p0_base.trskl")));
                if (attach.Start!=Begin || Begin>=Release || Release>=Detach || Detach>=Hide ||
                    !Rig.Bones.Any(b=>b.Name==Socket)) throw new InvalidDataException("Invalid trainer orb socket or release");

                var top=new TrinityTable(read(Motion+"p0_base.tracs")).Table(0).Children(0)
                    .Only(layer=>layer.Text(0)=="Base").Table(1);
                var states=top.Children(5).Only(s=>s.Text(0)=="Top/pc_battle")
                    .Children(5).Only(s=>s.Text(0)=="Top/pc_battle/demo").Children(5);
                var refs=new TrinityTable(read(Motion+"p0_base.tracr")).Table(0).Children(0);
                const string prefix="Top/pc_battle/demo/transform01_";
                TrinityMotion Clip(string state,string next)
                {
                    var node=states.Only(s=>s.Text(0)==prefix+state);
                    if (next!=null && !node.Children(4).Any(v=>v.Text(0)==prefix+next))
                        throw new InvalidDataException("Missing orb motion transition");
                    string key=node.Table(3).Table(0).Text(0);
                    var clip=refs.Only(r=>r.Text(0)==key).Table(3);
                    if (clip.Has(2)) read(Motion+clip.Table(2).Text(0));
                    var motion=new TrinityMotion(read(Motion+clip.Table(0).Text(0)));
                    if (motion.Fps!=60 || motion.Frames<2 || !Rig.Bones.Any(b=>motion.Bones.ContainsKey(b.Name)))
                        throw new InvalidDataException("Invalid trainer motion");
                    return motion;
                }
                Raise=Clip("c01_start","c01_loop");
                Hold=Clip("c01_loop","c02");
                Throw=Clip("c02",null);
                // A transition's field 4 is the normalized time it enters its target clip at: the graph's
                // same-clip splits (climb_f_1 -> climb_f_2, land01_1 -> land01_2, ladderup_loop_r -> _l)
                // carry it equal to their exit time (field 2), so the motion continues where it left off.
                // c01_loop -> c02 enters the throw at 0.31. Field 3 (0.1) is its cross-fade; links between two
                // parts of one clip leave it out. Read as seconds on the 60 Hz clips (an assumption: the graph
                // alone cannot tell seconds from normalized time, which would be 8 hold frames instead of 6).
                var release=states.Only(s=>s.Text(0)==prefix+"c01_loop").Children(4).Only(v=>v.Text(0)==prefix+"c02");
                float offset=release.Has(4) ? (float)release.Floats(4,1)[0] : 0,fade=release.Has(3) ? (float)release.Floats(3,1)[0] : 0;
                if (!(offset>=0 && offset<1) || !(fade>=0 && fade<1)) throw new InvalidDataException("Invalid orb throw transition");
                ThrowStart=offset*(Throw.Frames-1);
                ThrowFade=fade*Throw.Fps;
                if (Begin+Raise.Frames>Release || Release+Throw.Frames-1-ThrowStart<Detach)
                    throw new InvalidDataException("Trainer motion outside orb timing");

                read(Orb+".trmdl");
                Ball=TrinityModel.Load(ext=>read(Orb+"."+ext));
                if (!Ball.Bones.Any(b=>b.Name=="loc_attach") || Ball.Parts.Count==0)
                    throw new InvalidDataException("Missing orb grip");
                foreach (var surface in Ball.Surfaces.Values)
                    foreach (var map in surface.Maps.Values) read(OrbDir+map.File);
                // Model surfaces identify the base pass only. The second pass on
                // the opaque parts supplies the orb's crystalline treatment.
                foreach (var material in new TrinityTable(read(Orb+".trmtr")).Children(1))
                foreach (var pass in material.Children(1))
                {
                    string shader=pass.Text(0) switch {
                        "Standard"=>"standard", "Transparent"=>"transparent", "CharacterJewel"=>"character_jewel",
                        _=>throw new InvalidDataException("Unresolved orb material "+pass)
                    };
                    string program="system_resource/gfx2/shader/NX64/env_titan/material/"+shader;
                    var definition=new TrinityTable(read(program+".trsha"));
                    int index=Program(definition,pass,read(program+".bnsh"));
                    Programs.Add((material.Text(0),program+".bnsh",index));
                }
                var action=new TrinityTable(read(Orb+".tracr")).Table(0).Children(0)
                    .Only(r=>r.Text(0)=="ob0228_00").Table(3);
                OrbMotion=new TrinityMotion(read(OrbDir+action.Table(0).Text(0)));
                var colors=new TrinityTable(read(OrbDir+action.Table(1).Text(0)));
                foreach (var shape in colors.Children(1).Where(s=>s.Has(4)))
                    foreach (var material in shape.Table(4).Children(2))
                        foreach (var vector in material.Children(2).Where(v=>v.Text(0)=="BaseColor"))
                        {
                            var value=vector.Table(1);
                            var color=Enumerable.Range(0,4).Select(i=>BitConverter.Int32BitsToSingle(
                                value.Table(i).Children(0).Only().Int(1))).ToArray();
                            if (!Ball.Surfaces.ContainsKey(material.Text(0)) || color.Any(x=>!float.IsFinite(x)))
                                throw new InvalidDataException("Invalid orb color");
                            BallColors.Add(material.Text(0),color);
                        }
            }

            internal (float x,float y,float z) Flight(float frame,bool rotation)
            {
                var from=rotation ? spin : launch;
                var to=rotation ? stop : land;
                string field=rotation ? "Offset" : "Translation";
                var a=from.Vector(field);
                var b=to.Vector(field);
                float t=TrinityTimeline.Ease(to.OptionalEase,to.Start,to.End,frame);
                return (a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t,a.z+(b.z-a.z)*t);
            }

            internal (TrinityMotion motion,float local) Sample(float frame)
            {
                return Sample(frame,Begin,Release,Raise,Hold,Throw,ThrowStart);
            }

            // The hold keeps playing under the throw's cross-fade: its pose and the throw's weight.
            internal (TrinityMotion motion,float local,float weight) Fade(float frame) =>
                frame<Release || frame>=Release+ThrowFade ? (null,0,1) :
                (Hold,Sample(frame,Begin,int.MaxValue,Raise,Hold,Throw).local,(frame-Release)/ThrowFade);

            internal static (TrinityMotion motion,float local) Sample(float frame,int begin,int release,
                TrinityMotion raise,TrinityMotion hold,TrinityMotion toss,float tossStart=0)
            {
                if (frame>=release) return (toss,Math.Min(frame-release+tossStart,toss.Frames-1));
                float age=Math.Max(0,frame-begin);
                if (age<raise.Frames-1) return (raise,age);
                return (hold,(age-(raise.Frames-1))%(hold.Frames-1));
            }
        }

        // Only the bus routed to the master audio device belongs in the
        // speakers. Several events also post a four-channel AkMotion action.
        // Resolve the two parent chains from the supplied banks, independent
        // of action order, channel count, or the encoding of the rumble data.
        internal static bool Audible(byte[] sound,
            Dictionary<uint,(byte type,byte[] body)> actors,Dictionary<uint,(byte type,byte[] body)> buses)
        {
            if (sound.Length<31) throw new InvalidDataException("Truncated Tera sound");
            uint parent=BitConverter.ToUInt32(sound,27);
            uint bus=BitConverter.ToUInt32(sound,23);
            for (int i=0;bus==0 && i<32;i++)
            {
                if (!actors.TryGetValue(parent,out var actor) || actor.type!=7 || actor.body.Length<17 ||
                    actor.body[5]!=0) throw new InvalidDataException("Unknown Tera sound parent");
                bus=BitConverter.ToUInt32(actor.body,9);
                parent=BitConverter.ToUInt32(actor.body,13);
            }
            for (int i=0;i<32;i++)
            {
                if (bus==NatDexVoice.Hash("Master Audio Bus")) return true;
                if (!buses.TryGetValue(bus,out var node) || node.type!=8 || node.body.Length<8)
                    throw new InvalidDataException("Unknown Tera audio bus");
                bus=BitConverter.ToUInt32(node.body,4);
                if (bus==0) return false;
            }
            throw new InvalidDataException("Cyclic Tera audio route");
        }

        // Vorbis cues have a decoded PCM sibling, ADPCM cues are read directly.
        // Use the same file for the asynchronous and synchronous paths.
        internal static string SoundFile(string folder,string name)
        {
            var stem=Path.Combine(folder,NatDexVoice.Hash(name).ToString("x8"));
            return File.Exists(stem+".wav") ? stem+".wav" : stem+".wem";
        }

        internal static int WriteAudio(TrinityArchive archive,string root,string folder,Func<bool> cancelled,Action<string> warn=null)
        {
            string audio=Path.Combine(root,"romfs/audio/wwise/bin/Switch");
            string path=Path.Combine(audio,"PM_SKILLS.bnk");
            string init=Path.Combine(audio,"Init.bnk");
            if (!File.Exists(path) || !File.Exists(init)) return 0;
            var buses=new NatDexVoice.Bank(init);
            NatDexVoice.Bank Open(string file)
            {
                var bank=new NatDexVoice.Bank(file);
                foreach (string pack in new[]{"Stream.pck","SDC0.pck","SDC2.pck"}) bank.Package(Path.Combine(audio,pack),warn,pack=="Stream.pck" ? "Terastal sounds" : null);
                return bank;
            }
            var skills=Open(path);
            NatDexVoice.Bank battle=null;
            var names=new SortedSet<string>(StringComparer.Ordinal);
            void Collect(TrinityTimeline timeline)
            {
                foreach (var cue in timeline.Events.Where(c=>c.Command=="Audio/PostEventAtObject"))
                    names.Add(cue.Name("EventName"));
            }
            if (archive.Has(TeraHit.Scene(0))) names.Add(TeraHit.Audio);
            Collect(new TrinityTimeline(archive.Read(Timeline),(k,v)=>k=="PlayerRide" && v=="NoRide"));
            if (archive.Has(MaskTimeline))
                Collect(new TrinityTimeline(archive.Read(MaskTimeline),(k,v)=>k=="PlayerRide" && v=="NoRide"));
            if (archive.Has(TurtleTimeline))
                Collect(new TrinityTimeline(archive.Read(TurtleTimeline),(k,v)=>k=="PlayerRide" && v=="NoRide"));
            Directory.CreateDirectory(folder);
            void Write(string name)
            {
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                uint id=NatDexVoice.Hash(name);
                // The break and recall are in separate banks. The motion bank
                // also defines the break event, but has no speaker output.
                string file=skills.Nodes.ContainsKey(id) ? path : Path.Combine(audio,"BATTLE_SYSTEM.bnk");
                var bank=file==path ? skills : (battle??=Open(file));
                var parts=bank.SkillParts(name).Where(p=>Audible(p.sound,bank.Nodes,buses.Nodes)).ToArray();
                if (parts.Length!=1) throw new InvalidDataException("Unexpected Tera sound actions");
                byte[] media=parts[0].media;
                string wem=Path.Combine(folder,id.ToString("x8")+".wem");
                if (media.Length>=22 && BitConverter.ToUInt16(media,20)==0xffff)
                {
                    // The recall is Wwise Vorbis, unlike the streamed ADPCM
                    // break. Keep its original media with the local PCM copy.
                    var wave=NatDexMoveMedia.DecodeWave(media,file);
                    NatDexMoveMedia.WaveLayout(wave);
                    File.WriteAllBytes(wem,media);
                    File.WriteAllBytes(Path.ChangeExtension(wem,"wav"),wave);
                }
                else
                {
                    NatDexVoice.DecodeChannels(media);
                    File.WriteAllBytes(wem,media);
                }
            }
            int imported=0;
            void TryWrite(string name)
            {
                // A missing bank affects only that cue.
                // Propagate cancellation and disk errors to the importer.
                try { Write(name); imported++; }
                catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is InvalidDataException or FileNotFoundException))
                {
                    if (SourceFiles.IsFile(ex)) SourceFiles.Left(warn,"the Terastal sound "+name,ex);
                    else SourceFiles.Skipped(warn,$"Skipped Tera sound {name}: {SourceFiles.Why(ex)}");
                }
            }
            foreach (string name in names) TryWrite(name);
            // Finish the activation sounds before consulting optional faint
            // resources, and resolve the shared skills before the battle bank.
            var activation=new HashSet<string>(names,StringComparer.Ordinal);
            foreach (string file in new[]{TeraMedia.FaintTimeline,TeraMedia.MaskTimeline,TeraMedia.TurtleTimeline})
                if (archive.Has(file)) Collect(new TrinityTimeline(archive.Read(file)));
            foreach (string name in names.Where(n=>!activation.Contains(n)).OrderByDescending(n=>skills.Nodes.ContainsKey(NatDexVoice.Hash(n))))
                TryWrite(name);
            return imported;
        }

        internal static int WriteTrainer(TrinityArchive archive,string folder,Func<bool> cancelled)
        {
            var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            byte[] Read(string path)
            {
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                if (!files.TryGetValue(path,out var data)) files.Add(path,data=archive.Read(path));
                return data;
            }
            Trainer trainer;
            try
            {
                var timeline=new TrinityTimeline(archive.Read(Timeline),(k,v)=>k=="PlayerRide" && v=="NoRide");
                trainer=new Trainer(Read,timeline);
                // The same non-riding trainer controller also owns a Terastal
                // faint. Older archives lacking this action can still throw.
                try { _=new TeraFaintActions.Trainer(Read); }
                catch (FileNotFoundException e) when (!SourceFiles.Stops(e)) { }
            }
            catch (FileNotFoundException e) when (!SourceFiles.Stops(e)) { return 0; }
            Directory.CreateDirectory(folder);
            foreach (var pair in files) File.WriteAllBytes(Path.Combine(folder,TeraMedia.FileName(pair.Key)),pair.Value);
            foreach (var group in trainer.Programs.GroupBy(p=>p.shader))
            {
                string bank=TeraMedia.FileName(group.Key);
                var indices=group.Select(p=>p.index).Distinct().OrderBy(i=>i).ToArray();
                using var writer=new BinaryWriter(File.Create(Path.Combine(folder,Path.ChangeExtension(bank,"orb"))));
                writer.Write(Path.GetFileNameWithoutExtension(group.Key));
                writer.Write(indices.Length);
                foreach (int index in indices) writer.Write(index);
            }
            return files.Count;
        }

        internal static int Write(TrinityArchive archive,string folder,Func<bool> cancelled)
        {
            if (!archive.Has(Common) || !archive.Has(Timeline)) return 0;
            var cache=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            byte[] Read(string path)
            {
                if (!cache.TryGetValue(path,out var data)) cache.Add(path,data=archive.Read(path));
                return data;
            }
            var banks=new HashSet<string>();
            var parts=TeraMedia.Owned(archive);
            bool stellar=parts.Contains(TeraMedia.Part.Stellar) && archive.Has(Typed(19));
            foreach (int type in Enumerable.Range(0,18).Concat(stellar ? new[]{19} : Array.Empty<int>()))
                foreach (bool brief in new[]{false,true})
                {
                    if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                    if (!archive.Has(Typed(type))) return 0;
                    // Match runtime stance filters, including cameras loaded through Read.
                    // The full cut includes every emit, including both short throw variants.
                    foreach (bool water in new[]{false,true})
                        foreach (bool floating in new[]{false,true})
                            banks.UnionWith(new TeraScene(Read,type,brief,water,floating).Banks.Values);
                }
            if (parts.Contains(TeraMedia.Part.Mask) && archive.Has(MaskTimeline))
                foreach (int type in new[]{5,9,10,11})
                {
                    if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                    banks.UnionWith(new TeraScene(Read,type,false,mask:true).Banks.Values);
                    banks.UnionWith(new TeraScene(Read,type,true,mask:true).Banks.Values);
                }
            if (parts.Contains(TeraMedia.Part.Turtle) && archive.Has(TurtleTimeline))
            {
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                banks.UnionWith(new TeraScene(Read,19,false,turtle:true).Banks.Values);
                banks.UnionWith(new TeraScene(Read,19,true,turtle:true).Banks.Values);
            }
            if (!banks.All(archive.Has)) return 0;
            Directory.CreateDirectory(folder);
            foreach (var pair in cache) File.WriteAllBytes(Path.Combine(folder,TeraMedia.FileName(pair.Key)),pair.Value);
            foreach (string path in banks)
            {
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                var bytes=archive.Read(path);
                var bank=new TrinityParticles(bytes);
                int count=bank.Programs().Count();
                if (count==0 || bank.Emitters.SelectMany(e=>e.Children.Prepend(e)).Any(e=>(uint)e.ShaderIndex>=(uint)count))
                    throw new InvalidDataException("Invalid activation particle program");
                File.WriteAllBytes(Path.Combine(folder,TeraMedia.FileName(path)),bytes);
            }
            return cache.Count+banks.Count;
        }
    }
}
