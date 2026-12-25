// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 6, batch 3): SmartPoint.Rendering.Bloom - Build / Record.
// Written from its interface, Batch3.interface.md and the clean-room pilot 6 spec only.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using PcPlatform;

namespace SmartPoint.Rendering
{
    public partial class Bloom : SmartPoint.Rendering.ImageEffectObject
    {
        // Glow pyramid level-0 size: a quarter of the screen size at Build (baked in, as the shipped buffer did).
        private int _pcWidth;
        private int _pcHeight;

        public override CommandBuffer Build(RenderTargetIdentifier sourceRT, out RenderTargetIdentifier resultRT, bool feedbackCameraTarget = true)
        {
            pcReady = false;
            Destroy();
            InstantiateMaterials();
            fogMaterial = materialInstances[2];

            _pcWidth = global::SmartPoint.AssetAssistant.Sequencer.screenWidth / 4;
            _pcHeight = global::SmartPoint.AssetAssistant.Sequencer.screenHeight / 4;

            if (temporaryRT == null && !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float))
            {
                UnityEngine.Debug.Log(global::PcPlatform.PcGameText.Lit(3364));
                resultRT = sourceRT;
                return null;
            }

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

            TextureHandle own = PcBegin(frame, RenderTextureFormat.RGB111110Float);

            if (BattleBloom.UsePyramid(PcEffectOptions.IsOn(PcEffectKind.Bloom), frame,
                pcOwnTemporary ? own : PcHandle(frame, pcSource)))
            {
                TextureHandle[] levels = new TextureHandle[5];
                TextureHandle[] levelsT = new TextureHandle[5];
                for (int i = 0; i < 5; i++)
                {
                    int width = Mathf.Max(1, _pcWidth >> i);
                    int height = Mathf.Max(1, _pcHeight >> i);
                    levels[i] = frame.Temporary("_SubTex" + i, width, height, RenderTextureFormat.ARGBHalf, FilterMode.Bilinear);
                    levelsT[i] = frame.Temporary("_SubTex" + i + "_T", width, height, RenderTextureFormat.ARGBHalf, FilterMode.Bilinear);
                }

                int blurOffsetX = Shader.PropertyToID(global::PcPlatform.PcGameText.Lit(3369));
                int blurOffsetY = Shader.PropertyToID(global::PcPlatform.PcGameText.Lit(3370));
                Vector4 offset = new Vector4(-2.218315f, 2.218315f, -0.607793f, 0.607793f);
                Vector4 zero = new Vector4(0f, 0f, 0f, 0f);
                TextureHandle source = PcHandle(frame, pcSource);

                for (int i = 0; i < 5; i++)
                {
                    if (i == 0)
                    {
                        frame.Blit(source, levels[0], materialInstances[0]);
                        levels[0] = frame.Finite(levels[0]);           // (ours: one invalid pixel would fill all the levels)
                    }
                    else
                    {
                        frame.Copy(levels[i - 1], levels[i]);
                    }

                    frame.SetGlobalVector(blurOffsetX, offset);
                    frame.SetGlobalVector(blurOffsetY, zero);
                    frame.Blit(levels[i], levelsT[i], materialInstances[1]);

                    frame.SetGlobalVector(blurOffsetX, zero);
                    frame.SetGlobalVector(blurOffsetY, offset);
                    frame.Blit(levelsT[i], levels[i], materialInstances[1]);
                }

                for (int i = 0; i < 5; i++)
                {
                    frame.SetGlobalTexture(Shader.PropertyToID("_SubTex" + i), levels[i]);
                }
            }
            else
            {
                // Off (ours): no level passes; the finalize sees black levels (no glow) and still draws the fog.
                for (int i = 0; i < 5; i++)
                {
                    frame.SetGlobalTexture(Shader.PropertyToID("_SubTex" + i), frame.Black);
                }
            }

            PcFinish(frame, own, materialInstances[2]);
        }
    }
}
