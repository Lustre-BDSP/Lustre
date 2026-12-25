// Clean-room implementation of LayoutScrollView.UpdateCells(Rect), written only from
// the clean-room batch 9 spec and
// its interface.

namespace SmartPoint.Components
{
    public partial class LayoutScrollView
    {
        /// <summary>One layout pass: rebuild / measure cells, place them in rows or columns, hand observers to visible cells, erase, size the content.</summary>
        private void UpdateCells(global::UnityEngine.Rect clipRect)
        {
            if (_cells.Count == 0)
            {
                return; // content size NOT updated
            }

            float wrap = wrapPoint; // read once per pass
            global::UnityEngine.Vector2 position = new global::UnityEngine.Vector2(_margin.left, _margin.top);
            global::UnityEngine.Vector2 contentSize = global::UnityEngine.Vector2.zero;
            float lineSize = 0f;
            int lineCount = 0;
            bool sizeUpdated = false;
            global::System.Collections.Generic.List<global::SmartPoint.Components.LayoutScrollView.Cell> eraseList =
                new global::System.Collections.Generic.List<global::SmartPoint.Components.LayoutScrollView.Cell>();

            // Plain foreach: callbacks that change _cells make the enumerator throw (shipped).
            foreach (global::SmartPoint.Components.LayoutScrollView.Cell cell in _cells)
            {
                if (cell.rebuild)
                {
                    if (cell.observer == null) // Unity null test
                    {
                        global::SmartPoint.Components.LayoutCellObserver newObserver = GetCellObserver();
                        if (newObserver == null)
                        {
                            continue; // skipped: not placed, not erased, not hidden
                        }

                        newObserver.enabled = true;
                        global::UnityEngine.RectTransform rectTransform = newObserver.GetComponent<global::UnityEngine.RectTransform>();
                        global::UnityEngine.Vector3 scale = rectTransform.localScale;
                        cell.localScale = new global::UnityEngine.Vector2(scale.x, scale.y);
                        cell.observer = newObserver;
                        newObserver.cell = cell;
                        newObserver.OnSetup();
                        global::UnityEngine.UI.LayoutRebuilder.MarkLayoutForRebuild(rectTransform);
                    }

                    if (wrap <= 0f)
                    {
                        continue; // NaN does not count as "zero or negative"
                    }

                    global::SmartPoint.Components.LayoutCellObserver observer = cell.observer;
                    if (!observer.IsReady())
                    {
                        continue; // stays in rebuild state, retried next pass
                    }

                    if (observer.OnRebuildLayout())
                    {
                        global::UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(observer.GetComponent<global::UnityEngine.RectTransform>());
                    }

                    cell.dirty = true;
                    if (cell.calculate)
                    {
                        cell.size = observer.sizeDelta;
                        sizeUpdated = true; // calculate stays set (shipped)
                    }

                    observer.transform.localScale = cell.localScale; // z becomes 0 (shipped)
                    cell.rebuild = false;
                }
                else if (cell.observer != null && cell.calculate)
                {
                    // Measure step (does not set the "size updated" flag).
                    global::SmartPoint.Components.LayoutCellObserver observer = cell.observer;
                    observer.transform.localScale = cell.localScale; // z 0
                    cell.calculate = false;
                    cell.size = observer.sizeDelta;
                }

                if (cell.erase)
                {
                    eraseList.Add(cell);
                    continue;
                }

                if (cell.hide)
                {
                    cell.Close();
                    continue;
                }

                // Placement.
                bool wrapLine = _wrapType == global::SmartPoint.Components.LayoutScrollView.WrapType.FixedCount && lineCount >= _maxColumnCount;
                bool viewportWrapTested = _wrapType == global::SmartPoint.Components.LayoutScrollView.WrapType.ViewportRect && lineCount >= 1;
                global::UnityEngine.Vector2 cellPosition;

                if (_startAxis == global::SmartPoint.Components.LayoutScrollView.StartAxis.Horizontal)
                {
                    if (viewportWrapTested && position.x + cell.size.x >= wrap)
                    {
                        wrapLine = true;
                    }

                    if (wrapLine)
                    {
                        position.x = _margin.left;
                        position.y = (float)((float)(position.y + lineSize) + _cellSpacing.y); // (y + line) + spacing
                        lineSize = cell.size.y;
                        lineCount = 0;
                    }
                    else
                    {
                        lineSize = global::UnityEngine.Mathf.Max(lineSize, cell.size.y);
                    }

                    // Shipped: the running x is NOT advanced after a cell (all cells of a row share the row's x).
                    cellPosition = position;
                }
                else
                {
                    if (viewportWrapTested && position.y + cell.size.y >= wrap)
                    {
                        wrapLine = true;
                    }

                    if (wrapLine)
                    {
                        position.x = (float)((float)(position.x + lineSize) + _cellSpacing.x); // (x + line) + spacing
                        position.y = _margin.top;
                        lineSize = cell.size.x;
                        lineCount = 0;
                    }
                    else
                    {
                        lineSize = global::UnityEngine.Mathf.Max(lineSize, cell.size.x);
                    }

                    cellPosition = position; // placed before the advance
                    // Spacing + height are added FIRST, then that sum to the running y (single precision; round 2, F1).
                    float advance = (float)(_cellSpacing.y + cell.size.y);
                    position.y = (float)(position.y + advance);
                }

                cell.localPosition = new global::UnityEngine.Vector2(cellPosition.x, -cellPosition.y);
                global::UnityEngine.Rect cellRect = new global::UnityEngine.Rect(cellPosition, cell.size);
                contentSize = global::UnityEngine.Vector2.Max(contentSize, cellPosition + cell.size);
                cell.visibility = clipRect.Overlaps(cellRect);

                if (cell.visibility)
                {
                    cell.clippingX = cellRect.xMin < clipRect.xMin ? -1 : (cellRect.xMax > clipRect.xMax ? 1 : 0);
                    cell.clippingY = cellRect.yMin < clipRect.yMin ? -1 : (cellRect.yMax > clipRect.yMax ? 1 : 0);

                    if (cell.observer == null) // Unity null test
                    {
                        global::SmartPoint.Components.LayoutCellObserver newObserver = GetCellObserver();
                        if (newObserver == null)
                        {
                            continue; // placed, but does not count towards the line (shipped)
                        }

                        newObserver.cell = cell;
                        newObserver.OnSetup();
                        cell.observer = newObserver;
                        cell.rebuild = true; // measured next pass
                        newObserver.enabled = true;
                    }

                    // One flag for the whole pass: after any re-measure no cell opens in this pass (shipped).
                    if (!sizeUpdated && cell.dirty)
                    {
                        cell.observer.OnOpen(cellRect);
                        cell.dirty = false;
                    }

                    lineCount++;
                }
                else
                {
                    cell.clippingX = 0;
                    cell.clippingY = 0;
                    cell.Close();
                    lineCount++;
                }
            }

            foreach (global::SmartPoint.Components.LayoutScrollView.Cell erased in eraseList)
            {
                erased.Close();
                _cells.Remove(erased);
            }

            _contentRectTransform.sizeDelta = new global::UnityEngine.Vector2(contentSize.x + _margin.right, contentSize.y + _margin.bottom);
        }
    }
}
