// MANUAL (edit layer, ours - uDPRE Luminescent pack, option LumiMode): EvDataManager.UpdateEvdata - with Luminescent mode on,
// every script command goes through Lumi.EvCmd.RunEvCmdExtended (Luminescent's extra commands, the rest back to RunEvCmd). The
// one RunEvCmd call is wrapped; the command arrives as its argument. Off: the original call.
namespace Dpr.EvScript {
internal partial class patch_EvDataManager : global::Dpr.EvScript.EvDataManager
{
	public static bool UpdateEvdata__m043(global::Dpr.EvScript.EvDataManager __recv, int cmd)
	{
		return global::Lumi.LumiMode.On ? global::Lumi.EvCmd.RunEvCmdExtended(__recv, (global::Dpr.EvScript.EvCmdID.NAME)cmd) : __recv.RunEvCmd(cmd);
	}
}
}
