// MANUAL (edit layer, uDPR - unlocked frame rate): EvDataManager.EffScaleAnime adds its step to an effect's scale, or takes it
// away, once a frame; the step is meant for a 30 Hz frame. The scale it starts from is moved by the difference between this
// frame's length (PcFrameClock.Frames) and one such frame, so that both together make the right step; at 30 frames a second
// nothing changes. Only x counts: the method writes it to all three axes.
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m242
{
	public static global::UnityEngine.Vector3 Start__m242(global::UnityEngine.Transform effect, global::Dpr.EvScript.EvDataManager self,
		ref int index, ref float spd)
	{
		var scale = effect.localScale;
		float grow = self._scriptScaleVectol[index] ? spd : -spd;
		scale.x += grow * (global::PcPlatform.PcFrameClock.Frames - 1f);
		return scale;
	}
}
}
