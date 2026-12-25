// MANUAL (edit layer, uDPR - unlocked frame rate, frame clock): the sequence editor's conversions from frames to seconds use the
// logic rate instead of Application.targetFrameRate (unlocked, that is the render rate and would play every battle / contest
// sequence command too fast): CommandParam.StartTime and EndTime. Each getter's one read of the frame rate is wrapped; IL2CPP
// inlined neither into its callers. Locked, both rates are the same. SequenceSystem.MaxTime has a clean-room body with the logic
// rate in it.
internal static class patch_SequenceTime_m069
{
	public static int StartTime__m069() { return PcPlatform.PcFrameClock.LogicRate; }
	public static int EndTime__m069() { return PcPlatform.PcFrameClock.LogicRate; }
}
