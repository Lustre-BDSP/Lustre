#if !SWITCH
// PC platform layer: the field characters' drawn size.
//
// settings.ini `player_scale = 0.9` / `npc_scale = 1.1` (0.5 .. 1.5, default 1 = as the models are). Full-size model mods
// (Dechibified Platinum) made the protagonists too big next to the NPCs, tables and counters, and their author left the scale
// to the community (its Nexus bug reports, 2025-10); this lets a player set it. Only the model is scaled: each variation's root
// (on foot, the bicycle, the surf and fly mounts - a mount scales with its rider) under the entity, so position, collision,
// the camera and the shadow's place stay the game's. Called from FieldCharacterEntity.OnLateUpdate.
using System.Runtime.CompilerServices;
using UnityEngine;

namespace PcPlatform
{
    public static class PcCharScale
    {
        sealed class Authored { public Vector3 Scale; }
        sealed class Found { public Transform Origin; }
        static readonly ConditionalWeakTable<FieldCharacterEntity, Found> found = new ConditionalWeakTable<FieldCharacterEntity, Found>();

        static readonly ConditionalWeakTable<Transform, Authored> authored = new ConditionalWeakTable<Transform, Authored>();
        static bool read;
        static float player = 1f, npc = 1f;

        public static float Player { get { Read(); return player; } }
        public static float Npc { get { Read(); return npc; } }

        static void Read()
        {
            if (read) return;
            read = true;
            player = Get("player_scale");
            npc = Get("npc_scale");
            if (player != 1f || npc != 1f)
                UnityEngine.Debug.Log($"[PcCharScale] field characters drawn at: player x{player}, others x{npc} (settings.ini player_scale / npc_scale)");
        }

        static float Get(string key)
        {
            string v = PcSettingsIni.Get(key);
            if (string.IsNullOrEmpty(v) || !float.TryParse(v.Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float f) || float.IsNaN(f))
                return 1f;
            return Mathf.Clamp(f, 0.5f, 1.5f);
        }

        /// <summary>Sets a field character's model root to its authored scale times the setting (nothing at the default 1).</summary>
        public static void Apply(FieldCharacterEntity entity, Transform root)
        {
            if (entity == null) return;
            float s = entity is FieldPlayerEntity ? Player : Npc;
            if (s == 1f) return;
            if (root == null || root == entity.transform)            // (variation.root left empty: the skeleton's root, its skin follows)
            {
                var box = found.GetValue(entity, _ => new Found());
                if (box.Origin == null || !box.Origin.gameObject.activeInHierarchy)   // (first time, or another variation now)
                    box.Origin = PcNpcWalk.Find(entity.transform, "Origin", t => t.Find("Waist") != null && t.gameObject.activeInHierarchy);
                root = box.Origin;
            }
            if (root == null || root == entity.transform) return;
            var a = authored.GetValue(root, r => new Authored { Scale = r.localScale });
            root.localScale = a.Scale * s;
        }
    }
}
#endif
