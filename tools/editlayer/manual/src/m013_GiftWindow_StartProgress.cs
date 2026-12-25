// MANUAL (edit layer, ours, frame clock): Dpr.UI.GiftWindow.StartProgress(int) - each progress step waits 3 shipped (30 Hz)
// frames. With our uncapped frame clock a rendered frame is not a shipped frame, so the inner counter advances by
// PcFrameClock.Ticks (the 30 Hz frames this rendered frame completed, 0 or more). The generated body stores the counter three
// times, two resets and one increment, and each store has its own hook: a reset stays 0, the increment adds Ticks.
namespace Dpr.UI {
internal partial class patch_GiftWindow : global::Dpr.UI.GiftWindow
{
	public static int StartProgress__m013_0(global::Dpr.UI.GiftWindow self, ref int i, int __value)
	{
		return __value == 0 ? 0 : i + global::PcPlatform.PcFrameClock.Ticks;
	}
	public static int StartProgress__m013_1(global::Dpr.UI.GiftWindow self, ref int i, int __value)
	{
		return __value == 0 ? 0 : i + global::PcPlatform.PcFrameClock.Ticks;
	}
	public static int StartProgress__m013_2(global::Dpr.UI.GiftWindow self, ref int i, int __value)
	{
		return __value == 0 ? 0 : i + global::PcPlatform.PcFrameClock.Ticks;
	}
}
}
