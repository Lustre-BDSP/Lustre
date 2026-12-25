// MANUAL (edit layer, uDPR - unlocked frame rate, frame clock): AIStateBase.CommonUpdate (the walking partner's AI) - the action
// lottery rolls once per shipped logic frame. The roll is wrapped: on a rendered frame without a tick it draws no random number
// and answers a value no probability exceeds. Locked (Ticks 1) it is the original.
namespace Dpr.Field.Walking {
internal static class patch_AIStateBase_m082
{
	public static float CommonUpdate__m082(float min, float max)
	{
		if (PcPlatform.PcFrameClock.Ticks <= 0) return float.MaxValue;
		return global::UnityEngine.Random.Range(min, max);
	}
}
}
