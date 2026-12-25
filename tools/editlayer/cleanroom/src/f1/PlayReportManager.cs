// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of PlayReportManager.AddCapture(), PlayReportManager.PoketoreCount() and
// PlayReportManager.AddPokemonInfo(PlayReportEvent, uint[], uint[], uint, uint), written only from
// the clean-room fast 1 spec and its interface.

public partial class PlayReportManager
{
    /// <summary>Counts one capture in the play-report capture counter that matches the pending wild-battle kind.</summary>
    public static void AddCapture()
    {
        // None: nothing is read or written, CaptureType stays None.
        if (CaptureType == global::PlayReportManager.eCaptureType.None)
        {
            return;
        }

        // Read the record once.
        global::PLAYREPORT_DATA data = global::PlayerWork.playReportData;

        switch (CaptureType)
        {
            case global::PlayReportManager.eCaptureType.Wild:
                data.capture_wild++;
                break;
            case global::PlayReportManager.eCaptureType.Symbol:
                data.capture_symbol++;
                break;
            case global::PlayReportManager.eCaptureType.Fishing:
                data.capture_fishing++;
                break;
            default:
                // Shipped quirk: an undeclared non-zero value changes no counter but still resets and writes back.
                break;
        }

        CaptureType = global::PlayReportManager.eCaptureType.None;

        // Write the whole record back once.
        global::PlayerWork.playReportData = data;
    }

    /// <summary>Copies the top Poke Radar chain count into the play-report record.</summary>
    public static void PoketoreCount()
    {
        // Record first, then the ranking.
        global::PLAYREPORT_DATA data = global::PlayerWork.playReportData;
        global::DPData.POKETCH_POKETORE_COUNT_ARRAY ranking = global::PlayerWork.poketoreCountArray;

        // Only the first entry; an empty / null array throws before the write-back.
        data.chain_encount = ranking.data[0].count;

        global::PlayerWork.playReportData = data;
    }

    /// <summary>Adds "monsno_N" / "formno_N" entries for addMax slots; slots at or past addNum get 0.</summary>
    public static void AddPokemonInfo(global::PlayReportEvent prepo, uint[] monsno, uint[] form, uint addNum, uint addMax)
    {
        for (uint i = 0; i < addMax; i++)
        {
            // Species entry first; the form array is read only after it was added.
            long monsValue = 0;
            if (i < addNum)
            {
                monsValue = monsno[i];
            }
            prepo.AddLong(System.String.Format(global::PcPlatform.PcGameText.Lit(14983), i), monsValue);

            long formValue = 0;
            if (i < addNum)
            {
                formValue = form[i];
            }
            prepo.AddLong(System.String.Format(global::PcPlatform.PcGameText.Lit(14984), i), formValue);
        }
    }
}
