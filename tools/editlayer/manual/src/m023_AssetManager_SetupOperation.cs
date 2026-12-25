// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 2338aa1952e28a9cb153e640933b5ce77bda836dd8a38e3ba55ce590375a9bf8
// MANUAL (edit layer, ours): SmartPoint.AssetAssistant.AssetManager.SetupOperation, on its state machine's MoveNext
// (AssetManager.Initialize builds the state machine itself, so a hook on SetupOperation would never run). Three changes, each
// where it attaches:
// - the bundles the data mods in use add (PcModsBundles.AddBundleRecords) go into the default manifest before the preload
//   requests;
// - Shader.WarmupAllShaders (the built-in pipeline's whole-project warm-up) does not run: under URP it crashes in the engine's
//   keyword code. URP compiles a pipeline state on first use, with PcPsoWarmup ahead of it;
// - the default manifest is read from the cache folder through PcMods.Resolve (a game mod's Dpr.bin). The body loads a manifest
//   at four places along the flow: the editor build location, twice from downloaded or imported bytes, and the cache folder. The
//   fourth is wrapped (#3/4).
// The streaming-assets path is not changed here: the body calls get_buitinAssetsPath, which has its own hook (m051).
using UnityEngine;
namespace SmartPoint.AssetAssistant {
internal partial class patch_AssetManager : global::SmartPoint.AssetAssistant.AssetManager
{
	public static void SetupOperation__m023_mods()
	{
		global::PcPlatform.PcModsBundles.AddBundleRecords(_defaultManifest);
	}
	public static AssetBundleDownloadManifest SetupOperation__m023_manifest(string path, bool isAssetDatabase)
	{
		// (in a Lustre data file: the game reads it by path, so from a copy; its folder stays the one it is in)
		string at = global::PcPlatform.PcMods.Resolve(path), file = global::PcConvert.PackFiles.OnDisk(at, "game");
		var loaded = AssetBundleDownloadManifest.Load(file, isAssetDatabase);
		if (file != at && loaded != null) loaded.path = global::System.IO.Path.GetDirectoryName(at).Replace('\\', '/') + "/";
		return loaded;
	}
	public static void SetupOperation__m023_warmup()
	{
		// (the call is dropped: see above)
	}
}
}
