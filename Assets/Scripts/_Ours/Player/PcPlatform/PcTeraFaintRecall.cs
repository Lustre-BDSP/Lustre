// PC platform layer: play Violet's OutDead return effects on the supplied ball socket.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using PcConvert;
using UnityEngine;
using Cue = PcConvert.TrinityTimeline.Cue;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        internal Func<Vector3?> FaintBallCenter;
        TeraFaintRecall recallTrack;
        readonly List<(Transform mount,TeraFaintRecall.Layer layer,List<Effect> draws)> recallLayers=new();
        GameObject recallStage;
        Vector3 recallBody;
        Quaternion recallFacing;
        Vector3? beamOrigin,returnTarget;
        bool recallPlaced;
        int recallReady;
        internal bool HasFaintRecall=>recallTrack!=null && recallReady==recallTrack.Layers.Length;

        void PrepareFaintRecall(string folder,string timeline)
        {
            string FileOf(string resource)=>Path.Combine(folder,TeraMedia.FileName(resource));
            // A previous conversion has the faint scene without the linked
            // return banks. Leave it on the native recall until reimport.
            foreach (string bank in TeraFaintRecall.Resources())
                if (!File.Exists(FileOf(bank))) return;
            recallTrack=new TeraFaintRecall(path=>File.ReadAllBytes(FileOf(path)),timeline);
            // The return actors have absolute SetScale and no AdjustScaleTarget.
            // In particular the mask stage is under Ogerpon's origin. ATK
            // shrinks to zero by tick 300, before the beam and bullet finish.
            recallStage=Own(new GameObject("Tera return") { layer=gameObject.layer });
            recallStage.SetActive(false);
            foreach (var layer in recallTrack.Layers)
            {
                var mount=new GameObject("Recall "+layer.Target){layer=gameObject.layer}.transform;
                mount.SetParent(recallStage.transform,false);
                var draws=new List<Effect>();
                recallLayers.Add((mount,layer,draws));
                int first=0;
                IEnumerable<int> Load()
                {
                    first=effects.Count;
                    string key=Path.GetFileNameWithoutExtension(TeraMedia.FileName(layer.Bank));
                    foreach (int step in MoveBankSteps(folder,key,mount,layer.Start,layer.Stop,layer.Kill,layer.Fade,true))
                        yield return step;
                    if (effects.Count>first) recallReady++;
                }
                pendingBanks.Enqueue(Tolerant(Load(),"[Tera] Recall "+layer.Target+" unavailable: ").GetEnumerator());
                pendingBanks.Enqueue(Step(()=>
                {
                    for (int i=first;i<effects.Count;i++)
                    {
                        effects[i].Renderer.enabled=false;
                        draws.Add(effects[i]);
                    }
                    effects.RemoveRange(first,effects.Count-first);
                }).GetEnumerator());
            }
        }

        void HideFaintRecall()
        {
            if (recallStage) recallStage.SetActive(false);
        }

        void DrawFaintRecall(int tick,Quaternion rotation,Vector3 body)
        {
            var track=recallTrack;
            if (!HasFaintRecall || tick<track.Length.Start || FaintBallCenter==null) return;
            if (!recallStage.activeSelf) recallStage.SetActive(true);
            // SetTranslation snapshots the two endpoints. AttachTransform
            // belongs to the ball prop, not to the flash or the beam. Keeping
            // the original centre also survives the actor shrinking to zero.
            if (!recallPlaced)
            {
                recallBody=body;
                recallFacing=rotation;
                beamOrigin=FaintBallCenter();
                recallPlaced=true;
                if (!beamOrigin.HasValue) Debug.LogWarning("[Tera] Missing recall ball centre");
            }
            if (tick>=track.Travel.Start && !returnTarget.HasValue)
                returnTarget=FaintBallCenter();

            foreach (var (mount,layer,draws) in recallLayers)
            {
                if (tick<layer.Start || layer.Kill && tick>=layer.Stop ||
                    layer.Target=="beam" && !beamOrigin.HasValue ||
                    layer.Target=="bullet" && !returnTarget.HasValue)
                {
                    foreach (var fx in draws) fx.Renderer.enabled=false;
                    continue;
                }
                var position=recallBody;
                var facing=recallFacing;
                var scale=new Vector3(layer.Scale.x,layer.Scale.y,layer.Scale.z);
                if (layer.Target=="beam")
                {
                    position=beamOrigin.Value;
                    var delta=recallBody-position;
                    facing=Aim(track.BeamAim,delta);
                    scale.y=TrinityTimeline.LengthScale(delta.magnitude,track.Length.Scalar("BaseLength"),false,true,false).y;
                    var end=track.EndScale;
                    scale=Vector3.Lerp(scale,new Vector3(end.x,end.y,end.z),Weight(track.Collapse));
                }
                else if (layer.Target=="bullet")
                {
                    var delta=returnTarget.Value-recallBody;
                    position=Vector3.Lerp(recallBody,returnTarget.Value,Weight(track.Travel));
                    facing=Quaternion.Slerp(Quaternion.identity,Aim(track.BulletAim,delta),Weight(track.BulletAim));
                }
                mount.localScale=scale;
                mount.SetPositionAndRotation(position,facing);
                foreach (var fx in draws) Draw(fx,tick);
            }

            float Weight(Cue cue)=>TrinityTimeline.Ease(cue.OptionalEase,cue.Start,cue.End,tick);
            static Quaternion Aim(Cue cue,Vector3 delta) =>
                TrinityTimeline.Aim(delta.x,delta.y,delta.z,cue.Integer("AxisType"),
                    cue.Scalar("OffsetRotateX"),cue.Scalar("OffsetRotateY")) is { } turn ?
                    Quaternion.Euler(turn.pitch,turn.yaw,0) : Quaternion.identity;
        }
    }
}
#endif
