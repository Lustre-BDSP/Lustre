// Clean-room implementation of Dpr.UI.GiftHistoryWindow.Setup(RecvData[]), OnRequiredItemData(IUIButton) and
// OnSelectItemScrollViewItem(IUIButton), written only from the clean-room batch 7 spec,
// the clean-room batch 7 spec,
// the clean-room batch 7 spec and its interface.

namespace Dpr.UI
{
    public partial class GiftHistoryWindow
    {
        /// <summary>Refills recvDataList (same list object) with the records whose deliveryId is not 0, then sets up the scroll view.</summary>
        public void Setup(global::DPData.MysteryGift.RecvData[] recvDatas)
        {
            recvDataList.Clear();
            for (int i = 0; i < recvDatas.Length; i++)
            {
                if (recvDatas[i].deliveryId != 0)
                {
                    recvDataList.Add(recvDatas[i]);
                }
            }
            scrollView.Setup(recvDataList.Count, 0, 0f, false);
        }

        /// <summary>Scroll view "item data required": the row shows the title of the record at its index.</summary>
        private void OnRequiredItemData(global::Dpr.UI.IUIButton button)
        {
            global::Dpr.UI.GiftListItemButton item = button as global::Dpr.UI.GiftListItemButton;
            if (item == null) // Unity equality
            {
                return;
            }
            item.Set(recvDataList[item.GetIndex()]);
        }

        /// <summary>Scroll view "item selected": Select, side panel shows the record, cursor re-parented onto the row.</summary>
        private void OnSelectItemScrollViewItem(global::Dpr.UI.IUIButton button)
        {
            button.Select();
            contentsPanel.Setup(recvDataList[button.GetIndex()]);
            cursor.transform.SetParent(button.GetRectTransform(), false);
        }
    }
}
