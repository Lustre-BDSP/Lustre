// Clean-room implementation (pilot 2, batch 3; round 3). Written from specs/Dpr.UI.PoketchAppMemo.OnUpdate.spec.md and
// interface/Dpr.UI.PoketchApps.interface.md only.
using UnityEngine;

namespace Dpr.UI
{
    public partial class PoketchAppMemo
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
            if (inside)
            {
                if (touching && _state != PoketchAppMemo.PoketchAppMemoState.None)
                {
                    // Round 3: the ratio size / (size x lossy scale) is computed first, then multiplied.
                    float ratioX = size.x / (size.x * scale.x);
                    float localX = (cursorX - lowX) * ratioX;
                    float ratioY = size.y / (size.y * scale.y);
                    float localY = (cursorY - lowY) * ratioY;
                    float rateX = localX / size.x;
                    float rateY = localY / size.y;
                    int pxX = (int)(rateX * _texturePixelWidth);
                    int pxY = (int)(rateY * _texturePixelHeight);

                    bool writing = _state == PoketchAppMemo.PoketchAppMemoState.Write;
                    Color color = writing ? _pencolor : Color.clear;
                    int thickness = writing ? _pxWriteThickness : _pxEraceThickness;
                    DrawCanvasTexture(color, pxX, pxY, thickness, _isTouchOld);
                }
                _isTouchOld = touching;
            }
            else
            {
                _isTouchOld = false;
            }

            SetCursor(_poketchInstance.IsCursorOnDisplay() ? _state : PoketchAppMemo.PoketchAppMemoState.None);
        }
    }
}
