// MANUAL (edit layer, OURS - National Dex): eggs of species or forms the installed import lacks (NatDex.Missing). One in the party does not
// hatch, even with no steps left; one waiting in the Day Care waits on while a parent there is such a Pokemon.
internal static class patch_AzukariyaWork_m259
{
	public static bool Egg__m259(bool value)
	{
		if (!value) return false;
		for (int i = 0; i < 2; i++)
			if (global::NatDex.Missing.Keeps(global::AzukariyaWork.Get(i))) return false;
		return true;
	}
}
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m259
{
	public static uint Steps__m259(global::Pml.PokePara.CoreParam __recv) =>
		global::NatDex.Missing.Keeps(__recv) ? 1u : __recv.GetOriginalFriendship();
}
}
