// PC platform layer: play a local SV timeline on the battle clock.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using Cue = PcConvert.TrinityTimeline.Cue;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        TrinityTimeline moveTrack;
        Func<int,int,Vector3> nativePosition;
        readonly Dictionary<(int side,int joint),Transform> nativeAnchors=new();
        int nextCue;
        Action<string,int> moveAction;
        readonly Dictionary<string,Transform> moveMounts=new();
        // Violet's size categories of the two actors (trpokecfg field 0, 0..3; -1 unknown) and the AdjustScaleTarget
        // factor each mount carries: it multiplies the mount's own scale keys.
        int moveUserSize=-1,moveTargetSize=-1;
        readonly Dictionary<Transform,float> moveAdjust=new();
        // Violet's size scale of a cue's actor (S .55, M 1, L 1.75, LL 2 for a battler; another object's
        // own stored AdjustScale factor, else 1), used by IsAdjustScale cameras and AdjustScaleTarget mounts.
        float ActorSizeScale(string target) => TeraMedia.ActorSizeScale(target,moveUserSize,moveTargetSize,
            moveMounts.TryGetValue(target,out var mount) && moveAdjust.TryGetValue(mount,out float stored) ? stored : null)*(target=="ATK" ? raidSize : 1f);
        // AdjustScale and AdjustScaleTarget both assign the factor the object's scale keys are multiplied by.
        // Re-scale what is already applied.
        void AdjustMount(Transform mount,float factor)
        {
            float previous=moveAdjust.GetValueOrDefault(mount,1f);
            moveAdjust[mount]=factor;
            mount.localScale*=factor/previous;
        }
        readonly Dictionary<int,AudioSource> moveSounds=new();
        readonly List<(Cue cue,Transform actor,Transform target,Quaternion start,int axis,float pitch,float yaw)> turns=new();
        readonly List<(Cue cue,Transform mount,Transform anchor)> attachments=new();
        readonly Dictionary<int,List<Transform>> reEmissions=new();
        (Cue cue, Vector3 pivot, Vector3 position, Quaternion rotation)? moveSpin;

        void SampleSpin(int frame)
        {
            if (!(moveSpin is { } spin) || !attacker) return;
            var cue=spin.cue;
            if (frame>=cue.End) moveSpin=null;
            // Authored rolls span multiple turns. Quaternion interpolation
            // between the endpoints would collapse them to no movement.
            float t=TrinityTimeline.Ease(cue.OptionalEase,cue.Start,cue.End,frame);
            var a=cue.Vector("Rotation");
            var rotation=spin.rotation*Quaternion.Euler(a.x*t,-a.y*t,-a.z*t);
            var delta=rotation*Quaternion.Inverse(spin.rotation);
            attacker.SetPositionAndRotation(spin.pivot+delta*(spin.position-spin.pivot),rotation);
        }

        Transform attacker,defender,secondDefender,moveCenter;
        Transform[] moveBystanders;
        Vector3 DefenderCenter => secondDefender ? (defender.position+secondDefender.position)*.5f : defender.position;
        Vector3 moveStageCenter,moveStageAxis;
        bool fitMoveOpening,violetMove,ownBody;
        int bankOffset;
        // Independent presentation stream. Violet consumes global seeds from
        // earlier effects as well, so individual scatter patterns can differ.
        ParticleImpulse.Stream fieldRandom=new(1);
        Effect chargeDisk;
        Vector3? openingShift;
        Vector3? defenderScale,defenderOrigin,attackerOrigin,attackerScale;
        bool hideAttacker,hideDefender,hideSecondDefender,moveLocal,hammerOwner;
        readonly Dictionary<Transform,(Material material,Cue key,Cue? reset)> actorRims=new();
        bool rimWarned,shakeLogged;
        // Source commands the SV move player does not play yet (audit SV-3), logged once per move so gaps show. None left:
        // every command in the imported SV timelines is played or a no-op with its reason below.
        // (the feedback blur, radial blur and chromatic aberration play from their own tracks: FeedbackTrack, SvScreenPost)
        static readonly HashSet<string> unplayed=new();
        readonly HashSet<string> unplayedSeen=new();

        void ActorRim(Transform subject,Cue cue,bool reset)
        {
            if (!subject) return;
            if (reset)
            {
                if (actorRims.TryGetValue(subject,out var current))
                    actorRims[subject]=(current.material,current.key,cue);
                return;
            }
            if (!actorRims.TryGetValue(subject,out var light))
            {
                // Older move bundles have no actor pass: the timeline asks for a rim the stale bundle cannot draw.
                if (!particleShaders || !particleShaders.Contains("rim"))
                {
                    if (!rimWarned)
                        Debug.LogWarning($"[SV move] {(stage ? stage.name : "move")}: {cue.Command} on {cue.Target} but the move bundle has no rim shader (stale bundle, re-import the move)");
                    rimWarned=true;
                    return;
                }
                var shader=particleShaders.LoadAsset<Shader>("rim");
                if (!shader || !shader.isSupported) return;
                light.material=Own(new Material(shader){renderQueue=3001});
                var actor=subject.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled && m.ActiveSkin);
                // Native rim discovery enumerates visible skins. The tint
                // pass is sampled again below after this frame's rim cues.
                if (!actor) HideSvObjectBlend(subject);
                AttachRim(subject,light.material,actor);
            }
            actorRims[subject]=(light.material,cue,null);
        }

        Action detachMoveRims;

        // The imported skin also holds lifted copies for metal, flow and
        // highlights. Redrawing those under a second rim washes out Electro
        // Shot. Keep one pass per lit surface and follow shape visibility.
        Mesh MoveRimMesh(PcBattleModel actor,Mesh original)
        {
            var parts=actor.MoveRimParts;
            if (parts.Count==original.subMeshCount) return original;
            var mesh=Own(Instantiate(original));
            mesh.subMeshCount=parts.Count;
            for (int i=0;i<parts.Count;i++)
                mesh.SetTriangles(original.GetTriangles(parts[i]),i,false);
            void Faces(int index,int[] faces)
            {
                int slot=parts.BinarySearch(index);
                if (slot>=0 && mesh && actor.ActiveSkin && actor.ActiveSkin.sharedMesh==original)
                    mesh.SetTriangles(faces,slot,false);
            }
            void Vertices(Vector3[] vertices)
            {
                if (mesh && actor.ActiveSkin && actor.ActiveSkin.sharedMesh==original) mesh.vertices=vertices;
            }
            actor.ShellFaces+=Faces;
            actor.ShellVertices+=Vertices;
            detachMoveRims+=()=>
            {
                actor.ShellFaces-=Faces;
                actor.ShellVertices-=Vertices;
            };
            return mesh;
        }

        // Title/Fade/SetFadeOut / SetFadeIn: Violet hands its screen fader the cue's length (at the
        // start key only): out goes to FadeColor at Alpha (0-255, 255 when absent), in goes back to clear. The fader's own
        // curve is not read; it is taken as linear.
        (float r,float g,float b) moveFadeColor;
        float moveFadeFrom,moveFadeTo;
        int moveFadeStart,moveFadeEnd=-1;
        float moveFadeNow;

        void BeginMoveFade(Cue cue,bool fadeOut)
        {
            if (fadeOut)
            {
                var c=cue.Vector("FadeColor");
                moveFadeColor=(c.x/255f,c.y/255f,c.z/255f);
            }
            // A fade that starts where the last one ends goes on from that one's level at its start frame, not from the
            // last frame drawn: 879 fades out over 185-189 and in from 189, and two-frame steps left the white at half.
            if (moveFadeEnd>=0)
                moveFadeNow=moveFadeEnd<=moveFadeStart ? moveFadeTo
                    : Mathf.Lerp(moveFadeFrom,moveFadeTo,Mathf.InverseLerp(moveFadeStart,moveFadeEnd,cue.Start));
            moveFadeFrom=moveFadeNow;
            moveFadeTo=fadeOut ? Mathf.Clamp01((cue.Has("Alpha") ? cue.Scalar("Alpha") : 255f)/255f) : 0;
            moveFadeStart=cue.Start;
            moveFadeEnd=cue.End;
        }

        void SampleMoveFade(int frame)
        {
            if (moveFadeEnd<0) return;
            moveFadeNow=moveFadeEnd<=moveFadeStart ? moveFadeTo
                : Mathf.Lerp(moveFadeFrom,moveFadeTo,Mathf.InverseLerp(moveFadeStart,moveFadeEnd,frame));
            SetCutFade(moveFadeColor,moveFadeNow);
        }

        void EndMoveFade()
        {
            moveFadeEnd=-1;
            moveFadeNow=0;
            if (burstFade) { Destroy(burstFade.transform.parent.gameObject); burstFade=null; }
        }

        static float? battleRimDecay;
        static SvRimProfile battleRimProfile;
        static float BattleRimDecay()
        {
            if (battleRimDecay is float known) return known;
            string light=PcMods.ModFilePath("NatDex/Tera/"+TeraMedia.FileName(TeraMedia.StarLight));
            if (light!=null)
            {
                try
                {
                    battleRimProfile=SvRimProfile.Read(File.ReadAllBytes(light));
                    battleRimDecay=battleRimProfile.Decay;
                    return battleRimProfile.Decay;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[SV move] Character light unavailable: "+ex.Message);
                }
            }
            string file=PcMods.ModFilePath("NatDex/Moves/"+NatDexMoveMedia.BattleRimFile);
            byte[] data=file==null ? null : File.ReadAllBytes(file);
            float decay=data is { Length: 4 } && BitConverter.ToSingle(data,0) is >=0 and <=1 and var d ? d : 0;
            if (data==null) Debug.Log("[SV move] No battle rim decay in the National Dex layer (a layer before output 5; its update adds it); rims stay even");
            battleRimDecay=decay;
            return decay;
        }

        void SampleActorRims(int frame)
        {
            float Weight(Cue c)=>TrinityTimeline.Ease(c.OptionalEase,c.Start,c.End,frame);
            foreach (var (material,key,reset) in actorRims.Values)
            {
                Vector3 rgb;
                float alpha,power,intensity;
                float weight=reset is Cue fade ? 1-Weight(fade) : 1;
                if (key.Command=="Title/BlendColor/Rim")
                {
                    // The animated rim eases every term from its Begin to its End value over the cue and holds the
                    // End values; a ResetRim fades it out like a RimBlend.
                    float t=Weight(key);
                    var from=key.Vector("BeginColor");
                    var to=key.Vector("EndColor");
                    rgb=Vector3.Lerp(new Vector3(from.x,from.y,from.z),new Vector3(to.x,to.y,to.z),t);
                    alpha=Mathf.Lerp(key.Scalar("BeginAlpha"),key.Scalar("EndAlpha"),t);
                    power=Mathf.Lerp(key.Scalar("BeginRimPower"),key.Scalar("EndRimPower"),t);
                    intensity=Mathf.Lerp(key.Scalar("BeginIntensity"),key.Scalar("EndIntensity"),t);
                }
                else
                {
                    var color=key.Vector("Color");
                    rgb=new Vector3(color.x,color.y,color.z);
                    alpha=key.Scalar("Alpha");
                    if (!reset.HasValue) weight=Weight(key);
                    power=key.Scalar("RimPower");
                    intensity=key.Scalar("Intensity");
                }
                float decay=BattleRimDecay();
                if (battleRimProfile!=null)
                {
                    var rim=battleRimProfile.Sample(rgb.x,rgb.y,rgb.z,alpha,power,intensity,weight);
                    // Sample includes the HDR intensity. Do not apply it a second time.
                    material.SetVector("_EdgeColor",new Vector4(rim.r,rim.g,rim.b,rim.alpha));
                    material.SetVector("_EdgeShape",new Vector4(rim.power,-1,decay,1));
                    continue;
                }
                // Older layers carry only decay. Retain their alpha-only transition.
                alpha*=weight;
                material.SetVector("_EdgeColor",new Vector4(TrinityTimeline.RimChannel(rgb.x),TrinityTimeline.RimChannel(rgb.y),
                    TrinityTimeline.RimChannel(rgb.z),TrinityTimeline.RimChannel(alpha)));
                material.SetVector("_EdgeShape",new Vector4(TrinityTimeline.RimScalar(power),-1,decay,
                    TrinityTimeline.RimScalar(intensity)));
            }
        }
        readonly List<(Cue cue,Transform node,Vector3 start,Vector3 end,bool scale)> moveCurves=new();

        void FieldKey(Cue cue,Color target)
        {
            At(cue.Start,()=>{
                Color from=fieldTint;
                Curve(cue.Start,cue.End,t=>fieldTint=Color.Lerp(from,target,
                    TrinityTimeline.Ease(cue.OptionalEase,0,1,t)));
            });
        }

        void MoveTransform(Cue cue,Vector3 end,bool scale)
        {
            if (!moveMounts.TryGetValue(cue.Target,out var node))
            {
                if (scale && TrinityTimeline.DefenderNode(cue.Target))
                {
                    node=defender;
                    defenderScale??=node.localScale;
                    end=Vector3.Scale(defenderScale.Value,end);
                }
                else if (scale && cue.Target=="ATK")
                {
                    node=attacker;
                    attackerScale??=node.localScale;
                    end=Vector3.Scale(attackerScale.Value,end);
                }
                else if (!scale && TrinityTimeline.DefenderNode(cue.Target))
                {
                    node=defender;
                    defenderOrigin??=defender.position;
                }
                else if (!scale && cue.Target=="ATK")
                {
                    node=attacker;
                    attackerOrigin??=attacker.position;
                }
                // Some tracks key the actor to its own initial position.
                else if (!scale && cue.Target==cue.Name("Target") && cue.Name("Node")=="") return;
                else throw new InvalidDataException("Unbound transform "+cue.Target);
            }
            if (scale && moveAdjust.TryGetValue(node,out float adjust)) end*=adjust;
            if (scale) BeginScalePivot(cue,node,end);
            if (cue.End-cue.Start>1)
                moveCurves.Add((cue,node,scale ? node.localScale : node.position-PivotOffset(node),end,scale));
            else if (scale) ApplyMoveScale(node,end,1);
            else node.position=end+PivotOffset(node);
        }

        // SetScale with a NodeName keeps that node in place (as in Violet):
        // at the cue start it takes the node's offset d from the actor and moves
        // the actor by d x (1 - final scale) along the scale's own easing. The
        // move is kept apart from the position the translation cues write.
        readonly Dictionary<Transform,(Vector3 now,Vector3 from,Vector3 to)> scalePivots=new();
        Vector3 PivotOffset(Transform node)=>node && scalePivots.TryGetValue(node,out var pivot) ? pivot.now : Vector3.zero;

        void BeginScalePivot(Cue cue,Transform node,Vector3 end)
        {
            if (node!=attacker && node!=defender || cue.OptionalName("NodeName") is not { Length:>0 } name) return;
            // A name no rig has (Behemoth Blade's Attack02) falls back to the root.
            var anchor=node.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled)?.MoveNode(name);
            var size=node==attacker ? attackerScale.Value : defenderScale.Value;
            var now=PivotOffset(node);
            var reach=anchor ? anchor.position-node.position : Vector3.zero;
            var ratio=new Vector3(end.x/size.x,end.y/size.y,end.z/size.z);
            if (node==attacker) attackerOrigin??=attacker.position;
            else defenderOrigin??=defender.position;
            // The scale acts on the actor's axes, the reach is in the arena's.
            var to=node.rotation*Vector3.Scale(Quaternion.Inverse(node.rotation)*reach,Vector3.one-ratio);
            scalePivots[node]=(now,now,to);
        }

        void ApplyMoveScale(Transform node,Vector3 value,float t)
        {
            node.localScale=value;
            if (!scalePivots.TryGetValue(node,out var pivot)) return;
            var next=Vector3.Lerp(pivot.from,pivot.to,t);
            node.position+=next-pivot.now;
            scalePivots[node]=(next,pivot.from,pivot.to);
        }

        // Violet's cues write the actor's own transform and nothing takes it back
        // before the next cue. Title/Battle/ResetPosition
        // is what brings position and facing home. BDSP writes the standing
        // transform on every update, so put back what the last update left.
        readonly Dictionary<Transform,(Vector3? position,Quaternion? rotation,Vector3? scale)> heldPoses=new();
        readonly HashSet<Transform> turnedActors=new();

        void HoldActors()
        {
            foreach (var (actor,pose) in heldPoses)
            {
                if (!actor) continue;
                if (pose.scale is { } scale) actor.localScale=scale;
                if (pose.rotation is { } rotation) actor.rotation=rotation;
                if (pose.position is { } position) actor.position=position;
            }
        }

        void KeepActors()
        {
            heldPoses.Clear();
            if (!violetMove) return;
            void Keep(Transform actor,bool moved,bool scaled)
            {
                bool turned=turnedActors.Contains(actor);
                if (actor && (moved || turned || scaled))
                    heldPoses[actor]=(moved ? actor.position : null,turned ? actor.rotation : null,scaled ? actor.localScale : null);
            }
            Keep(attacker,attackerOrigin.HasValue,attackerScale.HasValue);
            if (defender!=attacker) Keep(defender,defenderOrigin.HasValue,defenderScale.HasValue);
            if (secondDefender) Keep(secondDefender,false,false);
        }

        // Its tween only starts with the actor's next update, also for a one-tick
        // cue. A camera cue of the
        // same tick still frames the actor where it was: Collision Course's
        // portal shot at 164 looks at Koraidon in the air.
        void ResetActor(Cue cue,Transform actor,Vector3? origin,Quaternion? facing)
        {
            if (facing is { } home) moveAngles.Add((cue,actor,actor.rotation,home.eulerAngles,false));
            if (origin is { } mark) moveCurves.Add((cue,actor,actor.position-PivotOffset(actor),mark,false));
        }

        // The script tweens ResetPosition with the camera's easing table.
        static float CurveWeight(Cue cue,int frame)=>
            cue.Command!="Title/Battle/ResetPosition" ? TrinityTimeline.Ease(cue.OptionalEase,cue.Start,cue.End,frame) :
            frame<=cue.Start ? 0 : TrinityTimeline.CompositionWeight(cue.OptionalEase,cue.Start,cue.End,frame);

        readonly Dictionary<Transform,(Transform basis,Vector3 offset)> moveOffsets=new();
        Quaternion? originalFacing;
        readonly List<(Cue cue,Transform node,Quaternion origin,Vector3 angle,bool relative)> moveAngles=new();

        void SampleMoveCurves(int frame)
        {
            for (int i=moveAngles.Count-1;i>=0;i--)
            {
                var (cue,node,origin,angle,relative)=moveAngles[i];
                float t=CurveWeight(cue,frame);
                node.rotation=relative ? origin*Quaternion.Euler(angle*t) :
                    Quaternion.Slerp(origin,Quaternion.Euler(angle),t);
                if (frame>=cue.End) moveAngles.RemoveAt(i);
            }
            for (int i=moveCurves.Count-1;i>=0;i--)
            {
                var (cue,node,start,end,scale)=moveCurves[i];
                float t=CurveWeight(cue,frame);
                var value=Vector3.Lerp(start,end,t);
                if (scale) ApplyMoveScale(node,value,t);
                else node.position=value+PivotOffset(node);
                if (frame>=cue.End) moveCurves.RemoveAt(i);
            }
        }

        Cue? moveShot;
        bool firstApproach;
        Matrix4x4? openingBody;
        float? destinationCrop;
        int approachFrame=-1;
        float approachPull;
        // ObjectBlendColor holds per actor: a cue on one actor must not end another actor's tint.
        readonly Dictionary<string,Cue> moveTints=new();
        // Battle, depth and character passes each restore their normal view
        // after rendering. Remember the composed pose across successive shots.
        readonly Dictionary<Camera,(Vector3 position,Quaternion rotation,float fov)> lastView=new(),shotFrom=new();
        readonly Dictionary<Camera,(Vector3 ray,Vector3 up)> lastLook=new(),shotLookFrom=new();
        // Violet's cut (with no duration) writes the
        // camera at once, and the next shot reads its start pose back from the
        // camera. One update here can take both cues (Rage Fist cuts at 17 and
        // pans from 18), so shots that never reached a frame still apply.
        readonly List<(Cue cue,(Vector3 eye,Quaternion rotation,float lens,float orbit)? goal,int until)> unseenShots=new();
        bool shotRendered;
        bool moveIsolated,moveAlly;
        int moveFrame,recoveryEnd;
        readonly List<Renderer> moveHidden=new();

        public static bool SupportsMove(int id) => id is >=827 and <=920 || HasGalarRoute(id);
        public static bool RareSyrup(int species,bool shiny)=>NatDexMoveMedia.RareSyrup(species,shiny);
        public static int RagingBullScene(int moveType,bool screenBroken)=>NatDexMoveMedia.RagingBullScene(moveType,screenBroken);
        public static bool HasResidualMove(int id,bool rareSyrup)
        {
            string path=NatDexMoveMedia.TimelinePath(id,0,residual:true,rareSyrup:rareSyrup);
            if (path==null) return false;
            string file=PcMods.ModFilePath($"NatDex/Moves/{id}/{TrinityArchive.Hash(path):x16}.trtml");
            return File.Exists(file) && File.Exists(Path.Combine(Path.GetDirectoryName(file),"particles.bundle"));
        }
        public static bool SelfTarget(int target) => PcConvert.NatDexMoveMedia.SelfTarget(target);
        // (also while the move's banks are still binding, so the battle's wait holds before the first frame)
        public bool PlayingMove => (Playing || binding) && moveTrack!=null;

        // Only take ownership after the timeline, all its scene objects,
        // shaders, attachments and clips have been resolved.
        // Older converted battle assemblies call the original signature.
        public static bool BeginMove(int id,int continuation,GameObject user,GameObject target,bool local,bool trainerBattle,bool release,Action<string,int> action) =>
            BeginMove(id,continuation,user,target,local,trainerBattle,release,action,false);

        public static bool BeginMove(int id,int continuation,GameObject user,GameObject target,bool local,bool trainerBattle,bool release,Action<string,int> action,bool boosted) =>
            BeginMove(id,continuation,user,target,local,trainerBattle,release,action,boosted,null,null);

        // Keep the entry point used by players built with the earlier hook.
        public static bool BeginMove(int id,int continuation,GameObject user,GameObject target,bool local,bool trainerBattle,bool release,Action<string,int> action,bool boosted,
            Func<int,int,Vector3> node,Func<int,bool,float> scale) =>
            BeginMove(id,continuation,user,target,local,trainerBattle,release,action,boosted,node,scale,null,0);

        public static bool BeginMove(int id,int continuation,GameObject user,GameObject target,bool local,bool trainerBattle,bool release,Action<string,int> action,bool boosted,
            Func<int,int,Vector3> node,Func<int,bool,float> scale,Action<int,Color?> multiply,int damageType)
            => BeginMove(id,continuation,user,target,local,trainerBattle,release,action,boosted,node,scale,multiply,damageType,-1,-1);

        public static bool BeginMove(int id,int continuation,GameObject user,GameObject target,bool local,bool trainerBattle,bool release,Action<string,int> action,bool boosted,
            Func<int,int,Vector3> node,Func<int,bool,float> scale,Action<int,Color?> multiply,int damageType,int userSizeHint,int targetSizeHint)
            => BeginMove(id,continuation,user,target,local,trainerBattle,release,action,boosted,node,scale,multiply,damageType,userSizeHint,targetSizeHint,-1);

        public static bool BeginMove(int id,int continuation,GameObject user,GameObject target,bool local,bool trainerBattle,bool release,Action<string,int> action,bool boosted,
            Func<int,int,Vector3> node,Func<int,bool,float> scale,Action<int,Color?> multiply,int damageType,int userSizeHint,int targetSizeHint,int teraType)
            => BeginMove(id,continuation,user,target,local,trainerBattle,release,action,boosted,node,scale,multiply,damageType,userSizeHint,targetSizeHint,teraType,false);

        // targetless: the move has no foe target (it targets its user or the
        // field), so the bound opponent only frames the view and counts as
        // one of the "other" Pokemon of PokemonVisibleOther.
        public static bool BeginMove(int id,int continuation,GameObject user,GameObject target,bool local,bool trainerBattle,bool release,Action<string,int> action,bool boosted,
            Func<int,int,Vector3> node,Func<int,bool,float> scale,Action<int,Color?> multiply,int damageType,int userSizeHint,int targetSizeHint,int teraType,bool targetless)
            => BeginMove(id,continuation,user,target,local,trainerBattle,release,action,boosted,node,scale,multiply,damageType,userSizeHint,targetSizeHint,teraType,targetless,-1);

        // targetStanceHint: the target's PokeAnimeState stance (0 ground, 1 water, 2 sky; MoveStance(species, form)) when
        // the target is a BDSP model, which carries none of its own. Violet gives every battler one, and its timelines
        // place their points (Tera Starstorm's pos_01) only in tracks keyed to it.
        public static bool BeginMove(int id,int continuation,GameObject user,GameObject target,bool local,bool trainerBattle,bool release,Action<string,int> action,bool boosted,
            Func<int,int,Vector3> node,Func<int,bool,float> scale,Action<int,Color?> multiply,int damageType,int userSizeHint,int targetSizeHint,int teraType,bool targetless,
            int targetStanceHint)
            // A previously prepared edit layer passes stance but no resolved type.
            => BeginMove(id,continuation,user,target,local,trainerBattle,release,action,boosted,node,scale,multiply,damageType,
                userSizeHint,targetSizeHint,teraType,targetless,targetStanceHint,-1);

        public static bool BeginMove(int id,int continuation,GameObject user,GameObject target,bool local,bool trainerBattle,bool release,Action<string,int> action,bool boosted,
            Func<int,int,Vector3> node,Func<int,bool,float> scale,Action<int,Color?> multiply,int damageType,int userSizeHint,int targetSizeHint,int teraType,bool targetless,
            int targetStanceHint,int moveType)
            => BeginMove(id,continuation,user,target,local,trainerBattle,release,action,boosted,node,scale,multiply,damageType,
                userSizeHint,targetSizeHint,teraType,targetless,targetStanceHint,moveType,null,-1,null);

        public static bool BeginMove(int id,int continuation,GameObject user,GameObject target,bool local,bool trainerBattle,bool release,Action<string,int> action,bool boosted,
            Func<int,int,Vector3> node,Func<int,bool,float> scale,Action<int,Color?> multiply,int damageType,int userSizeHint,int targetSizeHint,int teraType,bool targetless,
            int targetStanceHint,int moveType,
            GameObject secondTarget,int commanderForm,GameObject[] bystanders)
            => BeginMove(id,continuation,user,target,local,trainerBattle,release,action,boosted,node,scale,multiply,damageType,
                userSizeHint,targetSizeHint,teraType,targetless,targetStanceHint,moveType,secondTarget,commanderForm,bystanders,false,false);

        public static bool BeginMove(int id,int continuation,GameObject user,GameObject target,bool local,bool trainerBattle,bool release,Action<string,int> action,bool boosted,
            Func<int,int,Vector3> node,Func<int,bool,float> scale,Action<int,Color?> multiply,int damageType,int userSizeHint,int targetSizeHint,int teraType,bool targetless,
            int targetStanceHint,int moveType,GameObject secondTarget,int commanderForm,GameObject[] bystanders,bool residual,bool rareSyrup,int scene=0)
        {
            if (!SupportsMove(id) || !user || !target || user.GetComponent<PcMegaSequence>()) return false;
            // A non-null bystander list marks a doubles presentation, even when one
            // opponent missed. Never infer a hit from the number of actors on stage.
            if (id==752 && bystanders!=null)
                return bystanders.Length==4 && node!=null && scale!=null &&
                    BeginOriginal(id,user,target,local,action,node,scale,multiply,damageType,release,continuation,
                        userSizeHint,targetSizeHint,targetless,bystanders);
            int doubleTargets=bystanders==null ? 0 : secondTarget ? 2 : 1;
            if (doubleTargets>0 && (id is not (856 or 902 or 913) || id==913 && doubleTargets!=1 ||
                id==856 && (doubleTargets!=1 || (uint)commanderForm>=3) ||
                secondTarget && (secondTarget==user || secondTarget==target))) return false;
            if (!residual && doubleTargets==0 && node!=null && scale!=null && BeginOriginal(id,user,target,local,action,node,scale,multiply,damageType,release,continuation,userSizeHint,targetSizeHint,targetless)) return true;
            if (NatDexMoveMedia.MaxMove(id) || id==920 || user.GetComponent<PcMegaSequence>()) return false;
            var ownerModel=user.GetComponent<PcBattleModel>();
            bool ownRange=!residual && ownerModel?.HasOwnerScene(id,boosted)==true;
            string path=NatDexMoveMedia.TimelinePath(id,continuation,release,boosted,ownRange,teraType,ownerModel?.MoveForm ?? -1,commanderForm,residual,rareSyrup,scene);
            if (path==null) return false;
            ulong hash=TrinityArchive.Hash(path);
            string file=PcMods.ModFilePath($"NatDex/Moves/{id}/{hash:x16}.trtml");
            if ((ownRange || scene!=0) && string.IsNullOrEmpty(file))
            {
                ownRange=false;
                path=NatDexMoveMedia.TimelinePath(id,continuation,release,boosted);
                file=PcMods.ModFilePath($"NatDex/Moves/{id}/{TrinityArchive.Hash(path):x16}.trtml");
            }
            if (string.IsNullOrEmpty(file))
            {
                Debug.LogWarning($"[SV move] No local timeline {path}");
                return false;
            }
            if (!File.Exists(Path.Combine(Path.GetDirectoryName(file),"particles.bundle"))) return false;
            var player=user.AddComponent<PcMegaSequence>();
            try
            {
                player.attacker=user.transform;
                player.defender=target.transform;
                player.secondDefender=secondTarget ? secondTarget.transform : null;
                // Only nonparticipants receive SetAllOtherVisibility. Keep
                // a targetless move's camera proxy out of the real hit list.
                var others=targetless ? new[]{target} : bystanders;
                player.moveBystanders=others?.Where(o=>o && TrinityTimeline.Bystander(o,user,target,secondTarget,targetless))
                    .Select(o=>o.transform).ToArray();
                player.moveAction=action;
                player.nativePosition=node;
                player.battleCamera=Camera.allCameras.First(c=>c.name=="BattleCamera_Main");
                player.stage=new GameObject("Move "+id);
                int userSize=user.GetComponent<PcBattleModel>()?.MoveSize ?? -1;
                var targetModel=target.GetComponent<PcBattleModel>();
                int targetSize=targetModel?.MoveSize ?? -1;
                if (userSize<0) userSize=userSizeHint;
                if (targetSize<0) targetSize=targetSizeHint;
                int targetStance=targetModel?.MoveStance ?? -1;
                if (targetStance<0) targetStance=targetStanceHint;
                // Older imports lack the shared bank. Leave their ordinary move intact.
                int gemType=TeraHit.Resolve(teraType,moveType);
                string gemPath=gemType>=0 && PcTeraCrown.SharedShaders ?
                    PcMods.ModFilePath("NatDex/Tera/"+TeraMedia.FileName(TeraHit.Bank(gemType))) : null;
                if (!File.Exists(gemPath)) gemType=-1;
                player.violetMove=true;
                bool Matches(string key,string value)=>
                    TrinityTimeline.MoveCondition(key,value,local,trainerBattle,userSize,targetSize,id,targetStance,gemType,doubleTargets);
                player.moveTrack=new TrinityTimeline(File.ReadAllBytes(file),Matches);
                if (NatDexMoveMedia.VioletImpact(id) is string impact)
                {
                    // Resolve both timelines beside the same bindings and
                    // shader bundle. Do not mix files from different layers.
                    string targetFile=Path.Combine(Path.GetDirectoryName(file),$"{TrinityArchive.Hash(impact):x16}.trtml");
                    var targetTrack=new TrinityTimeline(File.ReadAllBytes(targetFile),Matches);
                    if (targetTrack.Events.Count(c=>c.Command=="Title/Battle/GaugeDamage")!=1 ||
                        !targetTrack.Events.Any(c=>c.Command=="Animation/SetTrigger" && c.Target=="DEF01" && c.Name("Trigger")=="damage_trigger"))
                        throw new InvalidDataException("Incomplete Violet Misty Explosion impact");
                    player.moveTrack=new TrinityTimeline(player.moveTrack,targetTrack);
                }
                var events=player.moveTrack.Events;
                for (int i=0;i<events.Count;i++)
                    if (events[i].Target==TeraHit.Target)
                        events[i]=events[i].WithTarget(TeraHit.Mount(events[i].Track));
                var ordered=events.OrderBy(cue=>cue.Start).ToArray();
                events.Clear();
                events.AddRange(ordered);
                player.moveUserSize=userSize;
                player.moveTargetSize=targetSize;
                player.moveAlly=id==913;
                player.moveLocal=local;
                player.hammerOwner=id==893 && ownRange;
                // The field track belongs to the scene, including moves
                // without a composition camera. Keep actor and VFX colors intact.
                var field=ordered.Where(c=>TrinityTimeline.MoveField(c.Command,c.Target)).ToArray();
                foreach (var cue in field)
                {
                    var rgb=cue.Vector("RGB");
                    player.FieldKey(cue,new Color(rgb.x,rgb.y,rgb.z));
                }
                // Direct lights can reset while the field hold is still active.
                // Only the reset at its end releases the field multiplier.
                if (field.Length>0)
                    foreach (var cue in ordered.Where(k=>k.Command=="Light/ResetDirectApplier" &&
                        k.Target==field[^1].Target && k.Start==field[^1].End))
                        player.FieldKey(cue,Color.white);
                player.moveFeedback=new TrinityTimeline.FeedbackTrack(ordered);
                // m194 retains the hidden partner in the first bystander slot.
                // Validate the actual form. Older banks borrow its live surfaces.
                // Current banks have the move's own materials, rig and motion.
                var propOwner=ownerModel;
                // Its close-ups are composed for Dondozo and the Tatsugiri in its mouth.
                player.ownBody=id==856 && (uint)commanderForm<3;
                if (id==856 && (uint)commanderForm<3)
                {
                    var partner=bystanders?.FirstOrDefault();
                    propOwner=partner ? partner.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.CommanderSurface(commanderForm)) : null;
                    if (!propOwner) throw new InvalidDataException("Order Up partner model unavailable");
                }
                string folder=Path.GetDirectoryName(file);
                void Prepare()
                {
                    player.deferBinds=true;
                    try { player.PrepareMove(folder,id,teraType,gemPath,propOwner); }
                    finally { player.deferBinds=false; }
                    player.PrepareMovePost(ordered,id);       // (radial blur, chromatic aberration: PcSvPost.cs)
                    player.fitMoveOpening=events.Any(Composition);
                    if (teraType>=0) player.BeginOpening(teraType);
                }
                if (StarFixture(id,ownerModel))
                    player.pendingBanks.Enqueue(player.StarSteps(folder,id,ownerModel.ActiveSkin,Prepare).GetEnumerator());
                else Prepare();
                if (PcSettingsIni.Get("probe_diag")=="1")     // TEST-ONLY: move start frames for the frame-time window
                    Debug.Log($"[SV move] probe_diag: move {id} begins, frame {Time.frameCount}");
                player.StartWhenBound(id.ToString(),()=>{
                    if (PcSettingsIni.Get("probe_diag")=="1") Debug.Log($"[SV move] probe_diag: move {id} bound, frame {Time.frameCount}");
                    if (field.Length>0 || player.fitMoveOpening || player.teraOpening!=null || player.fieldDecals!=null) player.RegisterCamera();
                    player.UseMoveClips(true);
                    player.Playing=true;
                    // Loading a move allocates up to ~150 MB (banks, streams, pools). Collect before the first tick so the
                    // collection that allocation owes does not land in the move's first ticks (851 hitched there); in the
                    // background, so it does not stall this frame either.
                    GC.Collect(GC.MaxGeneration,GCCollectionMode.Forced,false);
                    Debug.Log($"[SV move] {id} ready, {player.effects.Count} emitters, continuation={continuation}, release={release}, boosted={boosted}, ownRange={ownRange}, tera={teraType}");
                });
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SV move] "+id+" preparation failed: "+e);
                Destroy(player);
                return false;
            }
        }

        Transform Actor(string name) => FindActor(name) ?? throw new InvalidDataException("Unknown move target "+name);

        // A post can still sound when its optional emitter was filtered out.
        Transform FindActor(string name) => name switch {
            "ATK"=>attacker,"DEF" or "DEF01"=>defender,
            "DEF02" when moveAlly=>defender,
            "DEF02" when secondDefender=>secondDefender,
            "CenterPosition" when moveCenter=>moveCenter,
            // Blood Moon launches its beam from the previously emitted orb.
            _ when moveMounts.TryGetValue(name,out var mount)=>mount,
            _=>CastActor(name)                  // (a raid's scene: PcRaidScenes.cs)
        };

        // Tera Starstorm resets the charge to local zero on the same
        // frame it attaches. A literal "0" is not a global actor alias.
        bool AtAttachmentOrigin(Cue cue) =>
            cue.Command=="GameObject/SetTranslation" &&
            TrinityTimeline.AttachedOrigin(cue.Name("Target"),cue.Name("Node"),cue.Vector("Translation")) &&
            moveTrack.Events.Exists(c=>c.Command=="GameObject/AttachTransform" &&
                c.Target==cue.Target && c.Start==cue.Start);

        Transform Anchor(Cue cue) => Anchor(cue.Name("Target"),cue.Name("Node"));

        // The camera paths run in beginCameraRendering. A throw there drops the rest of the battle camera stack
        // (CharaEffectCam, DepthCam, every image effect) for the frame. There a node this battle lacks resolves to
        // null, logged once per node, and the caller skips the cue or keeps its previous pose.
        readonly HashSet<(string,string)> missingAnchors=new();
        Transform ViewAnchor(string target,string node)
        {
            try { return Anchor(target,node); }
            catch (InvalidDataException e)
            {
                if (missingAnchors.Add((target,node)))
                {
                    Debug.LogWarning($"[SV move] {(stage ? stage.name : "move")}: camera cue skipped, {e.Message} (target {target})");
                    moveAction?.Invoke("anchor_missing",0);
                }
                return null;
            }
        }

        static readonly HashSet<string> spelledNodes=new();
        static (string[] names,int[] values)? bdspJoints;
        internal static (string[] names,int[] values) BdspJoints()
        {
            if (bdspJoints is { } known) return known;
            var type=Type.GetType("Dpr.Battle.View.JointName, Assembly-CSharp",false);
            bdspJoints=type==null || !type.IsEnum ? (Array.Empty<string>(),Array.Empty<int>())
                : (Enum.GetNames(type),Enum.GetNames(type).Select(n=>Convert.ToInt32(Enum.Parse(type,n))).ToArray());
            return bdspJoints.Value;
        }

        Transform Anchor(string target,string node)
        {
            Transform actor=Actor(target);
            if (!actor) throw new InvalidDataException("Missing move actor "+target);
            if (node.Length==0 || node=="origin") return actor;
            if (node=="eff_center") node="eff_center01";
            var skin=actor.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
            string compact=node.Replace("_","");
            var result=skin ? skin.MoveNode(node) :
                actor.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>
                    string.Equals(t.name.Replace("_",""),compact,StringComparison.OrdinalIgnoreCase));
            // BDSP can expose a sequence point without a named Transform.
            // Never query a donor rig for a replacement model or a prop.
            // A node that names the actor itself; an imported rig's missing numbered locator takes its family's first.
            if (!result && TrinityTimeline.ActorNode(node)) result=Actor(node);
            if (!result && skin && TrinityTimeline.FamilyFirst(node) is string first) result=skin.MoveNode(first);
            if (!result && TrinityTimeline.OneLetter(node,skin ? skin.MoveNodeNames : TrinityTimeline.NativeJointNames) is string near)
            {
                if (spelledNodes.Add(node)) Debug.Log($"[SV move] Attachment {node} read as {near} (our fit for a name no rig has)");
                node=near;
                if (skin) result=skin.MoveNode(near);
            }
            if (!result && !skin && nativePosition!=null && (actor==attacker || actor==defender || actor==secondDefender || CastSide(actor)>=0))
            {
                int joint=TrinityTimeline.NativeJoint(node);
                // BDSP's own locator of that name, by rule (TrinityTimeline.BdspJoint), read from the model's _locators;
                // the native position callback takes 100 + its JointName, plus 1000 x the sequence point to use where
                // this model lacks it (the family's first point, else the center).
                if (joint<0 && BdspJoints() is var (names,values) &&
                    TrinityTimeline.BdspJoint(node,names) is string bdsp)
                {
                    int family=TrinityTimeline.FamilyFirst(node) is string f ? TrinityTimeline.NativeJoint(f) : -1;
                    joint=100+values[Array.IndexOf(names,bdsp)]+1000*(family>=0 ? family : 15);
                }
                if (joint>=0)
                {
                    int side=cast!=null ? CastSide(actor) : actor==attacker ? 0 : actor==secondDefender ? 2 : 1;
                    if (!nativeAnchors.TryGetValue((side,joint),out result))
                    {
                        result=new GameObject(node).transform;
                        result.SetParent(stage.transform,false);
                        nativeAnchors.Add((side,joint),result);
                    }
                    result.SetPositionAndRotation(nativePosition(side,joint),actor.rotation);
                }
            }
            if (!result && cast!=null) result=actor;            // (a trainer or a model of another game's rig)
            if (!result) throw new InvalidDataException("Missing move attachment "+node);
            return result;
        }

        static bool Composition(Cue cue) => cue.Command is
            "Title/Battle/CompositionCamera" or "Title/Battle/CompositionCameraOffset" or "Title/Battle/CompositionCameraTarget";

        // Some attacks detach a body part. The move pack owns its rig and
        // animation, while the actor supplies the matching shaded surface.
        sealed class MoveProp
        {
            public Transform Root;
            public TrinityMotion Motion;
            public int Start=-1;
            public float Rate=1,Offset;
            public bool Galar;
            public Action<float> MaterialFrame;
            public Dictionary<string,Material> EyeCoats;
            public readonly Dictionary<(string material,string key),(Material target,string uniform,int lane)> Inputs=new();
            public float Time(int frame)=>Offset+(frame-Start)*Rate*Motion.Fps/60f;
            public void Speed(int frame,float rate)
            {
                Offset=Time(frame);
                Start=frame;
                Rate=rate;
            }
            public readonly List<(Material mat,Vector4 color,Vector4 edge,Vector4 fresnel)> Lights=new();
            public Cue? Rim,Reset;
            public void Light(int frame)
            {
                if (!(Rim is Cue key)) return;
                float Weight(Cue cue)=>TrinityTimeline.Ease(cue.OptionalEase,cue.Start,cue.End,frame);
                float weight=Reset is Cue fade ? 1-Weight(fade) : Weight(key);
                var rgb=key.Vector("Color");
                foreach (var (mat,color,edge,fresnel) in Lights)
                {
                    var e=edge;
                    var f=fresnel;
                    e.w=Mathf.Lerp(e.w,key.Scalar("Intensity"),weight);
                    f.z=Mathf.Lerp(f.z,key.Scalar("RimPower"),weight);
                    mat.SetVector("_Edge",e);
                    mat.SetVector("_Fresnel",f);
                    mat.SetVector("_Rim",Vector4.Lerp(color,new Vector4(rgb.x,rgb.y,rgb.z,1),weight*key.Scalar("Alpha")));
                }
                if (Reset is Cue end && frame>=end.End) Rim=Reset=null;
            }
            public readonly Dictionary<string,Transform> Bones=new();
            public readonly Dictionary<Transform,Transform> Segments=new();
            public readonly List<(Renderer renderer,byte[] visible)> Pieces=new();
            public Dictionary<string,List<Renderer>> ActorPieces;
            readonly float[] sample=new float[4];

            public void Pose(int frame)
            {
                Light(frame);
                if (Start<0 || Motion==null) return;
                float time=Mathf.Clamp(Time(frame),0,Motion.Frames-1);
                MaterialFrame?.Invoke(time);
                foreach (var piece in Pieces)
                    piece.renderer.enabled=(piece.visible[(int)time>>3] & (1<<((int)time&7)))!=0;
                if (ActorPieces!=null)
                    foreach (var pair in ActorPieces)
                    {
                        bool shown=!Motion.Visibility.TryGetValue(pair.Key,out var bits) ||
                            (bits[(int)time>>3] & (1<<((int)time&7)))!=0;
                        foreach (var part in pair.Value) part.enabled=shown;
                    }
                foreach (var pair in Motion.Bones)
                {
                    if (!Bones.TryGetValue(pair.Key,out var bone)) continue;
                    var channels=pair.Value;
                    if (channels[0]!=null)
                    {
                        channels[0].Sample(time,sample);
                        bone.localScale=new Vector3(sample[0],sample[1],sample[2]);
                    }
                    if (channels[1]!=null)
                    {
                        channels[1].Sample(time,sample);
                        bone.localRotation=new Quaternion(sample[0],-sample[1],-sample[2],sample[3]);
                    }
                    if (channels[2]!=null)
                    {
                        channels[2].Sample(time,sample);
                        Segments.GetValueOrDefault(bone,bone).localPosition=new Vector3(-sample[0],sample[1],sample[2])*(Galar ? .01f : 1f);
                    }
                }
                foreach (var segment in Segments.Values)
                    segment.localScale=PcBattleModel.Reciprocal(segment.parent.localScale);
            }
        }
        readonly Dictionary<string,MoveProp> moveProps=new();

        // TEST-ONLY diagnostics (settings.ini probe_diag=1): what the battle scene itself offers as an environment probe (Violet's
        // effects take the loaded scene's DiffuseProbe/SpecularProbe; the move's folder holds only Violet's default pair).
        static void SceneProbes()
        {
            var sh=RenderSettings.ambientProbe;
            var axes=new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back};
            var colors=new Color[axes.Length];
            sh.Evaluate(axes,colors);
            var mean=Vector3.zero;
            foreach (var c in colors) mean+=new Vector3(c.r,c.g,c.b);
            mean/=axes.Length;
            var reflection=ReflectionProbe.defaultTexture;
            var probes=UnityEngine.Object.FindObjectsByType<ReflectionProbe>();
            Debug.Log($"[PcPlatform] probe_diag: scene ambient {RenderSettings.ambientMode} x{RenderSettings.ambientIntensity:F3}, SH radiance on the axes " +
                string.Join(" ",colors.Select(c=>$"({c.r:F4},{c.g:F4},{c.b:F4})"))+$" mean ({mean.x:F4},{mean.y:F4},{mean.z:F4}); " +
                $"skybox {(RenderSettings.skybox ? RenderSettings.skybox.name+" / "+RenderSettings.skybox.shader.name : "none")}; " +
                $"reflection {RenderSettings.defaultReflectionMode} x{RenderSettings.reflectionIntensity:F3} custom " +
                $"{(RenderSettings.customReflectionTexture ? RenderSettings.customReflectionTexture.name : "none")}, default " +
                $"{(reflection ? $"{reflection.name} {reflection.dimension} {reflection.width} {reflection.graphicsFormat} mips {reflection.mipmapCount}" : "none")} " +
                $"decode {ReflectionProbe.defaultTextureHDRDecodeValues}; reflection probes {probes.Length}" +
                string.Concat(probes.Select(p=>$" [{p.name} {p.mode} {(p.texture ? p.texture.width.ToString() : "no texture")} x{p.intensity:F2}]")));
        }

        // Materials lit by the arena probe (PcSceneProbe), bound when it is ready. A deferred move waits for it with its
        // binding (BindSome); the capture never runs in the move's first frame.
        readonly List<Material> probeLit=new();
        bool probePending,probeFailed;

        void BindArenaProbe(Material mat)
        {
            probeLit.Add(mat);
            var ready=PcSceneProbe.Ready(battleCamera);
            if (ready!=null) { ready.Bind(mat); return; }
            if (PcSettingsIni.Get("probe_diag")=="1") SceneProbes();
            var leaveOut=new[]{stage ? stage.transform : null,attacker,defender};
            if (!deferBinds) { PcSceneProbe.Now(battleCamera,ArenaCentre(),leaveOut).Bind(mat); return; }
            if (probePending) return;
            probePending=true;
            PcSceneProbe.Request(battleCamera,ArenaCentre(),leaveOut,probe=>{
                if (!this) return;
                probePending=false;
                if (probe==null) { probeFailed=true; return; }
                foreach (var lit in probeLit) if (lit) probe.Bind(lit);
            });
        }

        // Where the arena probe is captured: midway between the two battlers' drawn bounds (a Lustre choice; Violet's area probes
        // sit where the level places them).
        Vector3 ArenaCentre() => (BoundsCentre(attacker)+BoundsCentre(defender))*.5f;

        static Vector3 BoundsCentre(Transform actor)
        {
            var renderers=actor ? actor.GetComponentsInChildren<Renderer>() : Array.Empty<Renderer>();
            return PcBattleFraming.Box(renderers,out var bounds) ? bounds.center : actor ? actor.position : Vector3.zero;
        }

        /// <summary>Called when the battle's move list opens (Mega.MegaUi): starts the battle's arena probe in the frames the player
        /// spends choosing, so a Tera activation or an SV effect model later in the battle finds it ready (the Tera Orb shows in
        /// the activation's first frame). Nothing when a probe matches the arena's light or a capture is under way.</summary>
        public static void PrewarmArenaProbe(GameObject near,GameObject far)
        {
            try
            {
                var camera=Camera.allCameras.FirstOrDefault(c=>c.name=="BattleCamera_Main");
                var battlers=new[]{near,far}.Where(b=>b).Select(b=>b.transform).ToArray();
                if (!camera || battlers.Length==0) return;
                if (SvLookOption?.Invoke()==true)
                    PcPrewarm.PrewarmGrade(PcMods.ModFilePath("NatDex/Tera/"+TeraMedia.FileName(TeraMedia.StarLight)));
                if (PcSceneProbe.Ready(camera)!=null) return;
                var centre=Vector3.zero;
                foreach (var b in battlers) centre+=BoundsCentre(b)/battlers.Length;
                PcSceneProbe.Request(camera,centre,Array.Empty<Transform>(),_=>{});
            }
            catch (Exception e) { Debug.LogWarning("[SV move] arena probe prewarm: "+e.Message); }
        }

        /// <summary>The arena probe for surfaces that bind at once (the Tera orb and crystal): bound now when the battle's probe
        /// matches the arena's light, else when the capture this asks for is in, a few frames on (both show later than that:
        /// the crystal at the end of the activation; the orb shows at once, which is why the move list prewarms the probe:
        /// PrewarmArenaProbe). Captured around the given battler when no probe was taken in this battle yet.</summary>
        void BindArenaProbeLater(IEnumerable<Material> materials,Transform around)
        {
            var list=materials.Where(m=>m).ToList();
            if (list.Count==0) return;
            var ready=PcSceneProbe.Ready(battleCamera);
            if (ready!=null) { foreach (var m in list) ready.Bind(m); return; }
            if (PcSettingsIni.Get("probe_diag")=="1") SceneProbes();
            PcSceneProbe.Request(battleCamera,BoundsCentre(around),new[]{stage ? stage.transform : null,around},probe=>{
                if (PcSettingsIni.Get("probe_diag")=="1")      // TEST-ONLY
                    Debug.Log($"[SV move] probe_diag: {list.Count} Tera materials take the arena probe, frame {Time.frameCount}");
                if (probe!=null) foreach (var m in list) if (m) probe.Bind(m);
            });
        }

        Dictionary<string,Material> EffectMaterials(string file,string resource,TrinityModel model)
        {
            var result=new Dictionary<string,Material>();
            if (!File.Exists(file)) return result;
            using var reader=new BinaryReader(File.OpenRead(file));
            int count=reader.ReadInt32();
            if (count<0 || count>4096) throw new InvalidDataException("Invalid effect binding count");
            for (int i=0;i<count;i++)
            {
                string name=reader.ReadString();
                int program=reader.ReadInt32();
                if (reader.ReadInt32()!=0) continue;
                var surface=model.Surfaces[name];
                var shader=particleShaders.LoadAsset<Shader>("effect_"+program);
                if (!shader || !shader.isSupported || surface.Shader!="Effect")
                    throw new InvalidDataException("Unavailable model shader "+name);
                var mat=Own(new Material(shader){name=name,renderQueue=2000});
                result.Add(name,mat);
                Vector4 ColorValue(string key)
                {
                    if (!surface.Colors.TryGetValue(key,out var a)) return Vector4.zero;
                    return new Vector4((float)a[0],(float)a[1],(float)a[2],(float)a[3]);
                }
                float Value(string key)=>surface.Scalars.GetValueOrDefault(key);
                var ambient=RenderSettings.ambientLight.linear*RenderSettings.ambientIntensity;
                ambient.a=QualitySettings.activeColorSpace==ColorSpace.Gamma ? 1 : 0;
                mat.SetVector("_Ambient",ambient);
                mat.SetVector("_Tint",ColorValue("BaseColor"));
                mat.SetVector("_Layer",ColorValue("BaseColorLayer1"));
                mat.SetVector("_Glow",ColorValue("EmissionColor"));
                mat.SetVector("_Rim",ColorValue("RimColor"));
                mat.SetVector("_EdgeColor",ColorValue("DissolveEdgeColor"));
                mat.SetVector("_Surface",new Vector4(0,0,Value("DiscardValue"),Value("Metallic")));
                mat.SetVector("_Normal",new Vector4(0,0,Value("NormalHeight"),0));
                mat.SetVector("_Roughness",new Vector4(0,0,Value("Roughness"),0));
                if (PcSettingsIni.Get("probe_diag")=="1")      // TEST-ONLY: the surface values the probe lights
                    Debug.Log($"[SV move] probe_diag: effect material {name} metallic {Value("Metallic"):F3} roughness {Value("Roughness"):F3} " +
                        $"base {ColorValue("BaseColor")} maps {string.Join(",",surface.Maps.Keys)}");
                mat.SetVector("_Emission",new Vector4(Value("EmissionIntensity"),0,0,0));
                mat.SetVector("_Edge",new Vector4(0,Value("DissolveEdgeIntensity"),Value("DissolveEdgeWidth"),Value("RimIntensity")));
                mat.SetVector("_Fresnel",new Vector4(Value("FresnelAlphaMin"),Value("FresnelAlphaMax"),Value("RimPower"),0));
                foreach (string key in new[]{"_BaseMap","_Layer1","_Layer2"})
                    if (mat.HasProperty(key)) mat.SetTexture(key,Texture2D.whiteTexture);
                if (mat.HasProperty("_EffectEnvironment"))
                {
                    var sun=RenderSettings.sun;
                    if (!sun) throw new InvalidDataException("Missing arena light");
                    mat.SetVector("_LightDirection",sun.transform.forward);
                    // linear light like _Ambient: the program lights in linear space
                    mat.SetVector("_LightRadiance",sun.color.linear*sun.intensity);
                    // The scene's own probe pair (PcSceneProbe), as Violet binds a loaded area's: its level is the arena's,
                    // so _Ambient is set to what the program's probeGain() divides by and the indirect weight stays 1.
                    BindArenaProbe(mat);
                }
                bool flow=surface.Maps.ContainsKey("FlowMap");
                mat.SetVector("_Flow",flow ? new Vector4(0,0,Value("FlowScaleX"),Value("FlowScaleY")) : Vector4.zero);
                mat.SetVector("_FlowUV",ColorValue("UVScaleOffset4"));
                foreach (string slot in new[]{"NormalMap","BaseColorMap","MetallicMap","RoughnessMap","EmissionColorMap","FlowMap"})
                {
                    string property=slot=="BaseColorMap" ? "_BaseMap" : "_"+slot;
                    if (!mat.HasProperty(property) || !surface.Maps.TryGetValue(slot,out var map)) continue;
                    string path=resource.Substring(0,resource.LastIndexOf('/')+1)+map.File;
                    var src=new TrinityTexture(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(file),TrinityArchive.Hash(path).ToString("x16")+".bin")));
                    var tex=Own(new Texture2D(src.Width,src.Height,TextureFormat.RGBA32,true,slot is not ("BaseColorMap" or "EmissionColorMap")));
                    tex.SetPixelData(src.Pixels,0);
                    tex.Apply(true,true);
                    mat.SetTexture(property,tex);
                }
            }
            return result;
        }

        void PrepareProp(string directory,string target,string resource,PcBattleModel owner)
        {
            string FileFor(string ext)=>Path.Combine(directory,TrinityArchive.Hash(Path.ChangeExtension(resource,ext)).ToString("x16")+".bin");
            bool fish=OrderUpMaterials.Form(resource)>=0 && File.Exists(Path.Combine(directory,"orderup.programs"));
            var model=TrinityModel.Load(ext=>File.ReadAllBytes(FileFor(ext)),fish);
            var prop=new MoveProp { Root=new GameObject(target).transform };
            prop.Root.SetParent(stage.transform,false);
            var surfaces=fish
                ? OrderUpSurfaces(directory,resource,model,prop)
                : EffectMaterials(Path.ChangeExtension(FileFor("trmtr"),"effect"),resource,model);
            if (!fish)
                foreach (var mat in surfaces.Values)
                    prop.Lights.Add((mat,mat.GetVector("_Rim"),mat.GetVector("_Edge"),mat.GetVector("_Fresnel")));
            if (File.Exists(FileFor("tranm"))) prop.Motion=new TrinityMotion(File.ReadAllBytes(FileFor("tranm")));
            // The companion clip can hide individual links while the
            // scene object itself stays visible throughout the attack.
            if (prop.Motion!=null && File.Exists(FileFor("tracm")))
                TrinityBattleModel.ReadVisibility(new TrinityTable(File.ReadAllBytes(FileFor("tracm"))),prop.Motion,model);
            BindProp(target,model,surfaces,prop,owner);
        }

        void BindProp(string target,TrinityModel model,Dictionary<string,Material> surfaces,MoveProp prop,PcBattleModel owner,bool composite=false)
        {
            var order=composite ? new Dictionary<string,int>() : null;
            var bones=model.Bones.Select(b=>new GameObject(b.Name).transform).ToArray();
            for (int i=0;i<bones.Length;i++)
            {
                var src=model.Bones[i];
                var t=bones[i];
                t.SetParent(src.Parent<0 ? prop.Root : bones[src.Parent],false);
                var v=src.Translation;
                var q=src.Rotation;
                t.localPosition=new Vector3(-(float)v[0],(float)v[1],(float)v[2])*.01f;
                t.localRotation=new Quaternion((float)q[0],-(float)q[1],-(float)q[2],(float)q[3]);
                t.localScale=new Vector3((float)src.Scale[0],(float)src.Scale[1],(float)src.Scale[2]);
                prop.Bones.Add(TrinityMotion.BindingName(src.Name,order),t);
            }
            // Like the battler rig, scale the child's translation but cancel
            // the parent scale before applying the child's rotation and size.
            // Otherwise animated scale compounds across every chain link.
            foreach (var bone in bones)
            {
                var parent=bone.parent;
                if (parent==prop.Root) continue;
                if (parent.localScale==Vector3.one && !(prop.Motion!=null &&
                    prop.Motion.Bones.TryGetValue(parent.name,out var tracks) && tracks[0] is { UnitScale:false })) continue;
                var segment=new GameObject("Segment").transform;
                segment.SetParent(parent,false);
                segment.localPosition=bone.localPosition;
                segment.localScale=PcBattleModel.Reciprocal(parent.localScale);
                bone.SetParent(segment,false);
                bone.localPosition=Vector3.zero;
                prop.Segments.Add(bone,segment);
            }
            var bind=bones.Select(t=>t.worldToLocalMatrix*prop.Root.localToWorldMatrix).ToArray();
            foreach (var part in model.Parts)
            {
                var material=surfaces.GetValueOrDefault(part.Material) ?? (owner ? owner.MoveMaterial(part.Material) : null);
                if (!material) throw new InvalidDataException("Missing move surface "+part.Material);
                var go=new GameObject(part.Shape) {layer=gameObject.layer};
                go.transform.SetParent(prop.Root,false);
                var mesh=Own(new Mesh { name=part.Shape });
                var vertices=Enumerable.Range(0,part.Position.Length/3);
                var pos=part.Position;
                var norm=part.Normal;
                mesh.vertices=vertices.Select(i=>new Vector3(-pos[3*i],pos[3*i+1],pos[3*i+2])*.01f).ToArray();
                mesh.normals=vertices.Select(i=>new Vector3(-norm[3*i],norm[3*i+1],norm[3*i+2])).ToArray();
                mesh.uv=vertices.Select(i=>new Vector2(part.UV[2*i],1-part.UV[2*i+1])).ToArray();
                if (prop.Galar || target=="Mask")
                {
                    if (part.DetailUV is float[] uv) mesh.uv2=vertices.Select(i=>new Vector2(uv[2*i],uv[2*i+1])).ToArray();
                    if (part.VertexColors is float[] rgba)
                        mesh.colors=vertices.Select(i=>new Color(rgba[4*i],rgba[4*i+1],rgba[4*i+2],rgba[4*i+3])).ToArray();
                }
                mesh.triangles=part.Indices.Reverse().ToArray();
                if (surfaces.ContainsKey(part.Material) && part.Tangent is float[] t)
                    mesh.tangents=vertices.Select(i=>new Vector4(-t[4*i],t[4*i+1],t[4*i+2],-t[4*i+3])).ToArray();
                if (surfaces.ContainsKey(part.Material) && !part.Weights.Any(x=>x>0))
                {
                    // The press plates and rods have rigid shape transforms.
                    // Sending all-zero weights to a skinned draw collapses them.
                    go.transform.SetParent(prop.Bones[part.Shape],false);
                    go.AddComponent<MeshFilter>().sharedMesh=mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial=material;
                    continue;
                }
                mesh.bindposes=bind;
                mesh.boneWeights=vertices.Select(i=>PcMegaTrainer.Weight(part.Joints,part.Weights,i)).ToArray();
                var skin=go.AddComponent<SkinnedMeshRenderer>();
                if (prop.ActorPieces!=null)
                {
                    if (!prop.ActorPieces.TryGetValue(part.Shape,out var pieces))
                        prop.ActorPieces.Add(part.Shape,pieces=new List<Renderer>());
                    pieces.Add(skin);
                }
                else if (prop.Motion!=null && prop.Motion.Visibility.TryGetValue(part.Shape,out var visible))
                    prop.Pieces.Add((skin,visible));
                skin.bones=bones;
                skin.rootBone=prop.Root;
                skin.sharedMesh=mesh;
                if (prop.EyeCoats!=null && prop.EyeCoats.TryGetValue(part.Material,out var coat))
                    skin.sharedMaterials=new[]{material,coat};
                else skin.sharedMaterial=material;
                skin.updateWhenOffscreen=true;
            }
            prop.Root.gameObject.SetActive(false);
            moveMounts.Add(target,prop.Root);
            moveProps.Add(target,prop);
        }

        AudioClip GemSound()
        {
            var scene=PcMods.ModFilePath("NatDex/TeraScene/particles.bundle");
            if (string.IsNullOrEmpty(scene)) return null;
            string path=TeraScene.SoundFile(Path.GetDirectoryName(scene),TeraHit.Audio);
            if (!File.Exists(path)) return null;
            try
            {
                var (rate,channels,samples)=PcPrewarm.Take(PcPrewarm.Sound(path),out (int,int,float[]) decoded)
                    ? decoded : PcPrewarm.DecodeSound(path);
                var clip=Own(AudioClip.Create(TeraHit.Audio,samples.Length/channels,channels,rate,false));
                if (!clip.SetData(samples,0)) throw new InvalidDataException("Invalid Tera hit sound");
                return clip;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
            {
                Debug.LogWarning("[Tera] Skipped hit sound: "+e.Message);
                return null;
            }
        }

        void PrepareMove(string folder,int idMove,int teraType,string gemPath,PcBattleModel propOwner)
        {
            var resources=new Dictionary<string,ulong>();
            var models=new Dictionary<string,string>();
            foreach (string scene in Directory.GetFiles(folder,"*.bindings"))
            {
                using var r=new BinaryReader(File.OpenRead(scene));
                int count=r.ReadInt32();
                if ((uint)count>4096) throw new InvalidDataException("Invalid scene bindings");
                for (int i=0;i<count;i++)
                {
                    string name=r.ReadString(), path=r.ReadString();
                    ulong id=r.ReadUInt64();
                    if (path.EndsWith(".trmdl",StringComparison.Ordinal)) models[name]=path;
                    if (!path.EndsWith(".ptcl",StringComparison.Ordinal)) continue;
                    if (!NatDexMoveMedia.MatchesParticle(idMove,path,teraType)) continue;
                    if (resources.TryGetValue(name,out var previous) && id!=previous)
                        throw new InvalidDataException("Ambiguous particle "+name);
                    resources[name]=id;
                }
            }
            if (!particleShaders) particleShaders=PcBundles.Load(Path.Combine(folder,"particles.bundle"));
            if (!particleShaders) throw new InvalidDataException("Missing move shaders");
            var events=moveTrack.Events;
            // (that scene's own pieces are bound in Violet's code: here the crown throws them)
            if (idMove!=RaidScenes.WildBreaks && !events.Any(c=>c.Command=="Particle/Emit"))
                throw new InvalidDataException("No particle tracks match this battle");
            var mounts=events.Where(c=>c.Command=="Particle/Emit").Select(c=>c.Target).ToHashSet();
            var gemClip=mounts.Any(TeraHit.IsMount) ? GemSound() : null;
            foreach (var model in models)
                if (events.Any(c=>c.Target==model.Key) && mounts.Add(model.Key)) PrepareProp(folder,model.Key,model.Value,propOwner);
            // Tidy Up lifts the attacker before placing its camera marker,
            // then resets it before placing the brooms. Both reference the
            // same field center, independent of transient actor animation.
            moveStageCenter=(attacker.position+DefenderCenter)*.5f;
            // A landing can put both battlers on the same spot. Camera
            // azimuth is relative to the formation, even during a leap.
            moveStageAxis=Vector3.ProjectOnPlane(attacker.position-DefenderCenter,Vector3.up).normalized;
            if (moveStageAxis==Vector3.zero)
                moveStageAxis=Vector3.ProjectOnPlane(-attacker.forward,Vector3.up).normalized;
            // A centroid of the selected opponents reduces to the only
            // defender in singles. Some cameras use this instead of a bone.
            if (events.Any(c=>c.Command=="Title/Battle/SetCenterPosition" && c.Integer("CenterType")==4))
            {
                // It has its own rotation. Never rotate the real defender
                // when the scene turns its camera marker toward the user.
                moveCenter=new GameObject("CenterPosition").transform;
                moveCenter.SetParent(stage.transform,false);
                moveCenter.position=DefenderCenter;
                moveMounts.Add("CenterPosition",moveCenter);
            }
            // A transform-only scene point may drive a command without
            // emitting its own particles (e.g. the head impact marker). By rule, also any placed object no emitter binds
            // that other cues aim at as their Target (Fickle Beam's owner scene: def_front_point_1-4 for the beams' ends).
            var aimedAt=new HashSet<string>(events.Where(c=>c.Command is "GameObject/SetLengthScale" or "GameObject/SetRotationtoTarget" &&
                c.Has("Target")).Select(c=>c.Name("Target")).Where(n=>n.Length>0));
            foreach (var cue in events)
            {
                if (cue.Command=="GameObject/SetTranslation" && (cue.Target is "point" or "point_atk" or "point_def" or "front_cast" ||
                    cue.Target.StartsWith("pos_",StringComparison.Ordinal) ||
                    !mounts.Contains(cue.Target) && !TrinityTimeline.ActorNode(cue.Target) && aimedAt.Contains(cue.Target)) && mounts.Add(cue.Target))
                {
                    var marker=new GameObject(cue.Target).transform;
                    marker.SetParent(stage.transform,false);
                    moveMounts.Add(cue.Target,marker);
                }
                if (cue.Command=="GameObject/SetRotationByTarget" &&
                    !mounts.Contains(cue.Target) && !moveMounts.ContainsKey(cue.Target))
                    throw new InvalidDataException("Missing rotation mount "+cue.Target);
                if (cue.Command is not ("GameObject/SetTranslation" or "GameObject/SetScale") || mounts.Contains(cue.Target)) continue;
                if (TrinityTimeline.ActorNode(cue.Target)) continue;
                if (cue.Command=="GameObject/SetTranslation" && (cue.Name("Target")=="" ||
                    (cue.Name("Target")==cue.Target && cue.Name("Node")=="" && cue.Vector("Translation")==default))) continue;
                throw new InvalidDataException("Unbound move transform "+cue.Target);
            }
            // Read and decode every bank the scene emits on worker threads at
            // once; MoveBank below takes them in order (851's banks parsed one
            // after another took 151 ms of its 330 ms load frame).
            ParseBanks(folder,events.Where(c=>c.Command=="Particle/Emit" && resources.ContainsKey(c.Target))
                .Select(c=>resources[c.Target].ToString("x16")));
            for (int i=0;i<events.Count;i++)
            {
                var cue=events[i];
                if (cue.Command=="Particle/Emit")
                {
                    var mount=new GameObject(cue.Target).transform;
                    mount.SetParent(stage.transform,false);
                    // A stopped bank can still be fading when the scene
                    // reuses its name on a different actor (Ruination).
                    if (!moveMounts.TryAdd(cue.Target,mount))
                    {
                        // Some one-shots overlap (Raging Bull). Each
                        // instance keeps its own mount until its stop cue.
                        if (events.Take(i).Any(e=>e.Start==cue.Start && e.Target==cue.Target && e.Command=="Particle/Emit"))
                            throw new InvalidDataException("Duplicate emission "+cue.Target);
                        int first=events.FindIndex(c=>c.Start==cue.Start);
                        if (!reEmissions.TryGetValue(first,out var replacements))
                            reEmissions.Add(first,replacements=new List<Transform>());
                        replacements.Add(mount);
                    }
                    // Violet's Particle/Stop acts only through its flags: Fade asks the emitter set to fade
                    // (emission ends, live particles run out their life) and Kill tears the
                    // effect down. A Stop with neither flag calls nothing, so the bank keeps emitting.
                    int sceneEnd=moveTrack.SceneEnd(cue.Start);
                    var stop=events.FirstOrDefault(c=>c.Target==cue.Target && c.Command=="Particle/Stop" && c.Start>=cue.Start &&
                        c.Start<=sceneEnd && TrinityTimeline.StopActs(c));
                    int end=stop.Command==null ? sceneEnd : stop.Start;
                    bool gem=TeraHit.IsMount(cue.Target);
                    if (gem && gemClip)
                    {
                        // The scene's particle audio component posts on emission.
                        moveSounds.Add(i,MoveSpeaker(gemClip));
                    }
                    MoveBank(gem ? Path.GetDirectoryName(gemPath) : folder,
                        gem ? Path.GetFileNameWithoutExtension(gemPath) : resources[cue.Target].ToString("x16"),
                        mount,cue.Start,end,stop.Command!=null && stop.Flag("Kill"),
                        stop.Command!=null && stop.Flag("Fade"));
                }
            }
            // A camera can target a scene node long before it emits
            // (Tidy Up). Validate references after allocating all nodes.
            for (int i=0;i<events.Count;i++)
            {
                var cue=events[i];
                if ((cue.Command=="GameObject/SetTranslation" || cue.Command=="GameObject/SetRotationtoTarget" || cue.Command=="GameObject/SetLengthScale")
                    && cue.Name("Target")!="" && !AtAttachmentOrigin(cue)) Anchor(cue);
                if (cue.Command=="GameObject/SetRotation" && cue.Target=="ATK" && cue.Flag("isRelative"))
                {
                    Anchor(cue.Target,cue.Name("Node"));
                }
                else if (cue.Command=="GameObject/SetRotation" &&
                    !mounts.Contains(cue.Target))
                    throw new InvalidDataException("Unsupported particle rotation "+cue.Target);
                if (cue.Command=="GameObject/AttachTransform")
                {
                    if (!mounts.Contains(cue.Target)) throw new InvalidDataException("Missing particle attachment "+cue.Target);
                    Anchor(cue);
                }
                if (Composition(cue))
                {
                    Anchor(cue);
                    bool bounded=cue.Command!="Title/Battle/CompositionCamera";
                    if (cue.Command=="Title/Battle/CompositionCameraTarget")
                        Anchor(cue.Name("LimitTarget"),cue.Name("LimitTargetNode"));
                    if (bounded)
                        TrinityTimeline.CompositionLength(0,0,0,TrinityTimeline.CompositionLens(cue.Scalar("fovy")),
                            cue.Scalar("RatioX"),cue.Scalar("RatioY"),cue.Scalar("MinRatioX"),cue.Scalar("MaxRatioX"),
                            cue.Scalar("MinRatioY"),cue.Scalar("MaxRatioY"),cue.Scalar("MinLength"),cue.Scalar("MaxLength"));
                    // A composition anchor can pass outside the viewport. Collision Course
                    // uses a negative Y during the jump. Keep the authored projection.
                    if (!TrinityTimeline.ValidComposition(cue.Scalar("RatioX"),cue.Scalar("RatioY"),cue.Scalar(bounded ? "MinLength" : "Length")))
                        throw new InvalidDataException("Unsupported camera framing");
                }
                if (cue.Command is "Audio/PostEventAtObject" or "Audio/PostEventAtObjectLocation" ||
                    cast!=null && cue.Command=="Audio/PostEventGlobal" && cue.Name("EventName").StartsWith("PLAY_",StringComparison.Ordinal))
                {
                    uint id=NatDexVoice.Hash(cue.Name("EventName"));
                    string path=PcMods.ModFilePath($"NatDex/Moves/Audio/{id:x8}.wem");
                    // Violet names one raid event none of its sound banks holds: that raid scene plays without it.
                    if (path!=null || cast==null) moveSounds.Add(i,MoveSound(path,cue.Name("EventName"),false));
                }
            }
        }

        // A move's banks, parsed on worker threads (ParseBanks) before the
        // main thread binds them. Parsing touches no Unity object.
        Dictionary<string,System.Threading.Tasks.Task<(TrinityParticles,Dictionary<ulong,TrinityParticles.Shape>,
            (TrinityParticles.ShaderStage vertex,TrinityParticles.ShaderStage fragment)[],Dictionary<ulong,TrinityTexture>)>> parsedBanks;

        static (TrinityParticles,Dictionary<ulong,TrinityParticles.Shape>,(TrinityParticles.ShaderStage vertex,TrinityParticles.ShaderStage fragment)[],
            Dictionary<ulong,TrinityTexture>) ParseBank(string file,bool mipmaps=false)
        {
            var bank=new TrinityParticles(File.ReadAllBytes(file));
            return (bank,bank.Shapes().ToDictionary(s=>s.Id),bank.Programs().ToArray(),bank.Textures(mipmaps).ToDictionary(t=>t.id,t=>t.image));
        }

        void ParseBanks(string folder,IEnumerable<string> keys)
        {
            parsedBanks=new();
            foreach (string key in keys)
                if (!parsedBanks.ContainsKey(key))
                {
                    string file=Path.Combine(folder,key+".ptcl");
                    parsedBanks.Add(key,System.Threading.Tasks.Task.Run(()=>ParseBank(file,mipmaps:true)));
                }
        }

        (TrinityParticles,Dictionary<ulong,TrinityParticles.Shape>,(TrinityParticles.ShaderStage vertex,TrinityParticles.ShaderStage fragment)[],
            Dictionary<ulong,TrinityTexture>) ParsedBank(string folder,string key)
        {
            if (parsedBanks==null || !parsedBanks.TryGetValue(key,out var task)) return TakeBank(Path.Combine(folder,key+".ptcl"));
            // The bank's own exception, not an AggregateException.
            return task.GetAwaiter().GetResult();
        }

        // A move load binds its banks over the frames before the move's first visible frame (BindSome), so no frame
        // carries the whole load (851 bound 142 ms of meshes and materials in one frame). deferBinds is set only around
        // the SV, Galar, Hisui and Z-A scene setup; other callers (the Tera crown) still bind at once.
        bool deferBinds,binding;
        readonly Queue<IEnumerator<int>> pendingBanks=new();
        Action whenBound;
        string bindingMove;
        int bindFrom,bindWaits;
        double bindSpent;
        // (per frame; a step is one emitter's batch or binding, so a frame runs over this by at most one step)
        const double BindBudgetMs=8;
        // A Mega Evolution's or a Terastallization's start (Lustre): the battle waits for it (Busy) with nothing else to do, so
        // its binding takes more of each frame, and the scene starts in a frame of its own (startAlone). bindFailed runs when
        // a step fails, before the component goes.
        const double GimmickBindBudgetMs=12;
        double bindBudget=BindBudgetMs;
        bool startAlone;
        Action bindFailed;
        internal bool Binding => binding;
        /// <summary>Preparing (binding) or playing: what the battle's wait for a gimmick scene waits on.</summary>
        public bool Busy => Playing || binding;

        void MoveBank(string folder,string key,Transform mount,int start,int stop,bool kill,bool fade=false)
        {
            if (deferBinds) { pendingBanks.Enqueue(MoveBankSteps(folder,key,mount,start,stop,kill,fade,true).GetEnumerator()); return; }
            foreach (int _ in MoveBankSteps(folder,key,mount,start,stop,kill,fade,false)) { }
        }

        /// <summary>bind queues banks (MoveBank); after gets the range of effects they added (first, end), once they are
        /// bound: at once without deferBinds, else as a binding step after them.</summary>
        void Bound(Action bind,Action<int,int> after)
        {
            int first=effects.Count;
            if (!deferBinds) { bind(); after(first,effects.Count); return; }
            pendingBanks.Enqueue(Step(()=>first=effects.Count).GetEnumerator());
            bind();
            pendingBanks.Enqueue(Step(()=>after(first,effects.Count)).GetEnumerator());
        }

        static IEnumerable<int> Step(Action run) { run(); yield break; }

        /// <summary>Runs ready (the move's start) once every queued bank is bound: at once when none is queued, else from
        /// LateUpdate over the next frames (PlayingMove holds the battle's wait meanwhile).</summary>
        void StartWhenBound(string move,Action ready)
        {
            if (pendingBanks.Count==0 && !probePending) { ready(); return; }
            bindingMove=move;
            bindFrom=Time.frameCount+1;
            whenBound=ready;
            binding=true;
            bindWaits=0;
            bindSpent=0;
        }

        /// <summary>One frame's share of the queued binding. A failure ends the move as a failed preparation does
        /// (the battle goes on without its animation).</summary>
        void BindSome()
        {
            if (Time.frameCount<bindFrom) return;     // (the frame the move began in carries its scene setup already)
            var clock=System.Diagnostics.Stopwatch.StartNew();
            try
            {
                while (pendingBanks.Count>0 && clock.Elapsed.TotalMilliseconds<bindBudget)
                {
                    var bank=pendingBanks.Peek();
                    if (!bank.MoveNext()) pendingBanks.Dequeue().Dispose();
                    else if (bank.Current==ParseWait) { bindWaits++; break; }      // (its bank still parsing: the next frame looks again)
                }
                bindSpent+=clock.Elapsed.TotalMilliseconds;
                if (pendingBanks.Count>0) return;
                if (startAlone && clock.Elapsed.TotalMilliseconds>=bindBudget*.5) return;     // (starts next frame)
                if (probeFailed) throw new InvalidDataException("The arena probe could not be captured");
                if (probePending) return;
                binding=false;
                if (PcSettingsIni.Get("probe_diag")=="1")      // TEST-ONLY
                    Debug.Log($"[SV move] probe_diag: {bindingMove} bound after {Time.frameCount-bindFrom} frames, {bindWaits} waiting for a file, {bindSpent:0} ms");
                var ready=whenBound;
                whenBound=null;
                ready();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SV move] "+bindingMove+" preparation failed: "+e);
                binding=false;
                whenBound=null;
                pendingBanks.Clear();
                try { bindFailed?.Invoke(); }
                catch (Exception failed) { Debug.LogWarning("[SV move] "+bindingMove+": "+failed.Message); }
                Destroy(this);
            }
        }

        // The mesh pool needs its child birth count before playback. When
        // a parent has a fixed launch rotation, use that same basis for its
        // distance samples. Matcha Gotcha sets the bullet's rotation on the
        // emission tick. Sampling the unplaced mount here reverses its fall.
        Vector3? LaunchGravity(TrinityParticles.Emitter root,Transform mount,int start)
        {
            if (!violetMove || !root.WorldGravity || root.KeyedGravity || root.HostField ||
                root.Children.Count==0 || root.AnimatedTransform) return null;
            var turn=moveTrack.Events.FirstOrDefault(c=>c.Start==start && c.Target==mount.name &&
                c.Command=="GameObject/SetRotationByTarget" && c.End<=start+1);
            if (turn.Command==null || turn.Name("Target") is not ("ATK" or "DEF")) return null;
            var offset=turn.Vector("Offset");
            var basis=Actor(turn.Name("Target")).rotation*Quaternion.Euler(offset.x,-offset.y,-offset.z);
            var r=root.RotationDegreesAt(root.Start);
            var g=ProjectGravity(root,Matrix4x4.Rotate(basis*EmitterRotation(r.x,r.y,r.z,true)));
            return new Vector3(g.X,g.Y,g.Z);
        }

        const int ParseWait=1;

        // Steps yield 0 after each batch or binding, ParseWait while a deferred bank's worker parse has not finished (a
        // frame never blocks on it: the move's first frame started those parses).
        IEnumerable<int> MoveBankSteps(string folder,string key,Transform mount,int start,int stop,bool kill,bool fade,bool deferred)
        {
            int cue=start, rate=moveTrack.ParticleRate;
            int sceneEnd=checked(moveTrack.SceneEnd(start)*rate);
            start=checked(start*rate);
            stop=checked(stop*rate);
            // A Fade stop raises the set's fade request; Kill tears the set down first.
            bool fading=fade && !kill;
            if (deferred && parsedBanks!=null && parsedBanks.TryGetValue(key,out var parsing))
                while (!parsing.IsCompleted) yield return ParseWait;
            else if (deferred && parsedBanks==null)
            {
                string parse=PcPrewarm.Bank(Path.Combine(folder,key+".ptcl"));
                while (PcPrewarm.Pending(parse)) yield return ParseWait;
            }
            var (bank,shapes,programs,textures)=ParsedBank(folder,key);
            var images=new Dictionary<(ulong,int,int,bool),Texture2D>();
            // Secondary bursts inherit each parent's birth and motion.
            // Their own start delay lives in the generated particle stream.
            int ordinal=0;
            var streams=new HashSet<int>();
            uint setSeed=fieldRandom.Next();
            void Schedule(ParticleBatch particles,TrinityParticles.Emitter emitter)
            {
                if (emitter.Impulse!=null)
                    particles.ScheduleImpulses(emitter,emitter.Impulse.Mode==0 ? fieldRandom.Next() : 0,setSeed);
            }
            foreach (var original in bank.Emitters)
            {
                var root=original.MoveHost(galarUnits);
                int birth=checked(start+root.Start);
                // Under the fade request an emitter without the end flag keeps
                // emitting; the others end emission there.
                int emissionEnd=fading && !root.StopsOnFade ? sceneEnd : stop;
                if (birth>=emissionEnd) continue;
                // Emitters sharing a texture still need their own birth streams.
                int stream=TrinityParticles.EmitterStream(bankOffset,ordinal++);
                streams.Add(TrinityParticles.InstanceSeed(unchecked((int)root.Texture(0)),stream));
                ParticleBatch batch;
                batch=new ParticleBatch(bank,root,1,emissionEnd-birth,true,stream,galarUnits,violetMove);
                Schedule(batch,root);
                yield return 0;
                // Invisible parents still supply birth and motion to
                // their children. Drawing the parent adds a solid quad.
                if (root.DrawParticles)
                {
                    foreach (int _ in Images(root)) yield return 0;
                    foreach (int _ in Bind(root,batch,birth)) yield return 0;
                }
                var parentGravity=LaunchGravity(root,mount,cue);
                foreach (var nested in root.Children)
                {
                    var child=nested.MoveHost(galarUnits);
                    if (!child.DrawParticles) continue;
                    // Some secondary splashes use procedural vertices, with
                    // neither a mesh handle nor a vertex-ID billboard shader.
                    // Do not let a missing secondary draw cancel the primary.
                    if (child.Stripe==null && child.Mesh==ulong.MaxValue && child.Primitive==ulong.MaxValue && !programs[child.ShaderIndex].vertex.Inputs.ContainsKey("gl_VertexID"))
                    {
                        Debug.LogWarning("[SV move] Procedural child skipped: "+child.Name);
                        continue;
                    }
                    // A move bank draws at size 1 (Effect.Size), so a field-moved parent's path is known here.
                    var trail=new ParticleBatch(batch,root,child,1,bank,TrinityParticles.UniqueStream(streams,child.Texture(0),bankOffset),fieldSize:1,parentGravity:parentGravity,ride:true,posed:HasHisuiScript);
                    if (trail.Seeds.Length==0) continue;
                    Schedule(trail,child);
                    yield return 0;
                    foreach (int _ in Images(child)) yield return 0;
                    foreach (int _ in Bind(child,trail,birth)) yield return 0;
                }
            }

            bankOffset=checked(bankOffset+programs.Length);

            // An emitter's textures not made yet, one step each (a 1024 x 1024 image takes ~8 ms), before it binds.
            IEnumerable<int> Images(TrinityParticles.Emitter emitter)
            {
                foreach (int slot in programs[emitter.ShaderIndex].fragment.Samplers.Values)
                    if (slot<3 && emitter.Texture(slot)!=ulong.MaxValue)
                    {
                        bool made;
                        EmitterImage(emitter,slot,textures,bank,images,out made);
                        if (made) yield return 0;
                    }
            }

            // One emitter's binding, as steps (BindMeshSteps); the last one finishes the effect and adds it.
            IEnumerable<int> Bind(TrinityParticles.Emitter emitter,ParticleBatch batch,int birth)
            {
                var program=programs[emitter.ShaderIndex];
                program.vertex.CheckMoveLayout(emitter.Stripe,emitter.CameraBox!=null);
                // Child distortion layers sample the battlefield too.
                // Keep the original camera options for ReleaseCamera.
                if (program.fragment.Samplers.ContainsValue(3) && !RequestSceneTextures())
                    throw new InvalidDataException("Missing scene color for "+emitter.Name);
                if (program.fragment.Samplers.ContainsValue(4)) RequestSceneTextures();
                var bundle=TeraHit.IsMount(mount.name) ? PcTeraCrown.SharedShaders : crownPrograms ? crownPrograms : particleShaders;
                var shader=bundle.LoadAsset<Shader>(emitter.ShaderName(key));
                // Existing imported bundles have only the first variant until rebuilt.
                if (!shader && emitter.ShaderVariant!=0) shader=bundle.LoadAsset<Shader>(key+"_"+emitter.ShaderIndex);
                if (!shader || !shader.isSupported) throw new InvalidDataException("Invalid shader "+emitter.Name);
                if (program.fragment.Samplers.Values.Any(slot=>slot>=3)) RequestSceneTextures();
                yield return 0;     // (a shader's first load from the bank's bundle can take ~10 ms on its own)
                var node=new GameObject(emitter.Name,typeof(MeshFilter),typeof(MeshRenderer)) {layer=gameObject.layer};
                node.transform.SetParent(mount,false);
                var renderer=node.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows=renderer.enabled=false;
                // A fading emitter ends when its fade level runs out (FadedOut), or never when it keeps emitting.
                int end=fading && (emitter.FadesOut || !emitter.StopsOnFade) ? sceneEnd : TrinityParticles.MoveEnd(kill,emitter.InfiniteLife,stop,sceneEnd);
                var fx=new Effect {Attachment=key,BankMount=mount,BankSize=programs.Length,Source=emitter,Renderer=renderer,Size=1,Start=birth,Stop=end,EmissionEnd=stop};
                var shape=program.vertex.Inputs.ContainsKey("gl_VertexID") || program.vertex.Inputs.ContainsKey("sysEmitterPluginAttr0") ? null :
                    emitter.Mesh!=ulong.MaxValue ? shapes[emitter.Mesh] : bank.PrimitiveShape(emitter.Primitive);
                foreach (int _ in BindMeshSteps(fx,shader,shape,program,textures,bank,images,batch)) yield return 0;
                if (fading) fx.Program.FadeAge=stop-birth;
                fx.Material.renderQueue=TrinityTimeline.BankQueue(bankOffset,emitter.ShaderIndex,emitter.BlendEnabled);
                if (mount.name=="moon" && emitter.Name=="rim_light") chargeDisk=fx;
                if (fx.Material.HasProperty("_MoveBackdrop")) BindBackdrop(fx);
                else if (distortionCamera && !emitter.DepthTest && fx.Program.Instances==0 &&
                    program.fragment.FieldDecal(emitter.Custom)) BindFieldDecal(fx);
                effects.Add(fx);
                yield return 0;
            }
        }

        readonly List<Transform> bankMounts=new();
        readonly List<int> bankSizes=new();
        readonly List<float> bankDepths=new();

        // Galar draws whole emitter sets farthest first, not in creation
        // order. Dynamax Cannon's side-shot backdrop is created after the
        // beam and lies behind it; creation order drew it over the beam.
        void SortBanksByDepth(Transform eye)
        {
            bankMounts.Clear(); bankSizes.Clear(); bankDepths.Clear();
            foreach (var fx in effects)
            {
                if (!fx.BankMount || bankMounts.Contains(fx.BankMount)) continue;
                bankMounts.Add(fx.BankMount);
                bankSizes.Add(fx.BankSize);
                bankDepths.Add(Vector3.Dot(fx.BankMount.position-eye.position,eye.forward));
            }
            if (bankMounts.Count<2) return;
            var offsets=TrinityTimeline.DepthOffsets(bankDepths.ToArray(),bankSizes.ToArray());
            foreach (var fx in effects)
            {
                if (!fx.BankMount) continue;
                int queue=TrinityTimeline.BankQueue(offsets[bankMounts.IndexOf(fx.BankMount)],fx.Source.ShaderIndex,fx.Source.BlendEnabled);
                if (fx.Material.renderQueue!=queue) fx.Material.renderQueue=queue;
            }
        }

        TrinityTimeline.FeedbackTrack moveFeedback;
        public bool HasMoveFeedback => moveFeedback?.Active==true;
        public Action<float> MoveFeedback;

        void ReleaseMoveColour()
        {
            // Release alongside the post settings before completion can
            // start a second move. OnDestroy may run after its first cue.
            ReleaseHisuiPost();
            hisuiGlow=null;
            GalarUserRate?.Restore();
            GalarTargetRate?.Restore();
            GalarUserRate=GalarTargetRate=null;
            backVisible=false;
            backColour=default;
            galarStencil=default;
            galarBackdrop?.Deselect();
            ReleaseGalarRims();
            galarBackdrop=null;
            GalarTintEnabled=null;
            SetMoveCorrection?.Invoke(null,null);
            SetMoveCorrection=null;
            MoveCorrection=null;
        }

        void UseMoveClips(bool enabled)
        {
            if (!enabled) EndOpening();
            if (!enabled)
            {
                ReleaseSvObjectBlends();
                detachMoveRims?.Invoke();
                detachMoveRims=null;
                foreach (var renderer in starHidden) if (renderer) renderer.forceRenderingOff=false;
                starHidden.Clear();
                MoveFeedback?.Invoke(0);
                MoveFeedback=null;
                EndMovePost();
                EndMoveFade();
                ReleaseMoveColour();
                RestoreMoveShake();
                if (sourceMultiply!=null)
                {
                    sourceMultiply(0,null);
                    sourceMultiply(1,null);
                    sourceMultiply=null;
                }
                // Release the source body before the host renderers are
                // restored, including interruptions between two form cues.
                if (signatureForm) signatureForm.gameObject.SetActive(false);
                signatureForm=null;
                RestoreTeaPartners();
                galarNodeTurns.Clear();
                sourceAttackerPosition=sourceDefenderPosition=null;
                sourceAttackerScale=sourceDefenderScale=null;
                SampleSpin(int.MaxValue);
                if (defender && defenderFacing.HasValue) defender.rotation=defenderFacing.Value;
                if (attacker && originalFacing.HasValue) attacker.rotation=originalFacing.Value;
                if (attacker && attackerScale.HasValue) attacker.localScale=attackerScale.Value;
                if (attacker && attackerOrigin.HasValue) attacker.position=attackerOrigin.Value;
                if (defender && defenderOrigin.HasValue) defender.position=defenderOrigin.Value;
                hideAttacker=hideDefender=hideSecondDefender=starOccluded=false;
                MoveVisibility(true);
            }

            if (!enabled && defender && defenderScale.HasValue) defender.localScale=defenderScale.Value;
            if (!enabled && HasHisuiScript && attacker && attacker!=defender)
                foreach (var native in attacker.GetComponents<PcNativeTakes>()) native.CueDamage(0);
            if (attacker)
                foreach (var skin in attacker.GetComponents<PcBattleModel>())
                {
                    skin.EndLoopAttack();
                    skin.UsingMoveClips=enabled;
                    skin.RootInPlace=enabled && violetMove;
                    skin.StartMoveMotion(0);
                    skin.MoveSpeed=1;
                    if (!enabled) skin.MoveColor(default);
                }
            void UseDefender(Transform actor)
            {
                if (!actor) return;
                if (!enabled)
                    foreach (var native in actor.GetComponents<PcNativeTakes>()) native.CueDamage(0);
                foreach (var skin in actor.GetComponents<PcBattleModel>())
                {
                    skin.EndLoopAttack();
                    skin.UsingMoveClips=enabled;
                    skin.RootInPlace=enabled && violetMove;
                    skin.StartMoveMotion(0);
                    skin.MoveSpeed=1;
                    if (!enabled) skin.MoveColor(default);
                }
            }
            UseDefender(defender);
            UseDefender(secondDefender);
        }

        void PlayReaction(int key,bool hisui=false,bool second=false)
        {
            var actor=second ? secondDefender : defender;
            if (!actor) return;
            moveAction("damage_trigger",second ? 1 : 0);
            foreach (var model in actor.GetComponents<PcBattleModel>())
                if (model.enabled) model.StartReaction(key,hisui);
            foreach (var native in actor.GetComponents<PcNativeTakes>())
                if (native.enabled) native.CueDamage(key,hisui);
        }

        void MoveVisibility(bool visible)
        {
            moveIsolated=!visible;
            // Explicit disappearances are independent of the camera. Violet
            // visits only other battlers and trainers. The caller excludes
            // both bound trainers, including aliases in partner slots.
            foreach (var renderer in moveHidden) if (renderer) renderer.forceRenderingOff=false;
            moveHidden.Clear();
            if (hideAttacker) HideActor(attacker);
            if (hideDefender || starOccluded) HideActor(defender);
            if (hideSecondDefender) HideActor(secondDefender);
            if (hideCast)
                for (int i=1;i<castActors.Length;i++) HideActor(castActors[i]);
            if (!visible && moveBystanders!=null)
                foreach (var other in moveBystanders) HideActor(other);
        }

        void HideActor(Transform other)
        {
            if (!other) return;
            foreach (var renderer in other.GetComponentsInChildren<Renderer>())
            {
                if (renderer.forceRenderingOff) continue;
                moveHidden.Add(renderer);
                renderer.forceRenderingOff=true;
            }
        }

        readonly Dictionary<Camera,Vector3> cameraShakes=new();
        float? shakeFloor;
        Vector3? shotFocus;

        // Title/Battle/CameraShake (as Violet
        // plays it). Each update moves the camera in its own plane by a fresh uniform (x,y) in [-a,a], weighted by
        // sin(pi*t) over the cue. a is ShakeValue, times the Target's size scale under IsAdjustScale. d2 is the SQUARED
        // distance from the camera's look point to the shaken node: no shake when d2 > ShakeDistance, and a falls off
        // linearly from StartAttenRange to EndAttenRange (also compared with d2). Re-rolled per timeline frame (30 Hz).
        Vector3 CameraShake(Camera camera)
        {
            if (moveTrack==null) return Vector3.zero;
            var look=shotFocus ?? camera.transform.position+camera.transform.forward*Vector3.Distance(camera.transform.position,
                moveCenter ? moveCenter.position : camera.transform.position);
            var shake=Vector3.zero;
            var events=moveTrack.Events;
            for (int i=0;i<events.Count;i++)
            {
                var cue=events[i];
                bool fade=cue.Command=="Title/Battle/CameraShakeFade";
                if (!fade && cue.Command!="Title/Battle/CameraShake" || moveFrame<cue.Start || moveFrame>=cue.End) continue;
                // (this runs in beginCameraRendering: a throw there drops the rest of the camera stack - CharaEffectCam, the
                // image effects - for the frame, so a node this battle lacks only skips the cue)
                var node=ViewAnchor(cue.Target,cue.Name("Node"));
                if (!node) continue;
                var offset=cue.Vector("Offset");
                float d2=(node.position+new Vector3(-offset.x,offset.y,offset.z)-look).sqrMagnitude;
                float value=cue.Scalar(fade ? "StartValue" : "ShakeValue");
                float amplitude=TrinityTimeline.ShakeAmplitude(value*(cue.Flag("IsAdjustScale") ? ActorSizeScale(cue.Target) : 1f),
                    fade ? cue.Scalar("EndValue")-value : 0,
                    d2,cue.Scalar("ShakeDistance"),cue.Scalar("StartAttenRange"),cue.Scalar("EndAttenRange"),
                    (moveFrame-cue.Start)/(float)Mathf.Max(1,cue.End-cue.Start));
                if (amplitude==0) continue;
                if (!shakeLogged)
                    Debug.Log($"[SV move] {(stage ? stage.name : "move")}: camera shake from frame {moveFrame}, amplitude {amplitude:0.###} (d2 {d2:0.##})");
                shakeLogged=true;
                uint seed=(uint)(i*0x9E3779B1)^(uint)(moveFrame*0x85EBCA77);
                float Roll() { seed^=seed<<13; seed^=seed>>17; seed^=seed<<5; return (seed&0xffffff)/(float)0x1000000; }
                // Each cue's task sets the camera's shake offset, so the last active cue in track order holds it
                // (parallel size-class tracks repeat a cue; they must not add up).
                shake=camera.transform.right*((Roll()*2-1)*amplitude)+camera.transform.up*((Roll()*2-1)*amplitude);
            }
            return shake;
        }

        void MoveView(Camera camera)
        {
            // Undo last frame's shake first; the shots below set the pose absolutely or keep the previous one.
            UndoSourceCameraShake(camera);
            if (cameraShakes.Remove(camera,out var shaken)) camera.transform.position-=shaken;
            MoveViewPose(camera);
            float shotHeight=camera.transform.position.y;
            var offset=CameraShake(camera);
            camera.transform.position+=offset;
            SourceCameraShake(camera);
            // Shield tests the shaken eye against the ground itself (GalarEyeOffset). No such test turned up along the
            // way of Violet's shake, and Wave Crash's took the eye through the arena floor: the
            // ground was gone for those frames. Lustre departs here and keeps the eye a near plane above the ground for every
            // game's shake. A shot composed below that height keeps its own.
            if (attacker && !(galarUnits && sourceView!=null))
            {
                shakeFloor??=defender ? Mathf.Min(attacker.position.y,DefenderCenter.y) : attacker.position.y;
                float near=camera.nearClipPlane, shake=camera.transform.position.y-shotHeight;
                var lift=Vector3.up*(NatDexMoveMedia.GalarEyeOffset(shotHeight,shake,Mathf.Min(shakeFloor.Value,shotHeight-near),near,true)-shake);
                camera.transform.position+=lift;
                offset+=lift;
            }
            if (offset!=Vector3.zero) cameraShakes[camera]=offset;
            // The effects are drawn through their own copy of the view. Shake moves the eye after that copy was made, and
            // so does Shield's ground check: Thunder Cage writes its eye ten metres below the floor, and its cage was drawn
            // from down there, small and in the wrong place.
            if (camera==battleCamera && (offset!=Vector3.zero || sourceShaken.ContainsKey(camera)))
            {
                ViewBlock(camera);
                if (galarUnits) SortBanksByDepth(camera.transform);
            }
        }

        // The side of a composition target's battler. Violet's flip query reads the
        // actor's battle position, which is 0 for a target that is not a battler.
        bool TargetOnPlayerSide(string target) => target switch
        {
            "ATK"=>moveLocal,
            // Coaching's targets are the user's allies.
            _ when target.StartsWith("DEF",StringComparison.Ordinal)=>moveAlly==moveLocal,
            _=>true
        };

        void HoldView(Camera camera)
        {
            if (lastView.TryGetValue(camera,out var held))
            {
                camera.transform.SetPositionAndRotation(held.position,held.rotation);
                camera.fieldOfView=held.fov;
            }
        }

        // Violet resolves the node at the command. Its script
        // passes the resulting eye, aim, up and lens to
        // the cut; its handler keeps them in four slots.
        // Neither subsequent skeletal motion nor returning a hidden attacker
        // to its battle mark changes that endpoint.
        (Vector3 eye,Quaternion rotation,float lens,float orbit)? compositionEnd;

        static Quaternion? TurnRotation(
            (Cue cue,Transform actor,Transform target,Quaternion start,int axis,float pitch,float yaw) turn,int frame)
        {
            Vector3 delta=turn.target.position-turn.actor.position;
            if (TrinityTimeline.Aim(delta.x,delta.y,delta.z,turn.axis,turn.pitch,turn.yaw) is not { } aim)
                return null;
            return Quaternion.Slerp(turn.start,Quaternion.Euler(aim.pitch,aim.yaw,0),
                TrinityTimeline.Ease(turn.cue.OptionalEase,turn.cue.Start,turn.cue.End,frame));
        }

        (Vector3 eye,Quaternion rotation,float lens,float orbit)? ComposeShot(Cue cue)
        {
            string subject=cue.Name("Target");
            bool flip=TrinityTimeline.CompositionFlip(cue.Flag("CanFlip"),cue.Flag("FlipReverce"),
                TargetOnPlayerSide(subject));
            float yaw=(flip ? 1 : -1)*cue.Scalar("RotateY");
            float pitch=cue.Scalar("RotateX");
            Vector3 offset;
            if (cue.Flag("AutoRotate") && TrinityTimeline.ActorNode(subject))
            {
                // Dragon Cheer addresses an ally across the doubles line.
                // Glaive Rush cuts during a turn, before this update's turn
                // pass. Sample the cue tick without advancing the actor.
                var actor=Actor(subject);
                var basis=actor.rotation;
                foreach (var turn in turns)
                    if (turn.actor==actor && TurnRotation(turn,cue.Start) is { } facing) basis=facing;
                var ray=TrinityTimeline.CompositionActorOffset(
                    new System.Numerics.Quaternion(basis.x,basis.y,basis.z,basis.w),pitch,yaw);
                offset=new Vector3(ray.X,ray.Y,ray.Z);
            }
            else
            {
                // Reattached markers may have acquired a new facing since
                // the last camera key. Unoriented points use the formation.
                (float x,float z)? facingMarker=null;
                if (moveMounts.TryGetValue(subject,out var marker) && marker &&
                    moveOffsets.ContainsKey(marker) && cue.Flag("AutoRotate"))
                {
                    var forward=marker.forward;
                    facingMarker=(forward.x,forward.z);
                }
                var direction=TrinityTimeline.CompositionAxis(OnBoss(subject) ? "ATK" : subject,moveStageAxis.x,moveStageAxis.z,facingMarker);
                var axis=new Vector3(direction.x,0,direction.z);
                offset=Quaternion.AngleAxis(yaw,Vector3.up)*axis*Mathf.Cos(pitch*Mathf.Deg2Rad)
                    -Vector3.up*Mathf.Sin(pitch*Mathf.Deg2Rad);
            }
            var anchor=ViewAnchor(subject,cue.Name("Node"));
            if (!anchor) return null;
            var focus=anchor.position;
            // IsAdjustScale (CompositionCamera: Length; Offset and Target: MinLength
            // and MaxLength) scales the distance by the size scale of the cue's Target actor.
            float sizeScale=cue.Flag("IsAdjustScale") ? ActorSizeScale(subject) : OnBoss(subject) ? raidSize : 1f;
            float lens=TrinityTimeline.CompositionLens(cue.Scalar("fovy"));
            float ratioX=cue.Scalar("RatioX"),ratioY=cue.Scalar("RatioY");
            if (flip) ratioX=1-ratioX;
            var rotation=Quaternion.LookRotation(-offset);
            float orbit;
            if (cue.Command=="Title/Battle/CompositionCamera")
                orbit=cue.Scalar("Length")*sizeScale;
            else
            {
                Vector3 delta;
                if (cue.Command=="Title/Battle/CompositionCameraTarget")
                {
                    var limit=ViewAnchor(cue.Name("LimitTarget"),cue.Name("LimitTargetNode"));
                    delta=limit ? limit.position-focus : Vector3.zero;
                }
                else
                {
                    // Violet mirrors Offset.x, then
                    // rotates it by the actor and adds it to the focus
                    // to form the secondary point, independent of the
                    // camera's last shot and of the length scale.
                    var shift=cue.Vector("Offset");
                    var actor=Actor(subject);
                    delta=actor ? actor.rotation*new Vector3(flip ? shift.x : -shift.x,shift.y,shift.z) : Vector3.zero;
                }
                var local=Quaternion.Inverse(rotation)*delta;
                orbit=TrinityTimeline.CompositionLength(local.x,local.y,local.z,lens,ratioX,ratioY,
                    cue.Scalar("MinRatioX"),cue.Scalar("MaxRatioX"),cue.Scalar("MinRatioY"),cue.Scalar("MaxRatioY"),
                    cue.Scalar("MinLength")*sizeScale,cue.Scalar("MaxLength")*sizeScale);
            }
            var (x,y)=TrinityTimeline.CompositionSlope(ratioX,ratioY,lens);
            var eye=focus+(offset.normalized-rotation*new Vector3(x,y,0))*orbit;
            return (eye,rotation,lens,orbit);
        }

        // The native wait eye is behind the attacker. Its straight interpolation
        // to Violet's frontal shot can bisect a long body (Burning Bulwark).
        // Reuse the opening silhouette, so animation cannot pump the camera,
        // and share the correction across colour, depth and effect passes.
        float ApproachClearance(Matrix4x4 body,Vector3 eye,Quaternion rotation,float lens,float progress,
            Vector3 destination,Quaternion orientation,float finalLens)
        {
            if (approachFrame==Time.frameCount) return approachPull;
            approachFrame=Time.frameCount;
            var current=Matrix4x4.TRS(eye,rotation,Vector3.one).inverse*body;
            var end=Matrix4x4.TRS(destination,orientation,Vector3.one).inverse*body;
            float slope=Mathf.Tan(lens*Mathf.Deg2Rad*.5f);
            float finalSlope=Mathf.Tan(finalLens*Mathf.Deg2Rad*.5f);
            float overflow=0,crop=0,clearance=0;
            float near=battleCamera.nearClipPlane,aspect=battleCamera.aspect;
            foreach (var vertex in silhouettePoints)
            {
                var point=current.MultiplyPoint3x4(vertex);
                overflow=Mathf.Max(overflow,TeraMedia.FramePull(point.x,point.y,point.z,slope,aspect));
                clearance=Mathf.Max(clearance,near-point.z);
                if (destinationCrop.HasValue) continue;
                point=end.MultiplyPoint3x4(vertex);
                crop=Mathf.Max(crop,TeraMedia.FramePull(point.x,point.y,point.z,finalSlope,aspect));
            }
            destinationCrop??=crop;
            return approachPull=TrinityTimeline.ApproachPull(progress,overflow,destinationCrop.Value,clearance);
        }

        // ResetBattleCamera returns to the same fitted stance that opened the move.
        static (Vector3 position,Quaternion rotation,float fov,float orbit)? ShotTarget(Cue cue,
            (Vector3 eye,Quaternion rotation,float lens,float orbit)? goal,(Vector3 position,Quaternion rotation,float fov) stance)=>
            Composition(cue) ? goal : (stance.position,stance.rotation,stance.fov,0);

        static ((Vector3 position,Quaternion rotation,float fov) view,(Vector3 ray,Vector3 up)? look) BlendShot(Cue cue,float t,
            (Vector3 position,Quaternion rotation,float fov) from,(Vector3 ray,Vector3 up)? look,
            (Vector3 position,Quaternion rotation,float fov,float orbit) to)
        {
            var position=Vector3.LerpUnclamped(from.position,to.position,t);
            float fov=Mathf.LerpUnclamped(from.fov,to.fov,t);
            if (!Composition(cue)) return ((position,Quaternion.SlerpUnclamped(from.rotation,to.rotation,t),fov),null);
            // Violet interpolates eye, aim and up independently.
            // Subtracting
            // eye from aim preserves the length of each endpoint's ray.
            var ray=to.rotation*Vector3.forward*to.orbit;
            var up=to.rotation*Vector3.up;
            Quaternion rotation;
            if (look is { } previous)
            {
                ray=Vector3.LerpUnclamped(previous.ray,ray,t);
                up=Vector3.LerpUnclamped(previous.up,up,t);
                rotation=PcBattleFraming.CompositionRotation(ray,up,to.rotation);
            }
            else
            {
                // The host wait view supplies a pose, but no aim point.
                rotation=Quaternion.SlerpUnclamped(from.rotation,to.rotation,t);
                ray=rotation*Vector3.forward*to.orbit;
                up=rotation*Vector3.up;
            }
            return ((position,rotation,fov),(ray,up));
        }

        void MoveViewPose(Camera camera)
        {
            if (teraOpening!=null) { teraOpening.View(camera); return; }
            var normal=saved[camera];
            if (fitMoveOpening && !openingShift.HasValue)
            {
                // The host wait camera can frame only the feet of a tall
                // replacement. Fit the initial stance once so the camera
                // does not chase attack motion before the first SV shot.
                var eye=normal.position;
                var aim=eye+normal.rotation*Vector3.forward;
                FitAppeal(ref eye,ref aim,normal.fov);
                openingShift=eye-normal.position;
                if (violetMove && CameraFit && silhouettePoints.Count>0 &&
                    TryGetComponent<PcBattleModel>(out var model) && model.ActiveSkin)
                    openingBody=model.ActiveSkin.localToWorldMatrix;
            }
            shotFocus=null;
            if (moveShot is Cue cue)
            {
                // A frame-zero composition has no earlier rendered shot.
                // Start its interpolation at the fitted stance as well.
                (Vector3 position,Quaternion rotation,float fov) stance=
                    (normal.position+openingShift.GetValueOrDefault(),normal.rotation,normal.fov);
                if (!shotFrom.TryGetValue(camera,out var from)) from=stance;
                (Vector3 ray,Vector3 up)? look=shotLookFrom.TryGetValue(camera,out var previous) ? previous : null;
                foreach (var (unseen,end,until) in unseenShots)
                    if (ShotTarget(unseen,end,stance) is { } reached)
                        (from,look)=BlendShot(unseen,TrinityTimeline.CompositionWeight(unseen.OptionalEase,unseen.Start,unseen.End,until),
                            from,look,reached);
                if (ShotTarget(cue,compositionEnd,stance) is not { } to)
                {
                    HoldView(camera);
                    goto settled;
                }
                shotRendered=true;
                float t=TrinityTimeline.CompositionWeight(cue.OptionalEase,cue.Start,cue.End,moveFrame);
                var (blended,sight)=BlendShot(cue,t,from,look,to);
                var (position,rotation,_)=blended;
                if (sight is { } seen)
                {
                    lastLook[camera]=seen;
                    shotFocus=position+seen.ray;
                }
                else lastLook.Remove(camera);
                // The charge is above the range joint. Keep its authored rim
                // inside the shot without moving the projectile or changing FOV.
                // Hold until the next camera key so the cut to the beam
                // starts from the last composed pose, even after the rim fades.
                if (chargeDisk!=null && moveFrame>=chargeDisk.Start &&
                    cue.Start<chargeDisk.Start+chargeDisk.Source.Life && Composition(cue) &&
                    cue.Name("Target")=="ATK")
                {
                    var disk=chargeDisk.Renderer.transform;
                    var local=Quaternion.Inverse(rotation)*(disk.position-position);
                    float radius=.5f*disk.lossyScale.y*chargeDisk.Source.InitialScale.y;
                    float lift=TrinityTimeline.ChargeLift(local.y,local.z,radius,Mathf.Lerp(from.fov,to.fov,t));
                    position+=rotation*Vector3.up*lift;
                }
                float lens=Mathf.LerpUnclamped(from.fov,to.fov,t);
                if (firstApproach && openingBody is Matrix4x4 body && t>0 && t<1)
                    position-=rotation*Vector3.forward*ApproachClearance(body,position,rotation,lens,t,to.position,to.rotation,to.fov);
                camera.transform.SetPositionAndRotation(position,rotation);
                camera.fieldOfView=lens;
                lastView[camera]=(camera.transform.position,camera.transform.rotation,camera.fieldOfView);
            }
            else if (fitMoveOpening)
            {
                var view=saved[camera];
                camera.transform.position=view.position+openingShift.GetValueOrDefault();
                lastView[camera]=(camera.transform.position,view.rotation,view.fov);
            }
            settled:
            HoldSourcePose();
            if (sourceView!=null) sourceView(camera);
            if (!ownBody) PcBattleFraming.ClearShot(camera);
            if (camera==battleCamera && moveProps.TryGetValue("StarVehicle",out var vehicle)) StarSightline(camera,vehicle);
            if (camera==battleCamera) ViewBlock(camera);
            // Order after the shot is final; the Galar view is applied here.
            if (camera==battleCamera && galarUnits) SortBanksByDepth(camera.transform);
        }

        readonly List<(Cue cue,PcBattleModel actor,float speed)> moveSpeeds=new();

        readonly List<(Transform node,int start,int end,int axis,float rate,float final,float phase,float turns)> moveShakes=new();
        readonly Dictionary<Transform,(Vector3 origin,Vector3 applied)> shakePositions=new();

        // Shake overlays the scripted path. Undo it before resolving the next
        // frame's anchors, unless the host has already repositioned the actor.
        void RestoreMoveShake()
        {
            foreach (var (node,pose) in shakePositions)
                if (node && node.position==pose.applied) node.position=pose.origin;
            shakePositions.Clear();
        }

        void SampleMoveShake(int frame)
        {
            for (int i=moveShakes.Count-1;i>=0;i--)
            {
                var (node,start,end,axis,rate,final,phase,turns)=moveShakes[i];
                if (!node || frame>=end) { moveShakes.RemoveAt(i); continue; }
                var direction=axis switch {
                    0 or 3=>Vector3.left, 1=>Vector3.up, 2 or 4=>Vector3.forward,
                    _=>throw new InvalidDataException("Unknown move shake axis")
                };
                if (axis>=3) direction=Quaternion.Euler(0,node.eulerAngles.y,0)*direction;
                // Simultaneous channels (e.g. the tea bowl) share one origin.
                var origin=shakePositions.TryGetValue(node,out var previous) ? previous.origin : node.position;
                node.position+=direction*TrinityTimeline.MoveShake(frame,start,end,rate,final,phase,turns);
                shakePositions[node]=(origin,node.position);
            }
        }

        void AdvanceMove()
        {
            if (teraOpening!=null && AdvanceOpening()) return;
            int frame=moveTrack.Tick(elapsed);
            moveFrame=frame;
            int particleTick=moveTrack.ParticleTick(elapsed);
            RestoreMoveShake();
            HoldActors();
            SampleSource(frame);
            // AttachTransform and turns retain the reference across frames.
            foreach (var entry in nativeAnchors)
            {
                var (side,joint)=entry.Key;
                entry.Value.SetPositionAndRotation(nativePosition(side,joint),
                    (cast!=null ? castActors[side] : side==0 ? attacker : side==2 ? secondDefender : defender).rotation);
            }
            elapsed+=Time.deltaTime;
            var events=moveTrack.Events;
            while (nextCue<events.Count && events[nextCue].Start<=frame)
            {
                int index=nextCue++;
                var cue=events[index];
                SampleMoveCurves(cue.Start);
                SampleSpin(cue.Start);
                if (reEmissions.TryGetValue(index,out var replacements))
                    foreach (var replacement in replacements) moveMounts[replacement.name]=replacement;
                if (RaidCue(cue,index)) continue;
                switch (cue.Command)
                {
                    case "Title/Battle/SetCenterPosition":
                        if (cue.Integer("CenterType")==4) moveCenter.position=DefenderCenter;
                        else moveMounts[cue.Target].position=cue.Integer("CenterType")==0
                            ? moveStageCenter : (attacker.position+defender.position)*.5f;
                        break;
                    case "GameObject/AttachTransform":
                        attachments.Add((cue,moveMounts[cue.Target],Anchor(cue)));
                        break;
                    case "GameObject/Shake":
                        moveShakes.Add((Actor(cue.Target),cue.Start,cue.End,cue.ShakeAxis,
                            cue.Scalar("StartRate"),cue.Scalar("EndRate"),cue.Scalar("StartDec"),cue.Scalar("EndDec")));
                        break;
                    case "GameObject/SetLengthScale":
                        var source=Actor(cue.Target);
                        float distance=Vector3.Distance(source.position,Anchor(cue).position);
                        var length=TrinityTimeline.LengthScale(distance,cue.Scalar("BaseLength"),
                            cue.Flag("X"),cue.Flag("Y"),cue.Flag("Z"));
                        var previousScale=source.localScale;
                        MoveTransform(cue,new Vector3(cue.Flag("X") ? length.x : previousScale.x,
                            cue.Flag("Y") ? length.y : previousScale.y,cue.Flag("Z") ? length.z : previousScale.z),true);
                        break;
                    case "GameObject/SetRotationtoTarget":
                        var actor=moveMounts.TryGetValue(cue.Target,out var node) ? node : Actor(cue.Target);
                        if (actor==attacker) originalFacing??=actor.rotation;
                        else if (actor==defender) defenderFacing??=actor.rotation;
                        if (!node) turnedActors.Add(actor);
                        // Resolve instantaneous aiming before a relative roll
                        // on the same tick, as used by Electro Shot’s arcs.
                        if (cue.End-cue.Start<=1)
                        {
                            var delta=Anchor(cue).position-actor.position;
                            if (TrinityTimeline.Aim(delta.x,delta.y,delta.z,cue.Integer("AxisType"),
                                cue.Scalar("OffsetRotateX"),cue.Scalar("OffsetRotateY")) is { } facing)
                                actor.rotation=Quaternion.Euler(facing.pitch,facing.yaw,0);
                            break;
                        }
                        turns.Add((cue,actor,Anchor(cue),actor.rotation,cue.Integer("AxisType"),
                            cue.Scalar("OffsetRotateX"),cue.Scalar("OffsetRotateY")));
                        break;
                    case "Physics/CastRay" when moveMounts.TryGetValue(cue.Target,out var projected):
                        var rayStart=cue.Vector("RayStart");
                        var rayEnd=cue.Vector("RayEnd");
                        var origin=projected.position+projected.rotation*new Vector3(-rayStart.x,rayStart.y,rayStart.z);
                        if (rayEnd.x==0 && rayEnd.z==0 &&
                            TrinityTimeline.ReachesFloor(origin.y,rayEnd.y,moveStageCenter.y))
                            projected.position=new Vector3(origin.x,moveStageCenter.y,origin.z);
                        break;
                    case "GameObject/SetTranslation":
                        if (AtAttachmentOrigin(cue)) break;
                        var pos=cue.Vector("Translation");
                        string targetName=cue.Name("Target");
                        if (targetName=="" && pos==default) break;
                        int mode=pos==default ? 0 : cue.Integer("TransformType");
                        string basisName=TrinityTimeline.TranslationAnchor(cue.Target,targetName,mode);
                        if (basisName=="")
                        {
                            if (pos!=default && mode==2 && moveMounts.TryGetValue(cue.Target,out var relative))
                                MoveTransform(cue,relative.position+relative.rotation*new Vector3(-pos.x,pos.y,pos.z),false);
                            break;
                        }
                        // Double Shock's repeated displacements have no named anchor.
                        // Use the previous key's endpoint, including on skipped ticks.
                        var translationBasis=targetName=="" ? Actor(basisName) : Anchor(cue);
                        bool adjustOffset=targetName!="" && pos!=default && cue.OptionalFlag("IsAdjustScale")==true;
                        var translationOffset=TrinityTimeline.TranslationOffset(pos,adjustOffset,
                            adjustOffset ? ActorSizeScale(basisName) : 1f);
                        var displacement=new Vector3(translationOffset.x,translationOffset.y,translationOffset.z);
                        // A joint supplies the origin, but offsets follow its owner, independent of bone roll.
                        if (pos!=default && mode==2 && (TrinityTimeline.ActorNode(basisName) || basisName=="DEF02"))
                            displacement=Actor(basisName).rotation*displacement;
                        // An actor moves from its own position, without the shift that holds a scaling node.
                        var translationOrigin=translationBasis.position;
                        if (translationBasis==Actor(cue.Target)) translationOrigin-=PivotOffset(translationBasis);
                        MoveTransform(cue,translationOrigin+displacement,false);
                        break;
                    case "GameObject/SetScale":
                        var s=cue.Vector("Scale");
                        MoveTransform(cue,new Vector3(s.x,s.y,s.z),true);
                        break;
                    case "Title/Battle/AdjustScaleTarget":
                        // Violet gives the track's own object the size scale of the named actor; it
                        // applies to the object's scale from then on, whichever order the same-frame keys come in.
                        if (moveMounts.TryGetValue(cue.Target,out var sized)) AdjustMount(sized,ActorSizeScale(cue.Name("Target")));
                        break;
                    case "Title/Battle/AdjustScale":
                        // Violet stores Scale on the track's own object, the same field AdjustScaleTarget sets.
                        if (moveMounts.TryGetValue(cue.Target,out var fixedSize)) AdjustMount(fixedSize,cue.Scalar("Scale"));
                        break;
                    case "GameObject/SetRotationByTarget":
                        var r=cue.Vector("Offset");
                        var rotated=moveMounts[cue.Target];
                        // Trailblaze names the joint directly before attaching
                        // the same effect to that joint in this frame.
                        string reference=cue.Name("Target");
                        Transform basis=null;
                        foreach (var link in events)
                            if (link.Command=="GameObject/AttachTransform" &&
                                TrinityTimeline.RotationAttachment(cue.Start,cue.Target,reference,
                                    link.Start,link.Target,link.Name("Node")))
                            {
                                basis=Anchor(link);
                                break;
                            }
                        basis??=Actor(reference);
                        var offset=new Vector3(r.x,-r.y,-r.z);
                        if (moveOffsets.TryGetValue(rotated,out var priorOffset) && priorOffset.basis==basis && cue.End-cue.Start>1)
                            moveAngles.Add((cue,rotated,basis.rotation*Quaternion.Euler(priorOffset.offset),offset-priorOffset.offset,true));
                        else rotated.rotation=basis.rotation*Quaternion.Euler(offset);
                        moveOffsets[rotated]=(basis,offset);
                        break;
                    case "GameObject/SetRotation":
                        if (cue.Target=="ATK")
                        {
                            originalFacing??=attacker.rotation;
                            attackerOrigin??=attacker.position;
                            turnedActors.Add(attacker);
                            moveSpin=(cue,Anchor(cue.Target,cue.Name("Node")).position,attacker.position,attacker.rotation);
                            break;
                        }
                        var angles=cue.Vector("Rotation");
                        var mount=moveMounts[cue.Target];
                        moveAngles.RemoveAll(x=>x.node==mount);
                        moveAngles.Add((cue,mount,mount.rotation,new Vector3(angles.x,-angles.y,-angles.z),cue.Flag("isRelative")));
                        SampleMoveCurves(cue.Start);
                        break;
                    case "GameObject/SetRotationFront":
                        foreach (var curve in moveCurves)
                            if (!curve.scale && curve.cue.Target==cue.Target && curve.start!=curve.end)
                                curve.node.rotation=Quaternion.LookRotation(curve.end-curve.start);
                        break;
                    case "Title/Battle/CompositionCameraTarget":
                    case "Title/Battle/CompositionCameraOffset":
                    case "Title/Battle/CompositionCamera":
                    case "Title/Battle/ResetBattleCamera":
                        if (hammerOwner)
                        {
                            // The ordinary battle marks are farther apart
                            // than the owner's physical reach. At the cut
                            // line up the strike with the shot's front marker
                            // so the hammer lands in front of the defender.
                            if (!Composition(cue) && attackerOrigin.HasValue)
                            {
                                sourceAttackerPosition=null;
                                attacker.position=attackerOrigin.Value;
                            }
                            else if (Composition(cue) && cue.Name("Target")=="DEF" && !attackerOrigin.HasValue)
                            {
                                attackerOrigin=attacker.position;
                                var reach=Anchor("ATK","eff_attack02");
                                sourceAttackerPosition=attacker.position+Vector3.ProjectOnPlane(Anchor(cue).position-reach.position,Vector3.up);
                                attacker.position=sourceAttackerPosition.Value;
                            }
                        }
                        if (moveShot is Cue unseen && !shotRendered) unseenShots.Add((unseen,compositionEnd,cue.Start));
                        else unseenShots.Clear();
                        shotRendered=false;
                        shotLookFrom.Clear();
                        foreach (var view in lastLook) shotLookFrom.Add(view.Key,view.Value);
                        shotFrom.Clear();
                        foreach (var view in lastView) shotFrom.Add(view.Key,view.Value);
                        compositionEnd=Composition(cue) ? ComposeShot(cue) : null;
                        firstApproach=moveShot==null && Composition(cue) && cue.Name("Target")=="ATK";
                        moveShot=cue;
                        break;
                    case "Title/Battle/ResetPosition" when TrinityTimeline.DefenderNode(cue.Target):
                        ResetActor(cue,defender,defenderOrigin,defenderFacing);
                        break;
                    case "Title/Battle/ResetPosition" when cue.Target=="ATK":
                        ResetActor(cue,attacker,attackerOrigin,originalFacing);
                        break;
                    case "Model/SetVisibility" when moveProps.TryGetValue(cue.Target,out var visibleProp):
                        visibleProp.Root.gameObject.SetActive(cue.Flag("Visibility"));
                        break;
                    case "Animation/SetTrigger" when moveProps.TryGetValue(cue.Target,out var animatedProp):
                        animatedProp.Start=cue.Start;
                        break;
                    case "Title/Battle/MigawariVisible":
                        moveAction("substitute",cue.Flag("IsVisible") ? 1 : 0);
                        break;
                    case "Model/SetVisibility" when cue.Target=="ATK":
                        hideAttacker=!cue.Flag("Visibility");
                        MoveVisibility(!moveIsolated);
                        break;
                    // The target's own visibility track (SV-11: ew0854 hides it 0-70, ew0901 10-160, ew0912 shows it at
                    // 135), kept like the attacker's through camera isolation.
                    case "Model/SetVisibility" when cue.Target is "DEF" or "DEF01":
                        hideDefender=!cue.Flag("Visibility");
                        MoveVisibility(!moveIsolated);
                        break;
                    case "Model/SetVisibility" when cue.Target=="DEF02" && (secondDefender || moveAlly):
                        if (moveAlly) hideDefender=!cue.Flag("Visibility");
                        else hideSecondDefender=!cue.Flag("Visibility");
                        MoveVisibility(!moveIsolated);
                        break;
                    case "Model/SetAllOtherVisibility": MoveVisibility(cue.Flag("Visibility")); break;
                    case "Title/BlendColor/RimBlend" when moveProps.TryGetValue(cue.Target,out var lit):
                        lit.Rim=cue;
                        lit.Reset=null;
                        break;
                    case "Title/BlendColor/ResetRim" when moveProps.TryGetValue(cue.Target,out var unlit):
                        unlit.Reset=cue;
                        break;
                    case "Title/BlendColor/Rim" when cue.Target is "ATK" or "DEF":
                    case "Title/BlendColor/RimBlend" when cue.Target is "ATK" or "DEF":
                    case "Title/BlendColor/ResetRim" when cue.Target is "ATK" or "DEF":
                        ActorRim(cue.Target=="ATK" ? attacker : defender,cue,cue.Command=="Title/BlendColor/ResetRim");
                        break;
                    case "Title/BlendColor/ObjectBlendColor": moveTints[cue.Target]=cue; break;
                    case "Animation/SetMasterSpeed":
                        if (TrinityTimeline.ActorNode(cue.Target))
                            foreach (var skin in Actor(cue.Target).GetComponents<PcBattleModel>())
                                if (skin.enabled) moveSpeeds.Add((cue,skin,cue.Scalar("Speed")));
                        break;
                    case "Title/Battle/AttackMotion":
                        int type=cue.Integer("MotionType");
                        if (hammerOwner) type=TrinityBattleModel.HammerMotion(type);
                        bool targetMotion=cue.Target is "DEF" or "DEF01" || (moveAlly && cue.Target=="DEF02");
                        moveAction(targetMotion ? "ally" : "attack",type);
                        (targetMotion ? defender : attacker).GetComponent<PcBattleModel>()?.StartMoveMotion(type);
                        break;
                    case "Animation/SetBool" when cue.Target=="ATK" && cue.Name("Name")=="loop_attack_bool" && !cue.Flag("Param"):
                        if (attacker.GetComponent<PcBattleModel>() is PcBattleModel rangedActor)
                            recoveryEnd=moveTrack.WithRecovery(frame,rangedActor.ReleaseRange());
                        break;
                    case "Animation/SetTrigger" when cue.Target=="ATK" && cue.Name("Trigger")=="directionattack_trigger":
                        // Stage selection shares the trigger's tick and may
                        // follow it in the file. Never reuse the last stage.
                        var directionKey=events.FirstOrDefault(k=>k.Start==cue.Start && k.Target==cue.Target &&
                            k.Command=="Animation/SetInt" && k.Name("Name")=="directionattack_int");
                        if (directionKey.Command!=null)
                            attacker.GetComponent<PcBattleModel>()?.StartDirectionMotion(directionKey.Integer("Param"));
                        break;
                    case "Animation/SetTrigger" when cue.Target=="ATK" && cue.Name("Trigger")=="to_wait_move_trigger":
                        attacker.GetComponent<PcBattleModel>()?.StartMoveMotion(0);
                        moveAction("resume-idle",0);
                        break;
                    case "Animation/SetTrigger" when cue.Name("Trigger")=="damage_trigger" &&
                        cue.Target is "DEF" or "DEF01" or "DEF02":
                        // SetInt often follows SetTrigger at the same tick.
                        // Resolve both before sampling the defender's pose.
                        var damageKey=events.FirstOrDefault(k=>k.Start==cue.Start && k.Target==cue.Target &&
                            k.Command=="Animation/SetInt" && k.Name("Name")=="damage_int");
                        PlayReaction(damageKey.Command==null ? 1 : damageKey.Integer("Param"),
                            second:cue.Target=="DEF02" && secondDefender);
                        break;
                    case "Animation/SetTrigger": moveAction(cue.Name("Trigger"),0); break;
                    case "Title/Battle/GaugeDispAll": moveAction("all",cue.Flag("IsDisp")?1:0); break;
                    case "Title/Battle/GaugeDisp": moveAction(cue.Target=="DEF02" && secondDefender ? "def2" : "def",cue.Flag("IsDisp")?1:0); break;
                    case "Title/Battle/GaugeDamage":
                        // The host applies all queued HP plate changes in one call.
                        if (!(cue.Target=="DEF02" && secondDefender)) moveAction("damage",0);
                        break;
                    // AtObjectLocation (as in Violet) posts the event at the target's position of that frame instead of
                    // on the moving object. Retain the existing channel mix.
                    case "Particle/Emit" when TeraHit.IsMount(cue.Target):
                        if (moveSounds.TryGetValue(index,out var gemSound)) speakers.Post(gemSound,FindActor(cue.Target),false);
                        break;
                    case "Audio/PostEventAtObject": case "Audio/PostEventAtObjectLocation":
                        if (moveSounds.TryGetValue(index,out var moveSound)) speakers.Post(moveSound,FindActor(cue.Target),cue.Command=="Audio/PostEventAtObjectLocation");
                        break;
                    case "Title/Battle/CameraShake": case "Title/Battle/CameraShakeFade": break;     // (MoveView samples them)
                case "Title/Fade/SetFadeOut": BeginMoveFade(cue,true); break;
                case "Title/Fade/SetFadeIn": BeginMoveFade(cue,false); break;
                // Nothing to undo in this battle: BDSP plays no status idle (a status turns its wait B off), no battler
                // dithers near the camera, and move props and battlers are never culled by stale bounds
                // (updateWhenOffscreen).
                case "Title/Battle/StopSickAnim": case "Title/Battle/SetDitherFade": case "GameObject/DisableCulling": break; // played by MoveView
                // SetAdsorption (in Violet: IsAdsorption to the object's controller) turns the
                // attacker's ground snapping off for a leap and back on (882, 916). BDSP's battlers are never snapped to
                // the ground: their height is the timeline's own translation, so there is nothing to switch.
                // EffectCollision (Add, Check, Remove; 119 moves) gives effects collision shapes against the
                // field's objects. BDSP's arena has none, and no cue reads a hit: each move's reactions come from its own
                // damage_trigger / GaugeDamage cues (117 of the 119; 858 and 908 deal no damage).
                case "GameObject/SetAdsorption": case "Title/EffectCollision/AddEffectCollision":
                case "Title/EffectCollision/CheckHitEffectCollision": case "Title/EffectCollision/RemoveEffectCollision": break;
                    case var other when unplayed.Contains(other) && unplayedSeen.Add(other):
                        Debug.Log($"[SV move] {(stage ? stage.name : "move")}: {other} is not played yet");
                        break;
                }
            }
            // Hit stops belong to one actor. Audio, emitters and camera
            // continue to advance on the move clock while that pose holds.
            for (int i=0;i<moveSpeeds.Count;)
            {
                var (cue,actor,speed)=moveSpeeds[i];
                if (actor) actor.MoveSpeed=TrinityTimeline.AnimationRate(frame,cue.Start,cue.End,speed);
                if (frame>=cue.End || !actor) moveSpeeds.RemoveAt(i);
                else i++;
            }
            MoveFeedback?.Invoke(moveFeedback.Sample(frame));
            SampleMovePost(frame);
            SampleActorRims(frame);
            SampleGalarRim(slot=>slot==0 ? attacker : slot is 1 or 2 ? defender : null);
            SampleMoveFade(frame);
            SampleMoveCurves(frame);
            SampleStar(frame);
            foreach (var prop in moveProps.Values) prop.Pose(frame);
            SampleSourceAttachments();
            SampleSpin(frame);
            // Keep mounts owned by the sequence. Parenting to the Pokemon
            // would strand them on the rig if the battle ended mid-clip.
            foreach (var link in attachments)
                if (frame<link.cue.End)
                    link.mount.SetPositionAndRotation(link.anchor.position,link.anchor.rotation);
            foreach (var hold in castHolds)
                if (hold.anchor) hold.mount.SetPositionAndRotation(hold.anchor.position,attacker.rotation);
            for (int i=0;i<turns.Count;)
            {
                var turn=turns[i];
                if (TurnRotation(turn,frame) is { } facing) turn.actor.rotation=facing;
                // Apply the final pose even when a frame step crossed the
                // entire one-tick aiming cue, then release the transform.
                if (frame>=turn.cue.End) turns.RemoveAt(i);
                else i++;
            }
            KeepActors();
            SampleMoveShake(frame);
            foreach (var tint in moveTints.Values)
            {
                float t=TrinityTimeline.Ease(tint.OptionalEase,tint.Start,tint.End,frame);
                var a=tint.Vector("BeginColor");
                var b=tint.Vector("EndColor");
                var color=Color.LerpUnclamped(new Color(a.x,a.y,a.z,tint.Scalar("BeginAlpha")),
                    new Color(b.x,b.y,b.z,tint.Scalar("EndAlpha")),t);
                DrawSvObjectBlend(Actor(tint.Target),color);
            }
            ViewBlock(battleCamera);
            foreach (var fx in effects) Draw(fx,particleTick);
            if (frame>=moveTrack.Duration && frame>=recoveryEnd)
            {
                MoveVisibility(true);
                if (moveShot is Cue reset && reset.Command=="Title/Battle/ResetBattleCamera" &&
                    openingShift is Vector3 shift && shift.sqrMagnitude>1e-6f &&
                    GetComponent<PcBattleFraming>() is PcBattleFraming framing)
                    foreach (var (camera,view) in lastView)
                        if (camera) framing.KeepReturn(camera,view.position-shift,view.rotation,view.fov,shift);
                // A callback can queue the next effect before Unity destroys this component.
                ReleaseMoveColour();
                moveAction("complete",0);
                if (speakers) speakers.Complete(owned);
                Finish();
            }
        }
    }
}
#endif
