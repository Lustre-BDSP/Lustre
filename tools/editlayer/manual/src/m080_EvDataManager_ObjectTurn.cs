// MANUAL (edit layer): EvDataManager.ObjectTurn (a script turn)
// - uDPR, unlocked frame rate (frame clock): the per-frame turn step is scaled to the shipped frames this rendered frame covers,
//   so the turn is equally fast at any render rate. The one Lerp call is wrapped; at one frame it is the original.
// - ours, Dechibified models (a model with only a run): a turn that would play the walk plays the idle when the walk is the run
//   (Pc_WalkIsRun, our added member: false for the shipped models). The walk is the second of the method's three Play calls along
//   the flow (the others play GetIdleAnimation); its animation arrives as an argument, myEntity as the method's parameter.
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m080
{
	public static global::UnityEngine.Quaternion ObjectTurn__m080_lerp(global::UnityEngine.Quaternion a, global::UnityEngine.Quaternion b, float rate)
	{
		return global::UnityEngine.Quaternion.Lerp(a, b, 1f - global::UnityEngine.Mathf.Pow(1f - rate, PcPlatform.PcFrameClock.Frames));
	}
	public static void ObjectTurn__m080_walk(global::AnimationPlayer __recv, int animation, float blend, float start, global::FieldObjectEntity myEntity)
	{
		var pcChar = myEntity as global::FieldCharacterEntity;
		if (pcChar != null && pcChar.Pc_WalkIsRun(animation)) animation = global::FieldObjectEntity.GetIdleAnimation(myEntity);
		__recv.Play(animation, blend, start);
	}
}
}
