// MANUAL (edit layer): FieldConnector.SwitchingOperation - the generated test for a stored position reads a value that is never
// set, so a warp inside the loaded area would ignore the position. The test asks PlayerWork.
internal static class patch_FieldConnector_m236
{
	public static bool Stored__m236(global::FieldConnector self, global::SceneID target, bool __cond)
	{
		return global::PlayerWork.transitionLocation.HasValue;
	}
}
