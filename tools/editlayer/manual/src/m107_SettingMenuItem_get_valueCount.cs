// MANUAL (edit layer, ours - the PC rows of the Options window (display / resolution / frame rate) carry their own value list; a
// locked row takes no change): SettingMenuItem.valueCount - an entry skip answers for a row with PC values: their number, or 0
// when it is locked. This reaches direct calls of the getter only; the copy inlined into SettingWindow.UpdateSelectValue is
// handled by m180.
namespace Dpr.UI {
internal static class patch_SettingMenuItem_m107
{
	public static bool ValueCount__m107(global::Dpr.UI.SettingMenuItem self, out int __result)
	{
		__result = 0;
		if (self._pcValues == null) return false;
		__result = self._pcLocked ? 0 : self._pcValues.Length;
		return true;
	}
}
}
