// MANUAL (edit layer, ours - uDPRE 0.5.15 Nuzlocke, rules option; off: OnItemRestored does nothing):
// BTL_CLIENT.selItemWork_Restore - an item handed back to the bag is uncounted (NzBattle.OnItemRestored), right after the game's
// AddItem, the method's last step. The AddItem call is wrapped; its receiver and item are the values our call needs.
namespace Dpr.Battle.Logic {
internal static class patch_BTL_CLIENT_m059
{
	public static bool SelItemWorkRestore__m059(global::Dpr.Battle.Logic.MainModule __recv, byte clientID, ushort itemID)
	{
		bool r = __recv.AddItem(clientID, itemID);
		global::Nuzlocke.NzBattle.OnItemRestored(__recv, itemID);
		return r;
	}
}
}
