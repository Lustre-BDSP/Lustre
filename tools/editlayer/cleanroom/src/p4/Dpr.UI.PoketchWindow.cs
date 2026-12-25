using UnityEngine;

namespace Dpr.UI
{
    public partial class PoketchWindow
    {
        private void SetCursorPosition(float posX, float posY)
        {
            float unit = PcUnit;

            float rightBound = _cursorMaxX;
            float upperBound = _cursorMinY;

            float buttonTop = _cursorMaxY + _buttonOffsetY * unit;
            if (posY < buttonTop)
            {
                rightBound = rightBound + _buttonOffsetX * unit;
            }

            if (posX > _cursorMaxX && rightBound > _cursorMaxX)
            {
                float sum = _cursorMaxY + _buttonOffsetY * unit;
                float margin = (_cursolMoveValue + 1f) * unit;
                upperBound = sum - margin;
            }

            float x;
            if (_cursorMinX > posX)
            {
                x = _cursorMinX;
            }
            else if (rightBound < posX)
            {
                x = rightBound;
            }
            else
            {
                x = posX;
            }

            float y;
            if (upperBound < posY)
            {
                y = upperBound;
            }
            else if (_cursorMaxY > posY)
            {
                y = _cursorMaxY;
            }
            else
            {
                y = posY;
            }

            _cursor.transform.position = new Vector3(x, y, 0f);
        }
    }
}
