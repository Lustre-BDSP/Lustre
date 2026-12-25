// PC platform layer: SpriteAtlas.GetSprite that also works from Unity 6.7 on.
//
// Unity 6.7 no longer reads the packed-sprite list of this project's atlases (see PcSpriteAtlasIndex), so from 6.7 on the game's
// SpriteAtlas.GetSprite calls come here: the atlas's index - registered when its bundle loads, or found next to the atlas in the
// editor - gives the sprite, cloned as SpriteAtlas.GetSprite clones it. An atlas without an index, and any older editor / player,
// uses SpriteAtlas.GetSprite unchanged.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.U2D;

namespace PcPlatform
{
    /// <summary>Holds the sprites of the field's balloons. The field canvas outlives its bundle; its atlas lives on with it, but not the
    /// atlas's sprites: the first sweep of unused assets (after a battle at the latest) took them, and every balloon from then on, a
    /// trainer's "!" too, was a white square.</summary>
    sealed class PcAtlasKeeper : MonoBehaviour
    {
        const string Balloons = "BalloonIconAtlas";
        static PcAtlasKeeper instance;
        public SpriteAtlas atlas;
        public Sprite[] sprites;
        float until;

        internal static void Look()
        {
            if (instance == null)
            {
                var go = new GameObject("PcAtlasKeeper");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<PcAtlasKeeper>();
            }
            instance.until = Time.unscaledTime + 20f;
            instance.enabled = true;
        }

        void Update()
        {
            foreach (var a in Resources.FindObjectsOfTypeAll<SpriteAtlas>())
            {
                if (a.name != Balloons || a == atlas) continue;
                var all = new Sprite[a.spriteCount];
                if (a.GetSprites(all) == 0) continue;
                atlas = a;
                sprites = all;
                foreach (var s in all)
                    if (s != null) s.name = s.name.Replace("(Clone)", "");
                PcConfig.Log("ATLAS: " + all.Length + " balloon sprites kept");
                enabled = false;
                return;
            }
            if (Time.unscaledTime > until) enabled = false;
        }

        internal static Sprite Get(SpriteAtlas atlas, string name)
        {
            if (instance == null || atlas == null || atlas != instance.atlas) return null;
            foreach (var s in instance.sprites)
                if (s != null && s.name == name) return s;
            return null;
        }
    }

    public static class PcAtlas
    {
        public const string IndexSuffix = ".pcatlas.asset";   // <atlas>.spriteatlas.pcatlas.asset
#if UNITY_6000_7_OR_NEWER
        static readonly Dictionary<SpriteAtlas, PcSpriteAtlasIndex> indexes = new Dictionary<SpriteAtlas, PcSpriteAtlasIndex>();
        static readonly Dictionary<string, PcSpriteAtlasIndex> byName = new Dictionary<string, PcSpriteAtlasIndex>();
#endif

        // AssetManager calls this for every AssetBundle it loads. An index names its atlas ("<atlas>.spriteatlas.pcatlas"); the atlas
        // is in the same bundle - as a bundle asset of its own, or pulled in by the prefab that references it (then it is found by name).
        public static void OnBundleLoaded(AssetBundle bundle)
        {
            if (bundle != null && bundle.name.IndexOf("fieldui", StringComparison.OrdinalIgnoreCase) >= 0)
                PcAtlasKeeper.Look();
#if UNITY_6000_7_OR_NEWER
            if (bundle == null || bundle.isStreamedSceneAssetBundle)
                return;
            bool any = false;
            foreach (var n in bundle.GetAllAssetNames())
            {
                if (!n.EndsWith(IndexSuffix, StringComparison.Ordinal))
                    continue;
                var index = bundle.LoadAsset<PcSpriteAtlasIndex>(n);
                if (index == null)
                    continue;
                int cut = index.name.IndexOf(".spriteatlas", StringComparison.OrdinalIgnoreCase);
                byName[cut > 0 ? index.name.Substring(0, cut) : index.name] = index;
                if (n.EndsWith(".spriteatlas" + IndexSuffix, StringComparison.Ordinal))
                {
                    var atlas = bundle.LoadAsset<SpriteAtlas>(n.Substring(0, n.Length - IndexSuffix.Length));
                    if (atlas != null)
                        indexes[atlas] = index;
                }
                any = true;
            }
            if (any)
                Prune();
#endif
        }

        public static Sprite GetSprite(SpriteAtlas atlas, string name)
        {
            var kept = PcAtlasKeeper.Get(atlas, name);
            if (kept != null)
                return kept;
#if UNITY_6000_7_OR_NEWER
            var index = Find(atlas);
            if (index != null)
            {
                int i = index.names == null ? -1 : Array.IndexOf(index.names, name);
                var s = i >= 0 && index.sprites != null && i < index.sprites.Length ? index.sprites[i] : null;
                return s != null ? UnityEngine.Object.Instantiate(s) : ModSprite(name);
            }
#endif
            return atlas.GetSprite(name) ?? ModSprite(name);
        }

        // National Dex mod (2026-11-28): Underground dig art the atlas lacks (the Galar fossils' wall / result
        // pictures, dig_dep_99N_0 / dig_item_99N) comes from the mod's NatDex/icons/<name>.png. Only dig names: other lookups
        // keep their null.
        static Sprite ModSprite(string name)
        {
            return name != null && name.StartsWith("dig_", StringComparison.Ordinal) ? NatDexIcons.Get(name) : null;
        }

#if UNITY_6000_7_OR_NEWER
        static PcSpriteAtlasIndex Find(SpriteAtlas atlas)
        {
            if (atlas == null)
                return null;
            PcSpriteAtlasIndex index;
            if (indexes.TryGetValue(atlas, out index))
                return index;
            if (Application.isEditor && PcEditorServices.AtlasIndex != null)
            {
                index = PcEditorServices.AtlasIndex(atlas, IndexSuffix);
                if (index != null)
                    indexes[atlas] = index;
                return index;
            }
#if !UNITY_EDITOR
            if (byName.TryGetValue(atlas.name, out index) && index != null)
            {
                indexes[atlas] = index;
                return index;
            }
#endif
#if UNITY_EDITOR
            // the editor loads the atlas from the project (EditorAssetAssistant): the index lies next to it
            var path = UnityEditor.AssetDatabase.GetAssetPath(atlas);
            if (!string.IsNullOrEmpty(path) && path.EndsWith(".spriteatlas", StringComparison.OrdinalIgnoreCase))
            {
                index = UnityEditor.AssetDatabase.LoadAssetAtPath<PcSpriteAtlasIndex>(path + IndexSuffix);
                indexes[atlas] = index;
                return index;
            }
#endif
            return null;
        }

        static int loads;
        static void Prune()
        {
            if (++loads % 64 != 0)
                return;
            var dead = new List<SpriteAtlas>();
            foreach (var kv in indexes)
                if (kv.Key == null)
                    dead.Add(kv.Key);
            foreach (var k in dead)
                indexes.Remove(k);
            var deadNames = new List<string>();
            foreach (var kv in byName)
                if (kv.Value == null)
                    deadNames.Add(kv.Key);
            foreach (var k in deadNames)
                byName.Remove(k);
        }
#endif
    }
}
