// PC platform layer: play an elemental Z cut from the player's paired SESD scenes.
#if !SWITCH
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        UltraEffects.ZTimeline typeCut;
        public bool WaitingForZText => Playing && typeCut!=null && typeCutPrevious<typeCut.StatusTextTick;
        int zOffset=>typeCut==null ? 500 : 0;
        int typeCutPrevious=-1, typeCutReturn, typeCutHide;
        bool typeCutStaged;
        Vector3 typeCutHome,elementalScale;
        int elementalMove,attackTick;
        bool scriptedReaction,typeCutHit;
        readonly Vector3[] typePosition=new Vector3[2],typeRotation=new Vector3[2],typeScale=new Vector3[2];
        Quaternion typeCutFacing;
        Renderer[] typeCutTrainer;
        float typeCutLens;
        AudioSource typeCutAudio;
        Water typeCutTitle;
        readonly Dictionary<UltraEffects.ZCue,TrinityMotion> signaturePoses=new();

        PcNativeTakes zNative;
        bool temporaryNative;
        void PrepareSignature(UltraEffects.ZScene scene,int player)
        {
            zActor=GetComponent<PcBattleModel>();
            TrinityModel rig,nativeRig=null;
            if (zActor) rig=zActor.SignatureZRig(elementalMove);
            else
            {
                // BDSP's own models: Pikachu, Snorlax, Eevee and Mew.
                int species=elementalMove switch { 658=>25,701=>143,702=>133,703=>151,_=>0 };
                if (species==0) throw new InvalidDataException("Missing imported Z-Move owner");
                var path=PcMods.ModFilePath($"Mega/Weather/zrig{elementalMove}_{species}_0.bin");
                if (string.IsNullOrEmpty(path)) throw new InvalidDataException("Missing Z-Move owner rig");
                rig=AlolaModel.Load(File.ReadAllBytes(path));
                zNative=GetComponents<PcNativeTakes>().FirstOrDefault(t=>t.enabled);
                temporaryNative=!zNative;
                if (temporaryNative) zNative=gameObject.AddComponent<PcNativeTakes>();
                nativeRig=zNative.BeginSignature(rig);
            }
            var ring=UltraWeather.WaterMesh(File.ReadAllBytes(PcMods.ModFilePath("Mega/Weather/zring"+player+".bin")),false).model;
            foreach (var cue in zEvents)
            {
                if (cue.Code==161)
                    signaturePoses.Add(cue,AlolaMotion.Read(UltraEffects.PackSlot(scene.Bank(cue.Args[1]),0x4350,player),ring));
                if (cue.Code==15 && cue.Args[0]==0)
                {
                    var clip=scene.Bank(cue.Args[1]);
                    signaturePoses.Add(cue,zActor ? zActor.SignatureZMotion(rig,clip) :
                        // The native rig mixes bind poses and source rests.
                        AlolaMotion.Signature(clip,rig,nativeRig,1,true));
                }
            }
        }

        void SampleSignature(int frame)
        {
            UltraEffects.ZCue gesture=null,owner=null;
            foreach (var cue in zEvents)
                if (cue.Start<=frame && signaturePoses.ContainsKey(cue))
                {
                    if (cue.Code==161) gesture=cue;
                    else owner=cue;
                }
            int Age(UltraEffects.ZCue cue)
            {
                int age=frame-cue.Start;
                int last=signaturePoses[cue].Frames-1;
                return cue.Args[2]==0 ? Math.Min(age,last) : age%Math.Max(1,last);
            }
            if (gesture!=null) trainer.ApplyMotion(signaturePoses[gesture],Age(gesture));
            if (owner==null) return;
            if (zNative) zNative.SampleSignature(signaturePoses[owner],Age(owner));
            else zActor.SampleZ(signaturePoses[owner],Age(owner));
        }

        // Imported battlers draw the colour as their tint shell (PcBattleModel.UltraColor). BDSP's own models (Pikachu,
        // Snorlax, Mew and any BDSP battler hit by a cut) have only a multiplier colour (BattlePokemonEntity
        // FixMultiplierColor), which cannot mix a colour over the skin as the 3DS does, so they get the same shell
        // (PcUltraShell) over their own skinned meshes.
        static void UltraTint(GameObject actor,UltraEffects.ZCue cue,int frame)
        {
            if (!actor) return;
            var model=actor.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
            Color color=default;
            if (cue!=null)
            {
                float t=cue.Start==cue.End ? 1 : Mathf.InverseLerp(cue.Start,cue.End,frame);
                var from=new Color(cue.Number(1),cue.Number(2),cue.Number(3),cue.Number(4));
                var to=new Color(cue.Number(5),cue.Number(6),cue.Number(7),cue.Number(8));
                color=Color.Lerp(from,to,t);
            }
            if (model) { model.UltraColor(color); return; }
            var shell=actor.GetComponent<PcUltraShell>();
            if (cue==null) { if (shell) Destroy(shell); return; }
            if (!shell) shell=actor.AddComponent<PcUltraShell>();
            shell.Color=color;
        }

        // The battle's background plane (in Ultra Sun a/0/8/7 entry 0 "BgFade", one quad material
        // with no depth test). Code 122 shows or hides it and sets its colour; code 123 fades its
        // colour from the current one to rgb + alpha over the cue (at once when the cue has no length). It is the backdrop,
        // drawn before every part of the cut: the type cuts hold it black at alpha 1 for their whole length while the
        // recordings show their stage, so it only shows where no part draws (the cleared sky of a cut).
        MeshRenderer backgroundPlane;
        float backgroundNear;
        const int BackgroundQueue=1899;

        void BackgroundPlane(int frame)
        {
            bool visible=true;
            Color color=default;
            foreach (var cue in zEvents)
            {
                if (cue.Start>frame || cue.Code is not (122 or 123)) continue;
                if (cue.Code==122)
                {
                    visible=cue.Args[0]!=0;
                    color=new Color(cue.Number(1),cue.Number(2),cue.Number(3),cue.Number(4));
                    continue;
                }
                var to=new Color(cue.Number(0),cue.Number(1),cue.Number(2),cue.Number(3));
                color=cue.End<=cue.Start || frame>=cue.End ? to : Color.Lerp(color,to,(frame-cue.Start)/(float)(cue.End-cue.Start));
            }
            bool shown=visible && color.a>0 && battleCamera;
            if (!shown) { if (backgroundPlane) backgroundPlane.enabled=false; return; }
            if (!backgroundPlane)
            {
                var quad=Own(new Mesh
                {
                    vertices=new[] { new Vector3(-.5f,-.5f), new Vector3(-.5f,.5f), new Vector3(.5f,.5f), new Vector3(.5f,-.5f) },
                    triangles=new[] { 0,1,2,0,2,3 }
                });
                var go=new GameObject("Background plane",typeof(MeshFilter),typeof(MeshRenderer)) { layer=effectLayer };
                go.transform.SetParent(battleCamera.transform,false);
                go.GetComponent<MeshFilter>().sharedMesh=quad;
                backgroundPlane=go.GetComponent<MeshRenderer>();
                var material=Own(new Material(Shader.Find("UI/Default")) { renderQueue=BackgroundQueue });
                // No depth test, as the source material (depth state 0xf10).
                material.SetInt("unity_GUIZTestMode",(int)UnityEngine.Rendering.CompareFunction.Always);
                backgroundPlane.sharedMaterial=material;
                backgroundPlane.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                backgroundPlane.receiveShadows=false;
                // The stack camera that draws the effect layer (CharaEffectCam) can clip farther out than the battle camera.
                backgroundNear=battleCamera.nearClipPlane;
                foreach (var c in Camera.allCameras) if (c.name=="CharaEffectCam") backgroundNear=Mathf.Max(backgroundNear,c.nearClipPlane);
                Debug.Log($"[Z background] plane from tick {frame}: {color}, near {backgroundNear}");
            }
            backgroundPlane.sharedMaterial.color=new Color(Mathf.Clamp01(color.r),Mathf.Clamp01(color.g),Mathf.Clamp01(color.b),Mathf.Clamp01(color.a));
            backgroundPlane.enabled=true;
        }

        // Fitted to each camera as it renders, after the shot has set its lens: sized once per frame from the battle
        // camera's lens, the plane fell short of the view in wide shots and drew as a dark inset rectangle (728).
        void FitBackgroundPlane(Camera camera)
        {
            if (!backgroundPlane || !backgroundPlane.enabled) return;
            float distance=Mathf.Max(backgroundNear,camera.nearClipPlane)*2;
            var projection=camera.projectionMatrix;
            // The view's corners at that depth through the camera's own projection (the battle framing shifts it off
            // its axis), with a margin.
            float x0=distance*(-1.1f+projection.m02)/projection.m00,x1=distance*(1.1f+projection.m02)/projection.m00;
            float y0=distance*(-1.1f+projection.m12)/projection.m11,y1=distance*(1.1f+projection.m12)/projection.m11;
            var view=camera.transform;
            backgroundPlane.transform.SetPositionAndRotation(view.TransformPoint(new Vector3((x0+x1)*.5f,(y0+y1)*.5f,distance)),view.rotation);
            backgroundPlane.transform.localScale=new Vector3(x1-x0,y1-y0,1);
        }

        void ClearBackgroundPlane()
        {
            if (backgroundPlane) Destroy(backgroundPlane.gameObject);
            backgroundPlane=null;
        }

        // Ultra Sun picks an effect list by command 50's group.
        // Group 1 has its own
        // projection/view pair. Unlike the model cards,
        // this is a perspective camera at the origin looking down +Z, with
        // the top screen's aspect and pi/6 vertical FOV.
        // AttackTransform has already mirrored X and converted cm to metres.
        static void PlaceZParticles(Camera camera,Transform plane,Vector3 delta,bool topDown)
        {
            if (delta.z<=0)
            {
                plane.gameObject.SetActive(false);
                return;
            }
            // Reproject into the host lens, including any off-centre shift.
            // Keep the screen layer in front of the arena. Moving it along
            // the eye ray must scale the emitter and its Z spread together.
            var p=camera.projectionMatrix;
            float depth=Mathf.Max(.1f,2*camera.nearClipPlane);
            float ratio=depth/delta.z;
            float fy=1/Mathf.Tan(Mathf.PI/12);
            float sx=ratio*fy*(240f/400f)/p.m00;
            float sy=ratio*fy/p.m11;
            plane.position=camera.transform.TransformPoint(new Vector3(
                sx*delta.x+depth*p.m02/p.m00,sy*delta.y+depth*p.m12/p.m11,depth));
            plane.localScale=new Vector3(sx,topDown ? -sy : sy,ratio);
        }

        // Code 69 mode 6 selects a render path of its own.
        // Its camera is orthographic, scaled by
        // 1/200 and 1/120. Keep the same normalized
        // placement after the host projection, even on a wider display.
        // The converted mesh mirrors X, so a half-turn about Y aligns it
        // with this camera, which looks down -Z.
        const int ScreenPlacement=6;
        const float ScreenHalfWidth=200,ScreenHalfHeight=120;
        static readonly Quaternion ScreenTurn=Quaternion.Euler(0,180,0);

        void PlaceScreenParts(Camera camera,int tick)
        {
            var projection=camera.projectionMatrix;
            foreach (var item in water)
            {
                if (item.Attack==null || item.Attack.Args[2]!=ScreenPlacement || !item.Node.gameObject.activeSelf) continue;
                Vector3 offset=Vector3.zero,scale=ZScale(item.Attack,tick);
                var rotation=Quaternion.identity;
                foreach (var key in item.Attack.Keys)
                {
                    if (tick<key.Start) continue;
                    float t=key.End==key.Start ? 1 : Mathf.InverseLerp(key.Start,key.End,tick);
                    if (key.Code==72) offset=Vector3.Lerp(offset,ZVector(key,0),t);
                    if (key.Code==76) rotation=Quaternion.Slerp(rotation,Quaternion.Euler(key.Number(0),-key.Number(1),-key.Number(2)),t);
                }
                // Screen pixels -> the projection's -1..1 at the card's depth -> the camera's own space (x mirrored: Ultra
                // Sun's view looks down -Z).
                float depth=Mathf.Abs(offset.z)*.01f;
                float x=depth*(-offset.x/ScreenHalfWidth+projection.m02)/projection.m00;
                float y=depth*(offset.y/ScreenHalfHeight+projection.m12)/projection.m11;
                var view=camera.transform;
                item.Node.SetPositionAndRotation(view.TransformPoint(new Vector3(x,y,depth)),view.rotation*ScreenTurn*rotation);
                float high=depth/(projection.m11*ScreenHalfHeight);
                item.Node.localScale=Vector3.Scale(scale,new Vector3(depth/(projection.m00*ScreenHalfWidth),high,high));
            }
        }

        void LoadTypeCutAudio(int variant) =>
            LoadZAudio(UltraEffects.ZSoundName(elementalMove,variant),typeCut.Duration,typeCut.SoundDuration,typeCut.StartTick);

        // Light That Burns the Sky's soundtrack, mixed on the gesture path's ticks.
        // Data prepared before it existed has none: the gesture then stays silent.
        bool legacyGestureMix;
        void LoadGestureAudio()
        {
            string name=UltraEffects.ZSoundName(723);
            var path=PcMods.ModFilePath("Mega/Weather/"+name);
            if (string.IsNullOrEmpty(path)) return;
            legacyGestureMix=File.Length(path)==4L*(UltraEffects.ZRate*UltraEffects.LegacyGestureTicks/30);
            LoadZAudio(name,legacyGestureMix ? UltraEffects.LegacyGestureTicks : UltraEffects.ZTick(UltraEffects.GestureFrames));
        }

        void LoadZAudio(string name,int ticks,int mixTicks=0,int startTick=0)
        {
            var path=PcMods.ModFilePath("Mega/Weather/"+name);
            if (string.IsNullOrEmpty(path)) return;
            int first=checked(UltraEffects.ZRate*startTick)/30;
            int frames=checked(UltraEffects.ZRate*ticks)/30-first;
            using var source=File.OpenRead(path);
            long expected=mixTicks==0 ? frames : checked((long)UltraEffects.ZRate*mixTicks/30);
            if (first<0 || frames<=0 || expected<first+frames || source.Length!=expected*4L)
                throw new InvalidDataException("Invalid Z soundtrack "+name);
            var clip=Own(AudioClip.Create(zMoveName,frames,2,UltraEffects.ZRate,false));
            int loaded=0;
            if (zPrepared?.SoundPath==path && zPrepared.Sound is { } intro && intro.Length/2<=frames)
            {
                if (!clip.SetData(intro,0)) throw new InvalidDataException("Elemental Z audio unavailable");
                loaded=intro.Length/2;
            }
            source.Position=(first+loaded)*4L;
            var block=new float[Math.Min(frames-loaded,8192)*2];
            for (int offset=loaded;offset<frames;offset+=block.Length/2)
            {
                // Unity offsets count frames, but the span includes both channels.
                // Limit the last write so it cannot wrap around to sample zero.
                var samples=block.AsSpan(0,Math.Min(frames-offset,block.Length/2)*2);
                UltraEffects.ReadZSamples(source,samples);
                if (!clip.SetData(samples,offset)) throw new InvalidDataException("Elemental Z audio unavailable");
            }
            // 723 hides its stage 14 ticks before the return fade ends. Both the
            // legacy and current mixes still play there. The actor hosts this
            // sequence until Finish, which also disposes its owned components.
            typeCutAudio=typeCut==null ? Own(gameObject.AddComponent<AudioSource>()) : stage.AddComponent<AudioSource>();
            typeCutAudio.playOnAwake=false;
            typeCutAudio.clip=clip;
        }

        void PrepareTypeCut(UltraEffects.ZScene scene,int player,GameObject target,Action<string,int> action,Func<int,int,Vector3> node,int move,bool trainerOnly,bool called)
        {
            typeCut=new UltraEffects.ZTimeline(scene.Trainer,scene.Attack,trainerOnly,called);
            // Keep absolute cue times and limiter state. A called attack skips
            // the gesture already presented by the original status move.
            elapsed=typeCut.StartTick/30f;
            typeCutPrevious=typeCut.StartTick-1;
            zEvents=typeCut.Events;
            elementalMove=move;
            if (trainerOnly) attackTick=-1;
            else if (move>657)
            {
                PrepareSignature(scene,player);
                attackTick=-1;
            }
            else
            {
                var attack=zEvents.FirstOrDefault(c=>c.Code==14 && c.Args[0]==0 && c.Args[1]==31) ??
                    zEvents.First(c=>c.Code==31 && c.Args[0]==0 && c.Args[1]==31);
                attackTick=attack.Start;
            }
            scriptedReaction=zEvents.Any(c=>c.DefenderReaction);
            var gesture=zEvents.First(c=>c.Code==161);
            var pack=zPrepared==null ? UltraEffects.PackSlot(scene.Bank(gesture.Args[1]),0x4350,player) : null;
            foreach (var cue in zEvents.Where(c=>c.Code is 41 or 42 or 43))
            {
                int id=cue.Args[1];
                zShots[id]=zPrepared!=null && zPrepared.Cameras.TryGetValue(id,out var shot)
                    ? shot : UltraEffects.TrainerCamera(scene.Bank(id));
            }
            if (called) trainer=new PcMegaTrainer(trainerActor,zPrepared?.Origin ?? PcMegaTrainer.CalledOrigin(pack));
            else
            {
                var intro=zEvents.First(c=>c.Code is 42 or 43);
                trainer=new PcMegaTrainer(trainerActor,null,player,pack,zShots[intro.Args[1]],prepared:zPrepared);
            }
            typeCutHide=zActor || zNative ? typeCut.Duration : typeCut.FirstVisible(0);
            typeCutReturn=zEvents.Last(c=>c.Code==36).Start;
            // Searing Sunraze Smash returns on the cut's last frame (1088 of 1088); TypeCutPose returns before it finishes.
            if (trainerOnly ? typeCutReturn!=typeCut.Duration : typeCutReturn<=typeCut.AttackStart || typeCutReturn>typeCut.Duration)
                throw new InvalidDataException("Incomplete elemental Z cut");
            CaptureZActors(target);
            typeCutTrainer=trainerActor.GetComponentsInChildren<Renderer>(true).Where(r=>!r.forceRenderingOff).ToArray();
            attacker=transform;
            defender=zTarget;
            moveAction=action;
            sourceNode=node;
            typeCutLens=battleCamera.fieldOfView;
        }

        void RestoreTypeCut()
        {
            ClearBackgroundPlane();
            if (!typeCutStaged) return;
            typeCutStaged=false;
            UltraTint(gameObject,null,0);
            if (defender) UltraTint(defender.gameObject,null,0);
            if (attacker)
            {
                attacker.SetLocalPositionAndRotation(typeCutHome,typeCutFacing);
                attacker.localScale=elementalScale;
            }
            foreach (var r in typeCutTrainer) if (r) r.forceRenderingOff=false;
            UseMoveClips(false);
        }

        void TypeCutPose()
        {
            int frame=Mathf.FloorToInt(elapsed*30+.01f);
            elapsed+=Time.deltaTime;
            if (!attacker || !defender) { Finish(); return; }
            if (frame<typeCut.Duration) AttackFade(frame);
            if (frame>=typeCutReturn)
            {
                if (!zReturned)
                {
                    zReturned=true;
                    UltraTint(gameObject,null,frame);
                    UltraTint(defender.gameObject,null,frame);
                    ClearBackgroundPlane();
                    RestoreTrainer();
                    ReleaseCamera();
                    EndGesture();
                    foreach (var r in stage.GetComponentsInChildren<Renderer>()) r.forceRenderingOff=true;
                    AttackFade(frame);
                }
                if (frame>=typeCut.Duration) Finish();
                return;
            }
            if (!typeCutStaged)
            {
                typeCutHome=attacker.localPosition;
                typeCutFacing=attacker.localRotation;
                elementalScale=attacker.localScale;
                typeCutStaged=true;
                UseMoveClips(true);
                if (typeCutAudio) typeCutAudio.Play();
                battleCamera.farClipPlane=Mathf.Max(zFar,250);
                battleCamera.clearFlags=CameraClearFlags.SolidColor;
                battleCamera.backgroundColor=Color.black;
            }
            reversion.Frame=frame;
            bool hideTrainer=frame>=typeCutHide;
            if (zActor || zNative)
            {
                // Camera code 42 is in stage space. Trainer code 152 moves
                // only the trainer rig, independently of the attacker's origin.
                Vector3 offset=Vector3.zero;
                Quaternion rotation=Quaternion.identity;
                foreach (var cue in zEvents)
                {
                    if (cue.Start>frame || cue.Code is not (152 or 153 or 154 or 155) || cue.Args[0]!=4) continue;
                    if (cue.Code==152) offset=ZVector(cue,1)*.01f;
                    if (cue.Code==153) offset=Vector3.zero;
                    if (cue.Code==154) rotation=Quaternion.Euler(-ZVector(cue,1));
                    if (cue.Code==155) hideTrainer=cue.Args[1]==0;
                }
                trainer.ZPlacement(offset,rotation);
                SampleSignature(frame);
            }
            else if (typeCut.StartTick==0) trainer.Pose(Math.Min(trainer.Frames-1,frame));
            foreach (var r in typeCutTrainer) if (r) r.forceRenderingOff=hideTrainer;
            bool source=zActor!=null || zNative!=null,target=false;
            Vector3 shakeA=Vector3.zero,shakeB=Vector3.zero;
            typePosition[0]=typePosition[1]=typeRotation[0]=typeRotation[1]=Vector3.zero;
            typeScale[0]=typeScale[1]=Vector3.one;
            if (typeCutPrevious<attackTick && frame>=attackTick) SourceAttack((elementalMove&1)==0 ? 1 : 3);
            UltraEffects.ZCue tintA=null,tintB=null;
            foreach (var cue in zEvents)
            {
                if (cue.Start>frame) continue;
                // Code 22: the battler's shader colour, rgb + weight ramped from
                // (1-3, 4) to (5-7, 8) over the cue and held after it. Args[0]: 0 the Z user, 1 its target.
                if (cue.Code==22 && cue.Args[0]==0 && (tintA==null || cue.Start>=tintA.Start)) tintA=cue;
                if (cue.Code==22 && cue.Args[0]==1 && (tintB==null || cue.Start>=tintB.Start)) tintB=cue;
                if (cue.Code==10)
                {
                    if (cue.Args[0]==0) source=cue.Args[1]!=0;
                    if (cue.Args[0]==1) target=cue.Args[1]!=0;
                }
                if (cue.Code is 1 or 2 or 3 or 5 or 6 && (uint)cue.Args[0]<2)
                {
                    int side=cue.Args[0];
                    float t=cue.Start==cue.End ? 1 : Mathf.InverseLerp(cue.Start,cue.End,frame);
                    switch (cue.Code)
                    {
                        case 1: typePosition[side]=Vector3.Lerp(typePosition[side],ZVector(cue,1)*.01f,t); break;
                        case 2:
                            // Relative translations stack. A self reference
                            // starts at the preceding key's endpoint.
                            int relative=cue.Args[1];
                            var from=typePosition[side];
                            var to=(uint)relative<2 ? typePosition[relative] : Vector3.zero;
                            to=Vector3.Lerp(from,to,cue.Args[6]*.01f)+ZVector(cue,3)*.01f;
                            typePosition[side]=Vector3.Lerp(from,to,t);
                            break;
                        case 3: typePosition[side]=Vector3.zero; break;
                        case 5:
                            var scale=ZVector(cue,1);
                            scale.x=-scale.x;
                            typeScale[side]=Vector3.Lerp(typeScale[side],scale,t);
                            break;
                        case 6: typeRotation[side]=Vector3.Lerp(typeRotation[side],-ZVector(cue,1),t); break;
                    }
                }
                if (cue.Code==26 && frame<cue.End)
                {
                    float t=Mathf.InverseLerp(cue.Start,cue.End,frame);
                    float strength=Mathf.Lerp(cue.Number(1),cue.Number(2),t)*.01f;
                    float phase=Mathf.Lerp(cue.Number(3),cue.Number(4),t)*2*Mathf.PI;
                    var shake=(cue.Args[5]==1 ? Vector3.up : Vector3.right)*(strength*Mathf.Sin(phase));
                    if (cue.Args[0]==0) shakeA+=shake; else shakeB+=shake;
                }
                // Cues can fall between rendered frames. Fire each action
                // exactly once, including the defender's independent reaction.
                if (cue.ReactionCrossed(typeCutPrevious,frame,typeCutHit,scriptedReaction))
                {
                    // Ultra Sun iterates all selected defenders.
                    PlayReaction(1);
                    if (secondDefender) PlayReaction(1,second:true);
                }
            }
            typeCutPrevious=frame;
            UltraTint(gameObject,tintA,frame);
            UltraTint(defender ? defender.gameObject : null,tintB,frame);
            BackgroundPlane(frame);
            foreach (var r in zAttackers) if (r) r.forceRenderingOff=!source;
            foreach (var r in zDefenders) if (r) r.forceRenderingOff=!target;
            attacker.localScale=Vector3.Scale(elementalScale,typeScale[0]);
            defender.localScale=Vector3.Scale(zTargetScale,typeScale[1]);
            attacker.SetPositionAndRotation(ZOrigin+trainer.Facing*(typePosition[0]+shakeA),trainer.Facing*Quaternion.Euler(typeRotation[0]));
            // The reverse shot already flips projectile travel into +Z to
            // origin. A second half-turn makes the blast hit the target's back.
            defender.SetPositionAndRotation(ZOrigin+trainer.Facing*(typePosition[1]+shakeB),trainer.Facing*Quaternion.Euler(typeRotation[1]));
            foreach (var actor in typeBindings)
            {
                if (frame<actor.key.Start || frame>=actor.end) continue;
                if (!TypeLocator(actor.key,frame,out var pose)) continue;
                var root=actor.key.Args[0]==0 ? attacker : defender;
                root.position=pose.MultiplyPoint3x4(ZVector(actor.key,13));
                if (actor.key.Args[11]!=0) root.rotation=pose.rotation*
                    Quaternion.Euler(actor.key.Number(16),-actor.key.Number(17),-actor.key.Number(18));
            }
            MoveCaption(frame);
            foreach (var item in water)
            {
                bool active=frame>=item.Start && frame<item.End;
                if (active)
                    foreach (var key in item.Attack.Keys)
                        if (key.Code==79 && key.Start<=frame) active=key.Args[0]!=0;
                item.Node.gameObject.SetActive(active);
                if (!active) continue;
                int age=frame-item.Start;
                age=item.Loop ? age%item.Length : Math.Min(age,item.Length-1);
                if (item.Visible!=null && (item.Visible[age>>3] & (1<<(age&7)))==0)
                {
                    item.Node.gameObject.SetActive(false);
                    continue;
                }
                var pose=AttackTransform(item.Attack,frame);
                // A screen part follows the camera: placed by PlaceScreenParts once the shot is posed.
                if (item.Attack.Args[2]!=ScreenPlacement) item.Node.SetPositionAndRotation(pose.position,pose.rotation);
                item.Node.localScale=pose.scale*.01f;
                item.Pose(age,pose.scale.x*.01f);
                item.SampleMaterial(age,frame);
            }
        }

        // Some animations are carried by a skeleton with no drawable parts.
        // Keep those tracks even when the regular mesh loop is empty.
        sealed class TypeLocatorTrack
        {
            internal UltraEffects.ZCue Parent;
            internal TrinityModel Model;
            internal TrinityMotion Motion;
            internal int Start,End,Joint;
            internal bool Loop,Busy;
        }
        readonly Dictionary<UltraEffects.ZCue,List<TypeLocatorTrack>> typeSockets=new();
        readonly List<(UltraEffects.ZCue key,int end)> typeBindings=new();

        void BindTypeLocators(UltraEffects.ZCue parent,TrinityModel model,TrinityMotion motion,int start,int end,bool loop)
        {
            foreach (var key in zEvents.SelectMany(c=>c.Keys.Prepend(c)))
            {
                if (key.Code is not (24 or 61 or 80) || key.Socket=="-1" ||
                    key.Args[key.Code==24 ? 1 : 0]!=parent.Group || key.Start<parent.Start || key.Start>=parent.End) continue;
                int joint=model.Bones.FindIndex(b=>b.Name==key.Socket);
                if (joint<0) throw new InvalidDataException("Missing Z locator "+key.Socket);
                if (!typeSockets.TryGetValue(key,out var tracks))
                {
                    typeSockets.Add(key,tracks=new List<TypeLocatorTrack>());
                    if (key.Code==24)
                    {
                        var next=zEvents.FirstOrDefault(c=>c.Code==24 && c.Args[0]==key.Args[0] && c.Start>key.Start);
                        typeBindings.Add((key,next?.Start ?? parent.End));
                    }
                }
                tracks.Add(new TypeLocatorTrack { Parent=parent,Model=model,Motion=motion,
                    Start=start,End=end,Joint=joint,Loop=loop });
            }
        }

        bool TypeLocator(UltraEffects.ZCue key,int frame,out Matrix4x4 pose)
        {
            pose=Matrix4x4.identity;
            if (!typeSockets.TryGetValue(key,out var tracks)) return false;
            foreach (var track in tracks)
            {
                if (track.Busy || frame<track.Start || frame>=track.End) continue;
                int age=frame-track.Start;
                age=track.Loop ? age%track.Motion.Frames : Math.Min(age,track.Motion.Frames-1);
                track.Busy=true;
                var root=AttackTransform(track.Parent,frame);
                track.Busy=false;
                Span<float> v=stackalloc float[4];
                for (int i=track.Joint;i>=0;i=track.Model.Bones[i].Parent)
                {
                    var b=track.Model.Bones[i];
                    var t=b.Translation;
                    var q=b.Rotation;
                    var s=b.Scale;
                    var position=new Vector3(-(float)t[0],(float)t[1],(float)t[2]);
                    var rotation=new Quaternion((float)q[0],-(float)q[1],-(float)q[2],(float)q[3]);
                    var scale=new Vector3((float)s[0],(float)s[1],(float)s[2]);
                    if (track.Motion.Bones.TryGetValue(b.Name,out var channels))
                    {
                        if (channels[0]!=null) { channels[0].Sample(age,v); scale=new Vector3(v[0],v[1],v[2]); }
                        if (channels[1]!=null) { channels[1].Sample(age,v); rotation=new Quaternion(v[0],-v[1],-v[2],v[3]); }
                        if (channels[2]!=null) { channels[2].Sample(age,v); position=new Vector3(-v[0],v[1],v[2]); }
                    }
                    pose=Matrix4x4.TRS(position,rotation,scale)*pose;
                }
                pose=Matrix4x4.TRS(root.position,root.rotation,root.scale*.01f)*pose;
                return true;
            }
            return false;
        }

        // A camera destination is captured when its transition starts.
        // Re-evaluating completed keys on a moving character puts the camera
        // an entire run ahead of the attacker during Breakneck Blitz.
        readonly Dictionary<UltraEffects.ZCue,Vector3> typeAnchors=new();
        Vector3 TypeCutOrigin(UltraEffects.ZCue key)
        {
            if (!typeAnchors.TryGetValue(key,out var anchor))
                typeAnchors.Add(key,anchor=TypeCutAnchor(key.Args[0],key.Args[1]));
            return anchor;
        }

        Vector3 TypeCutAnchor(int side,int slot)
        {
            var root=side==0 ? attacker : defender;
            if (slot is 0 or 16) return root.position;
            // Use the range, front and center sockets from the displayed rig.
            // The hidden donor under an imported model can be a different size.
            var model=root.GetComponent<PcBattleModel>();
            string name=slot switch { 2=>"eff_rangeattack01",4=>"eff_overhead01",5=>"eff_front01",6=>"eff_headcenter01",7=>"eff_eye01",15=>"eff_center01",_=>null };
            var marker=model && name!=null ? model.EffectNode(name) ?? model.MoveNode(name) : null;
            return marker ? marker.position : sourceNode(side,slot);
        }

        void TypeCutCamera(Camera camera,int tick)
        {
            UltraEffects.ZCue clip=null;
            Vector3 eye=Vector3.zero,look=Vector3.zero;
            float lens=typeCutLens;
            foreach (var cue in zEvents)
            {
                if (cue.Start>tick) continue;
                if (cue.Code is 41 or 42 or 43)
                {
                    clip=cue;
                    lens=zShots[cue.Args[1]][2][0]*Mathf.Rad2Deg;
                }
                if (cue.Code is not (33 or 34)) continue;
                // Some one-tick relative holds follow an animation without
                // any scripted eye/aim pair. Keep its clip until the cut.
                if (cue.RelativeCamera && clip!=null && eye==look) continue;
                clip=null;
                int offset=cue.Code==33 ? 0 : 2;
                var (move,lensWeight)=cue.CameraWeights(tick);
                var anchor=offset==0 ? ZOrigin : TypeCutOrigin(cue);
                eye=Vector3.LerpUnclamped(eye,(cue.RelativeCamera ? eye : anchor)+trainer.Facing*(ZVector(cue,offset)*.01f),move);
                look=Vector3.LerpUnclamped(look,(cue.RelativeCamera ? look : anchor)+trainer.Facing*(ZVector(cue,offset+3)*.01f),move);
                float fov=cue.Number(offset+6);
                if (fov>0) lens=Mathf.Lerp(lens,fov,lensWeight);
            }
            if (clip!=null)
            {
                var shot=zShots[clip.Args[1]];
                int frame=Math.Min(tick-clip.Start,shot[0].Length-1);
                trainer.ZShot(camera,frame,shot);
                if (clip.Code==41)
                    camera.transform.position+=TypeCutAnchor(clip.Args[2],clip.Args[3])-ZOrigin+trainer.Facing*(ZVector(clip,4)*.01f);
                // Code 42 stores its vector as the clip's origin, where code 41 stores
                // the anchor's position: Clangorous Soulblaze's sky shots (seq 993/995 frames 412-590) run 10 m up, with
                // Kommo-o (code 1, the same (0,1000,0)); without it their eye sat below the arena floor.
                else if (clip.Code==42)
                    camera.transform.position+=trainer.Facing*(ZVector(clip,2)*.01f);
            }
            else if (eye!=look)
            {
                camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(look-eye));
                camera.fieldOfView=lens;
            }
            ShakeZCamera(camera,tick);
            if (camera==battleCamera)
                foreach (var item in water)
                    if (item.Node.gameObject.activeSelf) item.FaceShot(camera.transform);
        }
    }

    // The code-22 tint shell over a BDSP model: a copy of each of its skinned meshes on the same bones (the meshes are
    // not readable, so the copy is not pushed out along the normals as PcBattleModel's is), alpha-blended over it with
    // the same material as PcBattleModel's shell. It follows the source's visibility and face shapes every frame.
    internal sealed class PcUltraShell : MonoBehaviour
    {
        internal Color Color;
        readonly List<(SkinnedMeshRenderer source,SkinnedMeshRenderer copy)> shells=new();
        Material tint;

        void Start()
        {
            tint=new Material(Shader.Find("UI/Default")) { renderQueue=3070 };
            foreach (var source in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!source.sharedMesh) continue;
                var go=new GameObject("Ultra tint") { layer=source.gameObject.layer };
                go.transform.SetParent(source.transform,false);
                var copy=go.AddComponent<SkinnedMeshRenderer>();
                copy.sharedMesh=source.sharedMesh;
                copy.rootBone=source.rootBone;
                copy.bones=source.bones;
                copy.localBounds=source.localBounds;
                copy.updateWhenOffscreen=true;
                copy.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                copy.receiveShadows=false;
                copy.sharedMaterials=Enumerable.Repeat(tint,source.sharedMesh.subMeshCount).ToArray();
                shells.Add((source,copy));
            }
            Debug.Log($"[Ultra tint] {name}: shell over {shells.Count} BDSP meshes");
        }

        void LateUpdate()
        {
            if (!tint) return;
            tint.color=new Color(Mathf.Clamp01(Color.r),Mathf.Clamp01(Color.g),Mathf.Clamp01(Color.b),Mathf.Clamp01(Color.a));
            foreach (var (source,copy) in shells)
            {
                if (!copy) continue;
                bool shown=Color.a>0 && source && source.enabled && !source.forceRenderingOff && source.gameObject.activeInHierarchy;
                copy.enabled=shown;
                if (!shown) continue;
                for (int i=0;i<copy.sharedMesh.blendShapeCount;i++) copy.SetBlendShapeWeight(i,source.GetBlendShapeWeight(i));
            }
        }

        void OnDestroy()
        {
            foreach (var (_,copy) in shells) if (copy) Destroy(copy.gameObject);
            if (tint) Destroy(tint);
        }
    }
}
#endif
