// MANUAL (edit layer, platform): FieldManager's constructor - its handler for SwitchNotification.FocusStateChanged (the first of
// its two lambdas). The console build acts only in certain focus modes of the console (UnityEngine.Switch.Notification, which the
// PC player does not have: the generated body cannot even load its types). A PC player has no such modes: on every notification
// the daily-event penalty is checked and the game counts as resumed. An entry skip does that and returns, so the Switch-only
// tests never run.
internal partial class patch_FieldManager : global::FieldManager
{
	public static bool CtorFocusStateChanged__m018()
	{
		global::DailyEventWork.PenaltyCheck();
		IsResume = true;
		return true;
	}
}
