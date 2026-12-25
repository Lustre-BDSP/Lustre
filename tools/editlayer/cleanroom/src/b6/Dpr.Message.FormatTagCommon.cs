// Clean-room implementation of Dpr.Message.FormatTagCommon.GetDEGenderQty(MessageTagDataModel, string[]), written only from
// the clean-room batch 6 spec and its interface.

namespace Dpr.Message
{
    public partial class FormatTagCommon
    {
        /// <summary>German word form by gender / quantity (0 m.sg, 1 f.sg, 2 n.sg, 3 plural; "zero" -> m.sg); empty when unavailable.</summary>
        public string GetDEGenderQty(MessageTagDataModel refTagData, string[] words)
        {
            // Words untouched.
            if (refTagData == null)
            {
                return string.Empty;
            }

            // Gender first, then quantity, once each.
            MessageEnumData.GenderID genderId = refTagData.GetGenderId();
            MessageEnumData.QtyID qtyId = refTagData.GetQtyId();
            MessageEnumData.DEGenderQtyID id = GetDEGenderQtyId(genderId, qtyId);

            // Null words -> NullReferenceException (length read).
            if ((int)id < words.Length)
            {
                return words[(int)id];
            }
            return string.Empty;
        }
    }
}
