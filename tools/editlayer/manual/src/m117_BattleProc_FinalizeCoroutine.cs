// MANUAL (edit layer, ours - the trainer-capture cheat (Udpr.Cheats; off / nothing captured: no change)):
// BattleProc.FinalizeCoroutine - waits for TrainerCaptureCheat.Deliver between the captured-Pokemon block and the statement that
// turns the fader on again. Hook kind insert_yield (graft InsertYield), at set_valid #0/1 of the state machine's MoveNext.
// Deliver's first step is taken here: with nothing pending it ends at once without side effects, and the generated MoveNext runs
// on with no extra frame. With something pending the hook yields an enumerator that hands out Deliver's first value and then the
// rest; Unity runs a yielded IEnumerator as a nested coroutine at once, so the first step runs in the same frame, after
// OnPostRegisterZukan and before the fader. k == 0: one yield.
namespace Dpr.Battle.Logic {
internal static class patch_BattleProc_m117
{
	sealed class Primed : global::System.Collections.IEnumerator
	{
		readonly global::System.Collections.IEnumerator inner; bool first = true;
		public Primed(global::System.Collections.IEnumerator e) { inner = e; }
		public object Current => inner.Current;
		public bool MoveNext() { if (first) { first = false; return true; } return inner.MoveNext(); }
		public void Reset() { throw new global::System.NotSupportedException(); }
	}

	public static bool Deliver__m117(int k, out object value)
	{
		value = null;
		if (k != 0) return false;
		var e = global::Udpr.Cheats.TrainerCaptureCheat.Deliver(global::Dpr.Battle.Logic.BattleProc.setupParam);
		if (!e.MoveNext()) return false;
		value = new Primed(e);
		return true;
	}
}
}
