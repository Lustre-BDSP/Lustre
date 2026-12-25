// MANUAL (edit layer, uDPR - unlocked frame rate): DigStoneBoxResult.OnUpdate, the step that waits for the statue to load. Its
// wait counts shipped 30 Hz frames, so the counter must go up by PcFrameClock.Ticks, and the statue appears once more than three
// are counted. The generated body stores the raised count first and then tests the old one, so:
// - store_value on the counter's only store adds the ticks (at one tick, the original's step);
// - a condition hook on the counter's test looks at the new count. It is anchored on the null test of the statue's model
//   (op_Inequality, the method's only one), which runs exactly when the counter's test passes. At one tick this is the original's
//   test, bit for bit.
namespace Dpr.DigFossil {
internal static class patch_DigStoneBoxResult_m140
{
	public static int Count__m140(global::Dpr.DigFossil.DigStoneBoxResult self, int __value)
	{
		return self.statueLoadWaitCount + global::PcPlatform.PcFrameClock.Ticks;
	}
	public static bool Wait__m140(global::Dpr.DigFossil.DigStoneBoxResult self, bool __cond)
	{
		return self.statueLoadWaitCount > 3;
	}
}
}
