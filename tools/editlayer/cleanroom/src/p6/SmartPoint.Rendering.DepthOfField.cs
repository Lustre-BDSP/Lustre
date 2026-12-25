// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 6, batch 3): SmartPoint.Rendering.DepthOfField - Build / Record.
// Written from its interface, Batch3.interface.md and the clean-room pilot 6 spec
// only.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using PcPlatform;

namespace SmartPoint.Rendering
{
    public partial class DepthOfField : SmartPoint.Rendering.ImageEffectObject
    {
        public override CommandBuffer Build(RenderTargetIdentifier sourceRT, out RenderTargetIdentifier resultRT, bool feedbackCameraTarget = true)
        {
            pcReady = false;
            Destroy();
            InstantiateMaterials();

            // Ours (Luminescent pack).
            if (global::Lumi.LumiMode.On)
            {
                global::Lumi.Rendering.UseLumiPassThrough(materialInstances);
            }

            int screenWidth = global::SmartPoint.AssetAssistant.Sequencer.screenWidth;
            int screenHeight = global::SmartPoint.AssetAssistant.Sequencer.screenHeight;
            int halfWidth = screenWidth / 2;
            int halfHeight = screenHeight / 2;
            int quarterWidth = halfWidth / 2;
            int quarterHeight = halfHeight / 2;

            downscaledRT = new RenderTexture(halfWidth, halfHeight, 0, RenderTextureFormat.ARGB32);
            downscaledRT.wrapMode = TextureWrapMode.Clamp;
            downscaledRT.autoGenerateMips = false;
            downscaledRT.Create();

            blurredRT = new RenderTexture(quarterWidth, quarterHeight, 0, RenderTextureFormat.ARGB32);
            blurredRT.wrapMode = TextureWrapMode.Clamp;
            blurredRT.autoGenerateMips = false;
            blurredRT.Create();

            materialInstances[2].SetTexture(BLUR_TEX, downscaledRT);
            materialInstances[2].SetTexture(STRONGER_BLUR_TEX, blurredRT);

            PcPlan(sourceRT, out resultRT, feedbackCameraTarget);

            if (pcOwnTemporary && sourceRT == resultRT)
            {
                UnityEngine.Debug.LogError(name + global::PcPlatform.PcGameText.Lit(12095));
            }

            instance = this;
            if (onBuild != null)
            {
                onBuild();
            }

            return null;
        }

        public override void Record(PcEffectFrame frame)
        {
            if (!pcReady || materialInstances == null || downscaledRT == null || blurredRT == null)
            {
                return;
            }

            TextureHandle own = PcBegin(frame, RenderTextureFormat.ARGB32);

            TextureHandle source = PcHandle(frame, pcSource);
            TextureHandle down = frame.Import(downscaledRT);
            TextureHandle blur = frame.Import(blurredRT);
            int halfWidth = downscaledRT.width;
            int halfHeight = downscaledRT.height;
            int quarterWidth = blurredRT.width;
            int quarterHeight = blurredRT.height;

            Vector4 offset = blurOffset;
            Vector4 zero = new Vector4(0f, 0f, 0f, 0f);

            // Focus mask: capture, expand, resolve.
            TextureHandle depth = frame.Temporary(global::PcPlatform.PcGameText.Lit(12097), halfWidth, halfHeight, RenderTextureFormat.R16, FilterMode.Point);
            TextureHandle t1 = frame.Temporary(global::PcPlatform.PcGameText.Lit(12096), halfWidth, halfHeight, RenderTextureFormat.R16, FilterMode.Point);
            frame.Blit(source, depth, materialInstances[0]);
            frame.Blit(depth, t1, materialInstances[1]);
            frame.Blit(t1, depth, materialInstances[4]);

            // Half-size colour copy weighted by the mask.
            TextureHandle t2 = frame.Temporary(global::PcPlatform.PcGameText.Lit(12096), halfWidth, halfHeight, RenderTextureFormat.ARGB32, FilterMode.Bilinear);
            frame.SetGlobalTexture(FOCUS_TEX, depth);
            frame.Blit(source, down, materialInstances[5]);

            // Blur the half-size copy (horizontal, then vertical).
            frame.SetGlobalVector(BLUROFFSET_X, offset);
            frame.SetGlobalVector(BLUROFFSET_Y, zero);
            frame.Blit(down, t2, materialInstances[3]);
            frame.SetGlobalVector(BLUROFFSET_X, zero);
            frame.SetGlobalVector(BLUROFFSET_Y, offset);
            frame.Blit(t2, down, materialInstances[3]);

            // Quarter-size copy, blurred again.
            TextureHandle t3 = frame.Temporary(global::PcPlatform.PcGameText.Lit(12096), quarterWidth, quarterHeight, RenderTextureFormat.ARGB32, FilterMode.Bilinear);
            frame.Copy(down, blur);
            frame.SetGlobalVector(BLUROFFSET_X, offset);
            frame.SetGlobalVector(BLUROFFSET_Y, zero);
            frame.Blit(blur, t3, materialInstances[3]);
            frame.SetGlobalVector(BLUROFFSET_X, zero);
            frame.SetGlobalVector(BLUROFFSET_Y, offset);
            frame.Blit(t3, blur, materialInstances[3]);

            if (PcEffectOptions.IsOn(PcEffectKind.DepthOfField))
            {
                PcFinish(frame, own, materialInstances[2]);
                return;
            }

            // Off (ours): the blurred copies are still made (menus show blurredRT); the composite is replaced by the same route's
            // final step drawn as source + k x blurredRT (the time-of-day haze kept, no focus blur).
            float k = 0.300048828125f * Shader.GetGlobalFloat(Shader.PropertyToID(global::PcPlatform.PcGameText.Lit(12854)));

            if (pcOwnTemporary)
            {
                frame.BlitAddScaled(own, blur, frame.Picture, k);
                return;
            }

            if (pcSource == PcEffectTarget.Picture && pcResult == PcEffectTarget.Picture)
            {
                TextureHandle intermediate = PcHandle(frame, PcEffectTarget.Intermediate);
                frame.Copy(frame.Picture, intermediate);
                frame.BlitAddScaled(intermediate, blur, frame.Picture, k);
                return;
            }

            frame.BlitAddScaled(PcHandle(frame, pcSource), blur, PcHandle(frame, pcResult), k);
        }
    }
}
