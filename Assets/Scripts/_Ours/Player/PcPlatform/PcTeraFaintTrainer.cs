// PC platform layer: play Violet's linked trainer reactions during a Terastal faint.
#if !SWITCH
using System;
using System.IO;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        internal int RecallBallId;
        GameObject recallBall;
        bool ballChecked;
        internal bool TryRecallBall()
        {
            if (!HasFaintRecall || faintTrainerRig==null || ballChecked) return false;
            ballChecked=true;
            var socket=faintTrainerRig.Socket(DownActions.Socket);
            if (!socket) return false;
            try
            {
                // Use the player's own imported prop when available.
                var trace=Environment.GetEnvironmentVariable("LUSTRE_MEGA_TRACE")=="1"
                    ? System.Diagnostics.Stopwatch.StartNew() : null;
                recallBall=MakeFaintBall(RecallBallId,socket);
                if (trace!=null) Debug.Log($"[Tera] Recall ball bind {trace.Elapsed.TotalMilliseconds:0.0} ms");
                if (!recallBall) return false;
                FaintBallCenter=()=>recallBall ? recallBall.transform.position : (Vector3?)null;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Tera] Recall prop unavailable: "+e.Message);
                return false;
            }
        }
        internal void DrawRecallBall(int tick)
        {
            if (recallBall) recallBall.SetActive(tick>=DownActions.BallShow && tick<DownActions.BallHide);
        }
        internal void ReleaseRecallBall()
        {
            if (recallBall) Destroy(recallBall);
            recallBall=null;
            FaintBallCenter=null;
        }
        GameObject faintTrainerActor;
        PcMegaTrainer faintTrainerRig;
        TeraFaintActions faintActions;
        TeraFaintActions.Trainer faintTrainerMotion;
        int trainerHandoff;

        // Only the on-foot Full cut owns the trainer. The original trainer's
        // animator keeps running underneath the temporary rig for the handoff.
        internal void PrepareFaintTrainer(GameObject actor,TeraFaintActions actions,int nativeRecallTick=int.MaxValue)
        {
            ReleaseFaintTrainer();
            if (!actor || actions==null) return;
            string bundle=PcMods.ModFilePath("NatDex/TeraScene/particles.bundle");
            if (string.IsNullOrEmpty(bundle)) return;
            string folder=Path.GetDirectoryName(bundle);
            try
            {
                // The activation consumes the outfit prefetch. Withstand builds
                // a fresh rig, so unpack the non-readable body again during the
                // lead-in, independently of the imported trainer motions.
                PrewarmTrainer(actor);
                byte[] Read(string name)=>File.ReadAllBytes(Path.Combine(folder,TeraMedia.FileName(name)));
                if (!PcPrewarm.Take("recall trainer:"+folder,out faintTrainerMotion))
                    faintTrainerMotion=new TeraFaintActions.Trainer(Read);
                faintActions=actions;
                trainerHandoff=nativeRecallTick;
                faintTrainerActor=actor;
            }
            catch (FileNotFoundException) { } // An older import can have the orb but no recall clips.
            catch (Exception ex) { Debug.LogWarning("[Tera] Faint trainer unavailable: "+ex.Message); }
        }

        internal bool WaitingForTrainer => faintTrainerRig!=null && faintActions!=null;

        internal void DrawFaintTrainer(int tick)
        {
            if (faintActions==null || tick<faintActions.Withstand[0]) return;
            if (tick>=trainerHandoff || !faintTrainerActor || !faintTrainerActor.activeInHierarchy ||
                tick>=faintTrainerMotion.EndTick(faintActions))
            {
                ReleaseFaintTrainer();
                return;
            }
            try
            {
                if (faintTrainerRig==null)
                {
                    var trace=Environment.GetEnvironmentVariable("LUSTRE_MEGA_TRACE")=="1"
                        ? System.Diagnostics.Stopwatch.StartNew() : null;
                    faintTrainerRig=new PcMegaTrainer(faintTrainerActor,faintRig:faintTrainerMotion.Rig);
                    if (trace!=null) Debug.Log($"[Tera] Withstand rig bind {trace.Elapsed.TotalMilliseconds:0.0} ms");
                }
                // The second withstand trigger exits the hold. The controller
                // enters ball_return_bool from battlewait_loop once the end
                // action has played, even if the bool was already set.
                int recall=faintTrainerMotion.RecallStart(faintActions);
                bool returning=tick>=recall;
                var clips=returning ? faintTrainerMotion.Recall : faintTrainerMotion.Withstand;
                int start=returning ? recall : faintActions.Withstand[0];
                int end=returning ? faintActions.ReturnEnd : faintActions.Withstand[1];
                float fade=returning ? faintTrainerMotion.RecallFade : faintTrainerMotion.WithstandFade;
                var pose=TeraScene.Trainer.Sample(tick,start,end,clips[0],clips[1],clips[2]);
                float weight=1;
                if (tick>=end && tick<end+fade)
                {
                    var outgoing=TeraScene.Trainer.Sample(tick,start,int.MaxValue,clips[0],clips[1],clips[2]);
                    faintTrainerRig.ApplySample(outgoing.motion,outgoing.local);
                    weight=(tick-end)/fade;
                }
                faintTrainerRig.ApplySample(pose.motion,pose.local,weight);
                int idle=tick-faintActions.ReturnEnd-(faintTrainerMotion.Recall[2].Frames-1);
                if (idle>=0 && faintTrainerMotion.Wait!=null && faintTrainerMotion.WaitFade>0 && faintActions.BlendWait)
                    faintTrainerRig.ApplySample(faintTrainerMotion.Wait,idle%(faintTrainerMotion.Wait.Frames-1),
                        Mathf.Clamp01(idle/faintTrainerMotion.WaitFade));
            }
            catch (Exception ex)
            {
                ReleaseFaintTrainer();
                Debug.LogWarning("[Tera] Releasing faint trainer: "+ex.Message);
            }
        }

        internal void ReleaseFaintTrainer()
        {
            faintTrainerRig?.Dispose();
            faintTrainerRig=null;
            faintTrainerActor=null;
            faintActions=null;
            faintTrainerMotion=null;
        }
    }
}
#endif
