// MANUAL (edit layer, uDPR / ours - unlocked frame rate, frame clock): UITweener.StartRemoveNewIcon - its local coroutine waits 9
// shipped frames before removing the "new" icon; unlocked, rendered frames would make that wait 4x shorter at 120 fps, so the
// counter adds PcFrameClock.Ticks. The hook sits on the local function's state machine, on the counter's second store along the
// flow (the increment). Locked (Ticks 1) it is the original.
// CARRIES: Dpr.UI.UITweener::StartRemoveNewIcon(Action)
namespace Dpr.UI {
internal static class patch_UITweener_m072
{
	public static int RemoveNew__m072(int __value)
	{
		return __value - 1 + PcPlatform.PcFrameClock.Ticks;
	}
}
}
