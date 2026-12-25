// MANUAL (edit layer, ours, QoL auto-advance): UIMsgWindowController.OnUpdate - a finished menu message moves on by itself after
// the auto-advance pause (pcAutoWait, our added field). The game's two button tests lead into the same steps by two branches, so
// there is no single condition to hook. The read of the message state, made once before those tests, does our part: it clears the
// wait while the message is not finished; when it is finished, no button is pushed and the pause is due, it opens the next
// message or closes the window itself. With a button pushed the game's own steps run, and the wait is cleared before
// NextOpenMsgWindow.
namespace Dpr.UI {
internal partial class patch_UIMsgWindowController : global::Dpr.UI.UIMsgWindowController
{
	public static global::Dpr.MsgWindow.MsgWindowDataModel.MsgWindowState OnUpdate__m032_state(global::Dpr.MsgWindow.MsgWindow __recv, global::Dpr.UI.UIMsgWindowController self)
	{
		var state = __recv.MsgState;
		if (state != global::Dpr.MsgWindow.MsgWindowDataModel.MsgWindowState.FinishedShowMessage)
			self.pcAutoWait = 0f;
		else if ((global::GameController.push & global::Dpr.UI.UIManager.ButtonA) == 0 && (global::GameController.push & global::Dpr.UI.UIManager.ButtonB) == 0
			&& PcPlatform.PcQolOptions.AutoAdvanceDue(ref self.pcAutoWait))
		{
			self.pcAutoWait = 0f;
			if (!self.NextOpenMsgWindow())
				self.CloseMsgWindow();
		}
		return state;
	}
	public void OnUpdate__m032_reset(float deltaTime)
	{
		pcAutoWait = 0f;
	}
}
}
