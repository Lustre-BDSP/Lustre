// MANUAL (edit layer, uDPR - unlocked frame rate, frame clock): SequenceSystem.SkipFrame has Mathe.FrameToSecond inlined, so that
// method's own hook never runs there: with the uncapped frame rate (-1) every battle / contest sequence completed at once. Its
// two reads of Application.targetFrameRate give the logic rate. MaxTime and StepFrame are calls in the generated code and carry
// their own changes. Locked, both rates are the same.
namespace Dpr.Sequence {
internal static class patch_SequenceSystem_m100
{
	public static int SkipFrame__m100_a() { return PcPlatform.PcFrameClock.LogicRate; }
	public static int SkipFrame__m100_b() { return PcPlatform.PcFrameClock.LogicRate; }
}
}
