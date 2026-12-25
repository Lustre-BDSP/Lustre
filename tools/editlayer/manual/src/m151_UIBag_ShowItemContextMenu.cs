// MANUAL (edit layer, ours + uDPR - context-menu position; uDPRE 0.5.15 Nuzlocke and the Luminescent pack, both options off by
// default): UIBag.ShowItemContextMenu. The edits after the first sit in its lambda <ShowItemContextMenu>b__11, #9 of 10 along the
// method's flow.
// - uDPR: the menu opens at the button's right edge in world pixels, so half the button's width is scaled with
//   PcUiRoot.UnitScale. The method's only Vector3 is that position: a wrap on its constructor works out x from the same
//   RectTransform, y unchanged.
// - Nuzlocke: the revive-all item skips fainted Pokemon under the no-revive rule: a wrap of the lambda's only IsHpZero call.
// - Lumi "infrepel": a Repel counts as running while Lumi's infinite repel does: ItemWork.IsUseSpray is wrapped, and the game's
//   own branch then opens its "can't use" message.
// - Lumi mode: the DS-player case calls Lumi.ItemsUI.UIManager_UseDSPlayerItem and returns instead of the original call and
//   message: a before_call_skip where that statement begins, with the window and the item from the outer scope's captured fields
//   (graft follows the chain of closures). EndUseAction, a local function of the method, is rebuilt as a lambda.
// - (National Dex) the items that fuse and separate Pokemon ask for a party member: GetFieldFunctionType is wrapped.
using UnityEngine;
namespace Dpr.UI {
internal partial class patch_UIBag : global::Dpr.UI.UIBag
{
	public static Vector3 MenuPos__m151(float __a0, float __a1, global::Dpr.UI.UIBag self)
	{
		RectTransform rectTransform = self.bagItemPanel.SelectedItemButton.GetRectTransform();
		return new Vector3(rectTransform.position.x + rectTransform.sizeDelta.x * 0.5f * global::PcPlatform.PcUiRoot.UnitScale(rectTransform), __a1);
	}

	public static global::Pml.Item.ItemData.FieldFunctionType Function__m151(global::Dpr.Item.ItemInfo item) => global::NatDex.FormItems.FieldFunction(item);

	public static bool Revive__m151(global::Pml.PokePara.CoreParam pokemonParam)
	{
		return pokemonParam.IsHpZero() && !global::Nuzlocke.NzUi.NoRevive();
	}

	public static bool Spray__m151(out global::Pml.ItemNo usingSpray)
	{
		if (global::Lumi.Toggles.Hook("infrepel"))
		{
			global::Pml.ItemNo lumiSpray = (global::Pml.ItemNo)0;
			if (global::Lumi.Encounters.IsUseSpray(ref lumiSpray)) { usingSpray = lumiSpray; return true; }
		}
		return global::ItemWork.IsUseSpray(out usingSpray);
	}

	public static bool DsPlayer__m151(global::Dpr.UI.UIBag self, ref global::Dpr.Item.ItemInfo item)
	{
		if (!global::Lumi.LumiMode.On) return false;
		// EndUseAction is a local function of the method that shows the item list again: the same here
		global::Lumi.ItemsUI.UIManager_UseDSPlayerItem(global::Dpr.UI.UIManager.Instance, self, item, () => self.bagItemPanel.SetActive(true));
		return true;
	}
}
}
