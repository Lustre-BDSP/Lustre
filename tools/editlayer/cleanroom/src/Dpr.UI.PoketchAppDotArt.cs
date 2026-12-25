// Clean-room implementation (pilot 2, batch 3; round 3). Written from specs/Dpr.UI.PoketchAppDotArt.OnUpdate.spec.md and
// interface/Dpr.UI.PoketchApps.interface.md only.
using UnityEngine;

namespace Dpr.UI
{
    public partial class PoketchAppDotArt
    {
        private void OnUpdate(float deltaTime)
        {
            // Touching: A pushed or held, or (ours) a touch / held mouse button.
            bool touching = (GameController.push & UIManager.ButtonA) != 0
                            || (GameController.on & UIManager.ButtonA) != 0
                            || global::PcPlatform.PcMouseTouch.touchCount > 0;

            float cursorX = _poketchInstance.CursorX;
            float cursorY = _poketchInstance.CursorY;

            // Canvas rectangle in world units.
            RectTransform rect = _canvasImage.rectTransform;
            Vector3 position = _canvasImage.transform.position;
            Vector2 size = rect.sizeDelta;
            Vector2 pivot = rect.pivot;
            Vector3 scale = rect.lossyScale;
            float lowX = position.x - size.x * pivot.x * scale.x;
            float lowY = position.y - size.y * pivot.y * scale.y;
            float highX = position.x + size.x * (1f - pivot.x) * scale.x;
            float highY = position.y + size.y * (1f - pivot.y) * scale.y;

            // Ours: the margin converted from UI units to world units.
            float margin = _displayMargin * _poketchInstance.PcUnit;

            bool inside = cursorX >= lowX - margin && cursorX <= highX + margin
                          && cursorY >= lowY - margin && cursorY <= highY + margin;
            if (!inside)
            {
                _isTouchOld = false;
                return;
            }
#if !SWITCH
            // Ours: a canvas with no extent on an axis has no pixels to hit (shipped divided 0 by 0 and
            // cast the NaN to a pixel index); it counts as outside.
            if (size.x * scale.x == 0f || size.y * scale.y == 0f)
            {
                _isTouchOld = false;
                return;
            }
#endif

            // Round 3: the ratio size / (size x lossy scale) is computed first, then multiplied.
            float ratioX = size.x / (size.x * scale.x);
            float localX = (cursorX - lowX) * ratioX;
            float ratioY = size.y / (size.y * scale.y);
            float localY = (cursorY - lowY) * ratioY;
            float rateX = localX / size.x;
            float rateY = localY / size.y;
            int pxX = (int)(rateX * TEXTURE_PIXEL_WIDTH);
            int pxY = (int)(rateY * TEXTURE_PIXEL_HEIGHT);
#if !SWITCH
            // Ours: the margin lets the cursor past the canvas edges; the pixel is kept on the canvas
            // (shipped passed indexes outside it, so each step through the margin re-shaded the edge dot it was clamped onto).
            pxX = Mathf.Clamp(pxX, 0, TEXTURE_PIXEL_WIDTH - 1);
            pxY = Mathf.Clamp(pxY, 0, TEXTURE_PIXEL_HEIGHT - 1);
#endif

            if (touching)
            {
                if (!_isTouchOld)
                    DrawCanvasTexture(pxX, pxY, false);
                else if (pxX != _lastPosPixelX || pxY != _lastPosPixelY)
                    DrawCanvasTexture(pxX, pxY, true);
            }

            _lastPosPixelX = pxX;
            _lastPosPixelY = pxY;
            _isTouchOld = touching;
        }
    }
}
