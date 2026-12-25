// Lustre, URP: a screen grab for UI/Blur on overlay UI (the Poketch Day-Care Checker / "Egg Monitor").
//
// On the built-in pipeline UI/Blur's GrabPass took the screen as drawn so far: on the Poketch that is the app screen under the
// blur image. URP draws overlay canvases after every camera, so no picture of them exists to read. While the app blurs, the
// canvas the blur image is on is drawn into a texture by a hidden camera (the canvas switched to Screen Space - Camera for that
// render and switched back at once - nothing changes on screen), leaving out the blur image and everything drawn after it (the
// grab never held those). PcUrpCameras publishes that texture as _PcScreenGrab with _PcScreenGrabUnderUI = 1, so the
// recovered shader blurs it as made. It is drawn again every frame of the effect: the app swaps in the new Day-Care contents
// at the blur's peak, and the new icons load a frame or more later - the grab follows them as the original's did.
#if !SWITCH
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PcPlatform
{
    public static class PcUiGrab
    {
        static Camera camera;
        static RenderTexture texture, picture;    // drawn into / read by UI/Blur (never the same: a draw reading its target)
        static Graphic owner;
        static bool logged;
        static readonly List<Graphic> graphics = new List<Graphic>();
        static readonly List<Graphic> hidden = new List<Graphic>();

        // Call each frame the effect runs (after the frame's UI changes); Release when it ends.
        public static void Capture(Graphic blurImage)
        {
            if (!PcUrpCameras.Active || blurImage == null || blurImage.canvas == null)
                return;
            var canvas = blurImage.canvas.rootCanvas;
            if (canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                return;                                            // the grab of a camera's picture is right already
            int w = Screen.width, h = Screen.height;
            if (texture == null || texture.width != w || texture.height != h)
            {
                if (texture != null)
                    texture.Release();
                if (picture != null)
                    picture.Release();
                texture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "PcUiGrab" };
                texture.Create();
                picture = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { name = "PcUiGrab picture" };
                picture.Create();
            }
            if (camera == null)
            {
                var go = new GameObject("PcUiGrab camera") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(go);
                camera = go.AddComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                camera.orthographic = true;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 100f;
                var data = go.AddComponent<UniversalAdditionalCameraData>();
                data.renderPostProcessing = false;
                data.renderShadows = false;
                data.requiresDepthTexture = false;
                data.requiresColorTexture = false;
            }
            camera.cullingMask = 1 << canvas.gameObject.layer;
            camera.targetTexture = texture;

            // the blur image and what is drawn after it (canvas order = hierarchy order) were never in the grab; switched off for
            // the render (CanvasRenderer.cull did not hold through the render-mode switch: the blur image drew, reading its target)
            canvas.GetComponentsInChildren(false, graphics);
            int from = graphics.IndexOf(blurImage);
            hidden.Clear();
            for (int i = from < 0 ? graphics.Count : from; i < graphics.Count; i++)
                if (graphics[i].enabled)
                {
                    graphics[i].enabled = false;
                    hidden.Add(graphics[i]);
                }
            var worldCamera = canvas.worldCamera;
            float plane = canvas.planeDistance;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1f;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = worldCamera;
            canvas.planeDistance = plane;
            foreach (var g in hidden)
                if (g != null)
                    g.enabled = true;
            hidden.Clear();
            Canvas.ForceUpdateCanvases();
            Graphics.CopyTexture(texture, picture);
            graphics.Clear();

            owner = blurImage;
            PcUrpCameras.SetUiGrab(picture);
            if (!logged)
            {
                logged = true;
                UnityEngine.Debug.Log("[PcPlatform] ui grab: canvas '" + canvas.name + "' (sorting " + canvas.sortingOrder + ", layer "
                    + canvas.gameObject.layer + ") drawn to " + w + "x" + h + " for UI/Blur on '" + blurImage.name + "' ("
                    + (from < 0 ? "not found in the canvas" : "graphic " + from + " in draw order") + ")");
            }
        }

        public static void Release(Graphic blurImage)
        {
            if (owner == null || owner != blurImage)
                return;
            owner = null;
            PcUrpCameras.SetUiGrab(null);
        }
    }
}
#endif
