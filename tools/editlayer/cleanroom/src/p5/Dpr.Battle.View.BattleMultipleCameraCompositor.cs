// Clean-room implementation (pilot 5, batch 4). Spec: specs/Dpr.Battle.View.BattleMultipleCameraCompositor.spec.md
// URP only: layer cameras are overlays on the main camera's stack; depth copies and the screen copy are the host's jobs.
using SmartPoint.AssetAssistant;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Dpr.Battle.View
{
    public sealed partial class BattleMultipleCameraCompositor : MonoBehaviour, SmartPoint.AssetAssistant.IViewportChangeHandler,
        UnityEngine.EventSystems.IEventSystemHandler
    {
        private void StackLayer(Camera cam)
        {
            if (cam == null)
            {
                return;
            }

            cam.clearFlags = CameraClearFlags.Nothing;
            global::PcPlatform.PcUrpCameras.Stack(_mainCamera, cam);
            _urpJobs.Add(global::PcPlatform.PcUrpCameras.CopyDepth(
                cam, RenderPassEvent.AfterRenderingTransparents, global::MultipleCameraCompositor.GLOBAL_DEPTHTEX_ID,
                _urpGlobalDepth));
        }

        private void OnReset()
        {
            OnDisable();

            if (_mainCamera == null)
            {
                return;
            }

            int width = Sequencer.screenWidth;
            int height = Sequencer.screenHeight;

            this.GetComponentThis(ref _camera);

            _colorBufferTexture = new RenderTexture(width, height, 24, RenderTextureFormat.RGB111110Float);
            _colorBufferTexture.Create();
            _mainCamera.targetTexture = _colorBufferTexture;

            _urpGlobalDepth = new global::PcPlatform.PcUrpCameras.DepthTarget();

            _urpJobs.Add(global::PcPlatform.PcUrpCameras.CopyDepth(
                _mainCamera, RenderPassEvent.BeforeRenderingTransparents, global::MultipleCameraCompositor.OPAQUE_DEPTHTEX_ID));
            _urpJobs.Add(global::PcPlatform.PcUrpCameras.CopyDepth(
                _mainCamera, RenderPassEvent.AfterRenderingTransparents, global::MultipleCameraCompositor.GLOBAL_DEPTHTEX_ID,
                _urpGlobalDepth));

            for (int i = 0; i < _layerCameras.Length; i++)
            {
                StackLayer(_layerCameras[i]);
            }

            // CharaEffect camera (index 1).
            if (_layerCameras.Length > 1 && _layerCameras[1] != null)
            {
                _urpJobs.Add(global::PcPlatform.PcUrpCameras.CopyDepth(
                    _layerCameras[1], RenderPassEvent.BeforeRenderingTransparents,
                    global::MultipleCameraCompositor.OPAQUE_DEPTHTEX_ID));
            }

            _urpJobs.Add(global::PcPlatform.PcUrpCameras.CompositorBlit(_camera, _colorBufferTexture));

            global::PcPlatform.PcUrpCameras.SetPostTarget(_camera, _mainCamera);
        }

        private void OnDisable()
        {
            global::PcPlatform.PcUrpCameras.Remove(_urpJobs);

            global::PcPlatform.PcUrpCameras.SetPostTarget(_camera, null);

            if (_colorBufferTexture != null)
            {
                UnityEngine.Object.Destroy(_colorBufferTexture);
            }
            _colorBufferTexture = null;

            if (_mainCamera == null)
            {
                return;
            }

            _mainCamera.targetTexture = null;

            for (int i = 0; i < _layerCameras.Length; i++)
            {
                global::PcPlatform.PcUrpCameras.Unstack(_mainCamera, _layerCameras[i]);
            }
        }

        public void AddLayerCamera(Camera layerCamera)
        {
            // As in MultipleCameraCompositor: first match by Unity equality; return only when that match is not null.
            for (int i = 0; i < _layerCameras.Length; i++)
            {
                if (_layerCameras[i] == layerCamera)
                {
                    if (_layerCameras[i] != null)
                    {
                        return;
                    }
                    break;
                }
            }

            Camera[] cameras = new Camera[_layerCameras.Length + 1];
            for (int i = 0; i < _layerCameras.Length; i++)
            {
                cameras[i] = _layerCameras[i];
            }
            cameras[_layerCameras.Length] = layerCamera;
            _layerCameras = cameras;

            StackLayer(layerCamera);
        }
    }
}
