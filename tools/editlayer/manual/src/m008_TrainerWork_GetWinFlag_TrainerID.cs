// MANUAL (edit layer, ours): TrainerWork.GetWinFlag(TrainerID) - IL2CPP inlined the int overload into this wrapper, so the
// Luminescent-mode hook on the int overload never runs for it. With Luminescent mode on, a real trainer id is answered from
// Luminescent's packed trainer bits (Lumi.SaveDex), as the int overload does; TrainerID.NONE and the normal mode run the
// generated body.
internal static partial class patch_TrainerWork
{
	public static bool GetWinFlag__m008(global::Dpr.Trainer.TrainerID id, out bool __result)
	{
		__result = false;
		if (id == global::Dpr.Trainer.TrainerID.NONE || !global::Lumi.LumiMode.On)
			return false;
		__result = global::Lumi.SaveDex.TrainerWork_GetWinFlag((int)id);
		return true;
	}
}
