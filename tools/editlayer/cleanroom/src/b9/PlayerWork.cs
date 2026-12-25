// Clean-room implementation of PlayerWork.SetPhotoDataByCategoryID(Dpr.Contest.CategoryID, DPData.CON_PHOTO_DATA), written only
// from the clean-room batch 9 spec and its interface.

public partial class PlayerWork
{
    /// <summary>Stores the whole contest photo record of one category into save slot "category - 1".</summary>
    public static void SetPhotoDataByCategoryID(global::Dpr.Contest.CategoryID categoryID, global::DPData.CON_PHOTO_DATA newData)
    {
        // NULL (0) gives -1 and throws IndexOutOfRangeException like any index past the end (shipped); no save is triggered.
        contestData.photoDatas[(int)categoryID - 1] = newData;
    }
}
