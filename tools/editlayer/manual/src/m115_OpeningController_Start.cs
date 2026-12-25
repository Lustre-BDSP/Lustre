// MANUAL (edit layer, ours - the PC start menu (which game, mods, characters) on a first start): OpeningController.Start, before
// OpenSelectLanguage: when PcStartMenu.Show takes over, the coroutine ends there and the menu opens the language choice later. A
// before_call_skip on the state machine at that call makes MoveNext return false. The state is already the "finished" one at that
// point (every resume sets it first), so later MoveNext calls end too.
internal static class patch_OpeningController_m115
{
	public static bool Start__m115(global::OpeningController self, out bool __result)
	{
		__result = false;
		return global::PcPlatform.PcStartMenu.Show(self.OpenSelectLanguage);
	}
}
