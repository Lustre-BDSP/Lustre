// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of the onSet lambda of Dpr.UI.PokemonStatusPanelTrainerMemo.SetupEncounterText (shipped:
// <>c__DisplayClass16_0.<SetupEncounterText>b__0), written only from
// the clean-room batch 7 spec and
// its interface.
// Named instance form of the lambda (the closure holds the panel as <>4__this); the captured uint locals are passed explicitly,
// in the closure's field order.

namespace Dpr.UI
{
    public partial class PokemonStatusPanelTrainerMemo
    {
        /// <summary>Fills word slots 0..8: first-contact date (two-digit texts), captured level, place; egg date, place.</summary>
        private void SetupEncounterText_b__0(uint firstcontactYear, uint firstcontactMonth, uint firstcontactDay, uint capturedLevel,
            uint firstcontactPlace, uint eggTakenYear, uint eggTakenMonth, uint eggTakenDay, uint eggTakenPlace)
        {
            // "Two-digit text": value as signed int, custom format "00", current culture.
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(0, string.Format(global::PcPlatform.PcGameText.Lit(5783), (int)firstcontactYear));
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(1, string.Format(global::PcPlatform.PcGameText.Lit(5783), (int)firstcontactMonth));
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(2, string.Format(global::PcPlatform.PcGameText.Lit(5783), (int)firstcontactDay));
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(3, (int)capturedLevel);
            SetPlaceNameWord(4, firstcontactPlace);
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(5, string.Format(global::PcPlatform.PcGameText.Lit(5783), (int)eggTakenYear));
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(6, string.Format(global::PcPlatform.PcGameText.Lit(5783), (int)eggTakenMonth));
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(7, string.Format(global::PcPlatform.PcGameText.Lit(5783), (int)eggTakenDay));
            SetPlaceNameWord(8, eggTakenPlace);
        }
    }
}
