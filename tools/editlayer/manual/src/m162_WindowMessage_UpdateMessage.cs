// MANUAL (edit layer, ours - QoL Instant text): MsgWindow.SetMsgWindowParam and ChangeMsgSpeed store the time per character, 0
// with the Instant text option for a message at the player's own speed (PcFontTime, our added member). IL2CPP inlined both into
// 35 callers, whose copies store the original's time, so instant text never applied to those windows. Instead of hooks on all of
// them, the one place the stored time is READ gives 0 when the window that owns this WindowMessage would store 0 now: the load of
// playLineMsgTime in WindowMessage.UpdateTextView and its inlined copy in UpdateMessage. Otherwise the stored value, unchanged
// (option off = the original). A WindowMessage outside a MsgWindow (none known) keeps its stored time.
// COVERS-INLINED: Dpr.MsgWindow.MsgWindow::SetMsgWindowParam()
// COVERS-INLINED: Dpr.MsgWindow.MsgWindow::ChangeMsgSpeed(MSGSPEED)
namespace Dpr.MsgWindow {
internal static class patch_WindowMessage_m162
{
	sealed class Owner { public global::Dpr.MsgWindow.MsgWindow window; }
	static readonly System.Runtime.CompilerServices.ConditionalWeakTable<global::Dpr.MsgWindow.WindowMessage, Owner> owners =
		new System.Runtime.CompilerServices.ConditionalWeakTable<global::Dpr.MsgWindow.WindowMessage, Owner>();

	public static float PlayLineMsgTime__m162(global::Dpr.MsgWindow.WindowMessage self)
	{
		float t = self.playLineMsgTime;
#if !SWITCH
		if (t > 0f && global::PcPlatform.PcQolOptions.InstantText)
		{
			// MsgWindow.Initialize finds its WindowMessage among its children (FindDeep WindowMessage)
			var o = owners.GetValue(self, w => new Owner { window = w.GetComponentInParent<global::Dpr.MsgWindow.MsgWindow>(true) });
			if (o.window != null && o.window.PcFontTime() == 0f)
				return 0f;
		}
#endif
		return t;
	}
}
}
