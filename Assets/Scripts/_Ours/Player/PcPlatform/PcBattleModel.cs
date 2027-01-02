// PC platform layer: use a locally prepared model with its own rig in battle and in the field.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using UnityEngine.Rendering;
using Role = PcConvert.TrinityBattleModel.Role;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcBattleModel : MonoBehaviour
    {
        readonly List<UnityEngine.Object> owned = new();
        TrinityBattleModel data;
        internal bool UsingMoveClips;
        // Violet looks up the clip's "origin" joint by name and keeps its index
        // as the root. Its battle scenes move actors by cues and
        // never show the root's own run: Comeuppance's lens stays 2.6 m away
        // from Mabosstiff, whose clip runs 1 m forward.
        internal bool RootInPlace;
        internal float MoveSpeed=1;
        MaterialPropertyBlock moveMultiplier;
        internal void SetMoveMultiplier(Color? value)
        {
            if (!value.HasValue)
            {
                moveMultiplier=null;
                return;
            }
            moveMultiplier??=new MaterialPropertyBlock();
            moveMultiplier.SetColor("_FixMultiplierColor",value.Value);
        }
        readonly Dictionary<string,Material> moveMaterials=new();
        internal Material MoveMaterial(string name)=>moveMaterials.GetValueOrDefault(name);
        Role? faintRole;
        float faintTime;
        internal void SetFaintPose(TeraFaintActions actions,int tick)
        {
            if (actions==null || tick<actions.Down || data==null)
            {
                faintRole=null;
                return;
            }
            if (!faintRole.HasValue)
                Debug.Log($"[Tera] Down pose {species}/{form}, loop={data.MoveMotions.ContainsKey(Role.DownLoop)}");
            faintTime=actions.DownTicks(tick)/60f;
            faintRole=Role.Down;
            if (!data.MoveMotions.TryGetValue(Role.Down,out var start) ||
                !data.MoveMotions.TryGetValue(Role.DownLoop,out var loop) ||
                !data.MoveMotions.ContainsKey(Role.DownEnd)) return;
            if (tick>=actions.Release)
            {
                faintRole=Role.DownEnd;
                faintTime-=actions.DownTicks(actions.Release)/60f;
            }
            else if (faintTime>=start.Duration)
            {
                faintRole=Role.DownLoop;
                faintTime=(faintTime-(float)start.Duration)%Mathf.Max(1f/loop.Fps,(float)loop.Duration);
            }
        }

        Role? scriptedMove;
        float moveTime;

        // Consecutive impacts can arrive while the host is already in
        // Damage. Restart the imported take even without a state change.
        MotionVariants.HisuiHit hisuiHit;
        internal void ReleaseHisuiHit()=>hisuiHit?.Release(moveTime);

        // stepout_bool is movement on the user. Reuse the three-section
        // clock without entering Damage or advancing the hit counter.
        internal void StartHisuiStep()
        {
            if (!UsingMoveClips || data==null || variants?.StartHisuiHit(true) is not MotionVariants.HisuiHit step) return;
            hisuiHit=step;
            scriptedMove=Role.Wait;
            moveTime=0;
        }
        internal void StartReaction(int damage,bool hisui=false)
        {
            if (!UsingMoveClips || data==null) return;
            hisuiHit=hisui ? variants?.StartHisuiHit() : null;
            if (hisuiHit!=null)
            {
                scriptedMove=Role.Damage;
                moveTime=0;
                ReactionNumber++;
                reacting=true;
                return;
            }
            // Standalone ZA and Hisui installs have retargeted variants
            // even when there is no Violet locator file for this defender.
            var wanted=TrinityBattleModel.Reaction(damage,true);
            if (!data.MoveMotions.ContainsKey(wanted) && variants?.Reaction(damage) is TrinityMotion take)
                data.MoveMotions[wanted]=take;
            var role=TrinityBattleModel.Reaction(damage,data.MoveMotions.ContainsKey(Role.Damage2));
            if (!data.MoveMotions.ContainsKey(role) && !data.Motions.ContainsKey(role))
            {
                if (variants?.Reaction(1) is not TrinityMotion first) return;
                data.MoveMotions[Role.Damage]=first;
            }
            scriptedMove=role;
            moveTime=0;
            ReactionNumber++;
            reacting=true;
        }

        internal void StartMoveMotion(int type)
        {
            hisuiHit=null;
            scriptedMove=null;
            if (!UsingMoveClips || data==null || TrinityBattleModel.AttackRole(type) is not Role role ||
                !data.MoveMotions.ContainsKey(role)) return;
            if (role==Role.RangeStart && (!data.MoveMotions.ContainsKey(Role.RangeLoop) ||
                !data.MoveMotions.ContainsKey(Role.RangeEnd))) return;
            scriptedMove=role;
            moveTime=0;
        }

        internal int MoveForm => form;
        internal bool CommanderSurface(int partnerForm)=>NatDexMoveMedia.CommanderSurface(species,form,partnerForm);
        internal bool HasOwnerScene(int id,bool boosted)=>data!=null &&
            NatDexMoveMedia.OwnerScene(id,species,form,boosted,data.MoveMotions.ContainsKey) &&
            (id!=893 || MoveNode("eff_attack02")!=null);

        internal void StartDirectionMotion(int index)
        {
            if (!UsingMoveClips || data==null || TrinityBattleModel.DirectionRole(index) is not Role role ||
                !data.MoveMotions.ContainsKey(role)) return;
            scriptedMove=role;
            moveTime=0;
        }

        internal bool StarChassisCandidate=>species==966 && form==0;
        internal bool OwnsSignature(int id)=>NatDexMoveMedia.SignatureOwner(id,species,form);
        internal string HisuiScript(int id)=>NatDexMoveMedia.HisuiScript(id,species,form);

        // Visual replacement for a move timeline. The host battle entity,
        // held item, gameplay form and active animation state remain intact.
        bool stagedGalar,signatureChannels;
        internal PcBattleModel StageSignatureForm(GameObject actor,int nextForm,string exactBody=null)
        {
            var body=new GameObject("Signature body"){layer=skin.gameObject.layer};
            body.transform.SetParent(actor.transform,false);
            var renderer=body.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh=skin.sharedMesh;
            renderer.sharedMaterials=skin.sharedMaterials;
            Attach(actor,species,nextForm,rare,look>=SexLooks.Female,current,true,true);
            var view=actor.GetComponent<PcBattleModel>();
            if (!view) throw new InvalidDataException("Unavailable move form "+nextForm);
            if (exactBody!=null)
            {
                view.path=exactBody;
                view.stagedGalar=true;
            }
            // Prepare now while the actor is inactive, so a cut and motion
            // command on the same frame can address the replacement rig.
            view.Start();
            if (!view.enabled || !view.skin) throw new InvalidDataException("Unusable move form "+nextForm);
            view.UsingMoveClips=true;
            return view;
        }

        // Resolve once against the current form. Sample the actual animated
        // parent on every read so an action or a keyed stretch moves the socket.
        internal sealed class ShieldSockets
        {
            internal Func<string,Vector3?> Point;
            internal Func<int,Vector3?> Box;
        }
        internal ShieldSockets ShieldPoints(string directory,out float fit)
        {
            fit=1;
            if (rig==null || data==null || !locatorRoot) return null;
            string file=GalarLocators.FileName(directory,species,look);
            if (!File.Exists(file)) file=GalarLocators.FileName(directory,species,form);
            if (!File.Exists(file)) return null;
            try
            {
                if (File.Length(file)>GalarLocators.MaxBytes) return null;
                var donor=GalarLocators.Decode(File.ReadAllBytes(file));
                var bindings=donor.Bind(data.Model);
                if (bindings.Count==0) return null;
                // The base animation uses the same raw rest units if both
                // central body and head attachment parents match. A partial
                // match can still supply a locator, but cannot size the body.
                if (bindings.ContainsKey("EffCenter01") && bindings.ContainsKey("EffHeadCenter01"))
                    fit=NatDexMoveMedia.SignatureFit(donor.Ratio,Mathf.Abs(locatorRoot.lossyScale.y));
                var root=locatorRoot;
                var bones=rig;
                Vector3? Point(string name)
                {
                    if (!root || !bindings.TryGetValue(name,out var binding)) return null;
                    var bone=bones[binding.parent];
                    if (!bone) return null;
                    var v=binding.offset;
                    return bone.TransformPoint(new Vector3(-v.X,v.Y,v.Z)*.01f);
                }
                Vector3? Box(int joint)
                {
                    if (!root) return null;
                    System.Numerics.Vector3? front=null;
                    if (joint==30)
                    {
                        var exact=EffectNode("EffFront01");
                        Vector3? point=exact ? exact.position : Point("EffFront01");
                        if (!point.HasValue) return null;
                        var p=root.InverseTransformPoint(point.Value)*100f;
                        front=new System.Numerics.Vector3(-p.x,p.y,p.z);
                    }
                    if (donor.Box(joint,front) is not {} box) return null;
                    return root.TransformPoint(new Vector3(-box.X,box.Y,box.Z)*.01f);
                }
                return new ShieldSockets { Point=Point,Box=Box };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or OverflowException or FormatException)
            {
                Debug.LogWarning($"Unreadable Shield locators for {species}/{form}: "+ex.Message);
                return null;
            }
        }

        internal float SignatureScale(string directory)
        {
            string config=Path.Combine(directory,$"{species}_{form}.gfbpokecfg");
            if (!File.Exists(config) || !skin || !skin.sharedMesh || !skin.rootBone) return 1;
            return NatDexMoveMedia.GalarSignatureFit(File.ReadAllBytes(config),data.IsPackedModel,
                Mathf.Abs(skin.rootBone.lossyScale.y),skin.sharedMesh.bounds.size.y);
        }

        internal TrinityMotion SignatureClip(string directory,string state)
        {
            if (!NatDexMoveMedia.SignatureState(state) || data==null) return null;
            var prefix=Path.Combine(directory,$"{species}_{form}");
            string file=prefix+state.Substring(2)+".gfbanm";
            if (!File.Exists(file) || !File.Exists(prefix+".gfbmdl")) return null;
            var motion=NatDexMoveMedia.SignatureMotion(File.ReadAllBytes(file),data.Model);
            if (stagedGalar) return motion.Bones.Count==0 ? null : motion;
            var source=GfModel.Load(File.ReadAllBytes(prefix+".gfbmdl"));
            // Galar keys are in centimetres. Retarget accepts metres and
            // converts the result into the active battle rig's units.
            foreach (var tracks in motion.Bones.Values)
                tracks[2]?.Translate(System.Numerics.Vector3.Zero,100);
            MotionVariants.RetargetSignature(motion,source,data.Model,data.MotionScale);
            return motion.Bones.Count==0 ? null : motion;
        }

        internal void StartSignature(TrinityMotion motion)
        {
            data.MoveMotions[Role.Signature]=motion;
            scriptedMove=Role.Signature;
            moveTime=0;
        }

        internal void SeekSignature(float seconds)
        {
            if (scriptedMove==Role.Signature) moveTime=seconds;
        }

        internal float MoveReleaseDuration => (float)data.MoveMotions[Role.RangeEnd].Duration;

        internal void ReleaseMoveMotion() => ReleaseRange();

        internal double ReleaseRange()
        {
            if (scriptedMove is not (Role.RangeStart or Role.RangeLoop)) return 0;
            scriptedMove=Role.RangeEnd;
            moveTime=0;
            return data.MoveMotions[Role.RangeEnd].Duration;
        }

        // Legends Arceus loop attack (sequence kinds 34/35, or loop_attack_int and loop_attack_bool by name): loop
        // attack n is the form's own rangeattack0n start, loop and end from the user's Legends Arceus dump, held in
        // place of its range roles until the move ends. A form missing from that game plays its other range phases.
        readonly Dictionary<int,(Dictionary<Role,TrinityMotion> motions,Dictionary<Role,TrinityBattleModel.MaterialClip> lighting)> hisuiLoops=new();
        (TrinityMotion motion,TrinityBattleModel.MaterialClip lighting)[] heldRange;
        static readonly Role[] RangeRoles={Role.RangeStart,Role.RangeLoop,Role.RangeEnd};

        bool hisuiOneShot;
        internal void StartLoopAttack(string moves,int index,bool once=false)
        {
            if (!UsingMoveClips || data==null) return;
            if (!hisuiLoops.TryGetValue(index,out var loop))
            {
                string file=NatDexMoveMedia.HisuiMotionFile(moves,species,look,index);
                if (!File.Exists(file)) file=NatDexMoveMedia.HisuiMotionFile(moves,species,form,index);
                if (File.Exists(file))
                    try
                    {
                        var motions=new Dictionary<Role,TrinityMotion>();
                        var lighting=new Dictionary<Role,TrinityBattleModel.MaterialClip>();
                        using var stream=File.OpenRead(file);
                        data.AddMotions(stream,motions,lighting,true);
                        if (RangeRoles.All(motions.ContainsKey)) loop=(motions,lighting);
                    }
                    catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or OverflowException)
                    {
                        Debug.LogWarning("[Hisui move] Cannot load loop attack: "+e.Message);
                    }
                hisuiLoops[index]=loop;
            }
            if (loop.motions==null) RestoreRange();
            else
            {
                heldRange??=RangeRoles.Select(r=>(data.MoveMotions.GetValueOrDefault(r),data.MoveLighting.GetValueOrDefault(r))).ToArray();
                foreach (var role in RangeRoles)
                {
                    data.MoveMotions[role]=loop.motions[role];
                    if (loop.lighting.TryGetValue(role,out var clip)) data.MoveLighting[role]=clip;
                    else data.MoveLighting.Remove(role);
                }
            }
            hisuiOneShot=once && loop.motions!=null;
            StartMoveMotion(once && loop.motions==null ? 3 : 10);
        }

        // Legends Arceus one_attack or idle_emotion state (NatDexMoveMedia.HisuiStateRole): the trigger plays the
        // form's clip for it from its start, and the stop trigger leaves it for the host state, as the graph's Exit does.
        internal void StartHisuiState(Role role)
        {
            if (!UsingMoveClips || data==null || !data.MoveMotions.ContainsKey(role) && !data.Motions.ContainsKey(role)) return;
            Debug.Log($"[Hisui move] {species}/{form} state {role}");
            scriptedMove=role;
            moveTime=0;
        }

        internal void StopHisuiState(Role role)
        {
            if (scriptedMove!=role) return;
            scriptedMove=Role.Wait;
            elapsed=0;
        }

        internal void EndLoopAttack()
        {
            hisuiOneShot=false;
            if (heldRange==null || data==null) return;
            RestoreRange();
            if (scriptedMove is Role.RangeStart or Role.RangeLoop or Role.RangeEnd) scriptedMove=null;
        }

        void RestoreRange()
        {
            if (heldRange==null) return;
            for (int i=0;i<RangeRoles.Length;i++)
            {
                var (motion,lighting)=heldRange[i];
                if (motion!=null) data.MoveMotions[RangeRoles[i]]=motion; else data.MoveMotions.Remove(RangeRoles[i]);
                if (lighting!=null) data.MoveLighting[RangeRoles[i]]=lighting; else data.MoveLighting.Remove(RangeRoles[i]);
            }
            heldRange=null;
        }

        // The host animation state can return to idle before a sustained
        // attack releases. The move clock follows its own cue intervals.
        Role SampleMoveRole(Role fallback)
        {
            if (scriptedMove is not Role role) return fallback;
            if (role==Role.Wait && hisuiHit!=null)
            {
                if (fallback!=Role.Down && !hisuiHit.Done(moveTime)) return Role.Wait;
                hisuiHit=null;
                elapsed=0;
            }
            if (role==Role.Wait) return fallback is Role.Strike or Role.Special or Role.Damage ? Role.Wait : fallback;
            if (role is Role.Damage or Role.Damage2 && fallback==Role.Down)
            {
                scriptedMove=null;
                return fallback;
            }
            if (role==Role.Damage && hisuiHit!=null)
            {
                if (!hisuiHit.Done(moveTime)) return role;
                hisuiHit=null;
                scriptedMove=Role.Wait;
                elapsed=0;
                return Role.Wait;
            }
            float duration=(float)(data.MoveMotions.GetValueOrDefault(role) ?? data.Motions[role]).Duration;
            if (moveTime<duration) return role;
            if (role is Role.RangeStart or Role.RangeLoop)
            {
                float loopLength=Mathf.Max(1f/60,(float)data.MoveMotions[Role.RangeLoop].Duration);
                // PLA one_attack traverses the loop once before the end,
                // unlike loop_attack, which waits for its release command.
                if (hisuiOneShot && (role==Role.RangeLoop || moveTime-duration>=loopLength))
                {
                    moveTime-=duration+(role==Role.RangeStart ? loopLength : 0);
                    hisuiOneShot=false;
                    scriptedMove=Role.RangeEnd;
                    return Role.RangeEnd;
                }
                moveTime=(moveTime-duration)%loopLength;
                scriptedMove=Role.RangeLoop;
                return Role.RangeLoop;
            }
            // A host state may outlive the source clip. Do not play the
            // beginning of a different attack while waiting for the next cue.
            scriptedMove=Role.Wait;
            elapsed=0;
            return Role.Wait;
        }
        internal int MoveStance { get; private set; } = -1;
        internal int MoveSize { get; private set; } = -1;
        Role? lastMoveRole;
        bool reacting;
        internal int ReactionNumber { get; private set; }
        PcMotionVariants variants;
        IEnumerable<TrinityMotion> AllMotions => data.Motions.Values.Concat(data.MoveMotions.Values)
            .Concat(variants?.All ?? Array.Empty<TrinityMotion>());
        Transform[] rig, segments;
        PcMegaSequence battleShot;
        // Keep the final framing correction only on the unchanged battle view.
        // Cutaways and move cameras own their own framing.
        readonly Dictionary<Camera,(Vector3 eye,Quaternion rotation,float lens,Vector3 shift)> fieldViews=new();
        readonly HashSet<Camera> shifted=new();
        internal void RememberView(Camera camera,Vector3 eye,Quaternion rotation,float lens,Vector3 shift)
        {
            if (fieldViews.Count==0)
            {
                RenderPipelineManager.beginCameraRendering+=BeginFieldView;
                RenderPipelineManager.endCameraRendering+=EndFieldView;
            }
            fieldViews[camera]=(eye,rotation,lens,shift);
        }
        void BeginFieldView(ScriptableRenderContext context,Camera camera)
        {
            if (!isActiveAndEnabled || (battleShot && battleShot.Playing) || !skin || !skin.isVisible ||
                !fieldViews.TryGetValue(camera,out var view)) return;
            var t=camera.transform;
            if (t.position!=view.eye || t.rotation!=view.rotation || !Mathf.Approximately(camera.fieldOfView,view.lens)) return;
            t.position=view.eye+view.shift;
            shifted.Add(camera);
        }
        void EndFieldView(ScriptableRenderContext context,Camera camera)
        {
            if (shifted.Remove(camera) && camera) camera.transform.position=fieldViews[camera].eye;
        }

        static Vector3 SafeScale(Vector3 v)
        {
            static float Safe(float x)=>Mathf.Abs(x)<.0001f ? x<0 ? -.0001f : .0001f : x;
            return new Vector3(Safe(v.x),Safe(v.y),Safe(v.z));
        }
        internal static Vector3 Reciprocal(Vector3 v)
        {
            // A collapsed axis cannot be inverted. Keep the rig finite until it reopens.
            static float Inverse(float x)=>Mathf.Abs(x)<1e-8f ? 0 : 1/x;
            return new Vector3(Inverse(v.x),Inverse(v.y),Inverse(v.z));
        }

        SkinnedMeshRenderer skin;
        Func<int> current;
        int state = -1;
        float elapsed,blinkTime;
        string path;
        bool rare, appealing;
        internal bool Rare => rare;
        int species, form;
        // The form's files, or its female's where she has a model of her own (SexLooks).
        int look;

        /// <summary>Whether that form's female has a model of her own.</summary>
        public static bool HasFemale(int species,int form) => PcMods.HasModFile($"NatDex/Models/{species}_{form+SexLooks.Female}.ref");

        static int LookOf(int species,int form,bool female,bool national) =>
            female && national && HasFemale(species,form) ? form+SexLooks.Female : form;

        /// <summary>A look's file; what a female has none of is the male's.</summary>
        internal static string LookFile(string folder,int species,int look,string end) =>
            PcMods.ModFilePath($"{folder}/{species}_{look}{end}") ??
            (look<SexLooks.Female ? null : PcMods.ModFilePath($"{folder}/{species}_{SexLooks.Form(look)}{end}"));

        bool field;
        Vector3 lastPosition;
        TrinityMotion[] loops;
        float speed;
        bool moving;
        // The livelier follower / roaming Pokemon option (PcLively); null while it is off.
        internal PcLively Lively;
        /// <summary>Metres a second the loop shown now is made for; 0 when it goes on the spot (tests).</summary>
        public float Stride { get; private set; }
        internal (TrinityModel model,float unit)? FieldRig => this.field && data!=null ? (data.Model,data.MotionScale) : null;
        internal TrinityMotion FieldIdle => data?.Motions.GetValueOrDefault(Role.Wait);
        internal string LivelyName => Path.GetFileName(path);

        static bool CompatibleBody(SkinnedMeshRenderer renderer) =>
            renderer.sharedMesh && renderer.sharedMaterials.Any(m => m && ColorSlot(m) != null);

        public static bool HasCompatibleBody(GameObject owner) =>
            owner.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(CompatibleBody);

        public static void AttachField(GameObject owner, int species, int form, bool shiny, bool female)
        {
            Detach(owner);
            Attach(owner, species, form, shiny, female, null, true);
        }

        Action<float,float,float> fitView;
        bool fixedFrame;
        (float ratio,float low,float high)? framing;

        /// <summary><paramref name="animation"/>: what the owner plays (a scene's Pokemon); without it the model stands and waits.</summary>
        public static void AttachView(GameObject owner,int species,int form,bool rare,bool female,Action<float,float,float> fit,Func<int> animation=null)
        {
            // The viewer caches the object across pages. Reapply framing on
            // every setup, but keep the existing pose and materials alive.
            var old=owner.GetComponents<PcBattleModel>().FirstOrDefault(v=>v.enabled);
            if (old && old.fitView!=null && old.species==species && old.look==LookOf(species,form,female,true) && old.rare==rare)
            {
                old.fitView=fit;
                if (old.framing is { } box) fit(box.ratio,box.low,box.high);
                return;
            }
            if (old) Detach(owner);
            AttachAs(owner,species,form,rare,female,animation ?? (()=>0),true,true);
            var view=owner.GetComponents<PcBattleModel>().FirstOrDefault(v=>v.enabled);
            if (view) view.fitView=fit;
        }

        /// <summary>How far the idle AttachView has measured reaches to the side, for a model turned by that much.</summary>
        public static float Reach(GameObject owner,float turn)
        {
            var view=owner.GetComponents<PcBattleModel>().FirstOrDefault(v=>v.enabled);
            int side=Mathf.RoundToInt(Mathf.Repeat(turn,360)*Sides/360)%Sides;
            return view ? Mathf.Max(view.reach[side],view.reach[(side+Sides/2)%Sides]) : 0;
        }
        const int Sides=32;
        readonly float[] reach=new float[Sides];

        public static bool IsPlaying(int species, int form, bool field = false)
        {
            foreach (var view in Resources.FindObjectsOfTypeAll<PcBattleModel>())
                if (view.isActiveAndEnabled && view.fitView==null && view.field == field && view.species == species && view.form == form
                    && view.skin && view.skin.sharedMesh != view.originalMesh && view.elapsed > 0
                    && view.skin.sharedMesh.vertexCount > 0 && view.skin.bones.Length == view.rig.Length)
                    return true;
            return false;
        }
        readonly List<Action> restore = new();
        internal SkinnedMeshRenderer ActiveSkin => skin;
        // Alpha Pokemon (PcAlphaLook): a material this rig animates by reference, and one whose picture is a sheet of eye states.
        internal bool Owns(Material material) => moveMaterials.ContainsValue(material);
        internal bool EyeSheet(Material material) =>
            data.Handheld || eyeSheets.Exists(e => e.Item1 == material) || !AlphaEyes.Eyeball(data.Model.Surfaces[material.name].Shader)
            && (data.Model.Surfaces[material.name].Shader.StartsWith("PokeDefault",StringComparison.Ordinal)
                || !data.Model.Parts.All(p => p.Material != material.name || AlphaEyes.IsEye(p.Shape)));
        internal bool Handheld => data.Handheld;
        /// <summary>The triangles of that material in its picture: 6 floats each, as Unity counts them (upright: from the picture's first
        /// row, as PcUltraSurface reads it), and how the picture repeats.</summary>
        internal (float[] corners,bool mirrorU,bool mirrorV) EyePatch(string material,bool upright=false)
        {
            var corners=new List<float>();
            foreach (var part in data.Model.Parts)
                if (part.Material==material)
                    foreach (int i in part.Indices) { corners.Add(part.UV[2*i]); corners.Add(upright ? part.UV[2*i+1] : 1-part.UV[2*i+1]); }
            var map=data.Model.Surfaces[material].Maps.GetValueOrDefault("BaseColorMap");
            return (corners.ToArray(),Address(map.U)==TextureWrapMode.Mirror,Address(map.V)==TextureWrapMode.Mirror);
        }
        HashSet<string> eyeMaterials;
        internal HashSet<string> EyeMaterials => eyeMaterials ??= AlphaEyes.Materials(data.Model.Parts.Select(p => (p.Material,data.Model.Surfaces[p.Material].Shader,p.Shape)));
        static readonly string[] panelColors={"_PanelMotion","_PanelFresnel","_PanelRim","_PanelEdge"};
        /// <summary>The light that material's surface gives off by itself (its own passes over it) turns red. Returns the way back.</summary>
        internal Action RedLight(string name)
        {
            // Pure red: these lights are added up to nine times over, and any green or blue in them ends up pink or white.
            static Vector4 Red(Vector4 c)=>new(Mathf.Min(1,Mathf.Max(c.x,Mathf.Max(c.y,c.z))),0,0,c.w);
            Action back=null;
            for (int i=0;i<lights.Count;i++)
            {
                var light=lights[i];
                if (light.name!=name) continue;
                int at=i;
                var was=light;
                back+=()=>lights[at]=was;
                light.color=new Color(1,.04f,.03f,light.color.a);       // (blended over the eye, not added: a dim one would darken it)
                light.diffuse.a=0;
                lights[i]=light;
            }
            foreach (var set in new[]{panelLights,insetLights})
            {
                // Only the plain emission passes: a display's vectors are its motion and shape, not colours.
                if (!set.TryGetValue(name,out var pass) || pass.GetVector("_PanelCell").w!=-1) continue;
                foreach (string key in panelColors)
                {
                    var was=pass.GetVector(key);
                    back+=()=>{ if (pass) pass.SetVector(key,was); };
                    pass.SetVector(key,Red(was));
                }
            }
            return back;
        }
        internal bool HasPose { get; private set; }
        internal Transform EffectNode(string name)
        {
            // Both skeletons stay under the same battle prefab. The original
            // donor can be much smaller than the imported battler.
            if (rig==null) return null;
            foreach (var bone in rig)
                if (bone && string.Equals(bone.name,name,StringComparison.OrdinalIgnoreCase))
                    return bone;
            return null;
        }
        readonly Dictionary<string,Transform> moveNodes=new(StringComparer.OrdinalIgnoreCase);
        bool loadedMoveNodes;
        Transform locatorRoot;

        // The imported rig's locator names, for TrinityTimeline.OneLetter.
        internal IEnumerable<string> MoveNodeNames
        {
            get
            {
                MoveNode("");
                return moveNodes.Keys;
            }
        }

        internal Transform MoveNode(string name)
        {
            if (rig==null) return null;
            if (!loadedMoveNodes)
            {
                loadedMoveNodes=true;
                LoadNodes(LookFile("NatDex/Moves/Locators",species,look,".trskl"),moveNodes);
            }
            return moveNodes.GetValueOrDefault(name) ?? EffectNode(name) ?? EffectNode(name.Replace("_",""));
        }

        // Legends Arceus's own sockets for its owner scripts (kinds 23 and 24): one from its look file, or a bone of the rig.
        Dictionary<string,Transform> hisuiNodes;
        internal Transform HisuiSocket(string name)
        {
            if (rig==null || string.IsNullOrEmpty(name)) return null;
            if (hisuiNodes==null)
            {
                hisuiNodes=new(StringComparer.OrdinalIgnoreCase);
                LoadNodes(LookFile("NatDex/Moves/Hisui/Locators",species,look,".trskl"),hisuiNodes);
            }
            return hisuiNodes.GetValueOrDefault(name) ?? EffectNode(name);
        }

        void LoadNodes(string file,Dictionary<string,Transform> into)
        {
            if (!string.IsNullOrEmpty(file))
            {
                var skeleton=new TrinityTable(File.ReadAllBytes(file));
                foreach (var item in skeleton.Children(1))
                {
                    if (!item.Has(6) || !item.Has(1)) continue;
                    // An explicit empty name and no parent index means a model-space
                    // root (Ogerpon's eff_mask_center01), independent of the waist
                    // and animated origin. Never substitute a missing named bone.
                    string mount=item.Text(6);
                    var parent=mount.Length==0 && item.Int(4,-1)<0 ? locatorRoot : EffectNode(mount);
                    if (!parent) continue;
                    string key=item.Text(0);
                    var pose=item.Table(1);
                    var xyz=pose.Floats(2,3);
                    var scale=pose.Floats(0,3,1);
                    var node=new GameObject(key).transform;
                    node.SetParent(parent,false);
                    node.localPosition=new Vector3(-(float)xyz[0],(float)xyz[1],(float)xyz[2]);
                    node.localRotation=Rotation(TrinityModel.Rotation(pose.Floats(1,3)));
                    node.localScale=new Vector3((float)scale[0],(float)scale[1],(float)scale[2]);
                    into[key]=node;
                }
            }
        }

        // Native battle scripts resolve both particles and relative cameras through
        // BattleObjectEntity.GetJoint. The donor keeps its own (often Ditto-sized)
        // locators when the body mesh is replaced. Redirect only exact effect names
        // to the imported rig; origin, waist and missing joints keep their native roles.
        Action releaseSockets;
        void BindNativeSockets()
        {
            try
            {
                var type=Type.GetType("BattleObjectEntity, Assembly-CSharp",false);
                var entity=type==null ? null : GetComponent(type);
                if (!entity) return;
                var fieldInfo=type.GetField("_locators",System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (!(fieldInfo?.GetValue(entity) is Transform[] original)) return;
                var (names,values)=PcMegaSequence.BdspJoints();
                Transform[] sockets=null;
                int count=0;
                foreach (string name in MoveNodeNames)
                {
                    var native=TrinityTimeline.BdspJoint(name,names);
                    if (native==null) continue;
                    int slot=values[Array.IndexOf(names,native)];
                    if ((uint)slot>=(uint)original.Length || !moveNodes[name]) continue;
                    sockets??=(Transform[])original.Clone();
                    sockets[slot]=moveNodes[name];
                    count++;
                }
                if (count==0) return;
                releaseSockets=()=>
                {
                    if (entity && ReferenceEquals(fieldInfo.GetValue(entity),sockets))
                        fieldInfo.SetValue(entity,original);
                };
                fieldInfo.SetValue(entity,sockets);
                Debug.Log($"[Battle model] {species}_{form}: {count} native effect locators on imported rig");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Battle model] Native effect locators unavailable: "+e.Message);
            }
        }

        readonly Dictionary<string,Transform> donorNodes=new(StringComparer.OrdinalIgnoreCase);
        TrinityModel donorRig;
        Dictionary<string,string> donorMap;
        (int species,int form,TrinityModel model) donorFor;

        // A Galar sequence can follow a joint that only the Sword/Shield rig has (EffWideUse01, WaistB). A battler
        // drawn from a newer rig gets that joint as a node at its Sword/Shield rest offset from the nearest joint
        // both rigs share, read from the signature rig the import keeps next to the Galar moves.
        internal Transform FollowNode(string directory,string name)
        {
            var bone=EffectNode(name);
            if (bone || data==null || string.IsNullOrEmpty(name)) return bone;
            if (donorFor!=(species,form,data.Model))
            {
                donorFor=(species,form,data.Model);
                donorNodes.Clear();
                donorRig=null;
                string file=Path.Combine(directory,$"{species}_{form}.gfbmdl");
                if (File.Exists(file))
                    try
                    {
                        donorRig=GfModel.Load(File.ReadAllBytes(file));
                        donorMap=MotionVariants.Map(donorRig,data.Model,true);
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or OverflowException)
                    {
                        Debug.LogWarning($"Unreadable signature rig {species}/{form}: {ex.Message}");
                        donorRig=null;
                    }
            }
            if (donorNodes.TryGetValue(name,out var made) && made) return made;
            if (donorRig==null) return null;
            var bones=donorRig.Bones;
            int index=bones.FindIndex(b=>string.Equals(b.Name,name,StringComparison.OrdinalIgnoreCase));
            Transform anchor=null;
            int shared=-1;
            for (int k=index<0 ? -1 : bones[index].Parent,depth=0;k>=0 && k<bones.Count && depth<bones.Count;k=bones[k].Parent,depth++)
            {
                anchor=EffectNode(bones[k].Name) ??
                    (donorMap.TryGetValue(bones[k].Name,out var mapped) ? EffectNode(mapped) : null);
                if (anchor) { shared=k; break; }
                if (bones[k].Parent==k) break;
            }
            if (!anchor) return null;
            int target=data.Model.Bones.FindIndex(b=>string.Equals(b.Name,anchor.name,StringComparison.OrdinalIgnoreCase));
            if (target<0) return null;
            var (from,fromTurn)=MotionVariants.Rests(donorRig);
            var (to,toTurn)=MotionVariants.Rests(data.Model);
            // The offset keeps its model-space direction, scaled by the shared joint's height in each rig; the
            // node's turn is the donor joint's.
            float a=from[shared].Length(),b=to[target].Length();
            float scale=a>1 && b>1 && b/a is > .25f and < 4f ? b/a : 1f;
            var inverse=System.Numerics.Quaternion.Inverse(toTurn[target]);
            var offset=System.Numerics.Vector3.Transform((from[index]-from[shared])*scale,inverse);
            var turn=inverse*fromTurn[index];
            var node=new GameObject(bones[index].Name).transform;
            node.SetParent(anchor,false);
            node.localPosition=Position(new double[]{offset.X,offset.Y,offset.Z});
            node.localRotation=Rotation(new double[]{turn.X,turn.Y,turn.Z,turn.W});
            owned.Add(node.gameObject);
            donorNodes[name]=node;
            return node;
        }

        Mesh originalMesh;
        Material[] originalMaterials;
        Transform originalRoot;
        Transform[] originalBones;
        Bounds originalBounds;
        bool originalUpdate;

        bool holdRoar;
        TrinityTimeline.Cue[] appealSpeed;
        int appealStart;
        float appealRate=1;
        Role appealRole=Role.Appeal;
        internal void PlayAppeal(bool hold = false, TrinityTimeline.Cue[] rates = null, int start = 0, float rate = 1, int slot = -1)
        {
            holdRoar = hold;
            appealSpeed = rates;
            appealStart = start;
            appealRate = rate;
            // Alola motion 7 is already stored as Roar. On Battle Bond
            // it is the full airborne somersault, not the entry gesture.
            appealRole=slot==7 ? Role.Roar : Role.Appeal;
            appealing = true;
            elapsed = 0;
        }

        // The game keeps a battler's own size on its Origin node, which an imported rig does not hang from. What makes this one bigger
        // than its species (an Alpha) stays with the battler, for every model it gets in the battle: form changes, Mega Evolution.
        sealed class BattlerSize : MonoBehaviour { internal float Growth=1; }

        public static void Grow(GameObject owner,float growth)
        {
            if (owner.TryGetComponent<BattlerSize>(out var size)) size.Growth=growth;
            else if (growth!=1) owner.AddComponent<BattlerSize>().Growth=growth;
        }

        public static void Detach(GameObject owner)
        {
            foreach (var native in owner.GetComponents<PcNativeTakes>())
            {
                native.enabled=false;
                Destroy(native);
            }
            var old = owner.GetComponents<PcBattleModel>().FirstOrDefault(v=>v.enabled);
            if (!old) return;
            old.enabled = false;
            old.releaseSockets?.Invoke();
            old.releaseSockets=null;
            // Destroy is deferred. A flash mesh can have more vertices than
            // the restored donor and even exposes a valid UI texture slot.
            if (old.silhouette)
            {
                old.silhouette.enabled = false;
                old.silhouette.sharedMesh = null;
            }
            if (old.skin && old.originalMesh)
            {
                var target = old.skin;
                target.sharedMesh = old.originalMesh;
                target.sharedMaterials = old.originalMaterials;
                target.rootBone = old.originalRoot;
                target.bones = old.originalBones;
                target.localBounds = old.originalBounds;
                target.updateWhenOffscreen = old.originalUpdate;
            }
            foreach (var restorePart in old.restore) restorePart();
            Destroy(old);
        }

        // fixedFrame: a contest stage or the sticker preview, whose view does not move for a large body.
        public static void Attach(GameObject owner, int species, int form, bool shiny, bool female, Func<int> animation, bool national = false, bool fixedFrame = false)
        {
            AttachAs(owner,species,form,shiny,female,animation,national,false);
            if (fixedFrame && owner.GetComponents<PcBattleModel>().FirstOrDefault(v=>v.enabled) is {} view) view.fixedFrame=true;
        }

        static void AttachAs(GameObject owner,int species,int form,bool shiny,bool female,Func<int> animation,bool national,bool viewer)
        {
            string layer = national ? "NatDex" : "Mega";
            if (animation!=null && !viewer) PcBattleFraming.Watch(owner);
            int look = LookOf(species,form,female,national);
            string index = PcMods.ModFilePath($"{layer}/Models/{species}_{look}.ref");
            var native=owner.GetComponents<PcNativeTakes>().FirstOrDefault(t=>t.enabled);
            if (index==null)
            {
                string file=PcMotionVariants.FileFor(species,form);
                if (native && native.FileName==file) return;
                if (native) Detach(owner);
                if (file!=null)
                {
                    var player=owner.AddComponent<PcNativeTakes>();
                    player.FileName=file;
                    player.Viewer=viewer;
                }
                return;
            }
            if (native) Detach(owner);
            try
            {
                string key = File.ReadAllText(index);
                if (!System.Text.RegularExpressions.Regex.IsMatch(key, @"^pm[0-9]{4}_[0-9]{2}_[0-9]{2}$")) return;
                var view=owner.AddComponent<PcBattleModel>();
                view.path = Path.Combine(Path.GetDirectoryName(index), key + ".lmodel");
                view.species = species;
                view.form = form;
                view.look = look;
                view.rare = shiny;
                view.current = animation;
                view.field = animation == null;
                view.lastPosition = owner.transform.position;
            }
            catch (Exception e) { Debug.LogWarning("[Battle model] " + e.Message); }
        }

        T Own<T>(T item) where T : UnityEngine.Object { owned.Add(item); return item; }

        /// <summary>The files' half of a battle model (Start): the model, its panel loops, face, motions, move clips, field loops
        /// and animation variants. Unity-free, so a form change the battle knows is coming parses it on a worker thread (Prefetch).</summary>
        sealed class Loaded
        {
            internal TrinityBattleModel Data;
            internal Dictionary<string,TrinityBattleModel.PanelLoop> PanelLoops;
            internal int MoveSize=-1,MoveStance=-1;
            internal TrinityMotion[] Loops;
            internal PcMotionVariants Variants;
        }

        // Shared meshes can use different form-specific locator and motion files.
        static string PrefetchKey(string path,bool rare,int species,int look) =>
            $"model:{Path.GetFullPath(path)}|{rare}|{species}_{look}";

        // (for PcTakesCheck)
        internal static (TrinityModel model,float unit) LoadForCheck(string index,bool field,int species,int look)
        {
            string path=Path.Combine(Path.GetDirectoryName(index),File.ReadAllText(index)+".lmodel");
            var loaded=LoadFiles(path,false,field,false,species,look);
            return (loaded.Data.Model,loaded.Data.MotionScale);
        }

        static Loaded LoadFiles(string path,bool rare,bool field,bool viewer,int species,int look) =>
            LoadFiles(path,rare,field,viewer,LookFile("NatDex/Moves/Locators",species,look,".size"),
                LookFile("NatDex/Moves/Locators",species,look,".lmotion"),PcMotionVariants.FileFor(species,look));

        static Loaded LoadFiles(string path,bool rare,bool field,bool viewer,string sizeFile,string moves,string takes)
        {
            var result=new Loaded();
            using (var file=File.OpenRead(path)) result.Data=new TrinityBattleModel(file,rare,0);
            var data=result.Data;
            string panelFile=Path.ChangeExtension(path,".lpanel");
            if (File.Exists(panelFile))
            {
                using var stream=File.OpenRead(panelFile);
                result.PanelLoops=TrinityBattleModel.PanelLoop.Read(stream);
            }
            string face=Path.ChangeExtension(path,".lface");
            if (File.Exists(face))
            {
                using var pose=File.OpenRead(face);
                TrinityFace.Apply(pose,data.Motions[Role.Wait]);
            }
            string supplemental=Path.ChangeExtension(path,".lmotion");
            if (File.Exists(supplemental))
            {
                using var extra=File.OpenRead(supplemental);
                data.AddMotions(extra);
            }
            if (!field)
            {
                if (!string.IsNullOrEmpty(sizeFile))
                {
                    using var stream=File.OpenRead(sizeFile);
                    if (stream.Length is 1 or 2) result.MoveSize=stream.ReadByte();
                    if (stream.Length==2) result.MoveStance=stream.ReadByte();
                }
                if (!string.IsNullOrEmpty(moves))
                {
                    try
                    {
                        using var stream=File.OpenRead(moves);
                        data.AddMotions(stream,true);
                    }
                    catch (Exception e)
                    {
                        data.MoveMotions.Clear();
                        data.MoveLighting.Clear();
                        Debug.LogWarning("[SV move] Cannot load clips: "+e.Message);
                    }
                }
            }
            if (field)
            {
                var companion=Path.ChangeExtension(path,".lfield");
                if (File.Exists(companion))
                {
                    using var stream=File.OpenRead(companion);
                    result.Loops=TrinityBattleModel.ReadField(stream,data.Model);
                }
            }
            if (takes!=null)
            {
                foreach (var (role,motion) in data.Motions)
                    motion.Slot??=role switch { TrinityBattleModel.Role.Wait=>"ba10_waitA01",TrinityBattleModel.Role.Down=>"ba41_down01",_=>null };
                for (int i=0;i<result.Loops?.Length;i++) if (result.Loops[i]!=null) result.Loops[i].Slot??=PcMotionVariants.Action(i,true);
                try { result.Variants=new PcMotionVariants(takes,data.Model,data.MotionScale,
                    data.Motions.Values.Concat(result.Loops ?? Array.Empty<TrinityMotion>()),viewer); }
                catch (Exception e) { Debug.LogWarning("[Animation variants] "+e.Message); }
            }
            return result;
        }

        /// <summary>A form change the battle knows is coming (the Mega scene's change at its reveal, m190): the new form's battle
        /// model files are parsed on a worker thread now (LoadFiles, PcPrewarm), so the frame it appears in only builds it.</summary>
        public static void Prefetch(int species,int form,bool shiny,bool female,bool national=false)
        {
            try
            {
                PcPrewarm.Hook();
                int look=LookOf(species,form,female,national);
                string index=PcMods.ModFilePath($"{(national ? "NatDex" : "Mega")}/Models/{species}_{look}.ref");
                if (index==null) return;
                string key=File.ReadAllText(index);
                if (!System.Text.RegularExpressions.Regex.IsMatch(key,@"^pm[0-9]{4}_[0-9]{2}_[0-9]{2}$")) return;
                string path=Path.Combine(Path.GetDirectoryName(index),key+".lmodel");
                string size=LookFile("NatDex/Moves/Locators",species,look,".size");
                string moves=LookFile("NatDex/Moves/Locators",species,look,".lmotion");
                string takes=PcMotionVariants.FileFor(species,look);
                PcPrewarm.Start(PrefetchKey(path,shiny,species,look),()=>LoadFiles(path,shiny,false,false,size,moves,takes));
            }
            catch (Exception e) { Debug.LogWarning("[Battle model] prefetch: "+e.Message); }
        }

        void Start()
        {
            if (data!=null) return;
            try
            {
                // (the files' half, parsed ahead on a worker thread for a form change the Mega scene knows is coming: Prefetch)
                var loaded=stagedGalar ? LoadFiles(path,rare,false,false,null,null,null)
                    : !field && fitView==null && PcPrewarm.Take(PrefetchKey(path,rare,species,look),out Loaded ready) ? ready
                    : LoadFiles(path,rare,field,fitView!=null,species,look);
                data=loaded.Data;
                panelLoops=loaded.PanelLoops;
                if (!field)
                {
                    MoveSize=loaded.MoveSize;
                    MoveStance=loaded.MoveStance;
                }
                loops=loaded.Loops;
                variants=loaded.Variants;
                // An outgoing form can leave a larger rim or shadow mesh alive
                // until the end of the frame. Only a body can supply the surface
                // template and receive the replacement rig.
                skin = GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(CompatibleBody)
                    .OrderByDescending(r => r.sharedMesh.vertexCount).FirstOrDefault();
                if (!skin) throw new InvalidDataException("No compatible body renderer for " + Path.GetFileName(path));
                Build();
                if (!field && fitView==null) BindNativeSockets();
                Debug.Log($"[{(fitView!=null ? "Viewer" : field ? "Field" : "Battle")} model] {Path.GetFileName(path)} bones={rig.Length} parts={data.Model.Parts.Count}");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Battle model] " + e);
                enabled = false;
                Destroy(this);
            }
        }

        static Vector3 Position(double[] p) => new Vector3(-(float)p[0], (float)p[1], (float)p[2]) * .01f;
        static Quaternion Rotation(double[] r) => new Quaternion((float)r[0], -(float)r[1], -(float)r[2], (float)r[3]);
        static TextureWrapMode Address(TrinityModel.Address mode) => mode switch
        {
            TrinityModel.Address.Mirror => TextureWrapMode.Mirror,
            TrinityModel.Address.Clamp => TextureWrapMode.Clamp,
            _ => TextureWrapMode.Repeat
        };

        // The battle shader lacks a local cubemap slot. Read the small blurred
        // mip once, then sample it with the reflected view of the posed armor.
        Color[] environment;
        Color32[] coating;
        Material inclusions;
        string inclusionSurface;
        float flowOffset;

        // The incandescent inset has its own UV stream. Its narrow islands
        // follow the channels across the plates, unlike the body atlas.
        Material Inclusions(string name)
        {
            var surface = data.Model.Surfaces[name];
            if (!surface.Maps.TryGetValue("OpacityMap1",out var slot) ||
                !data.Effects.TryGetValue(slot.File,out var mask) ||
                !surface.Colors.TryGetValue("EmissionColorLayer5",out var rgb)) return null;
            if (inclusions) return inclusions;
            var texture = Own(new Texture2D(mask.Width,mask.Height,TextureFormat.RGBA32,true));
            var pixels = new Color32[mask.Width*mask.Height];
            var tint = new Color((float)rgb[0],(float)rgb[1],(float)rgb[2]).gamma;
            for (int i = 0; i < pixels.Length; i++)
            {
                tint.a = mask.Pixels[i*4]/255f;
                pixels[(mask.Height-1-i/mask.Width)*mask.Width+i%mask.Width] = tint;
            }
            texture.SetPixels32(pixels);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.Apply(true,true);
            inclusionSurface = name;
            inclusions = Own(new Material(Shader.Find("UI/Default")) { mainTexture = texture, renderQueue = 3003 });
            return inclusions;
        }

        Matrix4x4[] inverseBind, pose;
        readonly List<(int index, Vector3 point, Vector3 normal, BoneWeight weight, Color tint, float rim)> armor = new();
        Camera battleCamera;

        void LoadEnvironment()
        {
            if (!SystemInfo.SupportsTextureFormat(TextureFormat.BC6H)) return;
            var packed = new Texture2D(8,48,TextureFormat.BC6H,false,true);
            var decoded = new Texture2D(8,48,TextureFormat.RGBAFloat,false,true);
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(8,48,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            try
            {
                packed.LoadRawTextureData(data.Probe);
                packed.Apply(false,true);
                Graphics.Blit(packed,target);
                RenderTexture.active = target;
                decoded.ReadPixels(new Rect(0,0,8,48),0,0,false);
                environment = decoded.GetPixels();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Destroy(decoded);
                Destroy(packed);
            }
        }

        float Reflection(Vector3 r)
        {
            if (environment == null) return .5f + .5f*r.y;
            float x = Mathf.Abs(r.x), y = Mathf.Abs(r.y), z = Mathf.Abs(r.z);
            int face;
            float u,v;
            if (x >= y && x >= z)
            {
                face = r.x > 0 ? 0 : 1;
                u = (face == 0 ? -r.z : r.z)/x;
                v = -r.y/x;
            }
            else if (y >= z)
            {
                face = r.y > 0 ? 2 : 3;
                u = r.x/y;
                v = (face == 2 ? r.z : -r.z)/y;
            }
            else
            {
                face = r.z > 0 ? 4 : 5;
                u = (face == 4 ? r.x : -r.x)/z;
                v = -r.y/z;
            }
            u = Mathf.Clamp(4*u+3.5f,0,7);
            v = Mathf.Clamp(4*v+3.5f,0,7);
            int i = Mathf.Min(6,(int)u), j = Mathf.Min(6,(int)v), k = 64*face+8*j+i;
            return Mathf.Lerp(Mathf.Lerp(environment[k].grayscale,environment[k+1].grayscale,u-i),
                Mathf.Lerp(environment[k+8].grayscale,environment[k+9].grayscale,u-i),v-j);
        }

        internal void Polish(Camera camera = null)
        {
            if (coating == null || !isActiveAndEnabled || !skin) return;
            if (camera) battleCamera = camera;
            if (!battleCamera) battleCamera = Camera.allCameras.FirstOrDefault(c => c.name == "BattleCamera_Main");
            if (!battleCamera) return;
            Vector3 eye = battleCamera.transform.position;
            bool glossy = species is 382 or 384;
            var light = (Vector3.up - battleCamera.transform.forward*.55f - battleCamera.transform.right*.6f).normalized;
            for (int i = 0; i < rig.Length; i++) pose[i] = rig[i].localToWorldMatrix * inverseBind[i];
            foreach (var plate in armor)
            {
                Vector3 p = default, n = default;
                void Blend(int bone, float weight)
                {
                    if (weight <= 0) return;
                    p += pose[bone].MultiplyPoint3x4(plate.point)*weight;
                    n += pose[bone].MultiplyVector(plate.normal)*weight;
                }
                var w = plate.weight;
                Blend(w.boneIndex0,w.weight0);
                Blend(w.boneIndex1,w.weight1);
                Blend(w.boneIndex2,w.weight2);
                Blend(w.boneIndex3,w.weight3);
                n.Normalize();
                Vector3 view = (eye-p).normalized;
                if (view == Vector3.zero) continue;
                float edge = 1-Mathf.Clamp01(Vector3.Dot(view,n));
                float glint = Mathf.Pow(Mathf.Clamp01(Vector3.Dot((light+view).normalized,n)),glossy ? 18 : 32);
                float sky = Reflection(Vector3.Reflect(-view,n));
                // Conductors reflect their own hue except at grazing angles.
                float rim = plate.rim * Mathf.SmoothStep(0,1,Mathf.Clamp01((edge-.55f)*3));
                float lightness = Mathf.Clamp01(sky*.65f + glint + .3f*rim);
                var reflection = Color.Lerp(plate.tint*(.52f+lightness),Color.white,
                    Mathf.Clamp01(.74f*glint + rim + Mathf.Max(0,sky-.8f)*.2f));
                reflection.a = Mathf.Clamp01(.55f + .32f*lightness + .3f*glint + rim);
                if (glossy)
                {
                    // Dark enamel picks up the sky along its curved edges.
                    // Keep the bright streak directional as the camera turns.
                    float fresnel = edge * edge;
                    float streak = Mathf.Clamp01(glint * .94f + fresnel * (.18f + sky*.45f) + rim);
                    reflection = Color.Lerp(plate.tint * (.4f + Mathf.Min(sky,1.6f)),Color.white,streak);
                    reflection.a = Mathf.Clamp01(.64f + .36f * streak);
                }
                if (plate.tint.a == 0) reflection = new Color(1,1,1,rim + glint*.4f);
                coating[plate.index] = reflection;
            }
            skin.sharedMesh.SetColors(coating);
        }

        Material Metal(string name)
        {
            var surface = data.Model.Surfaces[name];
            if (data.Probe.Length == 0 || !surface.Maps.TryGetValue("SpecularMaskMap",out var spec) ||
                !data.Effects.TryGetValue(spec.File,out var gloss) ||
                !surface.Maps.TryGetValue("LayerMaskMap",out var slot) ||
                !data.Effects.TryGetValue(slot.File,out var layers)) return null;
            var metal = new float[5];
            for (int i = 0; i < metal.Length; i++)
                surface.Scalars.TryGetValue("MetallicLayer"+(i+1),out metal[i]);
            bool rim = surface.Maps.ContainsKey("RimLightMaskMap") && surface.Scalars.ContainsKey("RimLightIntensity");
            bool conductor = metal.Any(v => v > 0);
            if (!rim && !conductor) return null;
            int w = layers.Width, h = layers.Height;
            var texture = Own(new Texture2D(w,h,TextureFormat.RGBA32,true));
            var pixels = new Color32[w*h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float amount = metal[4];
                for (int c = 0; c < 4; c++)
                    amount = Mathf.Lerp(amount,metal[c],layers.Pixels[(y*w+x)*4+c]/255f);
                float specular = gloss.Pixels[((y*gloss.Height/h)*gloss.Width+x*gloss.Width/w)*4]/255f;
                float opacity = (conductor ? amount : .58f)*(.77f+.5f*specular);
                if (surface.Transparent && data.Colors.TryGetValue(name,out var baseMap))
                    opacity *= baseMap.Pixels[((y*baseMap.Height/h)*baseMap.Width+x*baseMap.Width/w)*4+3]/255f;
                pixels[(h-1-y)*w+x] = new Color(1,1,1,opacity);
            }
            texture.SetPixels32(pixels);
            texture.wrapModeU = Address(slot.U);
            texture.wrapModeV = Address(slot.V);
            texture.Apply(true,true);
            return Own(new Material(Shader.Find("UI/Default")) { mainTexture = texture, renderQueue = surface.Transparent ? 3005 : 3001 });
        }

        // Use the same local sphere texture as the original importer. A
        // bundle already owned by the game must stay loaded.
        static Texture2D metalSphere;
        static Texture2D MetalSphere()
        {
            if (metalSphere) return metalSphere;
            const string key="pokemons/common/pm0436_00";
            var bundle=AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b=>b.name.EndsWith(key,StringComparison.OrdinalIgnoreCase));
            bool borrowed=bundle;
            if (!borrowed)
            {
                string path=Path.Combine(PcData.StreamingAssets,"AssetAssistant","Pokemon Database",key);
                if (!File.Exists(path)) return null;
                bundle=PcBundles.Load(path);
            }
            if (!bundle) return null;
            try
            {
                metalSphere=bundle.LoadAsset<Texture2D>("sphere_0436a_env");
                return metalSphere;
            }
            finally { if (!borrowed) bundle.Unload(false); }
        }

        readonly Dictionary<string,Material> panelLights=new(), insetLights=new();
        static Shader panelShader;
        // The source's four emissive layers of a material: what each reflects, what it emits and how strongly.
        readonly List<(Material material,string name,(string key,Color diffuse,Color light,float strength)[] layers)> layerLights=new();
        static readonly string[] LayerSlots={ "_PanelMotion","_PanelFresnel","_PanelRim","_PanelEdge" };

        // The source adds emission to the reflected light before its display curve. The battle picture is display-encoded, where the
        // same sum of two bright yellows would be far above white and bloom over the whole body: add only what the sum gains. A body
        // stands half in its own shade: reckoned against full light, a glow on dark ground came out duller than its own colour.
        const float Lit=.5f;
        static Vector4 LayerLight(Color diffuse,Color light,float strength)
        {
            strength=Mathf.Max(0,strength);
            float Gain(float ground,float glow)=>Mathf.GammaToLinearSpace(
                Mathf.LinearToGammaSpace(Lit*ground+glow*strength)-Mathf.LinearToGammaSpace(Lit*ground));
            return new Vector4(Gain(diffuse.r,light.r),Gain(diffuse.g,light.g),Gain(diffuse.b,light.b),0);
        }

        Shader PanelShader()
        {
            if (panelShader) return panelShader;
            string file=Path.Combine(Path.GetDirectoryName(path),"panel.bundle");
            if (!File.Exists(file)) return null;
            var bundle=PcBundles.Load(file);
            if (!bundle) return null;
            try
            {
                var shader=bundle.LoadAsset<Shader>("panel");
                if (shader && shader.isSupported) panelShader=shader;
            }
            finally { bundle.Unload(false); }
            return panelShader;
        }

        readonly Dictionary<string,Material> prismMaterials=new();
        static readonly int[] prismStages=Enumerable.Range(0,6).Select(i=>Shader.PropertyToID("_Stage"+i)).ToArray();

        void BindPrism()
        {
            if (data.Model.Prism==null) return;
            string file=Path.Combine(Path.GetDirectoryName(path),"prism.bundle");
            if (!File.Exists(file)) return;
            var bundle=PcBundles.Load(file);
            if (!bundle) return;
            try
            {
                var maps=new Dictionary<string,Texture2D>();
                foreach (var (name,program) in data.Model.Prism)
                {
                    var shader=bundle.LoadAsset<Shader>("prism_"+program.Index);
                    if (!shader || !shader.isSupported) continue;
                    var mat=Own(new Material(shader) { name=name, renderQueue=(program.Depth&4096)!=0 ? 2000 : 3000 });
                    prismMaterials.Add(name,mat);
                    foreach (var (unit,map) in program.Maps)
                    {
                        string key=unit==0 ? name : map.image;
                        if (!maps.TryGetValue(key,out var tex))
                        {
                            var src=data.Colors[key];
                            tex=Own(new Texture2D(src.Width,src.Height,TextureFormat.RGBA32,true,true));
                            var rgba=new byte[src.Pixels.Length];
                            int stride=src.Width*4;
                            for (int y=0;y<src.Height;y++)
                                Buffer.BlockCopy(src.Pixels,y*stride,rgba,(src.Height-1-y)*stride,stride);
                            TextureWrapMode Wrap(int mode)=>mode switch {
                                2=>TextureWrapMode.Repeat,3=>TextureWrapMode.Mirror,_=>TextureWrapMode.Clamp
                            };
                            tex.wrapModeU=Wrap(map.wrapU);
                            tex.wrapModeV=Wrap(map.wrapV);
                            tex.SetPixelData(rgba,0);
                            tex.Apply(true,true);
                            maps.Add(key,tex);
                        }
                        mat.SetTexture("_Water"+unit,tex);
                    }
                    var lut=Own(new Texture2D(256,1,TextureFormat.RGBA32,false,true) { wrapMode=TextureWrapMode.Clamp });
                    lut.LoadRawTextureData(program.Reflection);
                    lut.Apply(false,true);
                    mat.SetTexture("_Reflection",lut);
                }
                if (prismMaterials.Count!=data.Model.Prism.Count)
                    Debug.LogWarning("[Battle model] Incomplete prism shader set");
            }
            finally { bundle.Unload(false); }
        }

        void SamplePrism(TrinityMotion motion,int frame)
        {
            var sun=RenderSettings.sun;
            Vector3 light=sun ? -sun.transform.forward : (Vector3)Shader.GetGlobalVector("_MainLightPosition");
            foreach (var (name,mat) in prismMaterials)
            {
                var program=data.Model.Prism[name];
                mat.SetVector("_Flow2",light.normalized);
                for (int i=0;i<6;i++)
                {
                    int packed=program.Stages[i,3];
                    Vector4 value=(Color)new Color32((byte)packed,(byte)(packed>>8),(byte)(packed>>16),(byte)(packed>>24));
                    if (motion?.Constants!=null && motion.Constants.TryGetValue((name,program.Slots[i]),out var tracks))
                        for (int c=0;c<4;c++) value[c]=tracks[c][frame];
                    mat.SetVector(prismStages[i],value);
                }
            }
        }

        // The template is one of the host's own surfaces and can carry a second layer, a glow mask or a reflection that belong to
        // that surface only. Galarian Corsola's host starts with its eye: its iris sheet was laid over the whole imported body.
        static void ClearHostMaps(Material mat)
        {
            mat.DisableKeyword("USE_LAYER1");
            foreach (string value in new[]{"_Layer1Enable","_EmissionMaskUse","_SphereMapColorVal"})
                if (mat.HasProperty(value)) mat.SetFloat(value,0);
            foreach (string map in new[]{"_L1Col0Tex","_EmissionMaskTex","_SphereMapTex"})
                if (mat.HasProperty(map)) mat.SetTexture(map,null);
            if (!mat.HasProperty("_SrcBlend")) return;
            mat.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.One);
            mat.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.Zero);
            mat.SetFloat("_ZWrite",1);
            mat.renderQueue=-1;
        }

        // As BDSP's own see-through surfaces (Yanmega's and Scizor's wings).
        static void Blend(Material mat,bool depth,float alpha)
        {
            if (mat.HasProperty("_ConstantAlpha")) mat.SetFloat("_ConstantAlpha",alpha);
            mat.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite",depth ? 1 : 0);
            mat.renderQueue=3000;
        }

        Material Surface(string name, Material template)
        {
            var surface = data.Model.Surfaces[name];
            if (prismMaterials.TryGetValue(name,out var prism) || programMaterials.TryGetValue(name,out prism)) return prism;
            bool luminous = surface.Screen || surface.SelfLit;
            bool translucent = surface.Transparent;
            var mat = Own(luminous || translucent ? new Material(Shader.Find("UI/Default")) : new Material(template));
            if (!luminous && !translucent)
            {
                ClearHostMaps(mat);
                if (surface.Blend && mat.HasProperty("_SrcBlend")) Blend(mat,!surface.NoDepth,surface.Scalars.GetValueOrDefault("ConstantAlpha",1));
            }
            if (!data.Colors.TryGetValue(name, out var color)) return mat;
            var tex = Own(new Texture2D(color.Width, color.Height, TextureFormat.RGBA32, true));
            var pixels = new byte[color.Pixels.Length];
            int row = color.Width * 4;
            for (int y = 0; y < color.Height; y++)
                Buffer.BlockCopy(color.Pixels, row*y, pixels, row*(color.Height-1-y), row);
            tex.SetPixelData(pixels, 0);
            if (data.Model.Surfaces[name].Maps.TryGetValue("BaseColorMap", out var map))
            {
                tex.wrapModeU = Address(map.U);
                tex.wrapModeV = Address(map.V);
            }
            if (BlueFire && luminous && surface.Maps.TryGetValue("DisplacementMap", out var fireMap) &&
                data.Effects.TryGetValue(fireMap.File, out var noise))
                fireTextures.Add(new FlameSurface(tex, pixels, noise));
            tex.Apply(true, !luminous);
            mat.name = name;
            // Unlit effect meshes have their own animated texture layers.
            // They follow the action clock, independent of the eye sheet.
            if (luminous && !surface.Screen && data.MoveLighting.Values.Any(clip=>
                clip.Has(name,"AtlasU") || clip.Has(name,"AtlasV")))
                effectMaps.Add((name,mat));
            else if (surface.Flipbook) eyeSheets.Add((mat,ColorSlot(mat)));
            if (luminous || translucent && !surface.InnerLight)
            {
                mat.mainTexture = tex;
                mat.renderQueue = surface.OverlayQueue;
                return mat;
            }
            string slot = translucent ? "_MainTex" : ColorSlot(mat);
            if (translucent) mat.renderQueue=surface.OverlayQueue;
            mat.SetTexture(slot, tex);
            mat.SetTextureScale(slot, Vector2.one);
            mat.SetTextureOffset(slot, Vector2.zero);
            if ((field || fitView!=null) && slot == "_MainTex")
                foreach (string property in new[] { "_MaskTex", "_BumpTex", "_ComplexTex" })
                    if (mat.HasProperty(property)) mat.SetTexture(property, null);
            Texture2D Map(TrinityTexture source,bool linear)
            {
                var image=Own(new Texture2D(source.Width,source.Height,TextureFormat.RGBA32,true,linear));
                var rgba=new byte[source.Pixels.Length];
                int stride=source.Width*4;
                for (int y=0;y<source.Height;y++)
                    Buffer.BlockCopy(source.Pixels,y*stride,rgba,(source.Height-1-y)*stride,stride);
                image.SetPixelData(rgba,0);
                image.Apply(true,true);
                return image;
            }
            if (surface.IrisSources!=null && data.Colors.ContainsKey(surface.IrisSources[0]) && mat.HasProperty("_L1Col0Tex"))
            {
                string iris=surface.IrisSources[0];
                var image=Map(data.Colors[iris],false);
                var address=data.Model.Surfaces[iris].Maps["BaseColorMap"];
                image.wrapModeU=Address(address.U);
                image.wrapModeV=Address(address.V);
                mat.EnableKeyword("USE_LAYER1");
                mat.SetTexture("_L1Col0Tex",image);
                mat.SetTextureScale("_L1Col0Tex",Vector2.one);
                mat.SetTextureOffset("_L1Col0Tex",Vector2.zero);
                mat.SetFloat("_Layer1Enable",1);
                mat.SetFloat("_Layer1UvIndex",1);
                // Eyes draw the iris under the eye sheet at full strength; a Switch body layer keeps its material's.
                mat.SetFloat("_Layer1OverLerpValue",surface.Scalars.GetValueOrDefault("Layer1OverLerpValue",1));
                mat.SetFloat("_SwitchPriority",surface.Scalars.GetValueOrDefault("SwitchPriority",1));
                mat.SetColor("_L1ConstantColorSd0",mat.GetColor("_ConstantColorSd0"));
            }
            else if (data.Colors.TryGetValue(TrinityBattleModel.LidOf+name,out var lid)) Lid(name,surface,mat,slot,color,lid,Map);
            if (surface.ColorTransform!=null && (signatureChannels || surface.IrisSources!=null ||
                AllMotions.Any(m=>m.ColorTranslation.ContainsKey(name)) ||
                loops!=null && loops.Any(m=>m!=null && m.ColorTranslation.ContainsKey(name))))
                animatedMaps.Add((name,mat,slot,surface.IrisSources));
            if (mat.HasProperty("_EmissionMaskTex") && data.Colors.TryGetValue("EmissionMask:"+name,out var mask))
            {
                mat.SetTexture("_EmissionMaskTex",Map(mask,true));
                mat.SetFloat("_EmissionMaskUse",1);
                mat.SetFloat("_EmissionScale",1);
                mat.SetFloat("_EmissionMaskVal",surface.Scalars.GetValueOrDefault("EmissionMaskVal",1));
            }
            if (data.Colors.TryGetValue("LightInset:"+name,out var inset) && PanelShader())
            {
                var tint=surface.Colors["EmissionColorLayer5"];
                var gain=surface.Scalars["EmissionIntensityLayer5"];
                var pass=Own(new Material(panelShader){name=name+" inset",renderQueue=3003});
                pass.SetTexture("_PanelMask",Map(inset,true));
                pass.SetVector("_PanelCell",new Vector4(0,0,0,-1));
                pass.SetVector("_PanelMotion",new Vector4((float)tint[0],(float)tint[1],(float)tint[2],0)*gain);
                pass.SetVector("_PanelFresnel",Vector4.zero);
                pass.SetVector("_PanelRim",Vector4.zero);
                pass.SetVector("_PanelEdge",Vector4.zero);
                insetLights.Add(name,pass);
            }
            if (data.Colors.TryGetValue("LightLayers:"+name,out var layers) && PanelShader())
            {
                Color Tint(string key)=>surface.Colors.TryGetValue(key,out var c)
                    ? new Color((float)c[0],(float)c[1],(float)c[2]) : Color.clear;
                var inlay=Own(new Material(panelShader){name=name+" emission",renderQueue=3002});
                inlay.SetTexture("_PanelMask",Map(layers,true));
                inlay.SetVector("_PanelCell",new Vector4(0,0,0,-1));
                var sources=Enumerable.Range(1,4).Select(i=>("EmissionIntensityLayer"+i,Tint("BaseColorLayer"+i),Tint("EmissionColorLayer"+i),
                    surface.Scalars.GetValueOrDefault("EmissionIntensityLayer"+i))).ToArray();
                layerLights.Add((inlay,name,sources));
                for (int i=0;i<4;i++) inlay.SetVector(LayerSlots[i],LayerLight(sources[i].Item2,sources[i].Item3,sources[i].Item4));
                panelLights.Add(name,inlay);
            }
            else if (data.Colors.TryGetValue("Panel:"+name,out var panel))
            {
                bool secondary=data.Model.Parts.Any(p=>p.Material==name && p.DetailUV!=null);
                Material light=null;
                if (secondary && SourceMap("ParallaxMap") is { } height &&
                    SourceMap("InsideEmissionParallaxIntensityMap") is { } intensityMap && PanelShader())
                {
                    float Param(string key,float fallback=0)=>surface.Scalars.GetValueOrDefault(key,fallback);
                    float Inner(string key,float fallback=0)=>Param("InsideEmissionParallax"+key,fallback);
                    light=Own(new Material(panelShader){ name=name+" panel",renderQueue=translucent ? 3005 : 3002 });
                    light.SetTexture("_PanelLight",Map(intensityMap,true));
                    light.SetTexture("_PanelHeight",Map(height,true));
                    light.SetTexture("_PanelMask",Map(data.Colors["EmissionMask:"+name],true));
                    light.SetVector("_PanelCell",new Vector4(Inner("IntensityMapLatticeU",1),Inner("IntensityMapLatticeV",1),
                        Inner("IntensityMapRangeAvoidEdge")*.01f,Inner("Intensity",1)));
                    light.SetVector("_PanelMotion",new Vector4(0,0,Inner("Height"),Inner("Offset")));
                    light.SetVector("_PanelFresnel",new Vector4(Inner("F0",1),Inner("F90"),1,0));
                    light.SetVector("_PanelEdge",new Vector4(Param("EmissionRimF0"),Param("EmissionRimF90"),
                        Param("EmissionRimThreshold"),Param("EmissionRimCurve")));
                    if (surface.Colors.TryGetValue("EmissionRimColor",out var rim))
                        light.SetVector("_PanelRim",new Vector4((float)rim[0],(float)rim[1],(float)rim[2],Param("EmissionRimRate")));
                    panelLights.Add(name,light);
                    if (!translucent)
                    {
                        mat.DisableKeyword("USE_LAYER1");
                        mat.SetFloat("_Layer1Enable",0);
                    }
                }
                else if (mat.HasProperty("_L1Col0Tex"))
                {
                    // Older prepared models have only the baked layer.
                    mat.EnableKeyword("USE_LAYER1");
                    mat.SetTexture("_L1Col0Tex",Map(panel,false));
                    mat.SetTextureScale("_L1Col0Tex",Vector2.one);
                    mat.SetTextureOffset("_L1Col0Tex",Vector2.zero);
                    mat.SetFloat("_Layer1Enable",1);
                    mat.SetFloat("_Layer1UvIndex",secondary ? 1 : 0);
                    mat.SetFloat("_Layer1OverLerpValue",1);
                    mat.SetFloat("_Layer1BaseU",0);
                    mat.SetFloat("_Layer1BaseV",0);
                    mat.SetColor("_L1ConstantColorSd0",Color.white);
                }
                if (panelLoops!=null && panelLoops.TryGetValue(name,out var loop))
                    panels.Add((mat,light,loop));
            }
            else if (data.Colors.ContainsKey("EmissionMask:"+name) && panelLoops!=null &&
                panelLoops.TryGetValue(name,out var pulse)) panels.Add((mat,null,pulse));
            if (translucent) return mat;
            if (surface.Colors.TryGetValue("L1AddColor0",out var additive))
            {
                if (!mat.HasProperty("_L1AddColor0") || !mat.HasProperty("_L1AddColor0Val"))
                    throw new InvalidDataException("Missing additive signature shader inputs");
                mat.SetVector("_L1AddColor0",new Vector4((float)additive[0],(float)additive[1],(float)additive[2],1));
                mat.SetFloat("_L1AddColor0Val",surface.Scalars["L1AddColor0Val"]);
            }
            foreach (string key in new[]{"EmissionMaskVal","SphereMapColorVal","Layer1OverLerpValue","L1AddColor0Val","ConstantAlpha"})
                if (mat.HasProperty("_"+key) && (signatureChannels && surface.Scalars.ContainsKey(key)
                    || AllMotions.Any(m=>m.Scalars.ContainsKey((name,key)))
                    || loops!=null && loops.Any(m=>m!=null && m.Scalars.ContainsKey((name,key)))))
                    animatedValues.Add((name,key,mat,mat.GetFloat("_"+key)));
            TrinityTexture SourceMap(string key) => surface.Maps.TryGetValue(key,out var input)
                && data.Effects.TryGetValue(input.File,out var image) ? image : null;
            var ao=SourceMap("AOMap") ?? SourceMap("OcclusionMap");
            if (mat.HasProperty("_AmbientTex") && ao!=null)
                mat.SetTexture("_AmbientTex",Map(ao.SurfaceMap(false),true));
            else if (mat.HasProperty("_AmbientTex") && data.Colors.TryGetValue("Ambient:"+name,out var ambient))
                mat.SetTexture("_AmbientTex",Map(ambient,true));
            else if (mat.HasProperty("_AmbientTex"))
            {
                // Mitake weights specular by 1 - ambient.g. White blocks it.
                if (!openAmbient)
                {
                    openAmbient = Own(new Texture2D(1,1,TextureFormat.RGBA32,false,true));
                    openAmbient.SetPixel(0,0,new Color32(0,0,128,255));
                    openAmbient.Apply(false,true);
                }
                mat.SetTexture("_AmbientTex",openAmbient);
            }
            if (mat.HasProperty("_NormalMapTex") && SourceMap("NormalMap") is { } tangent)
            {
                mat.SetTexture("_NormalMapTex",Map(tangent.SurfaceMap(true),true));
                surface.Colors.TryGetValue("UVScaleOffset",out var col);
                surface.Colors.TryGetValue("UVScaleOffsetNormal",out var norm);
                norm ??= col;
                float Ratio(int axis) => col?[axis]==0 ? 1 : (float)((norm?[axis] ?? 1)/(col?[axis] ?? 1));
                float Shift(int axis) => (float)(((col?[axis+2] ?? 0)-(norm?[axis+2] ?? 0))*(norm?[axis] ?? 1));
                mat.SetTextureScale("_NormalMapTex",new Vector2(Ratio(0),Ratio(1)));
                mat.SetTextureOffset("_NormalMapTex",new Vector2(Shift(0),Shift(1)));
            }
            else if (mat.HasProperty("_NormalMapTex") && data.Colors.TryGetValue("NormalMap:"+name,out var normal))
            {
                var st=surface.Scalars;
                mat.SetTexture("_NormalMapTex",Map(normal,true));
                mat.SetTextureScale("_NormalMapTex",new Vector2(st["NormalU"],st["NormalV"]));
                mat.SetTextureOffset("_NormalMapTex",new Vector2(st["NormalX"],st["NormalY"]));
            }
            if (mat.HasProperty("_SphereMapTex") && (SourceMap("MetallicMap")?.IsMetal()==true ||
                (data.Probe.Length==0 && TrinityBattleModel.LayerMetal(surface,SourceMap("LayerMaskMap")))) && MetalSphere())
            {
                mat.SetTexture("_SphereMapTex",metalSphere);
                mat.SetColor("_SphereMapColor",new Color(.808f,.808f,.808f));
                mat.SetFloat("_SphereMapColorVal",1);
                mat.SetFloat("_SphereMaskEnable",0);
                mat.DisableKeyword("USE_SPHEREMASK_TEX");
            }
            else if (mat.HasProperty("_SphereMapTex") && data.Colors.TryGetValue("SphereMap:"+name,out var sphere))
            {
                var env=Map(sphere,false);
                env.wrapMode=TextureWrapMode.Clamp;
                mat.SetTexture("_SphereMapTex",env);
                mat.SetColor("_SphereMapColor",Color.white);
                mat.SetFloat("_SphereMapColorVal",surface.Scalars.GetValueOrDefault("SphereMapColorVal",1f));
                mat.SetFloat("_SphereMaskEnable",0);
                mat.DisableKeyword("USE_SPHEREMASK_TEX");
                if (species==658 && form==2 && name=="BodyAPowalenNon")
                {
                    var tint=new Color(.777f,.864f,.941f);
                    mat.SetColor("_ConstantColorSd0",tint);
                    mat.SetColor("_L1ConstantColorSd0",tint);
                    tex.wrapMode=TextureWrapMode.Repeat;
                    water=mat;
                }
            }
            return mat;
        }

        readonly List<(int vertex, Vector3 rest, Vector3 normal, Vector2 uv, float height, TrinityTexture map)> flames = new();
        readonly List<(Material material, string name, string key, Color color, Color diffuse, float strength)> lights = new();
        // The lit battle material has no displacement input. Sample the
        // local mask on the deforming mesh and on its unlit colour surface.
        sealed class FlameSurface
        {
            readonly Texture2D image;
            readonly TrinityTexture mask;
            readonly byte[] source, pixels;
            readonly int width, height;

            public FlameSurface(Texture2D image, byte[] colors, TrinityTexture mask)
            {
                this.image = image;
                source = colors;
                this.mask = mask;
                width = image.width;
                height = image.height;
                pixels = new byte[colors.Length];
            }

            public void Update(float scroll, float light)
            {
                int row = (int)(scroll * mask.Height);
                for (int y = 0; y < height; y++)
                {
                    int sample = (row + mask.Height - 1 - y * mask.Height / height) % mask.Height;
                    for (int x = 0; x < width; x++)
                    {
                        int i = 4 * (y * width + x);
                        float wave = mask.Pixels[(sample*mask.Width + x*mask.Width/width)*4] / 255f;
                        float hot = Mathf.Clamp01(.1f + wave * .8f + light * .65f);
                        for (int c = 0; c < 3; c++)
                            pixels[i+c] = (byte)(source[i+c] + (255 - source[i+c]) * hot);
                        pixels[i+3] = source[i+3];
                    }
                }
                image.SetPixelData(pixels, 0);
                image.Apply(true);
            }
        }

        // Mega Charizard X's flames burn white-hot in a blue glow. In every other fire the map only moves the mesh, and the
        // surface keeps its colours: Skeledirge's orange flames were pale and mint green.
        bool BlueFire => species==6 && form==1;

        readonly List<FlameSurface> fireTextures = new();
        Vector3[] deformed;
        float flowTime;
        readonly List<(Transform node, float radius)> embers = new();

        void FlameLight(List<BoneWeight> weightsForGlow)
        {
            // Follow the flame rig even after control returns to battle.
            // Three crossed soft discs keep the falloff visible from both
            // battle cameras without changing the source flame silhouette.
            const int side = 64;
            var glow = Own(new Texture2D(side, side, TextureFormat.RGBA32, false));
            var pixels = new Color32[side*side];
            for (int i = 0; i < pixels.Length; i++)
            {
                float x = (i%side + .5f)*2/side-1, y = (i/side + .5f)*2/side-1;
                float r = x*x + y*y;
                pixels[i] = new Color(.28f,.87f,1,.14f*Mathf.Exp(-5*r)*Mathf.Clamp01(1-r));
            }
            glow.SetPixels32(pixels);
            glow.Apply(false, true);
            var light = Own(new Material(Shader.Find("UI/Default")) { mainTexture = glow, renderQueue = 3004 });
            var mesh = Own(new Mesh());
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var indices = new List<int>();
            foreach (var rotation in new[] { Quaternion.identity, Quaternion.Euler(90,0,0), Quaternion.Euler(0,90,0) })
            {
                int n = vertices.Count;
                foreach (var corner in new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right })
                {
                    vertices.Add(rotation * (Vector3)(corner - Vector2.one*.5f));
                    uv.Add(corner);
                }
                indices.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
            }
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(indices,0);
            var joints = new HashSet<int>();
            foreach (var fire in flames)
                joints.Add(weightsForGlow[fire.vertex].boneIndex0);
            foreach (int index in joints)
            {
                var joint = rig[index];
                if (joint.name.IndexOf("feeler", StringComparison.Ordinal) < 0) continue;
                var go = Own(new GameObject("Flame light", typeof(MeshFilter), typeof(MeshRenderer)));
                go.layer = skin.gameObject.layer;
                go.transform.SetParent(joint, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = light;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                embers.Add((go.transform, joint.name.StartsWith("feeler_", StringComparison.Ordinal) ? .63f : .4f));
            }
        }

        // The layer channels encode separate luminous regions. Draw only the
        // masked triangles over the shaded skin with the same bone weights.
        void AddLights(string name, int[] triangles, List<Material> parts, List<int[]> indices,
            Dictionary<(string, int), Material> cache)
        {
            var surface = data.Model.Surfaces[name];
            if (!surface.Maps.TryGetValue("LayerMaskMap", out var slot) ||
                !data.Effects.TryGetValue(slot.File, out var mask)) return;
            bool transparent = surface.Transparent;
            // A dedicated UV stream carries the fifth layer on the incandescent
            // inset. Single-UV materials use the residual body mask instead.
            int channels = data.Model.Parts.Any(p=>p.Material==name && p.DetailUV!=null) ? 4 : 5;
            // The first four layers have the source's own pass (layerLights). Drawn here as well, they would shine twice.
            for (int channel = layerLights.Any(l=>l.name==name) ? 4 : 0; channel < channels; channel++)
            {
                string parameter = "EmissionIntensityLayer" + (channel + 1);
                surface.Scalars.TryGetValue(parameter, out float strength);
                if ((strength <= 0 && !data.Lighting.Values.Any(clip=>clip.Has(name,parameter)) &&
                     !data.MoveLighting.Values.Any(clip=>clip.Has(name,parameter))) ||
                    !surface.Colors.TryGetValue("EmissionColorLayer" + (channel + 1), out var rgb)) continue;
                if (!cache.TryGetValue((name,channel), out var mat))
                {
                    var texture = Own(new Texture2D(mask.Width, mask.Height, TextureFormat.RGBA32, true));
                    var pixels = new Color32[mask.Width * mask.Height];
                    var alpha = transparent ? data.Colors[name] : null;
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        byte weight = TrinityBattleModel.EmissionMask(mask.Pixels,i,channel);
                        if (alpha != null)
                        {
                            int x = i%mask.Width*alpha.Width/mask.Width;
                            int y = i/mask.Width*alpha.Height/mask.Height;
                            weight = (byte)((weight*alpha.Pixels[(y*alpha.Width+x)*4+3]+127)/255);
                        }
                        pixels[(mask.Height-1-i/mask.Width)*mask.Width+i%mask.Width] =
                            new Color32(255,255,255,weight);
                    }
                    texture.SetPixels32(pixels);
                    texture.wrapModeU = Address(slot.U);
                    texture.wrapModeV = Address(slot.V);
                    texture.Apply(true, true);
                    mat = Own(new Material(Shader.Find("UI/Default")) { mainTexture = texture, renderQueue = transparent ? 3006 : 3002 });
                    var color = new Color((float)rgb[0], (float)rgb[1], (float)rgb[2]).gamma;
                    // Emission adds to the light reflected by the enamel.
                    // Replacing it with the emission colour loses the blue
                    // component of the pale yellow and darkens the white belly.
                    Color diffuse=Color.clear;
                    if (species==382 && surface.Colors.TryGetValue("BaseColorLayer"+(channel+1),out var baseRgb))
                        diffuse=new Color((float)baseRgb[0],(float)baseRgb[1],(float)baseRgb[2]);
                    lights.Add((mat, name, parameter, color, diffuse, strength));
                    cache.Add((name,channel), mat);
                }
                indices.Add(triangles);
                parts.Add(mat);
            }
        }

        SkinnedMeshRenderer silhouette;
        Texture2D openAmbient;
        Material water;
        float waterV;
        readonly Dictionary<int,(string shape,int[] faces)> visibility=new();
        readonly HashSet<int> suppressed=new();

        readonly List<(string name,Material material,string slot,string[] irises)> animatedMaps=new();

        readonly List<(Material material,string slot)> eyeSheets=new();

        // An eye's lid picture (TrinityTexture.Lid) lies over it, in the battle shader's second layer. Its place in the clips is absolute;
        // scale and shift turn the eye's own coordinates, which hold the eye picture's place already, into the lid's.
        readonly List<(string name,bool upper,Material material,Vector2 scale,Func<float,float,Vector2> shift,Vector2 rest)> lids=new();

        void Lid(string name,TrinityModel.Surface surface,Material mat,string slot,TrinityTexture color,TrinityTexture lid,Func<TrinityTexture,bool,Texture2D> map)
        {
            surface.OneLid(out string key,out _,out string place);
            surface.Colors.TryGetValue("UVScaleOffset",out var own);
            surface.Colors.TryGetValue(place,out var at);
            float Of(double[] v,int i)=>(float)(v?[i] ?? (i<2 ? 1 : 0));
            if (Of(own,0)==0 || Of(own,1)==0) return;
            var size=new Vector2(Of(at,0),Of(at,1));
            var scale=new Vector2(size.x/Of(own,0),size.y/Of(own,1));
            Vector2 Shift(float u,float v)=>new((Of(own,2)-.5f+u)*size.x+.5f,(Of(own,3)-.5f-v)*size.y+.5f);
            var rest=Shift(Of(at,2),Of(at,3));
            var address=surface.Maps[key];
            if (mat.HasProperty("_L1Col0Tex"))
            {
                var image=map(lid,false);
                image.wrapModeU=Address(address.U);
                image.wrapModeV=Address(address.V);
                mat.EnableKeyword("USE_LAYER1");
                mat.SetTexture("_L1Col0Tex",image);
                mat.SetTextureScale("_L1Col0Tex",scale);
                mat.SetTextureOffset("_L1Col0Tex",rest);
                mat.SetFloat("_Layer1Enable",1);
                mat.SetFloat("_Layer1UvIndex",0);
                mat.SetFloat("_Layer1OverLerpValue",1);
                mat.SetFloat("_SwitchPriority",0);
                mat.SetFloat("_Layer1BaseU",0);
                mat.SetFloat("_Layer1BaseV",0);
                mat.SetColor("_L1ConstantColorSd0",mat.GetColor("_ConstantColorSd0"));
                lids.Add((name,place=="UVScaleOffset3",mat,scale,Shift,rest));
                return;
            }
            // The field's simpler shader has no second layer: there the eye keeps the lid's place at rest.
            var flat=map(color.Under(lid,(u,v)=>(u*scale.x+rest.x,v*scale.y+rest.y),address.U,address.V),false);
            var had=mat.GetTexture(slot);
            flat.wrapModeU=had.wrapModeU;
            flat.wrapModeV=had.wrapModeV;
            mat.SetTexture(slot,flat);
        }

        void SampleLids(TrinityBattleModel.MaterialClip clip,float frame,float eyeFrame)
        {
            if (lids.Count==0) return;
            TrinityBattleModel.MaterialClip blink=null;
            if (eyeFrame>=0) data.Lighting.TryGetValue(Role.Eyes,out blink);
            foreach (var (name,upper,material,_,shift,rest) in lids)
                material.SetTextureOffset("_L1Col0Tex",blink!=null && blink.TryLid(name,upper,eyeFrame,out float u,out float v) ||
                    clip!=null && clip.TryLid(name,upper,frame,out u,out v) ? shift(u,v) : rest);
        }
        readonly List<(string name,Material material)> effectMaps=new();
        readonly List<(string name,string key,Material material,float rest)> animatedValues=new();

        void SampleMaps(TrinityMotion motion,int frame,TrinityMotion eyes,int eyeFrame)
        {
            if (prismMaterials.Count>0) SamplePrism(motion,frame);
            SamplePrograms(motion,frame,eyes,eyeFrame);
            // Unit zero is already baked into the vertex UVs. Apply only the
            // change from rest, in the scaled and vertically flipped UV space.
            Vector2 Shift(string name)
            {
                var source=motion;
                int index=frame;
                if (eyes!=null && name.IndexOf("eye",StringComparison.OrdinalIgnoreCase)>=0 &&
                    eyes.ColorTranslation.ContainsKey(name))
                {
                    source=eyes;
                    index=eyeFrame;
                }
                if (!source.ColorTranslation.TryGetValue(name,out var keys)) return Vector2.zero;
                var t=data.Model.Surfaces[name].ColorTransform;
                float x=keys.u[index]-t[3], y=keys.v[index]-t[4];
                float c=Mathf.Cos(t[2]),s=Mathf.Sin(t[2]);
                return new Vector2(t[0]*(x*c-y*s),-t[1]*(x*s+y*c));
            }
            foreach (var (name,key,material,rest) in animatedValues)
                material.SetFloat("_"+key,motion.Scalars.TryGetValue((name,key),out var values) ? values[frame] : rest);
            foreach (var (name,mat,slot,irises) in animatedMaps)
            {
                var delta=Shift(name);
                if (mat.HasProperty("_ColorBaseU"))
                {
                    mat.SetFloat("_ColorBaseU",delta.x);
                    mat.SetFloat("_ColorBaseV",delta.y);
                }
                else mat.SetTextureOffset(slot,delta);
                if (irises==null || !mat.HasProperty("_Layer1BaseU")) continue;
                var layer=Vector2.zero;
                foreach (string iris in irises) layer+=Shift(iris);
                mat.SetFloat("_Layer1BaseU",layer.x/irises.Length);
                mat.SetFloat("_Layer1BaseV",layer.y/irises.Length);
            }
        }

        void SampleVisibility(TrinityMotion motion,int frame)
        {
            string maskOff=null;
            if (species==1017 && !field && TryGetComponent<PcTeraCrown>(out var crown) && crown.host)
                maskOff=crown.host.MaskOffShape;
            foreach (var item in visibility)
            {
                int index=item.Key;
                int at=frame;
                // (every Minior file holds its shell and its core, every Morpeko file both faces: there the idle always says which)
                TrinityMotion idle=null;
                data?.Motions.TryGetValue(Role.Wait,out idle);
                var bits=motion.ShapeBits(item.Value.shape,idle,data!=null && data.IsPackedModel && species is not (774 or 877),ref at);
                bool hide=item.Value.shape==maskOff || bits!=null && (bits[at>>3] & (1<<(at&7)))==0;
                if (!(hide ? suppressed.Add(index) : suppressed.Remove(index))) continue;
                var faces=hide ? Array.Empty<int>() : item.Value.faces;
                skin.sharedMesh.SetTriangles(faces,index,false);
                ShellFaces?.Invoke(index,faces);
                if (silhouette && silhouette.sharedMesh!=skin.sharedMesh) silhouette.sharedMesh.SetTriangles(faces,index,false);
            }
        }

        Dictionary<string,TrinityBattleModel.PanelLoop> panelLoops;
        readonly List<(Material material,Material light,TrinityBattleModel.PanelLoop loop)> panels=new();
        double panelTime;
        Material white;
        float reveal;
        Color moveColor;
        internal void MoveColor(Color color) => moveColor=color;

        // The tint shell: a copy of the skinned mesh just outside the shaded skin, alpha-blended over it.
        void Silhouette()
        {
            if (!silhouette)
            {
                var go = Own(new GameObject("Reveal light"));
                go.layer = skin.gameObject.layer;
                go.transform.SetParent(skin.transform, false);
                silhouette = go.AddComponent<SkinnedMeshRenderer>();
                silhouette.rootBone = skin.rootBone;
                silhouette.bones = skin.bones;
                // Keep the blend surface just outside the shaded skin.
                // Coincident triangles flicker during the zoom.
                var shell = Own(Instantiate(skin.sharedMesh));
                var points = shell.vertices;
                var normals = shell.normals;
                for (int i = 0; i < points.Length; i++)
                    points[i] += normals[i] * .004f;
                shell.vertices = points;
                silhouette.sharedMesh = shell;
                silhouette.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                silhouette.receiveShadows = false;
                white = Own(new Material(Shader.Find("UI/Default")) { renderQueue = 3070 });
                silhouette.sharedMaterials = Enumerable.Repeat(white, skin.sharedMesh.subMeshCount).ToArray();
            }
            silhouette.enabled = true;
        }

        // Ultra Sun's actor colour (Z cut code 22, a shader colour): rgb mixed over the
        // shaded model by a, on the 3DS's display-encoded values. That is exactly the alpha-blended shell over the gamma
        // battle target, so the colour goes on as it is (no linear fit as for Violet's ObjectBlendColor). The Z cut
        // poses a signature owner itself (LateUpdate is idle while zPlaying), so the shell is set at once there; the type
        // cuts leave the model's own LateUpdate running, which draws it. The cut calls this every frame; a = 0 hides it.
        internal void UltraColor(Color color)
        {
            ultraColor=color;
            if (!zPlaying || !skin) return;
            ultraColor=default;
            if (!(color.a>0)) { if (silhouette) silhouette.enabled=false; return; }
            Silhouette();
            white.color=UltraShell(color);
        }
        Color ultraColor;
        static Color UltraShell(Color c) => new(Mathf.Clamp01(c.r),Mathf.Clamp01(c.g),Mathf.Clamp01(c.b),Mathf.Clamp01(c.a));
        public void RevealLight(float intensity) => reveal = intensity;

        void AnimateSurfaces(Role role, float frame,TrinityMotion activeTake,float eyeFrame=-1)
        {
            foreach (var (material,light,loop) in panels)
            {
                var key=loop.Sample(panelTime);
                if (material.HasProperty("_EmissionMaskVal")) material.SetFloat("_EmissionMaskVal",key.Emission);
                else if (light) material.color=new Color(1,1,1,key.Fade);
                if (light)
                {
                    var motion=light.GetVector("_PanelMotion");
                    motion.x=key.U;
                    motion.y=key.V;
                    if (!float.IsNaN(key.Height)) motion.z=key.Height;
                    light.SetVector("_PanelMotion",motion);
                    var fresnel=light.GetVector("_PanelFresnel");
                    fresnel.z=key.Fade;
                    light.SetVector("_PanelFresnel",fresnel);
                    continue;
                }
                if (!material.IsKeywordEnabled("USE_LAYER1")) continue;
                material.SetFloat("_Layer1OverLerpValue",key.Fade);
                material.SetFloat("_Layer1BaseU",key.U);
                material.SetFloat("_Layer1BaseV",key.V);
            }
            panelTime+=Time.deltaTime;
            ((UsingMoveClips || faintRole.HasValue) && data.MoveMotions.ContainsKey(role) ? data.MoveLighting : data.Lighting).TryGetValue(role, out var clip);
            if (activeTake.VariantLighting is { } lightTrack) clip=lightTrack;
            SampleLids(clip,frame,eyeFrame);
            foreach (var (name,material) in effectMaps)
            {
                var (u,v)=clip?.EffectAtlas(name,frame) ?? (0f,0f);
                material.mainTextureOffset=new Vector2(u,-v);
            }
            foreach (var (material,name,layers) in layerLights)
                for (int i=0;i<layers.Length;i++)
                {
                    var layer=layers[i];
                    float strength=clip?.Sample(name,layer.key,frame,layer.strength) ?? layer.strength;
                    material.SetVector(LayerSlots[i],LayerLight(layer.diffuse,layer.light,strength));
                }
            foreach (var light in lights)
            {
                float value = clip?.Sample(light.name, light.key, frame, light.strength) ?? light.strength;
                // The battle target is gamma LDR. Expose emission before
                // clamping so the hottest channels reach white first.
                var color = light.color * Mathf.Max(1, value);
                if (light.diffuse.a>0)
                    color=(light.diffuse+light.color.linear*Mathf.Max(0,value)).gamma;
                color.a = Mathf.Clamp01(value);
                light.material.color = color;
            }
            if (inclusions)
            {
                // The clip keys intensity, but leaves the scroll speed to the
                // original shader. Approximate its rate independently of FPS.
                float heat = clip?.Sample(inclusionSurface,"EmissionIntensityLayer5",frame,1) ?? 1;
                flowOffset = Mathf.Repeat(flowOffset + Time.deltaTime*.19f,1);
                inclusions.mainTextureOffset = new Vector2(0,flowOffset);
                inclusions.color = new Color(1,1,1,Mathf.Clamp01(.86f*heat));
            }
            if (deformed == null) return;
            flowTime = Mathf.Repeat(flowTime + Time.deltaTime * .76f, 1);
            float charge = role == Role.Appeal ? 1 - Mathf.SmoothStep(0, 1, frame / data.Motions[role].Frames) : 0;
            foreach (var fire in fireTextures) fire.Update(flowTime, charge);
            for (int i = 0; i < embers.Count; i++)
            {
                var light = embers[i];
                float pulse = Mathf.Sin(flowTime * 8*Mathf.PI + i*1.37f);
                light.node.localScale = Vector3.one * (light.radius * (1 + charge*.4f + .16f*pulse));
            }
            foreach (var point in flames)
            {
                var tex = point.map;
                int u = (int)(Mathf.Repeat(point.uv.x, 1) * tex.Width) % tex.Width;
                int v = (int)(Mathf.Repeat(point.uv.y + flowTime, 1) * tex.Height) % tex.Height;
                float noise = tex.Pixels[(v*tex.Width + u)*4]/255f;
                float pulse = tex.Pixels[((v + tex.Height/3) % tex.Height * tex.Width + u)*4]/255f;
                var ripple = point.normal * (noise - .18f) + Vector3.up * (.8f * (pulse - .25f));
                deformed[point.vertex] = point.rest + ripple * point.height;
            }
            skin.sharedMesh.vertices = deformed;
            ShellVertices?.Invoke(deformed);
        }

        // Field prefabs can use the simpler field material instead of the
        // layered battle shader. Keep the prefab's original lighting pass.
        internal readonly List<(int index,bool second)> CrystalParts=new();
        internal readonly List<int> MoveRimParts=new();
        internal event Action<int,int[]> ShellFaces;
        internal event Action<Vector3[]> ShellVertices;

        internal static string ColorSlot(Material mat)
        {
            foreach (string slot in new[] { "_Col0Tex", "_BaseMap", "_MainTex", "_ColorTex", "_ColTex" })
                if (mat.HasProperty(slot)) return slot;
            return null;
        }

        void Build()
        {
            var model = data.Model;
            // The GF action is opened at move selection time, after Build has
            // already registered its shader properties and extra mesh passes.
            signatureChannels=!field && NatDexMoveMedia.SignatureActions(species,form).Any();
            CrystalParts.Clear();
            MoveRimParts.Clear();
            BindPrism();
            BindPrograms();
            if (prismMaterials.Count>0) SamplePrism(data.Motions.GetValueOrDefault(Role.Wait),0);
            var root = locatorRoot = Own(new GameObject("Imported rig")).transform;
            root.SetParent(skin.transform.parent, false);
            if (!field && fitView==null)
            {
                battleShot=GetComponent<PcMegaSequence>();
                if (TryGetComponent<BattlerSize>(out var size)) root.localScale=Vector3.one*size.Growth;
            }
            rig = new Transform[model.Bones.Count];
            var bind = new Matrix4x4[rig.Length];
            segments=new Transform[rig.Length];
            var scaling=new bool[rig.Length];
            var motions=AllMotions.Concat(loops ?? Array.Empty<TrinityMotion>()).Where(m=>m!=null).ToArray();
            for (int i=0;i<rig.Length;i++)
            {
                var bone=model.Bones[i];
                var t=rig[i]=new GameObject(bone.Name).transform;
                t.SetParent(root,false);
                t.localScale=SafeScale(new Vector3((float)bone.Scale[0],(float)bone.Scale[1],(float)bone.Scale[2]));
                scaling[i]=t.localScale!=Vector3.one || motions.Any(m=>m.Bones.TryGetValue(bone.Name,out var tracks)
                    && tracks[0] is { UnitScale:false });
            }
            for (int i=0;i<rig.Length;i++)
            {
                var bone=model.Bones[i];
                var parent=bone.Parent<0 ? root : rig[bone.Parent];
                // Segment scale compensation: the parent's scale moves the
                // joint origin, but cancels before the child's rotation. A
                // separate transform preserves even non-uniform stretch.
                if (bone.Parent>=0 && scaling[bone.Parent])
                {
                    var segment=segments[i]=new GameObject("Segment").transform;
                    segment.SetParent(parent,false);
                    segment.localPosition=Position(bone.Translation);
                    segment.localScale=Reciprocal(parent.localScale);
                    rig[i].SetParent(segment,false);
                }
                else
                {
                    rig[i].SetParent(parent,false);
                    rig[i].localPosition=Position(bone.Translation);
                }
                rig[i].localRotation=Rotation(bone.Rotation);
            }
            for (int i = 0; i < rig.Length; i++)
            {
                // A battle entry can initialise at zero scale. Stay in model space.
                var local = Matrix4x4.identity;
                for (var t = rig[i]; t != root; t = t.parent)
                    local = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * local;
                bind[i] = local.inverse;
            }
            var template = skin.sharedMaterials.Where(m => m && ColorSlot(m) != null)
                .OrderByDescending(m => m.shader.name.Contains("StandardBump"))
                .ThenByDescending(m => m.name.EndsWith("BodyA", StringComparison.Ordinal)).First();
            var materials = moveMaterials;
            var parts = new List<Material>();
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var weights = new List<BoneWeight>();
            var uv = new List<Vector2>();
            bool IsPanel(TrinityModel.Part p)=>p.DetailUV!=null && data.Colors.ContainsKey("Panel:"+p.Material);
            var irisUV = model.Parts.Any(p=>p.IrisUV!=null || IsPanel(p) ||
                data.Colors.ContainsKey("LightInset:"+p.Material) || data.Colors.ContainsKey("LightLayers:"+p.Material)) ? new List<Vector2>() : null;
            var indices = new List<int[]>();
            var metals = new Dictionary<string,Material>();
            var lightMaterials = new Dictionary<(string, int), Material>();
            // Field controllers keep writing face and outfit property blocks to
            // the original material indices. Reserve those slots with no faces
            // so their overrides never land on the imported surfaces.
            if (field || fitView!=null)
                foreach (var material in skin.sharedMaterials)
                {
                    parts.Add(material);
                    indices.Add(Array.Empty<int>());
                }
            foreach (var part in model.Parts)
            {
                if (!materials.TryGetValue(part.Material, out var surface))
                    materials.Add(part.Material, surface = Surface(part.Material, template));
                parts.Add(surface);
                bool panelUV=IsPanel(part);
                var triangles = new int[part.Indices.Length];
                var remap = new Dictionary<int,int>();
                for (int j = 0; j < triangles.Length; ++j)
                {
                    int v = part.Indices[j];
                    if (!remap.TryGetValue(v, out int index))
                    {
                        remap.Add(v, index = points.Count);
                        var p = part.Position;
                        var n = part.Normal;
                        var vertex=new Vector3(-p[v*3],p[v*3+1],p[v*3+2])*.01f;
                        // Match the original converter's lens clearance.
                        if (model.Surfaces[part.Material].Screen)
                            vertex+=new Vector3(-n[v*3],n[v*3+1],n[v*3+2]).normalized*.004f;
                        points.Add(vertex);
                        normals.Add(new Vector3(-n[v*3],n[v*3+1],n[v*3+2]));
                        uv.Add(new Vector2(part.UV[2*v],1-part.UV[2*v+1]));
                        irisUV?.Add(panelUV ? new Vector2(part.DetailUV[2*v],part.DetailUV[2*v+1]) :
                            part.IrisUV==null ? Vector2.zero : new Vector2(part.IrisUV[2*v],1-part.IrisUV[2*v+1]));
                        int k = v*4;
                        var b = part.Joints;
                        var w = part.Weights;
                        weights.Add(new BoneWeight {
                            boneIndex0=b[k], boneIndex1=b[k+1], boneIndex2=b[k+2], boneIndex3=b[k+3],
                            weight0=w[k], weight1=w[k+1], weight2=w[k+2], weight3=w[k+3]
                        });
                    }
                    triangles[3*(j/3)+2-j%3] = index;
                }
                int firstSurface=indices.Count;
                var finish=model.Surfaces[part.Material];
                // Record only the source draw, before adding the coat and
                // emission copies of these same triangles below.
                if (!field && fitView==null && finish.MoveRim) MoveRimParts.Add(firstSurface);
                if (fitView==null &&
                    TeraMedia.BodyPass(finish.Shader,finish.EnableJewel,part.Material))
                    CrystalParts.Add((firstSurface,part.DetailUV!=null));
                indices.Add(triangles);
                if (!metals.TryGetValue(part.Material, out var metal))
                    metals.Add(part.Material, metal = Metal(part.Material));
                if (metal)
                {
                    var material = model.Surfaces[part.Material];
                    int layer = Enumerable.Range(1,5).OrderByDescending(j =>
                        material.Scalars.TryGetValue("MetallicLayer"+j,out float value) ? value : 0).First();
                    Color tint = Color.white;
                    if (material.Colors.TryGetValue("BaseColorLayer"+layer,out var rgb))
                        tint = new Color((float)rgb[0],(float)rgb[1],(float)rgb[2]);
                    bool conductor = material.Scalars.TryGetValue("MetallicLayer"+layer,out float metalness) && metalness > 0;
                    if (!conductor) tint = Color.clear;
                    material.Scalars.TryGetValue("RimLightIntensity",out float strength);
                    TrinityTexture rim = null;
                    if (material.Maps.TryGetValue("RimLightMaskMap",out var slot))
                        data.Effects.TryGetValue(slot.File,out rim);
                    // The strongest conductor need not cover most of the mesh.
                    // Sample the same ordered layers as the opacity map so the
                    // navy shell and pale inlays keep their own reflection hue.
                    TrinityTexture mask = null;
                    Color[] hues = null;
                    if (conductor && species is (382 or 384) &&
                        material.Maps.TryGetValue("LayerMaskMap",out var coatMap) &&
                        data.Effects.TryGetValue(coatMap.File,out mask))
                    {
                        hues = Enumerable.Repeat(tint,5).ToArray();
                        for (int c=0; c<5; c++)
                            if (material.Colors.TryGetValue("BaseColorLayer"+(c+1),out var color))
                                hues[c] = new Color((float)color[0],(float)color[1],(float)color[2]);
                    }
                    foreach (int i in remap.Values)
                    {
                        if (hues != null)
                        {
                            int x = (int)(Mathf.PingPong(uv[i].x,1)*(mask.Width-1));
                            int y = (int)(Mathf.Repeat(1-uv[i].y,1)*mask.Height) % mask.Height;
                            tint = hues[4];
                            for (int c=0; c<4; c++)
                                tint = Color.Lerp(tint,hues[c],mask.Pixels[(y*mask.Width+x)*4+c]/255f);
                        }
                        float amount = 0;
                        if (rim != null)
                        {
                            int u = (int)(Mathf.PingPong(uv[i].x,1)*(rim.Width-1));
                            int v = (int)(Mathf.Repeat(1-uv[i].y,1)*rim.Height) % rim.Height;
                            amount = strength*rim.Pixels[(v*rim.Width+u)*4]/255f;
                        }
                        armor.Add((i+remap.Count,points[i],normals[i],weights[i],tint,amount));
                    }
                    parts.Add(metal);
                }
                int start = indices.Count;
                AddLights(part.Material, triangles, parts, indices, lightMaterials);
                // Keep emission and metal off the opaque depth surface. Even the
                // same vertex can round differently in the two shader programs.
                int first = points.Count-remap.Count;
                int[] Overlay(float lift)
                {
                    int offset = points.Count-first;
                    for (int i = first; i < first+remap.Count; i++)
                    {
                        points.Add(points[i]+normals[i]*lift);
                        normals.Add(normals[i]);
                        weights.Add(weights[i]);
                        uv.Add(uv[i]);
                        irisUV?.Add(irisUV[i]);
                    }
                    return triangles.Select(i => i+offset).ToArray();
                }
                if (metal) indices.Insert(start++,Overlay(.002f));
                if (indices.Count > start)
                {
                    var glow = Overlay(.003f);
                    for (int j = start; j < indices.Count; j++) indices[j] = glow;
                }
                if (part.DetailUV != null && Inclusions(part.Material) is Material flow)
                {
                    int offset = points.Count-first;
                    indices.Add(Overlay(.005f));
                    parts.Add(flow);
                    foreach (var entry in remap)
                    {
                        int src = 2*entry.Key;
                        uv[entry.Value+offset] = new Vector2(part.DetailUV[src],part.DetailUV[src+1]);
                    }
                }
                if (insetLights.TryGetValue(part.Material,out var inset))
                {
                    int offset=points.Count-first;
                    indices.Add(part.DetailUV==null ? triangles : Overlay(0));
                    parts.Add(inset);
                    if (part.DetailUV!=null)
                        foreach (var entry in remap)
                            uv[entry.Value+offset]=new Vector2(part.DetailUV[2*entry.Key],part.DetailUV[2*entry.Key+1]);
                }
                if (panelLights.TryGetValue(part.Material,out var panelLight))
                {
                    indices.Add(triangles);
                    parts.Add(panelLight);
                }
                // Light, flow and reflection passes must disappear with the surface.
                if (!string.IsNullOrEmpty(part.Shape) && (species==1017 || signatureChannels || AllMotions.Any(m=>m.Visibility.ContainsKey(part.Shape))
                    || loops!=null && loops.Any(m=>m!=null && m.Visibility.ContainsKey(part.Shape))))
                    for (int j=firstSurface;j<indices.Count;j++) visibility.Add(j,(part.Shape,indices[j]));
                var descriptor = model.Surfaces[part.Material];
                if (descriptor.Maps.TryGetValue("DisplacementMap", out var map) &&
                    data.Effects.TryGetValue(map.File, out var displacement) &&
                    descriptor.Scalars.TryGetValue("DisplacementHeight", out float height))
                    foreach (int i in remap.Values)
                        flames.Add((i, points[i], normals[i], uv[i], height, displacement));
            }
            var mesh = Own(new Mesh());
            if (flames.Count != 0)
            {
                mesh.MarkDynamic();
                deformed = points.ToArray();
                if (BlueFire) FlameLight(weights);
            }
            if (points.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            if (armor.Count > 0)
            {
                LoadEnvironment();
                mesh.MarkDynamic();
                coating = Enumerable.Repeat((Color32)Color.white,points.Count).ToArray();
                foreach (var plate in armor) coating[plate.index] = new Color32(255,255,255,0);
                inverseBind = bind;
                pose = new Matrix4x4[bind.Length];
            }
            mesh.SetVertices(points);
            if (coating != null) mesh.SetColors(coating);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            if (irisUV!=null) mesh.SetUVs(1,irisUV);
            mesh.boneWeights = weights.ToArray();
            mesh.bindposes = bind;
            mesh.subMeshCount = indices.Count;
            for (int i = 0; i < indices.Count; i++) mesh.SetTriangles(indices[i],i);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            if (fitView!=null)
                MeasureIdle(points,weights,indices,bind,skin.sharedMesh.bounds.size);
            // Dondozo's 12 m keep the 3.5 m they have always had where the frame is fixed. Battles show it at real size.
            if (fixedFrame && species==977) MeasureIdle(points,weights,indices,bind,Vector3.zero,size=>
                root.localScale=Vector3.one*Mathf.Min(1,3.5f/Mathf.Max(.1f,size.z)));
            if (!field && fitView==null && CommanderSurface(form))
                PcMegaSequence.PrewarmOrderUp(form);
            originalMesh = skin.sharedMesh;
            originalMaterials = skin.sharedMaterials;
            originalRoot = skin.rootBone;
            originalBones = skin.bones;
            originalBounds = skin.localBounds;
            originalUpdate = skin.updateWhenOffscreen;
            // The imported mesh includes the accessory surfaces. Retire the
            // separate base-form meshes and give shadow copies the same pose.
            var transformation = GetComponent<PcMegaSequence>();
            foreach (var other in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (other == skin || other.transform.parent != skin.transform.parent) continue;
                if (other.sharedMesh != originalMesh)
                {
                    bool hidden = other.forceRenderingOff && !(transformation && transformation.ReleaseVisibility(other));
                    restore.Add(() => { if (other) other.forceRenderingOff = hidden; });
                    other.forceRenderingOff = true;
                    continue;
                }
                var bones = other.bones;
                var anchor = other.rootBone;
                var bounds = other.localBounds;
                var shadow = other.sharedMaterials;
                if (shadow.Length == 0) continue;
                restore.Add(() =>
                {
                    if (!other) return;
                    other.sharedMesh = originalMesh;
                    other.sharedMaterials = shadow;
                    other.bones = bones;
                    other.rootBone = anchor;
                    other.localBounds = bounds;
                });
                other.bones = rig;
                other.rootBone = root;
                other.sharedMesh = mesh;
                other.sharedMaterials = Enumerable.Repeat(shadow[0], parts.Count).ToArray();
                other.localBounds = mesh.bounds;
            }
            if (!field && fitView==null && form==0 && species is 963 or 964)
            {
                swimRoot=root;
                clearanceMesh=Own(new Mesh());
                clearancePoints=new List<Vector3>(mesh.vertexCount);
            }
            skin.bones = rig;
            skin.rootBone = root;
            skin.sharedMesh = mesh;
            skin.sharedMaterials = parts.ToArray();
            skin.localBounds = mesh.bounds;
            skin.updateWhenOffscreen = true;
        }

        void MeasureIdle(List<Vector3> points,List<BoneWeight> weights,List<int[]> faces,Matrix4x4[] bind,Vector3 donor,Action<Vector3> measured=null)
        {
            var idle=data.Motions[Role.Wait];
            var drawn=new HashSet<int>();
            for (int j=0;j<faces.Count;j++)
            {
                if (visibility.TryGetValue(j,out var item) && idle.Visibility.TryGetValue(item.shape,out var bits)
                    && (bits[0]&1)==0) continue;
                drawn.UnionWith(faces[j]);
            }
            var matrices=new Matrix4x4[rig.Length];
            var scales=new Vector3[rig.Length];
            var low=Vector3.positiveInfinity;
            var high=Vector3.negativeInfinity;
            var ways=Enumerable.Range(0,Sides).Select(i=>i*2*Mathf.PI/Sides).Select(a=>new Vector2(Mathf.Cos(a),Mathf.Sin(a))).ToArray();
            // Match idle_extent. Width and depth use the first drawn pose.
            // Vertical framing includes every other sample through the bob.
            for (int f=0;f<idle.Frames;f+=f==0 ? 1 : 2)
            {
                for (int i=0;i<rig.Length;i++)
                {
                    var bone=data.Model.Bones[i];
                    idle.Bones.TryGetValue(bone.Name,out var track);
                    var (pos,rot,scale)=SampleBone(bone,track,f);
                    scales[i]=SafeScale(scale);
                    var local=Matrix4x4.TRS(pos,rot,scales[i]);
                    if (segments[i])
                        local=Matrix4x4.TRS(pos,Quaternion.identity,Reciprocal(scales[bone.Parent]))
                            *Matrix4x4.TRS(Vector3.zero,rot,scales[i]);
                    matrices[i]=bone.Parent<0 ? local : matrices[bone.Parent]*local;
                }
                for (int i=0;i<rig.Length;i++) matrices[i]*=bind[i];
                foreach (int v in drawn)
                {
                    var b=weights[v];
                    // The reference excludes vertices whose blended linear
                    // transform has a geometric mean scale at or below 0.2.
                    Vector3 Column(int k) => matrices[b.boneIndex0].GetColumn(k)*b.weight0+
                        matrices[b.boneIndex1].GetColumn(k)*b.weight1+matrices[b.boneIndex2].GetColumn(k)*b.weight2+
                        matrices[b.boneIndex3].GetColumn(k)*b.weight3;
                    if (Mathf.Abs(Vector3.Dot(Column(0),Vector3.Cross(Column(1),Column(2))))<=.008f) continue;
                    var p=points[v];
                    var q=matrices[b.boneIndex0].MultiplyPoint3x4(p)*b.weight0+
                        matrices[b.boneIndex1].MultiplyPoint3x4(p)*b.weight1+
                        matrices[b.boneIndex2].MultiplyPoint3x4(p)*b.weight2+
                        matrices[b.boneIndex3].MultiplyPoint3x4(p)*b.weight3;
                    if (f==0)
                    {
                        low=Vector3.Min(low,q);
                        high=Vector3.Max(high,q);
                        for (int i=0;i<Sides;i++) reach[i]=Mathf.Max(reach[i],q.x*ways[i].x+q.z*ways[i].y);
                    }
                    else { low.y=Mathf.Min(low.y,q.y); high.y=Mathf.Max(high.y,q.y); }
                }
            }
            if (measured!=null)
            {
                if (low.x<=high.x) measured(high-low);
                return;
            }
            float Span(Vector3 v) => Mathf.Max(v.x,Mathf.Max(v.y,v.z));
            float extent=Span(high-low);
            if (extent>.001f && Span(donor)>0 && low.x<=high.x)
            {
                float ratio=Span(donor)/extent;
                framing=(ratio,low.y,high.y);
                fitView(ratio,low.y,high.y);
            }
        }

        static Role Motion(int animation) => animation switch
        {
            2 or 3 or 4 => Role.Land,
            5 or 6 or 7 or 11 or 12 or 13 or 14 or 15 or 16 => Role.Strike,
            8 or 9 or 10 or 17 or 18 or 19 or 20 => Role.Special,
            24 => Role.Damage,
            25 => Role.Down,
            26 => Role.Roar,
            _ => Role.Wait
        };

        readonly float[] vector = new float[4];
        TrinityMotion previousMotion;
        (Vector3 position, Quaternion rotation, Vector3 scale)[] outgoing;

        // The land reveal lingers near the peak of the appeal before the
        // forearms drop. Keep both the onset and the recovery at native speed.
        float AppealTime(float seconds)
        {
            seconds *= appealRate;
            if (appealSpeed != null)
            {
                // Integrate the authored speed intervals even on a frame that
                // crosses a cue boundary, then resume normal time.
                float frame = appealStart + 30*seconds;
                foreach (var cue in appealSpeed)
                    seconds += Mathf.Max(0,Mathf.Min(frame,cue.End)-Mathf.Max(appealStart,cue.Start))
                        * (cue.Scalar("Speed")-1)/30;
            }
            if (!holdRoar) return seconds;
            float t = Mathf.Clamp01((seconds-.7f)/2.35f);
            return seconds - 1.35f*t*t*(3-2*t);
        }

        (Vector3,Quaternion,Vector3) SampleBone(TrinityModel.Bone bone,TrinityMotion.Track[] channels,float sample)
        {
            var scale = new Vector3((float)bone.Scale[0],(float)bone.Scale[1],(float)bone.Scale[2]);
            var rotation = Rotation(bone.Rotation);
            var position = Position(bone.Translation);
            if (channels?[0] != null)
            {
                channels[0].Sample(sample, vector);
                scale = new Vector3(vector[0],vector[1],vector[2]);
            }
            if (channels?[1] != null)
            {
                channels[1].Sample(sample, vector);
                rotation = new Quaternion(vector[0],-vector[1],-vector[2],vector[3]);
            }
            if (channels?[2] != null && (!field || (bone.Parent >= 0 && bone.Name != "_")))
            {
                channels[2].Sample(sample, vector);
                position = new Vector3(-vector[0],vector[1],vector[2]) * data.MotionScale;
            }
            return (position,rotation,scale);
        }

        TrinityMotion[] zClips;
        Transform zRoot;
        Vector3 zPosition,zScale;
        Quaternion zRotation;
        bool zPlaying;

        internal void PrepareZ(Func<int,byte[]> read)
        {
            if (species!=800 || form!=3 || !skin || data==null || data.MotionScale!=.01f)
                throw new InvalidDataException("Z-Move needs the imported Ultra form");
            var clips=Enumerable.Range(5910,9).Select(id=>AlolaMotion.Read(read(id),data.Model)).ToArray();
            if (clips[0].Frames!=81 || clips[1].Frames!=181 || clips[2].Frames!=80 ||
                clips.Any(c=>!c.Bones.ContainsKey("Waist"))) throw new InvalidDataException("Invalid Z-Move motion");
            zClips=clips;
        }

        internal void StageZ(int tick,Vector3 origin,Quaternion facing,UltraEffects.ZCue action,float scale)
        {
            if (!zPlaying)
            {
                zRoot=rig[0].parent;
                zPosition=zRoot.localPosition;
                zRotation=zRoot.localRotation;
                zScale=zRoot.localScale;
                zPlaying=true;
            }
            bool intro=tick<240;
            var rotation=intro ? Quaternion.Euler(0,Mathf.Lerp(40,0,Mathf.InverseLerp(206,216,tick)),0) : Quaternion.identity;
            zRoot.SetPositionAndRotation(intro ? origin+facing*new Vector3(-.7f,.45f,2.7f) : origin,facing*rotation);
            var parentScale=zRoot.parent.lossyScale;
            zRoot.localScale=Reciprocal(parentScale)*scale;
            int index=action==null ? (intro ? 0 : tick<421 ? 1 : 2) : action.Args[1]-5910;
            var clip=zClips[index];
            int frame=action==null ? (intro ? tick%80 : tick<421 ? tick-240 : tick-421) : tick-500-action.Start;
            if (action!=null && action.Args[2]!=0) frame%=Math.Max(1,clip.Frames-1);
            SampleZ(clip,Math.Min(frame,clip.Frames-1));
        }

        // Ultra Sun's Z table: Mimikyu forms 0 and 1 (disguised and busted) both use
        // seqs 988/989; 990/991 belong to the Totem forms 2 and 3.
        internal int SignatureZVariant(int move) => UltraEffects.SignatureZVariant(move,species,form);

        internal TrinityModel SignatureZRig(int move)
        {
            var path=PcMods.ModFilePath($"Mega/Weather/zrig{move}_{species}_{form}.bin");
            if (!skin || data==null || string.IsNullOrEmpty(path))
                throw new InvalidDataException("Missing Z-Move owner rig");
            return AlolaModel.Load(File.ReadAllBytes(path));
        }

        internal TrinityMotion SignatureZMotion(TrinityModel source,byte[] bytes) =>
            AlolaMotion.Signature(bytes,source,data.Model,data.MotionScale);

        internal void SampleZ(TrinityMotion clip,int frame)
        {
            zPlaying=true;
            for (int i=0;i<rig.Length;i++)
            {
                var bone=data.Model.Bones[i];
                clip.Bones.TryGetValue(bone.Name,out var tracks);
                var (pos,rot,scale)=SampleBone(bone,tracks,frame);
                rig[i].localScale=SafeScale(scale);
                (segments[i] ? segments[i] : rig[i]).localPosition=pos;
                rig[i].localRotation=rot;
            }
            for (int i=0;i<segments.Length;i++)
                if (segments[i]) segments[i].localScale=Reciprocal(segments[i].parent.localScale);
            SampleVisibility(clip,frame);
            SampleMaps(clip,frame,null,-1);
        }

        internal void EndZ()
        {
            if (zPlaying && zRoot)
            {
                zRoot.SetLocalPositionAndRotation(zPosition,zRotation);
                zRoot.localScale=zScale;
            }
            zPlaying=false;
            zRoot=null;
            zClips=null;
        }

        Mesh clearanceMesh;
        List<Vector3> clearancePoints;
        Transform swimRoot;

        // The swimming clips dive through the water plane. A solid arena
        // needs clearance at the lowest skinned point, including during the
        // blend back to idle. Move the rig, its shadow and locators together.
        void ClearBattleFloor()
        {
            swimRoot.localPosition=Vector3.zero;
            skin.BakeMesh(clearanceMesh);
            clearanceMesh.GetVertices(clearancePoints);
            var local=swimRoot.parent.worldToLocalMatrix*skin.transform.localToWorldMatrix;
            float bottom=0;
            foreach (var point in clearancePoints)
                bottom=Mathf.Min(bottom,local.MultiplyPoint3x4(point).y);
            swimRoot.localPosition=Vector3.up*(-bottom);
        }

        void LateUpdate()
        {
            if (data == null || !skin || zPlaying) return;
            int next = field ? 0 : current();
            if (field && loops != null)
            {
                Vector3 delta = transform.position - lastPosition;
                lastPosition = transform.position;
                delta.y = 0;
                float dt = Time.deltaTime;
                float instant = dt > 0 && delta.sqrMagnitude < 4 ? delta.magnitude / dt : 0;
                speed = Mathf.Lerp(speed, instant, 1 - Mathf.Exp(-14f * dt));
                next = speed < .15f ? 0 : speed < 3.8f ? 1 : 2;
                if (next != 0 && loops[next] == null) next = loops[1] != null ? 1 : loops[2] != null ? 2 : 0;
                if (!moving && next != 0)
                {
                    moving = true;
                    Debug.Log($"[Field model] {species}/{form} locomotion {next}");
                }
            }
            if (appealing && (!data.Motions.TryGetValue(appealRole, out var appeal)
                || AppealTime(elapsed) * appeal.Fps >= appeal.Frames || Motion(next) != Role.Wait))
            {
                appealing = false;
                elapsed = 0;
            }
            bool changed=next!=state;
            if (changed && !appealing) elapsed = 0;
            state = next;
            var role = field ? Role.Wait : appealing ? appealRole : Motion(state);
            if (faintRole.HasValue) role=faintRole.Value;
            else if (UsingMoveClips) role=SampleMoveRole(role);
            var clips=(UsingMoveClips || faintRole.HasValue) && data.MoveMotions.ContainsKey(role) ? data.MoveMotions : data.Motions;
            bool hit=role is Role.Damage or Role.Damage2;
            // Explicit move hits can restart the same clip. The call above
            // counted them already, even if the host also changed state.
            if (hit && scriptedMove!=role && (!reacting || changed)) ReactionNumber++;
            reacting=hit;
            if (clips==data.MoveMotions && role!=lastMoveRole)
                Debug.Log($"[SV move] {species}/{form} playing {role}");
            lastMoveRole=UsingMoveClips || faintRole.HasValue ? role : null;
            TrinityMotion motion;
            float hitFrame=0;
            bool held=UsingMoveClips && role is Role.Damage or Role.Wait && scriptedMove==role && hisuiHit!=null;
            if (held) motion=hisuiHit.Sample(moveTime,out hitFrame);
            else if (!clips.TryGetValue(role, out motion))
            {
                role = Role.Wait;
                motion = data.Motions[role];
            }
            if (field && loops != null) motion = loops[state] ?? motion;
            TrinityMotion act=null;
            float actFrame=0, pace=1;
            bool pivot=false, lively=field && Lively && Lively.enabled, stance=false;
            if (lively)
            {
                if (Lively.Loop(state) is { } loop) { motion=loop; stance=true; }
                if (Lively.Pose(out act,out actFrame,out _)) Lively.StopTurning();
                else if (state!=0) Lively.StopTurning();
                else
                {
                    pivot=Lively.Turn(out act,out actFrame,out bool started);
                    if (started) { if (!pivot) elapsed=0; pivotTime=0; }
                }
                pivotTime+=Time.deltaTime;
            }
            if (variants!=null)
            {
                // Scripted moves and reveals own their precise clip and timing.
                if (act!=null || stance || appealing || UsingMoveClips || faintRole.HasValue) variants.Clear();
                else
                {
                    var playing=variants.Selected ?? motion;
                    float duration=Mathf.Max(1f/playing.Fps,(float)playing.Duration);
                    bool loop=role==Role.Wait && !changed && elapsed>=duration;
                    if (loop) elapsed%=duration;
                    variants.Choose(PcMotionVariants.Action(state,field),changed || loop);
                    motion=variants.Selected ?? motion;
                }
            }
            float frame = (faintRole.HasValue ? faintTime : scriptedMove==role && role!=Role.Wait ? moveTime : appealing ? AppealTime(elapsed) : elapsed) * motion.Fps;
            if (held) frame=hitFrame;
            else if (motion.Next!=null) motion=motion.Section(faintRole.HasValue ? faintTime : UsingMoveClips && scriptedMove==role ? moveTime : elapsed,out frame);
            else if (role == Role.Wait) frame %= Mathf.Max(1,motion.Frames-1);
            else frame = Mathf.Min(motion.Frames-1, frame);
            if (act!=null) { motion=act; frame=actFrame; }
            else if (lively && state!=0)
            {
                // The feet keep up with the ground.
                float stride=PcLively.Pace(motion)*data.MotionScale*transform.lossyScale.y;
                Stride=stride;
                if (stride>.05f) pace=Mathf.Clamp(speed/stride,.5f,2f);
            }

            // Animation tracks are sparse. A jaw or eyelid that only occurs in
            // the appeal must return to its bind pose when the idle takes over.
            if (previousMotion != motion)
            {
                if (!held && role == Role.Wait && previousMotion != null)
                {
                    outgoing ??= new (Vector3,Quaternion,Vector3)[rig.Length];
                    for (int i = 0; i < rig.Length; i++)
                        outgoing[i] = ((segments[i] ? segments[i] : rig[i]).localPosition,rig[i].localRotation,rig[i].localScale);
                }
                previousMotion = motion;
            }
            // Eye clips also include unrelated root and limb tracks. Only
            // layer the eye channels during idle, leaving action poses intact.
            data.Motions.TryGetValue(Role.Eyes,out var blink);
            // An act has the eyes it needs (shut, asleep).
            if (act!=null && !pivot) blink=null;
            float eyeFrame = !held && role == Role.Wait && blink != null ?
                Mathf.Repeat(blinkTime-1.7f,4.3f)*blink.Fps : -1;
            bool blinking = eyeFrame >= 0 && eyeFrame < blink.Frames;
            float blend = !held && role == Role.Wait && outgoing != null ? Mathf.SmoothStep(0,1,elapsed/.14f) : 1;
            if (lively && outgoing!=null)
                blend=Lively.Progress<1 ? Lively.Progress : pivotTime<.2f ? Mathf.SmoothStep(0,1,pivotTime/.2f) : act!=null ? 1 : blend;
            for (int i = 0; i < rig.Length; i++)
            {
                var bone = data.Model.Bones[i];
                motion.Bones.TryGetValue(bone.Name, out var channels);
                float sample = frame;
                if (blinking && bone.Name.IndexOf("eye",StringComparison.OrdinalIgnoreCase) >= 0 &&
                    blink.Bones.TryGetValue(bone.Name,out var eyes))
                {
                    channels = eyes;
                    sample = eyeFrame;
                }
                var (position,rotation,scale)=SampleBone(bone,channels,sample);
                if (RootInPlace && UsingMoveClips && clips==data.MoveMotions && bone.Name=="origin") position=Position(bone.Translation);
                if (field && string.Equals(bone.Name,"origin",StringComparison.OrdinalIgnoreCase))
                {
                    // The field moves and turns the Pokemon; a loop that travels would run ahead of it and jump back.
                    var home=Position(bone.Translation);
                    position=new Vector3(home.x,position.y,home.z);
                    if (pivot) rotation=Rotation(bone.Rotation);
                }
                if (blend < 1)
                {
                    var last = outgoing[i];
                    scale = Vector3.Lerp(last.scale,scale,blend);
                    position = Vector3.Lerp(last.position,position,blend);
                    rotation = Quaternion.Slerp(last.rotation,rotation,blend);
                }
                rig[i].localScale=SafeScale(scale);
                if (segments[i])
                {
                    segments[i].localPosition=position;
                    rig[i].localRotation=rotation;
                }
                else rig[i].SetLocalPositionAndRotation(position,rotation);
            }
            for (int i=0;i<segments.Length;i++)
                if (segments[i]) segments[i].localScale=Reciprocal(segments[i].parent.localScale);
            if (coating != null) Polish();
            SampleVisibility(motion,(int)frame);
            if (swimRoot)
            {
                if (role==Role.Wait && blend>=1) swimRoot.localPosition=Vector3.zero;
                else ClearBattleFloor();
            }
            // The packed eye atlas also holds expressions beyond the blink.
            // The field controller samples half, closed, half in 0.1s steps.
            int step=blink==null || eyeFrame<0 ? -1 : (int)(eyeFrame/blink.Fps*10);
            if (eyeSheets.Count!=0)
            {
                int blinkStep=role==Role.Wait && (act==null || pivot) ? (int)(Mathf.Repeat(blinkTime-1.7f,4.3f)*10) : -1;
                float offset=blinkStep==1 ? -.5f : blinkStep is 0 or 2 ? -.25f : 0;
                data.Lighting.TryGetValue(Role.Eyes,out var atlas);
                foreach (var (material,slot) in eyeSheets)
                {
                    if (slot==null) continue;
                    var delta=new Vector2(0,offset);
                    if (act?.VariantLighting!=null) atlas=act.VariantLighting;
                    if (atlas!=null && atlas.TryAtlas(material.name,act!=null && !pivot ? frame : blinking ? eyeFrame : 0,out float u,out float v))
                        delta=new Vector2(u,-v);
                    if (material.HasProperty("_ColorBaseU"))
                    {
                        material.SetFloat("_ColorBaseU",delta.x);
                        material.SetFloat("_ColorBaseV",delta.y);
                    }
                    else material.SetTextureOffset(slot,delta);
                }
            }
            int eyeKey=step is >=0 and <3 ? Mathf.RoundToInt(blink.Fps*(step==1 ? 2 : 1)/3f) : -1;
            SampleMaps(motion,(int)frame,eyeKey>=0 && eyeKey<blink.Frames ? blink : null,eyeKey);
            // Keep the water layer running across idle wraps and clip changes.
            if (water)
            {
                waterV=Mathf.Repeat(waterV+Time.deltaTime*.25f,1);
                water.SetFloat("_ColorBaseV",waterV);
            }
            AnimateSurfaces(role, frame,motion,blinking ? eyeFrame : -1);
            // Drop the donor's indexed blink overrides but preserve the
            // move's own tint on this replacement skin throughout the cue.
            for (int i = 0; i < skin.sharedMesh.subMeshCount; i++)
                skin.SetPropertyBlock(moveMultiplier, i);
            if (reveal > 0 || moveColor.a > 0 || ultraColor.a > 0)
            {
                // Blend the actual skinned silhouette, independently of the
                // full-screen flash so the head and wings emerge in white.
                Silhouette();
                if (reveal>0) white.color=new Color(1,1,1,reveal);
                else if (ultraColor.a>0) white.color=UltraShell(ultraColor);
                else
                {
                    var (r,g,b,a)=TrinityTimeline.ObjectBlendOverlay(moveColor.r,moveColor.g,moveColor.b,moveColor.a);
                    white.color=new Color(r,g,b,a);
                }
                moveColor=default;
                ultraColor=default;
                reveal = 0;
            }
            else if (silhouette) silhouette.enabled = false;
            HasPose = true;
            blinkTime=role==Role.Wait ? blinkTime+Time.deltaTime : 0;
            // A GF signature is sampled by its sequence clock, including
            // reversals and rate changes between two rendered poses.
            if (scriptedMove.HasValue && scriptedMove!=Role.Signature) moveTime+=Time.deltaTime*MoveSpeed;
            elapsed += Time.deltaTime * MoveSpeed * pace;
        }
        float pivotTime=1;

        void OnDestroy()
        {
            releaseSockets?.Invoke();
            RenderPipelineManager.beginCameraRendering-=BeginFieldView;
            RenderPipelineManager.endCameraRendering-=EndFieldView;
            foreach (var camera in shifted)
                if (camera) camera.transform.position=fieldViews[camera].eye;
            foreach (var item in owned) if (item) Destroy(item);
        }
    }
}
#endif
