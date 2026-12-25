// MANUAL (edit layer, ours - uDPRE Luminescent pack, option LumiMode): Section_TurnEnd.Execute - the turn counter goes through
// Lumi.BattleSetup.IncBattleCount with Luminescent mode on (it also counts work 449). The IncBattleCount call is wrapped.
namespace Dpr.Battle.Logic {
internal static class patch_Section_TurnEnd_m062
{
	public static void Execute__m062(global::Dpr.Battle.Logic.ServerCommandPutter __recv, global::Dpr.Battle.Logic.BattleCounter.UniqueCounter counter)
	{
		if (global::Lumi.LumiMode.On) global::Lumi.BattleSetup.IncBattleCount(__recv, (byte)counter);
		else __recv.IncBattleCount(counter);
	}
}
}
