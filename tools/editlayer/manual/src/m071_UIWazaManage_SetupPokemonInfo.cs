// MANUAL (edit layer, ours - uDPRE Luminescent pack, option LumiMode or the vanilla "partymenu" toggle):
// UIWazaManage.SetupPokemonInfo - the Move Reminder's list comes from Lumi.PartyUI.CoreParam_CollectRemindableWaza with the
// toggle on. The CollectRemindableWaza call is wrapped.
namespace Dpr.UI {
internal static class patch_UIWazaManage_m071
{
	public static global::System.Collections.Generic.HashSet<global::Pml.WazaNo> SetupPokemonInfo__m071(global::Pml.PokePara.CoreParam __recv)
	{
		return global::Lumi.Toggles.Hook("partymenu") ? global::Lumi.PartyUI.CoreParam_CollectRemindableWaza(__recv) : __recv.CollectRemindableWaza();
	}
}
}
