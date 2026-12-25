// PC platform layer: resolve linked body effects in Violet's OutDead scenes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cue = PcConvert.TrinityTimeline.Cue;

namespace PcConvert
{
    internal sealed class TeraFaintLayers
    {
        const string Prefix="effect/battle_ej/ej_transform_down/ej_transform_down_";
        internal const string Scene=Prefix+"0.trsot";

        internal static string SceneFor(string timeline) => timeline switch
        {
            TeraMedia.FaintTimeline or TeraMedia.MaskTimeline or TeraMedia.TurtleTimeline =>
                Path.ChangeExtension(timeline,null)+"_0.trsot",
            _=>throw new ArgumentOutOfRangeException(nameof(timeline))
        };

        // The scene name is not necessarily the bank suffix (spark_poke). Keep the
        // two camera variants available, but never draw both on the same shot.
        internal static IEnumerable<string> Resources()
        {
            yield return Scene;
            yield return SceneFor(TeraMedia.MaskTimeline);
            yield return SceneFor(TeraMedia.TurtleTimeline);
            foreach (var bank in Banks()) yield return bank;
        }

        internal const string Aura=Prefix+"poke_always_cam.ptcl";
        // Only the linked aura follows Ogerpon's mask. Its detached body
        // debris still uses eff_center01, just like the ordinary scene.
        internal static string AuraSocket(string timeline) =>
            timeline==TeraMedia.MaskTimeline ? "eff_mask_center01" : "eff_center01";

        static IEnumerable<string> Banks()
        {
            yield return Prefix+"farst_flash.ptcl";
            yield return Prefix+"farst_flash_cam.ptcl";
            yield return Prefix+"poke_spark.ptcl";
            yield return Prefix+"add_particle.ptcl";
            yield return Aura;
            yield return Prefix+"bg_jewel_cam.ptcl";
            yield return Prefix+"bg_jewel_cam_cco.ptcl";
            yield return Prefix+"bg_jewel_cam_cco_s.ptcl";
            yield return Prefix+"add_particle_2_cam.ptcl";
            yield return Prefix+"add_particle_2_nocam.ptcl";
            yield return Prefix+"add_particle_2_cam_cco.ptcl";
        }

        internal sealed class Layer
        {
            internal readonly string Bank,Node;
            internal readonly int Start,Stop,Detach;
            internal readonly bool Kill,Fade,Camera;
            internal readonly (float x,float y,float z) Offset,Scale;
            readonly Cue? grow;

            internal (float x,float y,float z) ScaleAt(int tick)
            {
                if (grow is not Cue key) return Scale;
                var end=key.Vector("Scale");
                float t=TrinityTimeline.Ease(key.OptionalEase,key.Start,key.End,tick);
                return (Scale.x+(end.x-Scale.x)*t,Scale.y+(end.y-Scale.y)*t,Scale.z+(end.z-Scale.z)*t);
            }

            internal Layer(TrinityTimeline timeline,string target,string bank,int size,string auraSocket)
            {
                Bank=bank;
                var cues=timeline.Events.Where(c=>c.Target==target).ToArray();
                Cue Get(string command) => cues.Only(c=>c.Command==command);
                var emit=Get("Particle/Emit");
                Start=emit.Start;
                var position=Get("GameObject/SetTranslation");
                var rotation=Get("GameObject/SetRotation");
                var scales=cues.Where(c=>c.Command=="GameObject/SetScale").OrderBy(c=>c.Start).ToArray();
                var scale=scales.Foremost();
                Scale=scale.Vector("Scale");
                Node=position.Name("Node");
                string parent=position.Name("Target");
                Offset=TrinityTimeline.TranslationOffset(position.Vector("Translation"),
                    parent=="ATK" && position.OptionalFlag("IsAdjustScale")==true,TeraMedia.CrownScale(size));
                if (Start<0 || Start>=timeline.Duration || !emit.Flag("Link") ||
                    rotation.Vector("Rotation")!=default || scales.Any(c=>c.Flag("isRelative") || !Valid(c.Vector("Scale"))) ||
                    scales.Length!=(target=="always_cam" ? 2 : 1))
                    throw new InvalidDataException("Unexpected faint transform: "+target);
                static bool Valid((float x,float y,float z) v) =>
                    float.IsFinite(v.x+v.y+v.z) && v.x>0 && v.y>0 && v.z>0;

                if (parent=="")
                {
                    var attach=Get("GameObject/AttachTransform");
                    Camera=attach.Name("Target")=="CAM";
                    Node=attach.Name("Node");
                    Detach=attach.End;
                    if (attach.Start>position.Start || Detach<=Start || position.Integer("TransformType")!=0 ||
                        rotation.Flag("isRelative") || scale.Start!=position.Start || rotation.Start!=position.Start ||
                        position.Start>Start || attach.Flag("NoInherSRT")==Camera ||
                        (Camera ? Node!="" : attach.Name("Target")!="ATK" || Node!=auraSocket))
                        throw new InvalidDataException("Unexpected faint attachment: "+target);
                    if (!Camera)
                    {
                        if (target!="always_cam" || Offset!=default || Get("Title/Battle/AdjustScaleTarget").Name("Target")!="ATK")
                            throw new InvalidDataException("Unexpected faint aura: "+target);
                        grow=scales[1];
                    }
                }
                else
                {
                    var facing=Get("GameObject/SetRotationByTarget");
                    var adjust=Get("Title/Battle/AdjustScaleTarget");
                    if (new[]{position,rotation,facing,scale,adjust}.Any(c=>c.Start!=Start) ||
                        parent is not ("ATK" or "ATK_CROWN") || position.Integer("TransformType")!=2 ||
                        Node is not ("" or "eff_overhead01" or "eff_center01" or "eff_front01" or "eff_mask_center01") ||
                        facing.Name("Target")!="ATK" || facing.Vector("Offset")!=default ||
                        !rotation.Flag("isRelative") || adjust.Name("Target")!="ATK")
                        throw new InvalidDataException("Unexpected faint effect placement: "+target);
                    if (parent=="ATK_CROWN") Node="ATK_CROWN";
                }

                Stop=timeline.Duration;
                foreach (var stop in cues.Where(c=>c.Command=="Particle/Stop" && TrinityTimeline.StopActs(c)).OrderBy(c=>c.Start))
                {
                    if (stop.Start<=Start || stop.Start>=timeline.Duration)
                        throw new InvalidDataException("Invalid faint effect stop: "+target);
                    Stop=stop.Start;
                    Kill=stop.OptionalFlag("Kill")==true;
                    Fade=stop.OptionalFlag("Fade")==true;
                    break;
                }
            }
        }

        // The fallback camera is for the native return. Older conversions
        // used only the battle variant and do not have either second spray.
        internal static bool Select(string field,string value,bool battleCamera,int size,bool legacy)
        {
            if (field=="Camera") return value==(legacy || battleCamera ? "BattleCamera" : "FreeCamera");
            return TrinityTimeline.MoveCondition(field,value,true,true,(uint)size<=3 ? size : 1);
        }

        internal readonly Layer[] Layers;

        internal TeraFaintLayers(Func<string,byte[]> read,bool battleCamera=true,string timeline=TeraMedia.FaintTimeline,
            int size=1,bool legacy=false)
        {
            var track=new TrinityTimeline(read(timeline),
                (field,value)=>Select(field,value,battleCamera,size,legacy));
            var paths=new Dictionary<string,string>(StringComparer.Ordinal);
            void Collect(TrinityTable node,string target,int depth)
            {
                if (depth>64) throw new InvalidDataException("Invalid faint scene depth");
                string kind=node.Text(0);
                if (kind=="trinity_SceneObject") target=new TrinityTable(node.Blob(1)).Text(0);
                if (kind=="trinity_ParticleComponent" && target is "farst_flash_cam" or "farst_flash" or "spark_poke" or "add_particle"
                    or "always_cam" or "bg_jewel_cam" or "bg_jewel_cam_cco" or "bg_jewel_cam_cco_s"
                    or "add_particle2_cam" or "add_particle2_nocam" or "add_particle2_cam_cco")
                {
                    string path=new TrinityTable(node.Blob(1)).Text(0);
                    if (!Banks().Contains(path) || !paths.TryAdd(target,path))
                        throw new InvalidDataException("Invalid faint bank: "+target);
                }
                foreach (var child in node.Children(2)) Collect(child,target,depth+1);
            }
            foreach (var node in new TrinityTable(read(SceneFor(timeline))).Children(4)) Collect(node,"",0);
            if (legacy)
            {
                foreach (string name in paths.Keys.Where(k=>k is not ("farst_flash_cam" or "farst_flash" or "spark_poke" or "add_particle")).ToArray())
                    paths.Remove(name);
            }
            int expected=legacy ? 4 : Banks().Count()-(timeline==TeraMedia.TurtleTimeline ? 1 : 0);
            if (paths.Values.Distinct().Count()!=expected)
                throw new InvalidDataException("Incomplete faint scene");
            // OutDead uses the player's even battler slot (
            // AttackerForward). The turtle uses one camera background for
            // every size. The other two scenes switch banks for the S group.
            Layers=track.Events.Where(c=>c.Command=="Particle/Emit" && paths.ContainsKey(c.Target))
                .OrderBy(c=>c.Start).Select(c=>new Layer(track,c.Target,paths[c.Target],size,AuraSocket(timeline))).ToArray();
            if (Layers.Length!=(legacy ? 3 : battleCamera ? 8 : 6))
                throw new InvalidDataException("Incomplete faint effect selection");
        }
    }
}
