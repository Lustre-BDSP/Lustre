// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.Demo.Demo_PoffinEat.Enter (iterator), written only from
// the clean-room batch 10 spec and its interface.
// Ours (PC_UNLOCKED_FPS): the 10-frame wait counts 30 Hz logic ticks (PcPlatform.PcFrameClock.Ticks).

namespace Dpr.Demo
{
    public partial class Demo_PoffinEat
    {
        /// <summary>Set-up phase of the Poffin-eating demo: loads background, Pokemon, Poffin and effect, places the Pokemon, then starts eating.</summary>
        public override global::System.Collections.IEnumerator Enter()
        {
            // Move the demo scene out of the way.
            global::UnityEngine.Transform managerTransform = manager.transform;
            managerTransform.position = managerTransform.position + global::UnityEngine.Vector3.one * 100f;

            // 2-3. Background and Pokemon assets.
            yield return LoadBackGround(null, true);
            yield return LoadPokeAsset(pokePara, false, false, true);

            // Poffin model.
            string poffinPath = global::PcPlatform.PcGameText.Lit(17362) + poffin.MstID.ToString("00");
            string poffinAssetName = global::Dpr.SubContents.Utils.GetAssetNamebyPath(poffinPath);
            yield return global::Dpr.SubContents.Utils.LoadAsset(
                poffinPath,
                (global::UnityEngine.Object loaded) =>
                {
                    // Shipped quirk: several objects with the same name each assign; the last one wins.
                    if (loaded.name == poffinAssetName)
                    {
                        Poffin3D = global::UnityEngine.Object.Instantiate(loaded) as global::UnityEngine.GameObject;
                    }
                },
                false, true, 0);

            // Background effect.
            yield return global::Dpr.SubContents.Utils.LoadEffect(
                global::EffectFieldID.EF_F_BG_POFIN001_01,
                (global::Effect.EffectData effectData) =>
                {
                    bgEff = effectData;
                    global::Effect.EffectManager.Instance.Play(
                        bgEff, global::UnityEngine.Vector3.zero, global::UnityEngine.Quaternion.identity, parent, null);
                });

            // Pokemon model.
            global::XLSXContent.PokemonInfo.SheetCatalog catalog = global::Dpr.SubContents.Utils.GetPokemonCatalog(pokePara);
            global::UnityEngine.GameObject pokeObject =
                global::UnityEngine.Object.Instantiate(PokeAssets[catalog.UniqueID], parent) as global::UnityEngine.GameObject;
            pokeObject.SetActive(true);

            global::DemoPokeHeightAutoAdjuster heightAdjuster = pokeObject.AddComponent<global::DemoPokeHeightAutoAdjuster>();
            heightAdjuster.defaultPos = parent.position + global::UnityEngine.Vector3.down;
            heightAdjuster.heightLimit = 1.8f;

            global::Dpr.PatcheelPattern patcheelPattern = pokeObject.GetComponent<global::Dpr.PatcheelPattern>();
            if (patcheelPattern != null)
            {
                patcheelPattern.SetPattern(pokePara.GetPersonalRnd());
            }

            pokeEntity = pokeObject.GetComponent<global::FieldPokemonEntity>();
            pokeObject.transform.Find(global::PcPlatform.PcGameText.Lit(12978)).gameObject.AddComponent<global::Dpr.FureaiHiroba.MoveHosei>();

            // One frame.
            yield return null;

            // Animation (32 first, 0 as fallback), culling and menu scale.
            global::AnimationPlayer animationPlayer = pokeEntity.GetAnimationPlayer();
            animationPlayer.Play(global::Dpr.SubContents.Utils.GetExistAnim(animationPlayer, new int[] { 32, 0 }), 0f, 0f);
            pokeObject.GetComponent<global::UnityEngine.Animator>().cullingMode = global::UnityEngine.AnimatorCullingMode.AlwaysAnimate;
            pokeObject.transform.localScale =
                pokeObject.transform.localScale * global::Dpr.SubContents.Utils.GetPokemonCatalog(pokePara).MenuScale;

            // Ten frames (shipped 30 Hz frames).
            int waitCount = 10;
            while (waitCount > 0)
            {
#if PC_UNLOCKED_FPS
                // Ours: lower by the 30 Hz logic ticks of this rendered frame (0, 1 or more).
                waitCount -= global::PcPlatform.PcFrameClock.Ticks;
#else
                waitCount--;
#endif
                yield return null;
            }

            // Curve, camera, eating calculation.
            CreateCurvePoint(pokeObject);
            cam.fieldOfView = 30f;
            cam.transform.localPosition = new global::UnityEngine.Vector3(0f, 0f, 6f);
            Calc_EatPoffin();
        }
    }
}
