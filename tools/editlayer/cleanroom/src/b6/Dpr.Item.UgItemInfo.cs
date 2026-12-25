// Clean-room implementation of the setter of Dpr.Item.UgItemInfo.bIsNew, written only from
// the clean-room batch 6 spec and its interface.
// C# 9 has no partial properties: this declares the property with the setter only; the host's existing getter has to be
// merged into this declaration (or this setter body into the host's) - see QUESTIONS 1.

namespace Dpr.Item
{
    public partial class UgItemInfo
    {
        public bool bIsNew
        {
            /// <summary>Writes the save record back with VanishNew = !value (Count / FavoriteFlag carried over; no early-out).</summary>
            set
            {
                SaveUgItem item = global::PlayerWork.GetUgItem(_workNo);
                item.VanishNew = !value;
                global::PlayerWork.SetUgItem(_workNo, item);
            }
        }
    }
}
