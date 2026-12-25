// MANUAL (edit layer, uDPR / ours - unlocked frame rate, frame clock): BattleViewUISystem.Wait - the "..." wait after the status
// windows opened counts logic frames.
// - the counter's increment (the second store along the flow) adds PcFrameClock.Ticks;
// - a rendered frame without a tick must keep waiting even when the count has reached its limit (10): the reset's store then
//   keeps the count and marks the frame, and the exit hook answers "still waiting" for a marked frame. Locked (Ticks 1 every
//   frame) both are the original.
namespace Dpr.Battle.View.Systems {
internal static class patch_BattleViewUISystem_m067
{
	static bool s_noTick;
	public static int Wait__m067_count(global::Dpr.Battle.View.Systems.BattleViewUISystem self, int __value)
	{
		return self.seqDotDispWaitTime + PcPlatform.PcFrameClock.Ticks;
	}
	public static int Wait__m067_reset(global::Dpr.Battle.View.Systems.BattleViewUISystem self, int __value)
	{
		if (PcPlatform.PcFrameClock.Ticks != 0) return __value;
		s_noTick = true;
		return self.seqDotDispWaitTime;
	}
	public static bool Wait__m067_exit(global::Dpr.Battle.View.Systems.BattleViewUISystem self, bool value)
	{
		if (!s_noTick) return value;
		s_noTick = false;
		return false;
	}
}
}
