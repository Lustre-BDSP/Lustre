// MANUAL (edit layer, ours - National Dex mod): ItemInfo.LoadItemIcon - an item the game's atlas has no icon for (Gimmighoul
// Coin, the Gen 9 evolution items) takes its icon from the mod (NatDexIcons: null when the mod is not in use). The atlas read is
// wrapped; the icon's name arrives as its argument.
namespace Dpr.Item {
internal static class patch_ItemInfo_m045
{
	public static global::UnityEngine.Sprite LoadItemIcon__m045(global::Dpr.UI.UIManager __recv, global::SpriteAtlasID id, string name)
	{
		var sprite = __recv.GetAtlasSprite(id, name);
		if (sprite == null) sprite = global::NatDexIcons.Get(name);
		return sprite;
	}
}
}
