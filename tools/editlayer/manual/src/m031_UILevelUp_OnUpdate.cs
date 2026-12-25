// MANUAL (edit layer, ours, QoL auto-advance): UILevelUp.OnUpdate - the stats panel and the end of the screen move on by
// themselves after the auto-advance pause (pcAutoWait, our added field).
// - stats panel: the read of the second button (IsPushButton #3/6) also answers yes when the pause is due; the wait is cleared
//   right before the panel's Next, whichever button got there.
// - end of the screen: the read of the second button (IsPushButton #5/6) answers the same way.
// IsPushButton #2 and #3 lead to LevelUpStatusPanel.Next, #4 and #5 to the end of the screen.
namespace Dpr.UI {
internal partial class patch_UILevelUp : global::Dpr.UI.UILevelUp
{
	public static bool OnUpdate__m031_panel(global::Dpr.UI.UIWindow __recv, int __a0, bool __a1, global::Dpr.UI.UILevelUp self)
	{
		return __recv.IsPushButton(__a0, __a1) || PcPlatform.PcQolOptions.AutoAdvanceDue(ref self.pcAutoWait);
	}
	public static bool OnUpdate__m031_exit(global::Dpr.UI.UIWindow __recv, int __a0, bool __a1, global::Dpr.UI.UILevelUp self)
	{
		return __recv.IsPushButton(__a0, __a1) || PcPlatform.PcQolOptions.AutoAdvanceDue(ref self.pcAutoWait);
	}
	public void OnUpdate__m031_reset(float deltaTime)
	{
		pcAutoWait = 0f;
	}
}
}
