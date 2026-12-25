// Clean-room implementation (pilot 5, batch 2). Spec: specs/Dpr.UI.ModelViewBgCamera.Setup.spec.md
// URP only: no camera command buffers; the per-frame copy is the host's render pass.
using UnityEngine;

namespace Dpr.UI
{
    public partial class ModelViewBgCamera : MonoBehaviour
    {
        public void Setup()
        {
            // Nothing is removed from or added to the camera.

            // (Re)make the copy texture; the target is read from the camera for each test.
            if (_renderTexture == null
                || _renderTexture.width != _camera.targetTexture.width
                || _renderTexture.height != _camera.targetTexture.height
                || _renderTexture.format != _camera.targetTexture.format)
            {
                if (_renderTexture != null)
                {
                    _renderTexture.Release();
#if !SWITCH
                    // Ours: the replaced texture object is destroyed too (shipped only released it, so
                    // every size or format change leaked one RenderTexture object).
                    Destroy(_renderTexture);
#endif
                }
                _renderTexture = new RenderTexture(
                    _camera.targetTexture.width,
                    _camera.targetTexture.height,
                    0,
                    _camera.targetTexture.format);
            }

            // Ours: make sure it is created.
            if (!_renderTexture.IsCreated())
            {
                _renderTexture.Create();
            }
        }
    }
}
