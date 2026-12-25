// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of three Dpr.GMS.GMSWork members, written only from
// the clean-room batch 6 spec, the clean-room batch 6 spec,
// the clean-room batch 6 spec and its interface.

namespace Dpr.GMS
{
    public static partial class GMSWork
    {
        /// <summary>Exchanges two saved trade-history entries (whole structs) and their extension records, in place.</summary>
        private static void SwapHistoryData(int srcPointIndex, int srcDataIndex, int destPointIndex, int destDataIndex)
        {
            // Both read before anything is written.
            ref global::DPData.GMS_DATA gmsData = ref global::PlayerWork.gmsData;
            global::DPData.GMS_POINT_HISTORY_DATA srcHistory = gmsData.pointDatas[srcPointIndex].historyDatas[srcDataIndex];
            global::DPData.GMS_POINT_HISTORY_DATA destHistory = gmsData.pointDatas[destPointIndex].historyDatas[destDataIndex];
            gmsData.pointDatas[srcPointIndex].historyDatas[srcDataIndex] = destHistory;
            gmsData.pointDatas[destPointIndex].historyDatas[destDataIndex] = srcHistory;

            EmitLog(string.Format(global::PcPlatform.PcGameText.Lit(13636),
                srcPointIndex, destPointIndex, srcDataIndex, destDataIndex));

            // Both read before anything is written (out of range -> ext records unchanged).
            int srcExt = CalcPointExtDataIndex(srcPointIndex, srcDataIndex);
            int destExt = CalcPointExtDataIndex(destPointIndex, destDataIndex);
            global::DPData.GMS_POINT_HISTORY_EXT_DATA[] extData = global::PlayerWork.gmsExtData;
            global::DPData.GMS_POINT_HISTORY_EXT_DATA srcExtRecord = extData[srcExt];
            global::DPData.GMS_POINT_HISTORY_EXT_DATA destExtRecord = extData[destExt];
            extData[srcExt] = destExtRecord;
            extData[destExt] = srcExtRecord;

            EmitLog(string.Format(global::PcPlatform.PcGameText.Lit(13637), srcExt, destExt));
        }

        /// <summary>Clears every saved trade-history entry and every ext nickname, in place (arrays kept).</summary>
        public static void ResetAllPointHistoryData()
        {
            // Actual array lengths.
            global::DPData.GMS_POINT_DATA[] pointDatas = global::PlayerWork.gmsData.pointDatas;
            for (int i = 0; i < pointDatas.Length; i++)
            {
                global::DPData.GMS_POINT_HISTORY_DATA[] historyDatas = pointDatas[i].historyDatas;
                for (int j = 0; j < historyDatas.Length; j++)
                {
                    global::DPData.GMS_POINT_HISTORY_DATA history = historyDatas[j];
                    ResetHistoryData(ref history);
                    historyDatas[j] = history;
                }
            }

            // Reserved fields unchanged.
            global::DPData.GMS_POINT_HISTORY_EXT_DATA[] extData = global::PlayerWork.gmsExtData;
            for (int i = 0; i < extData.Length; i++)
            {
                extData[i].receiveMonsNickname = string.Empty;
            }

            // Same array back.
            global::PlayerWork.gmsExtData = extData;
        }

        /// <summary>Logs the traded species / forms (when both sides are known) and counts one magical trade in the play report.</summary>
        public static void ApplyReportData_MagicalTrade(TradeResultData tradeResult)
        {
            SendMonsDataModel sendData = tradeResult.sendData;
            ReceiveMonsDataModel receiveData = tradeResult.receiveData;
            if (sendData != null && receiveData != null)
            {
                global::PlayReportManager.SaveReportLog_GMSTradeNet((uint)sendData.sendMonsNo, sendData.sendMonsFormNo,
                    (uint)receiveData.pokeParam.GetMonsNo(), receiveData.pokeParam.GetFormNo());
            }

            // By-value copy, increment, whole struct written back.
            global::PLAYREPORT_DATA report = global::PlayerWork.playReportData;
            long oldValue = report.magical_trade;
            report.magical_trade = oldValue + 1;
            string log = string.Format(global::PcPlatform.PcGameText.Lit(13634), oldValue, report.magical_trade);
            global::PlayerWork.playReportData = report;

            // Unbalanced brackets are in the shipped text.
            EmitLog(log);
        }
    }
}
