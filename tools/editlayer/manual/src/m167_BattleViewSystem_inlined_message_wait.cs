// MANUAL (edit layer, ours): UpdateSequence has WaitWazaMsgCommand's countdown inlined. The same countdown by logic ticks applies
// at its only m_wazaMsgFrame store; the sequence's own checks stay generated. At one tick it is unchanged.
// COVERS-INLINED-LOCAL: Dpr.Battle.View.Systems.BattleViewSystem::WaitWazaMsgCommand()
namespace Dpr.Battle.View.Systems {
internal static class patch_BattleViewSystem_m167
{
	public static int Wait__m167(global::Dpr.Battle.View.Systems.BattleViewSystem self, int value)
	{
		return self.m_wazaMsgFrame - global::PcPlatform.PcFrameClock.Ticks;
	}
}
}
