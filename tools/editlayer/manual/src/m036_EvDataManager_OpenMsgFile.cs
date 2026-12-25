// MANUAL (edit layer, ours, QoL auto-advance): EvDataManager.OpenMsgFile - the last page of an event message that waits for A or
// B also moves on once the auto-advance pause has passed. The state machine has no field for our wait, so it is kept here: the
// loop asks every frame, and a frame without the question (the coroutine stopped, another message) starts a new wait. One
// OpenMsgFile runs at a time (_msgWindowCoroutine). The loop's PushAB read (#0/1 on the state machine) is wrapped and also
// answers yes when the pause is due.
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m036
{
	static float wait;
	static int lastFrame = -2;
	public static bool OpenMsgFilePushAB__m036()
	{
		int frame = UnityEngine.Time.frameCount;
		if (frame - lastFrame > 1) wait = 0f;
		lastFrame = frame;
		return global::FieldInput.PushAB() || PcPlatform.PcQolOptions.AutoAdvanceDue(ref wait);
	}
}
}
