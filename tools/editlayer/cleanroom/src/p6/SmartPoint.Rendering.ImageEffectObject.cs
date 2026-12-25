// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 6, batch 1): SmartPoint.Rendering.ImageEffectObject - the recording contract.
// Written from its interface and the clean-room pilot 6 spec only.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using PcPlatform;

namespace SmartPoint.Rendering
{
    public partial class ImageEffectObject : UnityEngine.ScriptableObject
    {
        // Build planned a recording (each subclass's Build clears it first; PcPlan sets it).
        protected bool pcReady;

        // The routing decided by PcPlan at Build time.
        protected PcEffectTarget pcSource;
        protected PcEffectTarget pcResult;
        protected bool pcOwnTemporary;

        // Decides the routing (rules 1-3 of the spec), sets the four fields and resultRT.
        protected void PcPlan(RenderTargetIdentifier sourceRT, out RenderTargetIdentifier resultRT, bool feedbackCameraTarget)
        {
            RenderTargetIdentifier cameraTarget = new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget);
            RenderTexture intermediate = temporaryRT;
            bool sourceIsCameraTarget = sourceRT == cameraTarget;

            if (intermediate == null)
            {
                // Rule 1: own temporary. The own steps read the Picture; the final step writes the Picture.
                pcOwnTemporary = true;
                pcSource = PcEffectTarget.Picture;
                pcResult = PcEffectTarget.Picture;
                resultRT = cameraTarget;
            }
            else if (feedbackCameraTarget)
            {
                // Rule 2: result is always the Picture.
                pcOwnTemporary = false;
                pcSource = sourceIsCameraTarget ? PcEffectTarget.Picture : PcEffectTarget.Intermediate;
                pcResult = PcEffectTarget.Picture;
                resultRT = cameraTarget;
            }
            else if (sourceIsCameraTarget)
            {
                // Rule 3, source = camera target: Picture -> Intermediate.
                pcOwnTemporary = false;
                pcSource = PcEffectTarget.Picture;
                pcResult = PcEffectTarget.Intermediate;
                resultRT = new RenderTargetIdentifier(intermediate);
            }
            else
            {
                // Rule 3, source = the intermediate: Intermediate -> Picture.
                pcOwnTemporary = false;
                pcSource = PcEffectTarget.Intermediate;
                pcResult = PcEffectTarget.Picture;
                resultRT = cameraTarget;
            }

            pcReady = true;
        }

        // Picture -> the frame's picture; Intermediate -> the game's temporaryRT as imported this frame; None -> invalid handle.
        protected TextureHandle PcHandle(PcEffectFrame frame, PcEffectTarget target)
        {
            switch (target)
            {
                case PcEffectTarget.Picture:
                    return frame.Picture;
                case PcEffectTarget.Intermediate:
                    return frame.Import(temporaryRT);
                default:
                    return TextureHandle.nullHandle;
            }
        }

        // Rule 1 only: the _TemporaryRT frame temporary (picture size, bilinear) filled with a copy of the Picture.
        protected TextureHandle PcBegin(PcEffectFrame frame, RenderTextureFormat format)
        {
            if (!pcOwnTemporary)
            {
                return TextureHandle.nullHandle;
            }

            TextureHandle ownTemporary = frame.Temporary(global::PcPlatform.PcGameText.Lit(3365), 0, 0, format, FilterMode.Bilinear);
            frame.Copy(frame.Picture, ownTemporary);
            return ownTemporary;
        }

        // The final step of the route.
        protected void PcFinish(PcEffectFrame frame, TextureHandle ownTemporary, Material material)
        {
            if (pcOwnTemporary)
            {
                // Rule 1: own temporary -> Picture through the material.
                frame.Blit(ownTemporary, frame.Picture, material);
                return;
            }

            if (pcSource == PcEffectTarget.Picture && pcResult == PcEffectTarget.Picture)
            {
                // Rule 2 with source Picture: copy Picture -> Intermediate, then Intermediate -> Picture through the material.
                TextureHandle intermediate = PcHandle(frame, PcEffectTarget.Intermediate);
                frame.Copy(frame.Picture, intermediate);
                frame.Blit(intermediate, frame.Picture, material);
                return;
            }

            frame.Blit(PcHandle(frame, pcSource), PcHandle(frame, pcResult), material);
        }

        // An effect switched off in the Options: the picture passes through unchanged (one plain copy where the route moves it).
        protected void PcPassThrough(PcEffectFrame frame)
        {
            if (!pcReady || pcOwnTemporary || pcSource == pcResult)
            {
                return;
            }

            frame.Copy(PcHandle(frame, pcSource), PcHandle(frame, pcResult));
        }

        // Records the effect's steps for this frame. Base: nothing.
        public virtual void Record(PcEffectFrame frame)
        {
        }
    }
}
