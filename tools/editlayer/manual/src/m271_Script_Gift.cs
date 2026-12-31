// MANUAL (edit layer, National Dex): the script command that gives an item asks Mega.GimmickBag first: the stones and orbs it has put
// into the Bag are one each, and Luminescent's Steven gave the two Primal orbs a second time.
namespace Dpr.EvScript {
internal partial class patch_EvDataManager : global::Dpr.EvScript.EvDataManager
{
	public static int Gift__m271(int item, int count) => global::Mega.GimmickBag.Gift(item, count);
}
}
