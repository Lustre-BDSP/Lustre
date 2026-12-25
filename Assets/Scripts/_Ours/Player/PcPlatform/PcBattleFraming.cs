// PC platform layer: keep move selection and replacement shots outside the battlers.
#if !SWITCH
using System;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using PcConvert;
using UnityEngine;
using UnityEngine.Rendering;

namespace PcPlatform
{
    public sealed partial class PcBattleFraming : MonoBehaviour
    {
        delegate void DefaultView(ref Vector3 eye,ref Vector3 angles,ref float lens,ref float near,ref float far);
        Func<bool> selecting,commands,nativeMove;
        DefaultView placement;
        readonly Dictionary<Camera,(Vector3 eye,Quaternion rotation,float lens)> saved=new();

        // All battlers see the same render callbacks in subscription order. Only the
        // first correction owns the unmodified pose, even if another crown needs more room.
        static readonly HashSet<Camera> corrected=new();
        void Save(Camera camera)
        {
            if (!corrected.Add(camera)) return;
            var t=camera.transform;
            saved[camera]=(t.position,t.rotation,camera.fieldOfView);
        }

        // The native wait camera can hold its exact pose after a scripted
        // reset. Keep the fitted view for that pose only, across all passes.
        readonly Dictionary<Camera,(Vector3 eye,Quaternion rotation,float lens,Vector3 shift)> returns=new();
        internal void KeepReturn(Camera camera,Vector3 eye,Quaternion rotation,float lens,Vector3 shift)
        {
            returns[camera]=(eye,rotation,lens,shift);
        }

        internal void ClearReturn()=>returns.Clear();

        static int replacementFrame=-1;
        static Vector3 landing;

        // The arriving model can still be in the air when the camera
        // collapses onto its landing mark. Use the field position for
        // that frame, including the depth and character passes.
        public static void WatchReplacement(Vector3 origin)
        {
            replacementFrame=Time.frameCount;
            landing=origin;
        }

        public static void Watch(GameObject owner)
        {
            if (!owner.GetComponent<PcBattleFraming>()) owner.AddComponent<PcBattleFraming>();
        }

        // The game sorts some models' parts by hand (RenderPriorityController): it gives them boxes 2 km wide whose centres order them.
        // 45 species have such parts, Spinda's spots among them; the camera stood 7 km away while Beedrill, Muk or Palkia fainted.
        const float SortedExtent=500;

        /// <summary>The box a model is drawn in, without the parts the game sorts by hand, whose own say nothing of where they are. A model
        /// of only such parts is measured by its meshes as they were made.</summary>
        public static bool Box(IEnumerable<Renderer> parts,out Bounds box)
        {
            box=default;
            Bounds rest=default;
            bool any=false,sorted=false;
            foreach (var part in parts)
            {
                if (!part) continue;
                if (part is SkinnedMeshRenderer skin && skin.localBounds.extents.x>=SortedExtent)
                {
                    if (!skin.sharedMesh) continue;
                    var made=skin.sharedMesh.bounds;
                    var place=skin.transform;
                    var own=new Bounds(place.TransformPoint(made.center),Vector3.Scale(made.size,place.lossyScale));
                    if (sorted) rest.Encapsulate(own); else rest=own;
                    sorted=true;
                    continue;
                }
                if (any) box.Encapsulate(part.bounds); else box=part.bounds;
                any=true;
            }
            if (!any) box=rest;
            return any || sorted;
        }

        void Bind()
        {
            try
            {
                // The game assembly is generated after the player has been built.
                var game=Type.GetType("Mega.MegaUi, Assembly-CSharp",true).Assembly;
                selecting=(Func<bool>)game.GetType("Mega.MegaUi").GetProperty("ListOpen").GetMethod.CreateDelegate(typeof(Func<bool>));
                var type=game.GetType("Dpr.Battle.View.BattleViewCore",true);
                var core=type.GetProperty("Instance",BindingFlags.Public|BindingFlags.Static|BindingFlags.FlattenHierarchy).GetValue(null);
                var view=type.GetProperty("ViewSystem").GetValue(core);
                if (view==null) return;
                var ui=type.GetProperty("UISystem")?.GetValue(core);
                var list=ui?.GetType().GetProperty("ActionList")?.GetValue(ui);
                if (list?.GetType().GetProperty("IsFocus")?.GetMethod is MethodInfo focus)
                    commands=(Func<bool>)focus.CreateDelegate(typeof(Func<bool>),list);
                var method=game.GetType("Dpr.Battle.View.Systems.BattleViewSystem").GetMethod("GetDefaultCamera",
                    BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
                placement=(DefaultView)method.CreateDelegate(typeof(DefaultView),view);
                // StartWazaEffectCore sets this state for the lifetime of the native move
                // sequence. Do not replace the send-out, waiting or faint cameras.
                var phase=view.GetType().GetProperty("WazaSequence",BindingFlags.NonPublic|BindingFlags.Instance);
                if (phase!=null && phase.PropertyType.IsEnum &&
                    Enum.IsDefined(phase.PropertyType,"SEQ_WAZA_PLAY_WAIT"))
                {
                    var running=Enum.Parse(phase.PropertyType,"SEQ_WAZA_PLAY_WAIT");
                    nativeMove=()=>running.Equals(phase.GetValue(view));
                }
            }
            catch (Exception ex) { Debug.LogWarning("[Battle framing] "+ex.Message); enabled=false; }
        }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering+=Begin;
            RenderPipelineManager.endCameraRendering+=End;
            EnterStepBack();
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering-=Begin;
            RenderPipelineManager.endCameraRendering-=End;
            LeaveStepBack();
            foreach (var pair in saved)
            {
                corrected.Remove(pair.Key);
                if (pair.Key) Restore(pair.Key,pair.Value);
            }
            saved.Clear();
            ClearReturn();
            waits.Clear();
            posedFrame=-1;
            if (posed) Destroy(posed);
            if (look) Destroy(look);
            points.Clear();
            skinFrame=-1;
            FaintTick=-1;
            faintUntil=-1;
            placement=null;
            selecting=commands=nativeMove=null;
        }

        internal PcTeraCrown Crown;

        void Begin(ScriptableRenderContext context,Camera camera)
        {
            if (!camera || saved.ContainsKey(camera) ||
                camera.name is not ("BattleCamera_Main" or "DepthCam" or "CharaEffectCam")) return;
            // A single authored faint shot owns the field, regardless of which
            // battler subscribed first. Do not subsequently fit the hidden crown.
            if (faintView && faintView.isActiveAndEnabled && faintView.Crown &&
                faintView.Crown.isActiveAndEnabled && faintView.ComposeFaint(camera)) return;
            if (!corrected.Contains(camera)) Place(camera);
            if (!isActiveAndEnabled) return;
            if (faintUntil<0 && !corrected.Contains(camera) && !PcMegaSequence.HasScriptedShot &&
                placement!=null && !camera.orthographic && VisibleBody())
            {
                if (nativeMove!=null) CheckNativeImpact(camera);
                if (!isActiveAndEnabled) return;
                if (!corrected.Contains(camera) && PcMegaSequence.CameraFitOption?.Invoke()==true)
                    DefaultPlacement(camera,checkOnly:true);
            }
            KeepOutside(camera);
            if (!Crown || !Crown.isActiveAndEnabled) return;
            float pull=Crown.Fit(camera);
            if (pull<=0) return;
            var t=camera.transform;
            Save(camera);
            t.position-=t.forward*pull;
        }

        // Violet CompositionCamera. Resolve the node and
        // actor direction at each command, before recall shrinks the skeleton.
        // Cache world endpoints so skipped render frames still cross hard cuts.
        struct FaintShot
        {
            public int start,end,ease;
            public string node;
            public bool autoRotate;
            public Vector3 offset;
            public float x,y,fov;
        }

        static PcBattleFraming faintView;
        readonly List<FaintShot> shots=new();
        Func<string,Vector3> faintLocator;
        int faintTick=-1,resetTick,sampled;
        (Vector3 eye,Vector3 ray,Vector3 up,float lens) previous,current;

        // An exact reverse cut can place eye and target on top of each other.
        // Keep a valid pose if a view direction is undefined for one sample.
        internal static Quaternion CompositionRotation(Vector3 ray,Vector3 up,Quaternion fallback) =>
            Vector3.Cross(ray,up).sqrMagnitude>1e-10f ? Quaternion.LookRotation(ray,up) : fallback;

        internal int FaintTick
        {
            set
            {
                if (value<0 || value<faintTick) sampled=0;
                faintTick=value;
                if (shots.Count>0 && value>=shots[0].start && value<resetTick)
                    faintView=this;
                else if (faintView==this) faintView=null;
            }
        }

        internal void PrepareFaintCamera(TrinityTimeline track,int size,bool playerSide,Func<string,Vector3> locator)
        {
            FaintTick=-1;
            shots.Clear();
            faintLocator=locator;
            resetTick=int.MaxValue;
            if (track==null || locator==null) return;
            try
            {
                foreach (var cue in track.Events)
                {
                    if (cue.Command=="Title/Battle/ResetBattleCamera") resetTick=Math.Min(resetTick,cue.Start);
                    if (cue.Command!="Title/Battle/CompositionCamera" || cue.Name("Target")!="ATK") continue;
                    bool flip=TrinityTimeline.CompositionFlip(cue.Flag("CanFlip"),cue.Flag("FlipReverce"),playerSide);
                    float length=cue.Scalar("Length")*(cue.Flag("IsAdjustScale") ? TeraMedia.CrownScale(size) : 1f);
                    float yaw=(flip ? 1 : -1)*cue.Scalar("RotateY");
                    float ratioX=cue.Scalar("RatioX");
                    shots.Add(new FaintShot {
                        start=cue.Start,end=cue.End,ease=cue.OptionalEase,node=cue.Name("Node"),
                        autoRotate=cue.Flag("AutoRotate"),x=flip ? 1-ratioX : ratioX,y=cue.Scalar("RatioY"),
                        fov=cue.Scalar("fovy"),offset=Quaternion.Euler(cue.Scalar("RotateX"),yaw,0)*Vector3.forward*length
                    });
                }
                shots.Sort((a,b)=>a.start.CompareTo(b.start));
            }
            catch (Exception ex)
            {
                shots.Clear();
                Debug.LogWarning("[Battle framing] Faint camera unavailable: "+ex.Message);
            }
        }

        bool ComposeFaint(Camera camera)
        {
            if (corrected.Contains(camera)) return true;
            if (camera.orthographic || camera.aspect<=0) return false;
            try
            {
                while (sampled<shots.Count && shots[sampled].start<=faintTick)
                {
                    var shot=shots[sampled];
                    var focus=faintLocator(shot.node);
                    var offset=shot.autoRotate ? transform.rotation*shot.offset : shot.offset;
                    float lens=TrinityTimeline.CompositionLens(shot.fov);
                    var (x,y)=TrinityTimeline.CompositionSlope(shot.x,shot.y,lens);
                    var rotation=Quaternion.LookRotation(-offset);
                    var shift=rotation*new Vector3(x,y,0)*offset.magnitude;
                    previous=current;
                    current=(focus+offset-shift,-offset,rotation*Vector3.up,lens);
                    if (sampled==0) previous=current;
                    sampled++;
                    if (sampled==1) Debug.Log($"[Battle framing] {name} faint camera: {shots.Count} shots, {shot.node} {focus}, eye {current.eye}, lens {lens}");
                }
                var cue=shots[sampled-1];
                float t=TrinityTimeline.CompositionWeight(cue.ease,cue.start,cue.end,faintTick);
                Save(camera);
                var ray=Vector3.LerpUnclamped(previous.ray,current.ray,t);
                var up=Vector3.LerpUnclamped(previous.up,current.up,t);
                camera.transform.SetPositionAndRotation(Vector3.LerpUnclamped(previous.eye,current.eye,t),
                    CompositionRotation(ray,up,camera.transform.rotation));
                camera.fieldOfView=Mathf.LerpUnclamped(previous.lens,current.lens,t);
                return true;
            }
            catch (Exception ex)
            {
                FaintTick=-1;
                shots.Clear();
                Debug.LogWarning("[Battle framing] Faint camera unavailable: "+ex.Message);
                return false;
            }
        }

        // A native attack can cut inside the imported defender before CMD_StartDeadAct
        // starts the faint (ew053 against Stellar Terapagos). Keep BDSP's own side- and
        // size-dependent placement for those frames. Checking the eye against
        // the actor's visible skin avoids including glow and debris culling bounds.
        readonly List<PcBattleModel> models=new();
        int skinFrame=-1;
        SkinnedMeshRenderer activeSkin;
        PcBattleModel activeModel;

        bool VisibleBody()
        {
            if (skinFrame!=Time.frameCount)
            {
                skinFrame=Time.frameCount;
                activeSkin=null;
                activeModel=null;
                GetComponents(models);
                foreach (var model in models)
                    if (model && model.isActiveAndEnabled && model.ActiveSkin)
                    {
                        activeModel=model;
                        activeSkin=model.ActiveSkin;
                        break;
                    }
                models.Clear();
            }
            return activeSkin && activeSkin.enabled && !activeSkin.forceRenderingOff &&
                activeSkin.gameObject.activeInHierarchy;
        }

        void CheckNativeImpact(Camera camera)
        {
            var t=camera.transform;
            var bounds=activeSkin.bounds;
            if (!bounds.Contains(t.position) || !nativeMove()) return;
            if (camera.name=="BattleCamera_Main" && reported!=Time.frameCount/30)
            {
                reported=Time.frameCount/30;
                Debug.Log($"[Battle framing] Native move camera inside {name}: eye {t.position}, body {bounds}");
            }
            DefaultPlacement(camera);
        }

        // Lustre fit, departing from BDSP: BDSP's faint shot (SEQ_PLAY_POKEMON_DEAD_ACT_WILD / _OTHER) is
        // authored for its own models, and on a large imported body its camera ends inside the mesh. While this
        // battler faints, fit the body when the camera clips it. Merely moving the eye beyond the
        // nearest wall can still fill the shot with an underside or a single leg. Otherwise BDSP's shot
        // is untouched. The model is removed when the faint ends; the window is only a safety limit.
        const float FaintWindow=8;
        float faintUntil=-1;
        int boundsFrame=-1;
        Bounds body;
        bool hasBody;

        public static void Faint(GameObject owner)
        {
            var framing=owner ? owner.GetComponent<PcBattleFraming>() : null;
            if (framing) framing.faintUntil=Time.time+FaintWindow;
        }

        void KeepOutside(Camera camera)
        {
            if (faintUntil<0) return;
            if (Time.time>faintUntil) { faintUntil=-1; return; }
            if (boundsFrame!=Time.frameCount)
            {
                boundsFrame=Time.frameCount;
                hasBody=Box(GetComponentsInChildren<SkinnedMeshRenderer>()
                    .Where(r=>r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy),out body);
            }
            if (!hasBody) return;
            var t=camera.transform;
            // Half the near plane's diagonal keeps its corners out as well.
            float lens=Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad);
            float near=camera.nearClipPlane*Mathf.Sqrt(1+lens*lens*(1+camera.aspect*camera.aspect));
            var box=body;
            box.Expand(2*near);
            var eye=t.position;
            if (!box.Contains(eye)) return;
            if (camera.orthographic || lens<=0 || camera.aspect<=0) return;

            // Keep the authored azimuth. A low upward angle would put the eye under the floor
            // when pulled back, so level that shot before fitting the eight bounds corners.
            var forward=t.forward;
            if (forward.y>0) forward=Vector3.ProjectOnPlane(forward,Vector3.up).normalized;
            if (forward.sqrMagnitude<.5f) return;
            var axes=Quaternion.LookRotation(forward);
            var inverse=Quaternion.Inverse(axes);
            // DrawDown hides the permanent jewel. Frame the burst at its original mount,
            // not the hidden prism meshes whose bounds can exceed the battle stage.
            var subject=body;
            if (Crown && Crown.FaintAnchor is Vector3 anchor)
            {
                subject.Encapsulate(anchor);
                // Reserve the fade above the mesh and keep the recall burst off the lower edge.
                subject.Encapsulate(subject.center+Vector3.up*(subject.extents.y+2*Crown.Scale));
                subject.Expand(Vector3.up*Crown.Scale);
            }
            var e=subject.extents;
            float side=0,above=0,below=0,clearance=0;
            for (int i=0;i<8;i++)
            {
                var corner=inverse*new Vector3((i&1)==0 ? -e.x : e.x,(i&2)==0 ? -e.y : e.y,(i&4)==0 ? -e.z : e.z);
                clearance=Mathf.Max(clearance,near-corner.z);
                side=Mathf.Max(side,Mathf.Abs(corner.x)/camera.aspect-corner.z*lens);
                above=Mathf.Max(above,corner.y-corner.z*lens);
                below=Mathf.Max(below,-corner.y-corner.z*lens);
            }
            var (lift,pull)=PcConvert.TeraMedia.FaintFit(side,above,below,lens,clearance);
            if (!float.IsFinite(pull) || !float.IsFinite(lift) || pull<=0) return;
            Save(camera);
            t.SetPositionAndRotation(subject.center+axes*Vector3.up*lift-forward*pull,axes);
            if (camera.name=="BattleCamera_Main" && reported!=Time.frameCount/30)
            {
                reported=Time.frameCount/30;
                Debug.Log($"[Battle framing] Faint camera kept outside {name} ({body.size.magnitude:0.00} m body): distance {pull:0.00} m");
            }
        }
        int reported=-1;

        void Place(Camera camera)
        {
            var t=camera.transform;
            if (returns.TryGetValue(camera,out var view))
            {
                if (replacementFrame!=Time.frameCount && t.position==view.eye && t.rotation==view.rotation &&
                    Mathf.Approximately(camera.fieldOfView,view.lens))
                {
                    Save(camera);
                    t.position+=view.shift;
                    // A held Violet return is a wait pose too. Its original
                    // clearance may predate the next idle wing extension.
                    if (faintUntil<0 && !camera.orthographic && !PcMegaSequence.HasScriptedShot &&
                        PcMegaSequence.CameraFitOption?.Invoke()==true && VisibleBody()) FitWait(camera);
                    return;
                }
                returns.Remove(camera);
            }
            if (placement==null) Bind();
            bool replacing=replacementFrame==Time.frameCount;
            if (placement==null || !(replacing || selecting() || commands?.Invoke()==true)) return;
            Vector3 delta=t.position-(replacing ? landing : transform.position);
            // A collapsed wait shot has the eye on the model axis. Restore the
            // game's size-dependent composition only for that shot. The character
            // and depth passes must use the same view as the main camera.
            if (!PcConvert.TrinityTimeline.CollapsedView(delta.x,delta.y,delta.z,t.forward.y)) return;
            DefaultPlacement(camera);
        }

        void DefaultPlacement(Camera camera,bool checkOnly=false)
        {
            var t=camera.transform;
            Vector3 eye=default,angles=default;
            float lens=0,near=0,far=0;
            try { placement(ref eye,ref angles,ref lens,ref near,ref far); }
            catch (Exception ex) { Debug.LogWarning("[Battle framing] "+ex); enabled=false; return; }
            if (lens<=0 || lens>=180 || (eye-transform.position).sqrMagnitude<.04f) return;
            var rotation=Quaternion.Euler(angles);
            if (checkOnly)
            {
                // GetDefaultCamera returns MainCamRot in Euler angles. A command
                // menu can also be open over a cutaway, so require the actual pose.
                // CalcPseudoTarget can round-trip the same angles as -q.
                if (t.position!=eye || !Mathf.Approximately(Mathf.Abs(Quaternion.Dot(t.rotation,rotation)),1f) ||
                    !Mathf.Approximately(camera.fieldOfView,lens)) return;
            }
            else
            {
                Save(camera);
                t.SetPositionAndRotation(eye,rotation);
                camera.fieldOfView=lens;
                StepHome(camera);
                if (faintUntil>=0 || camera.orthographic || PcMegaSequence.HasScriptedShot ||
                    PcMegaSequence.CameraFitOption?.Invoke()!=true || !VisibleBody()) return;
            }
            FitWait(camera);
        }

        // Keep one growing silhouette per stationary view and form. A
        // single baked frame can catch a flying battler with folded wings.
        // Share the bake and identical projections across the camera stack.
        Mesh posed;
        readonly List<Vector3> points=new();
        int posedFrame=-1;
        (Matrix4x4 matrix,float lens,float aspect,float near,TrinityTimeline.WaitFit fit)? projection;
        readonly Dictionary<Camera,(PcBattleModel model,Mesh mesh,Vector3 origin,Vector3 eye,Quaternion rotation,
            float lens,float aspect,float near,TrinityTimeline.WaitFit fit)> waits=new();
        void FitWait(Camera camera)
        {
            if (!activeModel.HasPose) return;
            var t=camera.transform;
            if (posedFrame!=Time.frameCount)
            {
                if (!posed) posed=new Mesh();
                activeSkin.BakeMesh(posed);
                posed.GetVertices(points);
                posedFrame=Time.frameCount;
                projection=null;
            }
            if (points.Count==0) return;
            var matrix=Matrix4x4.TRS(t.position,t.rotation,Vector3.one).inverse*activeSkin.localToWorldMatrix;
            float lens=camera.fieldOfView,aspect=camera.aspect,near=camera.nearClipPlane;
            if (projection is not {} sample || !sample.matrix.Equals(matrix) ||
                sample.lens!=lens || sample.aspect!=aspect || sample.near!=near)
            {
                var pose=new TrinityTimeline.WaitFit(Mathf.Tan(lens*Mathf.Deg2Rad*.5f),aspect,near);
                foreach (var vertex in points)
                {
                    var p=matrix.MultiplyPoint3x4(vertex);
                    pose.Include(p.x,p.y,p.z);
                }
                sample=(matrix,lens,aspect,near,pose);
                projection=sample;
            }
            if (!waits.TryGetValue(camera,out var view) || view.model!=activeModel || view.mesh!=activeSkin.sharedMesh ||
                view.origin!=transform.position || view.eye!=t.position || view.rotation!=t.rotation ||
                view.lens!=lens || view.aspect!=aspect || view.near!=near)
            {
                view=(activeModel,activeSkin.sharedMesh,transform.position,t.position,t.rotation,lens,aspect,near,
                    new TrinityTimeline.WaitFit(Mathf.Tan(lens*Mathf.Deg2Rad*.5f),aspect,near));
            }
            view.fit.IncludePose(sample.fit);
            waits[camera]=view;
            var (lift,pull)=view.fit.Offset();
            if (pull<=0) return;
            Save(camera);
            t.position+=t.rotation*new Vector3(0,lift,-pull);
        }

        void End(ScriptableRenderContext context,Camera camera)
        {
            if (!saved.Remove(camera,out var view)) return;
            corrected.Remove(camera);
            if (camera) Restore(camera,view);
        }

        static void Restore(Camera camera,(Vector3 eye,Quaternion rotation,float lens) view)
        {
            camera.transform.SetPositionAndRotation(view.eye,view.rotation);
            camera.fieldOfView=view.lens;
        }
    }
}
#endif
