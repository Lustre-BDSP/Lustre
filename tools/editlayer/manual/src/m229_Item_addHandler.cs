// MANUAL (edit layer, OURS - National Dex): Handler.Item.addHandler, the battle's lookup of what a held item does. The items
// of the later games that make a form (NatDex.FormItemsBattle) get their handlers here; every other item goes the game's way.
namespace Dpr.Battle.Logic.Handler {
internal static class patch_Item_m229
{
	public static bool Later__m229(global::Dpr.Battle.Logic.EventSystem pEventSystem, global::Dpr.Battle.Logic.BTL_POKEPARAM bpp, ushort itemNo, out global::Dpr.Battle.Logic.EventFactor __result)
	{
		__result = null;
		var table = global::NatDex.FormItemsBattle.Handlers(itemNo);
		if (table == null) return false;
		uint order = (ushort)bpp.GetValue_Base(global::Dpr.Battle.Logic.BTL_POKEPARAM.ValueID.BPP_AGILITY);
		__result = pEventSystem.AddFactor(global::Dpr.Battle.Logic.EventFactorType.ITEM, itemNo, global::Dpr.Battle.Logic.EventPriority.ITEM, order, bpp.GetID(), table, (byte)table.Length);
		return true;
	}
}
}
