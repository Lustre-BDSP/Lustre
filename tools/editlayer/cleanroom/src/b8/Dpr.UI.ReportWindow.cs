// Clean-room implementation of the coroutine Dpr.UI.ReportWindow.OpOpen(UIWindowID), written only from
// the clean-room batch 8 spec and its interface.
// C# iterator method replacing <OpOpen>d__0 (the base call produces the compiler's <>n__0 helper).

namespace Dpr.UI
{
    public partial class ReportWindow
    {
        /// <summary>Base open handling, Setup, open animation; then the save question and the per-frame update hook.</summary>
        public override global::System.Collections.IEnumerator OpOpen(global::UIWindowID prevWindowId)
        {
            base.OnOpen(prevWindowId); // UIWindow.OnOpen, non-virtual base call
            Setup();

            yield return OpPlayOpenWindowAnimation(prevWindowId, null);

            SaveReport();
            global::SmartPoint.AssetAssistant.Sequencer.update += OnUpdate;
        }
    }
}
