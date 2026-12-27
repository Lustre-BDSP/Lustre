// MANUAL (edit layer, ours): the options "Moving sun" and "A day lasts" (PcDaylight, PcGameClock).
// - EmissionColorChanger.Update: with the moving sun every lamp and window goes on and off at its own minute. Off: the game's own.
// - SkyColorSettings.OnUpdate: after the game set the sky's colours of the period, the ones between two periods.
// - EnvironmentController.OnUpdate: the clouds' shadows move with the hour; they keep the real one when the game's clock runs faster.
// - KinomiWork.UpdateGrowTime, HoneyWork.UpdateTime: minutes are counted by the real time (the game's time of day comes round again and
//   again); PcGameClock adds the ones its clock is faster.
internal static class patch_DayAndNight_m247
{
	static readonly int Color = global::UnityEngine.Shader.PropertyToID(global::PcPlatform.PcGameText.Lit(12330)), Strength = global::UnityEngine.Shader.PropertyToID(global::PcPlatform.PcGameText.Lit(12331));
	static global::UnityEngine.MaterialPropertyBlock s_block;

	public static bool Lamp__m247(global::EmissionColorChanger self)
	{
		if (!global::PcPlatform.PcDaylight.On) return false;
		if (!self.TryGetComponent(out global::UnityEngine.Renderer renderer)) return true;
		s_block ??= new global::UnityEngine.MaterialPropertyBlock();
		var now = global::PcPlatform.PcDaylight.Lamp(self);
		renderer.GetPropertyBlock(s_block, self._materialIndex);
		s_block.SetColor(Color, now.color);
		s_block.SetFloat(Strength, now.intensity);
		renderer.SetPropertyBlock(s_block, self._materialIndex);
		return true;
	}

	public static void Sky__m247(global::SkyColorSettings self) { global::PcPlatform.PcDaylight.Sky(self); }
	public static float CloudHour__m247() { return global::PcPlatform.PcGameClock.SteadyHour; }
	public static global::System.DateTime RealTime__m247() { return global::PcPlatform.PcTime.Real; }
}
