// Clean-room implementation of the getter of PlayerWork.GimmickGearRotate, written only from
// the clean-room batch 3 spec and its interface.
// C# 9 has no partial properties: this file holds the getter only; the existing setter must be merged into this
// declaration (or this getter body into the existing one) - see QUESTIONS.md.

public partial class PlayerWork
{
    /// <summary>The saved gear-rotation array itself (no copy) of the current PlayerWork instance.</summary>
    public static int[] GimmickGearRotate
    {
        get
        {
            // instance is the static one inherited from PlayerPrefsProvider.
            return instance._saveData.fieldGimmickSaveData.GearRotate;
        }
    }
}
