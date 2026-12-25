// PC platform layer: play loose battle scripts on the existing move clock.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        static bool HasGalarRoute(int id)=>NatDexMoveMedia.MaxMove(id) || NatDexMoveMedia.GalarMove(id);

        // Shield uses separate stage offset multipliers for ordinary
        // movement and cameras. The native prefab can be a different species.
        // Resolve both battlers once, never while sampling a camera curve.
        public static Func<int,bool,float> MoveScales(int id,int user,int form,int target,int targetForm,
            Func<int,bool,float> fallback)=>MoveScales(id,user,form,target,targetForm,fallback,null);

        public static Func<int,bool,float> MoveScales(int id,int user,int form,int target,int targetForm,
            Func<int,bool,float> fallback,(int species,int form)[] opponents)
            =>MoveScales(id,user,form,target,targetForm,fallback,opponents,false);

        public static Func<int,bool,float> MoveScales(int id,int user,int form,int target,int targetForm,
            Func<int,bool,float> fallback,(int species,int form)[] opponents,bool link)
        {
            if (!NatDexMoveMedia.GalarMove(id)) return fallback;
            string file=PcMods.ModFilePath("NatDex/Moves/Galar/"+GalarScale.FileName);
            if (string.IsNullOrEmpty(file)) return fallback;
            try
            {
                if (File.Length(file)>GalarScale.MaxBytes) return fallback;
                var data=File.ReadAllBytes(file);
                return new GalarScalePair(data,user,form,target,targetForm,fallback,id==811 ? opponents ?? Array.Empty<(int,int)>() : null,
                    id==752 ? opponents : null) { Link=link }.Get;
            }
            catch (IOException) { return fallback; }
            catch (UnauthorizedAccessException) { return fallback; }
        }

        // Carry the paired reset pose on the existing scale callback so
        // older bindings that supply only scale values remain usable.
        sealed class GalarScalePair
        {
            readonly (float effect,float camera)? first,second;
            readonly Func<int,bool,float> fallback;
            readonly (Vector3 eye,Vector3 aim,float lens)? near,far;

            internal readonly Func<int,int,(Vector3 point,Quaternion facing)?> Mark;
            internal bool Link;
            public GalarScalePair(byte[] data,int user,int form,int target,int targetForm,
                Func<int,bool,float> fallback,(int species,int form)[] opponents,(int species,int form)[] formation)
            {
                first=GalarScale.Find(data,user,form);
                second=GalarScale.Find(data,target,targetForm);
                this.fallback=fallback;
                (Vector3,Vector3,float)? Pose(bool local)
                {
                    if ((formation==null ? GalarScale.ResetView(data,user,form,target,targetForm,local,opponents) :
                        GalarScale.DoublesView(data,formation)) is not {} view) return null;
                    var (a,b,lens)=view;
                    return (new Vector3(a.X,a.Y,a.Z),new Vector3(b.X,b.Y,b.Z),lens);
                }
                near=Pose(true);
                far=Pose(false);
                Mark=(side,slot)=>{
                    var (mon,variant)=formation!=null ? formation[slot] : side==0 ? (user,form) : (target,targetForm);
                    if (GalarScale.BattleMark(data,mon,variant,slot,formation!=null) is not {} mark)
                        return null;
                    var point=mark.position;
                    return (new Vector3(point.X,point.Y,point.Z),Quaternion.Euler(0,mark.yaw,0));
                };
            }
            public (Vector3 eye,Vector3 aim,float lens)? Reset(bool local)=>local ? near : far;

            public float Get(int side,bool camera)
            {
                var scale=side==0 ? first : side==1 ? second : null;
                if (!scale.HasValue) return fallback(side,camera);
                return camera ? scale.Value.camera : scale.Value.effect;
            }
        }

        (Vector3 eye,Vector3 aim,float lens)? galarReset;

        // Each lane has its own instance even when several lanes use the
        // same bank. Parameters on the lane may precede its emit command.
        readonly List<(int frame,Action run)> sourceStarts=new();
        readonly List<(int end,Action<int> sample)> sourceCurves=new();
        int sourceIndex;
        Action<Camera> sourceView;
        Action<int,Color?> sourceMultiply;
        Quaternion? defenderFacing;
        float sourceRoll;
        Vector3? sourceAim;
        PcBattleModel signatureForm,signatureActor;
        NatDexMoveMedia.SignatureClock signatureClock;
        bool galarUnits;
        GameObject[] moveTrainers;
        bool defenderIsOther;
        public void BindMoveTrainers(params GameObject[] models)=>moveTrainers=models;

        // Jungle Healing replaces the arena with its forest. Keep the two
        // visibility tracks independent and restore owned overrides on abort.
        void MoveSceneVisibility(bool arena,bool trainers)
        {
            RestoreHiddenRenderers();
            fieldHidden=!arena;
            void Hide(Renderer r)
            {
                if (!r.enabled || r.forceRenderingOff) return;
                hiddenTrainer.Add(r);
                r.forceRenderingOff=true;
            }
            if (!arena)
                foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>())
                    if (r.gameObject.layer==21 && !r.transform.IsChildOf(stage.transform) &&
                        !r.transform.IsChildOf(attacker) && !r.transform.IsChildOf(defender)) Hide(r);
            if (!trainers && moveTrainers!=null)
                foreach (var model in moveTrainers)
                    if (model)
                        foreach (var r in model.GetComponentsInChildren<Renderer>()) Hide(r);
        }
        Func<int,int,Vector3> sourceNode;
        Func<int,bool,float> sourceScale;

        static bool BeginOriginal(int id,GameObject user,GameObject target,bool local,Action<string,int> action,
            Func<int,int,Vector3> node,Func<int,bool,float> scale,Action<int,Color?> multiply,int damageType,bool release,int hit,int userSizeHint,int targetSizeHint,bool targetless,
            GameObject[] teaSlots=null)
        {
            bool galar=HasGalarRoute(id);
            if (!galar && id is not (>=827 and <=850 or 920)) return false;
            string game=galar ? "Galar" : id==920 ? "ZA" : "Hisui";
            bool max=NatDexMoveMedia.MaxMove(id);
            bool signatureScene=false;
            string key=(max ? "eg" : "ew")+id+(id==800 && release ? "_attack" : "");
            string file=id==920 ? PcMods.ModFilePath($"NatDex/Moves/ZA/{TrinityArchive.Hash(NatDexMoveMedia.LegendsTimeline(id)):x16}.trtml") :
                PcMods.ModFilePath($"NatDex/Moves/{game}/{key}."+(galar ? "bseq" : "wbin"));
            if (string.IsNullOrEmpty(file)) return false;
            string dir=Path.GetDirectoryName(file);
            if (!File.Exists(Path.Combine(dir,"particles.bundle"))) return false;
            // Do this before adding a component. Unity defers destruction
            // until the end of the frame, blocking the SV path on failure.
            // Detach disables the old form before Unity destroys it. Read the
            // same active form as the launch locator, even on the swap frame.
            var attackerModel=user.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
            if (id==920 && !attackerModel) return false;
            int attackerSize=attackerModel?.MoveSize ?? -1;
            int defenderSize=target.GetComponent<PcBattleModel>()?.MoveSize ?? -1;
            if (attackerSize<0) attackerSize=userSizeHint;
            if (defenderSize<0) defenderSize=targetSizeHint;
            (int start,int end,ulong command,ReadOnlyMemory<byte> payload,int group,bool conditional)[] keys=null;
            Dictionary<string,TrinityMotion> signatures=null;
            if (galar)
            {
                try
                {
                    signatures=new Dictionary<string,TrinityMotion>();
                    var owner=user.GetComponent<PcBattleModel>();
                    int[] extraSlots=null;
                    if (teaSlots!=null)
                    {
                        if (!teaSlots.Contains(user) || !teaSlots.Contains(target) ||
                            scale.Target is not GalarScalePair tea || !tea.Reset(local).HasValue) return false;
                        var occupied=Enumerable.Range(0,4).Where(i=>teaSlots[i]).ToArray();
                        if (occupied.Any(i=>!tea.Mark(0,i).HasValue)) return false;
                        extraSlots=occupied.Where(i=>teaSlots[i]!=user && teaSlots[i]!=target).Select(i=>2+i).ToArray();
                    }
                    bool Prepare(string path,bool ownerScript=false)
                    {
                        var candidate=NatDexMoveMedia.GalarPlayback(File.ReadAllBytes(path),id,hit,local,attackerSize,defenderSize,
                            id==802 ? File.ReadAllBytes(Path.Combine(dir,key+"_bomb.bseq")) : null,owner ? owner.Rare : null,extraSlots);
                        foreach (var cue in candidate)
                        {
                            if (cue.conditional) return false;
                            string state=null;
                            if (cue.command==TrinityArchive.Hash("PokemonMotionState")) state=GalarName(cue.payload,4);
                            else if (ownerScript && (cue.command==TrinityArchive.Hash("PokemonMotion") ||
                                cue.command==TrinityArchive.Hash("PokemonAttackMotion")) && BitConverter.ToInt32(cue.payload.Span)==0)
                                state=NatDexMoveMedia.SignatureSlot(BitConverter.ToInt32(cue.payload.Span.Slice(4)));
                            if (state!=null)
                            {
                                if (!owner) return false;
                                if (!signatures.ContainsKey(state))
                                {
                                    var clip=owner.SignatureClip(dir,state);
                                    if (clip==null) return false;
                                    signatures.Add(state,clip);
                                }
                            }
                            if (cue.command==TrinityArchive.Hash("ModelFollowPokeNodeName") ||
                                cue.command==TrinityArchive.Hash("ParticleFollowPokeNodeName"))
                            {
                                var actor=BitConverter.ToInt32(cue.payload.Span.Slice(4))==0 ? user : target;
                                if (!actor.GetComponent<PcBattleModel>()?.FollowNode(dir,GalarName(cue.payload,8))) return false;
                            }
                            if (cue.command==TrinityArchive.Hash("ModelCreate") ||
                                cue.command==TrinityArchive.Hash("ModelSetAnimationConfig"))
                                foreach (string resource in NatDexMoveMedia.GalarResources(cue.payload))
                                    if (!NatDexMoveMedia.PropReady(resource,asset=>File.Exists(PropFile(dir,asset)),
                                        asset=>File.ReadAllBytes(PropFile(dir,asset)))) return false;
                            if (cue.command==TrinityArchive.Hash("ParticleCreate"))
                                foreach (string resource in NatDexMoveMedia.GalarResources(cue.payload))
                                    if (!File.Exists(Path.Combine(dir,TrinityArchive.Hash(resource).ToString("x16")+".ptcl"))) return false;
                            if (cue.command is 0x45c4acce6beedd1aUL or 0xbb9ee9aca2e5b1a9UL)
                                foreach (string sound in NatDexMoveMedia.GalarSounds(cue.payload))
                                    if (!File.Exists(Path.Combine(dir,"Audio",NatDexVoice.Hash(sound).ToString("x8")+"_00.wav"))) return false;
                        }
                        keys=candidate;
                        return true;
                    }
                    string special=Path.Combine(dir,key+"_poke_only.bseq");
                    if (owner && owner.OwnsSignature(id) && File.Exists(special))
                    {
                        try { signatureScene=Prepare(special,true); }
                        catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException or OverflowException)
                        {
                            Debug.LogWarning("Skipping incomplete Galar signature "+id+": "+ex.Message);
                        }
                    }
                    if (keys==null && !Prepare(file)) return false;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException)
                {
                    Debug.LogWarning("Unreadable Galar move "+id+": "+ex.Message);
                    return false;
                }
            }
            else if (id!=920)
            {
                bool Ready(string path)
                {
                    try
                    {
                        return File.Exists(path) && NatDexMoveMedia.HisuiReady(
                            NatDexMoveMedia.HisuiCues(File.ReadAllBytes(path)).Select(c=>(c.kind,c.resource)),
                            name=>File.Exists(Path.Combine(dir,name)));
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException)
                    {
                        Debug.LogWarning("Unreadable Hisui move "+Path.GetFileName(path)+": "+ex.Message);
                        return false;
                    }
                }
                string script=attackerModel ? attackerModel.HisuiScript(id) : key;
                string owned=Path.Combine(dir,script+".wbin");
                if (script!=key && Ready(owned))
                {
                    file=owned;
                    signatureScene=true;
                }
                else if (!Ready(file)) return false;
            }
            var player=user.AddComponent<PcMegaSequence>();
            try
            {
                player.galarUnits=galar;
                if (galar) player.sourceMultiply=(side,value)=>{
                    multiply?.Invoke(side,value);
                    var actor=side==0 ? user : target;
                    if (!actor) return;
                    var skin=side==0 && player.signatureForm ? player.signatureForm : actor.GetComponent<PcBattleModel>();
                    if (skin) skin.SetMoveMultiplier(value);
                };
                player.attacker=user.transform;
                player.defender=target.transform;
                // Every occupied slot is a participant in Teatime.
                player.teaFormation=teaSlots;
                player.defenderIsOther=targetless && id!=752;
                player.moveAction=action;
                // The host prefab can be a much smaller species. Prefer
                // the effect joint from the actual imported skeleton.
                player.sourceNode=(side,joint)=>{
                    var participant=side==0 ? user : side==1 || teaSlots==null ? target : teaSlots[side-2];
                    if (joint is 0 or 16 || (!galar && joint==19)) return participant.transform.position;
                    var model=side==0 && player.signatureForm ? player.signatureForm : participant.GetComponent<PcBattleModel>();
                    var points=side==0 ? player.signatureForm ? player.shieldForm : player.shieldOwner :
                        side>=2 && teaSlots!=null ? player.teaPartners[participant.transform].sockets : player.shieldTarget;
                    if (galar && GalarLocators.Name(joint) is string socket)
                    {
                        // An animated GF rig owns its effect bones directly.
                        // For a retargeted body, prefer Shield's attachment
                        // over the alternate game's similarly named locator.
                        if (!model) return node(side,joint==3 ? 15 : joint);
                        Vector3? Point(string key)
                        {
                            if (model.EffectNode(key) is Transform actual && actual) return actual.position;
                            return points?.Point(key);
                        }
                        if (Point(socket) is Vector3 center)
                        {
                            if (joint==7 && Point("EffEye02") is Vector3 other && Point("EffEye03")==null)
                                return (center+other)*.5f;
                            return center;
                        }
                    }
                    string name=joint switch {
                        1=>"eff_attack01",2=>"eff_rangeattack01",3=>"waist",
                        4=>galar ? "eff_overhead01" : "eff_headcenter01",5=>"eff_front01",
                        6=>"eff_headcenter01",7=>"eff_eye01",8=>"eff_mouth01",9=>"eff_horn01",
                        10=>"eff_tail01",11=>"eff_hand01",12=>"eff_hand02",
                        13=>"eff_foot01",14=>"eff_foot02",15=>"eff_center01",_=>null
                    };
                    if (galar && joint is >=30 and <=34)
                    {
                        var actor=side==0 ? user : target;
                        if (points?.Box(joint) is Vector3 bound) return bound;
                        if (joint==30 && model)
                        {
                            var frontPoint=model.EffectNode("EffFront01") ?? model.MoveNode("eff_front01");
                            if (frontPoint) return frontPoint.position;
                        }
                        var skins=model && model.ActiveSkin ? new[]{model.ActiveSkin} : actor.GetComponentsInChildren<SkinnedMeshRenderer>();
                        if (PcBattleFraming.Box(skins,out var box))
                        {
                            var front=actor.transform.forward;
                            var reach=Vector3.Dot(box.extents,new Vector3(Mathf.Abs(front.x),0,Mathf.Abs(front.z)));
                            var point=box.center;
                            if (joint is 30 or 31 or 34) point+=front*reach;
                            if (joint is 33 or 34) point.y=box.min.y;
                            return point;
                        }
                    }
                    var marker=model && name!=null ? model.EffectNode(name) ?? model.MoveNode(name) : null;
                    if (joint==7 && marker && model.MoveNode("eff_eye02") is Transform second && !model.MoveNode("eff_eye03"))
                        return (marker.position+second.position)*.5f;
                    return marker ? marker.position : node(side,joint);
                };
                if (!galar && id!=920) player.nativePosition=node;
                player.sourceScale=scale;
                player.battleCamera=Camera.allCameras.First(c=>c.name=="BattleCamera_Main");
                player.stage=new GameObject(game+" "+id);
                player.particleShaders=PcBundles.Load(Path.Combine(dir,"particles.bundle"));
                if (!player.particleShaders) throw new InvalidDataException("Missing "+game+" shaders");
                var data=galar ? null : File.ReadAllBytes(file);
                // The lanes bind over the frames before the first one (PcMovePlayback.StartWhenBound).
                player.deferBinds=true;
                try
                {
                    if (galar) player.Galar(dir,keys,local,id,signatures,signatureScene);
                    else if (id==920) player.Nihil(dir,data,attackerModel,attackerSize);
                    else
                    {
                        player.Hisui(dir,data,damageType);
                        player.PrepareHisuiLook(dir);
                    }
                }
                finally { player.deferBinds=false; }
                var ordered=player.sourceStarts.OrderBy(x=>x.frame).ToArray();
                player.sourceStarts.Clear();
                player.sourceStarts.AddRange(ordered);
                // Legends Arceus submits shake to the active field camera.
                // Its move timelines have no camera clip command
                // (105). Keep the opening battle view for attacks too.
                if (id==920) player.FieldOrbit(dir,local);
                else if (player.HasHisuiScript) player.HisuiCamera();
                player.StartWhenBound(game+" "+id,()=>{
                    if (player.effects.Count==0) throw new InvalidDataException("Empty "+game+" move");
                    player.RegisterCamera();
                    player.UseMoveClips(true);
                    player.Playing=true;
                    Debug.Log($"[SV move] {id} ready, {game}, {player.effects.Count} emitters, {player.moveProps.Count} props, {ordered.Length} keys, signature={signatureScene}");
                });
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SV move] {game} {id} preparation failed: "+ex);
                Destroy(player);
                return false;
            }
        }

        PcBattleModel.ShieldSockets shieldOwner,shieldTarget,shieldForm;
        internal GalarScreen ShieldScreen;
        GalarFollows galarFollows;
        internal GalarMotionRate GalarUserRate,GalarTargetRate;
        readonly GalarRadial shieldRadial=new();
        GalarGlare.Controls shieldGlare;
        internal Func<GalarCorrection> MoveCorrection;
        internal GalarCorrection InitialCorrection;
        internal Action<GalarCorrection?,bool?> SetMoveCorrection;

        void At(int frame,Action run)=>sourceStarts.Add((frame,run));

        void Curve(int start,int end,Action<float> sample)
        {
            if (end<=start) { sample(1); return; }
            sourceCurves.Add((end,f=>sample(Mathf.InverseLerp(start,end,f))));
        }

        readonly Dictionary<Transform,(float x,float y,float z)> sourceOffsets=new();

        Vector3 SourceOffset(Transform root)
        {
            var v=sourceOffsets.GetValueOrDefault(root);
            return new Vector3(v.x,v.y,v.z);
        }

        // Shield's actor, model and particle handlers all construct the same
        // translation task. Absolute keys and the additive channel coexist.
        void SourceShake(Transform root,Transform owner,int start,int end,int axis,
                         float rate,float final,float phase,float turns)
        {
            if ((uint)axis>4) throw new InvalidDataException("Unknown Galar shake axis");
            At(start,()=>Curve(start,end,t=>{
                float value=NatDexMoveMedia.ShakeOffset(rate,final,phase,turns,t);
                sourceOffsets[root]=NatDexMoveMedia.GalarShakeAxis(sourceOffsets.GetValueOrDefault(root),
                    axis,value,axis>=3 ? owner.eulerAngles.y : 0);
            }));
        }

        // The battle system reapplies standing transforms every update.
        // Preserve the last keyed pose between curves. Steel Roller holds
        // the defender compressed until its separate recovery key.
        Vector3? sourceAttackerPosition,sourceDefenderPosition;
        Vector3? sourceAttackerScale,sourceDefenderScale;
        readonly Dictionary<Transform,(Quaternion facing,Vector3 shift)> galarNodeTurns=new();
        GameObject[] teaFormation;
        readonly Dictionary<Transform,(Vector3 origin,Quaternion rotation,Vector3 scale,
            Vector3 point,Quaternion facing,Vector3 fitted,PcBattleModel.ShieldSockets sockets)> teaPartners=new();
        void RestoreTeaPartners()
        {
            foreach (var (actor,pose) in teaPartners)
            {
                if (!actor) continue;
                actor.SetPositionAndRotation(pose.origin,pose.rotation);
                actor.localScale=pose.scale;
            }
            teaPartners.Clear();
            teaFormation=null;
        }

        void HoldSourcePose(bool render=true)
        {
            foreach (var (actor,pose) in teaPartners)
            {
                if (!actor) continue;
                actor.localScale=pose.fitted;
                actor.SetPositionAndRotation(pose.point+(render ? SourceOffset(actor) : Vector3.zero),pose.facing);
            }
            if (sourceAttackerScale.HasValue && attacker) attacker.localScale=sourceAttackerScale.Value;
            if (sourceDefenderScale.HasValue && defender) defender.localScale=sourceDefenderScale.Value;
            // An absolute placement must not erase the shake applied to
            // that same actor after the last timeline update.
            if (sourceAttackerPosition.HasValue && attacker)
                attacker.position=sourceAttackerPosition.Value+(render ? SourceOffset(attacker) : Vector3.zero);
            if (sourceDefenderPosition.HasValue && defender)
                defender.position=sourceDefenderPosition.Value+(render ? SourceOffset(defender) : Vector3.zero);
            foreach (var (actor,pose) in galarNodeTurns)
            {
                if (!actor) continue;
                actor.rotation=pose.facing;
                if (render) actor.position+=pose.shift;
            }
        }

        void SampleSource(int frame)
        {
            HoldSourcePose(false);
            void UpdateCurves(int f)
            {
                for (int i=0;i<sourceCurves.Count;)
                {
                    var curve=sourceCurves[i];
                    curve.sample(f);
                    if (f>=curve.end) sourceCurves.RemoveAt(i);
                    else i++;
                }
            }
            while (sourceIndex<sourceStarts.Count && sourceStarts[sourceIndex].frame<=frame)
            {
                var key=sourceStarts[sourceIndex++];
                UpdateCurves(key.frame);
                key.run();
            }
            if (sourceCurves.Count!=0) UpdateCurves(frame);
            if (signatureActor)
            {
                int hz=moveTrack.TicksPerSecond;
                signatureActor.SeekSignature((float)(signatureClock.Sample(elapsed*hz)/hz));
            }
            ShieldScreen?.Draw();
            // Position tasks own the unrotated mark, even while a turn
            // about EffCenter01 and a translation run concurrently.
            foreach (var (actor,pose) in galarNodeTurns)
                if (actor) actor.position+=pose.shift;
            foreach (var pair in sourceOffsets)
            {
                var root=pair.Key;
                if (!root || root!=attacker && root!=defender && !teaPartners.ContainsKey(root)) continue;
                var origin=root.position;
                var v=pair.Value;
                root.position=origin+new Vector3(v.x,v.y,v.z);
                shakePositions[root]=(origin,root.position);
            }
        }

        void SampleSourceAttachments()
        {
            // Follow after the pose and movement tasks, otherwise a later
            // locator key leaves its model and particles one sample behind.
            galarFollows?.Sample();
            // World-space offsets are applied after movement, follow and
            // scale. Scaling a model must not multiply its held translation.
            foreach (var pair in sourceOffsets)
            {
                var root=pair.Key;
                if (!root || root==attacker || root==defender || teaPartners.ContainsKey(root) || !root.parent || !root.gameObject.activeInHierarchy) continue;
                var v=pair.Value;
                var offset=new Vector3(v.x,v.y,v.z);
                var scale=root.parent.lossyScale;
                if (scale.x==0 || scale.y==0 || scale.z==0) continue;
                root.position=root.parent.position+offset;
            }
        }

        Transform SourceBank(string dir,string resource,int start,int end,bool kill=true,bool fade=false)
        {
            if (!NatDexMoveMedia.SafeResource(resource) || start<0 || end<start || end>moveTrack.Duration)
                throw new InvalidDataException("Invalid particle lane");
            var mount=new GameObject(Path.GetFileNameWithoutExtension(resource)).transform;
            mount.SetParent(stage.transform,false);
            // Galar stores both sprite dimensions and emitter travel in cm.
            // A separate child keeps absolute scale keys in script units.
            var emitterRoot=mount;
            if (galarUnits)
            {
                emitterRoot=new GameObject("Centimetres").transform;
                emitterRoot.SetParent(mount,false);
                emitterRoot.localScale=Vector3.one*TrinityParticles.MoveUnit(galarUnits);
            }
            MoveBank(dir,TrinityArchive.Hash(resource).ToString("x16"),emitterRoot,start,end,kill,fade);
            return mount;
        }

        void SourceSound(string dir,string name,int frame,bool adpcm=false)
        {
            var play=PrepareSourceSound(dir,name,adpcm);
            if (play!=null) At(frame,play);
        }

        Action PrepareSourceSound(string dir,string name,bool adpcm)
        {
            Action play=null;
            string stem=NatDexVoice.Hash(name).ToString("x8");
            for (int layer=0;layer<64;layer++)
            {
                string file=Path.Combine(dir,"Audio",stem+"_"+layer.ToString("D2")+(adpcm ? ".wem" : ".wav"));
                if (!File.Exists(file))
                {
                    if (layer==0 && !name.StartsWith("START_",StringComparison.Ordinal)) throw new InvalidDataException("Missing original sound "+name);
                    break;
                }
                var source=MoveSound(file,name.ToUpperInvariant(),!adpcm);
                play+=source.Play;
            }
            return play;
        }

        void SourceAttack(int type)
        {
            moveAction("attack",type);
            attacker.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled)?.StartMoveMotion(type);
        }

        void SourceHit()
        {
            PlayReaction(1);
        }

        void ScaleLane(Transform mount,int start,int end,Vector3 scale,int easing=0,bool relative=false)
        {
            At(start,()=>{
                var from=mount.localScale;
                var to=relative ? Vector3.Scale(from,scale) : scale;
                Curve(start,end,t=>{
                    var value=Vector3.Lerp(from,to,NatDexMoveMedia.ScriptEase(easing,t));
                    mount.localScale=value;
                    if (mount==attacker) sourceAttackerScale=value;
                    else if (mount==defender) sourceDefenderScale=value;
                });
            });
        }

        static string PropFile(string dir,string path) =>
            Path.Combine(dir,TrinityArchive.Hash(path).ToString("x16")+Path.GetExtension(path));

        // The game uses separate scalar, vec3 and flag buffers. Their order
        // is the material's declaration order, including unused parameters.
        MoveProp GalarProp(string dir,string resource,string config,string target)
        {
            var bytes=File.ReadAllBytes(PropFile(dir,resource));
            var model=GfModel.Load(bytes,true);
            var data=new TrinityTable(bytes);
            string folder=resource.Substring(0,resource.LastIndexOf('/')+1);
            var prop=new MoveProp { Galar=true, Root=new GameObject(target).transform };
            prop.Root.SetParent(stage.transform,false);
            var surfaces=new Dictionary<string,Material>();
            var images=new Dictionary<string,Texture2D>();
            foreach (var entry in data.Children(6))
            {
                string name=entry.Text(0);
                string key=TrinityArchive.Hash(folder+name+".bnsh_vsh").ToString("x16");
                var shader=particleShaders.LoadAsset<Shader>("prop_"+key);
                if (!shader) throw new InvalidDataException("Missing Galar shader "+name);
                var mat=Own(new Material(shader));
                surfaces.Add(name,mat);
                mat.SetVector("_Display",new Vector4(QualitySettings.activeColorSpace==ColorSpace.Gamma ? 1 : 0,0,0,0));
                if (mat.HasProperty("_Direction0")) mat.SetVector("_Direction0",(RenderSettings.sun ? -RenderSettings.sun.transform.forward : -battleCamera.transform.forward));
                if (mat.HasProperty("_View12"))
                {
                    var view=battleCamera.worldToCameraMatrix;
                    for (int i=0;i<3;i++) mat.SetVector("_View"+(12+i),view.GetColumn(i));
                }
                foreach (int field in new[]{12,13,14})
                {
                    int index=0;
                    foreach (var param in entry.Children(field))
                    {
                        string uniform=field==14 ? "_Color"+index : (field==12 ? "_Flags" : "_Scalar")+(index/4);
                        int lane=field==14 ? -1 : index%4;
                        index++;
                        if (!mat.HasProperty(uniform)) continue;
                        if (field==14)
                        {
                            var v=param.Floats(1,3);
                            mat.SetVector(uniform,new Vector4((float)v[0],(float)v[1],(float)v[2],0));
                        }
                        else
                        {
                            var v=mat.GetVector(uniform);
                            v[lane]=field==12 ? param.U8(1) : (float)param.Floats(1,1)[0];
                            mat.SetVector(uniform,v);
                        }
                        prop.Inputs[(name,param.Text(0))]=(mat,uniform,lane);
                    }
                }
                int slot=0;
                foreach (var map in entry.Children(11))
                {
                    string uniform="_Map"+slot++;
                    if (!mat.HasProperty(uniform)) continue;
                    string path=folder+data.Name(2,map.Int(1))+".bntx";
                    if (!images.TryGetValue(path,out var tex))
                    {
                        var src=new TrinityTexture(File.ReadAllBytes(PropFile(dir,path)));
                        // The program works in linear light and expects its colour maps decoded. Read as stored, they
                        // came out pale: Jungle Healing's night forest was a grey one.
                        bool decode=src.Srgb && SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf);
                        tex=Own(new Texture2D(src.Width,src.Height,decode ? TextureFormat.RGBAHalf : TextureFormat.RGBA32,true,true));
                        if (decode)
                        {
                            var halves=new ushort[src.Pixels.Length];
                            HalfSamples(src.Pixels,0x05040302,halves,false);
                            tex.SetPixelData(halves,0);
                        }
                        else tex.SetPixelData(src.Pixels,0);
                        tex.wrapMode=map.Text(0).Contains("WRAP") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                        tex.Apply(true,true);
                        images.Add(path,tex);
                    }
                    mat.SetTexture(uniform,tex);
                }
            }
            if (config!=null)
            {
                var clip=File.ReadAllBytes(PropFile(dir,Path.ChangeExtension(config,"gfbanm")));
                var root=new TrinityTable(clip);
                prop.Motion=new TrinityMotion(clip);
                TrinityBattleModel.ReadVisibility(root,prop.Motion,model,true);
                if (root.Has(2))
                foreach (var material in root.Table(2).Children(0))
                foreach (var channel in material.Children(2))
                {
                    if (!prop.Inputs.TryGetValue((material.Text(0),channel.Text(0)),out var binding) || binding.lane<0) continue;
                    int type=channel.U8(1);
                    if (type<1 || type>4 || !channel.Has(2)) continue;
                    var values=channel.Table(2);
                    if (!values.Has(0)) continue;
                    var frames=new float[prop.Motion.Frames];
                    if (type==1) Array.Fill(frames,(float)values.Floats(0,1)[0]);
                    else
                    {
                        int width=type==3 ? 2 : 1;
                        GfModel.SampleUV(frames,values.Elements(type==2 ? 0 : 1,4),type==2 ? null : values.Elements(0,width),width);
                    }
                    prop.MaterialFrame+=frame=>{
                        var v=binding.target.GetVector(binding.uniform);
                        int left=(int)frame;
                        v[binding.lane]=Mathf.Lerp(frames[left],frames[Math.Min(left+1,frames.Length-1)],frame-left);
                        binding.target.SetVector(binding.uniform,v);
                    };
                }
            }
            BindProp(target,model,surfaces,prop,null);
            return prop;
        }

        static string GalarName(ReadOnlyMemory<byte> payload,int offset)
        {
            var bytes=payload.Span.Slice(offset,32);
            int end=bytes.IndexOf((byte)0);
            return System.Text.Encoding.ASCII.GetString(end<0 ? bytes : bytes.Slice(0,end));
        }

        /// <summary>BDSP's period of the day (GameManager.currentPeriodOfDay), installed by the game side.</summary>
        public static Func<int> GalarPeriod;
        static (string Path,DateTime Written,GalarGlare Value) glareFile;

        // The presets are one file for every move. A damaged one costs the glare, never the scenes.
        static GalarGlare ReadGlare(string dir)
        {
            string path=Path.Combine(dir,GalarGlare.FileName);
            var written=File.GetLastWriteTimeUtc(path);
            if (glareFile.Path==path && glareFile.Written==written) return glareFile.Value;
            GalarGlare value=null;
            try { value=GalarGlare.Load(dir); }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                Debug.LogWarning("[Galar] moves play without Shield's glare: "+e.Message);
            }
            glareFile=(path,written,value);
            return value;
        }

        void Galar(string dir,(int start,int end,ulong command,ReadOnlyMemory<byte> payload,int group,bool conditional)[] events,bool local,int id,Dictionary<string,TrinityMotion> signatures,bool signatureScene)
        {
            if (events.Length==0 || events.Any(c=>c.conditional || c.start<0 || c.end<c.start))
                throw new InvalidDataException("Unknown Galar branch");
            if (sourceScale.Target is GalarScalePair pair)
            {
                galarReset=pair.Reset(local);
                var presets=ReadGlare(dir);
                if ((pair.Link ? presets?.LinkBattle() : presets?.FieldBattle(GalarPeriod?.Invoke() ?? 1))
                    is GalarGlare.Profile profile && profile.TryBloom(out _))
                    shieldGlare=new GalarGlare.Controls(profile);
            }
            moveTrack=new TrinityTimeline(checked(events.Max(c=>c.end)+1));
            if (events.Any(c=>c.command==TrinityArchive.Hash("EffSpBackColFlg"))) PrepareGalarBackdrop();
            // Parse the lanes' banks on worker threads before binding (PcMovePlayback.ParseBanks).
            ParseBanks(dir,events.Where(c=>c.command==TrinityArchive.Hash("ParticleCreate"))
                .SelectMany(c=>NatDexMoveMedia.GalarResources(c.payload)).Where(NatDexMoveMedia.SafeResource)
                .Select(r=>TrinityArchive.Hash(r).ToString("x16")));
            var mounts=new Dictionary<int,Transform>();
            var locators=new Dictionary<int,Transform>();
            var props=new Dictionary<int,MoveProp>();
            var rotations=new Dictionary<Transform,Vector3>();
            var origins=new[]{attacker.position,defender.position};
            var facings=new[]{attacker.rotation,defender.rotation};
            // Shield's eye, actor origins and initial yaw are one placement.
            // Coaching pairs allies; its bound actors aren't opposing slots.
            // Teatime supplies its own physical slot order for doubles.
            if (id!=811 && !NatDexMoveMedia.MaxMove(id))
            {
                int userSlot=teaFormation==null ? (local ? 0 : 1) : Array.IndexOf(teaFormation,attacker.gameObject);
                int targetSlot=teaFormation==null ? (local ? 1 : 0) : Array.IndexOf(teaFormation,defender.gameObject);
                if (galarReset.HasValue && sourceScale.Target is GalarScalePair placement &&
                    placement.Mark(0,userSlot) is {} userMark && placement.Mark(1,targetSlot) is {} targetMark)
                {
                    for (int i=0;i<(teaFormation?.Length ?? 0);i++)
                    {
                        if (!teaFormation[i] || i==userSlot || i==targetSlot) continue;
                        var partner=teaFormation[i].transform;
                        var mark=placement.Mark(2+i,i) ?? throw new InvalidDataException("Missing Shield partner placement");
                        float fit=1;
                        var sockets=partner.TryGetComponent<PcBattleModel>(out var body) ? body.ShieldPoints(dir,out fit) : null;
                        teaPartners.Add(partner,(partner.position,partner.rotation,partner.localScale,
                            mark.point,mark.facing,partner.localScale*(sockets==null ? 1 : fit),sockets));
                    }
                    attackerOrigin=origins[0];
                    defenderOrigin=origins[1];
                    originalFacing=facings[0];
                    defenderFacing=facings[1];
                    (origins[0],facings[0])=userMark;
                    (origins[1],facings[1])=targetMark;
                    At(0,()=>{
                        sourceAttackerPosition=origins[0];
                        sourceDefenderPosition=origins[1];
                        galarNodeTurns[attacker]=(facings[0],Vector3.zero);
                        galarNodeTurns[defender]=(facings[1],Vector3.zero);
                        HoldSourcePose(false);
                    });
                }
                else if (id==752) galarReset=null; // Keep legacy Teatime on its host eye and marks.
            }
            galarCameraFloor=Mathf.Min(origins[0].y,origins[1].y);
            PcBattleModel alternate=null;
            Renderer[] originalParts=null;
            bool alternateTrack=false;
            bool hideDefender=false,arenaVisible=true,trainersVisible=true;
            // Keep the host actor in place for gameplay. Stage the source rig
            // before frame zero so even the opening camera uses its joints.
            PcBattleModel exactOwner=null;
            // Not Aura Wheel in the Hangry Mode: Sword and Shield draw both of Morpeko's modes from one model file and colour
            // the second one with an animation this rig does not have, so it showed the Full Belly Mode's fur with the
            // angry face. The battle's own model plays the action instead.
            if (signatureScene && attacker.TryGetComponent<PcBattleModel>(out var signatureOwner) && (id,signatureOwner.MoveForm)!=(783,1) &&
                NatDexMoveMedia.SignatureRig(id,signatureOwner.MoveForm) is int sourceSpecies)
            {
                string body=Path.Combine(dir,$"{sourceSpecies}_{signatureOwner.MoveForm}.lmodel");
                if (File.Exists(body))
                {
                    originalParts=attacker.GetComponentsInChildren<Renderer>(true);
                    var rig=Own(new GameObject("Galar signature"));
                    rig.SetActive(false);
                    rig.transform.SetParent(attacker,false);
                    try
                    {
                        var donor=signatureOwner.StageSignatureForm(rig,signatureOwner.MoveForm,body);
                        var clips=signatures.Keys.ToDictionary(state=>state,state=>donor.SignatureClip(dir,state));
                        if (clips.Count==0 || clips.Values.Any(clip=>clip==null))
                            throw new InvalidDataException("Incomplete signature actions");
                        foreach (var cue in events)
                            if ((cue.command==TrinityArchive.Hash("ModelFollowPokeNodeName") ||
                                 cue.command==TrinityArchive.Hash("ParticleFollowPokeNodeName")) &&
                                BitConverter.ToInt32(cue.payload.Span.Slice(4))==0 &&
                                !donor.FollowNode(dir,GalarName(cue.payload,8)))
                                throw new InvalidDataException("Missing signature attachment");
                        rig.transform.localScale=Vector3.one*donor.SignatureScale(dir);
                        Debug.Log($"[Galar size] move {id}: signature rig world scale x{rig.transform.lossyScale.y:0.###}");
                        signatures=clips;
                        exactOwner=donor;
                        At(0,()=>{
                            signatureForm=donor;
                            rig.SetActive(true);
                            Show();
                        });
                    }
                    catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException or OverflowException or InvalidOperationException)
                    {
                        // A legacy or incomplete layer still has its previously
                        // validated action retargeted to the normal body.
                        Debug.LogWarning($"Skipping Galar signature body {id}: {ex.Message}");
                    }
                }
            }
            if (signatureScene && !exactOwner && attacker.GetComponent<PcBattleModel>() is PcBattleModel ownerModel)
            {
                // Only fit the host if it is the drawn body. A separate
                // signature rig has already accounted for the host transform.
                float ratio=ownerModel.SignatureScale(dir);
                attackerScale=attacker.localScale;
                attacker.localScale=attackerScale.Value*ratio;
                sourceAttackerScale=attacker.localScale;
                Debug.Log($"[Galar size] move {id}: host fit x{ratio:0.###}");
            }
            var scales=new[]{attacker.localScale,defender.localScale};
            // A stage pose is temporary. Defer the world scale until the
            // timeline starts, before resolving the first camera or prop.
            PcBattleModel.ShieldSockets BindShield(Transform actor,int side)
            {
                if (!actor.TryGetComponent<PcBattleModel>(out var body)) return null;
                var read=body.ShieldPoints(dir,out float fit);
                if (read==null || fit==1 || side==0 && signatureScene || side==1 && defenderIsOther) return read;
                var original=scales[side];
                var staged=original*fit;
                scales[side]=staged;
                At(0,()=>{
                    if (side==0)
                    {
                        attackerScale??=original;
                        sourceAttackerScale=staged;
                    }
                    else
                    {
                        defenderScale??=original;
                        sourceDefenderScale=staged;
                    }
                    actor.localScale=staged;
                });
                return read;
            }
            if (exactOwner) shieldForm=exactOwner.ShieldPoints(dir,out _);
            shieldOwner=BindShield(attacker,0);
            shieldTarget=BindShield(defender,1);
            if (signatureScene && id==795 && events.Any(c=>c.command==TrinityArchive.Hash("SpecialChangePokemonFromSimpleParam")))
            {
                var owner=attacker.GetComponent<PcBattleModel>();
                originalParts=attacker.GetComponentsInChildren<Renderer>(true);
                var rig=Own(new GameObject("Move form"));
                rig.SetActive(false);
                rig.transform.SetParent(attacker,false);
                alternate=owner.StageSignatureForm(rig,1);
                shieldForm=alternate.ShieldPoints(dir,out _);
                rig.transform.localScale=Vector3.one*alternate.SignatureScale(dir);
                Debug.Log($"[Galar size] move {id} alternate: rig world scale x{rig.transform.lossyScale.y:0.###}");
            }
            (float r,float g,float b) fade=default;
            float fadeAlpha=0,fadePower=0;
            void Show()
            {
                MoveVisibility(true);
                if (signatureForm && !hideAttacker)
                    foreach (var part in originalParts)
                        if (part && !part.forceRenderingOff)
                        {
                            moveHidden.Add(part);
                            part.forceRenderingOff=true;
                        }
                if (hideDefender) HideActor(defender);
            }
            // SEQ_DEF_POS: 0 attacker, 1 and 2 (DEFTRG) the target, 3/4 the near and far singles slots.
            int SourceSide(int slot)=>slot==2 ? 1 : NatDexMoveMedia.SingleSlot(slot,local);
            Transform ActorAt(int side)=>side switch {
                0=>attacker,1=>defender,
                >=2 and <=5 when teaFormation!=null && teaFormation[side-2]=>teaFormation[side-2].transform,
                _=>throw new InvalidDataException("Unknown Galar participant")
            };
            // SampleSource removes last frame's offset before processing
            // keys. A new relative key still sees the current additive pose.
            Vector3 SubjectNode(int side,int joint)=>sourceNode(side,joint)+SourceOffset(ActorAt(side));
            ShieldScreen=new GalarScreen();
            galarRim=new GalarRim();
            galarFollows=new GalarFollows();
            foreach (var c in events)
            {
                int start=c.start,end=c.end;
                if (ShieldScreen.Add(c.command,c.payload,start,end,At,Curve)) continue;
                if (shieldRadial.Add(c.command,c.payload,start,end,At,Curve)) continue;
                if (shieldGlare?.Add(c.command,c.payload,start,end,At,Curve)==true) continue;
                if (galarRim.Add(c.command,c.payload,start,end,At,Curve)) continue;
                int taskEnd=NatDexMoveMedia.GalarTaskEnd(start,end);
                bool Is(string key)=>TrinityArchive.Hash(key)==c.command;
                int I(int n)=>BitConverter.ToInt32(c.payload.Span.Slice(4*n));
                float F(int n)
                {
                    float value=BitConverter.Int32BitsToSingle(I(n));
                    if (!float.IsFinite(value)) throw new InvalidDataException("Non-finite Galar key");
                    return value;
                }
                Vector3 V(int n)=>new Vector3(F(n),F(n+1),F(n+2));
                Vector3 Relative(int n,bool flip,bool rotate,bool scale,bool camera)
                {
                    var delta=V(n)*.01f;
                    delta.x=-delta.x;
                    if (flip && (I(0)>=2 && teaFormation!=null ? I(0)%2==0 : (I(0)==0)==local)) delta.x=-delta.x;
                    // Node 16 uses the assigned battle slot and its initial yaw.
                    bool slot=I(1)==16;
                    if (rotate)
                    {
                        var facing=slot ? facings[I(0)] : ActorAt(I(0)).rotation;
                        // Shield rotates relative X/Z by the yaw only.
                        delta=Quaternion.AngleAxis(facing.eulerAngles.y,Vector3.up)*delta;
                    }
                    // Shield reads the live joint even for ORIGIN.
                    // Camera field 13 (forceUpdate) does not choose a different mark.
                    var origin=slot ? origins[I(0)] : SubjectNode(I(0),I(1));
                    return origin+delta*(scale ? sourceScale(I(0),camera) : 1);
                }
                // In singles each side's fixed field centre is its original
                // battle mark, even while the actor itself is displaced.
                Vector3 SideCenter(int side,int n,int flags)
                {
                    var delta=V(n)*.01f;
                    if (I(flags)==0 || (side==1)==local) delta.x=-delta.x;
                    if (I(flags+1)!=0)
                    {
                        var axis=Vector3.ProjectOnPlane(origins[1-side]-origins[side],Vector3.up);
                        if (axis.sqrMagnitude>1e-8f) delta=Quaternion.LookRotation(axis)*delta;
                    }
                    return origins[side]+delta;
                }
                if (Is("ModelCreate"))
                {
                    string resource=NatDexMoveMedia.GalarResources(c.payload).Single();
                    if (Path.GetFileName(resource).Contains("locator"))
                    {
                        var marker=new GameObject("Move locator").transform;
                        marker.SetParent(stage.transform,false);
                        locators[c.group]=marker;
                        continue;
                    }
                    string config=events.Where(e=>e.group==c.group && e.start>=start && e.start<=end &&
                        e.command==TrinityArchive.Hash("ModelSetAnimationConfig"))
                        .SelectMany(e=>NatDexMoveMedia.GalarResources(e.payload)).FirstOrDefault();
                    var prop=GalarProp(dir,resource,config,"prop_"+c.group+"_"+start);
                    props[c.group]=prop;
                    galarBackdrop?.Props.Add((c.group,prop.Root));
                    var mount=new GameObject("Model mount").transform;
                    mount.SetParent(stage.transform,false);
                    prop.Root.SetParent(mount,false);
                    locators[c.group]=mount;
                    At(start,()=>{
                        if (config==null) prop.Start=start;
                        prop.Root.gameObject.SetActive(true);
                    });
                    At(GalarModelAttachment.ReleaseAt(start,end),()=>prop.Root.gameObject.SetActive(false));
                }
                else if (Is("ModelSetAnimationConfig") || Is("ModelCahngeAnimationState"))
                {
                    // Every referenced configuration has one entry clip. A
                    // second assignment starts it over (Drum Beating).
                    var prop=props[c.group];
                    At(start,()=>{
                        prop.Start=start;
                        prop.Offset=0;
                        prop.Rate=1;
                    });
                }
                else if (Is("ModelLightDir"))
                {
                    var prop=props[c.group];
                    var rotation=Quaternion.Euler(F(1),-F(2),-F(3));
                    var dirLight=rotation*Vector3.forward;
                    At(start,()=>{
                        foreach (var m in prop.Inputs.Values.Select(x=>x.target).Distinct())
                            if (m.HasProperty("_Direction0")) m.SetVector("_Direction0",dirLight);
                    });
                }
                else if (Is("ModelAutoCameraRotate"))
                {
                    var root=locators[c.group];
                    var offset=new Vector3(-F(1),F(2),F(0))*.01f;
                    At(start,()=>Curve(start,taskEnd,t=>{
                        var view=lastView.GetValueOrDefault(battleCamera,
                            (battleCamera.transform.position,battleCamera.transform.rotation,battleCamera.fieldOfView));
                        root.position=view.Item1+view.Item2*offset;
                    }));
                }
                else if (Is("ModelSpMoveShake") || Is("ParticleSpMoveShake"))
                {
                    // Shake is an independent translation channel. Apply it to
                    // the visual child so an absolute movement key can't erase it.
                    var root=Is("ModelSpMoveShake") ? props[c.group].Root : mounts[c.group].GetChild(0);
                    SourceShake(root,root.parent,start,taskEnd,I(4),F(0),F(1),F(2),F(3));
                }
                else if (Is("ModelSetAnimationSpeed"))
                {
                    var prop=props[c.group];
                    float speed=F(0);
                    if (prop.Motion!=null) At(start,()=>prop.Speed(start,speed));
                }
                else if (Is("ModelVisible"))
                {
                    var root=locators[c.group];
                    At(start,()=>root.gameObject.SetActive(I(0)!=0));
                }
                else if (Is("ModelSetVectorParam") || Is("ModelSetFloatParam"))
                {
                    string Field(int index)=>System.Text.Encoding.ASCII.GetString(c.payload.Span.Slice(index*32,32)).TrimEnd((char)0);
                    if (!props[c.group].Inputs.TryGetValue((Field(0),Field(1)),out var binding)) continue;
                    At(start,()=>{
                        var from=binding.target.GetVector(binding.uniform);
                        Vector4 to=from;
                        if (binding.lane<0) to=V(16);
                        else to[binding.lane]=F(16);
                        Curve(start,taskEnd,t=>{
                            var value=Vector4.Lerp(from,to,t);
                            if (binding.lane>=0)
                            {
                                var current=binding.target.GetVector(binding.uniform);
                                current[binding.lane]=value[binding.lane];
                                value=current;
                            }
                            binding.target.SetVector(binding.uniform,value);
                        });
                    });
                }
                else if (Is("ModelRotate") || Is("ModelRotateOffset"))
                {
                    var root=locators[c.group];
                    var angles=new Vector3(F(0),-F(1),-F(2));
                    At(start,()=>{
                        var from=rotations.GetValueOrDefault(root,root.eulerAngles);
                        var to=Is("ModelRotateOffset") || I(3)!=0 ? from+angles : angles;
                        // Preserve authored revolutions (Octolock exceeds 360 degrees).
                        Curve(start,taskEnd,t=>{
                            var turn=Vector3.Lerp(from,to,NatDexMoveMedia.ScriptEase(I(4),t));
                            rotations[root]=turn;
                            root.rotation=Quaternion.Euler(turn);
                        });
                    });
                }
                else if (Is("ModelMovePosition"))
                {
                    var root=locators[c.group];
                    var delta=new Vector3(-F(0),F(1),F(2))*.01f;
                    At(start,()=>{
                        var from=root.position;
                        var to=(I(3)!=0 ? from : Vector3.zero)+delta;
                        for (int axis=0;axis<3;axis++) if (I(5+axis)==0) to[axis]=from[axis];
                        Curve(start,taskEnd,t=>root.position=Vector3.Lerp(from,to,NatDexMoveMedia.ScriptEase(I(4),t)));
                    });
                }
                else if (Is("ModelScale"))
                    ScaleLane(locators[c.group],start,taskEnd,V(0),I(4),I(3)!=0);
                else if (Is("ParticleMoveRelativeParticle"))
                {
                    var mount=mounts[c.group];
                    var delta=V(1)*.01f;
                    delta.x=-delta.x;
                    At(start,()=>{
                        var basis=mounts[I(0)];
                        var from=mount.position;
                        var to=basis.position+(I(4)!=0 ? basis.rotation*delta : delta);
                        Curve(start,taskEnd,t=>mount.position=Vector3.Lerp(from,to,NatDexMoveMedia.ScriptEase(I(5),t)));
                    });
                }
                else if (Is("ParticleMoveRelativeModel"))
                {
                    if (I(0)<0) continue;
                    var mount=mounts[c.group];
                    var basis=locators[I(0)];
                    At(start,()=>{
                        var from=mount.position;
                        Curve(start,taskEnd,t=>mount.position=Vector3.Lerp(from,basis.position,NatDexMoveMedia.ScriptEase(I(9),t)));
                    });
                }
                else if (Is("ParticleFollowModel") || Is("ModelFollowModel"))
                {
                    bool particle=Is("ParticleFollowModel");
                    if (I(0)<0)
                    {
                        At(start,()=>galarFollows.Set(c.group,particle,null));
                        continue;
                    }
                    var follow=new GalarModelAttachment(c.payload,particle);
                    var mount=particle ? mounts[c.group] : locators[c.group];
                    // A pure locator (e.g. the worm's trail) has no renderer child.
                    var visual=mount.childCount!=0 ? mount.GetChild(0) : null;
                    var basis=locators[I(0)];
                    var anchor=basis;
                    if (props.TryGetValue(I(0),out var owner) &&
                        owner.Bones.TryGetValue(GalarName(c.payload,4),out var joint)) anchor=joint;
                    At(start,()=>{
                        if (visual)
                        {
                            sourceOffsets[visual]=follow.Offset;
                            // Rebinding resets the offset track, including a turn
                            // keyed after an earlier follow (Steel Roller's dust).
                            var turn=follow.Angles;
                            rotations[visual]=new Vector3(turn.x,turn.y,turn.z);
                            visual.localRotation=Quaternion.Euler(rotations[visual]);
                        }
                        galarFollows.Set(c.group,particle,()=>{
                            if (follow.Position) mount.position=anchor.position;
                            if (follow.Rotation) mount.rotation=anchor.rotation;
                            // Shield copies the model scale, independent
                            // of a named bone's animation (Drum Beating).
                            if (follow.OwnerScale) mount.localScale=basis.localScale;
                            else if (follow.JointScale) mount.localScale=anchor.lossyScale;
                        });
                    });
                }
                else if (Is("ParticleCreate"))
                {
                    var resource=NatDexMoveMedia.GalarResources(c.payload).Single();
                    int stop=events.FirstOrDefault(e=>e.group==c.group && e.start>start && e.command==TrinityArchive.Hash("ParticleStop")).start;
                    var mount=SourceBank(dir,resource,start,stop>0 ? Math.Min(stop,end) : end,stop==0);
                    mounts[c.group]=mount;
                    if (stop>0) At(end,()=>mount.gameObject.SetActive(false));
                }
                else if (Is("ParticleMoveSpecialPos"))
                {
                    var mount=mounts[c.group];
                    var to=SideCenter(NatDexMoveMedia.SpecialSide(I(0)),1,4);
                    At(start,()=>{
                        var from=mount.position;
                        Curve(start,taskEnd,t=>mount.position=Vector3.Lerp(from,to,NatDexMoveMedia.ScriptEase(I(6),t)));
                    });
                }
                else if (Is("CameraMoveSpecialPos"))
                {
                    // Shield averages assigned positions and uses
                    // the user's initial yaw (+180 degrees for the far side).
                    // Only the doubles cheer uses the own-side centroid,
                    // with the ally occupying our second participant slot.
                    int side=NatDexMoveMedia.SpecialSide(I(0));
                    var center=side==0 ? (origins[0]+origins[1])*.5f : origins[1];
                    var yaw=Quaternion.Euler(0,facings[0].eulerAngles.y+180*side,0);
                    Vector3 Point(int index)
                    {
                        var v=V(index)*.01f;
                        if (I(8)==0 || (side==0)!=local) v.x=-v.x;
                        return center+(I(9)!=0 ? yaw*v : v);
                    }
                    var eye=Point(1);
                    var aim=Point(4);
                    At(start,()=>SourceCamera(start,taskEnd,eye,aim,F(7),false,I(10)));
                }
                else if (Is("ParticleMoveRelativePoke") || Is("ModelMoveRelativePoke"))
                {
                    bool particle=Is("ParticleMoveRelativePoke");
                    var mount=particle ? mounts[c.group] : locators[c.group];
                    At(start,()=>{
                        var from=mount.position;
                        var to=Vector3.LerpUnclamped(from,Relative(2,I(6)!=0,I(9)!=0,I(7)!=0,false),I(5)*.01f);
                        if (I(12)==0) to.x=from.x;
                        if (I(13)==0) to.y=from.y;
                        if (I(14)==0) to.z=from.z;
                        if (I(7)!=0 && mount.childCount!=0)
                            mount.GetChild(0).localScale=Vector3.one*GalarModelAttachment.VisualScale(particle,sourceScale(I(0),false));
                        if (I(8)!=0)
                        {
                            mount.rotation=I(1)==16 ? facings[I(0)] : ActorAt(I(0)).rotation;
                            rotations[mount]=mount.localEulerAngles;
                        }
                        Curve(start,taskEnd,t=>mount.position=Vector3.Lerp(from,to,NatDexMoveMedia.ScriptEase(I(11),t)));
                    });
                }
                else if (Is("ParticleRotateOffset") || Is("ParticleRotate"))
                {
                    // Shield interpolates the base
                    // and offset as independent, unwrapped Euler vectors.
                    var mount=mounts[c.group];
                    var track=Is("ParticleRotateOffset") ? mount.GetChild(0) : mount;
                    var angle=new Vector3(F(0),-F(1),-F(2));
                    bool relative=I(3)!=0;
                    At(start,()=>{
                        var from=rotations.GetValueOrDefault(track,track.localEulerAngles);
                        Curve(start,taskEnd,t=>{
                            float w=NatDexMoveMedia.ScriptEase(I(4),t);
                            var value=new Vector3(GalarModelAttachment.Turn(from.x,angle.x,relative,w),
                                GalarModelAttachment.Turn(from.y,angle.y,relative,w),
                                GalarModelAttachment.Turn(from.z,angle.z,relative,w));
                            rotations[track]=value;
                            track.localRotation=Quaternion.Euler(value);
                        });
                    });
                }
                else if (Is("ParticleMovePosition"))
                {
                    var mount=mounts[c.group];
                    var delta=new Vector3(-F(0),F(1),F(2))*.01f;
                    At(start,()=>{
                        var from=mount.position;
                        var to=(I(3)!=0 ? from : Vector3.zero)+(I(4)!=0 ? mount.rotation*delta : delta);
                        for (int axis=0;axis<3;axis++) if (I(6+axis)==0) to[axis]=from[axis];
                        Curve(start,taskEnd,t=>mount.position=Vector3.Lerp(from,to,NatDexMoveMedia.ScriptEase(I(5),t)));
                    });
                }
                else if (Is("ParticleRotatePoke") || Is("ModelRotatePoke"))
                {
                    var mount=Is("ModelRotatePoke") ? locators[c.group] : mounts[c.group];
                    At(start,()=>{
                        var delta=SubjectNode(I(0),I(1))-mount.position;
                        if (I(3)==0) delta.y=0;
                        if (delta.sqrMagnitude<1e-8f) return;
                        var from=mount.rotation;
                        var aim=Quaternion.LookRotation(delta)*Quaternion.Euler(0,-F(2),0);
                        Curve(start,taskEnd,t=>mount.rotation=Quaternion.Slerp(from,aim,NatDexMoveMedia.ScriptEase(I(4),t)));
                    });
                }
                else if (Is("ModelFollowPokeNodeName") || Is("ParticleFollowPokeNodeName") ||
                         Is("ParticleFollowPoke") || Is("ModelFollowPoke"))
                {
                    if (I(0)==0) continue; // The prior follow interval ends at this key.
                    bool named=Is("ModelFollowPokeNodeName") || Is("ParticleFollowPokeNodeName");
                    bool particle=Is("ParticleFollowPoke") || Is("ParticleFollowPokeNodeName");
                    var follow=new GalarAttachment(c.payload,named,particle);
                    var mount=particle ? mounts[c.group] : locators[c.group];
                    Transform visual=particle ? mount.GetChild(0) :
                        props.TryGetValue(c.group,out var prop) ? prop.Root : null;
                    int side=SourceSide(I(1));
                    var actor=ActorAt(side);
                    var marker=named ? (side==0 && exactOwner ? exactOwner : actor.GetComponent<PcBattleModel>())?.FollowNode(dir,GalarName(c.payload,8)) : null;
                    if (named && !marker) throw new InvalidDataException("Missing Galar attachment");
                    var delta=follow.Offset;
                    int until=events.Where(e=>e.group==c.group && e.command==c.command && e.start>start)
                        .Select(e=>e.start).DefaultIfEmpty(moveTrack.Duration).Min();
                    At(start,()=>{
                        // Follow writes the additive position lane,
                        // independent of the owner's scale and orientation.
                        if (visual) sourceOffsets[visual]=delta;
                        Curve(start,until,t=>{
                            var point=named ? marker.position+SourceOffset(actor) : SubjectNode(side,I(2));
                            mount.position=visual ? point : point+new Vector3(delta.x,delta.y,delta.z);
                            // Shield: animated rotation overrides
                            // isRot and adds a quarter-turn to the joint yaw.
                            if (follow.Rotation==GalarAttachment.Orientation.AnimatedJoint)
                                mount.rotation=Quaternion.AngleAxis(-90,Vector3.up)*marker.rotation;
                            else if (follow.Rotation==GalarAttachment.Orientation.Actor) mount.rotation=actor.rotation;
                            if (follow.InheritScale)
                                mount.localScale=Vector3.Scale(actor.localScale,PcBattleModel.Reciprocal(scales[side]));
                        });
                    });
                }
                else if (Is("ParticleScale"))
                    ScaleLane(mounts[c.group],start,taskEnd,V(0),I(4),I(3)!=0);
                else if (Is("CameraMovePosition"))
                {
                    At(start,()=>{
                        var view=lastView.GetValueOrDefault(battleCamera,
                            (battleCamera.transform.position,battleCamera.transform.rotation,battleCamera.fieldOfView));
                        Vector3 from=view.Item1;
                        // A legacy reset supplies only a camera direction.
                        // Apply aim offsets at battle depth. A one metre
                        // sightline sends Court Change's lift into the sky.
                        var forward=view.Item2*Vector3.forward;
                        float depth=Vector3.Dot((origins[0]+origins[1])*.5f-from,forward);
                        Vector3 focus=sourceAim ?? from+forward*Mathf.Max(battleCamera.nearClipPlane,depth);
                        Vector3 Point(int first,int enabled,Vector3 previous)
                        {
                            var v=V(first)*.01f;
                            v.x=-v.x;
                            if (I(8)!=0) v+=previous;
                            for (int j=0;j<3;j++) if (I(enabled+j)==0) v[j]=previous[j];
                            return v;
                        }
                        var eye=Point(0,9,from);
                        var aim=Point(3,12,focus);
                        SourceCamera(start,taskEnd,eye,aim,F(6)>0 ? F(6) : view.Item3,false,I(7));
                    });
                }
                else if (Is("CameraCheckGroundFlg"))
                    At(start,()=>galarGroundCheck=I(0)!=0);
                else if (Is("CameraMoveRelativePoke"))
                {
                    At(start,()=>{
                        var eye=Relative(2,I(10)!=0,I(12)!=0,I(11)!=0,true);
                        var aim=Relative(5,I(10)!=0,I(12)!=0,I(11)!=0,true);
                        var view=lastView.GetValueOrDefault(battleCamera,
                            (battleCamera.transform.position,battleCamera.transform.rotation,battleCamera.fieldOfView));
                        var forward=view.Item2*Vector3.forward;
                        float depth=Vector3.Dot((origins[0]+origins[1])*.5f-view.Item1,forward);
                        var focus=sourceAim ?? view.Item1+forward*Mathf.Max(battleCamera.nearClipPlane,depth);
                        // Shield selects eye and aim separately before
                        // applying rate. No extra silhouette or orbit adjustment.
                        for (int axis=0;axis<3;axis++)
                        {
                            eye[axis]=NatDexMoveMedia.GalarAxis(view.Item1[axis],eye[axis],I(9),I(15+axis)!=0);
                            aim[axis]=NatDexMoveMedia.GalarAxis(focus[axis],aim[axis],I(9),I(18+axis)!=0);
                        }
                        SourceCamera(start,taskEnd,eye,aim,F(8),false,I(14));
                    });
                }
                else if (Is("CameraRotateTrg"))
                    At(start,()=>{
                        // Glacial Lance cuts, twists and starts the orbit on
                        // one tick. Capture the cut before the first draw.
                        if (!sourceAim.HasValue || !lastView.TryGetValue(battleCamera,out var view)) return;
                        var aim=sourceAim.Value;
                        var offset=view.Item1-aim;
                        if (offset.sqrMagnitude<1e-8f) return;
                        int degrees=I(0),ease=I(4);
                        if (I(2)!=0 && (I(3)==0)!=local) degrees=-degrees;
                        galarViewEnd=taskEnd;
                        sourceView=camera=>{
                            float t=taskEnd<=start ? 1 : Mathf.InverseLerp(start,taskEnd,moveFrame);
                            var delta=GalarScale.Orbit(offset.x,offset.z,degrees,ease,t);
                            var eye=aim+new Vector3(delta.x,offset.y,delta.z);
                            var rotation=Quaternion.LookRotation(aim-eye);
                            camera.transform.SetPositionAndRotation(eye,rotation*Quaternion.Euler(0,0,sourceRoll));
                            camera.fieldOfView=view.Item3;
                            lastView[camera]=(eye,rotation,view.Item3);
                        };
                    });
                else if (Is("CameraTwist"))
                    At(start,()=>{
                        var from=sourceRoll;
                        var to=(I(1)!=0 ? from : 0)+F(0)*(I(2)!=0 && (I(3)==0)==local ? 1 : -1);
                        Curve(start,taskEnd,t=>sourceRoll=Mathf.Lerp(from,to,NatDexMoveMedia.ScriptEase(I(4),t)));
                    });
                else if (Is("CameraResetFieldAll") || Is("CameraReset"))
                    At(start,()=>SourceCamera(start,taskEnd,default,default,0,false,I(0)));
                else if (alternate && Is("SpecialChangePokemonFromSimpleParam") && I(0)==0 && I(1)==890 && I(2)==1)
                {
                    alternateTrack=true;
                    At(start,()=>{
                        signatureForm=alternate;
                        alternate.gameObject.SetActive(true);
                        Show();
                    });
                }
                else if (alternate && Is("SpecialChangePokemon") && I(0)==0)
                {
                    alternateTrack=false;
                    At(start,()=>{
                        alternate.gameObject.SetActive(false);
                        signatureForm=null;
                        Show();
                    });
                }
                else if ((Is("PokemonMotionState") || signatureScene &&
                    (Is("PokemonMotion") || Is("PokemonAttackMotion")) && NatDexMoveMedia.SignatureSlot(I(1))!=null) && I(0)==0)
                {
                    var skin=alternateTrack ? alternate : exactOwner ? exactOwner : attacker.GetComponent<PcBattleModel>();
                    var state=Is("PokemonMotionState") ? GalarName(c.payload,4) : NatDexMoveMedia.SignatureSlot(I(1));
                    var clip=alternateTrack ? skin.SignatureClip(dir,state) : signatures[state];
                    if (clip==null) throw new InvalidDataException("Missing signature form action "+state);
                    At(start,()=>{
                        signatureActor=skin;
                        signatureClock=new NatDexMoveMedia.SignatureClock(start,skin.MoveSpeed);
                        skin.StartSignature(clip);
                    });
                }
                else if ((Is("PokemonAttackMotion") || Is("PokemonMotion")) && I(0)==0 && I(1) is >=11 and <=21)
                    At(start,()=>moveAction("attack-slot",I(1)));
                else if (Is("PokemonAttackMotion") || (Is("PokemonMotion") && I(0)==0 && I(1) is >=30 and <=42))
                {
                    int motion=I(1);
                    if (motion is 30 or 31) At(start,()=>SourceAttack(motion==30 ? 1 : 3));
                    else if (motion is >=32 and <=42)
                    {
                        // BodyBlow through Guard form the same contiguous
                        // sequence in the attack command and battle animator.
                        At(start,()=>moveAction("attack-slot",motion-32+11));
                    }
                    else throw new InvalidDataException("Unknown Galar attack motion");
                }
                else if (Is("PokemonRotatePoke"))
                {
                    int side=SourceSide(I(0)),other=SourceSide(I(1)),joint=I(2);
                    var actor=ActorAt(side);
                    if (side==0) originalFacing??=actor.rotation;
                    else defenderFacing??=actor.rotation;
                    At(start,()=>{
                        var direction=SubjectNode(other,joint)-actor.position;
                        var from=actor.eulerAngles;
                        float yaw=GalarScale.FaceNode(from.y,direction.x,direction.z,F(3));
                        Curve(start,taskEnd,t=>{
                            float angle=Mathf.Lerp(from.y,yaw,NatDexMoveMedia.ScriptEase(I(4),t));
                            actor.rotation=Quaternion.Euler(from.x,angle,from.z);
                            galarNodeTurns[actor]=(actor.rotation,Vector3.zero);
                        });
                    });
                }
                else if (Is("PokemonRotateNode"))
                {
                    int side=SourceSide(I(0)),joint=I(1);
                    var actor=ActorAt(side);
                    // Shield resolves 0 and 35 to the origin.
                    // 781 turns there, 820 pivots around node 15.
                    if (joint is not (0 or 15 or 35)) throw new InvalidDataException("Unknown Shield rotation joint");
                    if (side==0) { originalFacing??=actor.rotation; attackerOrigin??=actor.position; }
                    else { defenderFacing??=actor.rotation; defenderOrigin??=actor.position; }
                    At(start,()=>{
                        if (side==0) sourceAttackerPosition??=actor.position;
                        else sourceDefenderPosition??=actor.position;
                        var from=actor.eulerAngles;
                        var raw=V(2);
                        bool relative=I(5)!=0,mirror=I(6)!=0 && (side==0)==local;
                        Curve(start,taskEnd,t=>{
                            var pivot=joint==15 ? Quaternion.Inverse(actor.rotation)*(sourceNode(side,joint)-actor.position)
                                : Vector3.zero;
                            var pose=GalarScale.NodeTurn(new System.Numerics.Vector3(from.x,from.y,from.z),
                                new System.Numerics.Vector3(raw.x,raw.y,raw.z),relative,mirror,
                                new System.Numerics.Vector3(pivot.x,pivot.y,pivot.z),NatDexMoveMedia.ScriptEase(I(7),t));
                            var q=pose.rotation;
                            actor.rotation=new Quaternion(q.X,q.Y,q.Z,q.W);
                            galarNodeTurns[actor]=(actor.rotation,new Vector3(pose.shift.X,pose.shift.Y,pose.shift.Z));
                        });
                    });
                }
                else if (Is("PokemonRotate"))
                {
                    var actor=ActorAt(I(0));
                    if (actor==attacker) originalFacing??=actor.rotation;
                    else defenderFacing??=actor.rotation;
                    var angle=new Vector3(F(1),-F(2),-F(3));
                    if (I(5)!=0 && (I(0)==0)==local) angle.y=-angle.y;
                    At(start,()=>{
                        var origin=actor.rotation;
                        var from=I(4)!=0 ? Vector3.zero : origin.eulerAngles;
                        var basis=I(4)!=0 ? origin : Quaternion.identity;
                        // Interpolate angles to retain authored full revolutions.
                        Curve(start,taskEnd,t=>{
                            actor.rotation=basis*Quaternion.Euler(Vector3.Lerp(from,angle,NatDexMoveMedia.ScriptEase(I(6),t)));
                            galarNodeTurns[actor]=(actor.rotation,Vector3.zero);
                        });
                    });
                }
                // As BDSP's EffSpFadeOut/In: the fader's power runs to 1 (out) or 0 (in) at one step per frame of the key;
                // a key of no length lasts FADE_DEFAULT_SYNC, 2 frames. The Galar fade-out carries the colour and alpha
                // (rgb, alpha, then three more words); the fade-in has a single word and keeps them.
                else if (Is("EffSpFadeOut") || Is("EffSpFadeIn"))
                {
                    bool fadeOut=Is("EffSpFadeOut");
                    var colour=fadeOut ? (F(0)/255,F(1)/255,F(2)/255) : default;
                    float alpha=fadeOut ? F(3)/255 : 0;
                    int length=end>start ? end-start : 2;
                    At(start,()=>{
                        if (fadeOut) { fade=colour; fadeAlpha=alpha; }
                        float from=fadePower;
                        Curve(start,start+length,t=>{
                            fadePower=Mathf.Clamp01(fadeOut ? from+t : from-t);
                            SetCutFade(fade,fadePower*fadeAlpha);
                        });
                    });
                }
                // The supplied scripts target the main lens. Keep the
                // secondary-camera commands off the battle picture.
                else if (Is("EffColorCorrectionFlg") && I(1)==0)
                {
                    bool enabled=I(0)!=0;
                    // Each switch reloads the scene channels (as in Shield).
                    At(start,()=>SetMoveCorrection?.Invoke(InitialCorrection,enabled));
                    if (enabled && taskEnd>start) At(taskEnd,()=>SetMoveCorrection?.Invoke(InitialCorrection,false));
                }
                else if (Is("EffColorCorrectionSet") && I(13)==0)
                {
                    var key=GalarCorrection.Parse(c.payload);
                    At(start,()=>{
                        if (MoveCorrection==null) return;
                        var from=MoveCorrection();
                        Curve(start,taskEnd,t=>SetMoveCorrection?.Invoke(
                            from.Sample(key.value,InitialCorrection,key.reset,key.ease,t),null));
                    });
                }
                else if (Is("EffStencilBufferEnable"))
                {
                    var selection=new GalarStencil(c.payload);
                    At(start,()=>galarStencil=selection);
                }
                else if (Is("EffStencilBufferDisable")) At(start,()=>galarStencil=default);
                // Shield binds M_Mask to the scene, independently of the
                // camera's colour correction or BDSP's screen tint.
                else if (Is("EffSpBackColFlg") && I(5)==0)
                {
                    var colour=new Vector4(F(1),F(2),F(3),F(4));
                    bool shown=I(0)!=0;
                    At(start,()=>{ backVisible=shown; backColour=colour; });
                    if (shown && taskEnd>start) At(taskEnd,()=>backVisible=false);
                }
                else if (Is("EffSpBackColSet") && I(4)==0)
                {
                    var colour=new Vector4(F(0),F(1),F(2),F(3));
                    At(start,()=>{
                        var from=backColour;
                        // Shield schedules both colour and opacity for
                        // floor((end-start)/2) tasks on its 30 Hz clock.
                        Curve(start,taskEnd,t=>backColour=Vector4.Lerp(from,colour,t));
                    });
                }
                // BDSP: SetRenderActive on every trainer / SetTerrainChipVisibility.
                else if (Is("TrainerDispAll"))
                    At(start,()=>MoveSceneVisibility(arenaVisible,trainersVisible=I(0)!=0));
                else if (Is("EffDispBg"))
                    At(start,()=>MoveSceneVisibility(arenaVisible=I(0)!=0,trainersVisible));
                else if (Is("PokemonVisibleAll"))
                    At(start,()=>{hideAttacker=hideDefender=I(0)==0;Show();});
                else if (Is("PokemonMotion") && I(0)==1 && I(1)==16) At(start,SourceHit);
                else if (Is("PokemonSetMotionSpeed"))
                    At(start,()=>{
                        var model=I(1)==0 && signatureForm ? signatureForm : (I(1)==0 ? attacker : defender).GetComponent<PcBattleModel>();
                        float speed=I(0)==0 ? F(2) : 1;
                        if (model && model==signatureActor) signatureClock.Rate(start,speed);
                        if (model) model.MoveSpeed=speed;
                        (I(1)==0 ? GalarUserRate : GalarTargetRate)?.Set(speed);
                    });
                else if (Is("PokemonShaderCol"))
                {
                    // The power field is not alpha. Drive the battle entity's
                    // multiplicative colour instead of the reveal overlay.
                    var from=new Color(F(1),F(2),F(3));
                    var to=new Color(F(5),F(6),F(7));
                    At(start,()=>Curve(start,taskEnd,t=>{
                        var factor=Color.Lerp(from,to,t);
                        sourceMultiply?.Invoke(I(0),new Color(NatDexMoveMedia.GalarTint(factor.r),
                            NatDexMoveMedia.GalarTint(factor.g),NatDexMoveMedia.GalarTint(factor.b)));
                    }));
                }
                else if (Is("PokemonScale"))
                {
                    var actor=ActorAt(I(0));
                    if (actor==attacker) attackerScale??=actor.localScale;
                    else defenderScale??=actor.localScale;
                    ScaleLane(actor,start,taskEnd,I(4)!=0 ? V(1) : Vector3.Scale(scales[I(0)],V(1)),I(5),I(4)!=0);
                }
                else if (Is("PokemonMovePosition") || Is("PokemonMoveRelativePoke") || Is("PokemonMoveReset") || Is("PokemonMoveResetAll"))
                {
                    void Travel(int side)
                    {
                        var actor=ActorAt(side);
                        if (actor==attacker) attackerOrigin??=actor.position;
                        else defenderOrigin??=actor.position;
                        At(start,()=>{
                            var from=actor.position;
                            var to=origins[side];
                            // Shield schedules facing and
                            // pivot displacement with the position
                            // reset. #750 turns both actors back over time.
                            bool resetting=Is("PokemonMoveReset") || Is("PokemonMoveResetAll");
                            var initial=actor.rotation;
                            var shift=galarNodeTurns.GetValueOrDefault(actor).shift;
                            int easing=Is("PokemonMoveResetAll") ? I(0) : I(1);
                            if (Is("PokemonMovePosition"))
                            {
                                var delta=V(1)*.01f;
                                if (I(6)==0 || (side==0)!=local) delta.x=-delta.x;
                                if (I(5)!=0) delta=actor.rotation*delta;
                                to=(I(4)!=0 ? from : (origins[0]+origins[1])*.5f)+delta;
                                easing=I(7);
                                // enableElem (fields 8-10): BDSP's PokemonMovePosition keeps the battler's
                                // current value on each axis whose flag is 0 (SetVectorSelectElem).
                                if (c.payload.Length>=44)
                                    for (int axis=0;axis<3;axis++) if (I(8+axis)==0) to[axis]=from[axis];
                            }
                            else if (Is("PokemonMoveRelativePoke"))
                            {
                                easing=I(11);
                                var delta=V(3)*.01f;
                                if (I(7)==0 || (I(1)==0)!=local) delta.x=-delta.x;
                                // Shield: copying a facing and
                                // rotating an offset are independent. Only node 16
                                // uses the original mark instead of the live model.
                                int target=I(1);
                                bool slot=I(2)==16;
                                var facing=slot ? facings[target] : ActorAt(target).rotation;
                                var travel=NatDexMoveMedia.GalarTravelFlags(c.payload.Span);
                                if (travel.rotateOffset) delta=Quaternion.Euler(0,facing.eulerAngles.y,0)*delta;
                                to=(slot ? origins[target] : SubjectNode(target,I(2)))+delta;
                                for (int axis=0;axis<3;axis++)
                                    to[axis]=NatDexMoveMedia.GalarAxis(from[axis],to[axis],I(6),I(12+axis)!=0);
                                if (travel.copyFacing && target!=side)
                                {
                                    if (actor==attacker) originalFacing??=actor.rotation;
                                    else defenderFacing??=actor.rotation;
                                    actor.rotation=facing;
                                    galarNodeTurns[actor]=(facing,shift);
                                }
                            }
                            Curve(start,taskEnd,t=>{
                                float progress=NatDexMoveMedia.ScriptEase(easing,t);
                                if (resetting)
                                {
                                    actor.rotation=Quaternion.Slerp(initial,facings[side],progress);
                                    galarNodeTurns[actor]=(actor.rotation,shift*(1-progress));
                                }
                                var value=Vector3.Lerp(from,to,progress);
                                actor.position=value;
                                if (side==0) sourceAttackerPosition=value;
                                else sourceDefenderPosition=value;
                            });
                        });
                    }
                    if (Is("PokemonMoveResetAll")) {Travel(0); Travel(1);}
                    // Field 0 is a SEQ_DEF_POS. Glacial Lance names the near
                    // and far singles slots (3, 4) instead of 0 and 1.
                    else Travel(NatDexMoveMedia.SingleSlot(I(0),local));
                }
                else if (Is("PokemonVisible"))
                    At(start,()=>{
                        if (I(0)==0) hideAttacker=I(1)==0;
                        else hideDefender=I(1)==0;
                        Show();
                    });
                // BDSP shows or hides every Pokemon that is neither the attacker nor a target. In a single battle
                // that is the bound opponent only when the move has no foe target.
                else if (Is("PokemonVisibleOther"))
                {
                    if (defenderIsOther) At(start,()=>{hideDefender=I(0)==0;Show();});
                }
                // Shield adds half a turn to flipped X channels.
                // A zero-duration key also writes the channel, e.g. the
                // explicit landing after Thunderous Kick's airborne hold.
                else if (Is("PokemonSpMoveShake"))
                {
                    int side=SourceSide(I(0)),axis=I(5);
                    float half=I(6)!=0 && axis is 0 or 3 && (side==0)==local ? .5f : 0;
                    var actor=ActorAt(side);
                    SourceShake(actor,actor,start,taskEnd,axis,F(1),F(2),F(3)+half,F(4)+half);
                    // Shield iterates the target selector. The
                    // caster already has a separate selector-zero task.
                    if (side==1 && teaFormation!=null)
                        foreach (var partner in teaPartners.Keys)
                        {
                            bool near=Array.IndexOf(teaFormation,partner.gameObject)%2==0;
                            float shift=I(6)!=0 && axis is 0 or 3 && near ? .5f : 0;
                            SourceShake(partner,partner,start,taskEnd,axis,F(1),F(2),F(3)+shift,F(4)+shift);
                        }
                }
                // Both HitBack variants write the additive lane, so a
                // battler reset can move its base without erasing recoil.
                else if (Is("HitBack"))
                {
                    int side=SourceSide(I(0));
                    var actor=ActorAt(side);
                    bool returns=I(1)!=0;
                    At(start,()=>{
                        Debug.Log($"[Galar move] {id}: hit-back on side {side} at frame {start}{(returns ? "" : ", held")}");
                        var from=returns ? Vector3.zero : SourceOffset(actor);
                        Vector3 Back()=>Quaternion.Euler(0,actor.eulerAngles.y,0)*Vector3.back*.6f;
                        var target=Back();
                        Curve(start,start+NatDexMoveMedia.HitBackTicks(returns),t=>{
                            var value=Vector3.Lerp(from,returns ? Back() : target,NatDexMoveMedia.HitBackAmount(returns,t));
                            sourceOffsets[actor]=(value.x,value.y,value.z);
                        });
                    });
                }
                // CameraShake (srate, erate, dec, axis, pos, trg): the same shake on the camera's position offset,
                // its target offset or both (both: the camera moves; position alone: it sways about its target).
                else if (Is("CameraShake"))
                {
                    int axis=I(3);
                    if ((uint)axis>4) throw new InvalidDataException("Unknown Galar camera shake axis");
                    // Shield uses the same translation task with
                    // initial phase zero and no owner rotation callback.
                    At(start,()=>Curve(start,taskEnd,t=>{
                        float value=NatDexMoveMedia.ShakeOffset(F(0),F(1),0,F(2),t);
                        if (I(4)!=0) sourceEyeOffset=NatDexMoveMedia.GalarShakeAxis(sourceEyeOffset,axis,value,0);
                        if (I(5)!=0) sourceAimOffset=NatDexMoveMedia.GalarShakeAxis(sourceAimOffset,axis,value,0);
                    }));
                }
                else if (Is("GaugeDamage")) At(start,()=>moveAction("damage",0));
                else if (Is("GaugeDispAll")) At(start,()=>moveAction("all",I(0)));
                else if (Is("GaugeDisp")) At(start,()=>moveAction("def",I(1)));
                else if (c.command is 0x45c4acce6beedd1aUL or 0xbb9ee9aca2e5b1a9UL)
                    SourceSound(dir,NatDexMoveMedia.GalarSounds(c.payload).Single(),start);
            }
        }

        bool galarGroundCheck=true;
        int galarViewEnd;
        float galarCameraFloor;
        (float x,float y,float z) sourceEyeOffset,sourceAimOffset;
        TrinityTimeline.Shake[] zaMoveShakes;
        HisuiShake hisuiShake;
        readonly Dictionary<Camera,(Vector3 offset,Quaternion before,Quaternion after)> sourceShaken=new();
        bool sourceShakeLogged;

        // Each shake task writes its axis into the camera's offset vectors (X negated, the X/Z variants
        // clear the other axis), in registration order. Undone before the next shot is composed.
        void UndoSourceCameraShake(Camera camera)
        {
            if (sourceShaken.Remove(camera,out var last))
            {
                camera.transform.position-=last.offset;
                if (camera.transform.rotation==last.after) camera.transform.rotation=last.before;
            }
        }

        void SourceCameraShake(Camera camera)
        {
            if (hisuiShake!=null)
            {
                // Shield rotates the summed offset by the camera basis.
                // Reuse the same tick on all cameras and undo before composing
                // the next shot, as with the other source shakes.
                var v=hisuiShake.Sample(moveFrame);
                var rotation=camera.transform.rotation;
                var displacement=rotation*new Vector3(-v.X,v.Y,v.Z);
                camera.transform.position+=displacement;
                sourceShaken[camera]=(displacement,rotation,rotation);
                return;
            }
            if (zaMoveShakes!=null)
            {
                var shake=TrinityTimeline.Shake.Translation(zaMoveShakes,moveFrame*.5f);
                var view=camera.transform;
                var offset=view.rotation*new Vector3(-shake.x,shake.y,shake.z);
                view.position+=offset;
                sourceShaken[camera]=(offset,view.rotation,view.rotation);
                return;
            }
            var eye=new Vector3(sourceEyeOffset.x,sourceEyeOffset.y,sourceEyeOffset.z);
            var aim=new Vector3(sourceAimOffset.x,sourceAimOffset.y,sourceAimOffset.z);
            if (!sourceShakeLogged && (eye!=Vector3.zero || aim!=Vector3.zero))
            {
                Debug.Log($"[Galar move] camera shake from frame {moveFrame} (eye {eye.magnitude:0.###} m, target {aim.magnitude:0.###} m)");
                sourceShakeLogged=true;
            }
            var t=camera.transform;
            // The ground check affects the rendered pose only. Preserve the
            // authored eye for the next interpolation and undo with shake.
            if (galarUnits && sourceView!=null)
                eye.y=NatDexMoveMedia.GalarEyeOffset(t.position.y,eye.y,galarCameraFloor,camera.nearClipPlane,galarGroundCheck);
            if (eye==Vector3.zero && aim==Vector3.zero) return;
            float reach=sourceAim.HasValue ? Vector3.Distance(t.position,sourceAim.Value) :
                moveCenter ? Vector3.Distance(t.position,moveCenter.position) : 5;
            var focus=t.position+t.forward*Mathf.Max(reach,.1f)+aim;
            var before=t.rotation;
            t.position+=eye;
            if (aim!=eye) t.rotation=Quaternion.LookRotation(focus-t.position,t.up);
            sourceShaken[camera]=(eye,before,t.rotation);
        }

        void SourceCamera(int start,int end,Vector3 eye,Vector3 aim,float fov,bool fit=true,int easing=0)
        {
            var from=lastView.GetValueOrDefault(battleCamera,
                (battleCamera.transform.position,battleCamera.transform.rotation,battleCamera.fieldOfView));
            bool reset=eye==aim;
            var previousAim=sourceAim;
            if (reset)
            {
                sourceRoll=0;
                if (galarUnits)
                {
                    galarGroundCheck=true;
                    // Drum Beating and Behemoth Blade schedule their pan
                    // before a same-tick reset. Preserve the pan's captured
                    // eye and aim instead of replacing it with the wait view.
                    if (NatDexMoveMedia.GalarResetKeepsTween(start,end,galarViewEnd)) return;
                    // Shield takes a zero lens from the current
                    // camera. A reset before a same-tick pan (Stuff Cheeks)
                    // must seed the placement lens and both endpoints first.
                    if (galarReset is {} placement)
                    {
                        (eye,aim,fov)=placement;
                        reset=false;
                    }
                }
                if (reset)
                {
                    sourceAim=null;
                    if (end<=start)
                        lastView[battleCamera]=(battleCamera.transform.position,battleCamera.transform.rotation,battleCamera.fieldOfView);
                }
            }
            if (galarUnits) galarViewEnd=end;
            // A cut and a pan can share a timestamp. The second command
            // must start at the cut even before Unity renders that frame.
            if (!reset && end<=start)
            {
                sourceAim=aim;
                if (galarUnits) fov=GalarScale.CutLens(fov,from.Item3,sourceView!=null,galarReset?.lens);
                lastView[battleCamera]=(eye,Quaternion.LookRotation(aim-eye),fov>0 ? fov : from.Item3);
            }
            sourceView=camera=>{
                var normal=saved[camera];
                float t=end<=start ? 1 : NatDexMoveMedia.ScriptEase(easing,Mathf.InverseLerp(start,end,moveFrame));
                var position=Vector3.Lerp(from.Item1,reset ? normal.position : eye,t);
                // Galar tweens eye and target as independent positions.
                // A rotation slerp misses the target on a moving close-up.
                // A zero FOV holds the prior shot's lens until a reset.
                var rotation=Quaternion.Slerp(from.Item2,reset ? normal.rotation : Quaternion.LookRotation(aim-eye),t);
                if (!reset)
                {
                    sourceAim=previousAim.HasValue ? Vector3.Lerp(previousAim.Value,aim,t) : aim;
                    var direction=sourceAim.Value-position;
                    if (previousAim.HasValue && direction.sqrMagnitude>1e-8f)
                        rotation=Quaternion.LookRotation(direction);
                }
                float lens=Mathf.Lerp(from.Item3,reset ? normal.fov : fov>0 ? fov : from.Item3,t);
                if (fit)
                {
                    var focus=position+rotation*Vector3.forward;
                    FitAppeal(ref position,ref focus,lens);
                }
                camera.transform.SetPositionAndRotation(position,rotation*Quaternion.Euler(0,0,sourceRoll));
                camera.fieldOfView=lens;
                lastView[camera]=(Vector3.Lerp(from.Item1,reset ? normal.position : eye,t),rotation,lens);
            };
        }

        // Nihil Light leaves the field camera under player control. Hold
        // the opening azimuth and track the local trainer even on enemy
        // turns. Apply the six shake tracks afterwards in camera space.
        void FieldOrbit(string dir,bool local)
        {
            string file=Path.Combine(dir,NatDexMoveMedia.ZaFieldOrbit.FileName);
            if (!File.Exists(file)) return;
            var facing=Vector3.ProjectOnPlane(battleCamera.transform.forward,Vector3.up).normalized;
            if (facing==Vector3.zero) return;
            NatDexMoveMedia.ZaFieldOrbit orbit;
            try
            {
                using var input=new BinaryReader(File.OpenRead(file));
                orbit=NatDexMoveMedia.ZaFieldOrbit.Read(input);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException)
            {
                Debug.LogWarning("Unreadable Z-A field camera: "+ex.Message);
                return;
            }
            int index=local ? 0 : 1;
            var offset=orbit.EyeOffset(facing.x,facing.z);
            sourceView=camera=>{
                if (moveTrainers==null || index>=moveTrainers.Length || !moveTrainers[index]) return;
                var anchor=moveTrainers[index].transform.position;
                var eye=anchor+new Vector3(offset.x,offset.y,offset.z);
                var aim=anchor+Vector3.up*orbit.LookHeight;
                var rotation=Quaternion.LookRotation(aim-eye);
                sourceAim=aim;
                camera.transform.SetPositionAndRotation(eye,rotation);
                camera.fieldOfView=orbit.Fov;
                lastView[camera]=(eye,rotation,orbit.Fov);
            };
        }

        void Nihil(string dir,byte[] data,PcBattleModel model,int attackerSize)
        {
            var sequence=new TrinityTimeline(data);
            using var input=new BinaryReader(File.OpenRead(Path.Combine(dir,"920.shot")));
            float speed=input.ReadSingle(),life=input.ReadSingle();
            int loop=input.ReadInt32(),count=input.ReadInt32();
            if (!(speed>0 && speed<=1000 && life>0 && life<=30) || loop is <1 or >600 || count!=9)
                throw new InvalidDataException("Invalid Nihil Light projectile");
            var resources=new Dictionary<string,(string file,string sound)>();
            for (int i=0;i<count;i++) resources.Add(input.ReadString(),(input.ReadString(),input.ReadString()));
            float? height=NatDexMoveMedia.ReadBeamShape(input,out float radius);
            ParseBanks(dir,resources.Values.Select(r=>r.file).Where(NatDexMoveMedia.SafeResource).Select(f=>TrinityArchive.Hash(f).ToString("x16")));
            var keys=sequence.Events;
            var shot=keys.Single(c=>c.Command=="Title/Bullet/Shoot");
            var wait=keys.Single(c=>c.Command=="Title/Character/WazaAttackLoopFrame");
            int Tick(int frame)=>TrinityTimeline.ZaAttackTick(frame,wait.Start,loop);
            int fire=Tick(shot.Start);
            int finish=Tick(wait.End);
            // Shake terms that already started run on the field camera clock.
            // The second set only starts after the attack wait has elapsed.
            zaMoveShakes=keys.Where(c=>c.Command=="gfa/FieldCamera/CameraShake").OrderBy(c=>c.Start)
                .Select(c=>new TrinityTimeline.Shake(c,Tick(c.Start)/2-c.Start)).ToArray();
            var mouth=Anchor("ATK",shot.Name("Locator"));
            // The search takes the target's lock, center, then eye before
            // falling back to its origin. Use only the active replacement rig.
            var skin=defender.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
            var native=skin ? null : defender.GetComponentsInChildren<Transform>(true);
            Transform Socket(string name)=>skin ? skin.MoveNode(name) :
                native.FirstOrDefault(t=>string.Equals(t.name.Replace("_",""),name.Replace("_",""),StringComparison.OrdinalIgnoreCase));
            var aimNode=Socket("eff_lockon01") ?? Socket("eff_center01") ?? Socket("loc_eff_eye");
            float floor=Mathf.Min(attacker.position.y,defender.position.y);
            // The attack loop is a wait in the source timeline. Keep the
            // release motion alive after the projectile's lifetime ends.
            int ticks=Mathf.CeilToInt(life*60);
            int stop=fire+ticks;
            moveTrack=new TrinityTimeline(Math.Max(Tick(sequence.Duration),
                Math.Max(stop,finish+Mathf.CeilToInt(model.MoveReleaseDuration*60))));
            Transform Spawn(string name,int start,int end,bool kill=false,bool fadeOnStop=false)
            {
                var res=resources[name];
                var mount=SourceBank(dir,res.file,start,end,kill,fadeOnStop);
                if (res.sound.Length!=0) SourceSound(dir,res.sound,start,true);
                return mount;
            }
            // The bullet and its ending effect share the projectile's scale.
            // Preserve each emitter's own axial multiplier and muzzle offset.
            var beam=Spawn("bullet",fire,stop);
            // Bind the longest possible impact stream up front. Its first tick
            // depends on the firing pose, which is unknown during preparation.
            var contact=resources["impact"];
            var impact=SourceBank(dir,contact.file,fire,stop);
            var sound=contact.sound.Length==0 ? null : PrepareSourceSound(dir,contact.sound,true);
            var fade=Spawn("end",stop,moveTrack.Duration);
            At(fire,()=>{
                // Z-A bullet 321 has no homing or locator sync. The type 4
                // update checks the owner cone, keeping
                // the launch rotation in cone. Only the muzzle FX track the rig.
                var origin=mouth.position;
                var point=radius==0 ? sourceNode(1,15) : aimNode ? aimNode.position : defender.position;
                var launch=new TrinityTimeline.ZaBeamLaunch((origin.x,origin.y,origin.z),
                    (point.x,point.y,point.z),floor,radius,attackerSize,speed);
                var target=new Vector3(launch.Target.x,launch.Target.y,launch.Target.z);
                var heading=launch.Distance<.01f ? mouth.rotation : Quaternion.LookRotation(target-origin);
                beam.SetPositionAndRotation(origin,heading);
                fade.SetPositionAndRotation(origin,heading);
                impact.SetPositionAndRotation(target,heading);
                foreach (var fx in effects)
                    if (fx.BankMount==impact) fx.Start+=launch.TravelTicks;
                if (launch.TravelTicks<ticks)
                    Curve(fire,fire+launch.TravelTicks,t=>{
                        if (t<1) return;
                        sound?.Invoke();
                        SourceHit();
                        moveAction("damage",0);
                    });
                Curve(fire,moveTrack.Duration,t=>{
                    var size=TrinityTimeline.ZaBeamScale(Math.Min(moveFrame-fire,ticks),speed,height??launch.Distance,attackerSize);
                    beam.localScale=fade.localScale=new Vector3(size.x,size.y,size.z);
                });
            });
            foreach (var cue in keys)
            {
                if (cue.Command=="Particle/Emit")
                {
                    var attach=keys.Single(c=>c.Target==cue.Target && c.Command=="GameObject/AttachTransform");
                    var parent=attach.Name("Target")=="BulletWeakHandle" ? beam : Anchor("ATK",attach.Name("Node"));
                    var scaleKey=keys.FirstOrDefault(c=>c.Target==cue.Target && c.Command=="GameObject/SetScale");
                    var scale=scaleKey.Command==null ? (x:1f,y:1f,z:1f) : scaleKey.Vector("Scale");
                    var translate=keys.FirstOrDefault(c=>c.Target==cue.Target && c.Command=="GameObject/SetTranslation");
                    var pos=translate.Command==null ? default : translate.Vector("Translation");
                    // Unlike the projectile's lifetime, a timeline stop can request a per-emitter
                    // alpha/scale fade. The muzzle and wind banks retain live layers through it.
                    var stopKey=keys.Single(c=>c.Target==cue.Target && c.Command=="Particle/Stop");
                    var window=TrinityTimeline.ParticleStop(Tick(stopKey.Start),moveTrack.Duration,
                        stopKey.Has("Kill") && stopKey.Flag("Kill"),stopKey.Has("Fade") && stopKey.Flag("Fade"));
                    var mount=Spawn(cue.Target,Tick(cue.Start),window.end,window.kill,window.fade);
                    mount.localScale=new Vector3(scale.x,scale.y,scale.z)*sequence.ZaEmissionScale(cue,attackerSize);
                    At(Tick(attach.Start),()=>Curve(Tick(attach.Start),Tick(attach.End),t=>
                        mount.SetPositionAndRotation(parent.position+parent.rotation*new Vector3(-pos.x,pos.y,pos.z),parent.rotation)));
                }
                if (cue.Command=="Title/Character/PlayVirtualAnimation" && cue.Integer("VirtualAnimationID")==47)
                    At(Tick(cue.Start),()=>SourceAttack(10));
                if (cue.Command=="Title/Animation/SetMasterSpeedChara")
                    At(Tick(cue.Start),()=>model.MoveSpeed=cue.Scalar("Speed"));
                if (cue.Command=="BlendColor/RimBlend")
                {
                    var rgb=cue.Vector("Color");
                    var reset=keys.First(c=>c.Command=="BlendColor/ResetRim");
                    int until=keys.Where(c=>c.Command==cue.Command && c.Start>cue.Start)
                        .Select(c=>c.Start).DefaultIfEmpty(reset.End).Min();
                    At(Tick(cue.Start),()=>Curve(Tick(cue.Start),Tick(until),t=>{
                        float frame=moveFrame*.5f-Mathf.Clamp(moveFrame*.5f-wait.Start,0,loop);
                        var weight=frame>=reset.Start ? 1-Mathf.InverseLerp(reset.Start,reset.End,frame)
                            : TrinityTimeline.Ease(cue.OptionalEase,cue.Start,cue.End,frame);
                        DrawRim(new Color(rgb.x,rgb.y,rgb.z),cue.Scalar("RimPower"),cue.Scalar("Intensity"),cue.Scalar("Alpha"),weight);
                    }));
                    if (until==reset.End) At(Tick(until),RestoreRims);
                }
            }
            // Not played, Z-A's real-time battle state (none is in Violet's command registry; read by name and fields):
            // Title/Message/WazaMessageDisp (BDSP's battle prints its own move message), Title/Character/LockonTarget
            // (the battlers already face each other), Title/Character/WazaChargeFrame (10 is subtracted from
            // chargeFrame, so this move has no initial wait), Title/PokeVoice/OverwriteVoiceProbability (the
            // cry is the battle's own) and Title/AI/AddTag Armor_NoKnockback (no AI or knockback in a turn battle).
            At(finish,model.ReleaseMoveMotion);
        }

        // The standing position a source move returns a battler to, kept for the move's end.
        void HoldOrigin(Transform actor)
        {
            if (actor==attacker) attackerOrigin??=actor.position;
            else defenderOrigin??=actor.position;
        }

        void Place(Transform actor,Vector3 value)
        {
            HoldOrigin(actor);
            actor.position=value;
            if (actor==attacker) sourceAttackerPosition=value;
            else sourceDefenderPosition=value;
        }

        // Legends Arceus asks each battler for a collision radius (0.5 m when it has none). BDSP's
        // models carry no such value: the port uses half the smaller horizontal side of the model's bounds.
        static float ActorRadius(Transform actor)
        {
            var renderers=actor.GetComponentsInChildren<Renderer>();
            if (!PcBattleFraming.Box(renderers,out var bounds)) return .5f;
            return .5f*Mathf.Min(bounds.size.x,bounds.size.z);
        }

        internal bool HasHisuiScript { get; private set; }

        void Hisui(string dir,byte[] data,int damageType)
        {
            HasHisuiScript=true;
            var events=NatDexMoveMedia.HisuiCues(data).ToArray();
            moveTrack=new TrinityTimeline(checked(events.Max(c=>c.end)+1),hisui:true);
            // Parse the lanes' banks on worker threads before binding (PcMovePlayback.ParseBanks).
            ParseBanks(dir,events.Where(c=>c.kind==2 && c.resource!=null && c.resource!="cmn_collision/cmn_collision_dummy.ptcl" &&
                NatDexMoveMedia.SafeResource(c.resource))
                .Select(c=>TrinityArchive.Hash(c.resource).ToString("x16")));
            var actions=NatDexMoveMedia.HisuiActions(events.Select(c=>(c.kind,c.start,
                c.kind is 31 or 32 or 33 or 34 or 37 ? (int)c.body.U8(2) : 0,
                c.kind==37 ? (int)c.body.U8(3) : 0))).ToArray();
            bool authoredHit=actions.Any(c=>c.role==TrinityBattleModel.Role.Damage);
            void StartRange(int index,bool once=false)
            {
                // Cue the host at the same frame for native models. Imported
                // rigs play the source form's complete three-stage range take.
                moveAction("attack",3);
                attacker.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled)?.StartLoopAttack(dir,index,once);
            }
            foreach (var action in actions)
                switch (action.role)
                {
                    case TrinityBattleModel.Role.Strike: At(action.frame,()=>SourceAttack(1)); break;
                    case TrinityBattleModel.Role.Strike2: At(action.frame,()=>SourceAttack(2)); break;
                    case TrinityBattleModel.Role.Special: At(action.frame,()=>StartRange(1,true)); break;
                    case TrinityBattleModel.Role.RangeStart: At(action.frame,()=>StartRange(2)); break;
                    case TrinityBattleModel.Role.Damage: At(action.frame,()=>PlayReaction(1,true)); break;
                }
            var loopAttack=new int[2];
            var hisuiState=new TrinityBattleModel.Role?[2];
            // The arena floor for kind 9's ground snap: Lustre's arena is flat and both battlers stand on it.
            float floor=Mathf.Min(attacker.position.y,defender.position.y);
            var userModel=attacker.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
            var targetModel=defender.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
            Transform HisuiBone(int side,string name)=>(side==0 ? userModel : targetModel) is PcBattleModel model && model ? model.HisuiSocket(name) : null;
            Vector3 HisuiPoint(int side,int joint)
            {
                var actor=side==0 ? attacker : defender;
                var name=NatDexMoveMedia.HisuiNode(joint);
                if (name==null || name=="origin")
                {
                    var origin=actor.position;
                    if (joint==19) origin.y=floor;
                    return origin;
                }
                var model=side==0 ? userModel : targetModel;
                var marker=model ? model.MoveNode(name) : null;
                if (marker) return marker.position;
                int native=TrinityTimeline.NativeJoint(name);
                if (native>=0) return nativePosition(side,native);
                // BDSP has named attack02 and rangeattack02 locators even
                // though it has no corresponding SEQ_DEF_NODE numbers.
                string first=TrinityTimeline.FamilyFirst(name);
                int primary=first==null ? -1 : TrinityTimeline.NativeJoint(first);
                if (!model && nativePosition!=null && BdspJoints() is var (names,values) &&
                    TrinityTimeline.BdspJoint(name,names) is string bdsp)
                    return nativePosition(side,100+values[Array.IndexOf(names,bdsp)]+1000*(primary>=0 ? primary : 15));
                return sourceNode(side,primary>=0 ? primary : 15);
            }
            var laneIds=NatDexMoveMedia.HisuiLaneIds(data);
            var laneMounts=new Dictionary<int,Transform>();
            foreach (var lane in events.GroupBy(c=>c.lane))
            {
                var spawn=lane.SingleOrDefault(c=>c.kind==2);
                // Creation allocates a lane. Only auto-start lanes emit on
                // that frame. Others can be placed before the play key.
                Transform mount=null;
                if (spawn.resource!=null)
                {
                    if (spawn.resource=="cmn_collision/cmn_collision_dummy.ptcl") continue;
                    int play=spawn.body.U8(4)!=0 ? spawn.start : lane.Single(c=>c.kind==3).start;
                    int stop=lane.Where(c=>c.kind==4).Select(c=>c.start).DefaultIfEmpty(spawn.end).Min();
                    mount=SourceBank(dir,spawn.resource,play,stop,false);
                    if (stop<spawn.end) At(spawn.end,()=>mount.gameObject.SetActive(false));
                    laneMounts[laneIds[lane.Key]]=mount;
                }
                foreach (var cue in lane)
                {
                    var body=cue.body;
                    int start=cue.start,end=cue.end;
                    Vector3 V(int key)
                    {
                        var v=body.Floats(key,3);
                        return new Vector3((float)v[0],(float)v[1],(float)v[2]);
                    }
                    switch (cue.kind)
                    {
                        // Kind 23 has kind 9's fields with a bone name as field 3.
                        // Wyrdeer's horn effects use it on their first frame.
                        case 9 or 23 when mount:
                            At(start,()=>{
                                int side=body.U8(2);
                                var actor=side==0 ? attacker : defender;
                                var offset=V(4);
                                offset.x=-offset.x;
                                var from=mount.position;
                                // Legends Arceus's kind-9 start (checked in its exe): field 8
                                // turns the offset by the actor's facing, field 7 gives the
                                // mount the actor's rotation, field 10 keeps the mount's current
                                // value on each axis whose byte is 0 (all three 0: no move).
                                // Field 6 scales the offset by the actor's scale and gives the
                                // mount that scale (the scale it reads is copied
                                // to the mount's scale slot). Field 11 snaps the position to the
                                // ground every frame (a downward raycast
                                // whose hit replaces the position): here the flat
                                // arena floor.
                                float actorScale=body.U8(6)!=0 ? sourceScale(side,false) : 1;
                                var bone=cue.kind==23 ? HisuiBone(side,body.Text(3)) : null;
                                var point=(bone ? bone.position : HisuiPoint(side,cue.kind==23 ? 5 : body.U8(3)))+(body.U8(8)!=0 ? actor.rotation*offset : offset)*actorScale;
                                point=Vector3.LerpUnclamped(from,point,body.Int(5)*.01f);
                                var axes=NatDexMoveMedia.HisuiAxes(body);
                                if (!axes.x) point.x=from.x;
                                if (!axes.y) point.y=from.y;
                                if (!axes.z) point.z=from.z;
                                if (body.U8(7)!=0) mount.rotation=bone ? bone.rotation : actor.rotation;
                                if (body.U8(6)!=0) mount.localScale=Vector3.one*actorScale;
                                bool snap=body.U8(11)!=0;
                                Curve(start,end,t=>{
                                    var p=Vector3.LerpUnclamped(from,point,NatDexMoveMedia.HisuiParticleEase(body.U8(9),t));
                                    if (snap) p.y=floor;
                                    mount.position=p;
                                });
                            });
                            break;
                        // Legends Arceus attaches the effect to a named bone (field 3)
                        // of battler field 2 until the cue ends, and sets it
                        // every frame: field 6 the bone's position plus offset 4 in
                        // the battler's frame, 7 the bone's rotation plus the
                        // degrees in 5, 8 the battler's scale (times the bone's own,
                        // which these rigs leave at 1).
                        case 24 when mount && body.U8(2) is 0 or 1:
                            At(start,()=>{
                                int side=body.U8(2);
                                var actor=side==0 ? attacker : defender;
                                var bone=HisuiBone(side,body.Text(3));
                                var offset=V(4);
                                offset.x=-offset.x;
                                var turn=V(5);
                                if (bone) moveAction("hisui_bone",0);
                                Curve(start,end,t=>{
                                    if (!actor) return;
                                    if (body.U8(6)!=0) mount.position=(bone ? bone.position : HisuiPoint(side,5))+actor.rotation*offset;
                                    if (body.U8(7)!=0) mount.rotation=(bone ? bone.rotation : actor.rotation)*Quaternion.Euler(turn.x,-turn.y,-turn.z);
                                    if (body.U8(8)!=0) mount.localScale=Vector3.one*sourceScale(side,false);
                                });
                            });
                            break;
                        // Kind 9 with another effect in place of a battler:
                        // field 2 is that lane's
                        // own ID, 3 the offset, 4 the percent, 5 takes its
                        // rotation, 6 turns the offset by it, 7 the ease and
                        // 8 the axis mask.
                        case 12 when mount:
                            At(start,()=>{
                                if (!laneMounts.TryGetValue(body.Int(2),out var other) || !other) return;
                                var offset=V(3);
                                offset.x=-offset.x;
                                var from=mount.position;
                                var point=Vector3.LerpUnclamped(from,
                                    other.position+(body.U8(6)!=0 ? other.rotation*offset : offset),body.Int(4)*.01f);
                                var axes=NatDexMoveMedia.HisuiAxes(body,8);
                                if (!axes.x) point.x=from.x;
                                if (!axes.y) point.y=from.y;
                                if (!axes.z) point.z=from.z;
                                if (body.U8(5)!=0) mount.rotation=other.rotation;
                                Curve(start,end,t=>mount.position=Vector3.LerpUnclamped(from,point,
                                    NatDexMoveMedia.HisuiParticleEase(body.U8(7),t)));
                                moveAction("hisui_lane",0);
                            });
                            break;
                        case 13 when mount:
                            At(start,()=>{
                                var from=mount.localScale;
                                var to=body.U8(3)!=0 ? Vector3.Scale(from,V(2)) : V(2);
                                Curve(start,end,t=>mount.localScale=Vector3.LerpUnclamped(from,to,
                                    NatDexMoveMedia.HisuiParticleEase(body.U8(4),t)));
                            });
                            break;
                        case 15 when mount:
                            // Legends Arceus reads the starting Euler angles. Relative
                            // keys add degrees before the per-axis interpolation.
                            // Quaternion interpolation loses ew836's
                            // complete revolutions because their endpoints coincide.
                            At(start,()=>{
                                var a=mount.localEulerAngles;
                                var from=new Vector3(Mathf.DeltaAngle(0,a.x),Mathf.DeltaAngle(0,a.y),Mathf.DeltaAngle(0,a.z));
                                var angle=V(2);
                                var to=new Vector3(angle.x,-angle.y,-angle.z);
                                if (body.U8(3)!=0) to+=from;
                                Curve(start,end,t=>mount.localRotation=Quaternion.Euler(Vector3.LerpUnclamped(from,to,
                                    NatDexMoveMedia.HisuiParticleEase(body.U8(4),t))));
                            });
                            break;
                        case 16 when mount:
                            At(start,()=>Curve(start,end,t=>{
                                var direction=HisuiPoint(body.U8(2),body.U8(3))-mount.position;
                                // Legends Arceus skips pitch unless field 5 is set.
                                // The low Wave Crash and Esper Wing banks
                                // turn toward the target along the ground.
                                if (body.U8(5)==0) direction.y=0;
                                if (direction.sqrMagnitude>1e-8f) mount.rotation=Quaternion.LookRotation(direction);
                            }));
                            break;
                        case 18 when mount:
                            At(start,()=>{
                                var actor=body.U8(2)==0 ? attacker : defender;
                                var offset=V(4);
                                var rotation=V(5);
                                offset.x=-offset.x;
                                Curve(start,end,t=>{
                                    mount.position=HisuiPoint(body.U8(2),body.U8(3))+actor.rotation*offset;
                                    if (body.U8(6)!=0)
                                        mount.rotation=actor.rotation*Quaternion.Euler(rotation.x,-rotation.y,-rotation.z);
                                });
                            });
                            break;
                        // Legends Arceus captures the initial facing. The three
                        // supplied recoil routes use zero angle and negative
                        // metres along local +Z. Apply the per-frame delta,
                        // retaining any concurrent displacement.
                        case 39 when body.U8(2) is 0 or 1 && body.Int(4)==0:
                            At(start,()=>{
                                var actor=body.U8(2)==0 ? attacker : defender;
                                var shift=actor.forward*BitConverter.Int32BitsToSingle(body.Int(5));
                                float previous=0;
                                Curve(start,end,t=>{
                                    float current=NatDexMoveMedia.HisuiParticleEase(body.U8(3),t);
                                    Place(actor,actor.position+shift*(current-previous));
                                    previous=current;
                                });
                            });
                            break;
                        // Actor dash (a Legends Arceus command).
                        // Field 2 names the target side; the other battler moves. Field 8 clear: to the target's
                        // node 3 + offset 5 by percent 7. Field 8 set: along the line between them, stopping at the
                        // touching distance (both radii) plus (100 - percent)% of the gap left; offset 5 is added
                        // in world space. Field 6 masks the axes, field 4 is the ease.
                        case 40 when body.U8(2) is 0 or 1:
                            At(start,()=>{
                                int side=body.U8(2);
                                var target=side==0 ? attacker : defender;
                                var mover=side==0 ? defender : attacker;
                                HoldOrigin(mover);
                                var from=mover.position;
                                var offset=V(5);
                                offset.x=-offset.x;
                                float percent=body.Int(7)*.01f;
                                Vector3 to;
                                if (body.U8(8)==0)
                                    to=Vector3.LerpUnclamped(from,HisuiPoint(side,body.U8(3))+target.rotation*offset,percent);
                                else
                                {
                                    float touch=ActorRadius(mover)+ActorRadius(target);
                                    var away=from-target.position;
                                    float gap=Mathf.Max(0,away.magnitude-touch);
                                    to=target.position+offset+away.normalized*(touch+(1-percent)*gap);
                                }
                                if (body.Has(6))
                                {
                                    if (body.U8(6)==0) to.x=from.x;
                                    if (body.U8(6,1)==0) to.y=from.y;
                                    if (body.U8(6,2)==0) to.z=from.z;
                                }
                                int ease=NatDexMoveMedia.HisuiEase(body.U8(4));
                                Curve(start,end,t=>Place(mover,Vector3.Lerp(from,to,NatDexMoveMedia.ScriptEase(ease,t))));
                            });
                            break;
                        // Actor return: battler field 2 goes back to
                        // its standing position over the span, ease field 3.
                        case 41 when body.U8(2) is 0 or 1:
                            At(start,()=>{
                                var actor=body.U8(2)==0 ? attacker : defender;
                                var home=(actor==attacker ? attackerOrigin : defenderOrigin) ?? actor.position;
                                var from=actor.position;
                                int ease=NatDexMoveMedia.HisuiEase(body.U8(3));
                                Curve(start,end,t=>Place(actor,Vector3.Lerp(from,home,NatDexMoveMedia.ScriptEase(ease,t))));
                            });
                            break;
                        case 54 when body.U8(2) is 0 or 1:
                            At(start,()=>{
                                var actor=body.U8(2)==0 ? attacker : defender;
                                if (actor==attacker) originalFacing??=actor.rotation;
                                else defenderFacing??=actor.rotation;
                                var from=actor.eulerAngles;
                                var turn=V(3);
                                bool relative=body.U8(4)!=0;
                                int ease=body.U8(5);
                                float Axis(float a,float b,float t)=>NatDexMoveMedia.HisuiTurn(Mathf.DeltaAngle(0,a),b,relative,ease,t);
                                Curve(start,end,t=>actor.rotation=Quaternion.Euler(Axis(from.x,turn.x,t),
                                    Axis(from.y,-turn.y,t),Axis(from.z,-turn.z,t)));
                            });
                            break;
                        // Motion rate: battler field 2 plays its motion at the rate in field 3 (0 holds
                        // the pose; Headlong Rush and Wave Crash slow and freeze both battlers around the hit).
                        case 36 when body.U8(2) is 0 or 1:
                            At(start,()=>{
                                var actor=body.U8(2)==0 ? attacker : defender;
                                float rate=BitConverter.Int32BitsToSingle(body.Int(3));
                                // The native hit overlay samples elapsed seconds independently
                                // of the playable clock, so both receive the absolute rate.
                                (body.U8(2)==0 ? GalarUserRate : GalarTargetRate)?.Set(rate);
                                foreach (var model in actor.GetComponents<PcBattleModel>())
                                    if (model.enabled) model.MoveSpeed=rate;
                                foreach (var native in actor.GetComponents<PcNativeTakes>())
                                    if (native.enabled) native.HisuiHitSpeed=rate;
                            });
                            break;
                        // Legends Arceus toggles the user's
                        // stepout_bool. These are independent of damage01.
                        case 37 when body.U8(2)==0 && body.U8(3) is 5 or 6:
                            At(start,()=>{
                                if (!attacker) return;
                                bool begin=body.U8(3)==5;
                                foreach (var model in attacker.GetComponents<PcBattleModel>())
                                    if (begin) model.StartHisuiStep(); else model.ReleaseHisuiHit();
                                foreach (var native in attacker.GetComponents<PcNativeTakes>())
                                    if (native.enabled)
                                    {
                                        if (begin) native.StartHisuiStep(); else native.ReleaseHisuiHit();
                                    }
                            });
                            break;
                        case 37 when body.U8(2)==1 && body.U8(3)==2:
                            At(start,()=>{
                                if (!defender) return;
                                foreach (var model in defender.GetComponents<PcBattleModel>()) model.ReleaseHisuiHit();
                                foreach (var native in defender.GetComponents<PcNativeTakes>()) native.ReleaseHisuiHit();
                            });
                            break;
                        // This shows (field 3) or hides battler field 2.
                        // Ceaseless Edge hides its user during the dash. Its
                        // kind 178 pair does the same to the name plate, which
                        // BDSP already hides during a move.
                        case 27 when body.U8(2) is 0 or 1:
                            At(start,()=>{
                                bool hide=body.U8(3)==0;
                                if (body.U8(2)==0) hideAttacker=hide; else hideDefender=hide;
                                MoveVisibility(!moveIsolated);
                                if (hide) moveAction("hisui_hidden",0);
                            });
                            break;
                        // The other loop keys set the graph parameters by name.
                        // Keep a defender-side key independent of the user's take.
                        case 34 when body.U8(2)==1:
                            At(start,()=>defender.GetComponent<PcBattleModel>()?.StartLoopAttack(dir,2));
                            break;
                        case 35 when body.U8(2) is 0 or 1:
                            At(start,()=>(body.U8(2)==0 ? attacker : defender).GetComponent<PcBattleModel>()?.ReleaseRange());
                            break;
                        case 30 when body.U8(2) is 0 or 1 && body.Has(3) && body.Text(3)=="loop_attack_int":
                            At(start,()=>loopAttack[body.U8(2)]=body.Int(4));
                            break;
                        case 29 when body.U8(2) is 0 or 1 && body.Has(3) && body.Text(3)=="loop_attack_bool":
                            At(start,()=>{
                                var model=(body.U8(2)==0 ? attacker : defender).GetComponent<PcBattleModel>();
                                if (body.U8(4)==0) model?.ReleaseRange();
                                else if (loopAttack[body.U8(2)] is 1 or 2)
                                {
                                    if (body.U8(2)==0) StartRange(loopAttack[0]);
                                    else model?.StartLoopAttack(dir,loopAttack[1]);
                                }
                            });
                            break;
                        // The Legends Arceus one_attack and idle_emotion states (kinds 30 and 28 by name): the int picks
                        // the state as the form's graph does (NatDexMoveMedia.HisuiStateRole), the trigger starts it and
                        // the stop trigger ends it. Each of the seven moves that use them plays roar01.
                        case 30 when body.U8(2) is 0 or 1 && body.Has(3) && body.Text(3) is "one_attack_int" or "idle_emotion_int":
                            At(start,()=>hisuiState[body.U8(2)]=NatDexMoveMedia.HisuiStateRole(body.Text(3),body.Int(4)));
                            break;
                        case 28 when body.U8(2) is 0 or 1 && body.U8(4)!=0 && body.Has(3) && body.Text(3) is "one_attack_trigger" or "idle_emotion_trigger":
                            At(start,()=>{
                                if (hisuiState[body.U8(2)] is TrinityBattleModel.Role role)
                                {
                                    if (body.U8(2)==0 && role==TrinityBattleModel.Role.Roar) moveAction("roar",0);
                                    (body.U8(2)==0 ? attacker : defender).GetComponent<PcBattleModel>()?.StartHisuiState(role);
                                }
                            });
                            break;
                        case 28 when body.U8(2) is 0 or 1 && body.U8(4)!=0 && body.Has(3) && body.Text(3) is "one_attack_stop_trigger" or "idle_emotion_stop_trigger":
                            At(start,()=>{
                                if (hisuiState[body.U8(2)] is TrinityBattleModel.Role role)
                                {
                                    if (body.U8(2)==0 && role==TrinityBattleModel.Role.Roar) moveAction("resume-idle",0);
                                    (body.U8(2)==0 ? attacker : defender).GetComponent<PcBattleModel>()?.StopHisuiState(role);
                                }
                            });
                            break;
                        case 101 when body.U8(7)!=0:
                            hisuiShake??=new HisuiShake(TrinityArchive.Hash(stage.name));
                            At(start,()=>{
                                var axis=V(2);
                                var noise=V(3);
                                hisuiShake.Start(start,end,new System.Numerics.Vector3(axis.x,axis.y,axis.z),
                                    BitConverter.Int32BitsToSingle(body.Int(4)),body.Int(5),body.U8(8),
                                    new System.Numerics.Vector3(noise.x,noise.y,noise.z));
                            });
                            break;
                        case 102:
                            At(start,()=>hisuiShake?.Fade(start,body.Int(2),
                                BitConverter.Int32BitsToSingle(body.Int(3)),body.U8(4)==1));
                            break;
                        case 132 when body.U8(2) is 0 or 1 && body.U8(3)==0 && body.U8(9)==0:
                            At(start,()=>HisuiRim(body.U8(2),start,end,body,true));
                            break;
                        case 133 when body.U8(2) is 0 or 1 && body.U8(3)==0 && body.U8(11)==0:
                            At(start,()=>HisuiRim(body.U8(2),start,end,body));
                            break;
                        case 138: case 139: case 142: case 143:
                            hisuiPost??=new HisuiPost();
                            int count=cue.kind==139 ? 4 : cue.kind==143 ? 7 : 0;
                            var values=new float[count];
                            for (int i=0;i<count;i++) values[i]=BitConverter.Int32BitsToSingle(body.Int(2+i));
                            hisuiPost.Add(cue.kind,start,end,count==0 && body.U8(2)!=0,
                                count==0 ? 0 : body.U8(2+count),values,At,Curve);
                            break;
                        case 150: SourceSound(dir,cue.resource,start); break;
                        // This posts the event on a battler (field 2).
                        // Imports before output 40 do not have these files.
                        case 148 when NatDexMoveMedia.SafeResource(cue.resource) && File.Exists(Path.Combine(dir,"Audio",
                            NatDexVoice.Hash(cue.resource).ToString("x8")+"_00.wav")):
                            SourceSound(dir,cue.resource,start);
                            At(start,()=>Debug.Log($"[Hisui move] {cue.resource} from battler {body.U8(2)} at frame {moveFrame} (script {start})"));
                            break;
                        case 175:
                            // The gauge cue is independent of damage01_trigger.
                            // Use it only for a route without any authored hit.
                            if (!authoredHit && damageType!=0) At(start,SourceHit);
                            // This only reports the damage. No cue shows the
                            // target's plate, because Legends Arceus keeps it up
                            // during moves. BDSP hides both, so open it here.
                            if (damageType!=0) At(start,()=>moveAction("def",1));
                            At(start,()=>moveAction("damage",0));
                            break;
                    }
                }
            }
        }
    }
}
#endif
