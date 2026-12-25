// PC platform layer: apply transformation shots only for the battle camera pass.
#if !SWITCH
using System.Collections.Generic;
using System.Linq;
using PcConvert;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        Camera battleCamera;
        float floor;
        Vector3 direction;
        bool registered, frameField;
        // Framing callbacks on either battler can precede or follow BeginShot. A
        // source sequence owns the entire camera stack until ReleaseCamera.
        static readonly HashSet<PcMegaSequence> shotOwners=new();
        internal static bool HasScriptedShot
        {
            get
            {
                foreach (var owner in shotOwners)
                    if (owner && owner.Playing) return true;
                return false;
            }
        }
        /// <summary>The camera fit option (PcGameOptions "mega.camerafit", a Lustre extension), installed by the game side.</summary>
        public static System.Func<bool> CameraFitOption;
        static bool CameraFit => CameraFitOption?.Invoke() == true;
        readonly Dictionary<Camera,(Vector3 position, Quaternion rotation, float fov, float near, float far)> saved = new();

        int gestureStart, gestureDuration;
        TrinityTimeline.Shot neckShot, fieldShot;
        (float x, float y, float z) trainerOffset;
        readonly List<(int start, int end, float angle, int ease)> rolls = new();

        Vector3 GroundOrigin => new Vector3(anchor.x, floor+(sequence?.StageHeight ?? 0), anchor.z);
        Vector3 LocalOffset((float x, float y, float z) p) =>
            Quaternion.LookRotation(direction) * new Vector3(-p.x, p.y, p.z);

        TrinityTimeline.Shake[] actorShake, trainerShake;
        int releaseFit;

        static TrinityTimeline.Shake[] ReadShake(TrinityTimeline timeline) => timeline.Events
            .Where(c => c.Command == "gfa/FieldCamera/CameraShake")
            .OrderBy(c => c.Start).Select(c => new TrinityTimeline.Shake(c)).ToArray();

        void ApplyShake(Transform camera)
        {
            var cues = trainer != null ? trainerShake : actorShake;
            if (cues == null) return;
            float frame = trainer != null ? gestureFrame + gestureStart : shotFrame;
            // A cue's start clears the other terms, so only the newest
            // started cue shakes. Apply once to the temporary shot, before
            // uploading its view. Camera-local axes and the signs follow the
            // X mirror of LocalOffset (our fit: the source's space is unread).
            for (int i = cues.Length - 1; i >= 0; --i)
            {
                var cue = cues[i];
                if (frame < cue.Start) continue;
                float value = cue.Sample(frame);
                switch (cue.Pattern)
                {
                    case 0: camera.position -= camera.right * value; break;
                    case 1: camera.position += camera.up * value; break;
                    case 2: camera.position += camera.forward * value; break;
                    case 3: camera.rotation *= Quaternion.AngleAxis(value, Vector3.right); break;
                    case 4: camera.rotation *= Quaternion.AngleAxis(-value, Vector3.up); break;
                    case 5: camera.rotation *= Quaternion.AngleAxis(-value, Vector3.forward); break;
                }
                break;
            }
        }

        void ReadTrainerShots(TrinityTimeline data)
        {
            trainerShake = ReadShake(data);
            var events = data.Events;
            gestureStart = events.First(c => c.Command == "CameraAnimation/Play").Start;
            gestureDuration = data.Duration - gestureStart;
            trainerOffset = events.First(c => c.Command == "GameObject/SetTranslation"
                && c.Target == "ik_player_demo").Vector("Translation");
            var shots = events.Where(c => c.Command == "gfa/CompositionCamera/CompositionCamera")
                .ToArray();
            neckShot = new TrinityTimeline.Shot(shots.First(c => c.Name("Node") == "neck"));
            fieldShot = new TrinityTimeline.Shot(shots.First(c => c.SizeClass == sequence.SizeClass));
            foreach (var cue in events.Where(c => c.Command == "gfa/FieldCamera/CameraRoll").OrderBy(c => c.Start))
                rolls.Add((cue.Start, cue.End, cue.Scalar("Roll"), cue.Ease));
        }

        Vector3 Orbit(Vector3 target, float length, float pitch, float yaw, Vector3 forward)
        {
            // The source and Unity have opposite handedness. Clamp only where
            // the local battlefield would intersect the near plane.
            float clearance = battleCamera ? battleCamera.nearClipPlane + .05f : .2f;
            float maxPitch = Mathf.Asin(Mathf.Clamp((target.y - floor - clearance) / length, -1, 1));
            float angle = Mathf.Min(pitch * Mathf.Deg2Rad, maxPitch);
            var axis = Quaternion.AngleAxis(-yaw, Vector3.up) * forward;
            return target + length * (Mathf.Cos(angle) * axis - Mathf.Sin(angle) * Vector3.up);
        }

        Vector3 CameraPosition(float frame, out float fieldOfView, out Vector3 aim)
        {
            var first = sequence.Shots[0];
            var lens = new Vector4(first.distance, first.fov, first.pitch, first.yaw);
            var offset = LocalOffset(first.offset);
            foreach (var shot in sequence.Shots)
            {
                if (frame < shot.start) break;
                float t = shot.Weight(frame);
                offset = Vector3.Lerp(offset, LocalOffset(shot.offset), t);
                lens = Vector4.Lerp(lens, new Vector4(shot.distance, shot.fov, shot.pitch, shot.yaw), t);
            }
            // AttachObj is bound to the battler origin. Its offsets are
            // absolute heights and must not follow the rising shell.
            aim = GroundOrigin + offset;
            // Full has explicit, size-selected distances on both sides of
            // the break. A second shell fit here also scales the close-up.
            fieldOfView = lens.y;
            return Orbit(aim,lens.x,lens.z,lens.w,direction);
        }

        Mesh posed;
        readonly List<Vector3> silhouettePoints=new();
        int measuredFrame=-1;
        float lift, pullback;

        // The source moves the actor during the reveal. Keep its camera
        // path fixed even when a local rig extends beyond the staged pose.
        float revealPitch, revealFov;
        void FrameReveal(Vector3 eye, ref Quaternion orientation, ref float fov, bool adjustLens=true)
        {
            // Ground clearance protects the actor from the local arena floor
            // independently of the optional pitch and lens corrections.
            bool checkFloor=scaled && sequence?.RevealMoves.Length>0;
            if (!adjustLens && !checkFloor) return;
            if (measuredFrame != Time.frameCount)
            {
                var actor = GetComponent<PcBattleModel>();
                if (!actor || !actor.ActiveSkin || !actor.HasPose) return;
                var skin = actor.ActiveSkin;
                if (!posed) posed = Own(new Mesh());
                skin.BakeMesh(posed);
                posed.GetVertices(silhouettePoints);
                if (silhouettePoints.Count == 0) return;
                var world = skin.localToWorldMatrix;
                if (checkFloor)
                {
                    float bottom = float.PositiveInfinity;
                    foreach (var vertex in silhouettePoints)
                        bottom = Mathf.Min(bottom, world.MultiplyPoint3x4(vertex).y);
                    if (bottom < floor)
                    {
                        transform.position += Vector3.up * (floor - bottom);
                        world = skin.localToWorldMatrix;
                    }
                }
                if (!adjustLens) { measuredFrame=Time.frameCount; return; }
                var view = Matrix4x4.TRS(eye, orientation, Vector3.one).inverse * world;
                float top = float.NegativeInfinity, low = float.PositiveInfinity;
                foreach (var vertex in silhouettePoints)
                {
                    var v = view.MultiplyPoint3x4(vertex);
                    if (v.z <= 0) continue;
                    top = Mathf.Max(top, v.y / v.z);
                    low = Mathf.Min(low, v.y / v.z);
                }
                if (low > top) return;
                top = Mathf.Atan(top) * Mathf.Rad2Deg;
                low = Mathf.Atan(low) * Mathf.Rad2Deg;
                // Keep the outline of the shuriken and feet inside the
                // viewport through the rising pose, including edge pixels.
                if (reversion?.Bond==true) { top+=1; low-=1; }
                revealFov = Mathf.Max(fov, top - low);
                revealPitch = Mathf.Clamp(0, top - revealFov * .5f, low + revealFov * .5f);
                measuredFrame = Time.frameCount;
            }
            if (!adjustLens) return;
            // Fitting the entire silhouette during a close-up can open the
            // lens past 150 degrees as the near plane crosses the model.
            float fit=reversion==null ? sequence.RevealMove.Weight(shotFrame) : 1;
            orientation *= Quaternion.Euler(-revealPitch*fit, 0, 0);
            fov = Mathf.Lerp(fov,revealFov,fit);
        }

        Vector3? floorRetreat;
        // Fit the animated silhouette, excluding empty space in the rig's
        // rest bounds. Share one measurement across all camera passes.
        void FitAppeal(ref Vector3 eye,ref Vector3 aim,float fov)
        {
            var axes=Quaternion.LookRotation(aim-eye);
            if (measuredFrame!=Time.frameCount)
            {
                var actor=GetComponent<PcBattleModel>();
                if (!actor || !actor.ActiveSkin || !actor.HasPose) return;
                var skin=actor.ActiveSkin;
                if (!posed) posed=Own(new Mesh());
                skin.BakeMesh(posed);
                posed.GetVertices(silhouettePoints);
                var view=Matrix4x4.TRS(eye,axes,Vector3.one).inverse*skin.localToWorldMatrix;
                float slope=Mathf.Tan(fov*Mathf.Deg2Rad*.5f);
                float above=float.NegativeInfinity,below=float.NegativeInfinity,side=0;
                foreach (var v in silhouettePoints)
                {
                    Vector3 point=view.MultiplyPoint3x4(v);
                    side=Mathf.Max(side,Mathf.Abs(point.x)/battleCamera.aspect-point.z*slope);
                    above=Mathf.Max(above,point.y-point.z*slope);
                    below=Mathf.Max(below,-point.y-point.z*slope);
                }
                if (silhouettePoints.Count==0) return;
                // Persistent jewels are particle meshes outside the baked skin.
                if (TryGetComponent<PcTeraCrown>(out var crown))
                    crown.FitAppeal(eye,axes,slope,battleCamera.aspect,ref side,ref above,ref below);
                // Keep the source eye and aim whenever the pose already fits.
                // Otherwise centre just the overflow and retreat along the view.
                float extra=Mathf.Max(0,(above+below)*.5f);
                float shift=Mathf.Clamp(0,above-extra,extra-below);
                float decay=measuredFrame<0 ? 0 : Mathf.Exp(-Time.deltaTime*8);
                lift=shift>lift ? shift : Mathf.Lerp(shift,lift,decay);
                float keep=moveTrack!=null ? 1 : TrinityTimeline.ReturnWeight(shotFrame,releaseFit,sequence.Duration);
                pullback=TrinityTimeline.FieldClearance(side,above,below,lift,slope,pullback,decay,keep);
                // The wait camera looks up at a tall battler. Backing out along
                // that ray can end under the arena floor, which is not drawn
                // from below. Back out over the floor instead.
                floorRetreat=null;
                float ground=transform.position.y+battleCamera.nearClipPlane;
                if ((eye+axes*new Vector3(0,lift,-pullback)).y<ground && eye.y>=ground)
                {
                    var forward=axes*Vector3.forward;
                    float back=TrinityTimeline.FloorRetreat(side,above,below,slope,forward.y,ground-eye.y);
                    floorRetreat=Vector3.up*(ground-eye.y)-Vector3.ProjectOnPlane(forward,Vector3.up).normalized*back;
                }
                measuredFrame=Time.frameCount;
            }
            if (floorRetreat is { } retreat)
            {
                aim+=retreat;
                eye+=retreat;
                return;
            }
            aim+=axes*Vector3.up*lift;
            eye+=axes*new Vector3(0,lift,-pullback);
        }

        TrinityPresentation.StageLighting actorLighting, gestureLighting;
        readonly List<(Light light,float intensity)> arenaLights=new();
        readonly List<(Renderer renderer,int slot,Material material,MaterialPropertyBlock saved,MaterialPropertyBlock active)> skies=new();
        bool lit;
        float ambientIntensity;
        Color fogColor;
        static readonly string[] skyColors={"_UpperColor","_LowerColor","_CloudColor","_ShadowColor"};

        // Field colour belongs to the arena. The battlers and imported
        // particle passes have their own colour tracks. Restore existing
        // overrides before the battle camera hands back to the UI.
        Color fieldTint=Color.white;
        readonly List<(MeshRenderer renderer,int slot,Material mat,int[] ids,MaterialPropertyBlock before,MaterialPropertyBlock active)> fieldSlots=new();
        bool fieldBound,fieldApplied;
        Color fieldFog;
        bool fieldHidden,fieldCleared;
        CameraClearFlags fieldClear;
        Color fieldSky;

        void ApplyMoveField()
        {
            // EffDispBg hides the whole field, including its sky and clear
            // colour. The authored background particles cover only the shot.
            if (fieldHidden && !fieldCleared)
            {
                fieldClear=battleCamera.clearFlags;
                fieldSky=battleCamera.backgroundColor;
                fieldCleared=true;
                battleCamera.clearFlags=CameraClearFlags.SolidColor;
                battleCamera.backgroundColor=Color.black;
            }
            if (fieldApplied || fieldTint==Color.white) return;
            if (!fieldBound)
            {
                fieldBound=true;
                foreach (var r in Object.FindObjectsByType<MeshRenderer>())
                {
                    if (r.gameObject.layer!=21 || !r.enabled || r.transform.IsChildOf(stage.transform) ||
                        r.transform.IsChildOf(attacker) || r.transform.IsChildOf(defender)) continue;
                    var materials=r.sharedMaterials;
                    for (int i=0;i<materials.Length;i++)
                    {
                        var mat=materials[i];
                        if (!mat) continue;
                        var names=mat.shader.name=="Delphis/Map/Sky" ? skyColors :
                            new[]{mat.HasProperty("_BaseColor") ? "_BaseColor" : "_Color"};
                        var ids=names.Where(name=>mat.HasProperty(name)).Select(name=>Shader.PropertyToID(name)).ToArray();
                        if (ids.Length!=0) fieldSlots.Add((r,i,mat,ids,new MaterialPropertyBlock(),new MaterialPropertyBlock()));
                    }
                }
            }
            fieldApplied=true;
            fieldFog=RenderSettings.fogColor;
            RenderSettings.fogColor=fieldFog*fieldTint;
            foreach (var f in fieldSlots)
            {
                if (!f.renderer || !f.mat) continue;
                f.renderer.GetPropertyBlock(f.before,f.slot);
                f.renderer.GetPropertyBlock(f.active,f.slot);
                if (f.active.isEmpty) f.renderer.GetPropertyBlock(f.active);
                foreach (int id in f.ids)
                    f.active.SetColor(id,fieldTint*(f.active.HasColor(id) ? f.active.GetColor(id) : f.mat.GetColor(id)));
                f.renderer.SetPropertyBlock(f.active,f.slot);
            }
        }

        void RestoreMoveField()
        {
            if (fieldCleared && battleCamera)
            {
                battleCamera.clearFlags=fieldClear;
                battleCamera.backgroundColor=fieldSky;
                fieldCleared=false;
            }
            if (!fieldApplied) return;
            fieldApplied=false;
            RenderSettings.fogColor=fieldFog;
            foreach (var f in fieldSlots)
                if (f.renderer) f.renderer.SetPropertyBlock(f.before.isEmpty ? null : f.before,f.slot);
        }

        /// <summary>The directional lights that light the battle layer (21). Replaces the deprecated Light.GetLights(type, layer):
        /// the lights of that type whose culling mask takes the layer.</summary>
        static IEnumerable<Light> ArenaDirectionalLights() =>
            Object.FindObjectsByType<Light>().Where(l=>l.type==LightType.Directional && (l.cullingMask&(1<<21))!=0);

        void FindStageLights()
        {
            if (actorLighting==null && gestureLighting==null) return;
            foreach (var light in ArenaDirectionalLights())
                if (light.isActiveAndEnabled) arenaLights.Add((light,light.intensity));
            // Battle arenas draw their own sky mesh. The camera background
            // color is behind it, so it cannot control the visible horizon.
            foreach (var r in Object.FindObjectsByType<MeshRenderer>())
            {
                if (r.gameObject.layer!=21 || !r.enabled) continue;
                var mats=r.sharedMaterials;
                for (int i=0;i<mats.Length;i++)
                    if (mats[i] && mats[i].shader.name=="Delphis/Map/Sky")
                        skies.Add((r,i,mats[i],new MaterialPropertyBlock(),new MaterialPropertyBlock()));
            }
        }

        void ApplyLighting()
        {
            var track=trainer!=null ? gestureLighting : actorLighting;
            if (lit || track==null) return;
            float frame=trainer!=null ? gestureFrame+gestureStart : shotFrame;
            float direct=track.Direct.Sample(frame,1);
            float ambient=track.Ambient.Sample(frame,1);
            if (direct==1 && ambient==1 && track.Fog.Idle(frame) && track.Sky.Idle(frame)) return;
            ambientIntensity=RenderSettings.ambientIntensity;
            fogColor=RenderSettings.fogColor;
            lit=true;
            for (int i=0;i<arenaLights.Count;i++)
            {
                var light=arenaLights[i].light;
                if (!light) continue;
                arenaLights[i]=(light,light.intensity);
                light.intensity*=direct;
            }
            RenderSettings.ambientIntensity=ambientIntensity*ambient;
            Color Sample(TrinityPresentation.LightTrack key,Color old)
            {
                var c=old.linear;
                return new Color(key.Sample(frame,c.r),key.Sample(frame,c.g),key.Sample(frame,c.b),old.a).gamma;
            }
            if (RenderSettings.fog) RenderSettings.fogColor=Sample(track.Fog,fogColor);
            foreach (var item in skies)
            {
                if (!item.renderer || !item.material) continue;
                item.renderer.GetPropertyBlock(item.saved,item.slot);
                item.renderer.GetPropertyBlock(item.active,item.slot);
                if (item.active.isEmpty) item.renderer.GetPropertyBlock(item.active);
                foreach (string property in skyColors)
                    if (item.material.HasProperty(property))
                        item.active.SetColor(property,Sample(track.Sky,item.active.HasColor(property)
                            ? item.active.GetColor(property) : item.material.GetColor(property)));
                item.renderer.SetPropertyBlock(item.active,item.slot);
            }
        }

        void RestoreLighting()
        {
            if (!lit) return;
            lit=false;
            foreach (var item in arenaLights)
                if (item.light) item.light.intensity=item.intensity;
            RenderSettings.ambientIntensity=ambientIntensity;
            if (RenderSettings.fog) RenderSettings.fogColor=fogColor;
            foreach (var item in skies)
                if (item.renderer) item.renderer.SetPropertyBlock(item.saved.isEmpty ? null : item.saved,item.slot);
        }

        Light stageLight;
        Quaternion lightRotation;
        bool lightMoved;

        void OrientStageLight()
        {
            // Both sides play the same staged shot in actor space. Rotate the
            // arena key with the stage too, or the arm shadow falls toward
            // the lens on one side and away from it on the other.
            if (lightMoved || !stageLight || !stageLight.isActiveAndEnabled) return;
            lightRotation=stageLight.transform.rotation;
            stageLight.transform.rotation=Quaternion.FromToRotation(Vector3.back,direction)*lightRotation;
            lightMoved=true;
        }

        void RestoreStageLight()
        {
            RestoreLighting();
            if (lightMoved && stageLight) stageLight.transform.rotation=lightRotation;
            lightMoved=false;
        }

        // A shot camera joined the render callbacks. What draws in its view goes behind it.
        internal static event System.Action ShotRegistered;

        void RegisterCamera()
        {
            if (sequence?.Boss==true)
                stageLight=ArenaDirectionalLights()
                    .Where(l=>l.isActiveAndEnabled && l.shadows!=LightShadows.None)
                    .OrderByDescending(l=>l==RenderSettings.sun).ThenByDescending(l=>l.intensity).FirstOrDefault();
            GetComponent<PcBattleFraming>()?.ClearReturn();
            FindStageLights();
            if (galarUnits) PrepareGalarLinear();
            registered = true;
            shotOwners.Add(this);
            RenderPipelineManager.beginCameraRendering += BeginShot;
            RenderPipelineManager.endCameraRendering += EndShot;
            ShotRegistered?.Invoke();
        }

        Vector3 TrainerEye(out Vector3 target, out float fov)
        {
            float frame = gestureFrame;
            float time = frame + gestureStart;
            bool hasClip = trainer.CameraPose(frame, out var eye, out var rotation, out fov);
            if (time < neckShot.start && hasClip)
            {
                target = eye + rotation * Vector3.forward;
                return eye;
            }
            var neck = trainer.Neck.position;
            var near = Orbit(neck, neckShot.distance, neckShot.pitch, neckShot.yaw, trainer.Facing * Vector3.forward);
            float blend = hasClip ? neckShot.Weight(time) : 1;
            target = hasClip ? Vector3.Lerp(eye + rotation * Vector3.forward * neckShot.distance, neck, blend) : neck;
            eye = Vector3.Lerp(eye, near, blend);
            fov = Mathf.Lerp(fov, neckShot.fov, blend);
            if (time < fieldShot.start) return eye;
            var focus = (fieldShot.node == "origin" ? GroundOrigin : anchor) + LocalOffset(fieldShot.offset);
            var far = Orbit(focus, fieldShot.distance, fieldShot.pitch, fieldShot.yaw, direction);
            float travel = fieldShot.Weight(time);
            target = Vector3.Lerp(target, focus, travel);
            fov = Mathf.Lerp(fov, fieldShot.fov, travel);
            return Vector3.Lerp(eye, far, travel);
        }

        bool viewErrorLogged;
        void BeginShot(ScriptableRenderContext context, Camera camera)
        {
            if (!Playing || !camera || saved.ContainsKey(camera)) return;
            if (camera != battleCamera && camera.name != "CharaEffectCam" && camera.name != "DepthCam") return;
            var t = camera.transform;
            saved.Add(camera, (t.position, t.rotation, camera.fieldOfView,camera.nearClipPlane,camera.farClipPlane));
            if (moveTrack!=null)
            {
                if (fieldDecals!=null && camera==battleCamera && distortionCamera)
                    distortionCamera.scriptableRenderer.EnqueuePass(fieldDecals);
                if (backdrop!=null && camera==battleCamera && distortionCamera)
                    distortionCamera.scriptableRenderer.EnqueuePass(backdrop);
                if (camera==battleCamera) ApplyMoveField();
                // Backstop for the render callback: an exception here would drop the rest of the battle camera stack
                // for the frame. The camera keeps its battle pose; the first error is logged with its trace.
                try { MoveView(camera); DrawGalarBackdrop(camera); DrawGalarRadial(camera); DrawHisuiPost(camera); }
                catch (System.Exception e)
                {
                    if (!viewErrorLogged) { Debug.LogException(e); moveAction?.Invoke("view_error",0); }
                    viewErrorLogged=true;
                }
                return;
            }
            if (zGesture)
            {
                int tick=reversion.Frame;
                if (typeCut!=null)
                {
                    TypeCutCamera(camera,tick);
                    if (camera==ScreenCamera()) DrawScreenLayer(camera,tick);
                    FitBackgroundPlane(camera);
                }
                else if (tick>=500)
                {
                    AttackCamera(camera,tick-500);
                    // Light That Burns the Sky's name card (5908: code 69 mode 6, code 91) is placed and drawn as a type cut's.
                    if (camera==ScreenCamera()) DrawScreenLayer(camera,tick-500);
                    // Face the flat column towards the shot without tilting
                    // its foot off the ground or accumulating a second rotation.
                    if (camera==battleCamera)
                        foreach (var part in water)
                            if (part.Pack is 5899 or 5900 && part.Node.gameObject.activeSelf)
                                part.Node.rotation=t.rotation*Quaternion.Euler(0,180,0)*Quaternion.Inverse(trainer.Facing)*part.SampledRotation;
                            else if (part.Pack==5906 && part.Node.gameObject.activeSelf)
                                part.Node.rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(t.forward,Vector3.up))*Quaternion.Inverse(trainer.Facing)*part.SampledRotation;
                }
                else if (tick>=421) trainer.ZShot(camera,tick-421,zRelease);
                else if (tick>=240) trainer.ZShot(camera,tick-240,zCharge);
                else
                {
                    trainer.ZShot(camera,tick);
                    // 1010's relative code 33 eases the two points, while
                    // the same independent linear lens track runs as in 1011.
                    float progress=Mathf.InverseLerp(202,221,tick);
                    float pull=UltraEffects.BondScene.Ramp(3,progress);
                    t.position+=trainer.Facing*Vector3.forward*(.5f*pull);
                    var aim=t.position+t.forward*10+Vector3.up*2.5f;
                    t.rotation=Quaternion.Slerp(t.rotation,Quaternion.LookRotation(aim-t.position),pull);
                    camera.fieldOfView=Mathf.Lerp(camera.fieldOfView,55,progress);
                }
                if (typeCut==null && tick<UltraEffects.ZAttackStart && gestureCues!=null)
                    ShakeZCamera(camera,tick,gestureCues);
                // Project the motes between the two animated subjects only
                // after installing the shot, never through the field camera.
                if (camera==battleCamera) DrawReversion(t.rotation);
                if (camera==battleCamera)
                    for (int i=0;i<planes.Count;i++)
                    {
                        var layer=reversion.Banks[i].layer;
                        if (!planes[i].gameObject.activeSelf) continue;
                        zParticles.TryGetValue(layer,out var attack);
                        if (attack!=null && layer.Source.Facing==8 && typeCut==null)
                        {
                            var horizontal=Vector3.ProjectOnPlane(t.forward,Vector3.up).normalized;
                            planes[i].rotation=Quaternion.LookRotation(horizontal);
                            // The light shaft runs on the near face of the column.
                            planes[i].position=AttackTransform(attack,tick-500).position-horizontal*.85f;
                        }
                        else if (attack==null || layer.Source.Facing!=2) planes[i].rotation=t.rotation;
                        if (attack!=null ? attack.Args[3]==1 : layer.Id is 4125 or 3863 or 3866)
                        {
                            // The three trainer-cut groups from sequence 1010 also
                            // carry a constant command 53 translation (0,0,10).
                            var delta=attack==null ? new Vector3(0,0,.1f) :
                                Quaternion.Inverse(trainer.Facing)*(AttackTransform(attack,tick-zOffset).position-ZOrigin);
                            PlaceZParticles(camera,planes[i],delta,attack!=null && typeCut!=null);
                        }
                    }
                return;
            }
            if (bondScene?.Burst==true && reversion.Frame>=bondScene.FieldReturn) return;
            if (brief && reversion?.Bond==true && bondScene?.Burst!=true)
            {
                // Keep the field view. Only compensate for the part of the
                // rising pose outside the screen, then restore it in EndShot.
                if (reversion.Appealed)
                {
                    var fieldRotation=t.rotation;
                    float fieldLens=camera.fieldOfView;
                    FrameReveal(t.position,ref fieldRotation,ref fieldLens);
                    t.rotation=fieldRotation;
                    camera.fieldOfView=fieldLens;
                }
                return;
            }
            if (bondScene!=null && reversion.Frame<bondScene.Camera[0].start) return;
            if (camera==battleCamera) ApplyLighting();
            if (trainer == null && reversion == null && (sequence.Shots.Count == 0 || OnField))
            {
                // Short keeps the field camera; Z-A's pcshort / growshort have no CompositionCamera and only shake it. The fit
                // below (the shell's cone, the appeal clearance, the field frame of a Full Primal) is a Lustre addition, played
                // only with its option (mega.camerafit, off by default).
                bool fitCamera = CameraFit;
                if (ShortMega && fitCamera)
                {
                    // Fit the shell's tangent cone
                    // during charge and return to the field lens after impact.
                    float weight = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, sequence.ChargeStart, shotFrame))
                        * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(impactTick * .5f, sequence.Duration, shotFrame));
                    // Measure the destination lens from its final eye.
                    // Measuring from the moving eye narrows the lens mid-blend.
                    var ray = anchor - t.position;
                    float distance = ray.magnitude;
                    // The field lens may initially show only the feet of
                    // a tall imported base. Blend its clearance out as the
                    // shell takes over, before fitting the incoming form.
                    if (shotFrame<sequence.ChargeStart)
                    {
                        var entry=t.position;
                        var look=entry+t.forward;
                        FitAppeal(ref entry,ref look,camera.fieldOfView);
                        t.position=Vector3.Lerp(entry,t.position,weight);
                    }
                    else if (shotFrame<impactTick*.5f)
                    {
                        lift=pullback=0;
                        measuredFrame=-1;
                    }
                    if (distance > radius && weight > 0)
                    {
                        float fit = TrinityTimeline.SphereFov(radius, distance, camera.aspect);
                        t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(ray), weight);
                        camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, Mathf.Max(camera.fieldOfView, fit), weight);
                    }
                }
                // Both modes return to the same field view. Release only
                // unused clearance when the original lens takes over.
                if (fitCamera && ((ShortMega && shotFrame>=impactTick*.5f) || (!brief && OnField)))
                {
                    var eye=t.position;
                    var aim=eye+t.forward;
                    FitAppeal(ref eye,ref aim,camera.fieldOfView);
                    var actor=GetComponent<PcBattleModel>();
                    if (actor && actor.enabled && (OnField || shotFrame>=releaseFit))
                    {
                        var original=saved[camera];
                        actor.RememberView(camera,original.position,original.rotation,original.fov,eye-original.position);
                    }
                    t.position=eye;
                }
                else if (frameField && fitCamera)
                {
                    var local = Quaternion.Inverse(t.rotation) * (GroundOrigin - t.position);
                    if (local.z>0)
                    {
                        float low = Mathf.Atan2(local.y,local.z);
                        float high = Mathf.Atan2(local.y+3*radius,local.z);
                        float half = camera.fieldOfView*Mathf.Deg2Rad*.5f;
                        if (high>half || low< -half)
                        {
                            float bottom = Mathf.Min(low,-half);
                            float top = Mathf.Max(high,half);
                            t.rotation *= Quaternion.Euler(-(top+bottom)*.5f*Mathf.Rad2Deg,0,0);
                            camera.fieldOfView=(top-bottom)*Mathf.Rad2Deg;
                        }
                    }
                }
                ApplyShake(t);
                if (camera==battleCamera)
                {
                    ViewBlock(camera);
                    if (frameField || ShortMega) GetComponent<PcBattleModel>()?.Polish(camera);
                }
                return;
            }
            var target = center;
            var position = reversion != null ? PrimalEye(out target, out float fov)
                : trainer != null ? TrainerEye(out target, out fov) : CameraPosition(shotFrame, out fov, out target);
            var orientation = Quaternion.LookRotation(target - position);
            if (trainer != null)
            {
                float frame = gestureFrame;
                float time = frame + gestureStart;
                if (time < neckShot.start && trainer.CameraPose(frame, out _, out var rotation, out _))
                    orientation = rotation;
                float roll = 0;
                foreach (var cue in rolls)
                    roll = Mathf.Lerp(roll, cue.angle, TrinityTimeline.Ease(cue.ease, cue.start, cue.end, time));
                orientation *= Quaternion.Euler(0, 0, roll);
            }
            // Preserve the authored orbit. Correct only the part of a revealed
            // pose outside the vertical frame, including stationary roots.
            if (trainer == null && reversion == null && !brief && shotFrame >= sequence.Reveal)
                FrameReveal(position, ref orientation, ref fov, CameraFit);
            if (reversion?.Bond==true && reversion.Appealed)
                FrameReveal(position,ref orientation,ref fov);
            if (camera==battleCamera) OrientStageLight();
            t.SetPositionAndRotation(position, orientation);
            camera.fieldOfView = fov;
            ApplyShake(t);
            if (camera==battleCamera) ViewBlock(camera);
            // The temporary shot differs from the camera restored after each
            // render. Reflections must follow the eye that actually sees them.
            if (camera == battleCamera && (reversion != null || coiled || sequence.Boss))
                GetComponent<PcBattleModel>()?.Polish(camera);
        }

        void EndShot(ScriptableRenderContext context, Camera camera)
        {
            if (!saved.TryGetValue(camera, out var old)) return;
            if (camera==battleCamera) { RestoreMoveField(); RestoreStageLight(); }
            saved.Remove(camera);
            // Restoring this render's pose also undoes both shake tracks.
            sourceShaken.Remove(camera);
            cameraShakes.Remove(camera);
            RestoreCamera(camera, old);
        }

        static void RestoreCamera(Camera camera, (Vector3 position, Quaternion rotation, float fov, float near, float far) old)
        {
            if (!camera) return;
            camera.transform.SetPositionAndRotation(old.position, old.rotation);
            camera.fieldOfView = old.fov;
            if (camera.nearClipPlane!=old.near) camera.nearClipPlane=old.near;
            if (camera.farClipPlane!=old.far) camera.farClipPlane=old.far;
        }

        // The field and the actors render on separate URP cameras. An
        // overlay can clear depth and replace _CameraDepthTexture. Draw the
        // field-only projectors on the base camera after its depth resolve,
        // before the actors that their native stencil excludes.
        sealed class FieldDecals : ScriptableRenderPass
        {
            internal readonly List<Effect> Layers=new();
            readonly MaterialPropertyBlock inputs=new();
            RenderTexture fieldMask;
            bool logged;

            internal FieldDecals()
            {
                renderPassEvent=RenderPassEvent.BeforeRenderingTransparents;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            sealed class DrawData
            {
                public TextureHandle Colour,Depth;
                public FieldDecals Pass;
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer context)
            {
                bool any=false;
                foreach (var fx in Layers) if (MoveBackdrop.Visible(fx)) { any=true; break; }
                if (!any) return;
                var scene=context.Get<UniversalResourceData>();
                if (!scene.cameraDepthTexture.IsValid() || !scene.activeColorTexture.IsValid()) return;
                using var builder=graph.AddUnsafePass<DrawData>("Violet field decals",out var data);
                data.Pass=this;
                data.Colour=scene.activeColorTexture;
                data.Depth=scene.cameraDepthTexture;
                builder.UseTexture(data.Colour,AccessFlags.ReadWrite);
                builder.UseTexture(data.Depth,AccessFlags.Read);
                builder.SetRenderFunc(static (DrawData draw,UnsafeGraphContext ctx)=>
                    draw.Pass.Draw(CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd),
                        (RTHandle)draw.Colour,(RTHandle)draw.Depth));
            }

            void Draw(CommandBuffer command,RTHandle colour,RTHandle depth)
            {
                // Use the resolved camera depth (also when the attachment
                // is multisampled). The volume shaders disable hardware Z.
                var texture=depth.rt;
                if (!texture) return;
                // Only the field has drawn. Its low stencil bits are in the
                // accepted set, represented by 0. texelFetch needs one texel
                // per screen pixel even though every class here is accepted.
                if (!fieldMask || fieldMask.width!=texture.width || fieldMask.height!=texture.height)
                {
                    Release();
                    fieldMask=new RenderTexture(texture.width,texture.height,0,RenderTextureFormat.R8,RenderTextureReadWrite.Linear)
                        { name="Violet field stencil",filterMode=FilterMode.Point };
                }
                if (!fieldMask.IsCreated())
                {
                    if (!fieldMask.Create()) return;
                    command.SetRenderTarget(fieldMask);
                    command.ClearRenderTarget(false,true,Color.clear);
                }
                if (!logged)
                {
                    logged=true;
                    Debug.Log($"[SV move] field decals: {Layers.Count} projectors, camera depth {texture.width}x{texture.height} {texture.format}, MSAA {texture.antiAliasing}");
                }
                inputs.SetTexture("_CameraDepthTexture",texture);
                inputs.SetTexture("Stencil",fieldMask);
                command.SetRenderTarget(colour);
                foreach (var fx in Layers)
                    if (MoveBackdrop.Visible(fx))
                        command.DrawMesh(fx.Program.Geometry,fx.Renderer.localToWorldMatrix,fx.Material,0,0,inputs);
            }

            internal void Release()
            {
                inputs.Clear();
                if (fieldMask) UnityEngine.Object.Destroy(fieldMask);
                fieldMask=null;
            }
        }

        FieldDecals fieldDecals;
        void BindFieldDecal(Effect fx)
        {
            fieldDecals??=new FieldDecals();
            fx.Renderer.forceRenderingOff=true;
            fieldDecals.Layers.Add(fx);
            fieldDecals.Layers.Sort((a,b)=>a.Material.renderQueue.CompareTo(b.Material.renderQueue));
        }

        // Move distortion must include transparent attacks and their glows. Keep the
        // copy separate from the UI camera's grab and the active attachment.
        sealed class MoveBackdrop : ScriptableRenderPass
        {
            public RTHandle Target;
            public readonly List<Effect> Layers=new();
            sealed class DrawData { public List<Effect> Layers; public RTHandle Target; public TextureHandle Color,Depth; }
            // One unsafe pass, with the copy target used as it is (not imported): RenderGraph.ImportTexture and
            // CreateTexture(TextureDesc) differ between URP Core compiled with UNITY_ENABLE_CHECKS (the editor's script
            // assemblies: an extra caller file/line pair) and without (a player's), so a player assembly compiled against one
            // fails with MissingMethodException against the other. AddUnsafePass has the same signature in both.
            public override void RecordRenderGraph(RenderGraph graph,ContextContainer context)
            {
                if (Target==null || !Layers.Any(Visible)) return;
                var scene=context.Get<UniversalResourceData>();
                using var builder=graph.AddUnsafePass<DrawData>("Move refraction",out var data);
                data.Layers=Layers;
                data.Target=Target;
                data.Color=scene.activeColorTexture;
                data.Depth=scene.activeDepthTexture;
                builder.UseTexture(data.Color,AccessFlags.ReadWrite);
                builder.UseTexture(data.Depth,AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (DrawData draw,UnsafeGraphContext ctx)=>
                {
                    var cmd=CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                    // The grab shader samples 1-v. Flip the copy to preserve the
                    // original projection in the URP intermediate render target.
                    cmd.Blit((RTHandle)draw.Color,draw.Target,new Vector2(1,-1),new Vector2(0,1));
                    cmd.SetRenderTarget((RTHandle)draw.Color,(RTHandle)draw.Depth);
                    foreach (var fx in draw.Layers)
                        if (!Visible(fx)) continue;
                        else if (fx.Program.Stripe!=null) fx.Program.Stripe.Draw(cmd,fx.Program.Geometry,fx.Renderer.localToWorldMatrix);
                        else cmd.DrawMesh(fx.Program.Geometry,fx.Renderer.localToWorldMatrix,fx.Material,0,0);
                });
            }

            internal static bool Visible(Effect fx)=>fx.Renderer && fx.Renderer.enabled &&
                fx.Renderer.gameObject.activeInHierarchy && fx.Material && fx.Program.Geometry && fx.Program.Geometry.vertexCount!=0;
        }
        MoveBackdrop backdrop;
        void BindBackdrop(Effect fx)
        {
            if (backdrop==null)
            {
                var image=Own(new RenderTexture(battleCamera.pixelWidth,battleCamera.pixelHeight,0,RenderTextureFormat.DefaultHDR));
                image.wrapMode=TextureWrapMode.Clamp;
                if (!image.Create()) throw new System.IO.InvalidDataException("Missing move scene color");
                // The backdrop samples display colour. Keep both passes in
                // URP's post-transparent range with the linear encode first.
                backdrop=new MoveBackdrop { Target=RTHandles.Alloc(image),renderPassEvent=RenderPassEvent.AfterRenderingTransparents+1 };
            }
            // Keep the emitter out of its own input. Its normal enabled
            // flag still tracks birth, lifetime and generated geometry.
            fx.Renderer.forceRenderingOff=true;
            backdrop.Layers.Add(fx);
            fx.Material.SetTexture("_MoveBackdrop",backdrop.Target.rt);
        }

        // Ultra Sun draws its screen layer (code 69 mode 6: the move-name cards) in a pass of its own after the world, so
        // nothing in the scene covers it: the recordings show the card whole over close battlers and flashes. Lustre draws
        // those parts last, on the stack's last camera after its post-processing and the Z-A chain: with the card in the
        // effect camera's transparents, the chain's depth-based blur laid its copy of the picture, taken before the card, over every
        // far pixel (701 and 724 kept the card only where a near battler stood) and bloom washed it out. They draw against a
        // cleared depth buffer, so the card's parts still test against each other as their materials
        // say (701's sandstorm band behind the name), with the programs' display-space output (_PcLinearTarget 0).
        sealed class ScreenLayer : ScriptableRenderPass
        {
            public List<(MeshRenderer renderer,MeshFilter filter)> Parts;
            static RenderTexture depth;
            sealed class DrawData
            {
                public List<(MeshRenderer renderer,MeshFilter filter)> Parts;
                public TextureHandle Color,DisplayDepth;
                public RenderTexture CameraTarget;
                public bool Display;
            }
            public override void RecordRenderGraph(RenderGraph graph,ContextContainer context)
            {
                if (Parts==null || !Parts.Any(Visible)) return;
                var scene=context.Get<UniversalResourceData>();
                using var builder=graph.AddUnsafePass<DrawData>("Z screen layer",out var data);
                data.Parts=Parts;
                data.Color=scene.activeColorTexture;
                // The stack has finished its world draws. On a display use
                // URP's own matching depth attachment (including MSAA), never
                // a custom texture paired with a swapchain colour buffer.
                data.CameraTarget=scene.isActiveTargetBackBuffer ? context.Get<UniversalCameraData>().targetTexture : null;
                data.Display=scene.isActiveTargetBackBuffer && data.CameraTarget==null;
                data.DisplayDepth=data.Display ? scene.backBufferDepth : TextureHandle.nullHandle;
                builder.UseTexture(data.Color,AccessFlags.ReadWrite);
                if (data.DisplayDepth.IsValid()) builder.UseTexture(data.DisplayDepth,AccessFlags.Write);
                builder.SetRenderFunc(static (DrawData draw,UnsafeGraphContext ctx)=>
                {
                    var cmd=CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                    if (draw.DisplayDepth.IsValid()) cmd.SetRenderTarget((RTHandle)draw.Color,(RTHandle)draw.DisplayDepth);
                    else if (draw.Display) cmd.SetRenderTarget((RTHandle)draw.Color); // depthless display: retain queue order
                    else
                    {
                        // An imported camera target can be wrapped by identifier only.
                        var color=((RTHandle)draw.Color).rt ?? draw.CameraTarget;
                        int width=color ? color.width : Screen.width,height=color ? color.height : Screen.height;
                        int samples=color ? Mathf.Max(1,color.antiAliasing) : 1;
                        if (!depth || depth.width!=width || depth.height!=height || depth.antiAliasing!=samples)
                        {
                            if (depth) { depth.Release(); Object.Destroy(depth); }
                            depth=new RenderTexture(width,height,24,RenderTextureFormat.Depth) { name="Z screen layer depth",antiAliasing=samples };
                            depth.Create();
                        }
                        cmd.SetRenderTarget((RenderTargetIdentifier)(RTHandle)draw.Color,new RenderTargetIdentifier(depth));
                    }
                    // Keep world colour. Only the card parts may occlude one another.
                    if (!draw.Display || draw.DisplayDepth.IsValid()) cmd.ClearRenderTarget(true,false,Color.clear);
                    cmd.SetGlobalFloat(PcZaPostFeature.LinearTarget,0);
                    foreach (var part in draw.Parts.Where(Visible).OrderBy(p=>p.renderer.sharedMaterial.renderQueue))
                        cmd.DrawMesh(part.filter.sharedMesh,part.renderer.localToWorldMatrix,part.renderer.sharedMaterial,0,0);
                });
            }

            // The layer's own depth buffer outlives the pass (one per resolution); freed with the cut's camera.
            internal static void Release()
            {
                if (!depth) return;
                depth.Release();
                Object.Destroy(depth);
                depth=null;
            }

            static bool Visible((MeshRenderer renderer,MeshFilter filter) part)=>part.renderer && part.renderer.enabled &&
                part.renderer.gameObject.activeInHierarchy && part.renderer.sharedMaterial && part.filter &&
                part.filter.sharedMesh && part.filter.sharedMesh.vertexCount!=0;
        }
        readonly List<(MeshRenderer renderer,MeshFilter filter)> screenParts=new();
        ScreenLayer screenLayer;

        // The last active camera of the battle stack (in battle DepthCam): the one that resolves the final picture.
        Camera ScreenCamera()
        {
            if (!battleCamera) return null;
            Camera last=battleCamera;
            if (battleCamera.TryGetComponent<UniversalAdditionalCameraData>(out var data) && data.renderType==CameraRenderType.Base)
                foreach (var overlay in data.cameraStack)
                    if (overlay && overlay.isActiveAndEnabled) last=overlay;
            return last;
        }

        void DrawScreenLayer(Camera camera,int tick)
        {
            PlaceScreenParts(camera,tick);
            if (screenParts.Count==0) return;
            // A camera without additional data renders through the pipeline's default renderer.
            var renderer=camera.TryGetComponent<UniversalAdditionalCameraData>(out var data)
                ? data.scriptableRenderer : UniversalRenderPipeline.asset?.scriptableRenderer;
            if (renderer==null) return;
            // After PcZaPost's chain (AfterRenderingPostProcessing+1 to the screen, AfterRendering+11 to a target texture).
            // No requiresIntermediateTexture: asked from the stack's last camera it changed how BDSP's own battlers come out
            // (701's Snorlax went from teal to navy).
            screenLayer??=new ScreenLayer { Parts=screenParts };
            screenLayer.renderPassEvent=battleCamera.targetTexture==null ? RenderPassEvent.AfterRenderingPostProcessing+2 : RenderPassEvent.AfterRendering+12;
            renderer.EnqueuePass(screenLayer);
        }

        UniversalAdditionalCameraData distortionCamera;
        CameraOverrideOption colorOption,depthOption;

        // The translated refraction pass samples both the opaque scene and
        // its depth. An overlay cannot request these copies from its base.
        bool RequestSceneTextures()
        {
            if (distortionCamera) return true;
            if (!battleCamera || !battleCamera.TryGetComponent<UniversalAdditionalCameraData>(out var data) ||
                data.renderType!=CameraRenderType.Base) return false;
            distortionCamera=data;
            colorOption=data.requiresColorOption;
            depthOption=data.requiresDepthOption;
            data.requiresColorOption=CameraOverrideOption.On;
            data.requiresDepthOption=CameraOverrideOption.On;
            return true;
        }

        void ReleaseCamera()
        {
            RestoreMoveField();
            ScreenLayer.Release();
            shieldLinear?.Release();
            shieldLinear=null;
            fieldDecals?.Release();
            fieldDecals=null;
            if (backdrop!=null)
            {
                backdrop.Target.Release();
                backdrop.Target=null;
                backdrop=null;
            }
            if (distortionCamera)
            {
                distortionCamera.requiresColorOption=colorOption;
                distortionCamera.requiresDepthOption=depthOption;
                distortionCamera=null;
            }
            if (!registered) return;
            RestoreStageLight();
            registered = false;
            shotOwners.Remove(this);
            RenderPipelineManager.beginCameraRendering -= BeginShot;
            RenderPipelineManager.endCameraRendering -= EndShot;
            foreach (var entry in saved) RestoreCamera(entry.Key, entry.Value);
            saved.Clear();
        }
    }
}
#endif
