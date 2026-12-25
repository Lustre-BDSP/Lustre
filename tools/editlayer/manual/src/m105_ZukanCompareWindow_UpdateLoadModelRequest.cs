// MANUAL (edit layer, uDPR - unlocked frame rate, as m104): ZukanCompareWindow.UpdateLoadModelRequest - a frame without a tick
// does nothing (an entry skip: the game's own early exit has no side effects), and the countdown, the first of loadModelCount's
// two stores along the flow, goes down by the ticks, not below 0. UpdateTrans, the one that runs, has the method inlined: there
// the start of the load (the second store) waits for a tick, and a frame without one leaves the countdown as it is.
namespace Dpr.UI {
internal static class patch_ZukanCompareWindow_m105
{
	public static bool Skip__m105(global::Dpr.UI.ZukanCompareWindow self, float deltaTime)
	{
		return global::PcPlatform.PcFrameClock.Ticks == 0;
	}
	public static bool Cond__m105(global::Dpr.UI.ZukanCompareWindow self, float deltaTime, bool __cond)
	{
		return __cond && global::PcPlatform.PcFrameClock.Ticks > 0;
	}
	public static int Count__m105(global::Dpr.UI.ZukanCompareWindow self, float deltaTime, int __value)
	{
		return global::System.Math.Max(0, self.loadModelCount - global::PcPlatform.PcFrameClock.Ticks);
	}
}
}
