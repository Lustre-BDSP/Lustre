// MANUAL (edit layer, uDPR - unlocked frame rate: the model-load countdown counts 30 Hz frames (PcFrameClock.Ticks)):
// UIZukan.UpdateLoadModelRequest and its copy inlined in OnUpdate, the one that runs - the load starts only on a frame with a
// tick, and the countdown goes down by the ticks, not below 0. The generated bodies have the load request inlined, so the hooks
// attach to the two stores of loadModelCount along the flow: the first is the countdown, the second the reset when the load starts
// (the anchor of the condition).
namespace Dpr.UI {
internal static class patch_UIZukan_m104
{
	public static bool Cond__m104(global::Dpr.UI.UIZukan self, float deltaTime, bool __cond)
	{
		return __cond && global::PcPlatform.PcFrameClock.Ticks > 0;
	}
	public static int Count__m104(global::Dpr.UI.UIZukan self, float deltaTime, int __value)
	{
		return global::UnityEngine.Mathf.Max(0, self.loadModelCount - global::PcPlatform.PcFrameClock.Ticks);
	}
}
}
