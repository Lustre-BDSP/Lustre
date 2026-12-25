// MANUAL (edit layer, ours - the PC start menu reuses this window (PcPlatform.PcStartMenu; our added members in
// patch_BackUpReport)): BackUpReport.OnUpdate - while the window is the start menu (_pcMenu) only the base window's update runs,
// and only when a refresh is asked for. An entry skip in the window's own patch class (graft retargets the non-virtual base call
// to ReportWindowBase.OnUpdate). The backup screen never sets _pcMenu: the original runs.
namespace Dpr.UI {
internal partial class patch_BackUpReport : global::Dpr.UI.BackUpReport
{
	public bool OnUpdate__m138(float deltaTime)
	{
		if (!_pcMenu) return false;
		if (_pcRefresh) base.OnUpdate(deltaTime);
		return true;
	}
}
}
