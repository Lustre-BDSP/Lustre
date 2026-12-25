// Clean-room implementation (pilot 3, batch 3) - written from pilot3/interface + pilot3/specs only.
using UnityEngine;

namespace Dpr.UI
{
    public partial class Townmap
    {
        // Spec: Dpr.UI.Townmap.ClampCursorPos
        protected void ClampCursorPos()
        {
            float unit = PcUnit;

            Vector3 rootPos = _cellRoot.position;
            Vector2 gridSize = _cellRoot.sizeDelta;

            float cell = CellSize * unit;
            float halfCell = CellSizeHalf * unit;
            float gridWidth = gridSize.x * unit;
            float gridHeight = gridSize.y * unit;

            float minX = rootPos.x + cell + halfCell;
            float maxX = rootPos.x + gridWidth - halfCell;
            _cursorPos.x = Mathf.Clamp(_cursorPos.x, minX, maxX);

            float minY = rootPos.y - gridHeight + halfCell;
            float maxY = rootPos.y - halfCell;
            _cursorPos.y = Mathf.Clamp(_cursorPos.y, minY, maxY);
        }
    }
}
