// MANUAL (edit layer, uDPR - unlocked frame rate): PofinGameCalc.CheckNeedChangeRotateDirection - the 1-in-180 change of
// direction is rolled once per 30 Hz step. A wrap of that one Range call: without a tick it answers a losing number WITHOUT
// drawing from Random; with a tick it is the original call.
internal static class patch_PofinGameCalc_m135
{
	public static int Range__m135(int min, int max)
	{
		if (global::PcPlatform.PcFrameClock.Ticks == 0) return 1;
		return global::UnityEngine.Random.Range(min, max);
	}
}
