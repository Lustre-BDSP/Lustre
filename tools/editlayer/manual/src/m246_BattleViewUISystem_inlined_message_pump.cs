// MANUAL (edit layer, ours): the battle message pump. IL2CPP inlined the iterator method MessageWindowCoroutine into SetMessageQueue, so
// that starts the generated state machine and never reaches our MessageWindowCoroutine (auto-advance text, the time a message stays
// up counted in 30 Hz ticks). The coroutine start is wrapped: it starts what MessageWindowCoroutine returns.
namespace Dpr.Battle.View.Systems {
internal static class patch_BattleViewUISystem_m246
{
	public static global::UnityEngine.Coroutine Start__m246(global::UnityEngine.MonoBehaviour __recv, global::System.Collections.IEnumerator __inlined,
		global::Dpr.Battle.View.Systems.BattleViewUISystem self)
	{
		return __recv.StartCoroutine(self.MessageWindowCoroutine());
	}
}
}
