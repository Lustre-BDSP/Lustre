// Clean-room implementation (pilot 6, batch 1): Dpr.Rendering.ChromaticAberration - Build / Record.
// Written from its interface and the clean-room pilot 6 spec only.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using PcPlatform;

namespace Dpr.Rendering
{
    public partial class ChromaticAberration : global::SmartPoint.Rendering.ImageEffectObject
    {
        public override CommandBuffer Build(RenderTargetIdentifier sourceRT, out RenderTargetIdentifier resultRT, bool feedbackCameraTarget = true)
        {
            pcReady = false;
            Destroy();
            InstantiateMaterials();

            _chromaticAberrationMaterial = materialInstances[0];

            PcPlan(sourceRT, out resultRT, feedbackCameraTarget);

            return null;
        }

        public override void Record(PcEffectFrame frame)
        {
            if (!pcReady || materialInstances == null)
            {
                return;
            }

            if (!PcEffectOptions.IsOn(PcEffectKind.ChromaticAberration))
            {
                PcPassThrough(frame);
                return;
            }

            TextureHandle own = PcBegin(frame, RenderTextureFormat.ARGB32);
            PcFinish(frame, own, materialInstances[0]);
        }
    }
}
