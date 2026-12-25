// Clean-room implementation of DendouiriWork.SetPokeMember(), written only from
// the clean-room batch 4 spec and its interface.

public partial class DendouiriWork
{
    /// <summary>Records the non-egg party members into the Hall of Fame slot of the current savePoint, stamps its time.</summary>
    private static void SetPokeMember()
    {
        // Each read once, in this order (struct copies; their arrays are shared references).
        global::DPData._DENDOU_SAVEDATA dendouData = PlayerWork.dendoudata;
        global::Pml.PokeParty party = PlayerWork.playerParty;
        var reBuffNameData = PlayerWork.reBuffNameData;
        global::DPData.DENDOU_SAVE_ADD dendouSaveAdd = PlayerWork.dendouSaveAdd;

        uint sp = dendouData.savePoint;
        int k = 0;

        for (int i = 0; i < party.GetMemberCount(); i++)
        {
            global::Pml.PokePara.PokemonParam pokemon = party.GetMemberPointer((uint)i);
            if (pokemon.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG))
            {
                continue;
            }

            // Getter order: GetNickName, GetMonsNo, GetLevel, GetFormNo, GetPersonalRnd, GetID, GetParentName, GetSex,
            // GetRareType, GetWazaNo(0..3), GetLangId, GetPastParentsLangID. The record entry's own nickname is not touched.
            reBuffNameData.DENDOU_RECORD_record[sp].pokemon[k].nickname = pokemon.GetNickName();

            dendouData.record[sp].pokemon[k].monsno = (uint)pokemon.GetMonsNo();
            dendouData.record[sp].pokemon[k].level = (byte)pokemon.GetLevel();
            dendouData.record[sp].pokemon[k].formNumber = pokemon.GetFormNo();
            dendouData.record[sp].pokemon[k].personalRandom = pokemon.GetPersonalRnd();
            dendouData.record[sp].pokemon[k].idNumber = pokemon.GetID();
            dendouData.record[sp].pokemon[k].oyaname = pokemon.GetParentName();
            dendouData.record[sp].pokemon[k].sex = (int)pokemon.GetSex();
            dendouData.record[sp].pokemon[k].rareType = (int)pokemon.GetRareType();

            // The entry's existing waza array is reused (must hold >= 4 elements).
            ushort[] waza = dendouData.record[sp].pokemon[k].waza;
            waza[0] = (ushort)pokemon.GetWazaNo(0);
            waza[1] = (ushort)pokemon.GetWazaNo(1);
            waza[2] = (ushort)pokemon.GetWazaNo(2);
            waza[3] = (ushort)pokemon.GetWazaNo(3);

            dendouSaveAdd.data[sp].member[k].langId = (int)pokemon.GetLangId();
            dendouSaveAdd.data[sp].member[k].pastParentsLangId = pokemon.GetPastParentsLangID();

            k++;
        }

        // Time written into the record in place.
        SystemTimeWork.SetTime(ref dendouData.record[sp].time);

        PlayerWork.dendouSaveAdd = dendouSaveAdd;
        PlayerWork.dendoudata = dendouData;
        // reBuffNameData is not written back (its record array is shared by reference).
    }
}
