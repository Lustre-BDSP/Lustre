// MANUAL (edit layer, ours): AssetManager.LoadAssetBundle - around the bundle file load: PcTest's per-frame bundle count, the mod
// layers (PcMods.Resolve: the path a data mod overrides, else the same path), the atlas sprite index (PcAtlas, Unity 6.7+) and
// bundle_log=1 (PcBundleLog). The LoadFromFile call is wrapped, and OnBundleLoaded / Loaded run right before the bundle is stored
// in the cache record. A file of the prepared game that is missing or damaged is told on a page (PcBrokenGame). The inlined setter of AssetBundleCache.loadedAssets (m049) is covered here too: the LoadAllAssets result
// goes to PcCharacters.Loaded.
namespace SmartPoint.AssetAssistant {
internal partial class patch_AssetManager : global::SmartPoint.AssetAssistant.AssetManager
{
	public static global::UnityEngine.AssetBundle LoadAssetBundle__m050_file(string path, global::SmartPoint.AssetAssistant.AssetBundleRecord record)
	{
		global::PcPlatform.PcTest.BundleLoads++;
		var bundle = global::PcPlatform.PcBundles.Load(global::PcPlatform.PcMods.Resolve(path));
		if (bundle == null) global::PcPlatform.PcBrokenGame.Stops(path);
		global::PcPlatform.PcAtlas.OnBundleLoaded(bundle);
		global::PcPlatform.PcBundleLog.Loaded(record.assetBundleName);
		return bundle;
	}
	public static global::UnityEngine.Object[] LoadAssetBundle__m050_all(global::UnityEngine.AssetBundle __recv, global::SmartPoint.AssetAssistant.AssetBundleRecord record)
	{
		var assets = __recv.LoadAllAssets();
		if (assets != null && record != null) global::PcPlatform.PcCharacters.Loaded(record.assetBundleName, assets);
		return assets;
	}
}
}
