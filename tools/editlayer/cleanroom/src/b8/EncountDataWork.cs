// Clean-room implementation of three static members of EncountDataWork, written only from
// the clean-room batch 8 spec, the clean-room batch 8 spec,
// the clean-room batch 8 spec and its interface.

public partial class EncountDataWork
{
    /// <summary>Sets the two Urayama table indices from a raw number (index 1 = num mod size, index 2 = the next entry).</summary>
    public static void SetUrayamaIndex(uint num)
    {
        int size = global::GameManager.fieldEncountTable.urayama.Length;
        global::DPData.ENC_SV_DATA data = global::PlayerWork.Enc_SV_Data;
        global::DPData.HILL_BACK_DATA hill = data.HillBackData;

        // Shipped: the console's division by zero gives quotient 0, so the remainder equals the dividend (no exception).
        long wide = (long)num;
        hill.EncTblIdx1 = unchecked((ushort)(size == 0 ? wide : wide % (long)size));
        int next = unchecked((int)hill.EncTblIdx1 + 1);
        hill.EncTblIdx2 = unchecked((ushort)(size == 0 ? next : next % size));

        data.HillBackData = hill;
        global::PlayerWork.Enc_SV_Data = data;
    }

    /// <summary>Advances the Urayama indices by diff entries: old index 1 moves to index 2, index 1 moves forward (wrapping).</summary>
    public static void ChangeUrayamaIndex(int diff)
    {
        if (diff < 1)
        {
            return;
        }

        int size = global::GameManager.fieldEncountTable.urayama.Length;
        global::DPData.ENC_SV_DATA data = global::PlayerWork.Enc_SV_Data;
        global::DPData.HILL_BACK_DATA hill = data.HillBackData;

        ushort oldIdx1 = hill.EncTblIdx1;
        hill.EncTblIdx2 = oldIdx1;
        int sum = unchecked(diff + (int)oldIdx1); // 32-bit wrap-around kept (shipped)
        hill.EncTblIdx1 = unchecked((ushort)(size == 0 ? sum : sum % size)); // size 0: remainder = dividend (shipped)

        data.HillBackData = hill;
        global::PlayerWork.Enc_SV_Data = data;
    }

    /// <summary>Copies the saved roamer record of Mesprit (slot 0) or Cresselia (slot 1); false for any other species.</summary>
    public static bool GetMovePokeData(global::Pml.MonsNo monsno, ref global::DPData.MV_POKE_DATA outData)
    {
        int slot;
        if (monsno == global::Pml.MonsNo.EMURITTO)
        {
            slot = 0;
        }
        else if (monsno == global::Pml.MonsNo.KURESERIA)
        {
            slot = 1;
        }
        else
        {
            return false;
        }

        outData = global::PlayerWork.Enc_SV_Data.MovePokeData[slot];
        return true;
    }
}
