// MANUAL (edit layer, ours, QoL Luminescent field buttons): FieldManager.UseShotCut - the registered-item shortcut answers
// PcShortcutKeys (our added member: Y with LumiButtons, else the shipped + / -). IL2CPP inlined the button tests as bit tests, so
// the method's reads of GameController.push / on / release (one each) are redirected: each reads as the shipped buttons exactly
// when one of PcShortcutKeys' buttons is in it, else as nothing.
namespace Dpr.Field {
internal static class patch_FieldManager_m034
{
	static int Remap(int buttons) => (buttons & global::FieldManager.PcShortcutKeys) != 0 ? 0xC00 : 0;
	public static int UseShotCutPush__m034() => Remap(global::GameController.push);
	public static int UseShotCutOn__m034() => Remap(global::GameController.on);
	public static int UseShotCutRelease__m034() => Remap(global::GameController.release);
}
}
