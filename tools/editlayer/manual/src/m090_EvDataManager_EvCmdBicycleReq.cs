// MANUAL (edit layer, ours - option "bikemusic" (PcGameOptions; on by default = the shipped cycling theme)):
// EvDataManager.EvCmdBicycleReq - the cycling music event is skipped with the option off. The first of the body's two SetBgmEvent
// calls along the flow is wrapped (the other, the string overload, is the getting-off branch).
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m090
{
	public static void EvCmdBicycleReq__m090(global::FieldManager __recv, uint bgmEvent)
	{
		if (global::PcPlatform.PcGameOptions.Get("bikemusic") != "0") __recv.SetBgmEvent(bgmEvent);
	}
}
}
