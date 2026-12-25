// MANUAL (edit layer, ours - the player's data folder): the getter AssetManager.buitinAssetsPath uses PcData.StreamingAssets (the
// converted game data the player is pointed at) instead of Unity's streaming assets path. The getter's one read of that path is
// wrapped.
namespace SmartPoint.AssetAssistant {
internal partial class patch_AssetManager : global::SmartPoint.AssetAssistant.AssetManager
{
	public static string BuiltinAssetsPath__m051()
	{
		return global::PcPlatform.PcData.StreamingAssets;
	}
}
}
