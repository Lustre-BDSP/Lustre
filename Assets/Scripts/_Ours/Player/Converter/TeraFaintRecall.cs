// PC platform layer: resolve the linked OutDead recall effects in Violet's scene.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cue = PcConvert.TrinityTimeline.Cue;

namespace PcConvert
{
    internal sealed class TeraFaintRecall
    {
        // "ball" is the flash on the battler. BALL_1 is the separate object
        // in the trainer's hand. All three scenes use the same four banks.
        static readonly Dictionary<string,string> banks=new()
        {
            ["ball"]="effect/battle_eb/eb004/eb004_ballout.ptcl",
            ["beam"]="effect/battle_ee/ee610/ee610_line.ptcl",
            ["bullet"]="effect/battle_ee/ee610/ee610_bullet.ptcl",
            ["yoin"]="effect/battle_ee/ee610/ee610_yoin.ptcl"
        };
        internal static IEnumerable<string> Resources()=>banks.Values;

        internal sealed class Layer
        {
            internal readonly string Target,Bank;
            internal readonly int Start,Stop;
            internal readonly bool Kill,Fade;
            internal readonly (float x,float y,float z) Scale;

            internal Layer(string target,TrinityTimeline timeline,int origin)
            {
                Target=target;
                Bank=banks[target];
                var emit=Single(timeline,target,"Particle/Emit");
                var stop=timeline.Events.Only(c=>c.Target==target && c.Command=="Particle/Stop" && TrinityTimeline.StopActs(c));
                Start=emit.Start;
                Stop=stop.Start;
                Kill=stop.OptionalFlag("Kill")==true;
                Fade=stop.OptionalFlag("Fade")==true;
                var scale=Single(timeline,target,"GameObject/SetScale",origin);
                Scale=scale.Vector("Scale");
                var position=Single(timeline,target,"GameObject/SetTranslation",origin);
                bool beam=target=="beam";
                if (!emit.Flag("Link") || emit.Flag("ForceCalcFrame") || Start<origin || Stop<=Start || Stop>=timeline.Duration ||
                    scale.Flag("isRelative") || scale.End!=origin+1 || scale.Name("NodeName")!="" ||
                    !Valid(Scale.x) || !Valid(Scale.y) || !Valid(Scale.z) || position.End!=origin+1 ||
                    position.Name("Target")!=(beam ? "BALL_1" : "ATK") || position.Name("Node")!=(beam ? "center" : "eff_center01") ||
                    position.Vector("Translation")!=default || position.Flag("RayCast"))
                    throw new InvalidDataException("Unexpected recall placement: "+target);

                if (target is "ball" or "yoin")
                {
                    var orient=Single(timeline,target,"GameObject/SetRotationByTarget",origin);
                    var turn=Single(timeline,target,"GameObject/SetRotation",origin);
                    if (orient.Name("Target")!="ATK" || orient.Vector("Offset")!=default ||
                        !turn.Flag("isRelative") || turn.Vector("Rotation")!=default)
                        throw new InvalidDataException("Unexpected recall orientation: "+target);
                }
                static bool Valid(float v)=>float.IsFinite(v) && v>0;
            }
        }

        static Cue Single(TrinityTimeline timeline,string target,string command,int start=-1) =>
            timeline.Events.Only(c=>c.Target==target && c.Command==command && (start<0 || c.Start==start));

        internal readonly Layer[] Layers;
        internal readonly Cue Length,BeamAim,Travel,BulletAim,Collapse;
        internal readonly (float x,float y,float z) EndScale;

        internal TeraFaintRecall(Func<string,byte[]> read,string timeline)
        {
            var linked=new HashSet<string>();
            void Collect(TrinityTable node,string target,int depth)
            {
                if (depth>64) throw new InvalidDataException("Invalid recall scene depth");
                string kind=node.Text(0);
                if (kind=="trinity_SceneObject") target=new TrinityTable(node.Blob(1)).Text(0);
                if (kind=="trinity_ParticleComponent" && banks.TryGetValue(target,out string expected) &&
                    (new TrinityTable(node.Blob(1)).Text(0)!=expected || !linked.Add(target)))
                    throw new InvalidDataException("Unexpected recall bank: "+target);
                foreach (var child in node.Children(2)) Collect(child,target,depth+1);
            }
            foreach (var node in new TrinityTable(read(TeraFaintLayers.SceneFor(timeline))).Children(4)) Collect(node,"",0);
            if (linked.Count!=banks.Count) throw new InvalidDataException("Incomplete recall scene");

            var track=new TrinityTimeline(read(timeline));
            Length=Single(track,"beam","GameObject/SetLengthScale");
            int origin=Length.Start;
            Layers=banks.Keys.Select(target=>new Layer(target,track,origin)).ToArray();
            BeamAim=Single(track,"beam","GameObject/SetRotationtoTarget",origin);
            BulletAim=Single(track,"bullet","GameObject/SetRotationtoTarget",origin);
            Collapse=track.Events.Only(c=>c.Target=="beam" && c.Command=="GameObject/SetScale" && c.Start>origin);
            Travel=track.Events.Only(c=>c.Target=="bullet" && c.Command=="GameObject/SetTranslation" && c.Start>origin);
            EndScale=Collapse.Vector("Scale");
            if (origin<0 || Length.End!=origin+1 || Length.Name("Target")!="ATK" || Length.Name("Node")!="eff_center01" ||
                !Length.Flag("Y") || Length.Flag("X") || Length.Flag("Z") || !(Length.Scalar("BaseLength")>0) ||
                BeamAim.End!=origin+1 || BeamAim.Name("Target")!="ATK" || BeamAim.Name("Node")!="eff_center01" ||
                BulletAim.Name("Target")!="BALL_1" || BulletAim.Name("Node")!="center" ||
                Travel.Name("Target")!="BALL_1" || Travel.Name("Node")!="center" || Travel.Vector("Translation")!=default ||
                Travel.Flag("RayCast") || Travel.End<=Travel.Start || Travel.End!=BulletAim.End || Travel.End>track.Duration ||
                Collapse.Flag("isRelative") || Collapse.Name("NodeName")!="" || Collapse.End<=Collapse.Start ||
                Collapse.End>track.Duration || !Valid(EndScale.x) || !Valid(EndScale.y) || !Valid(EndScale.z))
                throw new InvalidDataException("Unexpected recall beam or return trajectory");
            static bool Valid(float v)=>float.IsFinite(v) && v>=0;
        }
    }
}
