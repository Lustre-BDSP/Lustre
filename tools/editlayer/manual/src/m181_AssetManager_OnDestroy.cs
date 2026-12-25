// MANUAL (edit layer, quit path): AssetManager.OnDestroy (from Sequencer.OnDestroy) first reads StartupSettings.permanentObjects.
// In the finished player StartupSettings comes from resources.bundle (PcResources), and Unity has destroyed it by quit time, so
// the getter returns null: a NullReferenceException at every quit. Skipped while the player is quitting and the settings are
// gone: nothing needs releasing when the process ends. A development player's settings (in resources.assets) survive, so it runs
// the method as the game does.
namespace SmartPoint.AssetAssistant {
internal partial class patch_AssetManager : global::SmartPoint.AssetAssistant.AssetManager
{
	public static bool OnDestroy__m181()
	{
		return global::PcPlatform.PcExitGuard.Quitting && StartupSettings.permanentObjects == null;
	}
}
}
