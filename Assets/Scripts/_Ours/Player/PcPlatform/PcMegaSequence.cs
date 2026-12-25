// PC platform layer: local transformation playback on the displayed battle actor.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using Object = UnityEngine.Object;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence : MonoBehaviour
    {
        sealed class Effect
        {
            public TrinityParticles.Emitter Source;
            public MeshRenderer Renderer;
            public Material Material;
            public MeshProgram Program;
            public float Size;
            public int Start, Stop, EmissionEnd;
            public string Attachment;
            // The emitter set this effect belongs to and its shader count,
            // for drawing whole sets back to front.
            public Transform BankMount;
            public int BankSize;
        }

        readonly List<Object> owned = new();
        readonly List<Effect> effects = new();
        readonly List<Renderer> hidden = new();

        // A new rig may retire a base accessory while the shell hides both
        // forms. Transfer its visibility so ShowActor cannot revive it.
        internal bool ReleaseVisibility(Renderer accessory) => hidden.Remove(accessory);
        public Action<float,float,Vector2> Post;
        TrinityPresentation.Sequence sequence;

        void UpdatePost()
        {
            if (sequence == null) return;
            float blur = sequence.Blur.Sample(shotFrame, out bool mark, out var screen);
            float dispersion = sequence.Dispersion.Sample(shotFrame, out _);
            Vector2 origin = new Vector2(.5f, .5f);
            if (mark && battleCamera)
            {
                Vector3 point = center;
                point.y = floor + sequence.MarkHeight;
                // The main camera has its field transform between render
                // passes. Project the mark through the actual temporary lens.
                Vector3 viewport;
                if (!OnField && sequence.Shots.Count > 0 && reversion == null)
                {
                    var eye = CameraPosition(shotFrame, out float fov, out var aim);
                    var local = Quaternion.Inverse(Quaternion.LookRotation(aim - eye)) * (point - eye);
                    float span = 2 * Mathf.Max(.0001f, local.z) * Mathf.Tan(fov * Mathf.Deg2Rad * .5f);
                    viewport = new Vector3(.5f + local.x / (span * battleCamera.aspect), .5f + local.y / span, local.z);
                }
                else viewport = battleCamera.WorldToViewportPoint(point);
                if (viewport.z > 0)
                {
                    origin = new Vector2(Mathf.Clamp01(viewport.x), Mathf.Clamp01(viewport.y));
                    // Z-A fades a blur centred on a target by the target's distance from the picture's centre
                    float distance = 2 * Mathf.Max(Mathf.Abs(viewport.x - .5f), Mathf.Abs(viewport.y - .5f));
                    blur = TrinityPresentation.PostTrack.ScreenAtten(blur, distance, screen.start, screen.end);
                }
            }
            // The radial blur is Z-A's own program (the scene pack's svpost_radial: inward, the Global light's sample count, the
            // Offset falloff - Offset is 0 in every scene, so the whole picture). A pack prepared before that pass falls back to
            // BDSP's outward blur (m190; prepare's MoveBundleUpgrade.Rebuild rebuilds such a pack).
            bool own = SceneBlurMaterial();
            if (own)
            {
                sceneBlurOn = blur > 0;
                if (sceneBlurOn)
                {
                    sceneBlur.SetVector(SceneBlurValues, new Vector4(origin.x, origin.y, blur, 0));
                    sceneBlur.SetVector(SceneBlurShape, new Vector4(SceneBlurSamples, battleCamera ? battleCamera.aspect : 16f / 9, 0, 0));
                    if (!sceneBlurLogged)
                    {
                        sceneBlurLogged = true;
                        Debug.Log($"[Mega view] Z-A radial blur from scene frame {shotFrame:0.#}: intensity {blur:0.###}, centre {origin}, " +
                            $"{SceneBlurSamples} samples inward{(mark ? $", on the mark (screen attenuation {screen.start}..{screen.end})" : "")}");
                    }
                }
            }
            Post?.Invoke(own ? 0 : blur, dispersion, origin);
        }

        // Z-A's radial blur pass for the scene (the pack's svpost_radial, SvPostPrograms.cs), set per frame by UpdatePost. Z-A's
        // renderer (documented findings) blurs into RT_PfxRadialBlur at half the picture's width and height (the pass's divisor,
        // 2.0 from its constructor) and composites that over the picture with the falloff weight - 1 everywhere with Offset 0,
        // which every scene has - between its composite and tone mapping. The Z-A post chain (PcZaPost) draws it there; with
        // the chain off PcImageEffects draws it after the game's image effects. Both draw the blur at half size and copy it up.
        public const int SceneBlurDivisor = 2;
        Material sceneBlur;
        bool sceneBlurTried, sceneBlurOn, sceneBlurLogged;
        int sceneBlurDrawn, sceneBlurFrame = -1;
        static PcMegaSequence sceneOwner;
        // Z-A's master light, Global record: PfxRadialBlurSamples 4 (documented finding; the scene cues do not set it)
        const int SceneBlurSamples = 4;
        static readonly int SceneBlurValues = Shader.PropertyToID("_SvBlur"), SceneBlurShape = Shader.PropertyToID("_SvBlurShape");

        bool SceneBlurMaterial()
        {
            if (!sceneBlurTried && particleShaders)
            {
                sceneBlurTried = true;
                var shader = particleShaders.LoadAsset<Shader>("svpost_radial");
                if (shader && shader.isSupported)
                {
                    sceneBlur = Own(new Material(shader) { name = "Z-A radial blur" });
                    sceneOwner = this;
                }
                else if (sequence != null && HasSceneBlur())
                    Debug.LogWarning("[Mega view] the scene blurs the picture radially but its pack has no radial blur pass (prepared " +
                        "before it; prepare again): BDSP's radial blur draws it");
            }
            return sceneBlur;
        }

        bool HasSceneBlur()
        {
            for (float f = 0; f <= sequence.Duration; f++)
                if (sequence.Blur.Sample(f, out _) > 0) return true;
            return false;
        }

        /// <summary>The playing scene's radial blur pass for the stack of `camera` this frame, or null.</summary>
        public static Material SceneBlur(Camera camera)
        {
            var owner=sceneOwner;
            if (!owner || !owner.Playing || !camera || camera!=owner.battleCamera || !owner.sceneBlurOn) return null;
            return owner.sceneBlur;
        }

        /// <summary>PcImageEffects' share of the scene blur: the pass when the Z-A post chain does not draw it, else null.</summary>
        public static Material SceneBlurImageEffect(Camera camera)
        {
            var pass = SceneBlur(camera);
            if (pass == null || PcZaPostFeature.Option?.Invoke() == true && ZaPost(camera) != null) return null;
            return pass;
        }

        /// <summary>A pass drew the scene blur this frame (counted for the scene's closing log).</summary>
        public static void SceneBlurDrawn()
        {
            var owner=sceneOwner;
            if (!owner || owner.sceneBlurFrame==Time.frameCount) return;
            owner.sceneBlurFrame=Time.frameCount;
            owner.sceneBlurDrawn++;
        }

        static PcMegaSequence bloomOwner;
        Material[] bloomPasses;

        RenderTexture meterRead, meterWrite;

        // The previous frame supplies exposure for the whole shot, including
        // bloom. Keep the measurement on the GPU and local to this sequence.
        // Lustre fit (T7), not source: only the limits and speed (TMMinBrightness, TMMaxBrightness, TMChangeSpeed,
        // PfxEyeAdaptationEnable in master.trlgt) are Z-A's. The metering (three fixed taps of the quarter-size glow picture,
        // luma over gain, a per-frame blend by the speed) is ours; Z-A measures and adapts with its own programs in its post
        // chain, which this port runs instead under the Z-A post effects option (mega.zapost, ZaPostChain / PcZaPost).
        public static RenderTexture AdvanceMeter(Camera camera)
        {
            var owner=bloomOwner;
            if (!owner || camera!=owner.battleCamera || !owner.meterRead) return null;
            foreach (var pass in owner.bloomPasses)
                pass.SetTexture("_LustreExposure",owner.meterRead);
            (owner.meterRead,owner.meterWrite)=(owner.meterWrite,owner.meterRead);
            return owner.meterRead;
        }

        // Lustre fit (T9), not source: the glow passes (quarter size, a 4-tap reduction with the gain clamped to IntensityMax,
        // one 15-tap Gaussian blur of sigma 2 texels scaled by BlurRadius, threshold clamp(luma - threshold, 0, 1) * intensity,
        // the scene times the gain plus the glow) are ours around master.trlgt's bloom values; only the blur weights were matched
        // (to a plain Gaussian). Z-A's bloom is its post chain's own pass chain, which the mega.zapost option runs instead.
        void PrepareBloom()
        {
            if (!particleShaders || Resolve("bloom.bin") is not string path) return;
            var shaders=Enumerable.Range(0,4).Select(i=>particleShaders.LoadAsset<Shader>("bloom"+i)).ToArray();
            if (shaders.Any(s=>!s || !s.isSupported)) return;
            using var reader=new BinaryReader(File.OpenRead(path));
            if (reader.BaseStream.Length!=16) return;
            var profile=new Vector4(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            bloomPasses=shaders.Select(s=>Own(new Material(s))).ToArray();
            foreach (var pass in bloomPasses) pass.SetVector("_BloomProfile",profile);
            // The linear blending's decode / encode (packs made before converter 5 have neither: the effects then blend in
            // display space as before)
            var linear=new[]{"bloom5","bloom6"}.Select(n=>particleShaders.LoadAsset<Shader>(n)).ToArray();
            if (linear.All(s=>s && s.isSupported)) linearPasses=linear.Select(s=>Own(new Material(s))).ToArray();
            else if (linear.Any(s=>s)) Debug.LogError("[Mega] the linear blending passes of "+particleShaders.name+" do not load");
            // Older prepared packs have only the four fixed bloom passes.
            if (Resolve("exposure.bin") is string file && particleShaders.LoadAsset<Shader>("bloom4") is Shader meter &&
                meter.isSupported && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RHalf))
            {
                using var data=new BinaryReader(File.OpenRead(file));
                if (data.BaseStream.Length!=16) throw new InvalidDataException("Invalid exposure profile");
                var values=TrinityPresentation.ExposureProfile(1,data.ReadSingle(),data.ReadSingle(),data.ReadSingle());
                if (values[2]>0)
                {
                    Array.Resize(ref bloomPasses,5);
                    bloomPasses[4]=Own(new Material(meter));
                    var settings=new Vector4(values[0],values[1],values[2],1);
                    foreach (var pass in bloomPasses) pass.SetVector("_Meter",settings);
                    RenderTexture History() => Own(new RenderTexture(1,1,0,RenderTextureFormat.RHalf,RenderTextureReadWrite.Linear));
                    meterRead=History();
                    meterWrite=History();
                    var previous=RenderTexture.active;
                    try
                    {
                        RenderTexture.active=meterRead;
                        GL.Clear(false,true,new Color(values[0],0,0,1));
                    }
                    finally { RenderTexture.active=previous; }
                }
            }
            bloomOwner=this;
        }

        // Linear blending without the Z-A post chain (the option off, or a pack without the chain): Z-A blends its effects in
        // linear light. Blended in BDSP's display-encoded picture, the scene's stacked additive effects (soft glows, rings and
        // streaks over each other) sum display values, so the burst turned milky white (2026-12-19, against QwFEPPFfcto). The
        // picture is decoded before the transparents of the camera that draws the scene's effects and encoded again after them
        // (PcZaPostFeature, bloom5 / bloom6): the converted programs write linear light there (ParticleTarget.LinearTarget), and
        // everything after it (the image effects, this glow) sees the display picture as before.
        Material[] linearPasses;

        /// <summary>The decode and encode materials of the playing scene's linear blending on `stackBase`; null when none.</summary>
        public static Material[] LinearBlend(Camera stackBase)
        {
            return bloomOwner && bloomOwner.Playing && stackBase && stackBase==bloomOwner.battleCamera ? bloomOwner.linearPasses : null;
        }

        // Use the same owner as the bloom chain. SV's MoveBank places its
        // emitters on the sequence object's layer, including the crown host.
        internal static Material[] SvLinearBlend(Camera stackBase, out int layer)
        {
            layer=-1;
            if (bloomOwner && bloomOwner.Playing && stackBase==bloomOwner.battleCamera) return null;
            if (QualitySettings.activeColorSpace!=ColorSpace.Gamma) return null;
            var owner=SvBloomOwner(stackBase);
            if (!owner || owner.svLinear==null) return null;
            layer=owner.gameObject.layer;
            return owner.svLinear;
        }

        public static Material[] BloomPasses(Camera camera)
        {
            return bloomOwner && bloomOwner.Playing && camera && camera==bloomOwner.battleCamera
                ? bloomOwner.bloomPasses : SvBloomPasses(camera);     // (Violet's on SV frames under the option: PcSvPost.cs)
        }

        // The Z-A post chain option (PcZaPost.cs, Lustre extension): loaded the first time the option asks for it during
        // this sequence. A pack prepared before the option has no chain (null). A chain that is there but does not load
        // is a converter bug: say so once, and the battle bloom keeps the picture.
        PcZaPostChain zaPost;
        bool zaPostTried;
        int effectLayer=-1;     // the layer the scene's effects are drawn on (the Pokemon's)

        /// <summary>The layer of the playing scene's effects, for the stack camera that draws them; -1 when none plays.</summary>
        public static int EffectLayer(Camera camera)
        {
            var owner=bloomOwner;
            return owner && owner.Playing && camera && camera==owner.battleCamera ? owner.effectLayer : -1;
        }

        public static PcZaPostChain ZaPost(Camera camera)
        {
            var owner=bloomOwner;
            if (!owner || !owner.Playing || !camera || camera!=owner.battleCamera) return null;
            if (!owner.zaPostTried)
            {
                owner.zaPostTried=true;
                try { owner.zaPost=PcZaPostChain.Load(owner.particleShaders,Resolve); }
                catch (Exception x) { Debug.LogError("[PcZaPost] the Z-A post chain did not load: "+x.Message); }
            }
            return owner.zaPost;
        }

        void RestorePost()
        {
            if (sceneBlurLogged) Debug.Log($"[Mega view] Z-A radial blur drawn on {sceneBlurDrawn} frames");
            sceneBlurOn = sceneBlurLogged = false;
            sceneBlurDrawn = 0;
            if (sceneOwner==this) sceneOwner=null;
            if (bloomOwner==this) bloomOwner=null;
            zaPost?.Dispose();
            zaPost=null;
            var restore = Post;
            Post = null;
            restore?.Invoke(0, 0, Vector2.zero);
        }
        Action swap;
        GameObject stage;
        Vector3 center;
        float elapsed, radius;
        Vector3 anchor;
        int impactTick, concealTick;
        bool sourcePrimal, appealPending;
        MeshRenderer flash;
        bool brief;
        Transform chargePivot;
        Vector3 donorOffset;
        readonly Dictionary<string,Vector3> effectOrigins=new();
        // Z-A can still reference the outgoing rig at impact. Retain its last
        // posed centre before ApplyChange restores its field scale and retires it.
        Vector3 outgoingCenter;
        PcBattleModel outgoingView;

        bool TryEffectPoint(string actor,string node,int frame,out Vector3 point)
        {
            point=anchor;
            if (node=="origin") { point=GroundOrigin; return true; }
            bool incoming=TrinityTimeline.IncomingAnchor(sequence.Boss,sequence.Exchange,actor,frame);
            if (incoming)
            {
                // A form change can precede the new rig's first LateUpdate.
                // Retry instead of locking the burst to the outgoing rig or a bind pose.
                if (swap!=null) return false;
                var view=GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled && m!=outgoingView);
                if (!view || !view.HasPose) return false;
                var pivot=view.EffectNode(node);
                if (!pivot) return false;
                point=pivot.position;
            }
            else if (swap==null) point=outgoingCenter;
            else
            {
                var pivot=EffectNode(node);
                if (pivot) point=pivot.position;
            }
            return true;
        }

        // A SetTranslation cue samples once. An attached burst (both Raichu
        // forms) follows DEF until detachment, then keeps the last sample.
        void PlaceEffects(float frame)
        {
            foreach (var pair in sequence.Anchors)
            {
                var keys=pair.Value;
                int index=keys.Length-1;
                while (index>=0 && keys[index].frame>frame) index--;
                if (index<0) continue;
                var key=keys[index];
                if (frame>=key.detach && sampledOrigins.TryGetValue(pair.Key,out var done) && done==index) continue;
                if (!TryEffectPoint(key.actor,key.node,key.frame,out var origin)) continue;
                effectOrigins[pair.Key]=origin+Vector3.up*key.height;
                sampledOrigins[pair.Key]=index;
            }
        }
        readonly Dictionary<string,int> sampledOrigins=new();
        bool ShortMega => sequence != null && sequence.ChargeStart > 0;
        Transform EffectNode(string name)
        {
            var active=GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
            if (active) return active.EffectNode(name);
            string native=name.Replace("_","");
            return GetComponentsInChildren<Transform>().FirstOrDefault(t=>
                string.Equals(t.name,name,StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.name,native,StringComparison.OrdinalIgnoreCase));
        }
        Transform EffectCenter() => EffectNode("eff_center01");
        PcMegaTrainer trainer, fieldTrainer;
        bool zGesture;
        PcBattleModel zActor;
        float[][] zCharge,zRelease;
        Vector3 zCenter;
        bool zHidden;
        Vector3 wrist,waist;
        float gestureTime;

        // Hold the move command only while the local trainer is performing the
        // gesture. Its PP, damage and any subsequent view commands stay native.
        // Moves with an Ultra Sun Z cut (the edit layer holds their command).
        public static bool HasZCut(int move) => UltraEffects.PlayableZScene(move);

        public static bool BeginZ(GameObject owner,GameObject actor,int player,GameObject target,string title)
            =>BeginZ(owner,actor,player,target,title,723,null,null);

        public static bool BeginZ(GameObject owner,GameObject actor,int player,GameObject target,string title,
            int move,Action<string,int> action,Func<int,int,Vector3> node)
            =>BeginZ(owner,actor,player,target,title,move,action,node,true,null);

        public static bool BeginZ(GameObject owner,GameObject actor,int player,GameObject target,string title,
            int move,Action<string,int> action,Func<int,int,Vector3> node,bool hit,GameObject secondTarget)
            => BeginZCut(owner,actor,player,target,title,move,action,node,hit,secondTarget,false,false);

        public static bool BeginZ(GameObject owner,GameObject actor,int player,GameObject target,string title,
            int move,Action<string,int> action,Func<int,int,Vector3> node,bool hit,GameObject secondTarget,bool called)
            => BeginZCut(owner,actor,player,target,title,move,action,node,hit,secondTarget,false,called);

        // The physical and special variants share the trainer bank and soundtrack.
        // Select that bank without playing the second (attack) sequence.
        public static bool BeginStatusZ(GameObject owner,GameObject actor,int player,GameObject target,int type,Func<int,int,Vector3> node)
            => (uint)type<18 && BeginZCut(owner,actor,player,target,"Z-Power",622+2*type,(_,_)=>{},node,false,null,true,false);

        static bool BeginZCut(GameObject owner,GameObject actor,int player,GameObject target,string title,
            int move,Action<string,int> action,Func<int,int,Vector3> node,bool hit,GameObject secondTarget,bool trainerOnly,bool called)
        {
            bool elemental=UltraEffects.PlayableZScene(move);
            if (elemental ? action==null || node==null || !PcMods.HasModFile("Mega/Weather/zscenes.bin") : move!=723) return false;
            if (!target || target==owner || !actor || !owner || owner.GetComponent<PcMegaSequence>() ||
                !PcMods.HasModFile("Mega/Weather/zring"+player+".bin") ||
                !PcMods.HasModFile("Mega/Weather/water.bundle")) return false;
            var clock=Environment.GetEnvironmentVariable("LUSTRE_MEGA_TRACE")=="1"
                ? System.Diagnostics.Stopwatch.StartNew() : null;
            var playback=owner.AddComponent<PcMegaSequence>();
            try
            {
                playback.battleCamera=Camera.allCameras.FirstOrDefault(c=>c.name=="BattleCamera_Main");
                if (!playback.battleCamera) throw new InvalidOperationException("Missing battle camera");
                playback.zGesture=true;
                playback.trainerActor=actor;
                playback.stage=new GameObject("Z-Power");
                string archive=PcMods.ModFilePath("Mega/Weather/zscenes.bin");
                using var stream=archive==null ? null : new BinaryReader(File.OpenRead(archive));
                int variant=owner.GetComponent<PcBattleModel>()?.SignatureZVariant(move) ?? 0;
                if (stream!=null && move is >=622 and <=657)
                {
                    var ring=PcMods.ModFilePath("Mega/Weather/zring"+player+".bin");
                    PcPrewarm.Take(ZGestureKey(archive,ring,(move-622)/2,player,called),out playback.zPrepared);
                }
                var scene=stream==null ? null : playback.zPrepared!=null
                    ? new UltraEffects.ZScene(stream,playback.zPrepared.Scene)
                    : new UltraEffects.ZScene(stream,move,variant);
                long parsed=clock?.ElapsedMilliseconds ?? 0;
                byte[] Read(int id)=>scene?.Bank(id) ?? File.ReadAllBytes(PcMods.ModFilePath("Mega/Weather/"+id+".bin"));
                if (elemental)
                {
                    playback.typeCutHit=hit;
                    playback.secondDefender=secondTarget ? secondTarget.transform : null;
                    playback.PrepareTypeCut(scene,player,target,action,node,move,trainerOnly,called);
                }
                else
                {
                    playback.zActor=owner.GetComponent<PcBattleModel>();
                    playback.zCharge=UltraEffects.TrainerCamera(Read(600));
                    playback.zRelease=UltraEffects.TrainerCamera(Read(601));
                    if (!playback.zActor || !playback.zActor.EffectNode("Waist") || playback.zCharge[0].Length!=181 || playback.zRelease[0].Length!=80)
                        throw new InvalidDataException("Missing Z-Move actor or camera");
                    playback.zActor.PrepareZ(Read);
                    playback.trainer=new PcMegaTrainer(actor,null,player);
                    if (scene!=null)
                    {
                        playback.gestureCues=new UltraEffects.ZTimeline(scene.Trainer,scene.Attack).Events
                            .Where(c=>!c.AttackScript).ToList();
                        playback.gestureModels=playback.gestureCues.Where(c=>c.Code==69).ToDictionary(c=>c.Args[0]);
                    }
                    playback.PrepareAttack(target,Read,scene?.Attack);
                    playback.moveAction=action;
                }
                playback.zMoveName=title;
                long trainerReady=clock?.ElapsedMilliseconds ?? 0;
                if (elemental) playback.LoadTypeCutAudio(variant);
                else playback.LoadGestureAudio();
                long audioReady=clock?.ElapsedMilliseconds ?? 0;
                int layer=actor.GetComponentInChildren<SkinnedMeshRenderer>().gameObject.layer;
                playback.effectLayer=layer;
                playback.LoadWater(layer,elemental ? scene : null);
                long waterReady=clock?.ElapsedMilliseconds ?? 0;
                playback.LoadReversion(800,layer,elemental ? scene : null);
                long particlesReady=clock?.ElapsedMilliseconds ?? 0;
                // The source sky and floor enclose the trainer. Arena terrain
                // at the same elevation otherwise cuts through the lower half. The arena's ambient particles
                // (the field's smoke and streaks) go with it: the cut replaces the whole battle scene.
                foreach (var renderer in Object.FindObjectsByType<Renderer>())
                    if (renderer.gameObject.layer==21 && renderer.enabled && !renderer.forceRenderingOff &&
                        !renderer.transform.IsChildOf(playback.stage.transform) && !renderer.transform.IsChildOf(actor.transform))
                    {
                        playback.hiddenTrainer.Add(renderer);
                        renderer.forceRenderingOff=true;
                    }
                playback.RegisterCamera();
                playback.Playing=true;
                if (clock!=null)
                    Debug.Log($"[Mega view] Z setup ms prewarmed={playback.zPrepared!=null} parse={parsed} "+
                        $"trainer={trainerReady-parsed} audio={audioReady-trainerReady} models={waterReady-audioReady} "+
                        $"particles={particlesReady-waterReady} camera={clock.ElapsedMilliseconds-particlesReady}");
                playback.zPrepared=null;
                Debug.Log("[Mega view] Z-Power Ring, player "+player);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Mega view] Z-Power gesture unavailable: "+ex);
                playback.Finish();
                return false;
            }
        }

        List<UltraEffects.ZCue> zEvents,gestureCues;
        Dictionary<int,UltraEffects.ZCue> gestureModels;
        readonly Dictionary<int,float[][]> zShots=new();
        readonly Dictionary<PcPrimalWeather.Layer,UltraEffects.ZCue> zParticles=new();
        readonly Dictionary<string,Transform> zSockets=new();
        readonly Dictionary<int,TrinityMotion> zTracks=new();
        TrinityModel zLocator;
        Transform zTarget;
        int zAttackPrevious=-1;
        Vector3 zHome,zTargetScale;
        Quaternion zDirection;
        Renderer[] zDefenders,zAttackers;
        Vector3 ZOrigin=>signaturePoses.Count==0 ? trainer.ZAnchor("Origin") : trainer.ZStageOrigin;

        void PrepareAttack(GameObject target,Func<int,byte[]> read,byte[] scene)
        {
            zEvents=UltraEffects.Attack(scene ?? File.ReadAllBytes(PcMods.ModFilePath("Mega/Weather/zattack.bin")));
            foreach (var cue in zEvents)
                if (cue.Code==42) zShots[cue.Args[1]]=UltraEffects.TrainerCamera(read(cue.Args[1]));
            zLocator=AlolaModel.Load(read(5909).AsSpan(128).ToArray(),true);
            var nodes=new List<Transform>();
            foreach (var bone in zLocator.Bones)
            {
                var node=new GameObject(bone.Name).transform;
                node.SetParent(bone.Parent<0 ? stage.transform : nodes[bone.Parent],false);
                nodes.Add(node);
                zSockets.Add(bone.Name,node);
            }
            for (int i=5949;i<=5952;i++) zTracks.Add(i,AlolaMotion.Read(read(i),zLocator));
            CaptureZActors(target);
        }

        void CaptureZActors(GameObject target)
        {
            zClear=battleCamera.clearFlags;
            zSky=battleCamera.backgroundColor;
            zFar=battleCamera.farClipPlane;
            zBackdrop=true;
            zTarget=target.transform;
            zHome=zTarget.localPosition;
            zDirection=zTarget.localRotation;
            zTargetScale=zTarget.localScale;
            Renderer[] Visible(GameObject go)=>go.GetComponentsInChildren<Renderer>(true).Where(r=>!r.forceRenderingOff).ToArray();
            zDefenders=Visible(target);
            zAttackers=Visible(gameObject);
        }

        void RestoreAttack()
        {
            RestoreTypeCut();
            if (typeCut==null && zTarget && defender==zTarget)
            {
                UseMoveClips(false);
                defender=null;
            }
            if (zBackdrop && battleCamera)
            {
                battleCamera.clearFlags=zClear;
                battleCamera.backgroundColor=zSky;
                battleCamera.farClipPlane=zFar;
                zBackdrop=false;
            }
            if (zTarget)
            {
                zTarget.SetLocalPositionAndRotation(zHome,zDirection);
                zTarget.localScale=zTargetScale;
                zTarget=null;
            }
            if (zDefenders!=null) foreach (var r in zDefenders) if (r) r.forceRenderingOff=false;
            if (zAttackers!=null) foreach (var r in zAttackers) if (r) r.forceRenderingOff=false;
            zDefenders=zAttackers=null;
        }

        void AttackPose(int tick)
        {
            bool show=false;
            float recoil=0;
            float size=1;
            foreach (var cue in zEvents)
            {
                if (cue.Start>tick || cue.Args[0]!=1) continue;
                if (moveAction!=null && cue.ReactionCrossed(zAttackPrevious,tick))
                {
                    // Necrozma has its own scripted motion. Only the target
                    // enters move playback for the impact in scene 1011.
                    defender=zTarget;
                    UseMoveClips(true);
                    PlayReaction(1);
                }
                if (cue.Code==10) show=cue.Args[1]!=0;
                if (cue.Code==5) size=cue.Number(1);
                if (cue.Code==26 && tick<cue.End)
                {
                    float phase=Mathf.InverseLerp(cue.Start,cue.End,tick);
                    recoil=Mathf.Lerp(cue.Number(1),cue.Number(2),phase)*Mathf.Sin(2*Mathf.PI*cue.Number(4)*phase);
                }
            }
            zAttackPrevious=tick;
            foreach (var r in zDefenders) if (r) r.forceRenderingOff=!show;
            foreach (var r in zAttackers) if (r) r.forceRenderingOff=show || tick>=666;
            if (show)
            {
                zTarget.SetPositionAndRotation(ZOrigin+trainer.Facing*Vector3.right*(recoil*.01f),trainer.Facing);
                zTarget.localScale=zTargetScale*size;
            }
            if (tick<100) return;
            SampleLocator(tick);
        }

        void SampleLocator(int tick)
        {
            var clip=tick<443 ? (5949,100) : tick<538 ? (5950,443) : tick<602 ? (5951,538) : (5952,602);
            var motion=zTracks[clip.Item1];
            int f=Math.Min(tick-clip.Item2,motion.Frames-1);
            Span<float> v=stackalloc float[4];
            foreach (var b in zLocator.Bones)
            {
                var node=zSockets[b.Name];
                if (b.Parent<0) { node.SetPositionAndRotation(ZOrigin,trainer.Facing); continue; }
                var t=b.Translation;
                var q=b.Rotation;
                var pos=new Vector3(-(float)t[0],(float)t[1],(float)t[2]);
                var rot=new Quaternion((float)q[0],-(float)q[1],-(float)q[2],(float)q[3]);
                if (motion.Bones.TryGetValue(b.Name,out var tracks))
                {
                    if (tracks[2]!=null) { tracks[2].Sample(f,v); pos=new Vector3(-v[0],v[1],v[2]); }
                    if (tracks[1]!=null) { tracks[1].Sample(f,v); rot=new Quaternion(v[0],-v[1],-v[2],v[3]); }
                }
                node.SetLocalPositionAndRotation(pos*.01f,rot);
            }
        }

        readonly Dictionary<UltraEffects.ZCue,Vector3> detached=new();

        static Vector3 ZVector(UltraEffects.ZCue key,int i) =>
            new Vector3(-key.Number(i),key.Number(i+1),key.Number(i+2));

        static Vector3 ZScale(UltraEffects.ZCue cue,int tick)
        {
            var size=cue.ScaleAt(tick);
            return new Vector3(size.x,size.y,size.z);
        }

        (Vector3 position,Vector3 scale,Quaternion rotation) AttackTransform(UltraEffects.ZCue cue,int tick)
        {
            Vector3 point=ZOrigin, offset=Vector3.zero;
            var rotation=trainer.Facing;
            foreach (var key in cue.Keys)
            {
                if (tick<key.Start) continue;
                float t=key.End==key.Start ? 1 : Mathf.InverseLerp(key.Start,key.End,tick);
                switch (key.Code)
                {
                    case 53: case 72:
                        offset=Vector3.Lerp(offset,ZVector(key,0),t);
                        break;
                    case 54: case 73:
                        var center=typeCut!=null ? TypeCutOrigin(key) : key.Args[1]==0 ? ZOrigin : key.Args[0]==0 ? zCenter : ZOrigin+Vector3.up*(key.Args[5]*.01f);
                        point=Vector3.Lerp(point,center+trainer.Facing*(ZVector(key,2)*.01f),t);
                        break;
                    case 61: case 80:
                        if (typeCut!=null && TypeLocator(key,tick,out var pose))
                        {
                            point=pose.MultiplyPoint3x4(ZVector(key,12));
                            rotation=pose.rotation*Quaternion.Euler(key.Number(15),-key.Number(16),-key.Number(17));
                        }
                        else if (key.Args[0]>=0 && zSockets.TryGetValue(key.Socket,out var socket))
                        {
                            point=socket.position+trainer.Facing*(ZVector(key,12)*.01f);
                            rotation=trainer.Facing*Quaternion.Euler(key.Number(15),-key.Number(16),-key.Number(17));
                        }
                        else if (key.Args[0]<0 && cue.Args[0]==3876 && zSockets.TryGetValue(key.Socket,out var anchor))
                        {
                            // The two incoming bursts detach as the ball rises.
                            // Sampling at the cut also handles skipped ticks.
                            if (!detached.TryGetValue(key,out point))
                            {
                                SampleLocator(key.Start);
                                point=anchor.position+trainer.Facing*(ZVector(key,12)*.01f);
                                detached.Add(key,point);
                                SampleLocator(tick);
                            }
                        }
                        break;
                    case 62: case 81:
                        if (typeCut!=null && key.Args[0]!=0)
                            point=TypeCutAnchor(key.Args[1],key.Args[2])+trainer.Facing*(ZVector(key,3)*.01f);
                        break;
                    case 63: case 82:
                        if (key.Args[0]!=0)
                        {
                            point=trainer.ZAnchor(key.Socket);
                            // Command 82 of scene 1010 supplies the socket
                            // offset after three flags. The trainer is posed
                            // on the imported USUM skeleton in centimetres.
                            if (typeCut==null && key.Code==82)
                                point+=trainer.Facing*(ZVector(key,13)*.01f);
                        }
                        else
                        {
                            if (!detached.TryGetValue(cue,out point))
                                detached[cue]=point=trainer.ZAnchor(key.Socket);
                        }
                        break;
                    case 58: case 76:
                        var goal=trainer.Facing*Quaternion.Euler(key.Number(0),-key.Number(1),-key.Number(2));
                        rotation=typeCut==null ? goal : Quaternion.Slerp(rotation,goal,t);
                        break;
                }
            }
            return (point+trainer.Facing*(offset*.01f),ZScale(cue,tick),rotation);
        }

        void AttackCamera(Camera camera,int tick)
        {
            UltraEffects.ZCue shot=null;
            Vector3 eye=Vector3.zero,look=Vector3.zero;
            float lens=0;
            foreach (var cue in zEvents)
            {
                if (cue.Start>tick) continue;
                if (cue.Code==42) shot=cue;
                if (cue.Code!=34) continue;
                var (move,lensWeight)=cue.CameraWeights(tick);
                var goal=ZVector(cue,2);
                var aim=ZVector(cue,5);
                // Args[1] names a battler point (0 origin, 2 a category point, 5/15 point types 6/5,
                // 7 the mean of type 2's two points, 16 the stage base). Its point types have no map onto our
                // models yet, so a non-zero point keeps the 1 m lift fitted to the reference (a fit, not source).
                if (cue.Args[1]!=0) aim.y+=100;
                eye=Vector3.LerpUnclamped(eye,goal,move);
                look=Vector3.LerpUnclamped(look,aim,move);
                if (cue.Number(8)>0) lens=Mathf.Lerp(lens,cue.Number(8),lensWeight);
            }
            if (lens>0)
            {
                camera.transform.SetPositionAndRotation(ZOrigin+trainer.Facing*(eye*.01f),
                    trainer.Facing*Quaternion.LookRotation(look-eye));
                camera.fieldOfView=lens;
            }
            else
            {
                var clip=zShots[shot.Args[1]];
                trainer.ZShot(camera,Math.Min(tick-shot.Start,clip[0].Length-1),clip);
            }
            ShakeZCamera(camera,tick);
        }

        void ShakeZCamera(Camera camera,int tick,List<UltraEffects.ZCue> cues=null)
        {
            var shake=UltraEffects.CameraShake(cues ?? zEvents,tick);
            camera.transform.position+=trainer.Facing*new Vector3(-shake.x,shake.y,shake.z)*.01f;
        }

        void AttackFade(int tick)
        {
            (float,float,float) color=default;
            float opacity=0;
            foreach (var cue in zEvents)
            {
                if (cue.Start>tick) continue;
                if (cue.Code==126)
                {
                    color=(cue.Number(1)/255f,cue.Number(2)/255f,cue.Number(3)/255f);
                    opacity=Mathf.InverseLerp(cue.Start,cue.End,tick);
                }
                if (cue.Code==125) opacity=1-Mathf.InverseLerp(cue.Start,cue.End,tick);
            }
            SetCutFade(color,opacity);
        }

        string zMoveName;
        UnityEngine.UI.Text zLabel;
        void MoveCaption(int tick)
        {
            // A cut draws its own move-name card (code 91, BindName), Light That Burns the Sky's too. Only an import made
            // before the cards (no znames.bin) leaves the placeholder, hidden there and replaced by the battle message table's name.
            if (typeCut!=null ? typeCutTitle==null || tick<typeCutTitle.Start || tick>=typeCutTitle.End :
                zCard || tick<26 || tick>=98)
            {
                if (zLabel) { Destroy(zLabel.transform.parent.gameObject); zLabel=null; }
                return;
            }
            if (!zLabel)
            {
                var canvas=new GameObject("Move name",typeof(Canvas)).GetComponent<Canvas>();
                canvas.transform.SetParent(stage.transform,false);
                canvas.renderMode=RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder=short.MaxValue-1;
                zLabel=new GameObject("Caption",typeof(UnityEngine.UI.Text)).GetComponent<UnityEngine.UI.Text>();
                zLabel.transform.SetParent(canvas.transform,false);
                zLabel.raycastTarget=false;
                zLabel.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                zLabel.fontStyle=FontStyle.BoldAndItalic;
                zLabel.alignment=TextAnchor.MiddleCenter;
                zLabel.color=new Color(1,.84f,.29f);
                zLabel.text=zMoveName;
                zLabel.resizeTextForBestFit=true;
                zLabel.resizeTextMaxSize=Mathf.RoundToInt(Screen.height*.094f);
                var outline=zLabel.gameObject.AddComponent<UnityEngine.UI.Outline>();
                outline.effectColor=new Color(.16f,.07f,.01f,1);
                outline.effectDistance=new Vector2(3,-3);
                var rect=zLabel.rectTransform;
                rect.anchorMin=new Vector2(.08f,.14f);
                rect.anchorMax=new Vector2(.92f,.43f);
                rect.offsetMin=rect.offsetMax=Vector2.zero;
            }
            if (typeCutTitle!=null)
            {
                // The localised slot rides the material's own alpha envelope.
                // Hold its last sample until the timeline deletes the card.
                int age=Math.Min(tick-typeCutTitle.Start,typeCutTitle.Length-1);
                var color=zLabel.color;
                color.a=Mathf.Clamp01(typeCutTitle.TitleOpacity(age,tick));
                zLabel.color=color;
                return;
            }
            float appear=Mathf.InverseLerp(26,34,tick);
            float exit=Mathf.InverseLerp(94,98,tick);
            zLabel.transform.localScale=new Vector3(appear+exit*9,1-exit,1);
        }

        bool zReturned;
        bool gestureAudio;
        CameraClearFlags zClear;
        Color zSky;
        float zFar;
        bool zBackdrop;
        void ZPose()
        {
            int tick=Mathf.FloorToInt(elapsed*30+.01f);
            int frame=legacyGestureMix ? UltraEffects.LegacyZFrame(tick) : UltraEffects.ZFrame(tick);
            if (typeCutAudio && !gestureAudio)
            {
                gestureAudio=true;
                typeCutAudio.Play();
                Debug.Log($"[Mega view] Z soundtrack {typeCutAudio.clip.length:0.00} s from tick {tick}");
            }
            if (frame>=UltraEffects.GestureFrames) { Debug.Log("[Mega view] Z-Move impact complete"); Finish(); return; }
            // Restore the field beneath the final white-out. Retain only the
            // overlay and command wait until the return fade has finished.
            if (frame>=1382 && !zReturned)
            {
                zReturned=true;
                RestoreTrainer();
                ReleaseCamera();
                EndGesture();
                stage.SetActive(false);
            }
            if (frame>=500) { AttackFade(frame-500); MoveCaption(frame-500); }
            if (zReturned) { elapsed+=Time.deltaTime; return; }
            if (!zActor || !zTarget) { Finish(); return; }
            trainer.Pose(Math.Min(239,frame));
            if (frame>=240 && !zHidden)
            {
                zHidden=true;
                foreach (var renderer in trainerActor.GetComponentsInChildren<Renderer>())
                    if (!renderer.forceRenderingOff)
                    {
                        hiddenTrainer.Add(renderer);
                        renderer.forceRenderingOff=true;
                    }
            }
            UltraEffects.ZCue action=null;
            if (frame>=500)
                foreach (var key in zEvents)
                    if (key.Code==15 && key.Start<=frame-500) action=key;
            zActor.StageZ(frame,ZOrigin,trainer.Facing,action,UltraEffects.GestureScale(gestureCues,frame));
            zCenter=zActor.EffectNode("Waist").position;
            if (frame>=600)
            {
                battleCamera.clearFlags=CameraClearFlags.SolidColor;
                battleCamera.backgroundColor=Color.black;
                battleCamera.farClipPlane=Mathf.Max(zFar,250);
            }
            AttackPose(frame-500);
            if (frame<240) wrist=trainer.StonePosition;
            if (frame<=148) waist=trainer.ZAnchor("Waist");
            reversion.Frame=frame;
            foreach (var item in water)
            {
                bool active=frame>=item.Start && frame<item.End;
                if (active && item.Attack!=null)
                    foreach (var key in item.Attack.Keys)
                        if (key.Code==79 && frame>=500+key.Start) active=key.Args[0]!=0;
                item.Node.gameObject.SetActive(active);
                if (!active) continue;
                int age=frame-item.Start;
                if (item.Attack!=null)
                {
                    var pose=AttackTransform(item.Attack,frame-500);
                    item.Node.SetPositionAndRotation(pose.position,pose.rotation);
                    item.Node.localScale=pose.scale*.01f;
                    float sample=0, rate=1;
                    int from=item.Start-500;
                    foreach (var key in item.Attack.Keys)
                        if (key.Code==90 && key.Start>=from && key.Start<=frame-500)
                        {
                            sample+=(key.Start-from)*rate;
                            rate=key.Number(0);
                            from=key.Start;
                        }
                    age=(int)(sample+(frame-500-from)*rate);
                    age=item.Loop ? age%item.Length : Mathf.Min(age,item.Length-1);
                    if (item.Visible!=null && (item.Visible[age>>3] & (1<<(age&7)))==0)
                    {
                        item.Node.gameObject.SetActive(false);
                        continue;
                    }
                    item.Pose(age,pose.scale.x*.01f);
                    item.SampledRotation=item.Node.rotation;
                    item.SampleMaterial(age);
                    continue;
                }
                if (gestureModels!=null)
                {
                    var pose=AttackTransform(gestureModels[item.Pack],frame);
                    item.Node.SetPositionAndRotation(pose.position,pose.rotation);
                    item.Node.localScale=pose.scale*.01f;
                    item.Pose(age,pose.scale.x*.01f);
                    item.SampleMaterial(age);
                    continue;
                }
                // Older installs have the individual banks but no trainer sequence.
                var origin=trainer.ZAnchor("Origin");
                var forward=trainer.Facing*Vector3.forward;
                item.Node.position=item.Pack switch {
                    5896=>zCenter,6606=>zCenter-Vector3.up,5894=>origin-forward*.2f,6603=>trainer.ZAnchor("Waist")+forward*.1f,_=>origin
                };
                item.Node.rotation=trainer.Facing;
                float size=item.Pack switch {
                    5896=>Mathf.Lerp(1,3,Mathf.InverseLerp(361,409,frame)),
                    6606=>Mathf.Lerp(2,5,Mathf.InverseLerp(185,213,frame)),_=>1};
                item.Node.localScale=Vector3.one*(size*.01f);
                item.Pose(age,size*.01f);
                item.SampleMaterial(age);
            }

            elapsed+=Time.deltaTime;
        }
        bool coiled;
        GameObject trainerActor;
        readonly List<Renderer> hiddenTrainer = new();
        bool OnField => sequence.FieldFrame > 0 && shotFrame >= sequence.FieldFrame;

        void RestoreHiddenRenderers()
        {
            foreach (var r in hiddenTrainer) if (r) r.forceRenderingOff=false;
            hiddenTrainer.Clear();
        }

        void RestoreTrainer()
        {
            RestoreHiddenRenderers();
            if (bondHidden.Count>0) BondVisibility(int.MaxValue);
            if (bondArena.Count>0) BondBackground(int.MaxValue);
            if (burstFade) { Destroy(burstFade.transform.parent.gameObject); burstFade=null; }
        }
        readonly List<Effect> gestureEffects = new();
        bool playing;
        // Playback starts once every bank is bound: the parsed banks (PcMovePlayback.ParseBanks) go then.
        public bool Playing { get => playing; private set { playing=value; if (value) parsedBanks=null; } }

        static string Resolve(string file) => PcMods.ModFilePath("Mega/Presentation/" + file);

        // Resolve the whole scene before suppressing normal battle presentation.
        // An older import can still use the regular view command.
        public static bool Begin(GameObject owner, int species, int form, bool brief, Action change, GameObject trainerModel)
        {
            PcMegaSequence playback = null;
            try
            {
                bool primal = species is 382 or 383;
                bool fullPrimal = primal && !brief;

                bool burst = species==800 && form==3;
                bool handheld = burst || species == 658 && form == 2;
                string handheldCut = burst ? "Mega/Weather/burst.bin" : "Mega/Weather/bond.bin";
                var timeline = handheld ? null : TrinityPresentation.Timeline(Resolve, species, form, brief);
                if (handheld ? PcMods.ModFilePath(burst ? handheldCut : "Mega/Weather/4329.bin") == null : timeline == null) return false;
                if (primal) brief = true;
                var skin = owner.GetComponentsInChildren<SkinnedMeshRenderer>()
                    .Where(r => r.enabled && !r.forceRenderingOff && r.sharedMesh)
                    .OrderByDescending(r => r.sharedMesh.vertexCount).FirstOrDefault();
                if (!skin) return false;
                if (!PcBattleFraming.Box(new[]{skin},out var bounds)) return false;
                // Use the standing height. Animated wings can extend well above
                // the body and spuriously select the largest camera track.
                // Lustre fit (T10): the diameter (1.25 x the standing height, 1-5 m) picks the shell and camera variant only
                // when the import has no size file; Z-A picks them by the Pokemon's own size category (AtkSizeS..LL, the
                // size-<species>-<form>.bin the import writes from its data).
                float height = Mathf.Min(bounds.size.y, 2 * Mathf.Abs(bounds.center.y - owner.transform.position.y));
                float diameter = Mathf.Clamp(height * 1.25f, 1f, 5f);
                playback = owner.AddComponent<PcMegaSequence>();
                playback.brief = brief;
                // The coiled base floats above the ground and stretches well
                // beyond the idle bounds during the upright appeal.
                // Lustre fit (T10): Rayquaza without a size file is taken as size LL (3); Z-A reads the category from its data.
                playback.coiled = species == 384;
                float originalSize=1,evolvedSize=1;
                int actorSize = playback.coiled ? 3 : -1;
                if (!handheld && Resolve(TrinityPresentation.SizeFile(species,form)) is string sizeFile)
                {
                    using var input = File.OpenRead(sizeFile);
                    int category = input.ReadByte();
                    if (input.Length is 1 or 9 && (uint)category <= 3) actorSize = category;
                    if (input.Length==9 && !brief && !primal)
                    {
                        using var reader=new BinaryReader(input);
                        float before=reader.ReadSingle(), after=reader.ReadSingle();
                        if (before>0 && before<10 && after>0 && after<10)
                            (originalSize,evolvedSize)=(before,after);
                    }
                }
                if (!handheld) playback.actorLighting=new TrinityPresentation.StageLighting(timeline.Events);
                playback.sequence = handheld ? null : new TrinityPresentation.Sequence(timeline, brief, diameter, actorSize, originalSize, evolvedSize);
                // Animated wings and tails can move the mesh bounds well behind
                // the body. Use the actor pivot for the horizontal center.
                playback.anchor = owner.transform.position;
                if (playback.ShortMega) playback.chargePivot = playback.EffectCenter();
                // 913 and 923 use the battler's centre (point 15), including
                // the brief versions. Resolve it before the model swap.
                var pivot = handheld || playback.sequence?.Boss == true || !brief ? playback.EffectCenter() : playback.chargePivot;
                // Native battle prefabs can put the whole body in front of
                // their root. Centre that displacement on the stage, retaining
                // the animated head and tail offsets about the effect pivot.
                if (!brief && !handheld && pivot && !owner.GetComponent<PcBattleModel>())
                    playback.donorOffset=Vector3.ProjectOnPlane(playback.anchor-pivot.position,Vector3.up)*playback.sequence.BaseScale;
                float centerHeight=pivot ? pivot.position.y : bounds.center.y;
                playback.anchor.y += (centerHeight-playback.anchor.y)*(playback.sequence?.BaseScale ?? 1)
                    + (playback.sequence?.StageHeight ?? 0);
                playback.center = playback.anchor;
                // Lustre fit (T10): the radius used by camera fitting and the Ultra Sun fallback (0.6 x the shell bank's size; 0.5 x the
                // diameter for Primal, 0.58 x it, at least 0.85, held in the hand). Z-A has no such radius: its timelines place
                // the camera and the banks by nodes and size category.
                playback.radius = handheld ? Mathf.Max(.85f,diameter*.58f) : primal ? diameter * .5f : playback.sequence.Effects.First(e => e.key is "charge_shell01" or "charge_short01").size * .6f;
                playback.impactTick = handheld ? 0 : primal ? playback.sequence.Reveal * 2 : 2 * playback.sequence.Effects.First(e => e.key is "charge_impact01" or "charge_short02").start;
                if (!handheld)
                {
                    playback.actorShake = ReadShake(timeline);
                    playback.releaseFit = playback.actorShake.Select(c => c.End)
                        .Where(end => end < playback.sequence.Duration).DefaultIfEmpty(playback.impactTick / 2).Max();
                }
                playback.battleCamera = Camera.allCameras.FirstOrDefault(c => c.name == "BattleCamera_Main");
                if (!playback.battleCamera) playback.battleCamera = Camera.main;
                playback.floor = owner.transform.position.y;
                playback.direction = Vector3.ProjectOnPlane(owner.transform.forward, Vector3.up).normalized;
                if (playback.direction.sqrMagnitude < .5f) playback.direction = Vector3.back;
                playback.effectLayer = skin.gameObject.layer;
                playback.stage = new GameObject("Transformation");
                playback.stage.SetActive(false);
                playback.stage.transform.position = playback.center;
                bool usumPrimal = fullPrimal && !playback.sequence.Boss && Resolve("particles.bundle") == null &&
                    PcMods.ModFilePath("Mega/Weather/"+UltraWeather.PrimalEmblems[species==382 ? 0 : 1]+".bin") != null;
                if (handheld)
                {
                    var scene=PcMods.ModFilePath(handheldCut);
                    if (scene!=null) playback.bondScene=new UltraEffects.BondScene(File.ReadAllBytes(scene),burst);
                    playback.LoadWater(skin.gameObject.layer);
                    playback.LoadReversion(species, skin.gameObject.layer);
                }
                // Ultra Sun's own Primal Reversion scene plays where the Z-A programs are not prepared (as before the
                // Z-A scene existed). Which scene Primal Reversion should use by default is an open decision (T12).
                else if (usumPrimal)
                {
                    playback.CreateFade(skin.gameObject.layer);
                    playback.LoadWater(skin.gameObject.layer,primalJewel:species);
                    playback.LoadReversion(species, skin.gameObject.layer);
                }
                // The shell and gesture banks bind over the frames before the scene's first one (Lustre: PcMovePlayback.BindSome;
                // the battle waits on Busy meanwhile), so no frame carries the whole load.
                else foreach (var track in playback.sequence.Effects)
                {
                    playback.deferBinds = true;
                    try
                    {
                        if (!playback.sequence.Placements.TryGetValue(track.key, out var placement))
                        {
                            playback.Load(track.key, track.start, track.stop, track.size, skin.gameObject.layer, fade: track.fade);
                            continue;
                        }
                        var mount = new GameObject(track.key).transform;
                        mount.SetParent(playback.stage.transform, false);
                        playback.mounts.Add((track.key, mount, placement));
                        playback.Bound(() => playback.Load(track.key, track.start, track.stop, track.size, skin.gameObject.layer, fade: track.fade),
                            (first, end) =>
                            {
                                for (int i = first; i < end; ++i) playback.effects[i].Renderer.transform.SetParent(mount, false);
                            });
                    }
                    finally { playback.deferBinds = false; }
                }
                if (!brief && !handheld && !usumPrimal && !playback.sequence.Boss &&
                    Resolve(TrinityPresentation.Finale.Name+".trtml") is string finish)
                    playback.LoadFinale(finish,skin.gameObject.layer);
                playback.sourcePrimal = primal && !usumPrimal;
                playback.frameField = playback.sourcePrimal && fullPrimal && !playback.sequence.Boss;
                bool gesture = !handheld && !brief && trainerModel && Resolve("hands.trskl") != null;
                if (gesture)
                {
                    playback.deferBinds = true;
                    try { playback.LoadGesture(skin.gameObject.layer); }
                    catch (Exception ex)
                    {
                        gesture = false;
                        playback.EndGesture();
                        Debug.LogWarning("[Mega view] Trainer gesture unavailable: " + ex.Message);
                    }
                    finally { playback.deferBinds = false; }
                }
                if (gesture)
                    // The trainer's rig takes the gesture's first pose: made last, the frame before the scene starts.
                    playback.pendingBanks.Enqueue(Step(() =>
                    {
                        try
                        {
                            playback.trainer = new PcMegaTrainer(trainerModel);
                            playback.trainer.Pose(0);
                            playback.trainerActor = trainerModel;
                            Debug.Log("[Mega view] Trainer gesture ready");
                        }
                        catch (Exception ex)
                        {
                            playback.EndGesture();
                            Debug.LogWarning("[Mega view] Trainer gesture unavailable: " + ex.Message);
                        }
                    }).GetEnumerator());
                if (brief && !primal && !handheld && trainerModel &&
                    Resolve(TrinityTrainer.ShortMotion) is string shortMotion &&
                    TrinityPresentation.ShortRing(Resolve, species, form) is { } cut && Resolve("ring_short03.ptcl")!=null)
                {
                    try
                    {
                        int start=TrinityPresentation.ShortRingFrame(cut.Events);
                        playback.fieldTrainer=new PcMegaTrainer(trainerModel,new TrinityMotion(File.ReadAllBytes(shortMotion)));
                        playback.Load("ring_short03",start,cut.Duration,1,skin.gameObject.layer,true);
                    }
                    catch (Exception ex)
                    {
                        playback.EndGesture();
                        Debug.LogWarning("[Mega view] Short trainer gesture unavailable: "+ex.Message);
                    }
                }
                playback.swap = change;
                // A bank that fails to bind ends the scene before it starts: the form still changes (as without a scene).
                playback.bindFailed = () =>
                {
                    var pending = playback.swap;
                    playback.swap = null;
                    pending?.Invoke();
                };
                playback.bindBudget = GimmickBindBudgetMs;
                playback.startAlone = true;
                playback.StartWhenBound("Mega Evolution", () => playback.StartMega(species, form, brief, handheld, primal, fullPrimal, burst));
                return true;
            }
            catch (Exception ex)
            {
                if (playback) Destroy(playback);
                Debug.LogError("[Mega view] " + ex.Message);
                return false;
            }
        }

        /// <summary>The Mega scene's start once its banks and the trainer's rig are made (Begin): the shell's conceal tick,
        /// bloom, the stage and the camera; Playing from here.</summary>
        void StartMega(int species, int form, bool brief, bool handheld, bool primal, bool fullPrimal, bool burst)
        {
            var playback = this;
            try
            {
                int shell = primal || handheld ? -1 : playback.effects
                    .Where(e => e.Attachment==(brief ? "charge_short01" : "charge_shell01") &&
                        e.Source.Name=="shell_base_base")
                    .Select(e => e.Start).DefaultIfEmpty(-1).Min();
                if (!handheld) playback.concealTick=TrinityTimeline.ConcealTick(playback.sequence.Hide,shell);
                playback.PrepareBloom();
                playback.Playing = true;
                if (Environment.GetEnvironmentVariable("LUSTRE_MEGA_TRACE")=="1")
                {
                    Debug.Log("[Particle shader] "+string.Join(",",playback.effects.Where(e=>e.Program!=null).Select(e=>e.Source.Name)));
                    if (playback.gestureEffects.Count>0)
                        Debug.Log("[Gesture shader] "+string.Join(",",playback.gestureEffects.Where(e=>e.Program!=null).Select(e=>e.Attachment+"/"+e.Source.Name)));
                }
                playback.stage.SetActive(true);
                playback.RegisterCamera();
                if (handheld)
                {
                    Debug.Log($"[Mega view] {(burst ? "Ultra Burst" : "Battle Bond")} {(brief ? "Short" : "Full")} {species}/{form}");
                    return;
                }
                Debug.Log($"[Mega view] {(brief && !fullPrimal ? "Short" : "Full")} {species}/{form} " +
                    $"hide={playback.sequence.Hide} reveal={playback.sequence.Reveal} effects={playback.effects.Count}");
            }
            catch (Exception ex)
            {
                // (as a failed preparation: the form changes without the scene)
                Debug.LogError("[Mega view] " + ex.Message);
                bindFailed?.Invoke();
                Destroy(this);
            }
        }

        T Own<T>(T value) where T : Object { owned.Add(value); return value; }

        TrinityTimeline.Cue[] gestureRims;
        TrinityTimeline.Cue gestureFade;

        void LoadGesture(int layer)
        {
            string timeline = Resolve("m_shinka_pc.trtml");
            if (timeline == null) return;
            var timelineData = new TrinityTimeline(File.ReadAllBytes(timeline));
            var events = timelineData.Events;
            gestureLighting=new TrinityPresentation.StageLighting(events);
            ReadTrainerShots(timelineData);
            gestureFade=events.FirstOrDefault(e=>e.Command=="Fade/SetFadeOut");
            gestureRims=events.Where(e=>e.Target=="ATK" && e.Command=="BlendColor/Rim").ToArray();
            foreach (var cue in events.Where(c => c.Command == "Particle/Emit"))
            {
                if (!cue.Target.StartsWith(TrinityPresentation.Common, StringComparison.Ordinal)) continue;
                var key = cue.Target.Substring(TrinityPresentation.Common.Length);
                if (key is not ("ring01" or "ring02" or "ring02p" or "ring03" or "charge_ground01")) continue;
                var stop = events.First(c => c.Track == cue.Track && c.Command == "Particle/Stop");
                float size = 1;
                Quaternion orientation=Quaternion.identity;
                foreach (var track in events.Where(c=>c.Track==cue.Track))
                {
                    if (track.Command=="GameObject/SetRotation")
                    {
                        var degrees=track.Vector("Rotation");
                        orientation=Quaternion.Euler(degrees.x,-degrees.y,-degrees.z);
                    }
                    if (track.Command=="GameObject/SetScale") size*=track.Scalar("Scale");
                    if (track.Command=="gfa/AdjustScale/AdjustScaleTarget" && track.Name("Target")=="ATK")
                        size*=TrinityTimeline.TargetScale(sequence.SizeClass);
                }
                int first=gestureEffects.Count;
                void Orient()
                {
                    for (int i=first;i<gestureEffects.Count;i++)
                    {
                        var fx=gestureEffects[i];
                        fx.Renderer.transform.localRotation=orientation*fx.Renderer.transform.localRotation;
                    }
                }
                if (!deferBinds)
                {
                    Load(key, cue.Start-gestureStart, stop.Start-gestureStart, size, layer, true, stop.Flag("Fade"));
                    Orient();
                    continue;
                }
                // (deferred: the range is taken when its banks bind)
                pendingBanks.Enqueue(Step(()=>first=gestureEffects.Count).GetEnumerator());
                Load(key, cue.Start-gestureStart, stop.Start-gestureStart, size, layer, true, stop.Flag("Fade"));
                pendingBanks.Enqueue(Step(Orient).GetEnumerator());
            }
        }

        // The timeline's screen fades (Fade/SetFadeOut, FadeInCurrentType).
        void CreateFade(int layer)
        {
            if (flash) return;
            var shader = Shader.Find("UI/Default");
            if (!shader) throw new InvalidDataException("Missing screen fade shader");
            var quad = Own(new Mesh
            {
                vertices = new[] { new Vector3(-.5f,-.5f), new Vector3(-.5f,.5f), new Vector3(.5f,.5f), new Vector3(.5f,-.5f) },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            });
            var light = new GameObject("Reveal", typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
            light.transform.SetParent(stage.transform, false);
            light.GetComponent<MeshFilter>().sharedMesh = quad;
            flash = light.GetComponent<MeshRenderer>();
            flash.sharedMaterial = Own(new Material(shader) { renderQueue = 3199 });
            flash.enabled = false;
        }

        void Load(string key, int start, int stop, float size, int layer, bool gesture = false, bool fade = false,
            List<Effect> into = null)
        {
            // (deferred while a Mega scene starts: its banks bind over the frames before its first one, PcMovePlayback.BindSome)
            if (deferBinds) { pendingBanks.Enqueue(LoadSteps(key,start,stop,size,layer,gesture,fade,into).GetEnumerator()); return; }
            foreach (int _ in LoadSteps(key,start,stop,size,layer,gesture,fade,into)) { }
        }

        /// <summary>Load as binding steps: one after each emitter's particle batch and after each step of its binding
        /// (BindMeshSteps), so no step carries a whole bank.</summary>
        IEnumerable<int> LoadSteps(string key, int start, int stop, float size, int layer, bool gesture, bool fade, List<Effect> into)
        {
            string file=Resolve(key + ".ptcl");
            if (binding)
            {
                string parse=PcPrewarm.Bank(file);
                while (PcPrewarm.Pending(parse)) yield return ParseWait;
            }
            var (bank,shapes,programs,textures)=TakeBank(file);
            // Every Mega bank is drawn with its converted programs. Without them there is nothing to draw.
            if (!particleShaders)
            {
                string path=Resolve("particles.bundle") ??
                    throw new InvalidDataException("Missing the converted Mega programs (Mega/Presentation/particles.bundle)");
                particleShaders=PcSharedBundle.Acquire(path);
            }
            var rawImages=new Dictionary<(ulong,int,int,bool),Texture2D>();
            CreateFade(layer);
            int ticks = TrinityTimeline.ParticleTicks(key);
            var streams=new HashSet<int>();
            foreach (var source in bank.Emitters)
            {
                int birth = checked(start * ticks + source.Start);
                int emissionEnd = checked(stop * ticks);
                if (birth >= emissionEnd) continue;
                int lifetimeEnd = fade && !source.InfiniteLife ? checked(emissionEnd + source.Life) : emissionEnd;
                if (TrinityParticles.MegaDrawMismatch(source,programs,shapes.Keys) is string why)
                    throw new InvalidDataException(key+" "+source.Name+": "+why);
                var program=programs[source.ShaderIndex];
                if (program.fragment.Samplers.ContainsValue(3) && !RequestSceneTextures())
                    throw new InvalidDataException("Missing scene color for "+key+" "+source.Name);
                if (program.fragment.Samplers.ContainsValue(4)) RequestSceneTextures();
                IEnumerable<int> Bind(TrinityParticles.Emitter emitter,TrinityParticles.Shape shape,ParticleBatch stream)
                {
                    var compiled=particleShaders.LoadAsset<Shader>(emitter.ShaderName(key));
                    if (!compiled && emitter.ShaderVariant!=0) compiled=particleShaders.LoadAsset<Shader>(key+"_"+emitter.ShaderIndex);
                    if (!compiled || !compiled.isSupported) throw new InvalidDataException("Invalid shader for "+emitter.Name);
                    yield return 0;
                    var go=new GameObject(emitter.Name,typeof(MeshFilter),typeof(MeshRenderer)) { layer=layer };
                    go.transform.SetParent(stage.transform,false);
                    var draw=go.GetComponent<MeshRenderer>();
                    draw.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    draw.receiveShadows=false;
                    draw.enabled=false;
                    var fx=new Effect { Attachment=key, Source=emitter, Renderer=draw, Size=size,
                        Start=birth, EmissionEnd=emissionEnd, Stop=lifetimeEnd };
                    foreach (int _ in BindMeshSteps(fx,compiled,shape,programs[emitter.ShaderIndex],textures,bank,rawImages,stream))
                        yield return 0;
                    (into ?? (gesture ? gestureEffects : effects)).Add(fx);
                }
                // Even a single shell mesh reads random axes, initial
                // velocity and scale from its particle at birth.
                streams.Add(TrinityParticles.InstanceSeed(unchecked((int)source.Texture(0)),0));
                var stream=new ParticleBatch(bank,source,1,emissionEnd-birth);
                yield return 0;
                foreach (int _ in Bind(source,shapes.TryGetValue(source.Mesh,out var shape) ? shape : null,stream)) yield return 0;
                foreach (var child in source.Children)
                {
                    var trail=new ParticleBatch(stream,source,child,1,bank,TrinityParticles.UniqueStream(streams,child.Texture(0),0),fieldSize:size);
                    if (trail.Seeds.Length==0) continue;
                    yield return 0;
                    foreach (int _ in Bind(child,null,trail)) yield return 0;
                }
            }
        }

        Vector3 savedPosition, savedScale;
        bool scaled;
        readonly List<(Renderer renderer, MaterialPropertyBlock original, MaterialPropertyBlock active)> rims=new();

        void RestoreActor()
        {
            if (scaled)
            {
                transform.localScale=savedScale;
                transform.position=savedPosition;
                scaled=false;
            }
            RestoreRims();
        }

        Material characterRim;
        Vector3 fieldRim;
        readonly List<SkinnedMeshRenderer> edgeSkins=new();

        bool DrawRim(Color color,float power,float intensity,float alpha,float progress)
        {
            if (!characterRim)
            {
                if (!particleShaders || Resolve("rim.bin") is not string path) return false;
                var shader=particleShaders.LoadAsset<Shader>("rim");
                if (!shader || !shader.isSupported) return false;
                using var input=new BinaryReader(File.OpenRead(path));
                // rim.bin is master.trlgt rim_6 (Power, Decay, RimOffset); fieldRim holds Z-A's light-pass record made
                // from it (TrinityPresentation.RimShape): (power, Decay = the underside fade, 1/(1-RimOffset) = the scale
                // on 1-N.V). The rim shader takes the scale in _EdgeShape.y and the fade in .z.
                var shape=TrinityPresentation.RimShape(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                fieldRim=new Vector3(shape.power,shape.scale,shape.decay);
                characterRim=Own(new Material(shader){renderQueue=3001});
            }
            var transition=TrinityPresentation.RimTransition(fieldRim.x,power,alpha,progress);
            characterRim.SetVector("_EdgeColor",new Vector4(color.r,color.g,color.b,transition.opacity));
            characterRim.SetVector("_EdgeShape",new Vector4(transition.power,fieldRim.y,fieldRim.z,intensity*progress));
            if (edgeSkins.Count==0) AttachRim(transform,characterRim);
            return true;
        }

        void AttachRim(Transform subject,Material material,PcBattleModel actor=null)
        {
            foreach (var skin in subject.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || skin.forceRenderingOff || !skin.sharedMesh) continue;
                if (actor && (skin!=actor.ActiveSkin || actor.MoveRimParts.Count==0)) continue;
                var go=Own(new GameObject("Transformation rim"));
                go.layer=skin.gameObject.layer;
                go.transform.SetParent(skin.transform,false);
                var edge=go.AddComponent<SkinnedMeshRenderer>();
                edge.rootBone=skin.rootBone;
                edge.bones=skin.bones;
                edge.sharedMesh=actor ? MoveRimMesh(actor,skin.sharedMesh) : skin.sharedMesh;
                edge.localBounds=skin.localBounds;
                edge.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                edge.receiveShadows=false;
                edge.sharedMaterials=Enumerable.Repeat(material,edge.sharedMesh.subMeshCount).ToArray();
                edgeSkins.Add(edge);
            }
        }

        void RestoreRims()
        {
            foreach (var edge in edgeSkins)
                if (edge)
                {
                    // Release the borrowed mesh before the next rig is selected.
                    edge.enabled=false;
                    edge.sharedMesh=null;
                }
            edgeSkins.Clear();
            foreach (var item in rims)
                if (item.renderer) item.renderer.SetPropertyBlock(item.original.isEmpty ? null : item.original);
            rims.Clear();
        }

        void ActorTracks(float frame)
        {
            if (hidden.Count!=0) return;
            // Unique scale changes the actor at its root. Only the animated
            // shrink track pivots about eff_center01.
            float shrink=swap!=null ? sequence.Actor.Scale(frame) : 1;
            var (scale,height)=TrinityTimeline.StagePose(swap!=null ? sequence.BaseScale : sequence.RevealScale,
                shrink,sequence.StageHeight,anchor.y-floor);
            if (swap == null)
                foreach (var move in sequence.RevealMoves)
                    height += move.y * TrinityTimeline.Ease(move.ease, move.start, move.end, frame);
            var correction=swap!=null ? donorOffset*shrink : Vector3.zero;
            if (!OnField && (correction!=Vector3.zero || scale!=1 || height!=0 || (swap==null && sequence.RevealMoves.Length>0)))
            {
                if (!scaled)
                {
                    savedScale=transform.localScale;
                    savedPosition=transform.position;
                    scaled=true;
                }
                transform.localScale=savedScale*scale;
                transform.position=savedPosition+Vector3.up*height+correction;
            }
            else if (scaled) RestoreActor();
            BlendTracks(sequence.Blends,frame);
        }

        void BlendTracks(TrinityTimeline.Cue[] tracks,float frame)
        {
            bool rim=false;
            foreach (var key in tracks)
            {
                if (sequence.Boss && (key.Target=="DEF")!=(swap!=null)) continue;
                if (frame<key.Start || frame>=key.End || (!brief && (key.Target=="ATK")!=(swap!=null))) continue;
                if (key.Command=="BlendColor/ObjectBlendColor")
                {
                    GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled)?.RevealLight(BlendValue(key,"Alpha",frame));
                    continue;
                }
                rim=true;
                DrawBlendRim(key,frame);
            }
            if (!rim && (rims.Count!=0 || edgeSkins.Count!=0)) RestoreRims();
        }

        // RimBlend holds its color and shape and fades in its opacity; Rim and ObjectBlendColor ramp from Begin to End.
        static float BlendValue(TrinityTimeline.Cue key,string name,float frame)
        {
            if (key.Command=="BlendColor/RimBlend") return key.Scalar(name);
            float t=TrinityTimeline.Ease(key.OptionalEase,key.Start,key.End,frame);
            return Mathf.Lerp(key.Scalar("Begin"+name),key.Scalar("End"+name),t);
        }

        static Color BlendColor(TrinityTimeline.Cue key,float frame)
        {
            Color Tint(string name)
            {
                var v=key.Vector(name);
                return new Color(v.x,v.y,v.z);
            }
            if (key.Command=="BlendColor/RimBlend") return Tint("Color");
            return Color.Lerp(Tint("BeginColor"),Tint("EndColor"),TrinityTimeline.Ease(key.OptionalEase,key.Start,key.End,frame));
        }

        void DrawBlendRim(TrinityTimeline.Cue key,float frame)
        {
            bool fade=key.Command=="BlendColor/RimBlend";
            float t=TrinityTimeline.Ease(key.OptionalEase,key.Start,key.End,frame);
            float alpha=BlendValue(key,"Alpha",frame);
            var color=BlendColor(key,frame);
            float power=BlendValue(key,"RimPower",frame), intensity=BlendValue(key,"Intensity",frame);
            if (DrawRim(color,power,intensity,alpha,fade ? t : 1)) return;
            // Older imports have only the native material controls.
            if (rims.Count==0)
                foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!skin.enabled) continue;
                    var original=new MaterialPropertyBlock();
                    skin.GetPropertyBlock(original);
                    rims.Add((skin,original,new MaterialPropertyBlock()));
                }
            foreach (var item in rims)
            {
                if (!item.renderer) continue;
                var block=item.active;
                item.renderer.GetPropertyBlock(block);
                block.SetColor("_RimColor",color);
                block.SetColor("_RimColorShadow",color);
                block.SetFloat("_RimColorValue",alpha*(fade ? t : 1));
                block.SetFloat("_RimStrength",intensity);
                block.SetFloat("_RimPower",power);
                block.SetFloat("_RimMaskEnable",0);
                item.renderer.SetPropertyBlock(block);
            }
        }

        // Z-A's field-side finish (m_shinka_fin) after the Full scene, on the battle camera. The form has already
        // changed in the scene, so its ChangeForm key has nothing left to do.
        TrinityPresentation.Finale finale;
        readonly List<Effect> finaleEffects=new();
        readonly Dictionary<string,Vector3> finaleOrigins=new();
        float finaleTime=-1;
        Vector3 finalePivot;

        void LoadFinale(string path,int layer)
        {
            try
            {
                var cut=new TrinityPresentation.Finale(new TrinityTimeline(File.ReadAllBytes(path)),sequence.SizeClass);
                foreach (var track in cut.Effects)
                    Load(track.key,track.start,track.stop,track.size,layer,fade:track.fade,into:finaleEffects);
                finale=cut;
            }
            catch (Exception ex)
            {
                foreach (var fx in finaleEffects) if (fx.Renderer) Destroy(fx.Renderer.gameObject);
                finaleEffects.Clear();
                Debug.LogWarning("[Mega view] Field finish unavailable: "+ex.Message);
            }
        }

        bool StartFinale()
        {
            if (finale==null || finaleTime>=0) return false;
            // Close the scene as Finish does, but keep the stage for the finish banks.
            RestoreActor();
            ShowActor();
            RestoreTrainer();
            RestorePost();
            ReleaseCamera();
            EndGesture();
            if (swap!=null) ApplyChange();
            foreach (var fx in effects.Concat(gestureEffects)) fx.Renderer.enabled=false;
            if (flash) flash.enabled=false;
            finaleTime=0;
            Debug.Log($"[Mega view] Field finish effects={finaleEffects.Count} hide={finale.HideStart}-{finale.HideEnd}");
            return true;
        }

        void DrawFinale()
        {
            float frame=finaleTime*30;
            finaleTime+=Time.deltaTime;
            if (frame>=finale.Duration) { Finish(); return; }
            int tick=(int)(frame*2);
            var pivot=EffectCenter();
            // The shrink pivots about eff_center01, sampled before the first scale key.
            float shrink=finale.Actor.Scale(frame);
            if (shrink!=1)
            {
                if (!scaled)
                {
                    savedScale=transform.localScale;
                    savedPosition=transform.position;
                    finalePivot=pivot ? pivot.position : savedPosition;
                    scaled=true;
                }
                transform.localScale=savedScale*shrink;
                transform.position=finalePivot+(savedPosition-finalePivot)*shrink;
            }
            else if (scaled)
            {
                transform.localScale=savedScale;
                transform.position=savedPosition;
                scaled=false;
            }
            if (finale.Hidden(frame))
            {
                if (hidden.Count==0)
                    foreach (var renderer in GetComponentsInChildren<Renderer>())
                        if (renderer.enabled && !renderer.forceRenderingOff)
                        {
                            hidden.Add(renderer);
                            renderer.forceRenderingOff=true;
                        }
            }
            else if (hidden.Count!=0) ShowActor();
            var tint=finale.Active(false,frame);
            if (tint.Command!=null)
            {
                var color=BlendColor(tint,frame);
                color.a=BlendValue(tint,"Alpha",frame);
                if (color.a>0) GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled)?.MoveColor(color);
            }
            var rim=finale.Active(true,frame);
            if (rim.Command!=null) DrawBlendRim(rim,frame);
            else if (rims.Count!=0 || edgeSkins.Count!=0) RestoreRims();
            foreach (var fx in finaleEffects)
            {
                if (finale.Follows(fx.Attachment,frame) || !finaleOrigins.ContainsKey(fx.Attachment))
                    finaleOrigins[fx.Attachment]=pivot ? pivot.position : transform.position;
                Draw(fx,tick,finaleOrigins[fx.Attachment]-stage.transform.position);
            }
        }

        void ApplyChange()
        {
            RestoreActor();
            var change = swap;
            swap = null;
            ShowActor();
            change?.Invoke();
            if (!brief && reversion?.Bond != true) GetComponents<PcBattleModel>().FirstOrDefault(view => view.enabled)?.PlayAppeal();
        }

        void EndGesture()
        {
            RestoreAttack();
            if (zNative)
            {
                zNative.EndSignature();
                if (temporaryNative) Destroy(zNative);
                zNative=null;
            }
            if (zActor) zActor.EndZ();
            zActor=null;
            fieldTrainer?.Dispose();
            fieldTrainer=null;
            trainer?.Dispose();
            trainer = null;
            foreach (var fx in gestureEffects) fx.Renderer.enabled = false;
        }

        float gestureFrame;

        bool Gesture()
        {
            if (trainer == null) return false;
            gestureFrame = gestureTime * 30;
            int frame = (int)gestureFrame;
            if (frame >= gestureDuration)
            {
                EndGesture();
                if (trainerActor)
                    foreach (var renderer in trainerActor.GetComponentsInChildren<Renderer>())
                        if (renderer.enabled && !renderer.forceRenderingOff)
                        {
                            hiddenTrainer.Add(renderer);
                            renderer.forceRenderingOff = true;
                        }
                return false;
            }
            trainer.Pose(Math.Min(frame, trainer.Frames - 1));
            float timelineFrame=gestureFrame+gestureStart;
            if (gestureRims!=null) BlendTracks(gestureRims,timelineFrame);
            gestureTime += Time.deltaTime;
            if (gestureFrame + gestureStart >= fieldShot.start)
            {
                trainer.Stage(GroundOrigin + LocalOffset(trainerOffset));
            }
            var eye = TrainerEye(out _, out _);
            foreach (var fx in gestureEffects)
            {
                // Lustre fit (T10): 1.5 cm above the floor keeps the floor charge off the arena's own surface.
                var origin = fx.Attachment == "charge_ground01"
                    ? new Vector3(anchor.x, floor + .015f, anchor.z)
                    : trainer.StonePosition;
                Draw(fx, (int)(gestureFrame * TrinityTimeline.ParticleTicks(fx.Attachment)), origin - stage.transform.position);
            }
            float light=gestureFade.End>gestureFade.Start
                ? Mathf.InverseLerp(gestureFade.Start,gestureFade.End,timelineFrame)*gestureFade.Scalar("Alpha") : 0;
            flash.enabled = light > 0;
            if (flash.enabled)
            {
                var view = Quaternion.LookRotation(eye - center);
                flash.transform.SetPositionAndRotation(Vector3.Lerp(center, eye, .8f), view);
                flash.transform.localScale = Vector3.one * Vector3.Distance(center, eye);
                flash.sharedMaterial.color = new Color(1, 1, 1, light);
            }
            return true;
        }

        readonly List<(string key, Transform mount, TrinityTimeline.Placement placement)> mounts = new();
        float shotFrame;

        void LateUpdate()
        {
            // A move whose banks are still binding holds before its first frame (PcMovePlayback.BindSome).
            if (binding) { BindSome(); return; }
            if (!Playing) return;
            try { LateDraw(); }
            finally { DrawInstanced(); }
        }

        void LateDraw()
        {
            try
            {
                if (moveTrack!=null) { AdvanceMove(); return; }
                if (zGesture) { if (typeCut!=null) TypeCutPose(); else ZPose(); return; }
                if (reversion?.Bond == true) { DrawBond(); return; }
                if (Gesture()) return;
                if (finaleTime>=0) { DrawFinale(); return; }
                // Keep the camera clock continuous. Only particle births and
                // visibility changes belong on integer effect ticks.
                float sceneFrame = sequence.Start + elapsed * 30;
                int tick = (int)(sceneFrame * 2);
                elapsed += Time.deltaTime;
                if (reversion != null) tick = ReversionTick(tick);
                bool stagedSwap = sourcePrimal || ShortMega;
                if (swap != null && tick >= 2 * (stagedSwap ? sequence.Exchange : sequence.Reveal))
                {
                    outgoingView=GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
                    var outgoingPivot=EffectCenter();
                    outgoingCenter=outgoingPivot ? outgoingPivot.position : anchor;
                    ApplyChange();
                    appealPending = stagedSwap;
                }
                if (appealPending && tick >= 2 * sequence.Reveal)
                {
                    if (!ShortMega) ShowActor();
                    GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled)?.PlayAppeal(false,sequence.AppealSpeed,sequence.Reveal);
                    appealPending = false;
                }
                if (tick >= 2 * sequence.Duration)
                {
                    if (StartFinale()) DrawFinale();
                    else Finish();
                    return;
                }
                // Start the reveal motion on its cue, but keep the incoming
                // pose behind the closed shell until the burst actually emits.
                bool sealedCharge = ShortMega && tick < impactTick;
                if (ShortMega && !sealedCharge && !appealPending && swap == null) ShowActor();
                if ((swap != null || appealPending || sealedCharge) && tick >= concealTick &&
                    (hidden.Count == 0 || (sealedCharge && swap == null)))
                {
                    foreach (var renderer in GetComponentsInChildren<Renderer>())
                        if (renderer.enabled && !renderer.forceRenderingOff)
                        {
                            hidden.Add(renderer);
                            renderer.forceRenderingOff = true;
                        }
                }
                shotFrame = reversion != null ? tick * .5f : sceneFrame;
                if (OnField) RestoreTrainer();
                ActorTracks(shotFrame);
                PlaceEffects(shotFrame);
                // SetTranslation samples a world point. Only the short shell
                // follows the animated joint, and only until AttachTransform ends.
                if (ShortMega && shotFrame < sequence.ChargeDetach && chargePivot) anchor = chargePivot.position;
                center = anchor;
                if (reversion != null)
                {
                    // Preserve the separate Ultra Sun fallback's fitted sprite pivot.
                    float open = Mathf.SmoothStep(0, 1, tick / (float)Math.Max(1, sequence.Hide));
                    float settle = Mathf.SmoothStep(1, 0, (tick - impactTick) / (brief ? 18f : 48f));
                    center.y += Mathf.Max(0, floor + radius - anchor.y) * open * settle;
                }
                stage.transform.position = center;
                foreach (var (key, mount, placement) in mounts)
                {
                    if (placement.Grounded) mount.position=GroundOrigin+LocalOffset(placement.Offset);
                    else
                    {
                        // The Primal shell and impact have separate SetTranslation
                        // commands, even when both name the same actor and joint.
                        if (!effectOrigins.TryGetValue(key,out var point))
                        {
                            point=anchor;
                            if (shotFrame>=placement.TranslationFrame && TryEffectPoint(placement.TranslationTarget,
                                placement.TranslationNode,placement.TranslationFrame,out point))
                                effectOrigins[key]=point;
                        }
                        mount.position=point+LocalOffset(placement.Offset);
                    }
                    if (placement.FaceActor) mount.rotation=Quaternion.LookRotation(direction);
                    mount.localScale = Vector3.one * placement.Scale(shotFrame);
                }
                Vector3 eye = reversion != null ? PrimalEye(out _, out _) : !OnField && sequence.Shots.Count > 0 ? CameraPosition(shotFrame, out _, out _) :
                    battleCamera ? battleCamera.transform.position : center + direction;
                Quaternion view = Quaternion.LookRotation(eye - center);
                // The imported impact bank supplies the break flash. Only the
                // timeline's screen fades use the overlay.
                float light = 0;
                var entry=sequence.EntryFade;
                if (gestureTime>0 && entry.End>entry.Start && shotFrame<entry.End)
                    light=1-Mathf.InverseLerp(entry.Start,entry.End,shotFrame);
                if (sequence.FadeWhite > sequence.FadeStart && shotFrame >= sequence.FadeStart)
                    light = Mathf.InverseLerp(sequence.FadeStart, sequence.FadeWhite, shotFrame)
                        * (1 - Mathf.InverseLerp(sequence.FadeReturn, sequence.Duration, shotFrame));
                flash.enabled = (!sourcePrimal || sequence.Boss && shotFrame>=sequence.FadeStart) && light > 0;
                if (flash.enabled)
                {
                    var t = flash.transform;
                    // Lustre fit (T10): a quad 68% of the way to the eye, 3 x the distance wide, carries the timeline's screen
                    // fade (Title/UI fades in Z-A draw on the screen itself).
                    t.SetPositionAndRotation(Vector3.Lerp(center, eye, .68f), view);
                    t.localScale = Vector3.one * Vector3.Distance(center, eye) * 3;
                    flash.sharedMaterial.color = new Color(1, 1, 1, light);
                }
                foreach (var effect in effects)
                {
                    // A Primal bank already inherits the sampled origin from its mount.
                    Vector3 offset = !sourcePrimal && effectOrigins.TryGetValue(effect.Attachment,out var origin)
                        ? origin-center : Vector3.zero;
                    if (effect.Attachment == "mark01" && sequence.Shots.Count > 0)
                    {
                        // The mark is anchored to the origin, independently
                        // of the shell's center and the active appeal pose.
                        offset = Vector3.up * (floor + sequence.MarkHeight - center.y);
                    }
                    Draw(effect, tick, offset);
                }
                // Short plays the bracelet and the shell concurrently on the
                // normal battle camera. Moving the stage must not move the hand.
                if (fieldTrainer!=null)
                {
                    fieldTrainer.Pose(tick/2);
                    var stone=fieldTrainer.StonePosition;
                    foreach (var fx in gestureEffects)
                        Draw(fx,tick,stone-stage.transform.position);
                }
                if (reversion != null)
                {
                    DrawPrimalJewel(view);
                    DrawReversion(view);
                }
                UpdatePost();
            }
            catch (Exception ex)
            {
                Debug.LogError("[Mega view] " + ex);
                Finish();
            }
        }

        // Instanced particle streams (PcMegaMaterials.Bind): each frame after the effects' draws, every one whose
        // renderer shows (Draw enables it while the stream has particles) draws its mesh once per particle slot.
        readonly List<Effect> instancedEffects = new();

        void DrawInstanced()
        {
            foreach (var fx in instancedEffects)
            {
                var r = fx.Renderer;
                if (!r || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy || fx.Program is not { Instances: > 0 } program ||
                    !program.Geometry) continue;
                var mesh = program.Geometry;
                var m = r.localToWorldMatrix;
                var local = mesh.bounds;
                var extents = new Vector3(
                    Mathf.Abs(m.m00) * local.extents.x + Mathf.Abs(m.m01) * local.extents.y + Mathf.Abs(m.m02) * local.extents.z,
                    Mathf.Abs(m.m10) * local.extents.x + Mathf.Abs(m.m11) * local.extents.y + Mathf.Abs(m.m12) * local.extents.z,
                    Mathf.Abs(m.m20) * local.extents.x + Mathf.Abs(m.m21) * local.extents.y + Mathf.Abs(m.m22) * local.extents.z);
                var draw = new RenderParams(r.sharedMaterial)
                {
                    layer = r.gameObject.layer,
                    renderingLayerMask = r.renderingLayerMask,
                    rendererPriority = r.rendererPriority,
                    worldBounds = new Bounds(m.MultiplyPoint3x4(local.center), 2 * extents),
                    shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                    receiveShadows = false,
                    motionVectorMode = MotionVectorGenerationMode.ForceNoMotion,
                    lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off,
                    reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off,
                };
                Graphics.RenderMeshPrimitives(draw, mesh, 0, program.Instances);
            }
        }

        static void Draw(Effect fx, int tick, Vector3 offset = default)
        {
            int age = tick - fx.Start;
            bool active = age >= 0 && (fx.Source.InfiniteLife || age < fx.Program.Lifetime) && tick < fx.Stop && !fx.Program.FadedOut(age, fx.Source);
            // Never expose an empty dynamic mesh or stale buffers if
            // preparing this frame fails.
            if (!active) { fx.Renderer.enabled=false; return; }
            var node = fx.Renderer.transform;
            var translation = fx.Source.Translation;
            node.localPosition = offset + new Vector3(-translation.x, translation.y, translation.z) * fx.Size;
            fx.Program.Sample(node,age,fx.Size,fx.Source);
            fx.Renderer.enabled=fx.Program.Geometry.vertexCount!=0;
        }

        void Finish()
        {
            ReleaseMoveColour();
            Playing = false;
            RestoreActor();
            ShowActor();
            RestoreTrainer();
            RestorePost();
            ReleaseCamera();
            EndGesture();
            if (stage) stage.SetActive(false);
            try { if (swap != null) ApplyChange(); }
            finally { Destroy(this); }
        }

        void OnDisable()
        {
            ReleaseMoveColour();
            RestoreActor();
            RestoreTrainer();
            RestorePost();
            ReleaseCamera();
            if (Playing && gameObject.activeInHierarchy) Finish();
            else if (Playing)
            {
                Playing = false;
                ShowActor();
                Destroy(this);
            }
        }

        void OnDestroy()
        {
            if (moveTrack!=null)
            {
                MoveVisibility(true);
                UseMoveClips(false);
            }
            RestoreTrainer();
            RestorePost();
            ReleaseCamera();
            EndGesture();
            if (stage) Destroy(stage);
            foreach (var buffer in particleBuffers) buffer.Release();
            foreach (var buffer in instanceBuffers) buffer.Release();
            instanceBuffers.Clear();
            instanceDummy?.Release();
            instanceDummy = null;
            instancedEffects.Clear();
            PcSharedBundle.Release(particleShaders);
            foreach (var item in owned) if (item) Destroy(item);
        }
    }

    // Unity loads a bundle file once. The Primal field weather and a Battle Bond or Z-Power scene can need the
    // same converted programs at once: share one load and unload it with its last user.
    internal static class PcSharedBundle
    {
        static readonly Dictionary<string,(AssetBundle bundle,int users)> open=new(StringComparer.Ordinal);

        internal static AssetBundle Acquire(string path)
        {
            path=Path.GetFullPath(path);
            if (open.TryGetValue(path,out var entry) && entry.bundle)
            {
                open[path]=(entry.bundle,entry.users+1);
                return entry.bundle;
            }
            var bundle=PcBundles.Load(path);
            if (!bundle) throw new InvalidDataException("Cannot load converted programs "+path);
            open[path]=(bundle,1);
            return bundle;
        }

        internal static void Release(AssetBundle bundle)
        {
            if (!bundle) return;
            foreach (var (path,entry) in open)
            {
                if (entry.bundle!=bundle) continue;
                if (entry.users>1) open[path]=(bundle,entry.users-1);
                else
                {
                    open.Remove(path);
                    bundle.Unload(true);
                }
                return;
            }
            bundle.Unload(true);
        }
    }
}
#endif
