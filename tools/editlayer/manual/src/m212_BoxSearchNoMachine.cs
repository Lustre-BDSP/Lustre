// Manual hook: a fault of the generated code, not of the game. OURS.
// BoxSearchPanel.SetSearchItemTexts writes the text of each row of the Box's search. "No TM chosen" is int.MaxValue. The game compares all 32
// bits; the generated method keeps the number in a byte (it goes to a byte parameter further on), so the comparison sees 255 and the TM
// row looks up the move of a TM that does not exist: "———" where every other row shows "—". Here that row gets the game's own blank text back. Remove when the generator keeps such
// values in 32 bits (as m211_AccuracyClamp).
namespace Dpr.UI
{
    internal static class patch_BoxSearchPanel_m212
    {
        public static void BlankMachine__m212(BoxSearchPanel self)
        {
            var rows = self._selectedItemList;
            if (self.SearchData == null || self.SearchData.waza_machine != int.MaxValue || rows == null || rows.Count < self._maxCount)
                return;
            var blank = Dpr.Message.MessageManager.Instance.GetMsgFile(BoxWindow.BoxMsgFileName).GetTextDataModel(BoxWindow.BoxMsgSearchBlank);
            blank.ApplyFormat();
            rows[rows.Count - self._maxCount + (int)BoxWindow.SearchType.Machine] = blank.GetAllText();
        }
    }
}
