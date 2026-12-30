// MANUAL (edit layer, ours): Dpr.UI.BoxItem.Select - where a Box slot's Pokémon icon stands. The icon's offset in its slot and the
// lift of the selected one are in UI units, the slot's position in world pixels; above 720p a UI unit is PcUiRoot.UnitScale world
// pixels, so ours scales the offset and the lift (the same at 720p). The ported hook scaled the sum of position and offset: at
// 1080p every icon stood half its distance from the screen's left edge too far right (issue 4). The hook takes the place of the
// position's Vector3 constructor, the only one in the body; its x is the slot's x + the offset.
using UnityEngine;
namespace Dpr.UI {
internal partial class patch_BoxItem : global::Dpr.UI.BoxItem
{
	public static Vector3 Select__m250(float __a0, float __a1, float __a2, global::Dpr.UI.BoxItem self, bool isSelect)
	{
		float unit = global::PcPlatform.PcUiRoot.UnitScale(self);
		Vector3 slot = self.transform.position;
		return new Vector3(slot.x + (__a0 - slot.x) * unit, slot.y + (isSelect ? _selectIconOffset.y * unit : 0f), __a2);
	}
}
}
