// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.UI.UIPofinResult.SetData(PofinCookModel), written only from
// the clean-room batch 4 spec and its interface.
// A lambda replaces the shipped <>c__DisplayClass18_0.<SetData>b__0.

namespace Dpr.UI
{
    public partial class UIPofinResult
    {
        /// <summary>Fills the poffin result window, stores the poffins, bumps the cooking stats, writes the play report.</summary>
        public void SetData(global::PofinCookModel model)
        {
            var msgFile = global::Dpr.Message.MessageManager.Instance.GetMsgFile(global::PofinCookModel.MESSAGE_NAME);
            this.model = model;

            // Time line (float formatting with "00", current culture; can round, e.g. 99.6 -> "100").
            //    The shipped "00" formatting of the minutes is discarded there and has no effect, so it is not repeated.
            float cookedTime = model.CookedTime;
            int minutes = (int)(cookedTime / 60f);
            float seconds = cookedTime % 60f;
            string centisecondsText = (seconds % 1f * 100f).ToString("00");
            string secondsText = UnityEngine.Mathf.Floor(seconds).ToString("00");
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(0, minutes);
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(1, secondsText);
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(2, centisecondsText);
            timeText.text = msgFile.GetFormattedMessage(global::PcPlatform.PcGameText.Lit(17985));

            // 3.-4.
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(0, model.SpillCount);
            koboshiText.text = msgFile.GetFormattedMessage(global::PcPlatform.PcGameText.Lit(17986));
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(0, model.SearCount);
            kogashiText.text = msgFile.GetFormattedMessage(global::PcPlatform.PcGameText.Lit(17987));

            // Called again here (side effects: see PofinCookModel.GetPofinData).
            System.Collections.Generic.KeyValuePair<global::DPData.PoffinData, int> result = model.GetPofinData();
            var row = global::Dpr.SubContents.PoffinCookingSceneManager.Instance.PofinData.Find(x => x.MstID == result.Key.MstID);
            poffinNum = result.Value;

            // No matching row -> NullReferenceException.
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(1, result.Key.Level.ToString("00"));
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(2, result.Value.ToString("00"));
            global::Dpr.Message.MessageWordSetHelper.SetPoffinNameWord(3, row.LabelName, result.Value);
            pofinInfo.text = msgFile.GetFormattedMessage(global::PcPlatform.PcGameText.Lit(17988));

            pofinData = result.Key;
            InterviewWork.SetTopicRecordPoffin(pofinData.GetPoffineType(), row.LabelID);

            // All copies share the same Flavor array.
            for (int i = 0; i < poffinNum; i++)
            {
                PlayerWork.poffinSaveData.AddPoffin(
                    new global::DPData.PoffinData(pofinData.MstID, pofinData.Level, pofinData.Taste, pofinData.Flavor));
            }

            PlayerWork.CookingCount = PlayerWork.CookingCount + 1;

            // Whole struct written back.
            var playReportData = PlayerWork.playReportData;
            playReportData.cooking += 1;
            PlayerWork.playReportData = playReportData;

            // Play-report log.
            var kinomiData = model.kinomiData;
            bool notFureai = global::Dpr.FureaiHiroba.FureaiManager.Instance == null;
            uint[] berryNumbers = new uint[4];
            for (int i = 0; i < berryNumbers.Length; i++)
            {
                berryNumbers[i] = i < kinomiData.Count ? (uint)kinomiData[i].ItemNo : 0xFFu;
            }

            PlayReportManager.SaveReportLog_Puffin(pofinData.Level, pofinData.MstID,
                berryNumbers[0], berryNumbers[1], berryNumbers[2], berryNumbers[3], notFureai ? 0u : 1u);
        }
    }
}
