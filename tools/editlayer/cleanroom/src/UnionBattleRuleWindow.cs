// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 2, batch 3). Written from specs/UnionBattleRuleWindow.Init.spec.md and
// interface/UnionBattleRuleWindow.interface.md only.
public partial class UnionBattleRuleWindow
{
    public void Init()
    {
        if (targetNamePlateList == null)
            return;

        string ruleTitle = global::Dpr.Message.MessageManager.Instance.GetSimpleMessage(global::PcPlatform.PcGameText.Lit(3158), TITLE_RULE_TEXT_LABEL);
        string targetTitle = global::Dpr.Message.MessageManager.Instance.GetSimpleMessage(global::PcPlatform.PcGameText.Lit(3158), TITLE_TARGET_TEXT_LABEL);
        // Ours: the one-argument SetText (the shipped two-argument form is gone in our Unity).
        titleRuleText.SetText(ruleTitle);
        titleTargetText.SetText(targetTitle);

        for (int i = 0; i < targetNamePlateList.Count; i++)
        {
            UnionTargetPlate plate = targetNamePlateList[i];
            plate.enabled = false;
            plate.Hide();
        }
    }
}
