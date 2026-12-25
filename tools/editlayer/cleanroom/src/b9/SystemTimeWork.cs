public static partial class SystemTimeWork
{
    /// <summary>Stamps the save's start time (first time or when reset), writes SystemData back, then stamps the daily-event time.</summary>
    public static void SetStartTime(bool reset = false)
    {
        global::DPData.SYSTEMDATA data = global::PlayerWork.SystemData;
        if (data.StartTime.saveCount == 0 || reset)
        {
            SetTime(ref data.StartTime);
        }

        // Must be written back before SetDailyEventLastTime, which reads SystemData afresh.
        global::PlayerWork.SystemData = data;
        SetDailyEventLastTime();
    }

    /// <summary>Ends the clock penalty: the daily events must not count as done later than the penalty began.</summary>
    public static void PenaltyOff_DailyEventLastTime()
    {
        // The write counter of a stored time stops here.
        const uint saveCountLimit = 999999999;

        var systemData = global::PlayerWork.SystemData;
        long penaltyStart = systemData.PenaltyTime.timestmp;

        if (systemData.DailyEventLastTime.timestmp <= penaltyStart)
        {
            return;
        }

        systemData.DailyEventLastTime.timestmp = penaltyStart;
        if (systemData.DailyEventLastTime.saveCount < saveCountLimit)
        {
            systemData.DailyEventLastTime.saveCount++;
        }

        global::PlayerWork.SystemData = systemData;
    }
}
