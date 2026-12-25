// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 1c34d56dac303bf27b8acba5e44760ed4c26d7bccffbc9aaedab12b3535375f0
// MANUAL (edit layer, ours - uDPRE 0.5.15 Nuzlocke, option Nuzlocke rules): EvDataManager.WarpListCheck - a door the Nuzlocke
// rules lock ends the check with "no" after the door passed every geometric test and before the player is moved into it. The hook
// keeps the door the last WarpSegmentHitCheck call was made for (the hit test is the last call before the move, so that is the
// current door) and skips the statement that moves the player (SetEventCorrectionMove) when that door's warp is locked. Rules
// off: DoorLocked is false.
namespace Dpr.EvScript {
internal partial class patch_EvDataManager : global::Dpr.EvScript.EvDataManager
{
	static global::FieldEventDoorEntity s_m044Door;
	public static bool WarpListCheck__m044_hit(global::Dpr.EvScript.EvDataManager __recv, global::FieldEventDoorEntity entity, out global::UnityEngine.Vector3 resultPosition, out float subtendedAngle, out float lineDistance, float radius)
	{
		s_m044Door = entity;
		return __recv.WarpSegmentHitCheck(entity, out resultPosition, out subtendedAngle, out lineDistance, radius);
	}
	public static bool WarpListCheck__m044_locked(global::Dpr.EvScript.EvDataManager self, out bool __result)
	{
		__result = false;
		var entity = s_m044Door;
		if (entity == null) return false;
		var warpRow = entity.EventParams.WorkValue;            // the door's row in the warp table
		return warpRow >= 0 && global::Nuzlocke.NzField.DoorLocked(self._warpData.Data[warpRow].WarpZone);
	}
}
}
