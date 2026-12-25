// MANUAL (edit layer, uDPR - unlocked frame rate): PokeSanpoModel.Update (the Amity Square walk's random offset) - the 1-in-30
// roll is made once per shipped 30 Hz frame. A wrap of that Range call (Range #0 of 3 along the flow; the other two make the
// offset): with a tick it is the real roll, without one it answers a losing number WITHOUT calling Random, so the random stream
// stays the same.
namespace Dpr.FureaiHiroba {
internal static class patch_PokeSanpoModel_m143
{
	public static int Roll__m143(int min, int max)
	{
		return global::PcPlatform.PcFrameClock.Ticks > 0 ? global::UnityEngine.Random.Range(min, max) : 1;
	}
}
}
