public sealed partial class SkyColorSettings
{
    /// <summary>The sky colours for the current time of day, which is remembered for later weather changes.</summary>
    private global::SkyColorSettings.Property QueryProperty()
    {
        var now = global::GameManager.currentPeriodOfDay;

        var colors = now switch
        {
            global::PeriodOfDay.Night => _night,
            global::PeriodOfDay.Midnight => _midnight,
            global::PeriodOfDay.Morning => _morning,
            global::PeriodOfDay.Daytime => _daytime,
            global::PeriodOfDay.Evening => _evening,
            _ => _daytime,
        };

        _periodOfDay = now;
        return colors;
    }
}
