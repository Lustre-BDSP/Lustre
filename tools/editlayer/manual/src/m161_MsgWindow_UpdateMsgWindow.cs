// MANUAL (edit layer, ours - QoL auto-advance): the auto-advance pause starts again on every page that waits for a key. The entry
// hook that does so on MsgWindow.UpdateStateEnterkeywait never runs, because IL2CPP inlined that method into UpdateMsgWindow, its
// only caller; the pause of a later page was cut short by the time an earlier page had waited. So the same reset runs here, right
// before the inlined copy moves on to the "wait for key" state (the second of UpdateMsgWindow's ChangeMsgState calls). With
// auto-advance off pcAutoWait is never read.
namespace Dpr.MsgWindow {
internal partial class patch_MsgWindow : global::Dpr.MsgWindow.MsgWindow
{
	public static void UpdateMsgWindow__m161(global::Dpr.MsgWindow.MsgWindow self)
	{
		self.pcAutoWait = 0f;
	}
}
}
