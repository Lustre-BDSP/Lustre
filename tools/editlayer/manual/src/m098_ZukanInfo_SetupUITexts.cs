// MANUAL (edit layer, ours - uDPRE Luminescent pack, option LumiMode): ZukanInfo.SetupUITexts - the Pokedex description of the
// shown form (Lumi.SaveDex.DescText_SetupMessage) with Luminescent mode on, else the species' description as shipped. IL2CPP
// duplicated the method's tail: of the generated body's 12 SetupMessage calls, the 5th and the 10th along the flow set descText;
// both are wrapped.
namespace Dpr.UI {
internal static class patch_ZukanInfo_m098
{
	static void Desc(global::Dpr.UI.UIText descText, string file, int monsNo, global::Dpr.UI.ZukanInfo self)
	{
		if (global::Lumi.LumiMode.On) global::Lumi.SaveDex.DescText_SetupMessage(descText, file, monsNo, self);
		else descText.SetupMessage(file, monsNo);
	}
	public static void SetupUITexts__m098_a(global::Dpr.UI.UIText __recv, string file, int monsNo, global::Dpr.UI.ZukanInfo self) { Desc(__recv, file, monsNo, self); }
	public static void SetupUITexts__m098_b(global::Dpr.UI.UIText __recv, string file, int monsNo, global::Dpr.UI.ZukanInfo self) { Desc(__recv, file, monsNo, self); }
}
}
