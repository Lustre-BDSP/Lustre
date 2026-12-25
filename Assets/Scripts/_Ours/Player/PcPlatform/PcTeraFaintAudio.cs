// PC platform layer: play Violet's actor cues during a Terastal faint.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        readonly Queue<(int tick,string name,string file)> faintSounds=new();

        void PrepareFaintAudio(TrinityTimeline timeline)
        {
            faintSounds.Clear();
            foreach (var cue in timeline.Events.Where(c=>c.Target=="ATK" && c.Command=="Audio/PostEventAtObject")
                .OrderBy(c=>c.Start))
            {
                string name=cue.Name("EventName");
                string stem=$"NatDex/TeraScene/{NatDexVoice.Hash(name):x8}";
                string file=PcMods.ModFilePath(stem+".wav") ?? PcMods.ModFilePath(stem+".wem");
                if (!File.Exists(file)) continue; // older imports only have activation sounds
                faintSounds.Enqueue((cue.Start,name,file));
                PcPrewarm.ParseSound(file);
            }
        }

        internal void DrawFaintAudio(int tick)
        {
            // Render ticks can repeat or skip. Consume each post exactly once.
            while (faintSounds.Count>0 && faintSounds.Peek().tick<=tick)
            {
                var cue=faintSounds.Dequeue();
                if (cue.tick>=DownActions.Shrink.Start-50 && FaintBallCenter==null) continue;
                AudioClip clip=null;
                GameObject speaker=null;
                try
                {
                    var (rate,channels,samples)=PcPrewarm.Take(PcPrewarm.Sound(cue.file),out (int,int,float[]) decoded)
                        ? decoded : PcPrewarm.DecodeSound(cue.file);
                    clip=AudioClip.Create(cue.name,samples.Length/channels,channels,rate,false);
                    if (!clip.SetData(samples,0)) throw new InvalidDataException("Invalid faint sound");
                    // The clip tails outlive the crystal and its battler. The
                    // scene owns this one-shot instead of the disappearing rig.
                    speaker=new GameObject(cue.name);
                    var source=speaker.AddComponent<AudioSource>();
                    source.playOnAwake=false;
                    source.clip=clip;
                    source.Play();
                    float lifetime=clip.length*Mathf.Max(1,Time.timeScale);
                    Destroy(speaker,lifetime);
                    Destroy(clip,lifetime);
                }
                catch (Exception ex)
                {
                    if (speaker) Destroy(speaker);
                    if (clip) Destroy(clip);
                    Debug.LogWarning("[Tera] Faint audio unavailable for "+cue.name+": "+ex.Message);
                }
            }
        }
    }
}
#endif
