using UnityEngine;

namespace Dpr.UI
{
    public partial class Townmap
    {
        public Vector3 ToCellIconPos(Vector2 cellPos)
        {
            Vector3 pos = _cellRoot.position;
            float unit = PcUnit;

            float dx = cellPos.x * CellSize;
            dx = dx * unit;
            pos.x = pos.x + dx;

            float dy = cellPos.y * CellSize;
            dy = dy * unit;
            pos.y = pos.y - dy;

            float half = CellSizeHalf * unit;
            return pos + new Vector3(half, -half, 0f);
        }

        protected bool UpdateDigitalMove(float deltaTime, UIInputController input)
        {
            Vector3 before = _cursorPos;
            float step = CellSize * PcUnit; // ours: one cell in world pixels

            if (input.IsOnButton(UIManager.StickLUp))
            {
                if (input.IsPushOrRepeatButton(UIManager.StickLUp))
                {
                    _cursorPos.y = _cursorPos.y + step;
                    if (input.IsOnButton(UIManager.StickLRight))
                    {
                        _cursorPos.x = _cursorPos.x + step;
                    }
                    else if (input.IsOnButton(UIManager.StickLLeft))
                    {
                        _cursorPos.x = _cursorPos.x + -step;
                    }
                }
            }
            else if (input.IsOnButton(UIManager.StickLDown))
            {
                if (input.IsPushOrRepeatButton(UIManager.StickLDown))
                {
                    _cursorPos.y = _cursorPos.y - step;
                    if (input.IsOnButton(UIManager.StickLRight))
                    {
                        _cursorPos.x = _cursorPos.x + step;
                    }
                    else if (input.IsOnButton(UIManager.StickLLeft))
                    {
                        _cursorPos.x = _cursorPos.x + -step;
                    }
                }
            }
            else if (input.IsPushOrRepeatButton(UIManager.StickLRight))
            {
                _cursorPos.x = _cursorPos.x + step;
            }
            else if (input.IsPushOrRepeatButton(UIManager.StickLLeft))
            {
                _cursorPos.x = _cursorPos.x + -step;
            }

            if (_cursorPos.x == before.x && _cursorPos.y == before.y)
            {
                return false;
            }

            ClampCursorPos();

            Cell previous = GetCell(ToCellPos(before));
            Cell current = GetCurrentCell();
            if (!object.ReferenceEquals(previous, current))
            {
                PlayCellChangeSe(current);
                CellChanged(GetCurrentCell(), false, false);
            }

            return true;
        }

        protected bool UpdateAnalogMove(float deltaTime, UIInputController input)
        {
            if (!input.inputEnabled)
            {
                return false;
            }

            Vector2 previousMoveVec = _moveVec;
            _moveVec = GameController.analogStickL;
            if (_moveVec.sqrMagnitude == 0f)
            {
                _moveVec = GameController.analogStickR;
            }

            if (_moveVec.sqrMagnitude > 0f)
            {
                Vector2 previousCellPos = ToCellPos(_cursorPos);
                float speed = ((deltaTime * 60f) * _cursorSpeed) * PcUnit; // ours: last factor
                _cursorPos.x = _cursorPos.x + speed * _moveVec.x;
                _cursorPos.y = _cursorPos.y + speed * _moveVec.y;
                ClampCursorPos();
                Vector2 newCellPos = ToCellPos(_cursorPos);
                if (newCellPos.x != previousCellPos.x || newCellPos.y != previousCellPos.y)
                {
                    if (!object.ReferenceEquals(GetCell(previousCellPos), GetCurrentCell()))
                    {
                        _isAnalogCellChanged = true;
                        CellChanged(GetCurrentCell(), false, true);
                    }
                }
                return true;
            }

            if (previousMoveVec.sqrMagnitude > 0f)
            {
                Vector2 cellPos = ToCellPos(_cursorPos);
                Vector3 iconPos = ToCellIconPos(cellPos);

                Cell cell = GetCell(cellPos);
                if (!(Cell.UseData(cell) && cell.IsFly(false)))
                {
                    int[] offsetX = { -1, 0, 1, -1, 1, -1, 0, 1 };
                    int[] offsetY = { -1, -1, -1, 0, 0, 1, 1, 1 };
                    Cell best = null;
                    float bestDistance = float.MaxValue;

                    for (int k = 0; k < offsetX.Length; k++)
                    {
                        int x = offsetX[k] + (int)cellPos.x;
                        int y = offsetY[k] + (int)cellPos.y;
                        if (x < 0 || x >= CellNumX || y < 0 || y >= CellNumY)
                        {
                            continue;
                        }

                        Cell neighbour = _cells[y, x];
                        if (!(Cell.UseData(neighbour) && neighbour.IsFly(false)))
                        {
                            continue;
                        }

                        Vector2 dir = new Vector2(offsetX[k], -offsetY[k]).normalized * (CellSize * PcUnit);
                        Vector3 target = iconPos;
                        target.x = target.x + dir.x;
                        target.y = target.y + dir.y;
                        float distance = (target - _cursorPos).magnitude;
                        if (distance < bestDistance)
                        {
                            bestDistance = distance;
                            best = neighbour;
                        }
                    }

                    if (!object.ReferenceEquals(best, null) && bestDistance <= _snapDistance * PcUnit)
                    {
                        Vector2 snap = best.data.TownPosXZ;
                        SetCursorPos(snap);
                        if (snap.x != cellPos.x || snap.y != cellPos.y)
                        {
                            _isAnalogCellChanged = true;
                            CellChanged(GetCurrentCell(), false, true);
                        }
                        cellPos = snap;
                    }
                }

                if (_isAnalogCellChanged)
                {
                    PlayCellChangeSe(GetCell(cellPos));
                }
                SetCursorPos(cellPos);
            }

            _isAnalogCellChanged = false;
            return false;
        }
    }
}
