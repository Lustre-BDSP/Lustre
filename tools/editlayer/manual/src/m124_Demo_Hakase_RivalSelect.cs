// MANUAL (edit layer, ours - safe area): Demo_Hakase.RivalSelect (iterator) - the rival-name menu's position on the 1280x720
// screen goes through PcSafeArea.UiPoint (identity at 720p with no safe-area inset). A wrap of the state machine's one Vector2
// constructor, whose value only feeds that position (the struct is made in place: the hook returns the value).
namespace Dpr.Demo {
internal static class patch_Demo_Hakase_m124
{
	public static global::UnityEngine.Vector2 Position__m124(float x, float y)
	{
		return global::PcPlatform.PcSafeArea.UiPoint(new global::UnityEngine.Vector2(x, y));
	}
}
}
