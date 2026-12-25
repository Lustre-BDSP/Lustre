// Clean-room implementation (pilot 5, batch 1). Spec: specs/Dpr.UI.UIManager._CaptureBlueImage.spec.md
using UnityEngine;

namespace Dpr.UI
{
    public partial class UIManager : SmartPoint.AssetAssistant.SingletonMonoBehaviour<Dpr.UI.UIManager>
    {
        internal void _CaptureBlueImage(bool enabled)
        {
            if (SmartPoint.Rendering.DepthOfField.instance == null)
            {
                return;
            }

            RenderTexture blur = SmartPoint.Rendering.DepthOfField.instance.strongerBlurTexture;
            if (blur == null)
            {
                return;
            }

            _blurBgParam.isCapture = enabled;

            if (!enabled)
            {
                return;
            }

            if (_blurBgParam.blankTexture == null)
            {
                Texture2D blank = new Texture2D(2, 2, TextureFormat.ARGB32, false);
                Color32[] pixels = new Color32[4];
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = new Color32(0, 0, 0, 1);
                }
                blank.SetPixels32(pixels, 0);
                blank.Apply(false);
                _blurBgParam.blankTexture = blank;
            }

            // Ours: copy only when a destination exists (never to the screen).
            RenderTexture destination = _blurBgParam.captureBlurTexture;
            if (destination != null)
            {
                Graphics.Blit(blur, destination);
            }
        }
    }
}
