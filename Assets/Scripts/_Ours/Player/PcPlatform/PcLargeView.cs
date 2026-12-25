// PC platform layer: the battle's own shots step back for a battler that does not fit them (PcConvert.LargeFraming).
#if !SWITCH
using System;
using System.Collections.Generic;
using PcConvert;
using UnityEngine;
using UnityEngine.Rendering;
using Point = System.Numerics.Vector3;

namespace PcPlatform
{
    public sealed partial class PcBattleFraming
    {
        /// <summary>The option "Step back for large Pokemon" (PcGameOptions "battle.stepback"), installed by the game side.</summary>
        public static Func<bool> StepBackOption;

        static readonly List<PcBattleFraming> battlers=new();
        static readonly List<IReadOnlyList<Point>> crowd=new();
        static readonly List<(Camera camera,Vector3 eye,Quaternion rotation,float lens)> stepped=new(),kept=new();
        static readonly List<Camera> cameras=new();
        static int cameraCount;
        static Vector3 placedEye;
        static Quaternion placedLook;
        static float placedLens;
        static Camera battleCamera;
        static bool shown,close;
        static int stepFrame=-1;
        static float step,told;
        static (Vector3 eye,Quaternion rotation,float lens) lastShot;
        static LargeFraming.Stage stage;

        void EnterStepBack()
        {
            battlers.Add(this);
            Forget();
            if (battlers.Count!=1) return;
            step=0;
            shown=false;
            stepFrame=-1;
            hiddenLayer=LayerMask.NameToLayer("NoRenderer");
            cameraCount=0;
            kept.Clear();
            Application.onBeforeRender+=StepBack;
            RenderPipelineManager.beginContextRendering+=BeginViews;
            RenderPipelineManager.endContextRendering+=EndViews;
        }

        void LeaveStepBack()
        {
            battlers.Remove(this);
            if (battlers.Count!=0) return;
            Application.onBeforeRender-=StepBack;
            RenderPipelineManager.beginContextRendering-=BeginViews;
            RenderPipelineManager.endContextRendering-=EndViews;
            Return();
        }

        // Taken before anything of the frame draws, the mirrors and water that read the battle camera included, and undone once it has
        // drawn: the game's camera logic never sees the step, while a scene or an imported move that starts from the field view, or
        // returns to it, finds the view as the player sees it.
        [BeforeRenderOrder(-1000)]
        static void StepBack()
        {
            Return();
            // Photo mode has the camera (or the option is off).
            if (StepBackOption?.Invoke()!=true) { step=0; shown=false; return; }
            var main=BattleCamera();
            if (!main || main.orthographic || main.aspect<=0) return;
            // Photo mode gives back the view it took, step included.
            if (!shown)
                foreach (var view in kept)
                    if (view.camera && view.camera.transform.position==placedEye)
                        view.camera.transform.SetPositionAndRotation(view.eye,view.rotation);
            kept.Clear();
            Measure(main);
            if (step<=0) return;
            var to=LargeFraming.Step(View(main),step,stage,out var turned);
            placedEye=new Vector3(to.Eye.X,to.Eye.Y,to.Eye.Z);
            placedLook=new Quaternion(turned.X,turned.Y,turned.Z,turned.W)*lastShot.rotation;
            placedLens=2*Mathf.Rad2Deg*Mathf.Atan(to.Slope);
            Place();
            kept.AddRange(stepped);
        }

        // Camera.allCameras and a camera's name are both built anew on every read.
        static Camera BattleCamera()
        {
            if (cameraCount!=Camera.allCamerasCount || Time.frameCount%30==0)
            {
                cameraCount=Camera.allCamerasCount;
                cameras.Clear();
                battleCamera=null;
                foreach (var camera in Camera.allCameras)
                {
                    string name=camera.name;
                    if (name is not ("BattleCamera_Main" or "DepthCam" or "CharaEffectCam")) continue;
                    cameras.Add(camera);
                    if (name=="BattleCamera_Main") battleCamera=camera;
                }
            }
            return battleCamera && battleCamera.isActiveAndEnabled ? battleCamera : null;
        }

        static void Place()
        {
            foreach (var camera in cameras)
            {
                if (!camera) continue;
                var t=camera.transform;
                stepped.Add((camera,t.position,t.rotation,camera.fieldOfView));
            }
            // One of them can be another's child: all are recorded before the first moves, and all are placed twice.
            for (int pass=0;pass<2;pass++)
                foreach (var view in stepped) view.camera.transform.SetPositionAndRotation(placedEye,placedLook);
            foreach (var view in stepped) view.camera.fieldOfView=placedLens;
            PcPrimalWeather.Cover(battleCamera);
        }

        // Cameras with a picture of their own draw apart from the battle camera, some before it and some after.
        static void BeginViews(ScriptableRenderContext context,List<Camera> drawn)
        {
            if (step<=0 || stepFrame!=Time.frameCount) return;
            bool ours=false;
            foreach (var camera in drawn)
                if (cameras.Contains(camera)) ours=true;
                else if (camera && camera.targetTexture && camera.GetComponent("ReflectionCameraFollower"))
                    Mirror(camera,placedEye,placedLook,placedLens/Mathf.Max(1,lastShot.lens));
            if (ours && stepped.Count==0) Place();
        }

        static void EndViews(ScriptableRenderContext context,List<Camera> drawn)
        {
            foreach (var camera in drawn)
                if (cameras.Contains(camera)) { Return(); return; }
        }

        // An arena with a shining floor draws it from a camera under the floor that the game places in LateUpdate
        // (ReflectionCameraFollower). It goes where the stepped view needs it, or the reflections leave their owners. The other arenas'
        // MirrorPlane reads the battle camera itself.
        static void Mirror(Camera under,Vector3 eye,Quaternion look,float wider)
        {
            var tilt=look.eulerAngles;
            under.fieldOfView=Mathf.Min(150,under.fieldOfView*wider);
            under.transform.SetPositionAndRotation(new Vector3(eye.x,-eye.y,eye.z),Quaternion.Euler(-tilt.x,tilt.y,-tilt.z));
            Shader.SetGlobalMatrix("_ReflectionVP",GL.GetGPUProjectionMatrix(under.projectionMatrix,false)*under.worldToCameraMatrix);
        }

        static void Return()
        {
            for (int pass=0;pass<2 && stepped.Count>0;pass++)
                foreach (var view in stepped)
                    if (view.camera) view.camera.transform.SetPositionAndRotation(view.eye,view.rotation);
            foreach (var view in stepped)
                if (view.camera)
                {
                    view.camera.fieldOfView=view.lens;
                    PcPrimalWeather.Cover(view.camera);
                }
            stepped.Clear();
        }

        static void Measure(Camera camera)
        {
            if (stepFrame==Time.frameCount) return;
            stepFrame=Time.frameCount;
            var t=camera.transform;
            var shot=(eye:t.position,rotation:t.rotation,lens:camera.fieldOfView);
            float seconds=Time.deltaTime;
            bool cut=!shown || LargeFraming.Cut(Vector3.Distance(shot.eye,lastShot.eye),Quaternion.Angle(shot.rotation,lastShot.rotation),
                shot.lens-lastShot.lens,seconds);
            float wanted=Wanted(camera,cut);
            step=cut ? wanted : LargeFraming.Ease(step,wanted,seconds);
            if (wanted==0 && step<.005f) step=0;
            lastShot=shot;
            shown=true;
            if (cut && step>0 && Time.unscaledTime>told)
            {
                told=Time.unscaledTime+1;
                Debug.Log($"[Battle framing] stepped back {step:0.0} m for a large battler: eye {shot.eye}, lens {shot.lens:0}");
            }
        }

        // The view behind the player's side, which the game also returns to while a move's sequence still runs.
        static bool HomeView(Camera camera)
        {
            var place=battlers[0].placement;
            if (place==null) return false;
            Vector3 eye=default,angles=default;
            float lens=0,near=0,far=0;
            place(ref eye,ref angles,ref lens,ref near,ref far);
            return (camera.transform.position-eye).sqrMagnitude<1e-4f && Mathf.Abs(camera.fieldOfView-lens)<.1f;
        }

        static Point P(Vector3 v)=>new(v.x,v.y,v.z);
        static LargeFraming.Lens View(Camera camera)
        {
            var t=camera.transform;
            return new(P(t.position),P(t.right),P(t.up),P(t.forward),Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f),camera.aspect,
                Mathf.Max(.05f,camera.nearClipPlane));
        }

        static float Wanted(Camera camera,bool cut)
        {
            crowd.Clear();
            Vector3 middle=default;
            float floor=float.MaxValue;
            foreach (var battler in battlers)
            {
                var at=battler.transform.position;
                middle+=at/battlers.Count;
                floor=Mathf.Min(floor,at.y);
                if (battler.Stand() is { } body) crowd.Add(body);
            }
            // A move that begins or ends does not change the shot it finds: only a cut opens one of its own.
            bool home=crowd.Count>0 && HomeView(camera);
            if (cut || home) close=!home && battlers[0].nativeMove?.Invoke()==true;
            if (crowd.Count==0) return 0;
            crowdMiddle=new Point(middle.x,floor,middle.z);
            return Fit(camera,close ? LargeFraming.Move : LargeFraming.Field);
        }
        static Point crowdMiddle;

        static float Fit(Camera camera,float share)
        {
            // Keep the aim at the nearest large body in front of the eye.
            var view=View(camera);
            float aim=float.MaxValue;
            for (int i=0;i<crowd.Count;i++)
            {
                float depth=0;
                for (int k=0;k<crowd[i].Count;k++) depth+=Point.Dot(crowd[i][k]-view.Eye,view.Forward)/crowd[i].Count;
                if (depth>0) aim=Mathf.Min(aim,depth);
            }
            stage=new LargeFraming.Stage(crowdMiddle,aim==float.MaxValue ? 1 : aim);
            return LargeFraming.Pull(crowd,view,share,stage);
        }

        static int clearFrame=-1;
        static float clear;
        static (Vector3 eye,Quaternion rotation,float lens) lastClose;

        // An imported move's own shot, composed for the smaller size its game shows a giant at, can end inside it.
        internal static void ClearShot(Camera camera)
        {
            if (StepBackOption?.Invoke()!=true || stepFrame!=Time.frameCount || camera.orthographic || camera.aspect<=0) return;
            if (clearFrame!=Time.frameCount)
            {
                var t=camera.transform;
                var shot=(eye:t.position,rotation:t.rotation,lens:camera.fieldOfView);
                float wanted=crowd.Count==0 ? 0 : Fit(camera,LargeFraming.Move);
                bool cut=clearFrame<Time.frameCount-1 || LargeFraming.Cut(Vector3.Distance(shot.eye,lastClose.eye),
                    Quaternion.Angle(shot.rotation,lastClose.rotation),shot.lens-lastClose.lens,Time.deltaTime);
                clear=cut ? wanted : LargeFraming.Ease(clear,wanted,Time.deltaTime);
                clearFrame=Time.frameCount;
                lastClose=shot;
            }
            if (clear>.005f) Apply(camera,clear);
        }

        static void Apply(Camera camera,float pull)
        {
            var to=LargeFraming.Step(View(camera),pull,stage,out var turned);
            camera.transform.SetPositionAndRotation(new Vector3(to.Eye.X,to.Eye.Y,to.Eye.Z),
                new Quaternion(turned.X,turned.Y,turned.Z,turned.W)*camera.transform.rotation);
            camera.fieldOfView=2*Mathf.Rad2Deg*Mathf.Atan(to.Slope);
            PcPrimalWeather.Cover(camera);
        }

        // The home view put in for a camera that cut into a body (DefaultPlacement) has to step back as the game's own one does.
        static void StepHome(Camera camera)
        {
            if (StepBackOption?.Invoke()!=true || stepFrame!=Time.frameCount || crowd.Count==0) return;
            float pull=Fit(camera,LargeFraming.Field);
            if (pull>0) Apply(camera,pull);
        }

        // The outline of the body as it stands, in the space of its rig's parent, so that it follows the battler. It is taken from a
        // few poses while the battler waits: a view that chased every wing beat would never rest.
        static readonly float[] Looks={0,.35f,.9f,1.7f,2.8f,4.2f};
        readonly Point[] outline=new Point[LargeFraming.Directions.Length],standing=new Point[LargeFraming.Directions.Length];
        Mesh outlined,look;
        SkinnedMeshRenderer outlinedSkin;
        readonly List<Vector3> looked=new();
        readonly List<SkinnedMeshRenderer> skins=new();
        float seen;
        int looks;
        bool large;
        Vector3 extent;     // of the outline, before the rig's parent scales it (an Alpha's growth, a battler coming out of its ball)

        void Forget()
        {
            outlined=null;
            outlinedSkin=null;
            looks=0;
            large=false;
            extent=default;
        }

        // BattlePokemonEntity.SetRenderActive(false): a battler that has not been sent out yet, or is away.
        static int hiddenLayer;

        IReadOnlyList<Point> Stand()
        {
            var skin=VisibleBody() ? activeSkin : activeModel ? null : NativeSkin();
            if (!skin || !skin.enabled || skin.forceRenderingOff || !skin.gameObject.activeInHierarchy || !skin.sharedMesh ||
                skin.gameObject.layer==hiddenLayer) return null;
            var space=skin.transform.parent ? skin.transform.parent : transform;
            var size=space.lossyScale;
            if (Mathf.Min(size.x,Mathf.Min(size.y,size.z))<.05f) return null;
            if (skin.sharedMesh!=outlined || skin!=outlinedSkin)
            {
                Forget();
                outlined=skin.sharedMesh;
                outlinedSkin=skin;
                seen=Time.time;
                Array.Fill(outline,new Point(float.NaN));
            }
            if (activeModel && !activeModel.HasPose) return null;
            if (looks<Looks.Length && Time.time-seen>=Looks[looks] && (looks==0 || large))
            {
                looks++;
                Look(skin,space);
            }
            if (!large && looks>0) Judge(size);
            if (!large) return null;
            var world=space.localToWorldMatrix;
            for (int i=0;i<outline.Length;i++) standing[i]=P(world.MultiplyPoint3x4(new Vector3(outline[i].X,outline[i].Y,outline[i].Z)));
            return standing;
        }

        void Look(SkinnedMeshRenderer skin,Transform space)
        {
            if (!look) look=new Mesh();
            var inverse=space.worldToLocalMatrix;
            void Trace(SkinnedMeshRenderer part)
            {
                part.BakeMesh(look,true);
                look.GetVertices(looked);
                var world=inverse*part.transform.localToWorldMatrix;
                IEnumerable<Point> Points()
                {
                    foreach (var vertex in looked) yield return P(world.MultiplyPoint3x4(vertex));
                }
                LargeFraming.Outline(Points(),outline);
            }
            // The game's own models are drawn in several parts.
            if (activeModel) Trace(skin);
            else
            {
                GetComponentsInChildren(skins);
                foreach (var part in skins)
                    if (part && part.enabled && !part.forceRenderingOff && part.gameObject.activeInHierarchy && part.sharedMesh) Trace(part);
                skins.Clear();
            }
            if (large || float.IsNaN(outline[0].X)) return;
            Vector3 low=Vector3.positiveInfinity,high=Vector3.negativeInfinity;
            foreach (var p in outline)
            {
                low=Vector3.Min(low,new Vector3(p.X,p.Y,p.Z));
                high=Vector3.Max(high,new Vector3(p.X,p.Y,p.Z));
            }
            extent=high-low;
        }

        // The size it is drawn at, in metres.
        void Judge(Vector3 scale)
        {
            float tall=extent.y*scale.y,wide=Mathf.Max(extent.x*scale.x,extent.z*scale.z);
            large=LargeFraming.Large(tall,wide);
            if (large) Debug.Log($"[Battle framing] {name} is large: {tall:0.0} m high, {wide:0.0} m long");
        }

        SkinnedMeshRenderer nativeSkin;
        SkinnedMeshRenderer NativeSkin()
        {
            if (nativeSkin && nativeSkin.enabled && nativeSkin.gameObject.activeInHierarchy) return nativeSkin;
            nativeSkin=null;
            GetComponentsInChildren(skins);
            foreach (var skin in skins)
                if (skin && skin.enabled && !skin.forceRenderingOff && skin.sharedMesh &&
                    (!nativeSkin || skin.sharedMesh.vertexCount>nativeSkin.sharedMesh.vertexCount)) nativeSkin=skin;
            skins.Clear();
            return nativeSkin;
        }
    }
}
#endif
