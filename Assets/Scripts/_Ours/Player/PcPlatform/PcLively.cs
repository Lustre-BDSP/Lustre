// PC platform layer: shows the everyday motions of followers and visible wild Pokemon on their field models.
//
// PcLivelyMind decides, this shows it: the motion comes from the National Dex import (NatDex/Lively, LivelyMotions.cs), else from
// the model's own clips (ILivelyNative, the game's AnimationPlayer). An imported model (PcBattleModel) asks for its pose here, a
// BDSP model gets the motion laid over its own (PcNativeTakes).
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PcConvert;
using UnityEngine;

namespace PcPlatform
{
    /// <summary>The clips a BDSP field model has itself.</summary>
    public interface ILivelyNative
    {
        float Length(LivelyAct act, int part);
        void Show(LivelyAct act, int part, float fade);
        /// <summary>Back to the clip the game plays.</summary>
        void Release(float fade);
        /// <summary>The eyes of the model itself, for an imported motion that sleeps.</summary>
        void Eyes(bool closed);
    }

    public sealed class PcLively : MonoBehaviour, ILivelyBody
    {
        sealed class Take
        {
            internal TrinityMotion[] Parts;
            internal bool Stretch;
        }
        // The motions unpacked last, shared by all of a kind. Models of one species load the same files again otherwise.
        static readonly Dictionary<string,Task<Take>> shared=new(StringComparer.Ordinal);
        static readonly LinkedList<string> recent=new();
        const int Kept=96;
        static readonly LivelySet[] OnLand={LivelySet.Ground,LivelySet.Air,LivelySet.Water}, OnWater={LivelySet.Water,LivelySet.Air};
        static readonly LivelyClip[] ClipOf={ LivelyClip.Wait,LivelyClip.Look,LivelyClip.Search,LivelyClip.Notice,LivelyClip.Glad,
            LivelyClip.Hate,LivelyClip.Inquire,LivelyClip.Rest,LivelyClip.Sleep,LivelyClip.Eat,LivelyClip.Hop };
        const float Blend=.3f;

        LivelyFile file;
        string key;
        readonly Dictionary<(LivelySet,LivelyClip),Task<Take>> takes=new();
        readonly HashSet<(LivelySet,LivelyClip)> unfit=new();
        PcBattleModel model;
        PcNativeTakes overlay;
        bool looked;
        float lookAt;
        /// <summary>On a BDSP model: its own clips.</summary>
        public ILivelyNative Native;
        /// <summary>It is swimming.</summary>
        public bool Water;
        /// <summary>A bird: it takes to the air to run, when a game has that.</summary>
        public bool FliesToRun;

        LivelyAct act;
        int part, change;
        float time, since=1e3f, fade=Blend;
        bool native, hop;

        /// <summary>Puts the motions of this species and form on a field model. Null when there is nothing for it to show and it
        /// has no clips of its own.</summary>
        public static PcLively Attach(GameObject owner,int species,int form,bool female,ILivelyNative own)
        {
            var view=owner.GetComponents<PcLively>().FirstOrDefault(v=>v.enabled);
            string path=PcBattleModel.LookFile("NatDex/Lively",species,female ? form+SexLooks.Female : form,".llively") ?? (form==0 ? null : PcMods.ModFilePath($"NatDex/Lively/{species}_0.llively"));
            if (view && view.key==path && view.Native==own) return view;
            Detach(owner);
            LivelyFile file=null;
            if (path!=null)
                try { file=LivelyFile.Open(path); }
                catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { Debug.LogWarning("[Lively] "+Path.GetFileName(path)+": "+e.Message); }
            if (file==null && own==null) return null;
            view=owner.AddComponent<PcLively>();
            view.file=file;
            view.key=path;
            view.Native=own;
            Debug.Log($"[Lively] {species}/{form}: {(file==null ? "its own clips" : file.Entries.Count+" motions, "+file.Stance)}");
            return view;
        }

        public static void Detach(GameObject owner)
        {
            foreach (var view in owner.GetComponents<PcLively>())
            {
                view.Show(LivelyAct.None,0,0,view.change+1);
                view.enabled=false;
                if (view.overlay) view.overlay.Lively=null;
                if (view.model) view.model.Lively=null;
                Destroy(view);
            }
        }

        // The model is built in its own Start, or replaced when a follower changes form.
        void Find()
        {
            if (model && model.enabled || overlay && overlay.enabled) return;
            if (Time.unscaledTime<lookAt) return;
            lookAt=Time.unscaledTime+.5f;
            unfit.Clear();
            model=GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
            if (model) { overlay=null; model.Lively=this; takes.Clear(); return; }
            if (file==null) return;
            overlay=GetComponents<PcNativeTakes>().FirstOrDefault(t=>t.enabled);
            if (!overlay && !looked) overlay=gameObject.AddComponent<PcNativeTakes>();
            looked=true;
            if (overlay) { overlay.Lively=this; takes.Clear(); }
        }

        // ---- what it costs (the test command `lively cost`)

        public static class Cost
        {
            static bool on;
            static long ticks,bytes;
            public static void Start() { ticks=bytes=0; on=true; }
            public static void Stop(out double ms,out long garbage)
            {
                on=false;
                ms=ticks*1000.0/System.Diagnostics.Stopwatch.Frequency;
                garbage=bytes;
            }
            public static (long ticks,long bytes) Begin() => on ? (System.Diagnostics.Stopwatch.GetTimestamp(),GC.GetAllocatedBytesForCurrentThread()) : default;
            public static void End((long ticks,long bytes) from)
            {
                if (!on || from.ticks==0) return;
                ticks+=System.Diagnostics.Stopwatch.GetTimestamp()-from.ticks;
                bytes+=GC.GetAllocatedBytesForCurrentThread()-from.bytes;
            }
        }

        // ---- which motion

        // In the stance of the place, else in the nearest one it has. On the water nothing that needs the ground.
        (LivelySet set,LivelyClip clip)? Slot(LivelyClip clip)
        {
            if (file==null) return null;
            foreach (var set in Water ? OnWater : OnLand)
                if (Has(set,clip)) return (set,clip);
            if (Water && (clip is LivelyClip.Look or LivelyClip.Notice or LivelyClip.Glad or LivelyClip.Hate or LivelyClip.Inquire) && Has(LivelySet.Ground,clip))
                return (LivelySet.Ground,clip);
            return null;
        }

        bool Has(LivelySet set,LivelyClip clip) => file.Entries.ContainsKey((set,clip)) && !unfit.Contains((set,clip));

        /// <summary>The act has an imported motion here (else the model's own clip shows it).</summary>
        public bool Imported(LivelyAct wanted) => Slot(ClipOf[(int)wanted])!=null;

        bool Own(LivelyAct wanted) => !model && Native!=null && Native.Length(wanted,0)>0
            && !(Water && (wanted is LivelyAct.Rest or LivelyAct.Sleep or LivelyAct.Eat or LivelyAct.Search or LivelyAct.Hop));

        public bool Has(LivelyAct wanted) => wanted!=LivelyAct.None && (Slot(ClipOf[(int)wanted])!=null || Own(wanted));

        public float Length(LivelyAct wanted,int which)
        {
            if (Slot(ClipOf[(int)wanted]) is { } slot)
            {
                var lengths=file.Entries[slot].Lengths;
                return which<lengths.Length ? lengths[which] : 0;
            }
            return !model && Native!=null ? Native.Length(wanted,which) : 0;
        }

        public bool Ready(LivelyAct wanted)
        {
            Find();
            if (Slot(ClipOf[(int)wanted]) is not { } slot) return Own(wanted);
            return Get(slot)!=null || !Has(slot.set,slot.clip) && Ready(wanted);
        }

        /// <summary>The seconds of a hop's five parts; null without one.</summary>
        public float[] Hop()
        {
            if (Slot(LivelyClip.Hop) is { } slot) return Water ? null : file.Entries[slot].Lengths;
            if (model || Native==null || Native.Length(LivelyAct.Hop,0)<=0) return null;
            var own=new float[5];
            for (int i=0;i<5;i++) own[i]=Native.Length(LivelyAct.Hop,i);
            return own;
        }

        // The motion unpacked and on this skeleton; null while it is on its way.
        Take Get((LivelySet set,LivelyClip clip) slot)
        {
            if (!takes.TryGetValue(slot,out var work))
            {
                TrinityModel target;
                float unit=1;
                bool foreign=!model;
                if (model)
                {
                    if (model.FieldRig is not { } own) return null;
                    (target,unit)=own;
                }
                else
                {
                    if (!overlay) return null;
                    target=overlay.LivelyRig(file.Rigs[file.Entries[slot].Rig]);
                    if (target==null) { unfit.Add(slot); return null; }
                }
                string name=$"{key}|{slot.set}|{slot.clip}|{(foreign ? overlay.LivelyName : model.LivelyName)}";
                if (!shared.TryGetValue(name,out work))
                {
                    var from=file;
                    var idle=model ? model.FieldIdle : null;
                    var own=model ? null : overlay.Stands();
                    work=Task.Run(()=>
                    {
                        var motion=from.Load(slot.set,slot.clip,target,unit,foreign,own);
                        if (motion==null) return null;
                        if (idle!=null) LivelyFile.ShutJaw(motion,target,idle);
                        var take=new Take { Parts=motion.Sections().ToArray() };
                        foreach (var one in take.Parts)
                        {
                            one.Next=null;
                            // The size of a field model is the game's.
                            if (foreign && one.Bones.TryGetValue("Origin",out var tracks)) tracks[0]=null;
                            take.Stretch|=one.Bones.Values.Any(t=>t[0] is { UnitScale:false });
                        }
                        return take;
                    });
                    shared.Add(name,work);
                    recent.AddFirst(name);
                    while (recent.Count>Kept) { shared.Remove(recent.Last.Value); recent.RemoveLast(); }
                }
                takes.Add(slot,work);
            }
            if (!work.IsCompleted) return null;
            if (work.IsCompletedSuccessfully && work.Result!=null) return work.Result;
            unfit.Add(slot);
            Debug.Log($"[Lively] {Path.GetFileName(key)} {slot.set} {slot.clip} does not fit: {work.Exception?.InnerException?.Message ?? "too few joints"}");
            return null;
        }

        // ---- showing it

        /// <summary>From the field code, every frame.</summary>
        public void Show(LivelyAct wanted,int which,float at,int changed)
        {
            if (changed!=change || wanted!=act || hop!=(wanted==LivelyAct.Hop))
            {
                bool cut=changed!=change || wanted!=act;
                change=changed;
                hop=wanted==LivelyAct.Hop;
                fade=hop ? .08f : Blend;
                if (cut) since=0;
                bool now=wanted!=LivelyAct.None && Slot(ClipOf[(int)wanted])==null && Native!=null;
                if (native && !now) Native.Release(fade);
                native=now;
                act=LivelyAct.None;         // (its first part is shown below)
                part=-1;
            }
            if (native && (wanted!=act || which!=part)) Native.Show(wanted,which,fade);
            if (Native!=null && !native && (wanted!=act || which!=part)) Native.Eyes(wanted==LivelyAct.Sleep && which==1);
            act=wanted;
            part=which;
            time=at;
        }

        public LivelyAct Shown => act;
        public int Changed => change;
        /// <summary>The Pokemon is an imported model.</summary>
        public bool OnModel => model;
        internal float Progress => since>=fade ? 1 : Mathf.SmoothStep(0,1,since/fade);

        /// <summary>The imported pose of this frame.</summary>
        internal bool Pose(out TrinityMotion motion,out float frame,out bool stretch)
        {
            motion=null;
            frame=0;
            stretch=false;
            if (act==LivelyAct.None || native || Slot(ClipOf[(int)act]) is not { } slot || Get(slot) is not { } take || part>=take.Parts.Length || part<0) return false;
            motion=take.Parts[part];
            stretch=take.Stretch;
            frame=Mathf.Clamp(time*motion.Fps,0,motion.Frames-1);
            return true;
        }

        void Update()
        {
            var cost=Cost.Begin();
            Find();
            since+=Time.deltaTime;
            Cost.End(cost);
        }

        // ---- the walk and run of the stance, and turning on the spot (imported models)

        /// <summary>state 0 stand, 1 walk, 2 run: the loop of another stance than the model's usual one, or null.</summary>
        internal TrinityMotion Loop(int state)
        {
            if (file==null) return null;
            LivelySet set;
            if (Water) set=Moves(LivelySet.Water) ? LivelySet.Water : Moves(LivelySet.Air) ? LivelySet.Air : file.Stance;
            else if (file.Stance!=LivelySet.Ground && Moves(LivelySet.Air)) set=LivelySet.Air;
            else set=state==2 && FliesToRun && Moves(LivelySet.Air) ? LivelySet.Air : file.Stance;
            if (set==file.Stance) return null;
            var clip=(LivelyClip)state;
            return Has(set,clip) ? Get((set,clip))?.Parts[0] : Has(set,LivelyClip.Walk) && state!=0 ? Get((set,LivelyClip.Walk))?.Parts[0] : null;
            bool Moves(LivelySet s) => s==file.Stance || Has(s,LivelyClip.Walk) || Has(s,LivelyClip.Run);
        }

        // A BDSP model in the water: the loops of a swimmer over its own walk, when a game has them.
        TrinityMotion swimming;
        float stroke;
        internal bool Swim(int state,out TrinityMotion motion,out float frame,out bool stretch)
        {
            motion=Water ? Loop(state) : null;
            frame=0;
            stretch=false;
            if (motion!=swimming) { swimming=motion; stroke=0; since=0; fade=Blend; }
            if (motion==null) return false;
            stroke=(stroke+Time.deltaTime*motion.Fps)%(motion.Frames-1);
            frame=stroke;
            return true;
        }

        // How far a loop travels in a second, from its root joint, in the units of the model's bones; 0 for the games that walk on the spot.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TrinityMotion,object> paces=new();
        internal static float Pace(TrinityMotion loop)
        {
            if (paces.TryGetValue(loop,out var known)) return (float)known;
            float pace=0;
            foreach (var pair in loop.Bones)
            {
                if (!pair.Key.Equals("origin",StringComparison.OrdinalIgnoreCase) || pair.Value[2]==null) continue;
                Span<float> a=stackalloc float[3],b=stackalloc float[3];
                pair.Value[2].Sample(0,a);
                pair.Value[2].Sample(loop.Frames-1,b);
                pace=Mathf.Abs(b[2]-a[2])*loop.Fps/(loop.Frames-1);
            }
            paces.Add(loop,pace);
            return pace;
        }

        // The clip turns its root by a right angle. The model is turned by the game, so the clip runs with that and its feet stay put.
        float lastYaw, turned, idle;
        bool turning, primed;
        readonly Dictionary<TrinityMotion,float[]> curves=new();
        internal bool Turn(out TrinityMotion motion,out float frame,out bool changed)
        {
            motion=null;
            frame=0;
            changed=false;
            float yaw=transform.eulerAngles.y;
            float step=primed ? Mathf.DeltaAngle(lastYaw,yaw) : 0;
            lastYaw=yaw;
            primed=true;
            if (file==null || Water || !Has(LivelySet.Ground,LivelyClip.TurnRight) || !Has(LivelySet.Ground,LivelyClip.TurnLeft)) return false;
            var right=Get((LivelySet.Ground,LivelyClip.TurnRight));
            var left=Get((LivelySet.Ground,LivelyClip.TurnLeft));
            float dt=Time.deltaTime;
            if (right==null || left==null || dt<=0) return false;
            idle=Mathf.Abs(step)<12*dt ? idle+dt : 0;
            bool was=turning;
            if (idle>.12f || Mathf.Abs(step)>90) { turned=0; turning=false; }
            else
            {
                if (turned*step<0) turned=0;
                turned+=step;
                turning|=Mathf.Abs(turned)>10;
            }
            changed=was!=turning;
            if (!turning) return false;
            motion=(turned>0 ? right : left).Parts[0];
            if (!curves.TryGetValue(motion,out var curve)) curves.Add(motion,curve=Curve(motion));
            float at=Mathf.Repeat(Mathf.Abs(turned),curve[^1]);
            int k=Array.BinarySearch(curve,at);
            if (k<0) k=~k;
            frame=k==0 ? 0 : Mathf.Min(motion.Frames-1,k-1+Mathf.InverseLerp(curve[k-1],curve[Mathf.Min(k,curve.Length-1)],at));
            return true;
        }
        internal void StopTurning() { turned=0; turning=false; lastYaw=transform.eulerAngles.y; primed=true; }

        // Degrees turned at each frame, never falling.
        static float[] Curve(TrinityMotion clip)
        {
            var curve=new float[clip.Frames];
            var root=clip.Bones.FirstOrDefault(b=>b.Key.Equals("origin",StringComparison.OrdinalIgnoreCase)).Value?[1];
            Span<float> v=stackalloc float[4];
            for (int i=1;i<curve.Length;i++)
            {
                float angle=90f*i/(curve.Length-1);
                if (root!=null)
                {
                    root.Sample(i,v);
                    angle=Mathf.Abs(2*Mathf.Atan2(v[1],v[3])*Mathf.Rad2Deg);
                    if (angle>180) angle=360-angle;
                }
                curve[i]=Mathf.Max(curve[i-1]+1e-3f,angle);
            }
            if (curve[^1]<45) for (int i=1;i<curve.Length;i++) curve[i]=90f*i/(curve.Length-1);
            return curve;
        }
    }
}
#endif
