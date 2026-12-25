// MANUAL (edit layer, ours): the Pokemon of the timeline scenes - evolution, hatching, trade, Hall of Fame, Mystery Gift.
// All five have TimeLineBinder.Bind make their models. A species from another game has a stand-in there (Ditto's prefab), and nothing
// put its own model on it: Cufant evolved into Copperajah as Ditto. After Bind each one gets its model, which follows the scene's
// animations. The scenes are made for models the game's table scales to a similar size on screen (MenuScale: Pikachu 2.4, Wailord 0.24).
// An imported species has no such value, so the size follows the same curve from its measured body.
// The Hall of Fame sets the table's scale again later (ChangePokeMenuScale): the second hook puts ours back.
using System.Collections.Generic;
using UnityEngine;

namespace Dpr.SubContents
{
    internal static class patch_TimeLineBinder_m218
    {
        static readonly Dictionary<Transform, float> s_scales = new Dictionary<Transform, float>();

        // about 1.2 for a body of 0.5 m, 2.0 for 2.5 m and 3.3 for 14.5 m, as the game's own species come out
        static float OnScreen(float body) => 1.5f * Mathf.Pow(body, .3f);

        public static void Bound__m218(TimeLineBinder self)
        {
            s_scales.Clear();
            if (!global::ZukanFormEx.Active) return;
            foreach (var bound in self.BindAssets)
            {
                if (bound.catalog == null || bound.parent == null) continue;
                var entity = bound.parent.GetComponentInChildren<global::BattlePokemonEntity>(true);
                if (entity == null) continue;
                int species = (int)bound.catalog.MonsNo, form = bound.catalog.FormNo;
                if (global::PcPlatform.PcMods.ModFilePath($"NatDex/Models/{species}_{form}.ref") == null) continue;
                bool rare = bound.pokeParam != null ? bound.pokeParam.IsRare() : bound.catalog.Rare;
                bool female = (bound.pokeParam != null ? bound.pokeParam.GetSex() : bound.catalog.Sex) == global::Pml.Sex.FEMALE;
                float standIn = 0f;
                foreach (var skin in entity.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (skin.sharedMesh != null)
                    {
                        var size = skin.sharedMesh.bounds.size;
                        standIn = Mathf.Max(standIn, Mathf.Max(size.x, Mathf.Max(size.y, size.z)));
                    }
                var place = entity.transform;
                global::PcPlatform.PcBattleModel.AttachView(entity.gameObject, species, form, rare, female, (ratio, low, high) =>
                {
                    if (!place || ratio <= 0f || standIn <= 0f) return;
                    float body = standIn / ratio;
                    s_scales[place] = OnScreen(body) / body;
                    place.localScale = Vector3.one * s_scales[place];
                }, () => Follow(entity));
            }
        }

        // what the scene plays on its Pokemon, and its tint: an evolving one turns glowing white (TimeLineMotion.AddColor)
        static int Follow(global::BattlePokemonEntity entity)
        {
            if (!entity) return 0;
            var tint = entity.FixMultiplierColor;
            foreach (var model in entity.GetComponents<global::PcPlatform.PcBattleModel>())
                if (model.enabled) model.SetMoveMultiplier(tint == Color.white ? null : tint);
            return entity.GetAnimationPlayer().currentIndex;
        }

        public static void Menu__m218(TimeLineBinder self)
        {
            foreach (var scale in s_scales)
                if (scale.Key) scale.Key.localScale = Vector3.one * scale.Value;
        }
    }
}
