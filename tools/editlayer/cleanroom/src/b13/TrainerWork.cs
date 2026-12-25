// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of TrainerWork.SetWinFlag(int), ResetWinFlag(int), SetBattleSaercher(int) and
// ReSetBattleSaercher(int), written only from the clean-room batch 13 spec and its interface
// (TrainerWork, PlayerWork, DPData.TR_BATTLE_DATA, Lumi.LumiMode, Lumi.SaveDex).
// "Saercher" and "ReSet" are the game's own member spellings and are kept.

public static partial class TrainerWork
{
    /// <summary>Marks trainer <paramref name=index/> as beaten: sets IsWin, keeps IsBattleSearcher.</summary>
    public static void SetWinFlag(int index)
    {
#if !SWITCH
        // OURS: Luminescent Platinum keeps packed trainer bits; its helper does its own index check.
        if (global::Lumi.LumiMode.On)
        {
            global::Lumi.SaveDex.TrainerWork_SetWinFlag(index);
            return;
        }
#endif
        // Written in place in the live save array (value-type element). A bad index throws
        // IndexOutOfRangeException before any write; index 0 (TrainerID.NONE) is an ordinary element (shipped).
        global::PlayerWork.tr_battleData[index].IsWin = true;
    }

    /// <summary>Marks trainer <paramref name=index/> as not beaten: clears IsWin, keeps IsBattleSearcher.</summary>
    public static void ResetWinFlag(int index)
    {
#if !SWITCH
        // OURS: Luminescent Platinum keeps packed trainer bits; its helper does its own index check.
        if (global::Lumi.LumiMode.On)
        {
            global::Lumi.SaveDex.TrainerWork_ResetWinFlag(index);
            return;
        }
#endif
        // In place in the live save array; bad index throws before any write; index 0 is written like any other (shipped).
        global::PlayerWork.tr_battleData[index].IsWin = false;
    }

    /// <summary>Flags trainer <paramref name=index/> for a Vs Seeker rematch: sets IsBattleSearcher, keeps IsWin.</summary>
    public static void SetBattleSaercher(int index)
    {
#if !SWITCH
        // OURS: Luminescent Platinum keeps packed trainer bits; its helper does its own index check.
        if (global::Lumi.LumiMode.On)
        {
            global::Lumi.SaveDex.TrainerWork_SetBattleSaercher(index);
            return;
        }
#endif
        // In place in the live save array; bad index throws before any write; index 0 is written like any other (shipped).
        global::PlayerWork.tr_battleData[index].IsBattleSearcher = true;
    }

    /// <summary>Clears trainer <paramref name=index/>'s Vs Seeker rematch flag: clears IsBattleSearcher, keeps IsWin.</summary>
    public static void ReSetBattleSaercher(int index)
    {
#if !SWITCH
        // OURS: Luminescent Platinum keeps packed trainer bits; its helper does its own index check.
        if (global::Lumi.LumiMode.On)
        {
            global::Lumi.SaveDex.TrainerWork_ReSetBattleSaercher(index);
            return;
        }
#endif
        // In place in the live save array; bad index throws before any write; index 0 is written like any other (shipped).
        // (Index 0 is written e.g. for the absent second enemy of a single battle.)
        global::PlayerWork.tr_battleData[index].IsBattleSearcher = false;
    }
}
