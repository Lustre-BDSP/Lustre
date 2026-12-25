// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 6, batch 1): SmartPoint.Rendering.Fxaa - Build / Record.
// Written from its interface and the clean-room pilot 6 spec only.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using PcPlatform;

namespace SmartPoint.Rendering
{
    public partial class Fxaa : SmartPoint.Rendering.ImageEffectObject
    {
        public override CommandBuffer Build(RenderTargetIdentifier sourceRT, out RenderTargetIdentifier resultRT, bool feedbackCameraTarget = true)
        {
            pcReady = false;
            Destroy();
            InstantiateMaterials();

            // Ours (Luminescent pack): every material instance gets a pass-through shader.
            if (global::Lumi.LumiMode.On)
            {
                global::Lumi.Rendering.UseLumiPassThrough(materialInstances);
            }

            fxaaMaterial = materialInstances[0];

            PcPlan(sourceRT, out resultRT, feedbackCameraTarget);

            if (pcOwnTemporary && sourceRT == resultRT)
            {
                UnityEngine.Debug.LogError(global::PcPlatform.PcGameText.Lit(3371));
            }

            return null;
        }

        public override void Record(PcEffectFrame frame)
        {
            if (!pcReady || materialInstances == null)
            {
                return;
            }

            TextureHandle own = PcBegin(frame, RenderTextureFormat.ARGB32);

            if (PcEffectOptions.IsOn(PcEffectKind.Fxaa))
            {
                PcFinish(frame, own, materialInstances[0]);
                return;
            }

            // Off (ours): the same final step of the route, but the material draw sees a texel size of (0, 0, w, h):
            // every anti-aliasing tap reads the centre pixel, the colour grading still runs.
            Material material = materialInstances[0];
            Vector4 texelSize = new Vector4(0f, 0f, frame.PictureWidth, frame.PictureHeight);

            if (pcOwnTemporary)
            {
                frame.BlitWithTexelSize(own, frame.Picture, material, texelSize);
                return;
            }

            if (pcSource == PcEffectTarget.Picture && pcResult == PcEffectTarget.Picture)
            {
                TextureHandle intermediate = PcHandle(frame, PcEffectTarget.Intermediate);
                frame.Copy(frame.Picture, intermediate);
                frame.BlitWithTexelSize(intermediate, frame.Picture, material, texelSize);
                return;
            }

            frame.BlitWithTexelSize(PcHandle(frame, pcSource), PcHandle(frame, pcResult), material, texelSize);
        }
    }
}
