// Clean-room implementation (pilot 6, batch 1): Dpr.Battle.View.BattlePostProcessFilter - Reset / OnDisable / RecordEffects.
// Written from its interface and the clean-room pilot 6 spec only.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using PcPlatform;

namespace Dpr.Battle.View
{
    public sealed partial class BattlePostProcessFilter : UnityEngine.MonoBehaviour,
        global::SmartPoint.AssetAssistant.IViewportChangeHandler, UnityEngine.EventSystems.IEventSystemHandler
    {
        // The one chain this filter registers with the host (made once, kept).
        private System.Action<PcEffectFrame> _pcRecord;

        public void Reset()
        {
            OnDisable();

            _pfxParam.SetDefualt();

            if (_effectObjectDatas == null)
            {
                return;
            }

            if (_camera == null)
            {
                _camera = GetComponent<Camera>();
            }

            int width;
            int height;
            RenderTexture cameraTexture = _camera.targetTexture;
            if (cameraTexture != null)
            {
                width = cameraTexture.width;
                height = cameraTexture.height;
            }
            else
            {
                width = global::SmartPoint.AssetAssistant.Sequencer.screenWidth;
                height = global::SmartPoint.AssetAssistant.Sequencer.screenHeight;
            }

            if (_renderTexture == null)
            {
                _renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                _renderTexture.autoGenerateMips = false;
            }

            RenderTargetIdentifier rt = new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget);
            for (int i = 0; i < _effectObjectDatas.Length; i++)
            {
                EffectObjectData data = _effectObjectDatas[i];
                if (data == null)
                {
                    continue;
                }

                global::SmartPoint.Rendering.ImageEffectObject effectObject = data.effectObject;
                if (effectObject == null)
                {
                    continue;
                }

                effectObject.temporaryRT = _renderTexture;
                effectObject.camera = _camera;
                data.commandBuffer = effectObject.Build(rt, out rt, data.isFeedback);
            }

            if (_pcRecord == null)
            {
                _pcRecord = RecordEffects;
            }

            PcImageEffects.Add(UrpTargetCamera(), _pcRecord);
        }

        private void OnDisable()
        {
            if (_pcRecord != null)
            {
                PcImageEffects.Remove(_pcRecord);
            }

            if (_camera == null)
            {
                return;
            }

            if (_renderTexture != null)
            {
                DestroyImmediate(_renderTexture);
                _renderTexture = null;
            }

            if (_effectObjectDatas == null)
            {
                return;
            }

            for (int i = 0; i < _effectObjectDatas.Length; i++)
            {
                EffectObjectData data = _effectObjectDatas[i];
                if (data == null)
                {
                    continue;
                }

                if (data.effectObject != null)
                {
                    data.effectObject.Destroy();
                }

                if (data.commandBuffer != null)
                {
                    data.commandBuffer.Clear();
                    data.commandBuffer = null;
                }
            }
        }

        // The shipped OnPostRender's work (or, with _useOnPostRender false, the shipped per-buffer camera attachment).
        private void RecordEffects(PcEffectFrame frame)
        {
            if (_effectObjectDatas == null)
            {
                return;
            }

            if (!_useOnPostRender)
            {
                for (int i = 0; i < _effectObjectDatas.Length; i++)
                {
                    EffectObjectData data = _effectObjectDatas[i];
                    if (data == null || data.effectObject == null)
                    {
                        continue;
                    }

                    data.effectObject.Record(frame);
                }

                return;
            }

            for (int i = 0; i < _effectObjectDatas.Length; i++)
            {
                EffectObjectData data = _effectObjectDatas[i];
                if (data == null || data.effectObject == null)
                {
                    continue;
                }

                global::SmartPoint.Rendering.ImageEffectObject effectObject = data.effectObject;
                bool effectEnabled = true;

                if (effectObject is global::Dpr.Rendering.RadialBlur radialBlur)
                {
                    effectEnabled = _pfxParam.isRadialBlurEnabled;
                    radialBlur.UpdateShaderProperties(_pfxParam);
                }
                else if (effectObject is global::Dpr.Rendering.ChromaticAberration chromaticAberration)
                {
                    effectEnabled = _pfxParam.isChromaticAberrationMagnificationEnabled;
                    chromaticAberration.UpdateShaderProperties(_pfxParam);
                }
                else if (effectObject is global::Dpr.Rendering.FeedbackBlur feedbackBlur)
                {
                    effectEnabled = _pfxParam.isFeedbackEffectEnabled;
                    feedbackBlur.UpdateShaderProperties(_pfxParam);
                }
                else if (effectObject is global::Dpr.Rendering.BtlvPfx btlvPfx)
                {
                    effectEnabled = _pfxParam.isColorCorrectionEnabled;
                    btlvPfx.UpdateShaderProperties(_pfxParam);
                }

                if (effectEnabled)
                {
                    effectObject.Record(frame);
                }
            }
        }
    }
}
