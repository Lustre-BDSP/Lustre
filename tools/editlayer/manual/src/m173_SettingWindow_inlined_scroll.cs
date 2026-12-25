// MANUAL (edit layer, ours - short PC options pages): IL2CPP folded SetupScrollPosition into UpdateSelect. Its ratio is undefined
// when every row fits, and the guard on SetupScrollPosition itself never runs for this inlined copy. At the same ScrollRect
// write, a short page resets the scroll index and writes the top position; longer pages keep the generated value. OnUpdate
// reaches this copy through UpdateSelect, so it needs no second hook.
namespace Dpr.UI {
internal static class patch_SettingWindow_m173
{
	public static void Scroll__m173(global::UnityEngine.UI.ScrollRect scroll, float value, global::Dpr.UI.SettingWindow self)
	{
		if (self._activeItems.Count <= self._viewMenuItemNum)
		{
			self._scrollIndex = 0;
			value = 1f;
		}
		scroll.verticalNormalizedPosition = value;
	}
}
}
