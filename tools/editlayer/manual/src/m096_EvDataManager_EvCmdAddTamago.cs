// MANUAL (edit layer, ours - the randomizer's "gift Pokemon" option (off: Egg gives the species back)):
// EvDataManager.EvCmdAddTamago - the gift egg's species is randomized (PcRandomizer.Egg). The value of the one store of the new
// Pokemon's species is replaced.
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m096
{
	public static global::Pml.MonsNo AddTamago__m096(global::Dpr.EvScript.EvDataManager self, global::Pml.MonsNo __value)
	{
		return (global::Pml.MonsNo)global::PcRandomizer.Egg((int)__value, (int)global::PlayerWork.zoneID);
	}
}
}
