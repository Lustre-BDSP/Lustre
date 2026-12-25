// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of PlayReportManager.SaveReportLog_BallDecoration(uint[], uint), written only from
// the clean-room batch 4 spec and its interface.

public partial class PlayReportManager
{
    /// <summary>Records the "ball decoration" play-report event (trainer id + 20 seal ids) and saves it.</summary>
    public static void SaveReportLog_BallDecoration(uint[] sealId, uint sealIdNum)
    {
        // Index 71; a too-short array throws before anything is added.
        PlayReportEvent playReportEvent = Events[(int)EventID.BALL_DECORATION];

        // uint zero-extended to long.
        playReportEvent.AddLong(global::PcPlatform.PcGameText.Lit(15042), PlayerWork.playerStatus.id);

        // Exactly 20 seal slots (the ball capsule's affix-seal maximum); sealId is indexed only below sealIdNum (unsigned test).
        for (int i = 0; i < 20; i++)
        {
            string key = string.Format(global::PcPlatform.PcGameText.Lit(15043), i);
            long value = (uint)i < sealIdNum ? sealId[i] : 0L;
            playReportEvent.AddLong(key, value);
        }

        playReportEvent.SaveEvent();
    }
}
