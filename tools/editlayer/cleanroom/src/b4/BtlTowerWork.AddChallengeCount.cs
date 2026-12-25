// Clean-room implementation of BtlTowerWork.AddChallengeCount(), written only from
// the clean-room batch 4 spec and its interface.

public static partial class BtlTowerWork
{
    /// <summary>Counts one more Battle Tower challenge (play modes 2 and 3 only), capped at 999999.</summary>
    public static void AddChallengeCount()
    {
        // One getter call: a copy of the save struct.
        global::DPData.BTLTOWER_SAVEWORK save = PlayerWork.btlTowerSave;

        if (save.play_mode == 2 || save.play_mode == 3)
        {
            // uint increment; 0xFFFFFFFF wraps to 0 (below the cap, so 0 is stored).
            uint count = unchecked(save.challenge_cnt + 1u);
            if (count >= 999999u)
            {
                count = 999999u;
            }

            save.challenge_cnt = count;
        }

        // Always written back exactly once, even when the play mode did not match.
        PlayerWork.btlTowerSave = save;
    }
}
