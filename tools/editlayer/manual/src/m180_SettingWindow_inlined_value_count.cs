// MANUAL (edit layer, ours - PC options rows): UpdateSelectValue has valueCount inlined into a max-value local with several
// definitions. Locked or empty PC rows are refused at entry; for the others their highest value is supplied where the inlined
// getter's paths meet. The generated input / repeat / selection code stays, including Gauge handling. Ordinary rows run the
// original.
// COVERS-INLINED-LOCAL: Dpr.UI.SettingMenuItem::get_valueCount
namespace Dpr.UI {
internal static class patch_SettingWindow_m180
{
    public static bool Locked__m180(global::Dpr.UI.SettingWindow self, out bool result)
    {
        result = false;
        // The original input gate can return before it reads a selection on an inactive/closing page. Keep that fallback.
        if (self._activeItems == null || self._selectIndex < 0 || self._selectIndex >= self._activeItems.Count) return false;
        var item = self._activeItems[self._selectIndex];
        return item != null && item._pcValues != null && (item._pcLocked || item._pcValues.Length == 0);
    }

    public static bool Maximum__m180(global::Dpr.UI.SettingWindow self, out int result)
    {
        result = 0;
        var item = self._activeItems[self._selectIndex];
        if (item._pcValues == null) return false;
        result = item._pcValues.Length - 1;
        return true;
    }
}
}
