// MANUAL (edit layer, ours): does the player have a Secret Base? The game copies the whole Underground save data and asks the
// base in the copy. The generated code lost that copy and asked an empty record, so the answer was always no: after a load, or a
// change to another part of the Underground, the own base had no entrance, the drill asked as if it were the first one, and the
// others were not told of it. The copy is made here, right before the question (IsHaveSecretBase, OpenCreateHoleSelector,
// UgNetworkManager.Init; the fourth place, UgFieldManager.Start, has a clean-room version that asks right).
namespace Dpr.UnderGround {
internal static class patch_SecretBase_m233
{
	public static bool Missing__m233(ref global::DPData.UgSecretBase copy)
	{
		var record = global::PlayerWork.UgRecord;
		copy = record.myBase;                   // (the lost copy, made after all)
		return copy.isNull;
	}
}
}
