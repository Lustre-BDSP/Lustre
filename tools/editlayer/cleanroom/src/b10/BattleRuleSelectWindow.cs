// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of BattleRuleSelectWindow.SelectRule, written only from
// the clean-room batch 10 spec and its interface.

public partial class BattleRuleSelectWindow
{
    /// <summary>Makes rule <paramref name=index/> current and shows its name and description.</summary>
    private void SelectRule(int index)
    {
        _currentIndex = index; // set before the lookups (kept even when a lookup throws)

        // Both texts are fetched before either is set, title first.
        string ruleName = global::Dpr.Message.MessageManager.Instance.GetSimpleMessage(global::PcPlatform.PcGameText.Lit(3271), BATTLE_RULE[index]);
        string ruleDescription = global::Dpr.Message.MessageManager.Instance.GetSimpleMessage(global::PcPlatform.PcGameText.Lit(3272), BATTLE_RULE_NAIYOU[index]);

        // Shipped used SetText(string, true); Unity 7 TMP only has the one-argument overload (same effect).
        titleText.SetText(ruleName);
        detielText.SetText(ruleDescription);
    }
}
