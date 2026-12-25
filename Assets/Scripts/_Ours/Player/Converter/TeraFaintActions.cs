// PC platform layer: read the actor and trainer cues in Violet's OutDead timelines.
using System;
using System.IO;
using System.Linq;
using Cue = PcConvert.TrinityTimeline.Cue;

namespace PcConvert
{
    // The timeline runs independently of the battler's animation. SetMasterSpeed
    // changes the pose clock, not camera keys, particle births or the recall.
    internal sealed class TeraFaintActions
    {
        internal readonly int Down,Release,Hide,Return,ReturnEnd,Attach,Detach,BallShow,BallHide;
        internal readonly int[] Withstand;
        internal readonly int AwaitLimit;
        internal readonly bool BlendWait;
        // AwaitableAnimationState waits on the trainer controller, not on
        // the length of OutDead's one-tick command. A clip has frames 0..N-1.
        internal static int TrainerLimit(int release,int frames,float blendTicks,int deadline) =>
            Math.Min(deadline,checked(release+frames-1+Math.Max(1,(int)MathF.Ceiling(blendTicks))));
        internal readonly string Socket,Pivot;
        internal readonly Cue Shrink;
        // OutDead assigns ATK visibility independently of SetScale. There is
        // no matching show on the trainer's await or camera reset.
        internal struct RecallVisibility
        {
            internal bool Hidden { get; private set; }
            internal bool Changed(bool sameFaint,bool violetRecall,int tick,int hide)
            {
                bool next=sameFaint && (Hidden || violetRecall && tick>=hide);
                if (Hidden==next) return false;
                Hidden=next;
                return true;
            }
        }
        readonly (int tick,bool show)[] otherVisibility;
        internal bool ShowOthers(int tick)=>ShowOthers(otherVisibility,tick);
        internal static bool ShowOthers((int tick,bool show)[] keys,int tick)
        {
            // Duplicate Camera and Track3 writes are assignments, not
            // nested locks. The first restore must take effect immediately.
            for (int i=keys.Length-1;i>=0;i--)
                if (tick>=keys[i].tick) return keys[i].show;
            return true;
        }
        readonly int slow;
        readonly float slowRate,releaseRate;

        internal TeraFaintActions(TrinityTimeline track)
        {
            // Lustre's trainer is on foot. The parallel TR_RIDER track belongs to
            // the PlayerRide=Ride condition and must not dispatch a second trigger.
            Cue[] Keys(string target,string command) => track.Events
                .Where(c=>c.Target==target && c.Command==command).OrderBy(c=>c.Start).ToArray();
            int Toggle(string target,string name,bool value) => Keys(target,"Animation/SetBool")
                .Only(c=>c.Name("Name")==name && c.Flag("Param")==value).Start;
            int Visible(string target,bool value) => Keys(target,"Model/SetVisibility")
                .Only(c=>c.Flag("Visibility")==value).Start;

            otherVisibility=track.Events.Where(c=>c.Command=="Model/SetAllOtherVisibility")
                .OrderBy(c=>c.Start).Select(c=>(c.Start,c.Flag("Visibility"))).Distinct().ToArray();
            Down=Toggle("ATK","down01_bool",true);
            Release=Toggle("ATK","down01_bool",false);
            var speed=Keys("ATK","Animation/SetMasterSpeed");
            if (speed.Length!=2 || speed.Any(c=>c.Flag("Restore")) || speed[1].Start!=Release)
                throw new InvalidDataException("Unrecognized faint speed keys");
            slow=speed[0].Start;
            slowRate=speed[0].Scalar("Speed");
            releaseRate=speed[1].Scalar("Speed");
            var scale=Keys("ATK","GameObject/SetScale");
            if (scale.Length!=2 || scale[0].Vector("Scale")!=(1f,1f,1f) || scale[1].Vector("Scale")!=default ||
                scale.Any(c=>c.Flag("isRelative")) || scale[0].Start!=Release)
                throw new InvalidDataException("Unrecognized faint scale keys");
            Shrink=scale[1];
            Pivot=Shrink.Name("NodeName");
            Hide=Visible("ATK",false);
            if (!float.IsFinite(slowRate) || !float.IsFinite(releaseRate) || slowRate<=0 || releaseRate<=0 ||
                Down<0 || Down>=slow || slow>=Release || Release>=Shrink.Start || Shrink.Start>=Hide ||
                Hide>=Shrink.End || Shrink.End>track.Duration || Pivot.Length==0)
                throw new InvalidDataException("Invalid faint action timing");

            Withstand=Keys("TR","Animation/SetTrigger").Where(c=>c.Name("Trigger")=="withstand_trigger")
                .Select(c=>c.Start).ToArray();
            Return=Toggle("TR","ball_return_bool",true);
            ReturnEnd=Toggle("TR","ball_return_bool",false);
            var wait=Keys("TR","Animation/AwaitableAnimationState").Only();
            float timeout=wait.Scalar("AwaitableSecond");
            if (wait.Name("State")!="battlewait_loop" || wait.Name("PartsName")!="default" ||
                wait.Start<ReturnEnd || !float.IsFinite(timeout) || timeout<=0)
                throw new InvalidDataException("Invalid faint trainer wait");
            AwaitLimit=checked(wait.Start+(int)MathF.Ceiling(timeout*60));
            BlendWait=wait.Flag("IsBlendWait");
            var attach=Keys("BALL_1","GameObject/AttachTransform").Only(c=>c.Name("Target")=="TR");
            Socket=attach.Name("Node");
            Attach=attach.Start;
            Detach=attach.End;
            BallShow=Visible("BALL_1",true);
            BallHide=Visible("BALL_1",false);
            if (Withstand.Length!=2 || Withstand[1]<=Withstand[0] || Withstand.Any(t=>t<0 || t>=Return) || Return>=ReturnEnd ||
                Return>Attach || Attach>BallShow || BallShow>=BallHide || BallHide>Detach ||
                Detach>track.Duration || ReturnEnd>track.Duration || Socket.Length==0)
                throw new InvalidDataException("Invalid trainer recall timing");
        }

        // Absolute sampling also works across skipped frames or a paused battle.
        internal static float PoseTicks(float tick,int begin,int change,int end,float rate,float after) =>
            Math.Max(0,Math.Min(tick,change)-begin)+rate*Math.Max(0,Math.Min(tick,end)-change)+
            after*Math.Max(0,tick-end);

        internal float DownTicks(float tick) => PoseTicks(tick,Down,slow,Release,slowRate,releaseRate);
        internal float ActorScale(float tick) => 1-TrinityTimeline.Ease(Shrink.OptionalEase,Shrink.Start,Shrink.End,tick);

        // Resolve the Base layer's battle states. The field and riding graphs have
        // other clips with the same action names. The importer supplies a cached
        // reader so these clips share the existing orb trainer's controller files.
        internal sealed class Trainer
        {
            internal readonly TrinityModel Rig=new();
            internal readonly TrinityMotion[] Withstand,Recall;
            internal readonly float WithstandFade,RecallFade,WaitFade;
            internal readonly TrinityMotion Wait;
            internal int EndTick(TeraFaintActions actions) =>
                TrainerLimit(actions.ReturnEnd,Recall[2].Frames,
                    actions.BlendWait && Wait!=null ? WaitFade : 0,actions.AwaitLimit);
            internal int RecallStart(TeraFaintActions actions) =>
                Math.Max(actions.Return,actions.Withstand[1]+Withstand[2].Frames-1);

            internal Trainer(Func<string,byte[]> read)
            {
                const string root="chara/motion_pc/base/";
                const string battle="Top/pc_battle";
                Rig.Skeleton(new TrinityTable(read("chara/model_pc_base/model/p0_base.trskl")));
                var machines=new TrinityTable(read(root+"p0_base.tracs")).Table(0).Children(0)
                    .Only(layer=>layer.Text(0)=="Base").Table(1).Children(5)
                    .Only(state=>state.Text(0)==battle).Children(5).ToArray();
                var clips=new TrinityTable(read(root+"p0_base.tracr")).Table(0).Children(0).ToArray();

                TrinityMotion Motion(TrinityTable state)
                {
                    var key=state.Table(3).Table(0).Text(0);
                    var clip=clips.Only(c=>c.Text(0)==key).Table(3);
                    var motion=new TrinityMotion(read(root+clip.Table(0).Text(0)));
                    if (motion.Frames<2 || motion.Fps!=60 || !Rig.Bones.Any(b=>motion.Bones.ContainsKey(b.Name)))
                        throw new InvalidDataException("Invalid trainer faint clip");
                    return motion;
                }

                (TrinityMotion[] clips,float fade) Action(string branch,string name,string condition)
                {
                    string path=battle+"/"+branch;
                    var states=machines.Only(m=>m.Text(0)==path).Children(5).ToArray();
                    var names=new[]{"start","loop","end"}.Select(phase=>path+"/"+name+"_"+phase).ToArray();
                    var result=new TrinityMotion[names.Length];
                    float fade=0;
                    for (int i=0;i<names.Length;i++)
                    {
                        var state=states.Only(s=>s.Text(0)==names[i]);
                        if (i+1<names.Length)
                        {
                            var link=state.Children(4).Only(t=>t.Text(0)==names[i+1]);
                            if (i==1)
                            {
                                if (!link.Children(6).Any(c=>c.Text(0)==condition))
                                    throw new InvalidDataException("Missing trainer faint loop exit");
                                // Same transition field as TeraScene.Trainer's orb release.
                                fade=link.Has(3) ? (float)link.Floats(3,1)[0]*60 : 0;
                                if (!float.IsFinite(fade) || fade<0) throw new InvalidDataException("Invalid trainer fade");
                            }
                        }
                        result[i]=Motion(state);
                    }
                    return (result,fade);
                }
                (Withstand,WithstandFade)=Action("withstand01","withstand","withstand_trigger");
                (Recall,RecallFade)=Action("ball_return_bool","ball_return","ball_return_bool");
                const string wait=battle+"/battlewait_loop";
                var exit=machines.Only(m=>m.Text(0)==battle+"/ball_return_bool").Children(4)
                    .Only(t=>t.Text(0)==wait);
                WaitFade=exit.Has(3) ? (float)exit.Floats(3,1)[0]*60 : 0;
                if (!float.IsFinite(WaitFade) || WaitFade<0)
                    throw new InvalidDataException("Invalid trainer return transition");
                // WriteTrainer's cached reader collects this dependency during
                // import. Older layers can still play their complete end clip.
                try { Wait=Motion(machines.Only(m=>m.Text(0)==wait)); }
                catch (FileNotFoundException) { }      // (in the game too)
            }
        }
    }
}
