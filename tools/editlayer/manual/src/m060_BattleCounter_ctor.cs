// MANUAL (edit layer, ours - uDPRE Luminescent pack, option LumiMode): BattleCounter's constructor - with Luminescent mode on,
// Lumi.BattleSetup.bc_init runs instead of Initialize (it also resets work 449, the turn count). The Initialize call, the
// constructor's only step, is wrapped; the field initialisers before it run either way.
namespace Dpr.Battle.Logic {
internal static class patch_BattleCounter_m060
{
	public static void Ctor__m060(global::Dpr.Battle.Logic.BattleCounter __recv, global::Dpr.Battle.Logic.MainModule mainModule)
	{
		if (global::Lumi.LumiMode.On) global::Lumi.BattleSetup.bc_init(__recv, null);
		else __recv.Initialize(mainModule);
	}
}
}
