// Clean-room implementation of Dpr.Field.FieldEncount.ApplyAgbSlot(ref MonsLv[], Sheettable), written only from
// the clean-room batch 4 spec and its interface.

namespace Dpr.Field
{
    public partial class FieldEncount
    {
        /// <summary>Dual-slot override: the selected GBA game's two entries replace slots AGB_ENC_1 (8) and AGB_ENC_2 (9).</summary>
        private static void ApplyAgbSlot(ref global::MonsLv[] enc_data, global::XLSXContent.FieldEncountTable.Sheettable data)
        {
            global::MonsLv[] source;
            switch (PlayerWork.DoubleSlot)
            {
                case DoubleSlot.Ruby:
                    source = data.gbaRuby;
                    break;
                case DoubleSlot.Sapphire:
                    source = data.gbaSapp;
                    break;
                case DoubleSlot.Emerald:
                    source = data.gbaEme;
                    break;
                case DoubleSlot.Fire:
                    source = data.gbaFire;
                    break;
                case DoubleSlot.Lerf:
                    source = data.gbaLeaf;
                    break;
                default:
                    // None or any other value: nothing changes.
                    return;
            }

            // In place in the array enc_data refers to; slot 8 before slot 9.
            enc_data[AGB_ENC_1] = source[0];
            enc_data[AGB_ENC_2] = source[1];
        }
    }
}
