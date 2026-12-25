// MANUAL (edit layer, uDPR - unlocked frame rate: the Poffin stirring takes one 30 Hz step per logic tick): PofinGameCalc.CalcRot
// - the game takes the larger of the two sticks' turns as the step and remembers that stick's angle. On a rendered frame without
// a tick there must be no step and nothing to remember. store_value on all four stores (deltaAccel twice, prevAngleR and
// prevAngleL once each; one hook per place): without a tick deltaAccel becomes 0 and the angles keep the field's own value; with
// a tick every value passes unchanged.
internal static class patch_PofinGameCalc_m134
{
	public static float AccelR__m134(global::PofinGameCalc self, float angleR, float angleL, float deltaTime, float __value)
	{
		return global::PcPlatform.PcFrameClock.Ticks == 0 ? 0.0f : __value;
	}
	public static float AccelL__m134(global::PofinGameCalc self, float angleR, float angleL, float deltaTime, float __value)
	{
		return global::PcPlatform.PcFrameClock.Ticks == 0 ? 0.0f : __value;
	}
	public static float PrevR__m134(global::PofinGameCalc self, float angleR, float angleL, float deltaTime, float __value)
	{
		return global::PcPlatform.PcFrameClock.Ticks == 0 ? self.prevAngleR : __value;
	}
	public static float PrevL__m134(global::PofinGameCalc self, float angleR, float angleL, float deltaTime, float __value)
	{
		return global::PcPlatform.PcFrameClock.Ticks == 0 ? self.prevAngleL : __value;
	}
}
