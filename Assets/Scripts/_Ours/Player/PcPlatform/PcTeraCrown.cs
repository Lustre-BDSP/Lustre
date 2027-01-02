// PC platform layer: the supplied jewel emitter stays on its own actor between attacks.
#if !SWITCH
using System;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using System.Collections.Generic;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    // Keep a separate particle host so the actor can own a move sequence at
    // the same time. The battle view can reuse an actor for another party ID.
    internal sealed class PcTeraCrown : MonoBehaviour
    {
        static AssetBundle shaders;
        internal static AssetBundle SharedShaders=>shaders;
        static int users;
        internal PcMegaSequence host;
        Transform joint;
        PcMegaSequence shot;
        Func<Vector3> native,bodyCenter;
        Func<bool> visible;
        Func<int> current;
        float elapsed;
        bool acquired,appear;
        internal bool Opening,Activated,PlayScene;
        // The owner has fainted (bound by the battle); the faint effects run once, then the crown stays off.
        internal Func<bool> Fainted;
        internal Action<string> Notify;
        float downElapsed=-1;
        bool downDone,awaitTrainer;
        internal bool FullFaint,RunningFaint,RecallFlag;
        internal string Recall;
        internal GameObject Trainer;
        internal Func<GameObject[]> Bystanders;
        readonly List<Renderer> hiddenOthers=new();
        bool othersVisible=true;

        void ShowOthers(bool visible)
        {
            if (othersVisible==visible) return;
            othersVisible=visible;
            if (visible)
            {
                foreach (var renderer in hiddenOthers)
                    if (renderer) renderer.forceRenderingOff=false;
                hiddenOthers.Clear();
                return;
            }
            // Violet's script excludes ATK, DEF and the
            // trainers registered with this shot. OutDead binds its own
            // actor to both slots and its own trainer to both roles.
            if (Bystanders==null) return;
            foreach (var other in Bystanders())
            {
                if (!other || other==gameObject || other==Trainer) continue;
                foreach (var renderer in other.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer.forceRenderingOff) continue;
                    hiddenOthers.Add(renderer);
                    renderer.forceRenderingOff=true;
                }
            }
        }

        internal PcBattleFraming Framing;
        internal PcBattleModel Skin;
        internal bool Queue(string sequence,bool flag,int ball)
        {
            // Short leaves the return to BDSP. Observe that handoff separately
            // from the Full scene taking ownership of the trainer and ball.
            if (!FullFaint)
            {
                if (isActiveAndEnabled && Fainted?.Invoke()==true) Notify?.Invoke("tera_native_recall");
                return false;
            }
            if (!isActiveAndEnabled || !host || host.Binding || !host.HasDown ||
                host.DownActions==null || downDone || downElapsed>=0 || !visible() || Fainted?.Invoke()!=true)
                return false;
            host.PrepareFaintTrainer(Trainer,host.DownActions);
            host.RecallBallId=ball;
            PcMegaSequence.PrewarmRecallBall(ball);
            RunningFaint=true;
            Recall=sequence;
            RecallFlag=flag;
            Debug.Log("[Tera] Full faint started, native recall queued");
            return true;
        }

        internal bool Poll(out string sequence,out bool flag)
        {
            sequence=null;
            flag=RecallFlag;
            if (Recall==null) return false;
            // BDSP ee620's shrink starts at frame 25 (30 Hz). Align its
            // first scale key with Violet's shrink while BDSP owns the ball.
            if (RunningFaint && !downDone && host && downElapsed*60<host.DownActions.Shrink.Start-50)
                return true;
            if (sourceRecall)
            {
                if (RunningFaint && !downDone && host) return true;
                Recall=null;
                return false;
            }
            if (host) host.ReleaseFaintTrainer();
            sequence=Recall;
            Recall=null;
            Debug.Log("[Tera] Releasing native recall at "+(int)(downElapsed*60));
            return true;
        }
        void EndDown()
        {
            if (!RunningFaint) return;
            RunningFaint=false;
            ShowOthers(true);
            if (host) { host.ReleaseRecallBall(); host.ReleaseFaintTrainer(); host.EndFaintNative(); }
            if (Framing) Framing.FaintTick=-1;
            if (Skin) Skin.SetFaintPose(null,0);
        }
        bool sourceRecall,shrinking;
        Vector3 initialScale,initialPosition;
        TeraFaintActions.RecallVisibility recalled;
        readonly List<Renderer> hiddenActor=new();
        void RecallVisibility(bool sameFaint,int tick=-1)
        {
            // BattleObject.UpdateSTR rewrites scale during the trainer tail.
            // Keep the actor hidden through EndDown until BDSP deletes it, but
            // never claim renderers already suppressed by the model importer.
            if (!recalled.Changed(sameFaint,sourceRecall,tick,sameFaint ? host.DownActions.Hide : 0)) return;
            if (recalled.Hidden)
            {
                foreach (var renderer in GetComponentsInChildren<Renderer>(true))
                {
                    // ATK excludes the crystal and return effect tracks.
                    if (renderer.forceRenderingOff || renderer.transform.IsChildOf(host.transform)) continue;
                    hiddenActor.Add(renderer);
                    renderer.forceRenderingOff=true;
                }
            }
            else
            {
                foreach (var renderer in hiddenActor)
                    if (renderer) renderer.forceRenderingOff=false;
                hiddenActor.Clear();
            }
        }

        void SampleRecall(int tick)
        {
            var cues=host.DownActions;
            // The trainer's hand must be bound before handing ownership away
            // from BDSP. Otherwise run the queued native return exactly once.
            if (!sourceRecall && Recall!=null && tick>=cues.Withstand[0] && host.TryRecallBall())
            {
                sourceRecall=true;
                Debug.Log("[Tera] Violet recall, trainer socket "+cues.Socket);
                Notify?.Invoke("tera_faint_return");
            }
            if (!sourceRecall) return;
            host.DrawRecallBall(tick);
            RecallVisibility(true,tick);
            if (tick<cues.Shrink.Start) return;
            if (!shrinking)
            {
                initialScale=transform.localScale;
                initialPosition=transform.localPosition;
                shrinking=true;
            }
            // Scale about the authored centre without moving the particle stage.
            transform.localScale=initialScale;
            transform.localPosition=initialPosition;
            var centre=bodyCenter();
            transform.localScale=initialScale*cues.ActorScale(tick);
            transform.position+=centre-bodyCenter();
        }
        internal Vector3? FaintAnchor { get; private set; }
        internal float Scale { get; private set; }
        // The gem actor uses the form's animated mount. Its scene locator is
        // local to that actor, independent of the general particle size class.
        Vector3 gemOffset,locator;
        Quaternion gemTurn;
        float gemScale;
        Transform gemRoot;
        internal float GemScale => gemScale>0 ? gemScale*Mathf.Abs((gemRoot ? gemRoot : transform).lossyScale.x) : Scale;
        Vector3 Anchor => gemScale>0 ? joint.TransformPoint(gemOffset) : joint ? joint.position : native();
        Quaternion Turn => gemScale>0 ? joint.rotation*gemTurn : transform.rotation;
        internal Vector3 CrownLocator => Anchor+Turn*(locator*GemScale);
        internal int Type { get; private set; }

        internal void Prepare(int type, Func<int> active, Func<bool> shown, Transform point,
            Func<Vector3> overhead, Func<Vector3> center, Func<Vector3> front, int size, string bundlePath, Transform origin=null, Transform partsAt=null,
            (float[] position,float[] rotation,float scale)? parts=null, bool terapagos=false,bool mask=false,
            TeraMedia.GemMount? model=null)
        {
            Type=type;
            if (model is {} mount)
            {
                gemOffset=new Vector3(-mount.Position[0],mount.Position[1],mount.Position[2]);
                // Violet builds yaw, pitch, roll in degrees (Y, X, Z). Mirror X with the rig.
                gemTurn=Quaternion.Euler(mount.Rotation[0],-mount.Rotation[1],-mount.Rotation[2]);
                // Native battlers carry their uniform battle size on Origin rather than the actor.
                gemRoot=Skin ? transform : origin;
                gemScale=mount.Scale;
            }
            Scale=TeraMedia.CrownScale(size);
            string scenePath=Path.Combine(Path.GetDirectoryName(bundlePath),
                TeraMedia.FileName(TeraMedia.CrownObject(type,terapagos)));
            if (!mask && File.Exists(scenePath))
            {
                var local=TeraMedia.CrownLocator(type,File.ReadAllBytes(scenePath));
                locator=new Vector3(-(float)local[0],(float)local[1],(float)local[2]);
            }
            current=active;
            visible=shown;
            joint=point;
            native=overhead;
            bodyCenter=center;
            // An SV move may already hold this bundle for its field colour grade.
            if (!shaders) shaders=PcSharedBundle.Acquire(bundlePath);
            if (!shaders) throw new InvalidDataException("Unreadable jewel shader bundle");
            users++;
            acquired=true;
            var child=new GameObject("Tera Jewel") { layer=gameObject.layer };
            child.transform.SetParent(transform,false);
            host=child.AddComponent<PcMegaSequence>();
            host.FaintFront=front;
            if (mask)
            {
                var skin=GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
                if (skin) host.FaintMaskCenter=skin.MoveNode("eff_mask_center01");
            }
            host.PrepareCrown(Path.GetDirectoryName(bundlePath),shaders,type,size,origin,partsAt,parts,terapagos,mask,gemScale,FullFaint);
            // Older imports contain only the crown. Keep them usable until
            // a fresh conversion supplies the actor shader and probe maps.
            if (File.Exists(Path.ChangeExtension(Path.Combine(Path.GetDirectoryName(bundlePath),
                TeraMedia.FileName(TeraMedia.BodyShader+"bnsh")),"jewel")))
            {
                try { host.PrepareCrystal(Path.GetDirectoryName(bundlePath),shaders,type,gameObject,
                    GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled)); }
                catch (Exception e) { Debug.LogWarning("[Tera] Crystal unavailable: "+e.Message); }
            }
            PcBattleFraming.Watch(gameObject);
            GetComponent<PcBattleFraming>().Crown=this;
            RenderPipelineManager.beginCameraRendering+=RenderCrown;
            RenderPipelineManager.endCameraRendering+=EndRenderCrown;
            PcMegaSequence.ShotRegistered+=FollowShot;
        }

        // A move replaces the battle view in beginCameraRendering, and it
        // registers only once its banks are bound. Sample its final matrices,
        // never the preceding field view: Ogerpon's crystal mask stayed on the
        // screen through every cut. The other battler's move counts as well.
        void FollowShot()
        {
            RenderPipelineManager.beginCameraRendering-=RenderCrown;
            RenderPipelineManager.beginCameraRendering+=RenderCrown;
        }

        void EndRenderCrown(ScriptableRenderContext context,Camera camera)
        {
            if (host) host.EndFaintSurfaces(camera);
        }

        void RenderCrown(ScriptableRenderContext context, Camera camera)
        {
            if (host && isActiveAndEnabled) host.ViewCrown(camera);
        }

        // Pulling a camera back until the crown is in view is a Lustre fit: BDSP's camera knows no crown, and Violet's
        // authored shots frame its own size classes. Played only with "Fit the camera to the Pokemon" (mega.camerafit,
        // off by default). Without it the idle camera keeps BDSP's composition; the pull had moved it far back on a
        // tall battler, down to the far arena floor that showed as a yellow-white band.
        internal static bool CameraFit => PcMegaSequence.CameraFitOption?.Invoke()==true;

        internal float ReleaseFit(Camera camera) => host && CameraFit ? host.CrownPull(camera) : 0;

        internal float Fit(Camera camera) =>
            !host || !CameraFit || shot && shot.Playing ? 0 : host.CrownPull(camera);

        internal void FitAppeal(Vector3 eye,Quaternion axes,float slope,float aspect,
            ref float side,ref float above,ref float below)
        {
            if (!host || !isActiveAndEnabled) return;
            Span<Vector3> points=stackalloc Vector3[8];
            if (!host.CrownPoints(Matrix4x4.TRS(eye,axes,Vector3.one).inverse,points)) return;
            foreach (var p in points)
            {
                side=Mathf.Max(side,Mathf.Abs(p.x)/aspect-p.z*slope);
                above=Mathf.Max(above,p.y-p.z*slope);
                below=Mathf.Max(below,-p.y-p.z*slope);
            }
        }

        void LateUpdate()
        {
            if (!host || !enabled) return;
            try
            {
                if (current()!=Type || (!joint && (native==null || gemScale>0)) ||
                    (sourceRecall && Fainted?.Invoke()!=true))
                {
                    Retire();
                    return;
                }
                shot=GetComponent<PcMegaSequence>();
                if (downDone) { host.HideCrown(); return; }
                // (one that is Terastallized from its first picture: its crystal does not wait for the crown's particles)
                if (host.Binding) { host.DrawCrystal(!PlayScene && !Opening && visible()); return; }
                if (downElapsed<0 && (RunningFaint || Fainted!=null && host.HasDown && Fainted() && visible()))
                {
                    downElapsed=0;
                    Debug.Log("[Tera] Faint: crown vanish and crystal debris");
                    Notify?.Invoke("tera_faint_debris");
                }
                if (downElapsed>=0)
                {
                    int tick=(int)(downElapsed*60);
                    if (awaitTrainer)
                    {
                        // The camera, light and return banks have already
                        // stopped. Only the on-foot trainer is still playing.
                        host.DrawFaintTrainer(tick);
                        if (!host.WaitingForTrainer) { downDone=true; EndDown(); }
                        downElapsed+=Time.deltaTime;
                        return;
                    }
                    var anchor=Anchor;
                    // Hold the burst origin for the shot even when the battler collapses beneath it.
                    FaintAnchor??=anchor;
                    if (RunningFaint)
                    {
                        ShowOthers(host.DownActions.ShowOthers(tick));
                        host.DrawFaintTrainer(tick);
                        SampleRecall(tick);
                        host.DrawFaintAudio(tick);
                        if (Framing) Framing.FaintTick=tick;
                        if (Skin) Skin.SetFaintPose(host.DownActions,tick);
                        else host.DrawFaintNative(host.DownActions,tick);
                    }
                    if (tick<host.HideJewelAt)
                    {
                        host.DrawCrown((int)(elapsed*60),anchor,Turn,GemScale,true);
                        elapsed+=Time.deltaTime;
                    }
                    if (!host.DrawDown(tick,anchor,Turn,transform.rotation,host.HideJewelAt>0 ? bodyCenter() : transform.position,RunningFaint))
                    {
                        awaitTrainer=RunningFaint && sourceRecall && host.WaitingForTrainer;
                        if (!awaitTrainer) { downDone=true; EndDown(); }
                    }
                    downElapsed+=Time.deltaTime;
                    return;
                }
                if (Opening) { host.HideCrown(); elapsed=0; appear=true; return; }
                if (appear) { appear=false; host.AppearCrown(0); }
                host.DrawCrown((int)(elapsed*60),Anchor,Turn,GemScale,visible());
                elapsed+=Time.deltaTime;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Tera] Releasing jewel: "+e.Message);
                Retire();
            }
        }

        void OnDisable()
        {
            EndDown();
            RecallVisibility(false);
            if (shrinking)
            {
                transform.localScale=initialScale;
                transform.localPosition=initialPosition;
                shrinking=false;
            }
            if (host) host.HideCrown();
        }

        internal void Retire()
        {
            enabled=false;
            if (host) host.gameObject.SetActive(false);
            Destroy(this);
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering-=RenderCrown;
            RenderPipelineManager.endCameraRendering-=EndRenderCrown;
            PcMegaSequence.ShotRegistered-=FollowShot;
            if (host) { host.ReleaseCrystal(); Destroy(host.gameObject); }
            if (acquired && --users==0 && shaders)
            {
                PcSharedBundle.Release(shaders);
                shaders=null;
            }
        }
    }

    public sealed partial class PcMegaSequence
    {
        public static void BindTeraFaintOthers(GameObject actor,Func<GameObject[]> bystanders)
        {
            if (actor && actor.TryGetComponent<PcTeraCrown>(out var crown)) crown.Bystanders=bystanders;
        }

        public static bool QueueTeraRecall(GameObject actor,string sequence,bool flag,int ball) =>
            actor && actor.TryGetComponent<PcTeraCrown>(out var crown) && crown.Queue(sequence,flag,ball);

        public static bool PollTeraRecall(GameObject actor,out string sequence,out bool flag)
        {
            sequence=null;
            flag=false;
            return actor && actor.TryGetComponent<PcTeraCrown>(out var crown) && crown.Poll(out sequence,out flag);
        }

        internal TeraFaintActions DownActions;
        internal TrinityTimeline DownCamera;
        // Mask forms need the accessory and a different activation timeline.
        // Older imports can still run the ordinary crowns.
        public static bool HasTeraMaskMedia(int type)
        {
            bool Has(string folder,string key)=>File.Exists(PcMods.ModFilePath("NatDex/"+folder+"/"+TeraMedia.FileName(key)));
            return TeraMedia.MaskScene(type,1017) && Has("Tera",TeraMedia.MaskObject(type)) &&
                Has("Tera",TeraMedia.Crown(type,true)) && Has("TeraScene",TeraScene.MaskTimeline) &&
                Has("TeraScene",TeraScene.Typed(type,true));
        }

        public static bool HasTeraMedia(int type)
        {
            if ((uint)type>=18 && type!=19) return false;   // 19 = Stellar (its banks are the "99" ones)
            bool Has(string path) => File.Exists(PcMods.ModFilePath("NatDex/"+path));
            return Has("Tera/particles.bundle") && Has("Tera/"+TeraMedia.FileName(TeraMedia.Crown(type))) &&
                Has("TeraScene/particles.bundle") && Has("TeraScene/"+TeraMedia.FileName(TeraScene.Timeline)) &&
                Has("TeraScene/"+TeraMedia.FileName(TeraScene.Common)) && Has("TeraScene/"+TeraMedia.FileName(TeraScene.Typed(type)));
        }

        // Violet takes the crown's size class from the form's .trpokecfg, which the
        // import writes per species and form; a form Violet lacks keeps the battler's own size class.
        public static int TeraSizeClass(int species,int form,int fallback)
        {
            string file=PcMods.ModFilePath($"NatDex/Moves/Locators/{species}_{form}.size");
            if (string.IsNullOrEmpty(file)) return fallback;
            using var stream=File.OpenRead(file);
            int size=stream.Length is 1 or 2 ? stream.ReadByte() : -1;
            return size is >=0 and <=3 ? size : fallback;
        }

        // Violet's battle stance of a species and form (0 ground, 1 water, 2 sky: its PokeAnimeState), the second byte of the
        // import's .size file; -1 for a form Violet lacks or an import from before the stance byte.
        public static int MoveStance(int species,int form)
        {
            string file=PcMods.ModFilePath($"NatDex/Moves/Locators/{species}_{form}.size");
            if (string.IsNullOrEmpty(file)) return -1;
            using var stream=File.OpenRead(file);
            if (stream.Length!=2) return -1;
            stream.ReadByte();
            int stance=stream.ReadByte();
            return stance is >=0 and <=2 ? stance : -1;
        }

        public static bool HasTeraCrown(GameObject actor)=>actor && actor.GetComponent<PcTeraCrown>();

        public static void BindTeraCrown(GameObject actor,Func<int> active,Func<bool> visible,
            int sizeHint,Func<int,Vector3> position) => BindTeraCrown(actor,active,visible,sizeHint,position,false);

        public static void BindTeraCrown(GameObject actor,Func<int> active,Func<bool> visible,
            int sizeHint,Func<int,Vector3> position,bool playScene) =>
            BindTeraCrown(actor,active,visible,sizeHint,position,playScene,null,null);

        public static void BindTeraCrown(GameObject actor,Func<int> active,Func<bool> visible,
            int sizeHint,Func<int,Vector3> position,bool playScene,Func<bool> fainted,Action<string> notify) =>
            BindTeraCrown(actor,active,visible,sizeHint,position,playScene,fainted,notify,-1,0,0);

        // species / sex / form select the form's row of Violet's placement table (prism and parts mounts).
        public static void BindTeraCrown(GameObject actor,Func<int> active,Func<bool> visible,
            int sizeHint,Func<int,Vector3> position,bool playScene,Func<bool> fainted,Action<string> notify,
            int species,int sex,int form,bool fullFaint=false,GameObject trainer=null)
        {
            if (!actor) return;
            int type=active();
            var existing=actor.GetComponent<PcTeraCrown>();
            if (existing && existing.Type==type)
            {
                existing.PlayScene=playScene;
                existing.FullFaint=fullFaint;
                existing.Trainer=trainer;
                existing.Fainted=fainted ?? existing.Fainted;
                existing.Notify=notify ?? existing.Notify;
                return;
            }
            if (existing) existing.Retire();
            if (type<0) return;
            PcTeraCrown crown=null;
            try
            {
                string path=PcMods.ModFilePath("NatDex/Tera/particles.bundle");
                if (string.IsNullOrEmpty(path)) return;
                var skin=actor.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
                const string anchor="eff_overhead01";
                var point=skin ? skin.MoveNode(anchor) : null;
                TeraMedia.GemMount? model=null;
                int size=skin && skin.MoveSize>=0 ? skin.MoveSize : sizeHint;
                crown=actor.AddComponent<PcTeraCrown>();
                crown.PlayScene=playScene;
                crown.FullFaint=fullFaint;
                crown.Trainer=trainer;
                crown.Skin=skin;
                crown.Fainted=fainted;
                crown.Notify=notify;
                Transform origin=null,partsAt=null;
                (float[] position,float[] rotation,float scale)? parts=null;
                string table=Path.Combine(Path.GetDirectoryName(path),TeraMedia.FileName(TeraMedia.GemTable));
                if (species>=0 && File.Exists(table))
                {
                    var (mount,gem)=TeraMedia.GemPlacement(PcPrewarm.GemRows(table),species,sex,form,type);
                    // Match the rendered rig first. For example, waist_a exists in the
                    // Stellar body but not in the separate effect-locator skeleton.
                    var bones=skin ? null : actor.GetComponentsInChildren<Transform>(true);
                    Transform Socket(string name)
                    {
                        if (skin) return skin.EffectNode(name) ?? skin.MoveNode(name);
                        string compact=name.Replace("_","");
                        var exact=bones.FirstOrDefault(t=>string.Equals(t.name.Replace("_",""),compact,StringComparison.OrdinalIgnoreCase));
                        if (exact) return exact;
                        // The same numbered joint can be feeler_a_02 in Violet and FeelerA2 in BDSP.
                        string key=TeraMedia.NativeGemBone(species,form,name);
                        return bones.FirstOrDefault(t=>string.Equals(t.name,key,StringComparison.OrdinalIgnoreCase));
                    }
                    origin=Socket("origin");
                    if (!origin && !skin) origin=actor.transform;
                    var socket=mount.Node=="origin" ? origin : Socket(mount.Node);
                    if (socket) { model=mount; point=socket; }
                    else Debug.LogWarning($"[Tera] Missing {mount.Node}, using {anchor} for the crown");
                    partsAt=gem.Node=="origin" ? origin : Socket(gem.Node);
                    if (partsAt) parts=(gem.Position,gem.Rotation,gem.Scale);
                    else Debug.LogWarning($"[Tera] No {gem.Node} node for the parts on this model");
                }
                if (skin && !point) throw new InvalidDataException("Missing gem and overhead locators");
                bool terapagos=TeraMedia.TerapagosScene(type,species);
                bool mask=TeraMedia.MaskScene(type,species) && File.Exists(Path.Combine(Path.GetDirectoryName(path),
                    TeraMedia.FileName(TeraMedia.MaskTimeline)));
                var center=skin ? skin.MoveNode("eff_center01") : null;
                var front=skin ? skin.MoveNode("eff_front01") : null;
                var overhead=skin ? skin.MoveNode(anchor) : null;
                crown.Prepare(type,active,visible,point,
                    skin ? null : () => position(TrinityTimeline.NativeJoint(anchor)),
                    () => center ? center.position : position(TrinityTimeline.NativeJoint("eff_center01")),
                    () => front ? front.position : position(TrinityTimeline.NativeJoint("eff_front01")),size,path,origin,partsAt,parts,terapagos,mask,model);
                crown.host.FaintOverhead=()=>overhead ? overhead.position : position(TrinityTimeline.NativeJoint(anchor));
                if (!skin && fullFaint) crown.host.PrepareFaintNative(actor,species,form);
                crown.Framing=actor.GetComponent<PcBattleFraming>();
                if (crown.Framing && crown.host.DownCamera!=null)
                    crown.Framing.PrepareFaintCamera(crown.host.DownCamera,size,true,name=>
                    {
                        var node=skin ? skin.MoveNode(name) : null;
                        return node ? node.position : position(TrinityTimeline.NativeJoint(name));
                    });
                Debug.Log($"[Tera] Crown ready, type={type}, size={size}, mount={model?.Node ?? anchor} scale={crown.GemScale}, prism {(origin ? "on origin" : "off")}, "+
                    $"parts {(parts!=null ? "on "+partsAt.name : "off")}{(terapagos ? ", Terapagos scene ej_99_trtl" : "")}");
            }
            catch (Exception e)
            {
                if (crown) crown.Retire();
                Debug.LogWarning("[Tera] Crown unavailable: "+e);
            }
        }


        // The battle form is already active when the view receives this cut.
        // Keep the original mask until the timeline switches its body layer.
        bool maskForm=true,turtleScene;
        internal string MaskOffShape=>maskForm ? maskGraph?.OffShape : null;

        // The supplied short scene starts at the orb burst. Its own clock
        // must finish before the move can issue damage and reaction cues.
        sealed class TeraOpening
        {
            readonly PcMegaSequence owner;
            readonly PcTeraCrown crown;
            readonly PcMegaSequence bank;
            readonly TeraScene scene;
            readonly float scale;
            readonly PcBattleModel before;
            Vector3? cameraPivot;
            readonly float[] sample=new float[4];
            readonly System.Collections.Generic.Dictionary<string,Transform> mounts=new();
            readonly TrinityTimeline.Cue[] cues;
            float time,frame;
            bool roared;
            readonly List<(Transform mount,Transform bone)> maskLinks=new();
            readonly TrinityTimeline.Cue orbit;
            readonly Color savedField;
            int index;
            Transform focus;
            bool toss;
            TrinityTimeline.Cue? tint;

            readonly Dictionary<string,AudioClip> sounds=new();
            readonly TeraScene.Trainer script;
            PcMegaTrainer trainer;
            MoveProp orb;
            Transform overhead;
            readonly List<(TrinityTimeline.Cue key,Transform node)> charges=new();
            readonly Dictionary<Transform,(Vector3 from,Vector3 to,TrinityTimeline.Cue key)> trails=new();

            void LoadOrb(string folder)
            {
                var sun=RenderSettings.sun;
                if (!sun) throw new InvalidDataException("Missing orb light");
                var primary=new Dictionary<string,Material>();
                var crystal=new Dictionary<string,Material>();
                var images=new Dictionary<string,Texture2D>();
                foreach (var pass in script.Programs)
                {
                    string kind=Path.GetFileNameWithoutExtension(pass.shader);
                    bool jewel=kind=="character_jewel";
                    string name="orb_"+kind+"_"+pass.index;
                    var shader=bank.particleShaders.LoadAsset<Shader>(name);
                    if (!shader || !shader.isSupported) throw new InvalidDataException("Missing "+name);
                    var surface=script.Ball.Surfaces[pass.material];
                    var mat=bank.Own(new Material(shader){name=pass.material,
                        renderQueue=jewel ? 3000 : surface.Transparent ? 3001 : 2000});
                    (jewel ? crystal : primary).Add(pass.material,mat);
                    foreach (var (slot,map) in surface.Maps)
                    {
                        var uniform=slot=="BaseColorMap" ? "_BaseMap" : "_"+slot;
                        if (!mat.HasProperty(uniform)) continue;
                        if (!images.TryGetValue(map.File,out var texture))
                        {
                            var src=PcPrewarm.TakeImage(Path.Combine(folder,TeraMedia.FileName(TeraScene.Trainer.OrbDir+map.File)));
                            texture=bank.Own(new Texture2D(src.Width,src.Height,TextureFormat.RGBA32,true,
                                slot is not ("BaseColorMap" or "EmissionColorMap")));
                            texture.SetPixelData(src.Pixels,0);
                            texture.Apply(true,true);
                            images.Add(map.File,texture);
                        }
                        mat.SetTexture(uniform,texture);
                    }
                    float V(string key)=>surface.Scalars.GetValueOrDefault(key);
                    Vector4 C(string key)
                    {
                        if (key=="BaseColor" && script.BallColors.TryGetValue(pass.material,out var rgba))
                            return new Vector4(rgba[0],rgba[1],rgba[2],rgba[3]);
                        if (!surface.Colors.TryGetValue(key,out var v)) return Vector4.zero;
                        return new Vector4((float)v[0],(float)v[1],(float)v[2],(float)v[3]);
                    }
                    // The probe pair and _Ambient come from the arena probe (BindArenaProbeLater below), as for 912's plates:
                    // Violet binds the loaded area's probe; BDSP arenas have none of their own. Only the colour-space flag here.
                    mat.SetVector("_Ambient",new Vector4(0,0,0,QualitySettings.activeColorSpace==ColorSpace.Gamma ? 1 : 0));
                    mat.SetVector("_ProbeGain",Vector4.one);
                    mat.SetVector("_LightDirection",sun.transform.forward);
                    mat.SetVector("_LightRadiance",sun.color.linear*sun.intensity);      // linear like _Ambient
                    mat.SetVector("_Tint",C("BaseColor"));
                    mat.SetVector("_Glow",C("EmissionColor"));
                    mat.SetVector("_BaseUV",C("UVScaleOffset"));
                    mat.SetVector("_DetailUV",C("UVScaleOffset4"));
                    mat.SetVector("_EmissionUV",C("UVScaleOffsetEmissionNormal"));
                    mat.SetVector("_Surface",new Vector4(0,0,0,V("Metallic")));
                    mat.SetVector("_Normal",new Vector4(0,V("Reflectance"),V("NormalHeight"),V("NormalHeight1")));
                    mat.SetVector("_Roughness",new Vector4(0,0,V("Roughness"),0));
                    mat.SetVector("_Emission",new Vector4(V("EmissionIntensity"),0,0,0));
                    mat.SetVector("_Fresnel",new Vector4(V("FresnelAlphaMin"),V("FresnelAlphaMax"),0,0));
                    mat.SetVector("_JewelColor",C("BaseColorLayer5"));
                    mat.SetVector("_JewelEmission",C("EmissionColorLayer6"));
                    mat.SetVector("_JewelMask",new Vector4(0,0,V("JewelDiscardValue"),V("EmissionNormalHeight")));
                    mat.SetVector("_JewelPulse",new Vector4(0,V("JewelEmissionBias"),V("JewelEmissionFrequency"),0));
                    mat.SetVector("_JewelMetal",new Vector4(0,V("MetallicLayer6"),0,0));
                    mat.SetVector("_JewelRoughness",new Vector4(V("RoughnessLayer6"),0,0,0));
                    mat.SetVector("_JewelFresnel",new Vector4(0,0,0,V("EmissionColorFresnel")));
                    mat.SetVector("_EmissionLayers",new Vector4(0,0,V("EmissionIntensityLayer6"),V("LayerMaskScale1")));
                    mat.SetVector("_LayerMasks",new Vector4(V("LayerMaskScale2"),V("LayerMaskScale3"),V("LayerMaskScale4"),0));
                    for (int i=1;i<=4;i++) mat.SetVector("_Layer"+i,C("BaseColorLayer"+i));
                }
                bank.BindArenaProbeLater(primary.Values.Concat(crystal.Values),owner.attacker);
                orb=new MoveProp { Root=new GameObject("Tball").transform, Motion=script.OrbMotion, Start=script.Begin };
                orb.Root.SetParent(bank.stage.transform,false);
                bank.BindProp("Tball",script.Ball,primary,orb,null);
                foreach (var r in orb.Root.GetComponentsInChildren<Renderer>(true))
                    if (crystal.TryGetValue(r.sharedMaterial.name,out var second))
                        r.sharedMaterials=new[]{r.sharedMaterial,second};
                // Follow the animated jewel, including the authored particle
                // scale. The grip locator controls the ball as a whole.
                if (mounts.TryGetValue("Tball_core",out var core))
                {
                    var pose=scene.Core;
                    if (pose==null || !orb.Bones.TryGetValue(pose.Socket,out var bone))
                        throw new InvalidDataException("Missing Tera orb core socket");
                    var p=pose.Position;
                    var q=pose.Rotation;
                    var size=pose.Scale;
                    core.SetParent(bone,false);
                    core.localPosition=new Vector3(-(float)p[0],(float)p[1],(float)p[2]);
                    core.localRotation=new Quaternion((float)q[0],-(float)q[1],-(float)q[2],(float)q[3]);
                    core.localScale=new Vector3((float)size[0],(float)size[1],(float)size[2]);
                }
                overhead=before ? before.MoveNode(script.LandingNode) : owner.Anchor("ATK",script.LandingNode);
                if (!overhead) throw new InvalidDataException("Missing activation orb locator");
                foreach (var cue in cues)
                    if (cue.Command=="GameObject/AttachTransform" && cue.Name("Target")=="Tball")
                        charges.Add((cue,mounts[cue.Target]));
            }

            void PoseTrainer()
            {
                if (frame<script.Begin || frame>=script.Hide) return;
                var root=orb.Root;
                if (!root.gameObject.activeSelf && PcSettingsIni.Get("probe_diag")=="1")      // TEST-ONLY
                    Debug.Log($"[SV move] probe_diag: Tera orb shown, frame {Time.frameCount}");
                root.gameObject.SetActive(true);
                orb.Pose((int)frame);
                if (frame<script.Detach)
                {
                    if (trainer==null)
                    {
                        var actor=owner.moveTrainers?.FirstOrDefault();
                        if (!actor) throw new InvalidDataException("Missing Tera trainer");
                        trainer=new PcMegaTrainer(actor,violet:script);
                    }
                    var hand=trainer.PoseOrb(frame);
                    var a=script.GripRotation;
                    root.SetPositionAndRotation(hand.position,hand.rotation*Quaternion.Euler(a.x,-a.y,-a.z));
                }
                else
                {
                    var a=script.Flight(frame,true);
                    var p=script.Flight(frame,false);
                    var q=owner.attacker.rotation;
                    root.SetPositionAndRotation(overhead.position+q*new Vector3(-p.x,p.y,p.z),q*Quaternion.Euler(a.x,-a.y,-a.z));
                }
                var socket=orb.Bones["loc_attach"];
                root.position+=root.position-socket.position;
                foreach (var (cue,node) in charges)
                    if (frame>=cue.Start && frame<cue.End) node.position=root.position;
            }

            public TeraOpening(PcMegaSequence owner,PcTeraCrown crown,string path)
            {
                this.owner=owner;
                this.crown=crown;
                string folder=Path.GetDirectoryName(path);
                var skin=owner.attacker.GetComponent<PcBattleModel>();
                byte[] Read(string name)=>File.ReadAllBytes(Path.Combine(folder,TeraMedia.FileName(name)));
                bool full=owner.trainerOpening;
                // Short throws the orb with Violet's ballthrow01 (transform01_c02) with the orb already in the hand:
                // its window opens at the throw trigger, the orb leaves the hand at the clip's release and flies to
                // the attacker, then the activation continues from the burst.
                toss=!full && owner.trainerThrow;
                // (the scene and the trainer's script, parsed ahead when the move list offered Tera: PcPrewarm)
                bool water=skin && skin.MoveStance==1, floating=skin && skin.MoveStance==2;
                bool mask=crown.host && crown.host.maskScene &&
                    File.Exists(Path.Combine(folder,TeraMedia.FileName(TeraScene.MaskTimeline)));
                bool turtle=crown.host && crown.host.turtleScene &&
                    File.Exists(Path.Combine(folder,TeraMedia.FileName(TeraScene.TurtleTimeline)));
                if (PcPrewarm.Take(TeraSceneKey(folder,crown.Type,!full,water,floating,toss,mask,turtle),out (TeraScene cut,TeraScene.Trainer script) ready))
                    (scene,script)=ready;
                else
                {
                    scene=new TeraScene(Read,crown.Type,!full,water,floating,toss,mask,turtle);
                    if (full || toss) script=new TeraScene.Trainer(Read,scene.Track);
                }
                scale=crown.Scale;
                savedField=owner.fieldTint;
                if (!mask && !turtle) orbit=scene.Track.Events.Single(c=>c.Target=="cam_adjust_scale" && c.Command=="Title/Battle/GemSRT");
                cues=scene.Track.Events.Where(c=>scene.Banks.ContainsKey(c.Target) || c.Target=="cam_adjust_scale" ||
                    c.Command=="Audio/PostEventAtObject" && !TeraScene.OtherType(c.Target,crown.Type) ||
                    turtle && c.Target=="ATK" && c.Command=="Model/SetVisibility" ||
                    mask && (c.Target=="ATK_CROWN_MASK" && c.Command=="Animation/SetBool" ||
                        c.Target=="ATK" && c.Command is "Model/SetVisibility" or "Animation/SetBool") ||
                    c.Target=="ATK" && c.Command=="Title/BlendColor/ObjectBlendColor" ||
                    c.Command is "Title/Fade/SetFadeOut" or "Title/Fade/SetFadeIn" ||
                    c.Target is "DEF" or "TR" && c.Command=="Model/SetVisibility")
                    // Violet hides its trainer for the cut after the throw. Short stays on BDSP's camera, where the
                    // trainer who threw stays in view.
                    .Where(c=>!(scene.Brief && c.Target=="TR" && c.Command=="Model/SetVisibility"))
                    .Where(c=>!scene.Brief || c.Start<scene.First && (scene.Live.Contains(c.Target) ||
                            turtle && c.Target=="cam_adjust_scale") ||
                        c.Start>=scene.First && (c.Start<=(mask ? scene.Last : scene.Change) ||
                        c.Command=="Particle/Stop" && c.Start<=scene.Last))
                    .OrderBy(c=>c.Start).ToArray();
                frame=scene.First;
                var root=new GameObject("Tera activation") { layer=owner.gameObject.layer };
                root.transform.SetParent(owner.transform,false);
                bank=root.AddComponent<PcMegaSequence>();
                try
                {
                    bank.violetMove=true;
                    bank.battleCamera=owner.battleCamera;
                    bank.stage=new GameObject("Tera activation effects");
                    bank.particleShaders=PcBundles.Load(path);
                    if (!bank.particleShaders) throw new InvalidDataException("Unreadable Tera activation bundle");
                    bank.moveTrack=scene.Track;
                    // The activation's banks bind over the frames before its first one, driven by the activation's player
                    // (BeginTera: StartWhenBound); the bank keeps the scene's track until then (Bound).
                    bank.deferBinds=true;
                    foreach (var pair in scene.Banks)
                    {
                        var node=new GameObject(pair.Key).transform;
                        node.SetParent(bank.stage.transform,false);
                        mounts.Add(pair.Key,node);
                        var start=cues.Single(c=>c.Target==pair.Key && c.Command=="Particle/Emit");
                        var stop=cues.FirstOrDefault(c=>c.Target==pair.Key && c.Command=="Particle/Stop" && c.Start>=start.Start &&
                            TrinityTimeline.StopActs(c));
                        bool kill=stop.Command!=null && stop.Flag("Kill");
                        bank.MoveBank(folder,Path.GetFileNameWithoutExtension(TeraMedia.FileName(pair.Value)),node,
                            start.Start,stop.Command==null ? scene.Last : stop.Start,kill,
                            // The glow over the crystal fades in four frames as it shatters.
                            stop.Command!=null && stop.Flag("Fade"));
                    }
                    bank.deferBinds=false;
                    if (turtle)
                    {
                        // BDSP's command queue has already reloaded Stellar. Keep
                        // the pre-change battle form visible until Violet hides it.
                        if (!crown.Skin) throw new InvalidDataException("Missing Terapagos battler");
                        var rig=bank.Own(new GameObject("Terapagos before Stellar"));
                        rig.SetActive(false);
                        rig.transform.SetParent(owner.attacker,false);
                        before=crown.Skin.StageSignatureForm(rig,1);
                    }
                    if (script!=null) LoadOrb(folder);
                    foreach (var cue in cues.Where(c=>c.Command=="Audio/PostEventAtObject"))
                    {
                        string name=cue.Name("EventName");
                        string sound=TeraScene.SoundFile(folder,name);
                        if (sounds.ContainsKey(name) || !File.Exists(sound)) continue;
                        try
                        {
                            var (rate,channels,samples)=PcPrewarm.Take(PcPrewarm.Sound(sound),out (int,int,float[]) decoded)
                                ? decoded : PcPrewarm.DecodeSound(sound);
                            var clip=bank.Own(AudioClip.Create(name,samples.Length/channels,channels,rate,false));
                            if (!clip.SetData(samples,0))
                                throw new InvalidDataException("Invalid Tera activation sound");
                            sounds.Add(name,clip);
                        }
                        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
                        {
                            // A missing optional decoder must not suppress the trainer or the entire reveal.
                            Debug.LogWarning("[Tera] Skipped sound "+name+": "+e.Message);
                        }
                    }
                    foreach (var cue in cues)
                        if (cue.Command is "GameObject/SetTranslation" or "GameObject/AttachTransform" &&
                            cue.Name("Target")=="ATK" && cue.Name("Node")!="end_head") owner.Anchor(cue);
                    crown.Opening=true;
                    if (full && crown.host) crown.host.PrepareScenePost(scene.Track,PcTeraCrown.SharedShaders);
                    owner.moveAction("all",0);
                    if (mask) crown.host.maskForm=false;
                    if (before)
                    {
                        owner.HideActor(owner.attacker);
                        before.gameObject.SetActive(true);
                    }
                    // Only publish the steps after all setup has succeeded. A failed
                    // trainer cut retries immediately with a different bank.
                    while (bank.pendingBanks.Count>0) owner.pendingBanks.Enqueue(bank.pendingBanks.Dequeue());
                }
                catch
                {
                    crown.Opening=false;
                    if (before)
                    {
                        before.gameObject.SetActive(false);
                        owner.MoveVisibility(true);
                    }
                    // Destroy is deferred. A short-scene retry in this same
                    // frame needs to reopen the same activation bundle.
                    if (bank.particleShaders) bank.particleShaders.Unload(true);
                    bank.particleShaders=null;
                    bank.moveTrack=null;
                    bank.pendingBanks.Clear();
                    Destroy(root);
                    throw;
                }
            }

            /// <summary>The activation's banks are bound (BeginTera).</summary>
            public void Bound()
            {
                if (!bank) throw new InvalidDataException("The Tera activation's banks are gone");
                bank.moveTrack=null;
                Debug.Log($"[Tera] Activation ready, {bank.effects.Count} emitters, exchange {scene.Change}, {sounds.Count} sounds");
            }

            void Apply(TrinityTimeline.Cue cue)
            {
                // The scene goes white over its last sparks and stays so until the battle's own view is back.
                if (cue.Command is "Title/Fade/SetFadeOut" or "Title/Fade/SetFadeIn")
                {
                    owner.BeginMoveFade(cue,cue.Command=="Title/Fade/SetFadeOut");
                    return;
                }
                if (cue.Command=="Audio/PostEventAtObject")
                {
                    // The release chime extends past the activation camera.
                    // Keep its audio alive until the enclosing move finishes.
                    if (sounds.TryGetValue(cue.Name("EventName"),out var clip))
                    {
                        var source=owner.stage.AddComponent<AudioSource>();
                        source.playOnAwake=false;
                        source.clip=clip;
                        bank.owned.Remove(clip);
                        owner.Own(clip);
                        source.Play();
                    }
                    return;
                }
                if (scene.Mask && cue.Command=="Animation/SetBool")
                {
                    if (cue.Target=="ATK_CROWN_MASK" && cue.Name("Name")=="rearparts_hide_enabled")
                        crown.host.maskRearHidden=cue.Flag("Param");
                    else if (cue.Target=="ATK" && cue.Name("Name")=="takara_form_enabled")
                        crown.host.maskForm=cue.Flag("Param");
                    return;
                }
                if (cue.Command=="Model/SetVisibility")
                {
                    bool show=cue.Flag("Visibility");
                    if (cue.Target=="ATK")
                    {
                        if (before) before.gameObject.SetActive(false);
                        owner.hideAttacker=!show;
                        owner.MoveVisibility(true);
                        return;
                    }
                    if (cue.Target=="TR") owner.MoveSceneVisibility(true,show);
                    else if (!show) owner.HideActor(owner.defender);
                    else owner.MoveVisibility(true);
                    return;
                }
                if (cue.Target=="ATK") { tint=cue; return; }
                if (cue.Target=="cam_adjust_scale")
                {
                    if (cue.Command=="GameObject/AttachTransform" && cue.Name("Target")!="TR")
                    {
                        cameraPivot=null;
                        focus=owner.Anchor(cue);
                    }
                    if (cue.Command=="GameObject/SetTranslation" && cue.Name("Target")=="ATK_CROWN_LOC")
                    {
                        focus=crown.transform;
                        cameraPivot=crown.CrownLocator;
                        return;
                    }
                    if (scene.Turtle && cue.Command=="GameObject/SetTranslation" && cue.Name("Target")!="")
                    {
                        // These are one-frame translations, unlike the final
                        // live attachment to eff_front01.
                        string joint=cue.Name("Node");
                        bool prior=cue.Start<scene.Form.Start;
                        focus=prior && joint!="origin" ? before.MoveNode(joint) : owner.Anchor("ATK",joint);
                        if (!focus) throw new InvalidDataException("Missing Terapagos camera locator "+joint);
                        var t=cue.Vector("Translation");
                        var shift=new Vector3(-t.x,t.y,t.z);
                        if (cue.Flag("IsAdjustScale"))
                            shift*=prior ? TeraMedia.CrownScale(before.MoveSize) : scale;
                        cameraPivot=focus.position+(cue.Integer("TransformType")==2 ? owner.attacker.rotation*shift : shift);
                        return;
                    }
                    return;
                }
                var mount=mounts[cue.Target];
                if (scene.Mask && cue.Command=="GameObject/AttachTransform" && cue.Name("Target")=="ATK_CROWN_MASK")
                {
                    // Keep particle ownership on the temporary bank. Parenting under
                    // the persistent accessory would leak the effect after the cut.
                    var prop=crown.host.maskProp;
                    if (prop!=null && prop.Bones.TryGetValue(cue.Name("Node"),out var bone))
                        maskLinks.Add((mount,bone));
                    return;
                }
                if (script==null && cue.Command=="GameObject/AttachTransform" && cue.Name("Target")=="Tball")
                {
                    // Short has no orb: the burst opens where Full's orb comes to rest at the attacker.
                    var land=scene.Landing;
                    var at=land.Vector("Translation");
                    var rest=before ? before.MoveNode(land.Name("Node")) : owner.Anchor(land);
                    if (rest) mount.SetPositionAndRotation(rest.position+owner.attacker.rotation*new Vector3(-at.x,at.y,at.z),
                        owner.attacker.rotation);
                    return;
                }
                switch (cue.Command)
                {
                    case "GameObject/SetTranslation":
                        var p=cue.Vector("Translation");
                        var offset=new Vector3(-p.x,p.y,p.z);
                        if (cue.Integer("TransformType")==2) offset=owner.attacker.rotation*offset;
                        // Some rigs omit end_head. The previous same-tick key
                        // supplies an origin on those rigs before the head arc.
                        var node=cue.Name("Node")=="end_head"
                            ? owner.attacker.GetComponent<PcBattleModel>()?.MoveNode("end_head") : owner.Anchor(cue);
                        if (!node) break;
                        var position=node.position+offset;
                        if (cue.End>cue.Start+1) trails[mount]=(mount.position,position,cue);
                        else mount.position=position;
                        break;
                    case "GameObject/SetRotationByTarget":
                        var a=cue.Vector("Offset");
                        mount.rotation=owner.Actor(cue.Name("Target")).rotation*Quaternion.Euler(a.x,-a.y,-a.z);
                        break;
                    case "GameObject/SetRotation":
                        var r=cue.Vector("Rotation");
                        mount.rotation=(cue.Flag("isRelative") ? mount.rotation : Quaternion.identity)*Quaternion.Euler(r.x,-r.y,-r.z);
                        break;
                    case "GameObject/SetScale":
                        var s=cue.Vector("Scale");
                        mount.localScale=new Vector3(s.x,s.y,s.z);
                        break;
                    case "Particle/Emit":
                        if (cues.Any(c=>c.Target==cue.Target && c.Command=="Title/Battle/AdjustScaleTarget" && c.Start<=cue.Start))
                            mount.localScale*=before && cue.Start<scene.Form.Start ? TeraMedia.CrownScale(before.MoveSize) : scale;
                        break;
                }
            }

            public bool Advance()
            {
                frame=scene.First+time*60;
                if (frame>=scene.Last) return false;
                time+=Time.deltaTime;
                // Use the battlefield-only multiplier so no crystal or actor
                // inherits the arena tint. Release before the attack track.
                var light=savedField;
                foreach (var keyframe in scene.Field)
                {
                    if (frame<keyframe.Start) break;
                    var rgb=keyframe.Vector("RGB");
                    light=Color.Lerp(light,new Color(rgb.x,rgb.y,rgb.z),
                        TrinityTimeline.Ease(keyframe.OptionalEase,keyframe.Start,keyframe.End,frame));
                }
                var reset=scene.Reset;
                owner.fieldTint=frame<reset.Start ? light : Color.Lerp(light,savedField,
                    TrinityTimeline.Ease(reset.OptionalEase,reset.Start,reset.End,frame));
                foreach (var entry in owner.nativeAnchors)
                    entry.Value.position=owner.nativePosition(entry.Key.side,entry.Key.joint);
                while (index<cues.Length && cues[index].Start<=frame) Apply(cues[index++]);
                owner.SampleMoveFade((int)frame);
                if (script!=null)
                {
                    if (frame>=script.Hide)
                    {
                        orb.Root.gameObject.SetActive(false);
                        // Short hands the trainer back to BDSP's own idle once the orb is gone.
                        if (toss && trainer!=null) { trainer.Dispose(); trainer=null; }
                    }
                    else PoseTrainer();
                    foreach (var (mount,arc) in trails)
                        mount.position=Vector3.Lerp(arc.from,arc.to,TrinityTimeline.Ease(arc.key.OptionalEase,
                            arc.key.Start,arc.key.End,frame));
                }
                if (tint is TrinityTimeline.Cue key)
                {
                    float t=TrinityTimeline.Ease(key.OptionalEase,key.Start,key.End,(int)frame);
                    var a=key.Vector("BeginColor");
                    var b=key.Vector("EndColor");
                    var color=Color.Lerp(new Color(a.x,a.y,a.z,key.Scalar("BeginAlpha")),
                        new Color(b.x,b.y,b.z,key.Scalar("EndAlpha")),t);
                    var body=before && key.Start<scene.Form.Start ? before : owner.attacker.GetComponent<PcBattleModel>();
                    if (body) body.MoveColor(color);
                    if (frame>=key.End) tint=null;
                }
                if (frame>=scene.Change && crown.Opening)
                {
                    crown.Opening=false;
                    owner.moveAction("tera_scene_change",0);
                }
                if (!roared && frame>=scene.Roar)
                {
                    roared=true;
                    owner.moveAction("tera_scene_roar",0);
                }
                foreach (var link in maskLinks)
                    if (link.bone) link.mount.SetPositionAndRotation(link.bone.position,link.bone.rotation);
                foreach (var fx in bank.effects) Draw(fx,(int)frame);
                if (crown.host) crown.host.SampleScenePost((int)frame);
                return true;
            }

            (Vector3 position,Quaternion rotation,float lens)? battleView;

            public void View(Camera camera)
            {
                if (!scene.Brief && frame>=scene.CameraEnd)
                {
                    // The return key releases only the camera, not the
                    // remaining actor, crown or field illumination tracks.
                    bank.ViewCrown(camera);
                    return;
                }
                bool held=script!=null && frame<script.Detach && trainer!=null;
                // Short opens inside Violet's shot 130, the camera in the trainer's space that follows the orb from the
                // hand to the throw (depth 0.8-1.6 m, lens 20-33 degrees over 234-278). While the trainer holds the orb
                // Short takes that shot as Full does, then returns to BDSP's battle camera as it was.
                if (scene.Brief && held)
                    battleView??=(camera.transform.position,camera.transform.rotation,camera.fieldOfView);
                else if (scene.Brief && battleView is {} view)
                {
                    camera.transform.SetPositionAndRotation(view.position,view.rotation);
                    camera.fieldOfView=view.lens;
                    battleView=null;
                }
                // Short stays on BDSP's battle camera and keeps its direction. Its depth follows Violet's camera for
                // the same frame: the point the source rig is attached to (cam_adjust_scale, scaled by the size
                // class) sits as deep in BDSP's view as in the source view, corrected for the two lenses, so the
                // crystal and its shatter take the share of the screen they take in Violet. The camera also rises or
                // sinks along its own up axis until that point sits as high in the frame as in Violet's: from 321 the
                // rig holds the attacker's origin, the feet, near the bottom edge (-0.8 to -1.5 of the half height
                // over 330-450), which leaves the growing crystal its headroom (else its top is cut off).
                // Camera_mask is attached to cam_offset, an unscaled origin
                // with the attacker's rotation. It replaces cam_adjust_scale.
                bool maskShot=scene.Mask && frame>=scene.MaskCamera.Start;
                if (maskShot) focus=owner.Anchor("ATK","origin");
                float shotScale=maskShot || scene.Turtle && frame<scene.TurtleScaleAt ? 1 : scale;
                if (frame>=orbit.Start && frame<orbit.End && orbit.Flag("IsScale"))
                    shotScale=crown.GemScale;
                if (scene.Brief && !held)
                {
                    var source=scene.Cameras.LastOrDefault(c=>c.Start<=frame);
                    var rig=scene.Track.Events.Where(c=>c.Target=="cam_adjust_scale" && c.Start<=frame &&
                        c.Command=="GameObject/AttachTransform" && c.Name("Target")!="TR").OrderBy(c=>c.Start).ToArray();
                    var hold=maskShot || scene.Turtle ? focus : rig.Length==0 ? null : owner.Anchor(rig[^1]);
                    if (source!=null && hold)
                    {
                        float key=frame-source.Start;
                        source.Position.Sample(key,sample);
                        var offset=new Vector3(-sample[0],sample[1],sample[2])*shotScale;
                        var pivot=cameraPivot ?? hold.position;
                        source.Rotation.Sample(key,sample);
                        var look=new Quaternion(sample[0],-sample[1],-sample[2],sample[3])*Quaternion.Euler(0,180,0);
                        source.Fov.Sample(key,sample);
                        // The rig point in Violet's camera space, and the two lenses' half heights at unit depth.
                        var point=Quaternion.Inverse(look)*-offset;
                        float sourceLens=Mathf.Tan(sample[0]*.5f),lens=Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad);
                        float depth=point.z*sourceLens/lens;
                        var t=camera.transform;
                        float now=Vector3.Dot(pivot-t.position,t.forward);
                        if (float.IsFinite(depth) && now<depth) t.position-=t.forward*(depth-now);
                        now=Vector3.Dot(pivot-t.position,t.forward);
                        float height=point.y/(point.z*sourceLens)*now*lens;
                        if (point.z>0 && now>0 && float.IsFinite(height))
                            t.position+=t.up*(Vector3.Dot(pivot-t.position,t.up)-height);
                    }
                    bank.ViewCrown(camera);
                    return;
                }
                if (!held && !focus) return;
                var shot=scene.Cameras.LastOrDefault(c=>c.Start<=frame);
                if (shot==null) return;
                float tick=frame-shot.Start;
                shot.Position.Sample(tick,sample);
                var p=new Vector3(-sample[0],sample[1],sample[2]);
                shot.Rotation.Sample(tick,sample);
                var q=new Quaternion(sample[0],-sample[1],-sample[2],sample[3]);
                var facing=held ? trainer.Facing : owner.attacker.rotation;
                var origin=held ? trainer.ZStageOrigin : cameraPivot ?? focus.position;
                camera.transform.SetPositionAndRotation(origin+facing*(held ? p : p*shotScale),
                    facing*q*Quaternion.Euler(0,180,0));
                shot.Fov.Sample(tick,sample);
                camera.fieldOfView=sample[0]*Mathf.Rad2Deg;
                // A host rig can be taller than its Violet size class: the
                // closing shot cut the jewel off above the small ones. Keep the
                // authored lens and rotations, fitting the current silhouette
                // plus the jewel along the source viewing axis (nothing moves
                // when both are in view). The dedicated GemSRT orbit only needs
                // the jewel in view, and keeps Violet's eye without the option.
                if (frame>=scene.Cameras.Last().Start)
                {
                    if (frame>=orbit.Start && frame<orbit.End)
                        camera.transform.position-=camera.transform.forward*crown.ReleaseFit(camera);
                    else
                    {
                        var eye=camera.transform.position;
                        var aim=eye+camera.transform.forward;
                        owner.FitAppeal(ref eye,ref aim,camera.fieldOfView);
                        camera.transform.position=eye;
                    }
                }
                bank.ViewCrown(camera);
            }

            public void End()
            {
                trainer?.Dispose();
                trainer=null;
                if (before) before.gameObject.SetActive(false);
                if (scene.Turtle || scene.Mask) owner.hideAttacker=false;
                if (scene.Mask)
                {
                    if (crown && crown.host)
                    {
                        crown.host.maskRearHidden=false;
                        crown.host.maskForm=true;
                    }
                }
                if (crown) crown.Opening=false;
                if (bank)
                {
                    bank.HideCrown();
                    bank.moveTrack=null;
                    Destroy(bank.gameObject);
                }
                owner.MoveVisibility(true);
                owner.MoveSceneVisibility(true,true);
                if (crown && crown.host) crown.host.SampleScenePost(-1);
                owner.EndMoveFade();
                owner.fieldTint=savedField;
                owner.measuredFrame=-1;
                owner.lift=owner.pullback=0;
                if (roared) owner.moveAction?.Invoke("resume-idle",0);
                owner.moveAction?.Invoke("all",1);
            }
        }

        bool standaloneTera,trainerOpening,trainerThrow;
        public static bool BeginTera(GameObject user,GameObject target,GameObject trainer,GameObject opponent,
            int type,bool full,Func<int,int,Vector3> node,Action<string,int> action)
        {
            if (!user || !target || user.GetComponent<PcMegaSequence>() || !user.GetComponent<PcTeraCrown>()) return false;
            var player=user.AddComponent<PcMegaSequence>();
            try
            {
                player.attacker=user.transform;
                player.defender=target.transform;
                player.moveAction=action;
                player.nativePosition=node;
                player.battleCamera=Camera.allCameras.First(c=>c.name=="BattleCamera_Main");
                player.stage=new GameObject("Terastallization");
                player.BindMoveTrainers(trainer,opponent);
                player.standaloneTera=true;
                player.trainerOpening=full && trainer;
                player.trainerThrow=!full && trainer;
                // Use the existing move camera, pose and cleanup paths. The
                // activation owns its timeline and never delivers a hit.
                player.violetMove=true;
                player.moveTrack=new TrinityTimeline(1);
                player.BeginOpening(type);
                if (player.teraOpening==null) { Destroy(player); return false; }
                // The activation starts once its banks are bound (TeraOpening); the battle waits on Busy meanwhile. A bank that
                // fails ends it as a failed activation does (EndOpening).
                player.bindBudget=GimmickBindBudgetMs;
                player.startAlone=true;
                player.bindFailed=player.EndOpening;
                player.StartWhenBound("Tera activation",()=>
                {
                    player.teraOpening.Bound();
                    player.RegisterCamera();
                    player.UseMoveClips(true);
                    player.Playing=true;
                });
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Tera] Cannot start activation: "+ex.Message);
                Destroy(player);
                return false;
            }
        }

        TeraOpening teraOpening;
        void BeginOpening(int type)
        {
            if (type<0) return;
            var crown=GetComponent<PcTeraCrown>();
            if (!crown || crown.Type!=type || crown.Activated) return;
            if (!crown.PlayScene) return;
            string path=PcMods.ModFilePath("NatDex/TeraScene/particles.bundle");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                bool orbs=Directory.EnumerateFiles(Path.GetDirectoryName(path),"*.orb").Any();
                trainerOpening=trainerOpening && orbs;
                trainerThrow=trainerThrow && orbs;
                try { teraOpening=new TeraOpening(this,crown,path); }
                catch (Exception ex) when ((trainerOpening || trainerThrow) && ex is InvalidDataException or FileNotFoundException)
                {
                    trainerOpening=trainerThrow=false;
                    Debug.LogWarning("[Tera] Trainer media unavailable: "+ex.Message);
                    teraOpening=new TeraOpening(this,crown,path);
                }
                crown.Activated=true;
            }
            catch (Exception ex) { Debug.LogWarning("[Tera] Activation unavailable: "+ex); }
        }

        bool AdvanceOpening()
        {
            try
            {
                if (teraOpening.Advance()) return true;
                moveAction("tera_scene_complete",0);
            }
            catch (Exception ex) { Debug.LogWarning("[Tera] Activation aborted: "+ex); }
            EndOpening();
            if (!standaloneTera) return false;
            Finish();
            return true;
        }

        void EndOpening()
        {
            var scene=teraOpening;
            teraOpening=null;
            scene?.End();
        }

        // The crown shares its bundle across battlers. Keep it separate
        // from particleShaders, which OnDestroy releases even mid-bind.
        AssetBundle crownPrograms;

        internal void PrepareCrown(string folder,AssetBundle shaders,int type,int size,Transform origin=null,
            Transform partsAt=null,(float[] position,float[] rotation,float scale)? parts=null,bool terapagos=false,bool mask=false,float gemScale=0,bool fullFaint=false)
        {
            battleCamera=Camera.allCameras.First(c=>c.name=="BattleCamera_Main");
            violetMove=true;
            PrepareSvBloom(shaders,true);     // Violet's bloom under the SV move look option (PcSvPost.cs).
            stage=new GameObject("Crown bank") { layer=gameObject.layer };
            var moveScale=Vector3.one*TeraMedia.CrownScale(size);
            Transform jewel=stage.transform,particles=jewel;
            if (mask)
            {
                // GemSettingRootTable 1011_0_00..07 has identity IndividualModelData on
                // origin for every type. Keep the scene on the same rig as the body.
                if (!origin) throw new InvalidDataException("Missing Ogerpon origin");
                var mount=TeraMedia.MaskMount(type,File.ReadAllBytes(Path.Combine(folder,TeraMedia.FileName(TeraMedia.MaskObject(type)))));
                maskScene=true;
                stage.SetActive(false);
                jewel=new GameObject("Mask model") { layer=gameObject.layer }.transform;
                jewel.SetParent(stage.transform,false);
                jewel.localScale=Vector3.one*mount.scale;
                // GemVisible hides the model before its sibling fade has finished.
                var body=new GameObject("Mask rig") { layer=gameObject.layer }.transform;
                body.SetParent(jewel,false);
                // Build the inverse bind matrices first. Entry and recall can
                // temporarily collapse the host rig to zero scale.
                var feeler=PrepareMask(folder,shaders,type,body);
                stage.transform.SetParent(origin,false);
                particles=null;
                if (feeler)
                {
                    particles=new GameObject("Mask particles") { layer=gameObject.layer }.transform;
                    particles.SetParent(feeler,false);
                    var q=mount.rotation;
                    particles.localRotation=new Quaternion((float)q[0],-(float)q[1],-(float)q[2],(float)q[3]);
                }
            }
            else stage.transform.localScale=gemScale>0 ? Vector3.one*gemScale : moveScale;
            string key=Path.GetFileNameWithoutExtension(TeraMedia.FileName(TeraMedia.Crown(type,mask)));
            // Use the move mesh and shader binding code, without taking ownership of the shared bundle or scheduling the move
            // camera. The banks bind over the next frames (Lustre: BindSome, the crown hidden meanwhile: PcTeraCrown.LateUpdate),
            // each group with its own track; the appear and faint groups may fail alone, as before.
            void Group(int ticks) => pendingBanks.Enqueue(Step(()=>{ crownPrograms=shaders; moveTrack=new TrinityTimeline(ticks); }).GetEnumerator());
            void Optional(string part,Transform mount,int ticks,string what) =>
                pendingBanks.Enqueue(Tolerant(MoveBankSteps(folder,Path.GetFileNameWithoutExtension(TeraMedia.FileName(part)),mount,0,ticks,false,false,true),what).GetEnumerator());
            // OutDead selects separate timelines for the masks and Stellar Terapagos.
            turtleScene=terapagos;
            string timeline=mask ? TeraMedia.MaskTimeline : terapagos ? TeraMedia.TurtleTimeline : TeraMedia.FaintTimeline;
            string faintFile=Path.Combine(folder,TeraMedia.FileName(timeline));
            if (File.Exists(faintFile))
            {
                var bytes=File.ReadAllBytes(faintFile);
                var track=new TrinityTimeline(bytes);
                try
                {
                    DownActions=new TeraFaintActions(track);
                    DownCamera=new TrinityTimeline(bytes,(field,value)=>TrinityTimeline.MoveCondition(field,value,true,true,size));
                }
                catch (Exception e)
                {
                    DownActions=null;
                    Debug.LogWarning("[Tera] Native faint retained: "+e.Message);
                }
                faintTrack=new TeraMedia.FaintTrack(track,type);
                PrepareFaintLight(track,shaders);
                PrepareFaintAudio(track);
                PrepareStars(folder,shaders,track);
            }
            deferBinds=true;
            try
            {
                Group(3600);
                if (particles) MoveBank(folder,key,particles,0,int.MaxValue,false);
                // Violet's Tera scene object (ej_NN_0.trsot) keeps the core on the crown's locator, the prism on
                // the Pokemon's origin at the crown's scale, and the parts on the node and transform of the form's
                // row in the placement table (GemSettingRootTable.DefaultEffect*). Older imports lack the table.
                void Load(string part,Transform mount)
                {
                    if (File.Exists(Path.Combine(folder,TeraMedia.FileName(part))))
                        MoveBank(folder,Path.GetFileNameWithoutExtension(TeraMedia.FileName(part)),mount,0,int.MaxValue,false);
                }
                if (!terapagos && !mask) Load(TeraMedia.Core(type),stage.transform);   // ej_99_trtl has no core
                if (origin)
                {
                    prismNode=origin;
                    prismMount=new GameObject("Prism") { layer=gameObject.layer }.transform;
                    prismMount.SetParent(stage.transform,false);
                    Load(TeraMedia.Prism(type,mask),prismMount);
                }
                if (partsAt && parts is { } at)
                {
                    partsNode=partsAt;
                    partsOffset=new Vector3(-at.position[0],at.position[1],at.position[2]);
                    partsTurn=Quaternion.Euler(at.rotation[0],-at.rotation[1],-at.rotation[2]);
                    partsMount=new GameObject("Parts") { layer=gameObject.layer }.transform;
                    partsMount.SetParent(stage.transform,false);
                    partsMount.localScale=Vector3.one*(at.scale/stage.transform.localScale.x);
                    Load(TeraMedia.Parts(type,mask),partsMount);
                }
                // The appear particles share the crown's mount and scale but run only once, from the gem exchange.
                int crownEffects=0;
                pendingBanks.Enqueue(Step(()=>
                {
                    if (effects.Count==0) throw new InvalidDataException("No drawable Tera emitters");
                    crownEffects=effects.Count;
                }).GetEnumerator());
                Group(AppearTicks);
                foreach (string part in TeraMedia.Appear(type,terapagos,mask))
                    if (File.Exists(Path.Combine(folder,TeraMedia.FileName(part))))
                        Optional(part,jewel,AppearTicks,"[Tera] Crown appear particles unavailable: ");
                pendingBanks.Enqueue(Step(()=>
                {
                    appearEffects.AddRange(effects.Skip(crownEffects));
                    effects.RemoveRange(crownEffects,effects.Count-crownEffects);
                }).GetEnumerator());
                // The faint: the crown's vanish effect on its own mount, the crystal debris on the body.
                debrisStage=new GameObject("Debris bank") { layer=gameObject.layer };
                debrisStage.transform.SetParent(transform,false);
                debrisStage.transform.localScale=moveScale;
                if (faintTrack!=null)
                {
                    var scale=faintTrack.DebrisScale;
                    debrisStage.transform.localScale=Vector3.Scale(moveScale,new Vector3(scale.x,scale.y,scale.z));
                }
                Group(DownTicks);
                foreach (var (part,mount,list) in new[]{(TeraMedia.Vanish(type,terapagos,mask),jewel,vanishEffects),
                    (TeraMedia.Debris(type),debrisStage.transform,debrisEffects)})
                {
                    if (!File.Exists(Path.Combine(folder,TeraMedia.FileName(part)))) continue;
                    const string warning="[Tera] Faint particles unavailable: ";
                    if (faintTrack==null) Optional(part,mount,DownTicks,warning);
                    else
                    {
                        var window=list==vanishEffects ? faintTrack.Crown : faintTrack.Debris;
                        var bank=Path.GetFileNameWithoutExtension(TeraMedia.FileName(part));
                        pendingBanks.Enqueue(Tolerant(MoveBankSteps(folder,bank,mount,window.start,window.stop,
                            window.kill,window.fade,true),warning).GetEnumerator());
                    }
                    pendingBanks.Enqueue(Step(()=>
                    {
                        list.AddRange(effects.Skip(crownEffects));
                        effects.RemoveRange(crownEffects,effects.Count-crownEffects);
                    }).GetEnumerator());
                }
                if (faintTrack!=null)
                {
                    PrepareFaintLayers(folder,size,timeline,fullFaint);
                    PrepareFaintRecall(folder,timeline);
                }
            }
            finally { deferBinds=false; }
            bindBudget=GimmickBindBudgetMs;
            StartWhenBound("Tera crown",()=>
            {
                crownPrograms=null;
                moveTrack=null;
                foreach (var fx in appearEffects.Concat(vanishEffects).Concat(debrisEffects)) fx.Renderer.enabled=false;
                // The runtime meshes have deliberately inflated culling bounds.
                // Frame only the permanent mesh geometry, never glow quads or dust.
                bool first=true;
                foreach (var fx in effects)
                {
                    if (!fx.Source.InfiniteLife || fx.Source.Mesh==ulong.MaxValue || fx.Program==null) continue;
                    var delta=fx.Source.Translation;
                    var scale=fx.Source.InitialScale;
                    foreach (var v in fx.Program.Geometry.vertices)
                    {
                        var p=new Vector3(v.x*scale.x-delta.x,v.y*scale.y+delta.y,v.z*scale.z+delta.z);
                        if (first) crownBounds=new Bounds(p,Vector3.zero);
                        else crownBounds.Encapsulate(p);
                        first=false;
                    }
                }
            });
        }

        /// <summary>A bank's binding steps whose failure only drops that bank (logged with what).</summary>
        static IEnumerable<int> Tolerant(IEnumerable<int> steps,string what)
        {
            using var step=steps.GetEnumerator();
            while (true)
            {
                try { if (!step.MoveNext()) yield break; }
                catch (Exception e)
                {
                    Debug.LogWarning(what+e.Message);
                    yield break;
                }
                yield return step.Current;
            }
        }

        // Draw a second pass from the current skinned renderer, so the crystal
        // follows its original mesh, joint palette and visibility changes.
        sealed class CrystalPass : ScriptableRenderPass
        {
            public RTHandle Target;
            // Every body renderer has its own shell; the first one drawn this frame captures the shared backdrop.
            public bool Capture=true;
            public SkinnedMeshRenderer Skin;
            public Renderer Shell;
            public bool Baked;
            int[][] nativeFaces;

            // The retail bundles can discard CPU access to the shared mesh.
            // BakeMesh keeps the animated pose in the source renderer's local
            // space and restores the full index buffer on each bake.
            public void NativePose()
            {
                Skin.BakeMesh(Surface,false);
                nativeFaces ??= Layers.Select(layer=>Surface.GetTriangles(layer.index)).ToArray();
                Surface.subMeshCount=nativeFaces.Length;
                for (int i=0;i<nativeFaces.Length;i++) Surface.SetTriangles(nativeFaces[i],i,false);
                if (!Surface.HasVertexAttribute(VertexAttribute.Tangent)) Surface.RecalculateTangents();
            }

            public PcBattleModel Actor;
            public Mesh Original,Surface;
            public readonly Dictionary<int,int> SurfaceSlots=new();
            public void Faces(int index,int[] triangles)
            {
                if (Surface && Skin && Skin.sharedMesh==Original && SurfaceSlots.TryGetValue(index,out int slot))
                    Surface.SetTriangles(triangles,slot,false);
            }
            public void Vertices(Vector3[] points)
            {
                if (Surface && Skin && Skin.sharedMesh==Original) Surface.vertices=points;
            }
            public readonly List<(int index,Material material)> Layers=new();

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer context)
            {
                if (Target==null || !Capture || !Shell || !Shell.enabled || !Shell.gameObject.activeInHierarchy ||
                    Shell.forceRenderingOff || !Surface) return;
                var scene=context.Get<UniversalResourceData>();
                // Capture before the transparent shell, into a separate
                // texture. The original projection samples 1-v.
                // (One unsafe pass that copies into the target as it is, not an imported texture: RenderGraph.ImportTexture's
                // signature differs between URP Core built with and without UNITY_ENABLE_CHECKS - PcMegaCamera.MoveBackdrop.)
                using var builder=graph.AddUnsafePass<CopyData>("Crystal refraction input",out var data);
                data.Source=scene.activeColorTexture;
                data.Target=Target;
                builder.UseTexture(data.Source,AccessFlags.Read);
                builder.AllowPassCulling(false);        // writes only the target outside the graph
                builder.SetRenderFunc(static (CopyData copy,UnsafeGraphContext ctx)=>
                    CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd).Blit((RTHandle)copy.Source,copy.Target,
                        new Vector2(1,-1),new Vector2(0,1)));
            }
            sealed class CopyData { public TextureHandle Source; public RTHandle Target; }
        }

        readonly List<CrystalPass> crystals=new();

        static List<(int index,bool second)> NativeParts(SkinnedMeshRenderer skin)
        {
            var result=new List<(int,bool)>();
            var mesh=skin.sharedMesh;
            if (!mesh.HasVertexAttribute(VertexAttribute.Normal) ||
                !mesh.HasVertexAttribute(VertexAttribute.TexCoord0)) return result;
            var materials=skin.sharedMaterials;
            for (int i=0;i<Math.Min(mesh.subMeshCount,materials.Length);i++)
            {
                var mat=materials[i];
                if (!mat || mat.renderQueue>(int)RenderQueue.GeometryLast ||
                    mesh.GetTopology(i)!=MeshTopology.Triangles) continue;
                string name=mat.name.ToLowerInvariant();
                if (name.Contains("eye") || name.Contains("iris") || name.Contains("glass") ||
                    name.Contains("shadow") || name.Contains("outline") || name.Contains("flame")) continue;
                // BDSP's body material has a single base colour coordinate set.
                if (PcBattleModel.ColorSlot(mat)!=null) result.Add((i,false));
            }
            return result;
        }

        internal void PrepareCrystal(string folder,AssetBundle shaders,int type,GameObject owner,PcBattleModel actor)
        {
            // Violet's shell covers the whole body. A native BDSP battler can split it over several skinned renderers
            // (T07), so each one with a body material gets its own shell; an imported battler draws one skin.
            var bodies=actor ? (actor.ActiveSkin ? new List<(SkinnedMeshRenderer skin,List<(int index,bool second)> parts)>
                    { (actor.ActiveSkin,actor.CrystalParts) } : new())
                : owner.GetComponentsInChildren<SkinnedMeshRenderer>()
                    .Where(r=>r.enabled && r.sharedMesh).Select(r=>(skin:r,parts:NativeParts(r)))
                    .OrderByDescending(b=>b.skin.sharedMesh.vertexCount).ToList();
            bodies.RemoveAll(b=>b.parts.Count==0);
            if (bodies.Count==0) return;
            if (!actor && Array.IndexOf(Environment.GetCommandLineArgs(),"-pcinput")>=0)
                foreach (var (skin,_) in bodies)
                    Debug.Log($"[Tera] Native body {skin.name}, readable={skin.sharedMesh.isReadable}, tangents={skin.sharedMesh.HasVertexAttribute(VertexAttribute.Tangent)}, materials="+
                        string.Join(",",skin.sharedMaterials.Select(m=>m ? m.name : "-")));
            if (!battleCamera.TryGetComponent<UniversalAdditionalCameraData>(out var camera) ||
                camera.renderType!=CameraRenderType.Base) return;
            var sun=RenderSettings.sun;
            if (!sun) throw new InvalidDataException("Missing crystal stage light");
            byte[] Read(string path)=>File.ReadAllBytes(Path.Combine(folder,TeraMedia.FileName(path)));
            // (the shell and its maps, decoded ahead when the move list offered Tera: PcPrewarm)
            var (shell,maps)=PcPrewarm.Take(TeraShellKey(folder,type),out (TeraMedia.Shell,Dictionary<string,TrinityTexture>) ready)
                ? ready : (new TeraMedia.Shell(Read,type),null);
            Vector4 Field(string name)
            {
                var v=shell.Vectors[name];
                return new Vector4((float)v[0],(float)v[1],(float)v[2],(float)v[3]);
            }
            Texture2D Texture(string slot)
            {
                var source=maps!=null && maps.TryGetValue(slot,out var decoded) ? decoded : new TrinityTexture(Read(shell.Maps[slot]));
                bool emission=slot=="EmissionColorMap";
                var image=Own(new Texture2D(source.Width,source.Height,TextureFormat.RGBA32,true,!emission));
                // The source program flips V itself. Only the base map has
                // already been flipped during the HOME colour conversion.
                if (emission)
                {
                    var flipped=new byte[source.Pixels.Length];
                    int stride=source.Width*4;
                    for (int y=0;y<source.Height;y++)
                        Buffer.BlockCopy(source.Pixels,y*stride,flipped,(source.Height-y-1)*stride,stride);
                    image.SetPixelData(flipped,0);
                }
                else image.SetPixelData(source.Pixels,0);
                image.Apply(true,true);
                return image;
            }

            var normal=Texture("NormalMap");
            var emission=Texture("EmissionColorMap");
            var emissionNormal=Texture("EmissionNormalMap");
            var noise=Texture("FresnelNoiseMap");
            var color=Own(new RenderTexture(battleCamera.pixelWidth,battleCamera.pixelHeight,0,RenderTextureFormat.DefaultHDR));
            color.wrapMode=TextureWrapMode.Clamp;
            if (!color.Create()) throw new InvalidDataException("Missing crystal refraction target");
            foreach (var (skin,parts) in bodies)
            {
                var pass=new CrystalPass { Skin=skin,renderPassEvent=RenderPassEvent.BeforeRenderingTransparents };
                var layers=pass.Skin.sharedMaterials;
                foreach (var part in parts)
                {
                    var source=layers[part.index];
                    string slot=PcBattleModel.ColorSlot(source);
                    if (slot==null || !source.GetTexture(slot)) continue;
                    var program=shaders.LoadAsset<Shader>("crystal_"+shell.Program(false,part.second));
                    if (!program || !program.isSupported) throw new InvalidDataException("Missing crystal surface program");
                    var mat=Own(new Material(program){renderQueue=Math.Max(3001,source.renderQueue+1)});
                    mat.SetTexture("_BaseMap",source.GetTexture(slot));
                    mat.SetTexture("_NormalMap",normal);
                    mat.SetTexture("_EmissionColorMap",emission);
                    mat.SetTexture("_EmissionNormalMap",emissionNormal);
                    mat.SetTexture("_FresnelNoiseMap",noise);
                    mat.SetTexture("_CrystalBackdrop",color);
                    mat.SetVector("_Opacity",Vector4.one);
                    mat.SetVector("_EmissionColor",Field("EmissionColor"));
                    mat.SetVector("_EmissionFresnelColor",Field("EmissionFresnelColor"));
                    mat.SetVector("_FresnelUVSpeed",Field("FresnelUVSpeed"));
                    mat.SetVector("_NormalUV",Field("UVScaleOffsetNormal"));
                    mat.SetVector("_BaseUV",new Vector4(1,-1,0,1));
                    mat.SetVector("_ProbeOrientation",new Vector4(1,0,0,0));
                    mat.SetVector("_LightDirection",sun.transform.forward);
                    mat.SetVector("_LightRadiance",sun.color.linear*sun.intensity);      // linear like _Ambient
                    mat.SetVector("_DiffuseGain",Vector4.one);
                    mat.SetVector("_SpecularGain",Vector4.one);
                    mat.SetVector("_ProbeGain",Vector4.one);
                    // The probe pair and _Ambient: the arena probe (BindArenaProbeLater after the loop), as for the orb.
                    mat.SetVector("_Ambient",Vector4.zero);
                    mat.SetVector("_Display",QualitySettings.activeColorSpace==ColorSpace.Gamma ? new Vector4(1,0,0,0) : Vector4.zero);
                    // The crystal covers the body, and BDSP's character shader draws bodies without fog:
                    // keep the program's fog amount (_Fog) at zero and its two interpolation intervals valid.
                    // Ordinary attacks tint the shell. Faint cues drive the crystal's linear _Blend directly.
                    mat.SetVector("_Fog168",new Vector4(0,1,0,1));
                    mat.SetVector("_Fog169",new Vector4(0,1,0,1));
                    FaintSurface(mat,SvFaintLighting.Shell);
                    pass.Layers.Add((part.index,mat));
                }
                if (pass.Layers.Count==0) continue;
                var overlay=Own(new GameObject("Tera crystal layer"){layer=skin.gameObject.layer});
                overlay.transform.SetParent(skin.transform,false);
                pass.Actor=actor;
                pass.Original=skin.sharedMesh;
                pass.Baked=!actor && (!pass.Original.isReadable || pass.Original.blendShapeCount>0);
                // Excluded eyes and effect overlays must have no draw at all.
                // A null material on a non-empty submesh draws Unity error pink.
                var surface=pass.Surface=Own(pass.Baked ? new Mesh() : Instantiate(pass.Original));
                if (pass.Baked)
                {
                    surface.MarkDynamic();
                    pass.NativePose();
                    overlay.AddComponent<MeshFilter>().sharedMesh=surface;
                    pass.Shell=overlay.AddComponent<MeshRenderer>();
                }
                else
                {
                    surface.subMeshCount=pass.Layers.Count;
                    for (int i=0;i<pass.Layers.Count;i++)
                    {
                        int original=pass.Layers[i].index;
                        pass.SurfaceSlots.Add(original,i);
                        surface.SetTriangles(pass.Original.GetTriangles(original),i,false);
                    }
                    if (!surface.HasVertexAttribute(VertexAttribute.Tangent)) surface.RecalculateTangents();
                    var shellRenderer=overlay.AddComponent<SkinnedMeshRenderer>();
                    shellRenderer.rootBone=skin.rootBone;
                    shellRenderer.bones=skin.bones;
                    shellRenderer.sharedMesh=surface;
                    shellRenderer.quality=skin.quality;
                    shellRenderer.localBounds=skin.localBounds;
                    shellRenderer.updateWhenOffscreen=skin.updateWhenOffscreen;
                    pass.Shell=shellRenderer;
                }
                pass.Shell.enabled=false;
                pass.Shell.shadowCastingMode=ShadowCastingMode.Off;
                pass.Shell.receiveShadows=false;
                pass.Shell.sharedMaterials=pass.Layers.Select(layer=>layer.material).ToArray();
                pass.Target=RTHandles.Alloc(color);
                crystals.Add(pass);
                if (actor)
                {
                    actor.ShellFaces+=pass.Faces;
                    actor.ShellVertices+=pass.Vertices;
                }
                Debug.Log($"[Tera] Crystal ready, type={type}, body {skin.name}, submeshes={surface.subMeshCount}/{pass.Original.subMeshCount}");
            }
            BindArenaProbeLater(crystals.SelectMany(c=>c.Layers.Select(layer=>layer.material)),owner.transform);
        }

        internal void ReleaseCrystal()
        {
            EndFaintLight();
            foreach (var crystal in crystals)
            {
                if (crystal.Actor)
                {
                    crystal.Actor.ShellFaces-=crystal.Faces;
                    crystal.Actor.ShellVertices-=crystal.Vertices;
                }
                if (crystal.Shell) crystal.Shell.enabled=false;
                crystal.Target?.Release();
            }
            crystals.Clear();
        }

        Bounds crownBounds;
        internal bool CrownPoints(Matrix4x4 view,Span<Vector3> points)
        {
            if (!stage || !stage.activeInHierarchy || crownBounds.size==Vector3.zero) return false;
            var basis=view*stage.transform.localToWorldMatrix;
            var lo=crownBounds.min;
            var hi=crownBounds.max;
            for(int i=0;i<8;i++)
                points[i]=basis.MultiplyPoint3x4(new Vector3((i&1)==0 ? lo.x : hi.x,
                    (i&2)==0 ? lo.y : hi.y,(i&4)==0 ? lo.z : hi.z));
            return true;
        }

        internal float CrownPull(Camera camera)
        {
            var t=camera.transform;
            Span<Vector3> points=stackalloc Vector3[8];
            if (camera.orthographic || !CrownPoints(t.worldToLocalMatrix,points)) return 0;
            // Do not chase a cut to another battler. The anchor can sit
            // above the screen, so check the actor origin horizontally.
            var origin=t.InverseTransformPoint(transform.position);
            float slope=Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
            if (origin.z<=camera.nearClipPlane || Math.Abs(origin.x)>slope*camera.aspect*origin.z) return 0;
            float pull=0;
            foreach (var p in points)
                pull=Mathf.Max(pull,TeraMedia.FramePull(p.x,p.y,p.z,slope,camera.aspect));
            return pull;
        }

        const int AppearTicks=240;
        TeraMedia.FaintTrack faintTrack;
        internal int HideJewelAt => faintTrack?.Hide ?? 0;
        int DownTicks => faintTrack?.Duration ?? 180;
        readonly List<Effect> vanishEffects=new(),debrisEffects=new();
        GameObject debrisStage;
        internal bool HasDown => vanishEffects.Count+debrisEffects.Count!=0;

        // A Terastallized Pokemon faints (TERASTAL_RESEARCH 5.4, Short and Off keep the normal faint): the crown vanishes
        // with its fade effect and crystal debris falls off the body. False once the effects have run out.
        internal bool DrawDown(int tick,Vector3 point,Quaternion gemRotation,Quaternion rotation,Vector3 body,bool full)
        {
            // Violet gates outdoor_env.lightapplier on Self and BattleCamera.
            starTick=full && tick<DownTicks ? tick : -1;
            SampleFaintPost(starTick);
            DrawFaintLayers(tick,rotation,body,point);
            if (tick>=HideJewelAt)
            {
                if (maskScene) DrawMask(tick,false);
                foreach (var crystal in crystals)
                    if (crystal.Shell) crystal.Shell.enabled=false;
                foreach (var fx in effects) fx.Renderer.enabled=false;
                foreach (var fx in appearEffects) fx.Renderer.enabled=false;
                appearFrom=-1;
            }
            if (tick>=DownTicks)
            {
                HideFaintRecall();
                EndFaintLight();
                foreach (var fx in vanishEffects.Concat(debrisEffects)) fx.Renderer.enabled=false;
                if (stage) stage.SetActive(false);
                return false;
            }
            stage.SetActive(true);
            if (!maskScene) stage.transform.SetPositionAndRotation(point,gemRotation);
            debrisStage.transform.SetPositionAndRotation(body,rotation);
            DrawFaintRecall(tick,rotation,body);
            DrawFaintLight(tick);
            foreach (var fx in vanishEffects) Draw(fx,tick);
            foreach (var fx in debrisEffects) Draw(fx,tick);
            return true;
        }
        readonly List<Effect> appearEffects=new();
        int appearFrom=-1;
        bool maskScene;
        Transform prismMount,prismNode,partsMount,partsNode;
        Vector3 partsOffset;
        Quaternion partsTurn;
        // Start the appear particles at this crown tick (the gem exchange).
        internal void AppearCrown(int tick) => appearFrom=appearEffects.Count==0 ? -1 : tick;

        internal void HideCrown()
        {
            HideFaintLayers();
            HideFaintRecall();
            starTick=-1;
            SampleFaintPost(-1);
            EndFaintLight();
            crystalAlone=false;
            if (stage) stage.SetActive(false);
            foreach (var crystal in crystals)
                if (crystal.Shell) crystal.Shell.enabled=false;
        }

        // The crystal without its crown, while the crown's banks bind.
        bool crystalAlone;
        internal void DrawCrystal(bool visible)
        {
            HideCrown();
            crystalAlone=visible && crystals.Count!=0;
            if (crystalAlone) ShowCrystal(true);
        }

        void ShowCrystal(bool visible)
        {
            foreach (var crystal in crystals)
            {
                if (!crystal.Shell) continue;
                bool show=visible && crystal.Skin && crystal.Skin.enabled &&
                    !crystal.Skin.forceRenderingOff && crystal.Skin.sharedMesh==crystal.Original;
                if (show && crystal.Baked) crystal.NativePose();
                crystal.Shell.enabled=show;
            }
        }

        internal void DrawCrown(int tick,Vector3 point,Quaternion rotation,float scale,bool visible)
        {
            crystalAlone=false;
            stage.SetActive(visible);
            if (maskScene) DrawMask(tick,visible);
            ShowCrystal(visible);
            if (!visible) return;
            if (!maskScene)
            {
                stage.transform.localScale=Vector3.one*scale;
                stage.transform.SetPositionAndRotation(point,rotation);
            }
            if (prismMount && prismNode) prismMount.SetPositionAndRotation(prismNode.position,prismNode.rotation);
            if (partsMount && partsNode)
                partsMount.SetPositionAndRotation(partsNode.TransformPoint(partsOffset),partsNode.rotation*partsTurn);
            var camera=battleCamera.transform;
            foreach (var fx in effects) Draw(fx,tick);
            if (appearFrom<0) return;
            // Past its window every appear emitter disables itself; then stop sampling them.
            foreach (var fx in appearEffects) Draw(fx,tick-appearFrom);
            if (tick-appearFrom>=AppearTicks) appearFrom=-1;
        }

        internal void ViewCrown(Camera camera)
        {
            if (camera!=battleCamera || !stage || !stage.activeInHierarchy && !crystalAlone) return;
            if (!crystalAlone)
            {
                BeginFaintSurfaces();
                DrawFaintCameraLayers(camera);
            }
            if (crystals.Count!=0 && camera.TryGetComponent<UniversalAdditionalCameraData>(out var data))
            {
                var clock=new Vector4(Time.time,0,0,0);
                bool capture=true;
                foreach (var crystal in crystals)
                {
                    foreach (var layer in crystal.Layers) layer.material.SetVector("_TimeSeconds",clock);
                    // All shells read one backdrop; copy it once, before the first shell that draws.
                    crystal.Capture=capture && crystal.Shell && crystal.Shell.enabled;
                    if (crystal.Capture) capture=false;
                    data.scriptableRenderer.EnqueuePass(crystal);
                }
            }
            if (backdrop!=null && distortionCamera) distortionCamera.scriptableRenderer.EnqueuePass(backdrop);
            ViewBlock(camera);
        }
    }
}
#endif
