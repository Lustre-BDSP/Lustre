#if !SWITCH
// National Dex mod: item icons the game's sprite atlas does not have (2026-11-27: Gimmighoul Coin and the Gen 9 evolution
// items, from the player's Violet dump - tools/items_import.py). The mod carries them as pictures at NatDex/icons/<sprite
// name>.png (item_2137.png; the bag's large icon "<name>_L" uses the same picture); loaded once each and kept. Dormant
// without the National Dex mod (no such files).
using System.Collections.Generic;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

public static class NatDexIcons
{
	static readonly Dictionary<string, Sprite> s_cache = new Dictionary<string, Sprite>();

	public static Sprite Get(string spriteName)
	{
		if (string.IsNullOrEmpty(spriteName))
			return null;
		string key = spriteName.EndsWith("_L") ? spriteName.Substring(0, spriteName.Length - 2) : spriteName;
		var rift = NatDex.RiftItem.Icon(key);
		if (rift != null)
			return rift;
		if (s_cache.TryGetValue(key, out var sp))
			return sp;
		sp = null;
		try
		{
			string path = global::PcPlatform.PcMods.ModFilePath("NatDex/icons/" + key + ".png");
			if (path != null && File.Exists(path))
			{
				var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
				if (tex.LoadImage(File.ReadAllBytes(path)))
				{
					tex.name = key;
					tex.wrapMode = TextureWrapMode.Clamp;
					sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
					sp.name = key;
				}
			}
		}
		catch (System.Exception e)
		{
			UnityEngine.Debug.LogWarning("NatDexIcons: " + key + ": " + e.Message);
		}
		s_cache[key] = sp;
		return sp;
	}
}
#endif
