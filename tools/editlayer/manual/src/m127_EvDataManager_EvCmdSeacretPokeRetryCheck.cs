// MANUAL (edit layer, ours - the randomizer, off by default): EvDataManager.EvCmdSeacretPokeRetryCheck, the retry check for
// legendary / static encounters. The game compares the script's species with the captured one; with the randomizer on, its
// replacement for that species (PcRandomizer.Static) counts as well. The answer only feeds the method's one SetWork call, so a
// wrap of that call turns a "no" into a "yes" when a Pokemon was captured, the script passed the species (three or more
// arguments) and the replacement is the one captured; a "yes" stays. With the option off Static gives the species back, so the
// result is the original's.
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m127
{
	public static void SetWork__m127(global::Dpr.EvScript.EvWork.WORK_INDEX index, int value, global::Dpr.EvScript.EvDataManager self)
	{
		if (value == 0 && global::PlayerWork.capturedMonsNo != global::Pml.MonsNo.NULL && self._evArg.Length >= 3
			&& (global::Pml.MonsNo)global::PcRandomizer.Static(self.GetArgInt(self._evArg[2]), (int)global::PlayerWork.zoneID) == global::PlayerWork.capturedMonsNo)
			value = 1;
		global::FlagWork.SetWork(index, value);
	}
}
}
