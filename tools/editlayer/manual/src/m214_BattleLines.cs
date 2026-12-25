// Manual hooks for battle lines (NatDex.BattleText). OURS.
// - BattleStr.getTextDataModel (exit): a line without a text is named in the log, once.
// - BattleViewUISystem.SetMessageQueue (entry): BDSP shows its placeholder row, two dots, for such a line. Here it shows nothing: the
//   queue stays as it is, and the battle's wait for the message ends at once.
// - BTL_CLIENT.getWeatherStartMessage (exit): a weather whose bringer has a line of its own (Orichalcum Pulse) starts without BDSP's.
// - Section_FieldEffect_End.Execute (exit): the end of a terrain, which BDSP has no event for (Quark Drive wears off).
namespace Dpr.Battle.Logic
{
    internal static class patch_BattleLines_m214
    {
        public static void Looked__m214(BattleStr self, Dpr.Message.MessageMsgFile msgFile, int strID,
            ref Dpr.Message.MessageTextParseDataModel outTextData, bool result) => global::NatDex.BattleText.Looked(self, msgFile, strID, result);

        public static int Weather__m214(BTL_CLIENT self, BtlWeather weather, ChangeWeatherCause cause, int strID) =>
            cause == global::NatDex.Gen9Abilities.OwnWeatherLine ? -1 : strID;

        public static void TerrainEnd__m214(Section_FieldEffect_End self, Section_FieldEffect_End.Result pResult,
            ref Section_FieldEffect_End.Description description)
        {
            if (pResult.isRemoved && description.effect == EffectType.EFF_GROUND)
                global::NatDex.Gen9Abilities.TerrainEnded(self.m_pEventLauncher);
        }
    }
}
namespace Dpr.Battle.View.Systems
{
    internal static class patch_BattleViewUISystem_m214
    {
        public static bool Queue__m214(BattleViewUISystem self, Dpr.Message.MessageTextParseDataModel strBuf, MsgShowParam showParam)
        {
            if (!global::NatDex.BattleText.Placeholder(strBuf)) return false;
            if (self._coMsgQueue == null) { self._isMsgEnd = true; self._isMessageSleep = false; }
            return true;
        }
    }
}
