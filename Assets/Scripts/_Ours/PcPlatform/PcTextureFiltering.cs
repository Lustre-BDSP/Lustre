#if !SWITCH
// PC platform layer: the Texture Filtering option (PcQualityOptions: Original / Trilinear / 4x / 8x / 16x).
//
// The game's textures are bilinear with anisotropy 1 (477/488 textures of two areas aniso 1, 481
// bilinear) and the quality level's anisotropicFiltering is Enable (per texture): on the slanted field camera and the battle floors
// the mip levels show as bands. Here:
//   trilinear     every bilinear, mipmapped texture the 3D scene draws is switched to trilinear as its renderer is first seen (a
//                 budgeted walk over the scene's renderers: a few hundred per frame, the list refreshed every 2 s - map areas and
//                 battle sets stream in), and put back when the option goes back to Original
//   anisotropy    QualitySettings.anisotropicFiltering = ForceEnable with Texture.SetGlobalAnisotropicFilteringLimits(n, 16): every
//                 texture at least n (4 / 8 / 16)
// Original = nothing of this runs (the quality setting and the textures stay as the game has them).
using System.Collections.Generic;
using UnityEngine;

namespace PcPlatform
{
    public static class PcTextureFiltering
    {
        static bool trilinear, hooked, changedAniso;
        static int aniso;
        static AnisotropicFiltering savedMode;

        public static void Set(bool trilinearOn, int anisotropy)
        {
            if (trilinearOn == trilinear && anisotropy == aniso)
                return;
            // anisotropy: the quality setting (saved the first time we change it, put back at Original)
            if (anisotropy > 0)
            {
                if (!changedAniso)
                {
                    savedMode = QualitySettings.anisotropicFiltering;
                    changedAniso = true;
                }
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
                Texture.SetGlobalAnisotropicFilteringLimits(anisotropy, 16);
            }
            else if (changedAniso)
            {
                QualitySettings.anisotropicFiltering = savedMode;
                Texture.SetGlobalAnisotropicFilteringLimits(1, 16);
                changedAniso = false;
            }
            aniso = anisotropy;
            trilinear = trilinearOn;
            if (trilinear && !hooked)
            {
                hooked = true;
                Application.onBeforeRender += Walk;
            }
            if (!trilinear)
                RestoreTextures();
            UnityEngine.Debug.Log("[PcPlatform] texture filtering: " + (trilinear ? "trilinear" : "original filter") + ", anisotropy "
                + (anisotropy > 0 ? anisotropy + "x (forced)" : "as the game sets it") + " (quality setting " + QualitySettings.anisotropicFiltering + ")");
        }

        // ---- trilinear: the renderers' textures ----------------------------------------------------------------------------------------
        const int PerFrame = 256;
        static readonly List<Renderer> pending = new List<Renderer>();
        static int next;
        static float refreshAt;
        // (by id, not by reference: a static reference would keep a streamed-out map's or battle set's materials and textures loaded)
        static readonly HashSet<EntityId> seenMaterials = new HashSet<EntityId>();
        static readonly Dictionary<EntityId, FilterMode> changed = new Dictionary<EntityId, FilterMode>();
        static readonly List<Material> mats = new List<Material>();
        static readonly List<int> texIds = new List<int>();
        static int logged;

        static void Walk()
        {
            if (!trilinear)
                return;
            if (next >= pending.Count && Time.realtimeSinceStartup >= refreshAt)
            {
                pending.Clear();
                pending.AddRange(Object.FindObjectsByType<Renderer>());
                next = 0;
                refreshAt = Time.realtimeSinceStartup + 2f;
                if (seenMaterials.Count > 20000)
                    seenMaterials.Clear();               // (materials of unloaded scenes: walked again if they come back - harmless)
            }
            int end = Mathf.Min(pending.Count, next + PerFrame);
            for (; next < end; next++)
            {
                var r = pending[next];
                if (r == null || r is ParticleSystemRenderer)
                    continue;
                r.GetSharedMaterials(mats);
                foreach (var m in mats)
                {
                    if (m == null || !seenMaterials.Add(m.GetEntityId()))
                        continue;
                    m.GetTexturePropertyNameIDs(texIds);
                    foreach (int id in texIds)
                    {
                        var t = m.GetTexture(id);
                        if (t == null || t.filterMode != FilterMode.Bilinear || t.mipmapCount <= 1 || t is RenderTexture || changed.ContainsKey(t.GetEntityId()))
                            continue;
                        changed[t.GetEntityId()] = t.filterMode;
                        t.filterMode = FilterMode.Trilinear;
                    }
                }
            }
            if (changed.Count >= logged + 500 || (logged == 0 && changed.Count > 0 && next >= pending.Count))
            {
                logged = changed.Count;
                UnityEngine.Debug.Log("[PcPlatform] texture filtering: " + changed.Count + " textures trilinear so far");
            }
        }

        static void RestoreTextures()
        {
            int n = 0;
            foreach (var kv in changed)
            {
                var t = Resources.EntityIdToObject(kv.Key) as Texture;     // (null: unloaded since - nothing to put back)
                if (t != null)
                {
                    t.filterMode = kv.Value;
                    n++;
                }
            }
            if (changed.Count > 0)
                UnityEngine.Debug.Log("[PcPlatform] texture filtering: " + n + " textures back to their own filter");
            changed.Clear();
            seenMaterials.Clear();
            pending.Clear();
            next = 0;
            logged = 0;
        }
    }
}
#endif
