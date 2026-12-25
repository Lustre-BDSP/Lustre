// MANUAL (edit layer, ours, QoL Luminescent field buttons): FieldManager.ControlPoketch - with LumiButtons the Pokétch comes up
// on + instead of R. IL2CPP inlined the test of R as a bit test, so there is no call to hook: the method's only read of
// GameController.push is redirected. With LumiButtons it reads as R pushed exactly when + is pushed, else as it is.
namespace Dpr.Field {
internal static class patch_FieldManager_m033
{
	public static int ControlPoketchPush__m033()
	{
		if (!PcPlatform.PcQolOptions.LumiButtons)
			return global::GameController.push;
		return global::FieldInput.Push(global::GameController.ButtonMask.Plus) ? 0x80 : 0;
	}
}
}
