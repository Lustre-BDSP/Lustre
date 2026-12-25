// MANUAL (edit layer, uDPR - unlocked frame rate): FieldPlayerEntity.UpdateIceFloor. On the ice floor the player counts as
// stopped when it moved less than 0.001 in a 30 Hz frame. A rendered frame may be shorter than that, so the threshold is scaled
// with PcFrameClock.Frames (squared, as the game compares squared distances). The condition is anchored on the only store of
// IceFloorStopTime, which runs exactly when the player counts as stopped. The hook works the distance out again from
// worldPosition and beforePosition, which nothing stores in between; at one frame it is the original test bit for bit.
internal static class patch_FieldPlayerEntity_m119
{
	public static bool Stop__m119(global::FieldPlayerEntity self, float deltaTime, bool __cond)
	{
		float frames = global::PcPlatform.PcFrameClock.Frames;
		return (self.worldPosition - self.beforePosition).sqrMagnitude < 0.001f * 0.001f * frames * frames;
	}
}
