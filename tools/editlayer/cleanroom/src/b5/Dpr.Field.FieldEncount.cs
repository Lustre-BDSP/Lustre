// Clean-room implementation of Dpr.Field.FieldEncount.ApplyDayTime(ref MonsLv[], Sheettable), written only from
// the clean-room batch 5 spec and its interface.

namespace Dpr.Field
{
    public partial class FieldEncount
    {
        /// <summary>Time-of-day override: day (Daytime/Evening) or night (Night/Midnight) entries replace slots 2 and 3.</summary>
        private static void ApplyDayTime(ref global::MonsLv[] enc_data, global::XLSXContent.FieldEncountTable.Sheettable data)
        {
            global::PeriodOfDay period = global::GameManager.currentPeriodOfDay;

            // Day check first, then night; Morning (and any other value) changes nothing (shipped).
            if (period == global::PeriodOfDay.Daytime || period == global::PeriodOfDay.Evening)
            {
                // The array object is modified in place; slot 2 before slot 3.
                enc_data[TIME_ENC_1] = data.day[0];
                enc_data[TIME_ENC_2] = data.day[1];
            }
            else if (period == global::PeriodOfDay.Night || period == global::PeriodOfDay.Midnight)
            {
                enc_data[TIME_ENC_1] = data.night[0];
                enc_data[TIME_ENC_2] = data.night[1];
            }
        }
    }
}
