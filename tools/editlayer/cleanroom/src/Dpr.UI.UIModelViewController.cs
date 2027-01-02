// Clean-room implementation (pilot 2). Written from specs/Dpr.UI.UIModelViewController.UpdateModelViewCameras.spec.md,
// specs/Dpr.UI.UIModelViewController.SetupModelViewCameras.spec.md (batch 3; round 3) and interface/Dpr.UI.UIModelViewController.interface.md only.
using UnityEngine;

namespace Dpr.UI
{
    public partial class UIModelViewController
    {
        private void UpdateModelViewCameras()
        {
            if (_modelParam == null || _modelParam.root == null)
                return;

            _modelCamera.ResetProjectionMatrix();
            Matrix4x4 projection = _modelCamera.projectionMatrix;

            // Ours: horizontal shift scaled to the full view width and corrected for unequal side extras.
            float fullWidth = PcViewWidth;
            float bandWidth = _modelViewSize.x;
            projection[0, 2] = _modelCameraCenterOffset.x * 2f * (bandWidth / fullWidth)
                               + (_pcExtraRight - _pcExtraLeft) / fullWidth;
            projection[1, 2] = _modelCameraCenterOffset.y * 2f;
            _modelCamera.projectionMatrix = projection;

            if (float.IsNegativeInfinity(_modelReflectionAlpha))
                return;

            Camera reflectionCamera = _reflectionCamera.camera;
            reflectionCamera.ResetProjectionMatrix();
            reflectionCamera.ResetWorldToCameraMatrix();
            reflectionCamera.ResetCullingMatrix();

            Vector4 plane = new Vector4(0f, 1f, 0f, 0f);
            Matrix4x4 reflection = ComputeReflectionMatrix(plane);
            reflectionCamera.worldToCameraMatrix = _modelCamera.worldToCameraMatrix * reflection;
            reflectionCamera.projectionMatrix = _modelCamera.projectionMatrix;
            reflectionCamera.cullingMatrix = Matrix4x4.Ortho(-100f, 100f, -100f, 100f, 0.001f, 100f)
                                             * Matrix4x4.Translate(Vector3.forward * -50f)
                                             * _modelCamera.worldToCameraMatrix;
        }

        // Batch 3: specs/Dpr.UI.UIModelViewController.SetupModelViewCameras.spec.md
        public void SetupModelViewCameras(bool enableModelCamera)
        {
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
            // Round 3: the background-camera COMPONENT's own GameObject is activated (not the referenced camera's).
            _modelBgCamera.gameObject.SetActive(true);
            Camera bgCamera = _modelBgCamera.camera;

            // Ours: the texture at screen pixel density; a full-screen view is widened to the whole screen.
            float k = global::PcPlatform.PcRenderScale.Factor;
            _pcExtraLeft = 0f;
            _pcExtraRight = 0f;
            // Round 3: strictly less than 1 unit away on each axis.
            if (Mathf.Abs(_modelViewSize.x - 1280f) < 1f && Mathf.Abs(_modelViewSize.y - 720f) < 1f)
            {
                _pcExtraLeft = global::PcPlatform.PcSafeArea.ExtraLeft;
                _pcExtraRight = global::PcPlatform.PcSafeArea.ExtraRight;
            }
            int width = global::PcPlatform.PcRenderScale.Px(_modelViewSize.x + _pcExtraLeft + _pcExtraRight, k);
            int height = global::PcPlatform.PcRenderScale.Px(_modelViewSize.y, k);
            global::PcPlatform.PcRenderScale.ScaleCanvases(bgCamera, k);

            RenderTexture current = bgCamera.targetTexture;
            if (current == null || current.width != width || current.height != height)
            {
                bgCamera.targetTexture = new RenderTexture(width, height, 24, RenderTextureFormat.RGB111110Float);
                if (current != null)
                {
                    current.Release();
                    Destroy(current);       // ours: the texture object too (shipped only released it, one more stayed with each change of size)
                }
            }

            SetupModelViewCamera(enableModelCamera, _modelCamera);

            if (float.IsNegativeInfinity(_modelReflectionAlpha))
            {
                SetupModelViewCamera(false, _reflectionCamera.camera);
                SetupModelViewCamerasUrp(false);
                return;
            }

            SetupModelViewCamera(enableModelCamera, _reflectionCamera.camera);
            _modelBgCamera.Setup();
            _reflectionCamera.SetBgTexture(_modelBgCamera.renderTexture);
            _reflectionCamera.SetAlpha(_modelReflectionAlpha);
            SetupModelViewCamerasUrp(true);
        }
    }
}
