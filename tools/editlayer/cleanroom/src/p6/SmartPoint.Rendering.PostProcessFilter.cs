// Clean-room implementation (pilot 6, batch 1): SmartPoint.Rendering.PostProcessFilter -
// OnEnable / Reset / OnDisable / OnDestroy / OnBeginCameraRendering / RecordEffects.
// Written from its interface and the clean-room pilot 6 spec only.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using PcPlatform;

namespace SmartPoint.Rendering
{
    public partial class PostProcessFilter : UnityEngine.MonoBehaviour, global::SmartPoint.AssetAssistant.IViewportChangeHandler,
        UnityEngine.EventSystems.IEventSystemHandler
    {
        // The one chain this filter registers with the host (made once, kept).
        private System.Action<PcEffectFrame> _pcRecord;

        public void OnEnable()
        {
            if (Application.isPlaying)
            {
                Reset();
            }

            // Ours: never subscribed twice.
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        public void Reset()
        {
            OnDisable();

            if (_effects == null)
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
            int lastIndex = _effects.Length - 1;
            for (int i = 0; i < _effects.Length; i++)
            {
                ImageEffectObject effect = _effects[i];
                if (effect == null)
                {
                    continue;
                }

                effect.temporaryRT = _renderTexture;
                effect.camera = _camera;
                effect.Build(rt, out rt, i == lastIndex);
            }

            if (_pcRecord == null)
            {
                _pcRecord = RecordEffects;
            }

            PcImageEffects.Add(UrpTargetCamera(), _pcRecord);
        }

        private void OnDisable()
        {
            // Before the camera test: the registration goes even with a destroyed _camera.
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

            _commandBuffers = null;

            if (_effects == null)
            {
                return;
            }

            for (int i = 0; i < _effects.Length; i++)
            {
                ImageEffectObject effect = _effects[i];
                if (effect != null)
                {
                    effect.Destroy();
                }
            }
        }

        private void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;

            if (_pcRecord != null)
            {
                PcImageEffects.Remove(_pcRecord);
            }
        }

        // The shipped OnPreCull's work: before the target stack draws, every effect updates its parameters.
        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (!isActiveAndEnabled || camera != UrpTargetCamera())
            {
                return;
            }

            if (_effects == null)
            {
                return;
            }

            for (int i = 0; i < _effects.Length; i++)
            {
                ImageEffectObject effect = _effects[i];
                if (effect != null)
                {
                    effect.Update();
                }
            }
        }

        // The shipped buffers' per-frame run: every effect records its steps, in array order.
        private void RecordEffects(PcEffectFrame frame)
        {
            if (_effects == null)
            {
                return;
            }

            for (int i = 0; i < _effects.Length; i++)
            {
                ImageEffectObject effect = _effects[i];
                if (effect != null)
                {
                    effect.Record(frame);
                }
            }
        }
    }
}
