// MANUAL (edit layer, ours - the wild randomizer (off: Wild gives the species back)): EvDataManager.EvCmdUrayamaEncountNoChk -
// the Trophy Garden's Pokemon of the day as it is met there (zone 297): the species the command writes to the script's work goes
// through PcRandomizer.Wild. The SetWork call is wrapped.
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m095
{
	public static void UrayamaEncountNoChk__m095(global::Dpr.EvScript.EvWork.WORK_INDEX index, int value)
	{
		global::FlagWork.SetWork(index, global::PcRandomizer.Wild(value, 297));
	}
}
}
