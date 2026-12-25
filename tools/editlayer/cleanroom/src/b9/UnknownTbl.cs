// Clean-room implementation of UnknownTbl.ANNOON_Table(int, int), written only from
// the clean-room batch 9 spec and its interface.

public partial class UnknownTbl
{
    /// <summary>Picks one of the eight Unown form tables by tblid (0-based) and returns its value for index; -1 for any other tblid.</summary>
    public static int ANNOON_Table(int tblid, int index)
    {
        switch (tblid)
        {
            case 0: return Tbl1(index);
            case 1: return Tbl2(index);
            case 2: return Tbl3(index);
            case 3: return Tbl4(index);
            case 4: return Tbl5(index);
            case 5: return Tbl6(index);
            case 6: return Tbl7(index);
            case 7: return Tbl8(index);
            default: return -1;
        }
    }
}
