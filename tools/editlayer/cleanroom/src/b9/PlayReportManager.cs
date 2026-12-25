// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of PlayReportManager.SaveReportLog_Statue(uint[], uint), written only from
// the clean-room batch 9 spec and its interface.

public partial class PlayReportManager
{
    /// <summary>Writes the statue play-report event: trainer ID, always 20 statue keys (unused ones 0), then saves the event.</summary>
    public static void SaveReportLog_Statue(uint[] statueId, uint statueIdNum)
    {
        global::PlayReportEvent reportEvent = Events[(int)global::PlayReportManager.EventID.STATUE];
        reportEvent.AddLong(global::PcPlatform.PcGameText.Lit(15042), (long)global::PlayerWork.playerStatus.id);

        for (int i = 0; i < 20; i++)
        {
            string key = string.Format(global::PcPlatform.PcGameText.Lit(15091), i); // slot index boxed as System.Int32
            long value = (uint)i < statueIdNum ? (long)statueId[i] : 0L;
            reportEvent.AddLong(key, value);
        }

        reportEvent.SaveEvent();
    }
}
