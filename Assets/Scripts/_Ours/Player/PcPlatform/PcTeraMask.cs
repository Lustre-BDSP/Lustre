// PC platform layer: run the supplied Violet accessory on Ogerpon's rig.
#if !SWITCH
using System;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        bool maskRearHidden;
        MoveProp maskProp;
        TeraMask maskGraph;
        Material feelers;
        Vector4 maskUV;
        PcBattleModel maskBody;
        int maskDamageTick=-1, maskReaction;
        static string MaskKey(string folder,int type)=>Path.Combine(folder,TeraMedia.FileName(TeraMedia.MaskObject(type)));
        static TeraMask LoadMask(string folder,int type)
        {
            var cache=new System.Collections.Generic.Dictionary<string,byte[]>();
            return new TeraMask(type,name=>
            {
                if (!cache.TryGetValue(name,out var data))
                    cache[name]=data=File.ReadAllBytes(Path.Combine(folder,TeraMedia.FileName(name)));
                return data;
            });
        }

        Transform PrepareMask(string folder,AssetBundle shaders,int type,Transform jewel)
        {
            if (!PcPrewarm.Take(MaskKey(folder,type),out maskGraph))
                maskGraph=LoadMask(folder,type);
            var surfaces=MaskSurfaces(maskGraph,folder,shaders);
            feelers=surfaces["body_c"];
            maskUV=feelers.GetVector("_DisplacementUV");
            maskBody=transform.parent.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled);
            maskReaction=maskBody ? maskBody.ReactionNumber : 0;
            maskProp=new MoveProp {Root=jewel,Start=0,ActorPieces=new()};
            BindProp("Mask",maskGraph.Rig,surfaces,maskProp,null);
            moveMounts.Remove("Mask");
            moveProps.Remove("Mask");
            Debug.Log("[Tera] Animated crystal mask ready, type="+type);
            return maskProp.Bones[maskGraph.Socket];
        }

        void DrawMask(int tick,bool visible)
        {
            if (maskProp==null) return;
            maskProp.Root.gameObject.SetActive(visible);
            if (!visible) return;
            if (maskBody && maskReaction!=maskBody.ReactionNumber)
            {
                maskDamageTick=tick;
                maskReaction=maskBody.ReactionNumber;
            }
            var pose=maskGraph.Pose(tick/60f,maskRearHidden,maskDamageTick<0 ? -1 : (tick-maskDamageTick)/60f);
            maskProp.Motion=pose.motion;
            maskProp.Offset=pose.frame;
            maskProp.Pose(0);
            var uv=maskUV;
            if (pose.motion.LayerTranslation.ContainsKey(("body_c",3)))
                (uv.z,uv.w)=TeraMask.Offset(pose.motion,pose.frame);
            feelers.SetVector("_DisplacementUV",uv);
        }
    }
}
#endif
