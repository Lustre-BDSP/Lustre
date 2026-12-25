// MANUAL (edit layer, ours - the Character Replacement App's renamed bundles, PcCharacters: nothing unless a character mod is in
// use): the setter of AssetBundleCache.loadedAssets - once a bundle's assets are set, the model root of a redirected character
// slot takes the slot's name. An exit hook on the setter catches the callers that call it (the clean-room
// AssetManager.ProcessRequestItem); IL2CPP inlined it into AssetManager.LoadAssetBundle, whose copy m050 carries.
namespace SmartPoint.AssetAssistant {
internal partial class patch_AssetBundleCache : global::SmartPoint.AssetAssistant.AssetBundleCache
{
	public static void SetLoadedAssets__m049(global::SmartPoint.AssetAssistant.AssetBundleCache self, global::UnityEngine.Object[] value)
	{
		var record = self.record;
		if (value != null && record != null) global::PcPlatform.PcCharacters.Loaded(record.assetBundleName, value);
	}
}
}
