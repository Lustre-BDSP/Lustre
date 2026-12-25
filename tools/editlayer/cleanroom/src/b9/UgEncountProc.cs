// Clean-room implementation of UgEncountProc.EncountLot(UgEncountProc.LotReuest), written only from
// the clean-room batch 9 spec and its interface.
// The unused debug log text of shipped is left out (no observable effect, as the spec allows).

public partial class UgEncountProc
{
    /// <summary>Draws how many Pokemon appear at one random landmark, their sizes and (nominally) their encounter entries.</summary>
    public static global::UgEncountProc.LotResult EncountLot(global::UgEncountProc.LotReuest lot)
    {
        global::UgEncountProc.LotResult result = default;
        result.ResultCode = global::UgEncountProc.ResultCode.Fail;
        result.UgEncountIndex = null;

        if (!global::UgResManager.IsDataLoadEnd)
        {
            return result;
        }

        // Whole table scanned: with duplicates the LAST matching row wins (shipped).
        global::XLSXContent.UgRandMark.Sheettable row = null;
        global::XLSXContent.UgRandMark.Sheettable[] table = global::UgResManager.UgRandMark.table;
        for (int i = 0; i < table.Length; i++)
        {
            if (table[i].id == lot.RandMarkID)
            {
                row = table[i];
            }
        }

        if (row == null)
        {
            return result;
        }

        // Shipped quirk: the low half (<= 0.5) picks max.
        int count = global::UnityEngine.Random.value <= 0.5f ? row.max : row.min;

        global::Ug.MonsSize[] sizes = LotSize(row, count);
        result.UgEncountIndex = new int[sizes.Length];
        for (int i = 0; i < sizes.Length; i++)
        {
            global::Pml.PokeType type = LotType(row); // one LotType per entry, in entry order (random draws)
            result.UgEncountIndex[i] = LotMonster(row, sizes[i], type); // -1 in shipped
        }

        result.ResultCode = global::UgEncountProc.ResultCode.Success;
        return result;
    }
}
