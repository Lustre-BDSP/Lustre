// MANUAL (edit layer, ours - Nuzlocke): EvDataManager.WarpHit - a door the Nuzlocke rules keep shut does not open. Asked last,
// where the game would note the door as the running warp: by then the player really walks into an open door.
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m235
{
	public static bool Locked__m235(global::Dpr.EvScript.EvDataManager self, global::FieldEventDoorEntity eventEntity, out bool result)
	{
		result = false;
		int warp = eventEntity.EventParams.WorkValue;
		return warp >= 0 && global::Nuzlocke.NzField.DoorLocked(self._warpData.Data[warp].WarpZone);
	}
}
}
