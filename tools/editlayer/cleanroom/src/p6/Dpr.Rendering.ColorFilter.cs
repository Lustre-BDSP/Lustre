// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 6, batch 2): Dpr.Rendering.ColorFilter - Build / Record.
// Written from its interface, Batch2.interface.md and the clean-room pilot 6 spec only.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using PcPlatform;

namespace Dpr.Rendering
{
    public partial class ColorFilter : global::SmartPoint.Rendering.ImageEffectObject
    {
        public override CommandBuffer Build(RenderTargetIdentifier sourceRT, out RenderTargetIdentifier resultRT, bool feedbackCameraTarget = true)
        {
            pcReady = false;
            Destroy();
            InstantiateMaterials();

            _colorFilteMaterial = materialInstances[0];

            // The common routing decides what Record does ...
            PcPlan(sourceRT, out resultRT, feedbackCameraTarget);

#if !SWITCH
            // Ours: the reported identifier is the one PcPlan routed Record to write, so an effect after
            // this one in a filter chain reads the filtered picture (shipped reported its own answer, which for a non-final
            // filter with an intermediate is the camera target while Record writes the intermediate).
#else
            // ... then the reported identifier is the shipped colour filter's own answer.
            RenderTargetIdentifier cameraTarget = new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget);
            RenderTargetIdentifier currentActive = new RenderTargetIdentifier(BuiltinRenderTextureType.CurrentActive);
            RenderTexture intermediate = temporaryRT;
            if (intermediate == null)
            {
                resultRT = feedbackCameraTarget ? cameraTarget : currentActive;
            }
            else if (feedbackCameraTarget)
            {
                resultRT = currentActive;
            }
            else
            {
                resultRT = sourceRT == currentActive ? new RenderTargetIdentifier(intermediate) : cameraTarget;
            }
#endif

            return null;
        }

        public override void Record(PcEffectFrame frame)
        {
            if (!pcReady || materialInstances == null)
            {
                return;
            }

            if (!PcEffectOptions.IsOn(PcEffectKind.ColorFilter))
            {
                PcPassThrough(frame);
                return;
            }

            if (pcOwnTemporary)
            {
                // The sequence filter: a copy of the picture in the picture's own format, tinted back over the picture.
                TextureHandle copy = frame.TemporaryLikePicture(global::PcPlatform.PcGameText.Lit(3365), FilterMode.Bilinear);
                frame.Copy(frame.Picture, copy);
                frame.Blit(copy, frame.Picture, materialInstances[0]);
                return;
            }

            TextureHandle own = PcBegin(frame, RenderTextureFormat.ARGB32);
            PcFinish(frame, own, materialInstances[0]);
        }
    }
}
