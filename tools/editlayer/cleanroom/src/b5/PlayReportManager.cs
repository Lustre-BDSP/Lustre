// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of PlayReportManager.SaveReportLog_FossilDigging(uint, bool, uint[], uint), written only from
// the clean-room batch 5 spec and its interface.

public partial class PlayReportManager
{
    /// <summary>Records one "fossil digging" play-report event (trainer id, connection, tonari flag, 6 item numbers) and saves it.</summary>
    public static void SaveReportLog_FossilDigging(uint connection, bool tonariDigging, uint[] diggingItemNo, uint diggingItemNum)
    {
        // Index 66.
        PlayReportEvent playReportEvent = Events[(int)EventID.FOSSIL_DIGGING];

        playReportEvent.AddLong(global::PcPlatform.PcGameText.Lit(15042), PlayerWork.playerStatus.id);
        playReportEvent.AddLong(global::PcPlatform.PcGameText.Lit(15044), connection);
        playReportEvent.AddLong(global::PcPlatform.PcGameText.Lit(15056), tonariDigging ? 1L : 0L);

        // Always six keys; the array is read only below diggingItemNum (unsigned test).
        for (int i = 0; i < 6; i++)
        {
            string key = string.Format(global::PcPlatform.PcGameText.Lit(15057), i);
            long value = (uint)i < diggingItemNum ? diggingItemNo[i] : 0L;
            playReportEvent.AddLong(key, value);
        }

        playReportEvent.SaveEvent();
    }
}
