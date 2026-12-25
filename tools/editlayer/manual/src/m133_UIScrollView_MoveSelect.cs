// MANUAL (edit layer, uDPR + ours): UIScrollView.MoveSelect.
// 1. uDPR: the division by the grid's item count takes the Switch's result for a zero divisor. The generated body's one division
//    is already guarded (graft's check_divs refuses the build otherwise), so nothing is inserted.
// 2. ours (uDPRE's PcLayoutContentNow, as in Scroll): the content is laid out at once after the selection moved. An exit hook
//    that acts when the method answers yes; it answers no only when the selector did not move.
namespace Dpr.UI {
internal partial class patch_UIScrollView : global::Dpr.UI.UIScrollView
{
	public bool MoveSelect__m133(int value, bool __value)
	{
		if (__value) PcLayoutContentNow();
		return __value;
	}
}
}
