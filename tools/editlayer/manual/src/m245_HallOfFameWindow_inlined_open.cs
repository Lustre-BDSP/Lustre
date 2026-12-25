// MANUAL (edit layer, ours): the Hall of Fame on a PC. IL2CPP inlined the iterator method OpOpen into Open, so Open makes the generated
// state machine itself, which the generator could not recover (it throws), and never reaches our OpOpen. The coroutine start in Open
// is wrapped: it starts what OpOpen returns. The state machine Open made is dropped unstarted.
namespace Dpr.UI {
internal static class patch_HallOfFameWindow_m245
{
	public static global::UnityEngine.Coroutine Start__m245(global::System.Collections.IEnumerator __inlined, global::Dpr.UI.HallOfFameWindow self,
		global::Dpr.UI.HallOfFameWindow.Param param, global::UIWindowID prevWindowId)
	{
		return global::SmartPoint.AssetAssistant.Sequencer.Start(self.OpOpen(param, prevWindowId));
	}
}
}
