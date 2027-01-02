// PC platform layer: play additional takes on the installed skeleton.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using PcConvert;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    internal sealed class PcMotionVariants
    {
        internal static string FileFor(int species,int look)=>PcBattleModel.LookFile("NatDex/Variants",species,look,".lvariants");
        readonly MotionVariants takes;
        readonly MotionCycle cycle=new(new System.Random(Guid.NewGuid().GetHashCode()));
        readonly string label;
        string slot;
        readonly bool viewer;
        readonly Dictionary<string,List<(string action,TrinityMotion take)>> pools=new();
        internal TrinityMotion Selected { get; private set; }
        internal IEnumerable<TrinityMotion> All=>takes.Groups.Values.SelectMany(g=>g).SelectMany(t=>t.Sections());
        internal PcMotionVariants(string file,TrinityModel model,float unit,IEnumerable<TrinityMotion> originals,bool viewer)
        {
            this.viewer=viewer;
            label=Path.GetFileNameWithoutExtension(file);
            using var input=File.OpenRead(file);
            takes=MotionVariants.Read(input,model,unit,originals);
            Debug.Log($"[Animation variants] {label} {takes.Groups.Values.Sum(g=>g.Count)} extra takes across {takes.Groups.Count} actions");
        }

        internal MotionVariants.HisuiHit StartHisuiHit(bool stepOut=false)=>takes.StartHisuiHit(stepOut);
        internal TrinityMotion Reaction(int damage)=>takes.Reaction(damage);
        internal void SelectReaction(int damage)
        {
            slot=MotionVariants.Damage;
            Selected=Reaction(damage);
        }

        internal void Clear() { slot=null; Selected=null; }

        internal void Choose(string action,bool restart)
        {
            if (action==slot && !restart) return;
            slot=action;
            Selected=null;
            if (action==null) return;
            if (!pools.TryGetValue(action,out var group))
            {
                group=new();
                foreach (var pair in takes.Groups)
                    if (MotionVariants.Eligible(action,pair.Key,viewer))
                        foreach (var take in pair.Value)
                            if (!viewer || !takes.Away.Contains(take)) group.Add((pair.Key,take));
                pools.Add(action,group);
            }
            if (group.Count==0) return;
            int pick=cycle.Pick(action,group.Count+1);
            if (pick!=0) Selected=group[pick-1].take;
            if (Environment.GetEnvironmentVariable("LUSTRE_MEGA_TRACE")=="1")
                Debug.Log($"[Animation variants] {label} {slot} take {pick}/{group.Count} {(pick==0 ? "original" : group[pick-1].action)}");
        }

        internal static string Action(int state,bool field)
        {
            if (field) return state switch { 1=>"fi20_walk01",2=>"fi21_run01",_=>"ba10_waitB01" };
            return state switch {
                0=>"ba10_waitA01",1=>"ba10_waitB01",2=>"ba01_landA01",3=>"ba01_landB01",4=>"ba01_landC01",
                6=>"ba20_buturi02",5 or 7 or >=11 and <=16=>"ba20_buturi01",
                9=>"ba21_tokusyu02",10=>"ba21_tokusyu03",8 or >=17 and <=20=>"ba21_tokusyu01",
                22=>"kw11_turnA01",23=>"kw11_turnB01",24=>"ba30_damageS01",25=>"ba41_down01",
                26=>"ba02_roar01",27=>"fi20_walk01",28=>"kw32_happyB01",29=>"kw30_hate01",
                30=>"kw50_eatA01",31=>"kw32_happyA01",32=>"kw32_happyC01",_=>null
            };
        }
    }

    // BDSP retains its own Animator, events and state machine. Overlay a variant after evaluation
    // and put the native pose back before the next evaluation, including on a pooled object's release.
    internal sealed class PcNativeTakes : MonoBehaviour
    {
        internal string FileName;
        internal bool Viewer;
        // The livelier follower / roaming Pokemon option: its acts lie over whatever the game plays.
        internal PcLively Lively;
        bool acting;
        TrinityMotion acted;
        AnimationClip gait;
        int pace;
        readonly Dictionary<TrinityModel,TrinityModel> livelyRigs=new();
        internal string LivelyName => restRoot ? restRoot.name.Replace("(Clone)","") : "";
        internal TrinityModel LivelyRig(TrinityModel source)
        {
            if (saved==null) Start();
            if (!enabled || saved==null || nodes.Count==0) return null;
            if (!livelyRigs.TryGetValue(source,out var rig)) livelyRigs.Add(source,rig=SignatureRig(source));
            return rig;
        }

        /// <summary>The pose the game has given the model, as a still.</summary>
        internal TrinityMotion Stands()
        {
            var still=new TrinityMotion(2);
            for (int i=0;i<nodes.Count;i++)
            {
                var pose=applied || !nodes[i] ? saved[i] : new Pose(nodes[i]);
                if (!nodes[i]) continue;
                still.Bones.TryAdd(rig.Bones[i].Name,new TrinityMotion.Track[]{null,new(new[]{pose.rot.x,-pose.rot.y,-pose.rot.z,pose.rot.w},4),
                    new(new[]{-pose.pos.x,pose.pos.y,pose.pos.z},3)});
            }
            return still;
        }

        bool Act()
        {
            if (!Lively || !Lively.enabled) { if (acting) { acting=false; blending=false; last=null; } return false; }
            bool shows=Lively.Pose(out var motion,out float frame,out bool stretched);
            if (!shows && Lively.Water)
            {
                var clip=current!=null && current().IsValid() ? current().GetAnimationClip() : null;
                if (clip!=gait)
                {
                    gait=clip;
                    pace=!clip ? 0 : clip.name.Contains("fi20_walk") ? 1 : clip.name.Contains("fi21_run") ? 2 : 0;
                }
                shows=Lively.Swim(pace,out motion,out frame,out stretched);
            }
            if (!shows && !acting) return false;
            float progress=Lively.Progress;
            if (!shows && progress>=1) { acting=false; blending=false; acted=null; last=null; variants?.Clear(); return false; }
            if (!acting)
            {
                // From the game's own pose, or the variant it shows.
                if (last==null || !applied && variants?.Selected==null) for (int i=0;i<nodes.Count;i++) { if (nodes[i]) outgoing[i]=new Pose(nodes[i]); }
                else Array.Copy(shown,outgoing,nodes.Count);
                acting=true;
            }
            else if (motion!=acted && progress<.05f) Array.Copy(shown,outgoing,nodes.Count);
            acted=motion;
            blending=progress<1;
            Sample(motion,frame,progress,stretched);
            return true;
        }
        PcMotionVariants variants;
        Func<AnimationClipPlayable> current;
        AnimationClip last;
        string action;
        double previous,clock;
        readonly TrinityModel rig=new();
        // Rest data for imported takes: bind poses of skinned bones in root
        // space and the local pose of every bone when the rig was built.
        Transform restRoot;
        readonly List<Transform> restOrder=new();
        readonly Dictionary<Transform,Matrix4x4> restBind=new();
        readonly Dictionary<Transform,Pose> restLive=new();
        readonly List<Transform> nodes=new();
        // The joints that show and hide a shape (ShapeSwitches), and the shape.
        readonly Dictionary<int,(string shape,Renderer[] skins)> switches=new();
        struct Pose
        {
            internal Vector3 pos,scale;
            internal Quaternion rot;
            internal Pose(Transform t) { pos=t.localPosition; scale=t.localScale; rot=t.localRotation; }
            internal void Apply(Transform t)
            {
                t.SetLocalPositionAndRotation(pos,rot);
                t.localScale=scale;
            }
        }
        Pose[] saved,outgoing,shown;
        bool[] folded,hinge;
        readonly HashSet<TrinityMotion> stretch=new();
        Matrix4x4[] desired,achieved;
        Vector3[] sourceScale;

        // As in clip_build.bake_scale_compensation, a parent's stretch moves the
        // child joint but not the child's axes. Solve against the achieved parent
        // so the residual shear from nonuniform scales cannot accumulate.
        void Compensate(int i,ref Pose pose)
        {
            static float Safe(float f)=>Mathf.Abs(f)<.0001f ? f<0 ? -.0001f : .0001f : f;
            int parent=rig.Bones[i].Parent;
            var s=pose.scale;
            pose.scale=sourceScale[i]=new Vector3(Safe(s.x),Safe(s.y),Safe(s.z));
            var local=Matrix4x4.TRS(pose.pos,pose.rot,pose.scale);
            if (parent<0) { desired[i]=achieved[i]=local; return; }
            var ps=sourceScale[parent];
            var inverse=Matrix4x4.Scale(new Vector3(1/ps.x,1/ps.y,1/ps.z));
            var target=inverse*local;
            target.SetColumn(3,local.GetColumn(3));
            desired[i]=desired[parent]*target;
            local=achieved[parent].inverse*desired[i];
            pose.pos=local.GetColumn(3);
            local.SetColumn(3,new Vector4(0,0,0,1));
            // Newton polar iteration gives the closest orthogonal factor.
            var rotation=local;
            for (int pass=0;pass<20;pass++)
            {
                var dual=rotation.inverse.transpose;
                float error=0;
                for (int j=0;j<3;j++)
                {
                    var delta=(dual.GetColumn(j)-rotation.GetColumn(j))*.5f;
                    error+=delta.sqrMagnitude;
                    rotation.SetColumn(j,rotation.GetColumn(j)+delta);
                }
                if (error<1e-10f) break;
            }
            if (rotation.determinant<0) rotation.SetColumn(2,-rotation.GetColumn(2));
            pose.rot=rotation.rotation;
            var scale=rotation.transpose*local;
            pose.scale=new Vector3(Safe(scale.m00),Safe(scale.m11),Safe(scale.m22));
            achieved[i]=achieved[parent]*Matrix4x4.TRS(pose.pos,pose.rot,pose.scale);
        }

        bool applied,blending;
        float transition;
        readonly float[] v=new float[4];

        void Start()
        {
            if (saved!=null) return;
            try
            {
                // The player assembly can run before the game assembly has been loaded.
                // Bind its public accessors once, never invoke reflection in the frame loop.
                foreach (var entity in GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (!entity) continue;
                    var method=entity.GetType().GetMethod("GetAnimationPlayer",Type.EmptyTypes);
                    if (method==null || method.ReturnType.Name!="AnimationPlayer") continue;
                    var player=method.Invoke(entity,null);
                    if (player==null) continue;
                    var type=player.GetType();
                    var animator=type.GetField("_animator",BindingFlags.NonPublic|BindingFlags.Instance)?.GetValue(player) as Animator;
                    if (!animator) continue;
                    current=(Func<AnimationClipPlayable>)type.GetProperty("currentPlayable").GetMethod
                        .CreateDelegate(typeof(Func<AnimationClipPlayable>),player);
                    var clips=(AnimationClip[])type.GetProperty("clips").GetValue(player);
                    Build(animator.transform,clips);
                    return;
                }
                throw new InvalidDataException("No initialized animation player");
            }
            catch (Exception ex) { Debug.LogWarning("[Animation variants] "+FileName+" "+ex.Message); enabled=false; }
        }

        // A joint no vertex is weighted to has no bind pose, and by now the
        // instance carries the wait clip. Milotic's Waist rests 4.2 m up its
        // upright bind pose and .3 m up in the wait: takes moved from the one to
        // the other put the whole body under the floor. The loaded prefab still
        // has the rest transforms the takes are keyed from.
        static Dictionary<string,Transform> PrefabRest(Transform root)
        {
            var rest=new Dictionary<string,Transform>();
            var meshes=new HashSet<Mesh>(root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r=>r.sharedMesh).Where(m=>m));
            var authored=Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>()
                .FirstOrDefault(r=>!r.gameObject.scene.IsValid() && meshes.Contains(r.sharedMesh));
            if (authored)
                foreach (var t in authored.transform.root.GetComponentsInChildren<Transform>(true)) rest.TryAdd(t.name,t);
            return rest;
        }

        // The skin's place below the root, from the local poses alone: a follower is built while it still has no size
        // (it grows out of its ball), when the world matrices cannot be inverted.
        static Matrix4x4 Under(Transform root,Transform t)
        {
            var m=Matrix4x4.identity;
            for (;t && t!=root;t=t.parent) m=Matrix4x4.TRS(t.localPosition,t.localRotation,t.localScale)*m;
            return m;
        }

        // (for PcTakesCheck; the model may be asleep)
        internal static PcNativeTakes BuildForCheck(GameObject owner,Transform root,AnimationClip[] clips,string file)
        {
            var made=owner.AddComponent<PcNativeTakes>();
            made.FileName=file;
            made.Build(root,clips);
            return made;
        }

        void Build(Transform root,AnimationClip[] clips)
        {
            var prefab=PrefabRest(root);
            var rest=new Dictionary<Transform,Matrix4x4>();
            restRoot=root;
            restOrder.Clear();
            restBind.Clear();
            restLive.Clear();
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin.sharedMesh) continue;
                var bones=skin.bones;
                var binds=skin.sharedMesh.bindposes;
                var mesh=Under(root,skin.transform);
                for (int i=0;i<Math.Min(bones.Length,binds.Length);i++)
                    if (bones[i] && rest.TryAdd(bones[i],binds[i].inverse)) restBind.Add(bones[i],mesh*binds[i].inverse);
            }
            // Sample only a private transform hierarchy. No live object, events, scripts or renderers. It needs an Animator that is
            // on: without one a finished player samples nothing, and a take the game already has was never recognised.
            var shadow=new GameObject("Variant comparison",typeof(Animator));
            try
            {
                var copy=new Dictionary<Transform,Transform>{{root,shadow.transform}};
                var names=new HashSet<string>();
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t==root) continue;
                    var node=new GameObject(t.name).transform;
                    node.SetParent(copy[t.parent],false);
                    copy.Add(t,node);
                    new Pose(t).Apply(node);
                    restOrder.Add(t);
                    restLive[t]=new Pose(t);
                    if (!names.Add(t.name)) continue;
                    var p=t.localPosition;
                    var q=t.localRotation;
                    if (rest.TryGetValue(t,out var child) && rest.TryGetValue(t.parent,out var parent))
                    {
                        var local=parent.inverse*child;
                        p=local.GetColumn(3);
                        q=local.rotation;
                    }
                    else if (prefab.TryGetValue(t.name,out var authored))
                    {
                        p=authored.localPosition;
                        q=authored.localRotation;
                    }
                    rig.Bones.Add(new TrinityModel.Bone{Name=t.name,Parent=nodes.IndexOf(t.parent),Translation=new double[]{-100*p.x,100*p.y,100*p.z},
                        Rotation=new double[]{q.x,-q.y,-q.z,q.w}});
                    if (t.name.StartsWith(ShapeSwitches.Joint,StringComparison.Ordinal))
                    {
                        // (a female's own skin may carry another number than its switch)
                        string shape=t.name.Substring(ShapeSwitches.Joint.Length),key=ShapeSwitches.Key(shape);
                        rig.Switches.TryAdd(shape,null);
                        switches.Add(nodes.Count,(shape,root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                            .Where(s=>ShapeSwitches.Key(s.name.Replace("(Depth)",""))==key).ToArray()));
                    }
                    nodes.Add(t);
                }
                IEnumerable<TrinityMotion> Originals()
                {
                    foreach (var clip in clips.Distinct())
                    {
                        if (!clip || clip.length<=0) continue;
                        var sample=new TrinityMotion(64,Math.Max(1,Mathf.RoundToInt(63/clip.length))) { Slot=MotionVariants.Slot(clip.name) };
                        var values=nodes.Select(t=>new float[64*4]).ToArray();
                        var places=nodes.Select(t=>new float[64*3]).ToArray();
                        for (int i=0;i<64;i++)
                        {
                            clip.SampleAnimation(shadow,clip.length*i/63);
                            for (int j=0;j<nodes.Count;j++)
                            {
                                var q=copy[nodes[j]].localRotation;
                                var a=values[j];
                                a[4*i]=q.x; a[4*i+1]=-q.y; a[4*i+2]=-q.z; a[4*i+3]=q.w;
                                var p=copy[nodes[j]].localPosition;
                                a=places[j];
                                a[3*i]=-p.x; a[3*i+1]=p.y; a[3*i+2]=p.z;
                            }
                        }
                        for (int j=0;j<nodes.Count;j++)
                            sample.Bones.Add(nodes[j].name,new TrinityMotion.Track[]{null,new(values[j],4),new(places[j],3)});
                        yield return sample;
                    }
                }
                // Signature moves also bind the original BDSP skeleton when
                // no optional variant archive was prepared for this species.
                if (FileName!=null)
                {
                    variants=new PcMotionVariants(FileName,rig,1,Originals(),Viewer);
                    foreach (var take in variants.All)
                        if (take.Bones.Values.Any(t=>t[0] is { UnitScale:false })) stretch.Add(take);
                }
                desired=new Matrix4x4[nodes.Count]; achieved=new Matrix4x4[nodes.Count];
                sourceScale=new Vector3[nodes.Count];
                saved=new Pose[nodes.Count]; shown=new Pose[nodes.Count]; outgoing=new Pose[nodes.Count]; folded=new bool[nodes.Count]; hinge=new bool[nodes.Count];
            }
            finally { shadow.SetActive(false); Destroy(shadow); }
        }

        void Update()
        {
            if (!applied) return;
            for (int i=0;i<nodes.Count;i++) if (nodes[i]) saved[i].Apply(nodes[i]);
            applied=false;
        }
        void OnDisable() { Update(); CueDamage(0); last=null; variants?.Clear(); }

        int pendingDamage;
        MotionVariants.HisuiHit hisuiHit;
        double hitTime;
        internal float HisuiHitSpeed=1;
        internal void CueDamage(int key,bool hisui=false)
        {
            hisuiHit=hisui ? variants?.StartHisuiHit() : null;
            if (!hisui) HisuiHitSpeed=1;
            hitTime=0;
            pendingDamage=hisuiHit==null ? key : 0;
        }
        internal void StartHisuiStep()
        {
            if (variants?.StartHisuiHit(true) is not MotionVariants.HisuiHit take) return;
            hisuiHit=take;
            hitTime=0;
            pendingDamage=0;
        }
        internal void ReleaseHisuiHit()=>hisuiHit?.Release(hitTime);

        bool signature;
        // The pose when the rig is built is no rest: Snorlax's has its head
        // behind the waist. Skinned bones rest on their bind pose.
        // Unskinned bones (Snorlax's Waist and Spine) have none, so they take
        // the source rig's rest rotation for the same bone name.
        TrinityModel SignatureRig(TrinityModel source)
        {
            var known=source.Bones.GroupBy(b=>b.Name).ToDictionary(g=>g.Key,g=>g.First());
            var world=new Dictionary<Transform,Matrix4x4>{{restRoot,Matrix4x4.identity}};
            var result=new TrinityModel();
            var names=new HashSet<string>();
            foreach (var t in restOrder)
            {
                var above=world.TryGetValue(t.parent,out var m) ? m : Matrix4x4.identity;
                if (!restBind.TryGetValue(t,out var w))
                {
                    var live=restLive[t];
                    var rot=live.rot;
                    if (known.TryGetValue(t.name,out var bone))
                    {
                        var r=bone.Rotation;
                        rot=new Quaternion((float)r[0],-(float)r[1],-(float)r[2],(float)r[3]);
                    }
                    w=above*Matrix4x4.TRS(live.pos,rot,live.scale);
                }
                world[t]=w;
                if (!names.Add(t.name)) continue;
                var local=above.inverse*w;
                var p=(Vector3)local.GetColumn(3);
                var q=local.rotation;
                result.Bones.Add(new TrinityModel.Bone{Name=t.name,Parent=nodes.IndexOf(t.parent),Translation=new double[]{-100*p.x,100*p.y,100*p.z},
                    Rotation=new double[]{q.x,-q.y,-q.z,q.w}});
            }
            foreach (var (shape,word) in rig.Switches) result.Switches.Add(shape,word);
            return result;
        }

        internal TrinityModel BeginSignature(TrinityModel source)
        {
            if (saved==null) Start();
            if (!enabled || saved==null || nodes.Count==0)
                throw new InvalidDataException("No native animation skeleton");
            if (signature) throw new InvalidOperationException("Native rig already in use");
            var target=SignatureRig(source);
            Update();
            signature=true;
            blending=false;
            return target;
        }

        internal void EndSignature()
        {
            Update();
            signature=false;
            last=null;
            variants?.Clear();
        }

        internal void SampleSignature(TrinityMotion take,float frame)
        {
            // The sequence samples after the regular animation player. Undo
            // the override next Update before the next native pose is solved.
            if (signature) Sample(take,frame,1,true);
        }

        void LateUpdate()
        {
            if (signature) return;
            var cost=PcLively.Cost.Begin();
            bool acts=Act();
            PcLively.Cost.End(cost);
            if (acts || variants==null) return;
            if (hisuiHit!=null)
            {
                if (!hisuiHit.Done(hitTime))
                {
                    var section=hisuiHit.Sample(hitTime,out float hitFrame);
                    Sample(section,hitFrame,1,stretch.Contains(section));
                    hitTime+=Time.deltaTime*HisuiHitSpeed;
                    return;
                }
                hisuiHit=null;
                last=null;
                variants.Clear();
            }
            var playable=current();
            if (!playable.IsValid()) { last=null; return; }
            var clip=playable.GetAnimationClip();
            if (!clip || clip.length<=0) return;
            double time=playable.GetTime();
            // The native viewer may rewind its wait clip before an imported
            // sequence finishes. Keep the sequence on its own clock.
            if (clip!=last) action=MotionVariants.Slot(clip.name);
            bool viewerWait=Viewer && action is "ba10_waitA01" or "ba10_waitB01";
            bool looping=clip.isLooping || viewerWait;
            bool change=clip!=last || (!viewerWait && time<previous);
            double dt=change ? 0 : viewerWait ? Time.deltaTime : time-previous;
            previous=time;
            clock=change ? time : clock+dt;
            var old=variants.Selected;
            double duration=old?.Duration ?? clip.length;
            bool loop=!change && looping && clock>=duration;
            if (loop) clock%=duration;
            if (pendingDamage!=0 && action==MotionVariants.Damage)
            {
                variants.SelectReaction(pendingDamage);
                pendingDamage=0;
                change=true;
            }
            else if (change || loop) variants.Choose(action,true);
            var take=variants.Selected;
            if (old!=take || change)
            {
                blending=last && (old!=null || take!=null);
                if (blending) Array.Copy(shown,outgoing,nodes.Count);
                transition=0;
            }
            last=clip;
            transition+=(float)dt;
            float mix=blending ? Mathf.SmoothStep(0,1,transition/(looping ? .25f : .08f)) : 1;
            if (mix>=1) blending=false;
            float frame=0;
            if (take!=null) take=take.Section(looping ? clock : time/clip.length*take.Duration,out frame);
            Sample(take,frame,mix,stretch.Contains(take));
        }

        bool Shows(TrinityMotion take,float frame,string shape,out bool shows)
        {
            shows=false;
            if (take==null || !take.Visibility.TryGetValue(shape,out var bits)) return false;
            int f=Mathf.Clamp((int)frame,0,take.Frames-1);
            shows=(bits[f>>3]>>(f&7)&1)!=0;
            return true;
        }

        // Folded wings are a shape of their own, and a take that shows them draws the open ones together to a point. The shape
        // changes at once, so the joints it stands for must too, and all that hang on them: blended, the open wings grew out of the shoulders for a quarter of a second.
        bool Switched(TrinityMotion take,float frame)
        {
            foreach (var (i,part) in switches)
            {
                if (!nodes[i]) continue;
                if (!Shows(take,frame,part.shape,out bool shows)) shows=nodes[i].localPosition.x<-.005f;
                if (shows!=outgoing[i].pos.x<-.005f) return true;
            }
            return false;
        }
        static bool Folded(Vector3 a,Vector3 b)
        {
            float x=Mathf.Max(Mathf.Abs(a.x),Mathf.Abs(a.y),Mathf.Abs(a.z)),y=Mathf.Max(Mathf.Abs(b.x),Mathf.Abs(b.y),Mathf.Abs(b.z));
            return Mathf.Min(x,y)<.5f*Mathf.Max(x,y);
        }

        void Sample(TrinityMotion take,float frame,float mix,bool compensate)
        {
            bool switched=blending && Switched(take,frame);
            if (switched) Array.Clear(hinge,0,hinge.Length);
            for (int i=0;i<nodes.Count;i++)
            {
                var t=nodes[i];
                if (!t) continue;
                var pose=saved[i]=new Pose(t);
                // The game keeps a battler's own size on Origin and writes it before this. Takes key a plain 1 there:
                // an Alpha, or an original species drawn below its height, changed size with every imported take.
                bool sized=take!=null && rig.Bones[i].Name=="Origin";
                var size=pose.scale;
                if (sized) pose.scale=Vector3.one;
                if (take!=null && take.Bones.TryGetValue(rig.Bones[i].Name,out var tracks))
                {
                    if (tracks[0]!=null) { tracks[0].Sample(frame,v); pose.scale=new Vector3(v[0],v[1],v[2]); }
                    if (tracks[1]!=null) { tracks[1].Sample(frame,v); pose.rot=new Quaternion(v[0],-v[1],-v[2],v[3]); }
                    if (tracks[2]!=null) { tracks[2].Sample(frame,v); pose.pos=new Vector3(-v[0],v[1],v[2]); }
                }
                if (compensate) Compensate(i,ref pose);
                if (sized) pose.scale=Vector3.Scale(size,pose.scale);
                int parent=rig.Bones[i].Parent;
                folded[i]=switched && (parent>=0 && parent<i && (folded[parent] || hinge[parent]) || Folded(outgoing[i].scale,pose.scale));
                // A split joint: LArm draws together, trLForeArm beside it only comes nearer. Both hang on trLArm.
                if (folded[i] && parent>=0 && rig.Bones[parent].Name=="tr"+rig.Bones[i].Name) hinge[parent]=true;
                if (blending && !folded[i])
                {
                    pose.pos=Vector3.Lerp(outgoing[i].pos,pose.pos,mix);
                    pose.rot=Quaternion.Slerp(outgoing[i].rot,pose.rot,mix);
                    pose.scale=Vector3.Lerp(outgoing[i].scale,pose.scale,mix);
                }
                // The game reads the joint after or before this, in no fixed order: both say the same.
                if (switches.TryGetValue(i,out var part) && Shows(take,frame,part.shape,out bool shows))
                {
                    pose.pos=new Vector3(shows ? -.01f : 0,0,0);
                    foreach (var skin in part.skins) if (skin) skin.enabled=shows;
                }
                shown[i]=pose;
                if (blending || take!=null) pose.Apply(t);
            }
            applied=blending || take!=null;
        }
    }
}
#endif
