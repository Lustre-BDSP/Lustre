// PC platform layer: play Violet's down01 phases on the original battle rig.
#if !SWITCH
using System;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using Role = PcConvert.TrinityBattleModel.Role;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        GameObject faintOwner;
        TrinityModel faintSource;
        TrinityMotion[] faintTakes;
        PcNativeTakes faintPlayer;
        bool faintTemporary, faintBound;

        internal void PrepareFaintNative(GameObject actor,int species,int form)
        {
            EndFaintNative();
            if (!actor || species<=0) return;
            var path=PcMods.ModFilePath($"NatDex/Moves/Locators/{species}_{form}.lmotion");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                // TrinityBattleModel.WriteMotions stores a rig, a clip and material
                // keys per role. Native materials remain under the BDSP animator.
                using var stream=File.OpenRead(path);
                using var reader=new BinaryReader(stream);
                byte[] Block(int limit,bool read)
                {
                    int n=reader.ReadInt32();
                    if ((uint)n>limit || n>stream.Length-stream.Position)
                        throw new InvalidDataException("Invalid faint motion block");
                    if (!read) { stream.Position+=n; return null; }
                    var bytes=reader.ReadBytes(n);
                    if (bytes.Length!=n) throw new EndOfStreamException();
                    return bytes;
                }
                int count=reader.ReadByte();
                if (count>(int)Role.DownEnd+1) throw new InvalidDataException("Invalid motion count");
                var clips=new TrinityMotion[TrinityBattleModel.DownClips.Length];
                byte[] rig=null;
                for (int i=0;i<count;i++)
                {
                    var role=(Role)reader.ReadByte();
                    int index=Array.FindIndex(TrinityBattleModel.DownClips,x=>x.role==role);
                    var source=Block(4<<20,index>=0);
                    var clip=Block(16<<20,index>=0);
                    Block(16<<20,false);
                    if (index<0) continue;
                    rig??=source;
                    if (clips[index]!=null || !rig.SequenceEqual(source))
                        throw new InvalidDataException("Inconsistent faint motion set");
                    clips[index]=new TrinityMotion(clip);
                }
                if (clips.Any(c=>c==null)) return; // Pre-down01 import.
                var model=new TrinityModel();
                model.Skeleton(new TrinityTable(rig));
                faintSource=model;
                faintTakes=clips;
                faintOwner=actor;
            }
            catch (Exception ex) { Debug.LogWarning($"[Tera] Native faint {species}/{form}: {ex.Message}"); }
        }

        internal void DrawFaintNative(TeraFaintActions actions,int tick)
        {
            if (!faintOwner || actions==null || tick<actions.Down) return;
            try
            {
                // The crown can remain for many turns. Only take over animation
                // when down01_bool actually changes, after normal move playback.
                if (!faintBound)
                {
                    faintPlayer=faintOwner.GetComponents<PcNativeTakes>().FirstOrDefault(t=>t.enabled);
                    faintTemporary=!faintPlayer;
                    if (faintTemporary) faintPlayer=faintOwner.AddComponent<PcNativeTakes>();
                    var target=faintPlayer.BeginSignature(faintSource);
                    faintBound=true;
                    foreach (var take in faintTakes)
                    {
                        int rotations=take.Bones.Values.Count(t=>t[1]!=null);
                        MotionVariants.RetargetSignature(take,faintSource,target,1,true);
                        if (take.Bones.Count==0 || take.Bones.Values.Count(t=>t[1]!=null)*2<rotations)
                            throw new InvalidDataException("Incompatible native faint rig");
                    }
                }
                double seconds=actions.DownTicks(tick)/60.0;
                var motion=faintTakes[0];
                if (tick>=actions.Release)
                {
                    motion=faintTakes[2];
                    seconds-=actions.DownTicks(actions.Release)/60.0;
                }
                else if (seconds>=motion.Duration)
                {
                    seconds-=motion.Duration;
                    motion=faintTakes[1];
                    seconds%=Math.Max(1.0/motion.Fps,motion.Duration);
                }
                var part=motion.Section(seconds,out float frame);
                faintPlayer.SampleSignature(part,frame);
            }
            catch (Exception ex)
            {
                EndFaintNative();
                Debug.LogWarning("[Tera] Native faint pose: "+ex.Message);
            }
        }

        internal void EndFaintNative()
        {
            if (faintPlayer)
            {
                if (faintBound) faintPlayer.EndSignature();
                if (faintTemporary) { faintPlayer.enabled=false; Destroy(faintPlayer); }
            }
            faintBound=faintTemporary=false;
            faintPlayer=null;
            faintOwner=null;
            faintSource=null;
            faintTakes=null;
        }
    }
}
#endif
