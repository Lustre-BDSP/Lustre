// MANUAL (edit layer, ours): SceneBrowser.Initialize after a first start that prepared the game's data in this same process. The
// boot scene was loaded long before the scene browser listens, so its load event never comes: the browser is told that no first
// scene is open, and the wait for the assets that this event would have begun is begun here. A normal start is unchanged.
// The camera's occlusion culling setting goes: Unity marks it obsolete, and this camera draws nothing.
namespace SmartPoint.AssetAssistant {
internal partial class patch_SceneBrowser : global::SmartPoint.AssetAssistant.SceneBrowser
{
	public static void Resume__m234()
	{
		if (!global::PcPlatform.PcFirstRun.Resumed || !_initialScene.isLoaded) return;
		_initialScene = default;
		Sequencer.Start(WaitForAssetReady());
	}
}
}
