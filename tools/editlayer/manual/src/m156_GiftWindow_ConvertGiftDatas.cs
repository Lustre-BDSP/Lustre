// MANUAL (edit layer, ours - PC gift files diagnostics): GiftWindow.ConvertGiftDatas - after each record is read the log says why
// it is kept or left out ("[PcGiftFiles] record N: ..."). A wrap of the method's only GiftListItemInfo construction, with the
// caller's self and its data parameter: the hook builds the info itself and logs the line. The record number is counted per call:
// it restarts when data is another array than the previous record's. UnityEngine.Debug, not the game's global Debug wrapper.
namespace Dpr.UI {
internal static class patch_GiftWindow_m156
{
	static byte[] s_data;
	static int s_record;

	public static global::Dpr.UI.GiftListItemInfo Info__m156(byte[] buffer, global::Dpr.UI.GiftWindow self, byte[] data)
	{
		var info = new global::Dpr.UI.GiftListItemInfo(buffer);
		if (!ReferenceEquals(data, s_data)) { s_data = data; s_record = 0; }
		s_record++;
		UnityEngine.Debug.Log("[PcGiftFiles] record " + s_record + ": " + info.ConvertResult
			+ (info.ConvertResult == global::DPData.MysteryGift.ConvertResult.SUCCESS
			? ", delivery " + info.GiftData.commonData.deliveryID + (info.GiftData.commonData.deliveryID > 2047 && info.GiftData.commonData.IsReceiveOnce ? " (past 2047: the save reads it as received)" : "") + ", type " + info.GiftData.commonData.dataType + ", card text "
			+ (global::Dpr.UI.GiftMessageUtility.IsValidMessageLabel(info.RecvData) ? "ok" : "missing (SS_net_mystery_card_" + (info.RecvData.textId + 1).ToString("D2") + ")")
			+ ", editions " + info.GiftData.commonData.romVersion + (((1 << global::PlayerWork.playerStatus.rom_code) & info.GiftData.commonData.romVersion) != 0 ? " (this one)" : " (not this one)")
			: ""));
		return info;
	}
}
}
