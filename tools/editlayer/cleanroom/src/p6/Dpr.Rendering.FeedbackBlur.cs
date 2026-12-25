// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 6, batch 2): Dpr.Rendering.FeedbackBlur - Build / Record.
// Written from its interface, Batch2.interface.md and the clean-room pilot 6 spec only.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using PcPlatform;

namespace Dpr.Rendering
{
    public partial class FeedbackBlur : global::SmartPoint.Rendering.ImageEffectObject
    {
        public override CommandBuffer Build(RenderTargetIdentifier sourceRT, out RenderTargetIdentifier resultRT, bool feedbackCameraTarget = true)
        {
            pcReady = false;
            Destroy();
            InstantiateMaterials();

            _feedbackBlurMaterial = materialInstances[0];

            int width = global::SmartPoint.AssetAssistant.Sequencer.screenWidth;
            int height = global::SmartPoint.AssetAssistant.Sequencer.screenHeight;

            // Three-argument constructor only: default format, bilinear, Repeat wrap.
            _delayBuffer = new RenderTexture(width / 2, height / 2, 0);
            _delayBuffer.name = global::PcPlatform.PcGameText.Lit(13074);
            _delayBuffer.Create();

            PcPlan(sourceRT, out resultRT, feedbackCameraTarget);

            return null;
        }

        public override void Record(PcEffectFrame frame)
        {
            if (!pcReady || materialInstances == null)
            {
                return;
            }

            if (!PcEffectOptions.IsOn(PcEffectKind.FeedbackBlur))
            {
                PcPassThrough(frame);
                return;
            }

            TextureHandle own = PcBegin(frame, RenderTextureFormat.ARGB32);

            TextureHandle source = PcHandle(frame, pcSource);
            TextureHandle delay = frame.Import(_delayBuffer);

            frame.SetGlobalTexture(DELAY_BUFFER_TEX_ID, delay);
            frame.Blit(delay, source, materialInstances[0]);
            frame.Copy(source, delay);

            PcFinish(frame, own, materialInstances[0]);
        }
    }
}
