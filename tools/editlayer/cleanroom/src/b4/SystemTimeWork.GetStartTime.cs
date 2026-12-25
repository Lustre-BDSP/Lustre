// Clean-room implementation of SystemTimeWork.GetStartTime(), written only from
// the clean-room batch 4 spec and its interface.

public static partial class SystemTimeWork
{
    /// <summary>The StartTime field of one read of PlayerWork.SystemData (a GMTIME by value, not the SYSTEMDATA).</summary>
    public static global::DPData.GMTIME GetStartTime()
    {
        return PlayerWork.SystemData.StartTime;
    }
}
