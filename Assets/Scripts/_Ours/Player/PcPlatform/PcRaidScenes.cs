#if !SWITCH
// PC platform layer: plays the scenes of a raid (PcConvert.RaidScenes) with the player of the Scarlet/Violet moves. A raid has more actors than a move: the
// boss (Violet's ATK), up to four Pokemon (DEF01 to DEF04) and the trainer who cheers (TR_1); BG_OBJ_1 is the crystal under Violet's boss, here its place.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;
using Cue = PcConvert.TrinityTimeline.Cue;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        // Who a raid's scene names, beyond a move's two or three. Null outside such a scene: a move's playback asks for it first everywhere.
        Dictionary<string,Transform> cast;
        Transform[] castActors;                 // the boss, the four, the trainer: the numbers nativePosition takes
        readonly List<(Transform mount,Transform anchor)> castHolds=new();
        bool hideCast;
        int raidScene;
        float raidSize=1f;                      // how much larger the boss stands than Violet's

        // Violet's raid bosses all stand about as tall, and its scenes are made for that: the lasting shield is 4 m wide, the camera 4 to 6 m away. Ours keep more
        // of their own size, so both grow with the boss. (The height is our reading of the shield's width.)
        const float VioletBoss=4.1f;
        static Bounds? Body(GameObject boss)
        {
            Bounds? all=null;
            foreach (var part in boss.GetComponentsInChildren<Renderer>())
            {
                if (!part.enabled || part is not (SkinnedMeshRenderer or MeshRenderer)) continue;
                if (all is { } so) { so.Encapsulate(part.bounds); all=so; } else all=part.bounds;
            }
            return all;
        }
        static float Larger(Bounds? body) => body is { } b ? Mathf.Clamp(b.size.y/VioletBoss,.5f,1.7f) : 1f;
        bool OnBoss(string name) => cast!=null && name is "ATK" or "BG_OBJ_1";

        /// <summary>The raid's scene that plays, and its tick (60 a second); 0, 0 without one.</summary>
        public (int scene,int tick) RaidMoment => cast==null ? (0,0) : (raidScene,Playing ? moveFrame : 0);

        int CastSide(Transform actor) => castActors==null ? -1 : Array.IndexOf(castActors,actor);
        Transform CastActor(string name) => cast!=null && cast.TryGetValue(name,out var actor) ? actor : null;

        static string RaidFile(int scene,string resource,string ending) =>
            PcMods.ModFilePath($"NatDex/Moves/{scene}/{TrinityArchive.Hash(resource):x16}.{ending}");

        /// <summary>Whether this scene is there. (Whether raids can be played at all: PcRaidFiles.)</summary>
        public static bool HasRaidScene(int scene)
        {
            string file=RaidScenes.Is(scene) ? RaidFile(scene,RaidScenes.Timeline(scene),"trtml") : null;
            return !string.IsNullOrEmpty(file) && File.Exists(Path.Combine(Path.GetDirectoryName(file),"particles.bundle"));
        }

        /// <summary>Starts a scene on the boss. False: nothing plays (another scene runs, or this one failed), and the raid goes on without it.</summary>
        /// <param name="party">The four Pokemon as they stand; an empty place takes part through the first one that is there.</param>
        /// <param name="node">The place of a model's own point: 0 the boss, 1 to 4 the four, 5 the trainer (as BeginMove's).</param>
        /// <param name="size">Violet's class of the first one's size. A raid's boss always counts as the largest.</param>
        public static bool BeginRaid(int scene,GameObject boss,GameObject[] party,GameObject trainer,Action<string,int> action,Func<int,int,Vector3> node,int size=3)
        {
            if (!HasRaidScene(scene) || !boss || boss.GetComponent<PcMegaSequence>()) return false;
            var first=party.FirstOrDefault(p=>p);
            if (!first) return false;
            string file=RaidFile(scene,RaidScenes.Timeline(scene),"trtml"), folder=Path.GetDirectoryName(file);
            var player=boss.AddComponent<PcMegaSequence>();
            try
            {
                player.raidScene=scene;
                player.attacker=boss.transform;
                player.defender=first.transform;
                player.castActors=new Transform[6];
                player.castActors[0]=boss.transform;
                player.cast=new Dictionary<string,Transform>(StringComparer.Ordinal);
                var body=Body(boss);
                bool wild=scene==RaidScenes.WildBreaks;                 // (no boss: as large as it is)
                player.raidSize=wild ? 1f : Larger(body);
                var middle=Vector3.zero;
                int there=0;
                for (int i=0;i<4;i++)
                {
                    var actor=i<party.Length ? party[i] : null;
                    player.castActors[i+1]=actor ? actor.transform : null;
                    if (!actor) continue;
                    player.cast["DEF0"+(i+1)]=actor.transform;
                    middle+=actor.transform.position;
                    there++;
                }
                player.cast["DEF"]=player.cast["DEF01"]=first.transform;
                player.castActors[5]=trainer ? trainer.transform : null;
                if (trainer) player.cast["TR_1"]=trainer.transform;
                player.moveBystanders=Array.Empty<Transform>();
                player.moveAction=action;
                player.nativePosition=node;
                player.battleCamera=Camera.allCameras.First(c=>c.name=="BattleCamera_Main");
                player.stage=new GameObject("Raid scene "+scene);
                var aim=new GameObject("AIM_TARGET").transform;         // (where the last attack strikes)
                aim.SetParent(player.stage.transform,false);
                aim.position=middle/there;
                player.cast["AIM_TARGET"]=aim;
                var crystal=new GameObject("BG_OBJ_1").transform;       // (the shield's middle)
                crystal.SetParent(player.stage.transform,false);
                crystal.SetPositionAndRotation(body?.center ?? boss.transform.position,boss.transform.rotation);
                player.cast["BG_OBJ_1"]=crystal;
                player.violetMove=true;
                player.moveUserSize=size;
                player.moveTargetSize=first.GetComponent<PcBattleModel>()?.MoveSize ?? -1;
                player.moveTrack=new TrinityTimeline(File.ReadAllBytes(file),wild ? (field,value)=>TrinityTimeline.MoveCondition(field,value,true,true,size) : RaidScenes.Condition);
                var events=player.moveTrack.Events;
                var bound=PcRaidFiles.Banks(folder);
                var emitted=events.Where(c=>c.Command=="Particle/Emit").Select(c=>c.Target).ToHashSet();
                // an effect that hangs on Violet's camera, or on somebody who is not there, is left out with all it does
                bound.ExceptWith(events.Where(c=>c.Command is "GameObject/AttachTransform" or "GameObject/Attach" or "GameObject/SetTranslation" &&
                    c.Name("Target") is {Length:>0} on && on!=c.Target && player.FindActor(on)==null && !emitted.Contains(on)).Select(c=>c.Target));
                var ordered=events.Where(c=>RaidScenes.Plays(c,bound,emitted) && !player.Absent(c)).OrderBy(c=>c.Start).ToArray();
                events.Clear();
                events.AddRange(ordered);
                foreach (var cue in ordered.Where(c=>TrinityTimeline.MoveField(c.Command,c.Target)))
                {
                    var rgb=cue.Vector("RGB");
                    player.FieldKey(cue,new Color(rgb.x,rgb.y,rgb.z));
                }
                foreach (var cue in ordered.Where(c=>c.Command=="Light/ResetDirectApplier")) player.FieldKey(cue,Color.white);
                player.moveFeedback=new TrinityTimeline.FeedbackTrack(ordered);
                // the shield that stays reads the same programs while the scene that raised it still runs
                player.particleShaders=PcSharedBundle.Acquire(PcMods.ModFilePath($"NatDex/Moves/{scene}/particles.bundle"));
                player.deferBinds=true;
                try { player.PrepareMove(folder,scene,-1,null,null); }
                finally { player.deferBinds=false; }
                // what stands on the boss grows with it (an effect that asks for the boss's size gets it there: ActorSizeScale)
                foreach (var on in ordered.Where(c=>c.Command is "GameObject/SetTranslation" or "GameObject/Attach" or "GameObject/AttachTransform" && player.OnBoss(c.Name("Target"))))
                    if (player.moveMounts.TryGetValue(on.Target,out var mount) && mount && !player.moveAdjust.ContainsKey(mount)) player.AdjustMount(mount,player.raidSize);
                player.PrepareMovePost(ordered,scene);
                player.fitMoveOpening=events.Any(Composition);
                player.StartWhenBound("raid "+scene,()=>{
                    if (ordered.Length>0 || player.fitMoveOpening) player.RegisterCamera();
                    player.Playing=true;
                    GC.Collect(GC.MaxGeneration,GCCollectionMode.Forced,false);
                    Debug.Log($"[Raid] scene {scene} ready, {player.effects.Count} emitters, {events.Count} cues");
                });
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Raid] scene {scene}: {e}");
                Destroy(player);
                return false;
            }
        }

        /// <summary>Ends a raid's scene before its time and gives back all it took: camera, light, trainer.</summary>
        internal void EndRaid()
        {
            if (cast==null) return;
            binding=false;
            whenBound=null;
            pendingBanks.Clear();
            Finish();
        }

        // An actor's cue without the actor (a place whose Pokemon is out, no trainer's model).
        bool Absent(Cue cue) => (cue.Target.StartsWith("DEF0",StringComparison.Ordinal) || cue.Target=="TR_1") && FindActor(cue.Target)==null;

        // The commands a move's playback does not know. True: done.
        bool RaidCue(Cue cue,int index)
        {
            if (cast==null) return false;
            switch (cue.Command)
            {
                case "GameObject/Attach":
                    castHolds.RemoveAll(h=>h.mount==moveMounts[cue.Target]);
                    castHolds.Add((moveMounts[cue.Target],Anchor(cue)));
                    return true;
                case "Audio/PostEventGlobal":
                    if (moveSounds.TryGetValue(index,out var sound)) speakers.Post(sound,attacker,false);
                    return true;
                case "Animation/SetBool" when cue.Target=="ATK" && cue.Flag("Param") && cue.Name("Name") is "down01_bool":
                    moveAction("boss_down",0);
                    return true;
                case "Animation/SetTrigger" when cue.Name("Trigger")=="damage_trigger" && cue.Target.StartsWith("DEF",StringComparison.Ordinal):
                    if (FindActor(cue.Target) is { } hit)
                    {
                        moveAction("damage_trigger",Math.Max(CastSide(hit),1));
                        foreach (var model in hit.GetComponents<PcBattleModel>())
                            if (model.enabled) model.StartReaction(1,false);
                        foreach (var native in hit.GetComponents<PcNativeTakes>())
                            if (native.enabled) native.CueDamage(1,false);
                    }
                    return true;
                case "Animation/SetTrigger" when cue.Target=="ATK" && cue.Name("Trigger")=="damage_trigger":
                    moveAction("boss_hit",0);
                    return true;
                case "Animation/SetBool": case "Animation/SetInt": case "Title/Battle/ResidentEffectVisible": case "Title/Battle/CameraControlEnable": return true;
                case "Model/SetVisibility" when cue.Target=="DEF":
                    hideCast=!cue.Flag("Visibility");
                    MoveVisibility(!moveIsolated);
                    return true;
                case "Title/BlendColor/Rim": case "Title/BlendColor/RimBlend": case "Title/BlendColor/ResetRim":
                    if (FindActor(cue.Target) is { } lit) ActorRim(lit,cue,cue.Command=="Title/BlendColor/ResetRim");
                    return true;
                default: return false;
            }
        }

        // ---- the shield that stays on the boss ----
        const float Size=3f;                    // ej_raid_powercharge: raid_powercharge_loop, SetScale

        /// <summary>The effect Violet leaves on the boss while its shield is up. Goes with End, or with the boss.</summary>
        public static PcRaidShield Shield(GameObject boss,Func<Vector3> centre,Func<bool> shown)
        {
            if (!boss || !HasRaidScene(RaidScenes.ShieldUp) || string.IsNullOrEmpty(RaidFile(RaidScenes.ShieldUp,RaidScenes.LoopBank,"ptcl"))) return null;
            var node=new GameObject("Raid shield") {layer=boss.layer};
            var shield=node.AddComponent<PcRaidShield>();
            try { shield.Prepare(boss.transform,centre,shown,Size*Larger(Body(boss))); return shield; }
            catch (Exception e)
            {
                Debug.LogWarning("[Raid] shield: "+e);
                Destroy(node);
                return null;
            }
        }

        internal void PrepareShield(AssetBundle shaders,float size)
        {
            string file=RaidFile(RaidScenes.ShieldUp,RaidScenes.LoopBank,"ptcl");
            battleCamera=Camera.allCameras.First(c=>c.name=="BattleCamera_Main");
            violetMove=true;
            PrepareSvBloom(shaders,true);
            stage=new GameObject("Raid shield bank") {layer=gameObject.layer};
            stage.transform.localScale=Vector3.one*size;
            pendingBanks.Enqueue(Step(()=>{ crownPrograms=shaders; moveTrack=new TrinityTimeline(3600); }).GetEnumerator());
            deferBinds=true;
            try { MoveBank(Path.GetDirectoryName(file),Path.GetFileNameWithoutExtension(file),stage.transform,0,int.MaxValue,false); }
            finally { deferBinds=false; }
            StartWhenBound("Raid shield",()=>{ crownPrograms=null; moveTrack=null; });
        }
    }

    /// <summary>Draws the lasting effect of a raid's shield (PcMegaSequence.Shield).</summary>
    public sealed class PcRaidShield : MonoBehaviour
    {
        float size;
        PcMegaSequence host;
        AssetBundle shaders;
        Transform boss;
        Func<Vector3> centre;
        Func<bool> shown;
        float age;

        internal void Prepare(Transform on,Func<Vector3> at,Func<bool> visible,float scale)
        {
            size=scale;
            boss=on;
            centre=at;
            shown=visible;
            shaders=PcSharedBundle.Acquire(PcMods.ModFilePath($"NatDex/Moves/{RaidScenes.ShieldUp}/particles.bundle"));
            host=gameObject.AddComponent<PcMegaSequence>();
            host.PrepareShield(shaders,size);
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering+=View;
        }

        void LateUpdate()
        {
            if (!boss || !host) { Destroy(gameObject); return; }
            if (host.Binding) { host.HideCrown(); return; }
            host.DrawCrown((int)(age*60),centre(),boss.rotation,size,shown());
            age+=Time.deltaTime;
        }

        void View(UnityEngine.Rendering.ScriptableRenderContext context,Camera camera)
        {
            if (host && isActiveAndEnabled) host.ViewCrown(camera);
        }

        public void End() { if (this) Destroy(gameObject); }

        void OnDestroy()
        {
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering-=View;
            if (shaders) PcSharedBundle.Release(shaders);
        }
    }
}
#endif
