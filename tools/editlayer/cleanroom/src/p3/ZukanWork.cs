// Clean-room implementation (pilot 3, batch 3) - written from pilot3/interface + pilot3/specs only.

public static partial class ZukanWork
{
    // Spec: ZukanWork.IsGet
    public static bool IsGet(uint monsno)
    {
        if (global::Lumi.LumiMode.On)
            return global::Lumi.SaveDex.ZukanWork_IsGet1(monsno);

        return GetStatus(monsno) == DPData.GET_STATUS.GET;
    }

    // Spec: ZukanWork.IsSee
    public static bool IsSee(uint monsno)
    {
        if (global::Lumi.LumiMode.On)
            return global::Lumi.SaveDex.ZukanWork_IsSee(monsno);

        return GetStatus(monsno) == DPData.GET_STATUS.SEE;
    }

    // Spec: ZukanWork.IsUwasa
    public static bool IsUwasa(uint monsno)
    {
        if (global::Lumi.LumiMode.On)
            return global::Lumi.SaveDex.ZukanWork_IsUwasa(monsno);

        return GetStatus(monsno) == DPData.GET_STATUS.UWASA;
    }
}
