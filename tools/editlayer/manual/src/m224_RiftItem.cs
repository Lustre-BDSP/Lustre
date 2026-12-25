// Manual hooks (National Dex, distortion rifts): the key item's row and texts, put in as the game takes in its own. OURS.
// - ItemWork.Create builds the Bag's list from the item table: the row goes in just before.
// - MessageManager.OnCompleteLoadAssetBundle hands a file of texts to the game: the item's line goes in just before.
namespace Dpr.Message
{
	internal static class patch_MessageManager_m224
	{
		public static void Texts__m224(MessageManager self, LoadAssetBundleTask loadTask)
		{
			global::NatDex.RiftItem.Texts(loadTask.msbtData, loadTask.fileName);
			global::Mega.GimmickBag.Texts(loadTask.msbtData, loadTask.fileName);	// (the two pockets' names, m244)
		}
	}
}

internal static class patch_ItemWork_m224
{
	public static void Create__m224()
	{
		global::NatDex.RiftItem.Table();
		global::Mega.GimmickBag.Table();	// (m244)
	}
}
