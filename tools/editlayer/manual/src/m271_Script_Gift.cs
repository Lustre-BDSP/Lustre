// MANUAL (edit layer, National Dex): the script command that gives an item asks Mega.GimmickBag first: the stones and orbs it has put
// into the Bag are one each, and Luminescent's Steven gave the two Primal orbs a second time.
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m271
{
	public static int Gift__m271(int item, int count) => global::Mega.GimmickBag.Gift(global::PcRandomizer.ScriptReward(item), count);

	public static bool CheckGift__m271(int item, int count) =>
		global::ItemWork.IsAddItem(global::PcRandomizer.ScriptReward(item), count);

	public static void GiftName__m271(int tag, int item, int count) =>
		global::Dpr.Message.MessageWordSetHelper.SetItemWord(tag, global::PcRandomizer.RewardName(item), count);

	public static global::Pml.WazaNo GiftMove__m271(global::Pml.Item.ItemManager self, ushort item) =>
		self.GetWazaNo((ushort)global::PcRandomizer.RewardName(item));

	public static global::XLSXContent.ItemTable.SheetItem GiftPocket__m271(global::Pml.Item.ItemManager self, ushort item, bool flag) =>
		self.Get((ushort)global::PcRandomizer.RewardName(item), flag);

	public static void EndGift__m271(EvDataManager self) => global::PcRandomizer.EndReward();
}
}
