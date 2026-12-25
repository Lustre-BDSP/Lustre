// MANUAL (edit layer, uDPR + ours - safe area): UgFieldManager.OpenCustomMenu - the Underground menu's position on the 1280x720
// screen goes through PcSafeArea.UiPoint (identity at 720p with no inset), as m124: a wrap of the Vector2 constructor
// (.ctor:Vector2 #0/1 in instruction order; the struct is made in place: the hook returns the value), whose value only feeds that
// position.
namespace Dpr.UnderGround {
internal static class patch_UgFieldManager_m132
{
	public static global::UnityEngine.Vector2 Position__m132(float x, float y)
	{
		return global::PcPlatform.PcSafeArea.UiPoint(new global::UnityEngine.Vector2(x, y));
	}
}
}
