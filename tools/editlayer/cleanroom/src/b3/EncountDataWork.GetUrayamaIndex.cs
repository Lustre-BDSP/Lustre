// Clean-room implementation of EncountDataWork.GetUrayamaIndex(int), written only from
// the clean-room batch 3 spec and its interface.

public partial class EncountDataWork
{
    /// <summary>Returns one of the two saved Trophy Garden (Urayama) encounter table indices; 0 for any other index.</summary>
    public static int GetUrayamaIndex(int index)
    {
        if (index == 0)
        {
            return global::PlayerWork.Enc_SV_Data.HillBackData.EncTblIdx1;
        }

        if (index == 1)
        {
            return global::PlayerWork.Enc_SV_Data.HillBackData.EncTblIdx2;
        }

        return 0;
    }
}
