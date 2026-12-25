// MANUAL (edit layer, ours): ZukanWork.CheckLangFlags - our second loop after the game's: the caught species past the save's
// arrays (ZukanWorkEx) get the current language flag too. An exit hook runs it at the method's single return. The language is
// read again there from PlayerWork.msgLangID; AddLangFlag does not change it.
using DPData;
using Dpr.Message;
using Pml;
using static global::ZukanWork;
internal static partial class patch_ZukanWork
{
	public static void CheckLangFlags__m003()
	{
		global::Dpr.Message.MessageEnumData.MsgLangId langId = PlayerWork.msgLangID;
		for (uint no = ZukanWorkEx.ArrayEnd + 1; no <= (uint)ZukanWorkEx.Last; no++)
		{
			if (ZukanWorkEx.GetStatus(no) == GET_STATUS.GET)
				AddLangFlag(no, langId);
		}
	}
}
