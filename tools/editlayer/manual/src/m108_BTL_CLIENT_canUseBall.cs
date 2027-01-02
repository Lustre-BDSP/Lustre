// MANUAL (edit layer, ours - uDPRE 0.5.15 Nuzlocke (rules option; off: BallRefused is false)): BTL_CLIENT.canUseBall - a wild
// ball the Nuzlocke rules refuse fails with their message. An exit hook: the game allows the ball at two places, early for
// battles that are not wild and at the end for wild ones, so an allowed ball in a wild battle has passed all of the game's own
// tests. Then a wild Terastallized Pokemon's crystal (NatDex.TeraWildBattle). The target is asked again with getBallTarget, which only reads the front Pokemon.
namespace Dpr.Battle.Logic {
internal static class patch_BTL_CLIENT_m108
{
	public static bool CanUseBall__m108(global::Dpr.Battle.Logic.BTL_CLIENT self, global::Dpr.Battle.Logic.BTLV_STRPARAM pCantMessage, ushort itemno, byte procPokeIdx, bool __value)
	{
		if (!__value || self.m_mainModule.GetCompetitor(true) != global::Dpr.Battle.Logic.BtlCompetitor.BTL_COMPETITOR_WILD) return __value;
		var target = self.getBallTarget();
		return !global::Nuzlocke.NzBattle.BallRefused(pCantMessage, self.m_mainModule, target) && !global::NatDex.TeraWildBattle.BallRefused(pCantMessage, target);
	}
}
}
