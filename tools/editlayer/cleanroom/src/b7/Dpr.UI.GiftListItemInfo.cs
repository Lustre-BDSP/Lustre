// Clean-room implementation of Dpr.UI.GiftListItemInfo.Create(byte[]), written only from
// the clean-room batch 7 spec and its interface.

namespace Dpr.UI
{
    public partial class GiftListItemInfo
    {
        /// <summary>Copies the first 732 bytes, converts them into giftData, stores the result and (on success) RecvData.</summary>
        private void Create(byte[] data)
        {
            byte[] buffer = new byte[global::DPData.MysteryGiftData.DataSize];
            System.Array.Copy(data, 0, buffer, 0, global::DPData.MysteryGiftData.DataSize);

            ConvertResult = global::MysteryGiftWork.ConvertMysteryGiftData(buffer, out giftData);
            if (ConvertResult == global::DPData.MysteryGift.ConvertResult.SUCCESS)
            {
                RecvData = global::MysteryGiftWork.CreateRecvData(giftData);
            }
        }
    }
}
