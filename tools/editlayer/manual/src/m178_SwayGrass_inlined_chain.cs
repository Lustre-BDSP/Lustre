// MANUAL (edit layer, ours): BtlResultRensa has GetChainFlg inlined and loses Luminescent's far-patch chain odds. Its one 0..99
// roll is used only by the inlined success test. In Lumi mode GetChainFlg decides, and a surely winning or losing number goes to
// that test. GetChainFlg draws exactly one roll too; the generated chain / reset / count work stays. Normal mode uses the
// original random value.
// COVERS-INLINED-LOCAL: Dpr.Field.SwayGrass::GetChainFlg(Int32,BtlResult)
namespace Dpr.Field {
internal static class patch_SwayGrass_m178
{
    public static int ChainRoll__m178(int maximum, global::Dpr.Battle.Logic.BtlResult result)
    {
        if (!global::Lumi.LumiMode.On) return global::RandomGroupWork.RandomValue(maximum);
        return global::Dpr.Field.SwayGrass.GetChainFlg(global::Dpr.Field.SwayGrass.work_data.rank, result) ? 0 : maximum;
    }
}
}
