// Clean-room implementation of Dpr.UI.PoketchAppDotArt.SetPixelColor(int, int, int), written only from
// the clean-room batch 7 spec and its interface.

namespace Dpr.UI
{
    public partial class PoketchAppDotArt
    {
        /// <summary>Advances one dot's shade (reset to 0 at the palette length) and writes its colour into the canvas buffer.</summary>
        private void SetPixelColor(int pxX, int pxY, int addColorIndex)
        {
            pxX = global::UnityEngine.Mathf.Clamp(pxX, 0, TEXTURE_PIXEL_WIDTH - 1);
            pxY = global::UnityEngine.Mathf.Clamp(pxY, 0, TEXTURE_PIXEL_HEIGHT - 1);

            // Shade buffer: top row first; colour buffer: bottom row first.
            int indexPos = (TEXTURE_PIXEL_HEIGHT - 1 - pxY) * TEXTURE_PIXEL_WIDTH + pxX;
            int colorPos = pxY * TEXTURE_PIXEL_WIDTH + pxX;

            if (!global::ExtensionMethods.IsBounds(_canvasColorIndexBuffer, indexPos))
            {
                return;
            }

            int shade = _canvasColorIndexBuffer[indexPos] + addColorIndex;
            if (shade >= _fillColors.Length)
            {
                shade = 0; // reset, not modulo; negative not corrected
            }

            if (!global::ExtensionMethods.IsBounds(_canvasColorBuffer, colorPos))
            {
                return;
            }

            _canvasColorBuffer[colorPos] = _fillColors[shade];
            _canvasColorIndexBuffer[indexPos] = shade;
        }
    }
}
