// MANUAL (edit layer, ours): JudgeCapture has isMustCapureSuccess inlined and so loses GuaranteedCatch's early success. Its own
// test of the "certain catch" flag reaches the same success path before the inlined code, so that single read is redirected. With
// the cheat off the stored value is returned unchanged, and the caller's JudgeParam is never written.
// COVERS-INLINED-LOCAL: Dpr.Battle.Logic.Capture::isMustCapureSuccess(MainModule,UInt16)
namespace Dpr.Battle.Logic {
internal static class patch_Capture_m165
{
	public static bool MustSuccess__m165(global::Dpr.Battle.Logic.Capture.JudgeParam param)
	{
		return param.isMustSuccess || global::Udpr.Cheats.CheatService.GuaranteedCatch;
	}
}
}
