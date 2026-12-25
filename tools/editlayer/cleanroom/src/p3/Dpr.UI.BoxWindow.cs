// Clean-room implementation (pilot 3, batch 1) - written from pilot3/interface + pilot3/specs only.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dpr.UI
{
    public partial class BoxWindow
    {
        // Spec: Dpr.UI.BoxWindow.SetIconSelect (List overload)
        private void SetIconSelect(List<PokemonIcon> swapIcons, List<UINavigator> navigators, bool isEnable, bool isFromHide, Action callback = null)
        {
            int count = navigators.Count;
            Vector3[] destinations = new Vector3[count];
            Action onComplete = null;
            float unitScale = global::PcPlatform.PcUiRoot.UnitScale(this);

            for (int i = 0; i < count; i++)
            {
                BoxItem item = GetNaviItem(navigators[i]);
                if (item == null)
                    continue;

                PokemonIcon target = item.GetSwapRoot();
                PokemonIcon swapIcon = swapIcons[i];

                if (isEnable)
                {
                    swapIcon.transform.position = target.transform.position;

                    var param = item.pokemonParam;
                    if (param != null)
                    {
                        swapIcon.SetActive(true);
                        swapIcon.Copy(target);
                        swapIcon.monsIcon.SetActive(_displayMode != DisplayMode.Item);
                        swapIcon.itemIcon.SetActive(_displayMode == DisplayMode.Item && param.GetItem() != 0);
                        swapIcon.ballDecoIcon.SetActive(_displayMode != DisplayMode.Item && target.ballDecoIcon.IsActive());
                    }
                    else
                    {
                        swapIcon.SetActive(false);
                        swapIcon.itemIcon.SetActive(false);
                        swapIcon.ballDecoIcon.SetActive(false);
                    }

                    destinations[i] = target.transform.position + BoxItem._moveIconOffset * unitScale;

                    onComplete = () =>
                    {
                        if (callback != null)
                            callback();
                    };
                }
                else
                {
                    destinations[i] = target.transform.position;

                    // Captures this slot's target: the last non-skipped slot's action is the one used (see QUESTIONS.md).
                    PokemonIcon slotTarget = target;
                    onComplete = () =>
                    {
                        for (int j = 0; j < count; j++)
                        {
                            swapIcons[j].SetActive(false);
                            slotTarget.SetActive(true);
                        }
                        if (callback != null)
                            callback();
                    };
                }

                if (isFromHide)
                {
                    switch (_displayMode)
                    {
                        case DisplayMode.Arrangement:
                            if (isEnable || _swapIcons[i].monsIcon.sprite != null)
                                item.SetIconDefault(false);
                            break;

                        case DisplayMode.Item:
                            item.Select(false, false);
                            target.itemIcon.SetActive(false);
                            break;

                        case DisplayMode.Battle:
                        {
                            BoxPartyItem partyItem = item as BoxPartyItem;
                            if (isEnable)
                            {
                                if (partyItem != null)
                                {
                                    partyItem.SelectOnlyIcon(true, true);
                                    partyItem.ShowName(false);
                                }
                                else
                                {
                                    item.Select(true, true);
                                }
                            }
                            else
                            {
                                item.SetIconDefault(false);
                                if (partyItem != null)
                                    partyItem.ShowName(false);
                            }
                            break;
                        }

                        default:
                            break;
                    }
                }
            }

            _twSequence = SetIconMoveSequence(count, swapIcons.ToArray(), destinations, onComplete);
        }

        // Spec: Dpr.UI.BoxWindow.SetSwapRootParent
        private void SetSwapRootParent()
        {
            if (_fromNavigator == null)
                return;

            BoxItem item = GetNaviItem(_navigator);
            Vector3 anchor = item != null
                ? item.GetSwapRoot().transform.position
                : _navigator.transform.position;

            _swapIcon.transform.position = anchor + BoxItem._moveIconOffset * global::PcPlatform.PcUiRoot.UnitScale(this);
        }

        // Spec: Dpr.UI.BoxWindow.SetSelectIcons
        private void SetSelectIcons(UINavigator.NavigateType dirType = (UINavigator.NavigateType)(-1))
        {
            if (!IsRangeSelecting())
            {
                SetSwapRootParent();
                return;
            }

            RectTransform cursorRect = _cursor.transform as RectTransform;
            Vector3 cursorPos = cursorRect.position;
            Vector3 beginPos = _rangeBeginNavigator.transform.position;
            float dx = cursorPos.x - beginPos.x;
            float dy = cursorPos.y - beginPos.y;

            float unitScale = global::PcPlatform.PcUiRoot.UnitScale(this);
            float ux = dx / unitScale;
            float uy = dy / unitScale;

            RectTransform rangeRect = _rangeCursor.rectTransform;
            rangeRect.sizeDelta = new Vector3(Mathf.Abs(ux), Mathf.Abs(uy), 0f);
            rangeRect.localPosition = new Vector3(ux / 2f, uy / 2f, 0f);

            switch (dirType)
            {
                case UINavigator.NavigateType.Left:
                    _rangeX -= 1;
                    break;
                case UINavigator.NavigateType.Top:
                    _rangeY -= 1;
                    break;
                case UINavigator.NavigateType.Right:
                    _rangeX += 1;
                    break;
                case UINavigator.NavigateType.Bottom:
                    _rangeY += 1;
                    break;
                default:
                    break;
            }
        }

        // ---- Batch 2 ----

        // Spec: Dpr.UI.BoxWindow.GetRangeFromNavigators
        // Written without lambdas / local functions so no compiler-generated member is added to the host type.
        private void GetRangeFromNavigators(ref List<UINavigator> recieveList, UINavigator startNavi)
        {
            int width = Math.Abs(_rangeX) + 1;
            int height = Math.Abs(_rangeY) + 1;

            // Gather the rectangle row by row.
            List<UINavigator> slots = new List<UINavigator>(width * height);
            UINavigator rowStart = startNavi;
            for (int row = 0; row < height; row++)
            {
                UINavigator current = rowStart;
                for (int col = 0; col < width; col++)
                {
                    slots.Add(current);
                    current = _rangeX > 0 ? current.right : current.left;
                }
                rowStart = _rangeY > 0 ? rowStart.bottom : rowStart.top;
            }

            // Order by NaviParam.index, ascending (stable insertion sort).
            for (int i = 1; i < slots.Count; i++)
            {
                UINavigator navi = slots[i];
                int index = ((NaviParam)navi.userParam).index;
                int j = i - 1;
                while (j >= 0 && ((NaviParam)slots[j].userParam).index > index)
                {
                    slots[j + 1] = slots[j];
                    j--;
                }
                slots[j + 1] = navi;
            }

            // Bounds of the slots holding a Pokemon.
            int count = slots.Count;
            bool[] hasPokemon = new bool[count];
            int minCol = width;
            int minRow = height;
            int maxCol = 0;
            int maxRow = 0;
            for (int i = 0; i < count; i++)
            {
                hasPokemon[i] = GetNaviItem(slots[i]).pokemonParam != null;
                if (!hasPokemon[i])
                    continue;

                int col = i % width;
                int row = i / width;
                if (col < minCol) minCol = col;
                if (col > maxCol) maxCol = col;
                if (row < minRow) minRow = row;
                if (row > maxRow) maxRow = row;
            }

            // Reset the outputs.
            _existSwapIndexes.Clear();
            if (recieveList == null)
                recieveList = new List<UINavigator>(30);
            else
                recieveList.Clear();

            // Collect the trimmed rectangle.
            for (int i = 0; i < count; i++)
            {
                int col = i % width;
                int row = i / width;
                if (col < minCol || col > maxCol || row < minRow || row > maxRow)
                    continue;

                recieveList.Add(slots[i]);
                if (hasPokemon[i])
                    _existSwapIndexes.Add(recieveList.Count - 1);
            }

            // Trimmed size.
            _rangeWidth = maxCol - minCol + 1;
            _rangeHeight = maxRow - minRow + 1;
        }
    }
}
