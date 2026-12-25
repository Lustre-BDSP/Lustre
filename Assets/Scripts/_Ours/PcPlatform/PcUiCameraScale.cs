#if !SWITCH
// PC platform layer: a UI-parented camera's size follows its canvas scale.
// Backported from uDPRE 0.5.0 ("The Union Room menu's receptionist is no longer too large at high resolutions"), PcUiCameraScale
// in its 0.5.15 player, behaviour reproduced as read from that build.
//
// MultiModelView's render camera (Union Room / matching / contest model views) sits under the UI canvas, whose scale is the screen
// size over the 1280x720 UI. Its orthographic size and clip planes are world units authored for scale 1, so above 720p the models
// filled more of the view the larger the screen. Each frame, before the camera renders (URP's beginCameraRendering for this camera:
// the built-in pipeline's OnPreCull, which URP never sends), they are the authored values times the camera's world scale.
using UnityEngine;
using UnityEngine.Rendering;

namespace PcPlatform
{
    public class PcUiCameraScale : MonoBehaviour
    {
        Camera _camera;
        float _orthographicSize, _nearClipPlane, _farClipPlane;

        public static void Follow(Camera camera)
        {
            if (camera == null || camera.GetComponent<PcUiCameraScale>() != null)
                return;
            camera.gameObject.AddComponent<PcUiCameraScale>().Apply();
        }

        void Awake()
        {
            _camera = GetComponent<Camera>();
            _orthographicSize = _camera.orthographicSize;
            _nearClipPlane = _camera.nearClipPlane;
            _farClipPlane = _camera.farClipPlane;
        }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeginCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
        }

        // (URP calls it before it reads the camera's projection and culls: the values set here are the frame's)
        void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera == _camera)
                Apply();
        }

        void Apply()
        {
            // (uDPRE has no null test: Follow on an inactive camera - Awake deferred - would throw; here it waits for the camera's next render)
            if (_camera == null)
                return;
            float scale = transform.lossyScale.y;
            if (scale <= 0f)
                return;
            _camera.orthographicSize = scale * _orthographicSize;
            _camera.nearClipPlane = scale * _nearClipPlane;
            _camera.farClipPlane = scale * _farClipPlane;
        }
    }
}
#endif
