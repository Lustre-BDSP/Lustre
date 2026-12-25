// MANUAL (edit layer, uDPR + ours - safe area): UgFatherHealing.ShowPcContextMenu - the PC menu's position on the 1280x720 screen
// goes through PcSafeArea.UiPoint (identity at 720p with no inset), as m124: a wrap of the Vector2 constructor (.ctor:Vector2
// #0/2 in instruction order; the struct is made in place: the hook returns the value), whose value only feeds that position.
namespace Dpr.UnderGround.UgFather {
internal static class patch_UgFatherHealing_m131
{
	public static global::UnityEngine.Vector2 Position__m131(float x, float y)
	{
		return global::PcPlatform.PcSafeArea.UiPoint(new global::UnityEngine.Vector2(x, y));
	}
}
}
