// PC platform layer: the sounds of an Alpha Pokemon's appearance, from the player's own Legends: Z-A or Legends: Arceus dump
// (AlphaSounds, NatDex/Alpha). Nothing imported: silent.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed class PcAlphaSound : MonoBehaviour
    {
        static PcAlphaSound instance;
        readonly Dictionary<string,AudioClip> clips=new(StringComparer.Ordinal);
        AudioSource source;

        /// <summary>Plays roar or found (AlphaSounds.Files) at that volume, 0..1. False: not imported, or not readable.</summary>
        public static bool Play(string name,float volume)
        {
            if (Array.IndexOf(AlphaSounds.Files,name)<0 || !(volume>0f)) return false;
            if (!instance)
            {
                var go=new GameObject("PcAlphaSound") { hideFlags=HideFlags.HideInHierarchy };
                DontDestroyOnLoad(go);
                instance=go.AddComponent<PcAlphaSound>();
                instance.source=go.AddComponent<AudioSource>();
                instance.source.playOnAwake=false;
            }
            var clip=instance.Clip(name);
            if (!clip) return false;
            instance.source.PlayOneShot(clip,Mathf.Clamp01(volume));
            return true;
        }

        AudioClip Clip(string name)
        {
            if (clips.TryGetValue(name,out var clip)) return clip;
            clips.Add(name,null);       // (a missing or broken file is asked for once)
            string file=PcMods.ModFilePath("NatDex/Alpha/"+name+".wav");
            if (file==null) return null;
            try
            {
                var (rate,channels,pcm)=NatDexMoveMedia.Wave(File.ReadAllBytes(file));
                var samples=new float[pcm.Length];
                for (int i=0;i<pcm.Length;i++) samples[i]=pcm[i]/32768f;
                clip=AudioClip.Create("Alpha "+name,pcm.Length/channels,channels,rate,false);
                clip.SetData(samples,0);
                clips[name]=clip;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Debug.LogWarning("[Alpha] sound "+name+": "+e.Message);
            }
            return clip;
        }
    }
}
#endif
