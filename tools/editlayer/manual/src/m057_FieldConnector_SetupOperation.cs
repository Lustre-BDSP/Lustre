// MANUAL (edit layer, ours - full-size character models, PcFurniture: nothing unless such models are in use):
// FieldConnector.SetupOperation (state machine) - right after the background is instantiated, PcFurniture.Loaded fixes furniture
// and doorway heights. The background's Instantiate call with a parent is wrapped (the method's other Instantiate is the generic
// one).
internal partial class patch_FieldConnector : global::FieldConnector
{
	public static global::UnityEngine.Object SetupOperation__m057(global::UnityEngine.Object original, global::UnityEngine.Transform parent, global::FieldConnector self)
	{
		var bg = global::UnityEngine.Object.Instantiate(original, parent);
		global::PcPlatform.PcFurniture.Loaded(bg as global::UnityEngine.GameObject, self.bgRequestOperatioin.assetBundleRequest.uri);
		return bg;
	}
}
