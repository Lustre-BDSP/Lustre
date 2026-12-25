// MANUAL (edit layer, ours): Execute has canUseEscapeItem's rule check inlined. Its one GetRule call belongs only to that
// escape-item branch, which refuses the item in raids. With NoEscape on the call answers "raid", so the game's own refusal
// message, result and consumption handling still run. Off returns the actual rule.
// COVERS-INLINED-LOCAL: Dpr.Battle.Logic.Section_UseItem_Core::canUseEscapeItem()
namespace Dpr.Battle.Logic {
internal static class patch_Section_UseItem_Core_m166
{
	public static global::Dpr.Battle.Logic.BtlRule EscapeRule__m166(global::Dpr.Battle.Logic.Section self)
	{
		return global::Lumi.Toggles.NoEscape ? global::Dpr.Battle.Logic.BtlRule.BTL_RULE_RAID : self.GetRule();
	}
}
}
