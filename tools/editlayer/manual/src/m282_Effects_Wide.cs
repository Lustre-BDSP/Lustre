// MANUAL (edit layer, ours - screens wider than 16:9): a battle's flat pictures (the start of a battle, moves) fill a wide screen (PcPlatform.PcWideEffects).
namespace Dpr.Battle.View.Objects
{
    internal static class patch_Effects_Wide_m282
    {
        public static void Flat__m282(BtlvEffectInstance self, BattleScreenObject screenObject)
        {
            if (self.IsScreenEffect && self._effect != null && screenObject != null)
                PcPlatform.PcWideEffects.On(self._effect.gameObject, self.GetTranslationVec(), screenObject._cameras);
        }
    }
}
