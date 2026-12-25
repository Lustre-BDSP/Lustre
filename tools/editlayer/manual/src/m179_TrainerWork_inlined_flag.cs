// MANUAL (edit layer, ours - Luminescent packed trainer bits): RematchTrainerID has GetWinFlag's read of the vanilla array
// inlined. The trainer it asks about in the loop differs from the caller's id, so it is taken from the index of the
// TR_BATTLE_DATA read. In Lumi mode the patched GetWinFlag is asked and only that test is skipped, which also passes the vanilla
// array's length check for Lumi's extended trainer ids. Normal mode keeps the generated path.
// COVERS-INLINED-LOCAL: TrainerWork::GetWinFlag(TrainerID)
internal static class patch_TrainerWork_m179
{
    public static bool Flag__m179(int candidate, out bool result)
    {
        result = false;
        if (!global::Lumi.LumiMode.On) return false;
        result = global::TrainerWork.GetWinFlag((global::Dpr.Trainer.TrainerID)candidate);
        return true;
    }
}
