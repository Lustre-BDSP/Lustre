// MANUAL (edit layer, ours, QoL auto-advance): MsgWindow.UpdateStateKeywait - a page that waits for the decide button also moves
// on once the auto-advance pause (PcAutoAdvance, our added member) has passed. The read of the decide button is wrapped: it also
// answers yes when the pause is due, which is asked only when the button is not pushed.
namespace Dpr.MsgWindow {
internal partial class patch_MsgWindow : global::Dpr.MsgWindow.MsgWindow
{
	public static bool UpdateStateKeywait__m030(global::Dpr.MsgWindow.MsgWindowInput __recv, global::Dpr.MsgWindow.MsgWindow self, float deltaTime)
	{
		return __recv.IsInputDecideButtonPush() || self.PcAutoAdvance(deltaTime);
	}
}
}
