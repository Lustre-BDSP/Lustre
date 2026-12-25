// MANUAL (edit layer, ours - uDPRE Luminescent pack, option LumiMode): FieldPlayerEntity.CheckSwim - with Luminescent mode on,
// Surf needs Luminescent's badge flags (Lumi.EvCmd.CheckSurfFlags: its gym order) instead of the 5th badge. The badge read is
// wrapped.
internal static class patch_FieldPlayerEntity_m077
{
	public static bool CheckSwim__m077(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX index)
	{
		return global::Lumi.LumiMode.On ? global::Lumi.EvCmd.CheckSurfFlags(0x80) : global::FlagWork.GetSysFlag(index);
	}
}
