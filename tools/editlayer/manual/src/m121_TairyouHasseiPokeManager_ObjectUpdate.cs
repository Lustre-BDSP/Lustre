// MANUAL (edit layer, uDPR - unlocked frame rate): TairyouHasseiPokeManager.ObjectUpdate - the mass-outbreak Pokemon's pop-in /
// pop-out and turn steps count 30 Hz frames.
// - growing and shrinking: the step of the scale is multiplied by PcFrameClock.Frames. store_value on the two computed stores of
//   Scale (store anchors count along the flow: #0 shrinks, #1 grows, the others set it to 1). The hook runs right before the
//   store, so the old scale is still in place; at one frame the result is the original's bit for bit.
// - turning: a step is taken only on a frame with a tick. The condition is anchored on the store that counts RotCount down, #1 of
//   3 along the flow (the other two belong to the random turn table).
internal static class patch_TairyouHasseiPokeManager_m121
{
	public static float Grow__m121(global::TairyouHasseiPokeManager self, int i, float time, float __value)
	{
		return self._objects[i].Scale + 0.3f * global::PcPlatform.PcFrameClock.Frames;
	}
	public static float Shrink__m121(global::TairyouHasseiPokeManager self, int i, float time, float __value)
	{
		return self._objects[i].Scale - 0.5f * global::PcPlatform.PcFrameClock.Frames;
	}
	public static bool Rot__m121(global::TairyouHasseiPokeManager self, int i, float time, bool __cond)
	{
		return __cond && global::PcPlatform.PcFrameClock.Ticks > 0;
	}
}
