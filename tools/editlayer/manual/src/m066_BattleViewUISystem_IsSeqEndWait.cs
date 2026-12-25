// MANUAL (edit layer, uDPR / ours - unlocked frame rate, frame clock): BattleViewUISystem.IsSeqEndWait - the safety counter that
// ends the wait for the end-of-sequence message / HP bars after 100 counts must count shipped 30 Hz logic frames, not rendered
// ones. At 120 fps the original gives up after 0.8 s instead of 3.3 s and lets the sequence run over a message still on screen.
// IL2CPP merged the source's two increments into one, the second store along the flow (the first is the reset): its value becomes
// the field's old count plus PcFrameClock.Ticks. Locked (Ticks 1) it is the original.
namespace Dpr.Battle.View.Systems {
internal static class patch_BattleViewUISystem_m066
{
	public static int IsSeqEndWait__m066(global::Dpr.Battle.View.Systems.BattleViewUISystem self, int __value)
	{
		return self.SeqEndWaitSafetyCount + PcPlatform.PcFrameClock.Ticks;
	}
}
}
