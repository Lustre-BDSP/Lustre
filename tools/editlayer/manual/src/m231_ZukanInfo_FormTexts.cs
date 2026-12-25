// MANUAL (edit layer, OURS): the Pokedex page of a form. Its name, height, weight and entry come by the form's own label
// (Lumi.SaveDex.DexLabel). The game counts to the form's row in the personal table, which a National Dex import moves: another
// form's line, or an exception past the end of the table. A form without a line of its own shows the species' height and weight and
// no name, and without a name there is no bar for it. The types are those of the look shown first: the game took the ordinary
// form's until the look was changed.
namespace Dpr.UI {
internal static class patch_ZukanInfo_m231
{
	// (the tables of form names, heights and weights)
	internal static string FormFile => global::PcPlatform.PcGameText.Lit(17685);
	static string HeightFile => global::PcPlatform.PcGameText.Lit(18773);
	static string WeightFile => global::PcPlatform.PcGameText.Lit(18775);
	static string Label(string file, global::Dpr.UI.ZukanInfo info, int form)
	{
		return global::Lumi.SaveDex.DexLabel(file, (int)info.MonsNo, form);
	}
	static bool Named(global::Dpr.UI.ZukanInfo info)
	{
		return global::Lumi.LumiMode.On && info.GetStatus == global::DPData.GET_STATUS.GET && info.modelParams.Length > 0;
	}
	/// <summary>Writes the lines of a caught Pokemon. False: not one, the game's own code goes on.</summary>
	public static bool Texts__m231(global::Dpr.UI.ZukanInfo self, global::Dpr.UI.UIText nameText, global::Dpr.UI.UIText classText,
		global::Dpr.UI.UIText heightText, global::Dpr.UI.UIText weightText, global::Dpr.UI.UIText descText, global::Dpr.UI.UIText formNameText)
	{
		if (!Named(self)) return false;
		int species = (int)self.MonsNo, form = self.Lumi_CurrentModelFormNo;
		void Set(global::Dpr.UI.UIText text, string file, string label)
		{
			if (!text) return;
			if (label != null) text.SetupMessage(file, label);
			else text.SetupMessage(file, 0);
		}
		foreach (var (text, file) in new[] { (nameText, global::PcPlatform.PcGameText.Lit(3402)), (classText, global::PcPlatform.PcGameText.Lit(17684)) })
			if (text) text.SetupMessage(file, species);
		Set(heightText, HeightFile, Label(HeightFile, self, form) ?? Label(HeightFile, self, 0));
		Set(weightText, WeightFile, Label(WeightFile, self, form) ?? Label(WeightFile, self, 0));
		if (descText) global::Lumi.SaveDex.DescText_SetupMessage(descText, self.DescriptionMessageFileName, species, self);
		Set(formNameText, FormFile, Label(FormFile, self, form));
		return true;
	}
	public static void Shown__m231(global::Dpr.UI.ZukanInfo self, global::Pml.MonsNo monsNo, bool isShinouZukan)
	{
		if (self.GetStatus != global::DPData.GET_STATUS.GET || self.modelParams.Length == 0) return;
		self.UpdateInfo();
		if (!Named(self)) return;
		var messages = global::Dpr.Message.MessageManager.Instance;
		if (Label(HeightFile, self, 0) is { } height) self.HeightText = messages.GetSimpleMessage(HeightFile, height);
		if (Label(WeightFile, self, 0) is { } weight) self.WeightText = messages.GetSimpleMessage(WeightFile, weight);
	}
}
internal static class patch_ZukanDescriptionPanel_m231
{
	public static void Bar__m231(global::Dpr.UI.ZukanDescriptionPanel self)
	{
		var info = self.CurrentZukanInfo;
		if (global::Lumi.LumiMode.On && info != null && info.GetStatus == global::DPData.GET_STATUS.GET && info.modelParams.Length > 0
			&& global::Lumi.SaveDex.DexLabel(patch_ZukanInfo_m231.FormFile, (int)info.MonsNo, info.Lumi_CurrentModelFormNo) == null) self.formObject.SetActive(false);
	}
}
}
