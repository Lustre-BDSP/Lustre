// PC platform layer: decode imported move sounds alongside their particle banks.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using PcConvert;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        Dictionary<string,AudioClip> moveClips;
        bool? moveAudioDiag;

        AudioSource MoveSound(string path,string name,bool wave)
        {
            // Expect the same missing-file, header and codec failures as the
            // synchronous path, while BeginMove can still decline the move.
            moveClips??=new(StringComparer.Ordinal);
            if (!moveClips.TryGetValue(path,out var clip))
            {
                bool diag=moveAudioDiag??=(PcSettingsIni.Get("probe_diag")=="1");
                long start=diag ? Stopwatch.GetTimestamp() : 0;
                var bytes=File.ReadAllBytes(path);
                int rate,channels,length;
                if (wave) (rate,channels,length)=NatDexMoveMedia.WaveLayout(bytes);
                else (rate,channels,_,length)=NatDexVoice.WemLayout(bytes);
                clip=Own(AudioClip.Create(name,length/channels,channels,rate,false));
                if (!clip) throw new InvalidDataException("Invalid sound "+name);
                moveClips.Add(path,clip);
                var decode=DecodeMoveSound(bytes,wave,diag);
                long setup=diag ? Stopwatch.GetTimestamp()-start : 0;
                pendingBanks.Enqueue(BindMoveSound(clip,decode,diag,setup));
            }
            return MoveSpeaker(clip);
        }

        PcMoveSound speakers;
        AudioSource MoveSpeaker(AudioClip clip)
        {
            // Repeated posts share their clip, never the playing source.
            GameObject emitter=stage;
            if (violetMove)
            {
                if (!speakers)
                {
                    var root=new GameObject("Move audio");
                    root.transform.SetParent(stage.transform,false);
                    speakers=root.AddComponent<PcMoveSound>();
                }
                emitter=new GameObject(clip.name);
                emitter.transform.SetParent(speakers.transform,false);
            }
            var source=emitter.AddComponent<AudioSource>();
            source.playOnAwake=false;
            source.clip=clip;
            return source;
        }

        // The worker owns only managed bytes. Abandoning a pending bind
        // doesn't retain the stage or post any work to a destroyed component.
        // Observe failures even if the move is cancelled before upload.
        static Task<(float[] samples,long ticks,Exception error)> DecodeMoveSound(byte[] bytes,bool wave,bool diag) =>
            Task.Run<(float[],long,Exception)>(()=>
            {
                long start=diag ? Stopwatch.GetTimestamp() : 0;
                try
                {
                    var decoded=PcPrewarm.DecodeSound(bytes,wave);
                    return (decoded.samples,diag ? Stopwatch.GetTimestamp()-start : 0,null);
                }
                catch (Exception e) { return (null,0,e); }
            });

        // BindSome services this queue before the move clock starts. Only
        // the Unity upload consumes its main-thread binding budget.
        static IEnumerator<int> BindMoveSound(AudioClip clip,Task<(float[] samples,long ticks,Exception error)> decode,
            bool diag,long setup)
        {
            while (!decode.IsCompleted) yield return ParseWait;
            var (samples,ticks,error)=decode.GetAwaiter().GetResult();
            if (error!=null) throw new InvalidDataException("Cannot decode "+clip.name,error);
            long start=diag ? Stopwatch.GetTimestamp() : 0;
            if (!clip.SetData(samples,0)) throw new InvalidDataException("Invalid sound "+clip.name);
            if (diag)
            {
                long upload=Stopwatch.GetTimestamp()-start;
                double ms=1000d/Stopwatch.Frequency;
                Debug.Log($"[SV move] probe_diag: {clip.name} audio main setup {setup*ms:F2} ms, worker {ticks*ms:F2} ms, main upload {upload*ms:F2} ms, frame {Time.frameCount}");
            }
        }
    }

    // Violet's event post is a one-shot. A successful visual timeline can
    // end while the voice is still audible. Until then this group remains a
    // child of the move, so an interrupted scene stops it with the stage.
    internal sealed class PcMoveSound : MonoBehaviour
    {
        readonly List<(AudioSource source,Transform follow,int frame)> posted=new();
        readonly HashSet<AudioClip> retained=new();
        bool detached;

        internal void Post(AudioSource source,Transform target,bool atLocation)
        {
            if (target) source.transform.position=target.position;
            source.Play();
            posted.Add((source,atLocation ? null : target,Time.frameCount));
        }

        void UpdateVoices()
        {
            for (int i=posted.Count-1;i>=0;i--)
            {
                var (source,follow,frame)=posted[i];
                if (!source || !TrinityTimeline.KeepPostedVoice(frame,Time.frameCount,source.isPlaying,AudioListener.pause))
                    posted.RemoveAt(i);
                else if (follow) source.transform.position=follow.position;
            }
        }

        internal void Complete(List<UnityEngine.Object> owned)
        {
            UpdateVoices();
            if (posted.Count==0) return;
            // Keep the existing playhead, including overlapping uses of one
            // clip. A vanished prop leaves its speaker at the last position.
            transform.SetParent(null,true);
            detached=true;
            foreach (var voice in posted)
                if (owned.Remove(voice.source.clip)) retained.Add(voice.source.clip);
        }

        void LateUpdate()
        {
            UpdateVoices();
            if (detached && posted.Count==0) Destroy(gameObject);
        }

        void OnDestroy()
        {
            foreach (var clip in retained) if (clip) Destroy(clip);
        }
    }
}
#endif
