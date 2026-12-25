// Clean-room implementation (pilot 2, batch 3). Written from specs/Dpr.UI.UIScrollView.Setup.spec.md and
// interface/Dpr.UI.UIScrollView.interface.md only.
using UnityEngine;

namespace Dpr.UI
{
    public partial class UIScrollView
    {
        public void Setup(int itemCount, int selectIndex = 0, float scrollPos = 0f, bool isForceScroll = false)
        {
            this.itemCount = itemCount;

            int rows = Mathf.CeilToInt((float)itemCount / (float)gridItemCount);
            // Ours: integer division as on the Switch (0 when dividing by 0).
            int visibleRows = global::PcPlatform.PcIntDiv.Div(viewItemCount, gridItemCount);

            contentSize = topPadding + bottomPadding + itemSize * rows + spacing * (rows - 1);
            maxScrollValue = Mathf.Max(contentSize - viewportSize, 0f);
            viewMaxIndex = Mathf.Max(itemCount - visibleRows, 0);

            indexSelector.Setup(0, Mathf.Max(itemCount - 1, 0));
            indexSelector.SetCurrentIndex(selectIndex);

            scrollRect.content.sizeDelta = isHorizontal ? new Vector2(contentSize, 0f) : new Vector2(0f, contentSize);

            // Start position.
            float position = scrollPos;
            if (isForceScroll)
            {
                if (position == 0f)
                    position = itemSizeWithSpacing * selectIndex;
            }
            else if (position == 0f && selectIndex >= viewItemCount)
            {
                position = itemSizeWithSpacing * selectIndex;
                float beginOffset = itemSizeWithSpacing * beginScrollCount;
                if (position > beginOffset)
                    position -= beginOffset;
            }

            // Clamp.
            float scrollRange = contentSize - viewportSize;
            if (position >= scrollRange && scrollRange > 0f)
                position = scrollRange;

            // First item to build.
            int startItem = (int)(position / (float)itemSizeWithSpacing);
            if (viewMaxIndex > viewItemCount && startItem >= topPaddingItemCount + viewMaxIndex)
            {
                startItem = viewMaxIndex - duplicateItemCount;
            }
            else if (startItem > 0)
            {
                if (topPadding > 0)
                    startItem -= global::PcPlatform.PcIntDiv.Div(topPadding, itemSizeWithSpacing);
                startItem -= paddingItemCount;
            }

            ForceUpdateItems(Mathf.Max(startItem, 0));
            SetScrollRectAnchorPosition(position);
            SetSelectIndex(selectIndex);

            // Ours, last: lay the content out this frame.
            PcLayoutContentNow();
        }
    }
}
