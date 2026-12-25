// MANUAL (edit layer, uDPR): Dpr.UI.UIShopUg.SelectItem - uDPR's only change makes the three integer divisions safe (PcIntDiv:
// the console's results for a divisor of 0 or -1). The generated body already guards them, as it comes from the native code
// (graft's check_divs proves it), so there is no hook here.
namespace Dpr.UI {
internal partial class patch_UIShopUg : global::Dpr.UI.UIShopUg
{
	// SelectItem: integer divisions -> PcIntDiv (graft check_divs) - nothing to patch
}
}
