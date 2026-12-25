// Manual hooks (National Dex): the Bag's pockets for Mega Stones and Z-Crystals (Mega.GimmickBag). OURS.
// - ItemWork builds nine lists by the rows' pocket numbers: the rows are made to fit before (m224), the two further lists are added after.
// - Whatever counts to nine by pocket or tab gets room for twelve (ItemListMemory, BagItemPanel's names, BagIconPanel's
//   pictures) or is answered by us (sorting).
// - UIBag gets the two tabs; the shop's sell window has a panel of its own and stays as it is.
// - Events and texts that name an item's pocket.
using Dpr.Item;

namespace Dpr.Message
{
	internal static class patch_MessageWordSetHelper_m244
	{
		public static bool PocketName__m244(int tagIndex, int wordIndex) => global::Mega.GimmickBag.PocketName(tagIndex, wordIndex);
	}
}

internal static class patch_ItemWork_m244
{
	public static void Build__m244() { global::Mega.GimmickBag.Build(); }
	public static bool Sort__m244(int categoryId, ItemInfo.SortType sortType) => global::Mega.GimmickBag.Sort(categoryId, sortType);
}

namespace Dpr.Item
{
	internal static class patch_ItemListMemory_m244
	{
		public static void Room__m244(ItemListMemory self) { global::Mega.GimmickBag.Memory(self); }
	}
}

namespace Dpr.EvScript
{
	internal static class patch_EvDataManager_m244
	{
		public static void Pocket__m244(EvDataManager self) { global::Mega.GimmickBag.EventPocket(self.GetArgInt(self._evArg[1])); }
	}
}

namespace Dpr.UI
{
	internal static class patch_BagItemPanel_m244
	{
		public static void Names__m244() { BagItemPanel.CategoryNameMessageLabels = global::Mega.GimmickBag.Labels(BagItemPanel.CategoryNameMessageLabels); }
	}

	internal static class patch_BagIconPanel_m244
	{
		// (Set itself is written out where the tabs are chosen, a hook on it would never be asked)
		public static void Pictures__m244(BagIconPanel self) { self.overlapSprites = global::Mega.GimmickBag.Pictures(self.overlapSprites); }
	}

	internal static class patch_UIBag_m244
	{
		public static void Tabs__m244(UIBag self) { global::Mega.GimmickBag.Tabs(self); }
		public static void Row__m244(UIBag self) { global::Mega.GimmickBag.Row(self); }
	}
}
