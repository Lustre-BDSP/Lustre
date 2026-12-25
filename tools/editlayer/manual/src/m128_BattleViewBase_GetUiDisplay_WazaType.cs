// MANUAL (edit layer, ours - uDPRE Luminescent pack, off by default): BattleViewBase.GetUiDisplay_WazaType - with LumiMode on, a
// move with a known user takes its shown type from Lumi.Moves.WAZADATA_GetType. That is decided before anything else in the
// method, so it is an entry skip; otherwise the original runs.
namespace Dpr.Battle.Logic {
internal static class patch_BattleViewBase_m128
{
	public static bool WazaType__m128(global::Dpr.Battle.Logic.BattleViewBase self, global::Pml.WazaNo waza, global::Dpr.Battle.Logic.BTL_POKEPARAM pAttacker, out byte __result)
	{
		__result = 0;
		if (waza == global::Pml.WazaNo.NULL || !global::Lumi.LumiMode.On || pAttacker == null) return false;
		__result = global::Lumi.Moves.WAZADATA_GetType((int)waza, pAttacker);
		return true;
	}
}
}
