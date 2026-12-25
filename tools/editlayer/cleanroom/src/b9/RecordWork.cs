public static partial class RecordWork
{
    /// <summary>Save patch: every Pokedex TextVersionUp flag word with bit 0x4 also gets bit 0x8; the struct is written back.</summary>
    public static void PatchLanguage()
    {
        global::DPData.ZUKAN_WORK zukan = global::PlayerWork.zukan;
        int[] flags = zukan.TextVersionUp; // the save's own array (reference)
        for (int i = 0; i < flags.Length; i++)
        {
            if ((flags[i] & 0x4) != 0)
            {
                flags[i] |= 0x8;
            }
        }

        global::PlayerWork.zukan = zukan; // also when nothing changed
    }

    // Record mixing: stores what a partner sent and returns the number of the place used.
    public static int SetOtherRecord(global::DPData.RANDOM_SEED seed, ref global::DPData.RECORD record, ref global::DPData.RECORD_HEAD recodeHeadData)
    {
        // The searches look at the save, so the place is chosen before anything is stored:
        // the partner's own from last time, else a free one, else the oldest.
        int place = FindPartner(ref recodeHeadData, ref seed);
        if (place < 0)
        {
            place = GetNullGroup();
        }

        if (place < 0)
        {
            place = GetOldRecordIndex();
        }

        global::PlayerWork.record.records[place] = record;
        SetHeadRecord(place, ref recodeHeadData);

        // The stamp is what makes a place the oldest one later.
        seed.time_stmp = global::System.DateTime.Now.Ticks;
        global::RandomGroupWork.ChangeGroupData((global::DPData.RANDOMGROUP)place, ref seed);

        return place;
    }

    // The place that already holds this partner, or -1. Someone in a group is only the same partner
    // within that group; no name at all counts as no group, like an empty one.
    private static int FindPartner(ref global::DPData.RECORD_HEAD head, ref global::DPData.RANDOM_SEED seed)
    {
        bool isInGroup = !string.IsNullOrEmpty(seed.group_name);
        return isInGroup ? CheckHeadAndGroupData(ref head, ref seed) : CheckHeadData(ref head);
    }
}
