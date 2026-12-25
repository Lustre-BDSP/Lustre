// MANUAL (edit layer, ours): Dpr.UI.Capsule2DViewController.Initialize - each grid cell's index comes from its world-pixel offset
// from the grid centre and the cell size in UI units (one pixel on the 1280x720 Switch). Above 720p a UI unit is
// PcUiRoot.UnitScale world pixels, and the Switch formula gives indices that are too large by that factor: wrong seal positions
// that end up IN THE BALL CAPSULE SAVE DATA. The method rounds twice, once for the x and once for the y index; ours divides by
// the unit scale before the rounding (the same at 720p). The rounded values are cell centres (near whole numbers), so the order
// of the divisions does not matter.
using UnityEngine;
namespace Dpr.UI {
internal partial class patch_Capsule2DViewController : global::Dpr.UI.Capsule2DViewController
{
	public static int Initialize__m010_0(float __a0, global::Dpr.UI.Capsule2DViewController self)
	{
		return Mathf.RoundToInt(__a0 / global::PcPlatform.PcUiRoot.UnitScale(self));
	}
	public static int Initialize__m010_1(float __a0, global::Dpr.UI.Capsule2DViewController self)
	{
		return Mathf.RoundToInt(__a0 / global::PcPlatform.PcUiRoot.UnitScale(self));
	}
}
}
