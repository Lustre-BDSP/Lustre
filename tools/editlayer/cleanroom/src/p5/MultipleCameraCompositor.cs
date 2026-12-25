// Clean-room implementation (pilot 5, batch 4). Spec: specs/MultipleCameraCompositor.spec.md
// URP only: layer cameras are overlays on the main camera's stack; depth copies and the screen copy are the host's jobs.
using SmartPoint.AssetAssistant;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public partial class MultipleCameraCompositor : MonoBehaviour, SmartPoint.AssetAssistant.IViewportChangeHandler,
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
            cam, RenderPassEvent.AfterRenderingTransparents, GLOBAL_DEPTHTEX_ID, _urpGlobalDepth));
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

        _camera = GetComponent<Camera>();

        _colorBufferTexture = new RenderTexture(width, height, 24, RenderTextureFormat.RGB111110Float);
        _colorBufferTexture.Create();
        _mainCamera.targetTexture = _colorBufferTexture;

        _urpGlobalDepth = new global::PcPlatform.PcUrpCameras.DepthTarget();

        _urpJobs.Add(global::PcPlatform.PcUrpCameras.CopyDepth(
            _mainCamera, RenderPassEvent.AfterRenderingOpaques, OPAQUE_DEPTHTEX_ID));
        _urpJobs.Add(global::PcPlatform.PcUrpCameras.CopyDepth(
            _mainCamera, RenderPassEvent.AfterRenderingTransparents, GLOBAL_DEPTHTEX_ID, _urpGlobalDepth));

        for (int i = 0; i < _layerCameras.Length; i++)
        {
            StackLayer(_layerCameras[i]);
        }

        _urpJobs.Add(global::PcPlatform.PcUrpCameras.CompositorBlit(_camera, _colorBufferTexture));

        global::PcPlatform.PcUrpCameras.SetPostTarget(_camera, _mainCamera);

        Sequencer.update += OnUpdate;
    }

    private void OnDisable()
    {
        Sequencer.update -= OnUpdate;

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
        // First match by Unity equality; return only when that match is not null.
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
