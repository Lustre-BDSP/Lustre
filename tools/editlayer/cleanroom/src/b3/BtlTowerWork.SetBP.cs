// Clean-room implementation of BtlTowerWork.SetBP(int), written only from the clean-room batch 3 spec and
// its interface.

public static partial class BtlTowerWork
{
    /// <summary>Sets the Battle Tower point balance, capped at 9999 (no lower clamp).</summary>
    public static void SetBP(int value)
    {
        // Struct copy of the save block.
        var save = global::PlayerWork.btlTowerSave;

        // Upper cap only; a negative value keeps its unsigned 32-bit pattern.
        save.btl_point = unchecked((uint)(value > 9999 ? 9999 : value));

        // Write the copy back through the setter.
        global::PlayerWork.btlTowerSave = save;
    }
}
