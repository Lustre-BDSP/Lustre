// Clean-room implementation (pilot 6, batch 2): Dpr.SequenceEditor.SequenceCameraObject.PostEffects - UpdateBtlvPfx / Dispose.
// Written from its interface, Batch2.interface.md and
// the clean-room pilot 6 spec only.
using UnityEngine;
using PcPlatform;

namespace Dpr.SequenceEditor
{
    public partial class SequenceCameraObject : UnityEngine.MonoBehaviour
    {
        public sealed partial class PostEffects
        {
            // The colour filter's chain (made once, kept); registered while the tint is on.
            private System.Action<PcEffectFrame> _colorFilterRecord;

            public void UpdateBtlvPfx()
            {
                if (this.ColorFilter != null && this.ColorFilter.EffectObject != null)
                {
                    global::Dpr.Rendering.ColorFilter colorFilter = this.ColorFilter.EffectObject;

                    if (_pfxParam.isColorFilterEnabled)
                    {
                        if (!colorFilter.enabled)
                        {
                            if (_colorFilterRecord == null)
                            {
                                _colorFilterRecord = colorFilter.Record;
                            }

                            PcImageEffects.AddBattleBackground(PcUrpCameras.PostTarget(_sequenceCameraObject.Camera), _colorFilterRecord);
                            colorFilter.enabled = true;
                        }
                    }
                    else if (colorFilter.enabled)
                    {
                        PcImageEffects.Remove(_colorFilterRecord);
                        colorFilter.enabled = false;
                    }

                    colorFilter.UpdateShaderProperties(_pfxParam);
                }

                if (this.RadialBlur.EffectObject != null)
                {
                    this.RadialBlur.EffectObject.UpdateShaderProperties(_pfxParam);
                }

                if (this.ChromaticAberration.EffectObject != null)
                {
                    this.ChromaticAberration.EffectObject.UpdateShaderProperties(_pfxParam);
                }

                if (this.FeedBackBlur.EffectObject != null)
                {
                    this.FeedBackBlur.EffectObject.UpdateShaderProperties(_pfxParam);
                }

                if (this.BtlvPfx.EffectObject != null)
                {
                    this.BtlvPfx.EffectObject.UpdateShaderProperties(_pfxParam);
                }
            }

            public void Dispose()
            {
                if (_colorFilterRecord != null)
                {
                    PcImageEffects.Remove(_colorFilterRecord);
                }

                // No null test: a missing colour filter fails as the shipped call did.
                this.ColorFilter.EffectObject.enabled = false;
                this.ColorFilter.EffectObject.Destroy();
                _colorFilterBuffer = null;
            }
        }
    }
}
