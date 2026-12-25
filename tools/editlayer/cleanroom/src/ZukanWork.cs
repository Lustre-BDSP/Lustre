// Clean-room implementation (pilot 2, batch 2). Written from specs/ZukanWork.GetStatus.spec.md,
// specs/ZukanWork.GetViewModelUniqueID.spec.md, specs/ZukanWork.SetViewModelUniqueID.spec.md, specs/ZukanWork.IsLangFlag.spec.md,
// specs/ZukanWork.AddLangFlag.spec.md, specs/ZukanWork.DebugSet.spec.md, specs/ZukanWork.DebugSetLangFlag.spec.md,
// specs/ZukanWork.SetPoke.spec.md (batch 3), specs/ZukanWork.IsGet.spec.md (batch 4) and
// interface/ZukanWork.interface.md only.
// Round 2 (integration requirement only, behaviour unchanged): the language-bit table is inlined in IsLangFlag / AddLangFlag /
// DebugSetLangFlag, so no new host member (CleanLangBit) remains.
using Dpr.Message;

public static partial class ZukanWork
{
    public static DPData.GET_STATUS GetStatus(uint monsno)
    {
        if (global::Lumi.LumiMode.On)
            return (DPData.GET_STATUS)global::Lumi.SaveDex.ZukanWork_GetStatus(monsno);

        // Ours: bound is the last species in use (the game: 493).
        if (monsno == 0 || (long)monsno > global::Pml.MonsLimit.End)
            return DPData.GET_STATUS.NONE;
        if (global::ZukanWorkEx.Covers(monsno))
            return global::ZukanWorkEx.GetStatus(monsno);
        return work.get_status[monsno - 1];
    }

    public static int GetViewModelUniqueID(uint monsno)
    {
        if (monsno == 0 || (long)monsno > global::Pml.MonsLimit.End)
            return 0;
        EnsureViewModelUniqueIDs();
        return viewModelUniqueIDs[monsno - 1];
    }

    public static void SetViewModelUniqueID(uint monsno, int uniqueID)
    {
        if (monsno == 0 || (long)monsno > global::Pml.MonsLimit.End)
            return;
        EnsureViewModelUniqueIDs();
        viewModelUniqueIDs[monsno - 1] = uniqueID;
    }

    public static bool IsLangFlag(uint monsno, MessageEnumData.MsgLangId msglang)
    {
        if (monsno == 0 || (long)monsno > global::ZukanWorkEx.Last)
            return false;
        int bit;
        switch ((int)msglang) // the language bit table from the interface (0 = no bit for that language)
        {
            case 1: bit = 1 << 0; break;  // JPN
            case 2: bit = 1 << 1; break;  // USA
            case 3: bit = 1 << 2; break;  // FRA
            case 4: bit = 1 << 3; break;  // ITA
            case 5: bit = 1 << 4; break;  // DEU
            case 7: bit = 1 << 5; break;  // ESP
            case 8: bit = 1 << 6; break;  // KOR
            case 9: bit = 1 << 7; break;  // SCH
            case 10: bit = 1 << 8; break; // TCH
            default: bit = 0; break;
        }
        if (global::ZukanWorkEx.Covers(monsno))
            return (global::ZukanWorkEx.GetTextVersionUp(monsno) & bit) != 0;
        return (work.TextVersionUp[monsno - 1] & bit) != 0;
    }

    public static void AddLangFlag(uint monsno, MessageEnumData.MsgLangId msglang)
    {
        if (monsno == 0 || (long)monsno > global::ZukanWorkEx.Last)
            return;
        int bit;
        switch ((int)msglang) // the language bit table from the interface (0 = no bit for that language)
        {
            case 1: bit = 1 << 0; break;  // JPN
            case 2: bit = 1 << 1; break;  // USA
            case 3: bit = 1 << 2; break;  // FRA
            case 4: bit = 1 << 3; break;  // ITA
            case 5: bit = 1 << 4; break;  // DEU
            case 7: bit = 1 << 5; break;  // ESP
            case 8: bit = 1 << 6; break;  // KOR
            case 9: bit = 1 << 7; break;  // SCH
            case 10: bit = 1 << 8; break; // TCH
            default: bit = 0; break;
        }
        if (global::ZukanWorkEx.Covers(monsno))
            global::ZukanWorkEx.SetTextVersionUp(monsno, global::ZukanWorkEx.GetTextVersionUp(monsno) | bit);
        else
            work.TextVersionUp[monsno - 1] |= bit; // the array is shared with the save
    }

    public static void DebugSet(uint monsno, DPData.GET_STATUS get, Pml.Sex sex, int form, bool color, bool isGet)
    {
        if (monsno == 0 || (long)monsno > global::ZukanWorkEx.Last)
            return;

        // Ours: species past 493 go to the side-file Pokedex (no form flags there).
        if (global::ZukanWorkEx.Covers(monsno))
        {
            global::ZukanWorkEx.SetStatus(monsno, get);
            if (sex == Pml.Sex.MALE || sex == Pml.Sex.UNKNOWN)
                global::ZukanWorkEx.SetFlag(monsno, false, color, isGet);
            if (sex == Pml.Sex.FEMALE || sex == Pml.Sex.UNKNOWN)
                global::ZukanWorkEx.SetFlag(monsno, true, color, isGet);
            return;
        }

        uint i = monsno - 1;
        DPData.ZUKAN_WORK zukan = PlayerWork.zukan;
        zukan.get_status[i] = get;
        switch (sex)
        {
            case Pml.Sex.MALE:
                if (color)
                    zukan.male_color_flag[i] = isGet;
                else
                    zukan.male_flag[i] = isGet;
                break;
            case Pml.Sex.FEMALE:
                if (color)
                    zukan.female_color_flag[i] = isGet;
                else
                    zukan.female_flag[i] = isGet;
                break;
            case Pml.Sex.UNKNOWN:
                // Shipped write order: shiny female then male; plain male then female.
                if (color)
                {
                    zukan.female_color_flag[i] = isGet;
                    zukan.male_color_flag[i] = isGet;
                }
                else
                {
                    zukan.male_flag[i] = isGet;
                    zukan.female_flag[i] = isGet;
                }
                break;
            default:
                break;
        }
        PlayerWork.zukan = zukan;

        bool[] formFlags = GetFormFlags(monsno, sex, color);
        if (formFlags != null && form < formFlags.Length)
            formFlags[form] = isGet;
    }

    public static void DebugSetLangFlag(uint monsno, MessageEnumData.MsgLangId msglang, bool flag)
    {
        if (monsno == 0 || (long)monsno > global::ZukanWorkEx.Last)
            return;
        int bit;
        switch ((int)msglang) // the language bit table from the interface (0 = no bit for that language)
        {
            case 1: bit = 1 << 0; break;  // JPN
            case 2: bit = 1 << 1; break;  // USA
            case 3: bit = 1 << 2; break;  // FRA
            case 4: bit = 1 << 3; break;  // ITA
            case 5: bit = 1 << 4; break;  // DEU
            case 7: bit = 1 << 5; break;  // ESP
            case 8: bit = 1 << 6; break;  // KOR
            case 9: bit = 1 << 7; break;  // SCH
            case 10: bit = 1 << 8; break; // TCH
            default: bit = 0; break;
        }
        if (global::ZukanWorkEx.Covers(monsno))
        {
            int bits = global::ZukanWorkEx.GetTextVersionUp(monsno);
            global::ZukanWorkEx.SetTextVersionUp(monsno, flag ? (bits | bit) : (bits & ~bit));
        }
        else
        {
            if (flag)
                work.TextVersionUp[monsno - 1] |= bit;
            else
                work.TextVersionUp[monsno - 1] &= ~bit;
        }
    }

    // Batch 3: specs/ZukanWork.SetPoke.spec.md (the five-argument overload only)
    public static void SetPoke(uint monsno, DPData.GET_STATUS get, Pml.Sex sex, int form, bool color)
    {
        if (global::Lumi.LumiMode.On)
        {
            global::Lumi.SaveDex.ZukanWork_SetPoke(monsno, (int)get, (byte)sex, form, color);
            return;
        }

        // Ours: bound is the last species in use (the game: 493).
        if (monsno == 0 || (long)monsno > global::Pml.MonsLimit.End)
            return;

        // Ours: species past 493 go to the side-file Pokedex (no form flags there).
        if (global::ZukanWorkEx.Covers(monsno))
        {
            if ((int)get > (int)global::ZukanWorkEx.GetStatus(monsno))
                global::ZukanWorkEx.SetStatus(monsno, get);
            if (sex == Pml.Sex.MALE || sex == Pml.Sex.UNKNOWN)
                global::ZukanWorkEx.SetFlag(monsno, false, color, true);
            if (sex == Pml.Sex.FEMALE || sex == Pml.Sex.UNKNOWN)
                global::ZukanWorkEx.SetFlag(monsno, true, color, true);
            return;
        }

        uint i = monsno - 1;
        DPData.ZUKAN_WORK zukan = PlayerWork.zukan;
        if ((int)get > (int)zukan.get_status[i])
            zukan.get_status[i] = get;
        switch (sex)
        {
            case Pml.Sex.MALE:
                if (color)
                    zukan.male_color_flag[i] = true;
                else
                    zukan.male_flag[i] = true;
                break;
            case Pml.Sex.FEMALE:
                if (color)
                    zukan.female_color_flag[i] = true;
                else
                    zukan.female_flag[i] = true;
                break;
            case Pml.Sex.UNKNOWN:
                // Shipped write order: shiny female then male; plain male then female.
                if (color)
                {
                    zukan.female_color_flag[i] = true;
                    zukan.male_color_flag[i] = true;
                }
                else
                {
                    zukan.male_flag[i] = true;
                    zukan.female_flag[i] = true;
                }
                break;
            default:
                break;
        }
        PlayerWork.zukan = zukan;

        // Ours: FormFlagsFor reaches past the save's own form flags into the form side file.
        bool[] formFlags = FormFlagsFor(monsno, sex, color, form);
        if (formFlags != null && form < formFlags.Length)
            formFlags[form] = true;
    }

    // Batch 4: specs/ZukanWork.IsGet.spec.md (the four-argument overload only)
    public static bool IsGet(uint monsno, Pml.Sex sex, int form, bool color)
    {
        if (global::Lumi.LumiMode.On)
            return global::Lumi.SaveDex.ZukanWork_IsGet2(monsno, (byte)sex, form, color);

        // Ours: FormFlagsFor reaches past the save's own form flags; an out-of-range form answers false.
        bool[] formFlags = FormFlagsFor(monsno, sex, color, form);
        if (formFlags != null)
            return form >= 0 && form < formFlags.Length && formFlags[form];

        // Ours: bound is the last species in use (the game: 493).
        if (monsno == 0 || (long)monsno > global::Pml.MonsLimit.End)
            return false;

        // Ours: species past 493 answer from the side-file Pokedex.
        if (global::ZukanWorkEx.Covers(monsno))
            return global::ZukanWorkEx.GetFlag(monsno, sex == Pml.Sex.FEMALE, color);

        uint i = monsno - 1;
        DPData.ZUKAN_WORK zukan = work;
        if (sex == Pml.Sex.FEMALE)
            return color ? zukan.female_color_flag[i] : zukan.female_flag[i];
        return color ? zukan.male_color_flag[i] : zukan.male_flag[i];
    }
}
