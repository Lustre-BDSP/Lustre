// MANUAL (edit layer, ours, QoL Running "Always"): FieldPlayerEntity.UpdateInputOperation - on foot with AlwaysRun the player
// runs without B, and holding B walks. Two wraps:
// - the result of DashJudgment: on foot with AlwaysRun it holds only while B is not held. This covers the stick, for which the
//   game keeps the result;
// - the B read of the d-pad case, which the game makes only on foot and without the stick: with AlwaysRun it is reversed.
// OnB and IsFormBicycle are plain reads, so the extra calls change nothing.
namespace Dpr.Field {
internal static class patch_FieldPlayerEntity_m035
{
	public static bool DashJudgment__m035(global::FieldPlayerEntity __recv, double __a0)
	{
		bool dash = __recv.DashJudgment(__a0);
		if (!global::PlayerWork.IsFormBicycle() && PcPlatform.PcQolOptions.AlwaysRun)
			return !global::FieldInput.OnB() && dash;
		return dash;
	}
	public static bool OnB__m035()
	{
		bool b = global::FieldInput.OnB();
		return PcPlatform.PcQolOptions.AlwaysRun ? !b : b;
	}
}
}
