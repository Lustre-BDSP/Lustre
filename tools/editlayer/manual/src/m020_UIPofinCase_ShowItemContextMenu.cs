// MANUAL (edit layer, ours): Dpr.UI.UIPofinCase.ShowItemContextMenu - the context menu opens at the current item button's right
// edge. Half the button's width is in UI units, its position in world pixels; above 720p a UI unit is PcUiRoot.UnitScale world
// pixels, so ours scales the half width (the same at 720p). The hook takes the place of the position's Vector3 constructor, the
// only one in the body. The button's rect transform comes from its own GetRectTransform, a getter without side effects that the
// generated body inlined.
using UnityEngine;
namespace Dpr.UI {
internal partial class patch_UIPofinCase : global::Dpr.UI.UIPofinCase
{
	public static Vector3 ShowItemContextMenu__m020(float __a0, float __a1, global::Dpr.UI.UIPofinCase self)
	{
		RectTransform rectTransform = self.currentItemButton.GetRectTransform();
		return new Vector3(rectTransform.position.x + rectTransform.sizeDelta.x * 0.5f * global::PcPlatform.PcUiRoot.UnitScale(rectTransform), __a1);
	}
}
}
