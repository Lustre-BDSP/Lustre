// PC platform layer: a displayed battler can swap its local skin in place.
using Dpr.Battle.Logic;
using PcPlatform;
using Mega;
using CameraState = Dpr.SequenceEditor.SequenceCameraSystem.CameraStateType;

namespace Dpr.Battle.View.Systems
{
    internal static class patch_BattleViewSystem_m190
    {
        // Use a view-local state so neither a switch nor a new battle can inherit a pending completion.
        const int LocalChange = 19001;

        public static bool Start__m190(BattleViewSystem self, BtlvPos position)
        {
            if (!MegaOptions.On)
                return false;
            var source = self.GetViewSrcData(position);
            var model = self.GetPokeModel(position);
            if (source == null || model == null || !model.IsDisp) return false;
            int species = (int)source.GetMonsNo(), form = source.GetFormNo();
            bool bond = species == 658 && form == 2 && PcMods.HasModFile("NatDex/Models/658_2.ref");
            if (!bond && !MegaTable.IsGimmickForm(species, form, true)) return false;
            var mode = MegaOptions.Presentation(self.GetMainModule());
            bool rare = source.IsRare(), female = source.GetSex() == global::Pml.Sex.FEMALE;
            void Change()
            {
                PcBattleModel.Detach(model.gameObject);
                PcBattleModel.Attach(model.gameObject, species, form, rare, female, () => (int)model.CurrentAnimationState, bond);
            }
            if (mode == MegaOptions.Anim.Off) Change();
            // The new form's model files, parsed on a worker thread while the scene plays up to its change (PcPrewarm).
            else PcBattleModel.Prefetch(species, form, rare, female, bond);
            if (mode != MegaOptions.Anim.Off && !PcMegaSequence.Begin(model.gameObject, species, form, mode == MegaOptions.Anim.Short, Change,
                    !bond && species is not (382 or 383) ? self.GetTrainerModel(position)?.gameObject : null))
                return false;
            if (mode != MegaOptions.Anim.Off)
            {
                var camera = self.GetCameraSystem()?.GetBattleCamera(CameraState.Main);
                var playback = model.gameObject.GetComponent<PcMegaSequence>();
                var effects = camera ? camera.GetPostEffects() : null;
                if (effects != null && playback)
                {
                    PfxParam saved = default;
                    bool active = false;
                    playback.Post = (blur, pixels, center) =>
                    {
                        if (!camera) return;
                        bool apply = blur > 0 || pixels > 0;
                        if (!active && !apply) return;
                        var p = effects.GetPfxParam();
                        if (!active) saved = p;
                        active = apply;
                        p.isRadialBlurEnabled = blur > 0 || saved.isRadialBlurEnabled;
                        p.radialBlurCenter = blur > 0 ? center : saved.radialBlurCenter;
                        // The battle pass steps once per sample from the original
                        // pixel. Spread the authored radius over the full kernel.
                        const int samples = 16;
                        p.radialBlurIntensity = blur > 0 ? blur / (samples - 1) : saved.radialBlurIntensity;
                        p.radialBlurNumSamples = blur > 0 ? samples : saved.radialBlurNumSamples;
                        p.isChromaticAberrationMagnificationEnabled = pixels > 0 || saved.isChromaticAberrationMagnificationEnabled;
                        // Four intervals across a half-screen radius, each
                        // scaled by 0.2 in the battle dispersion pass.
                        p.chromaticAberrationMagnificationDispersion = pixels > 0
                            ? new global::UnityEngine.Vector2(2.5f*pixels/global::UnityEngine.Screen.width,
                                2.5f*pixels/global::UnityEngine.Screen.height)
                            : saved.chromaticAberrationMagnificationDispersion;
                        effects.SetPfxParam(p, true);
                    };
                }
            }
            self.m_comTargetPoke[0] = position;
            self.m_subSequence = LocalChange;
            return true;
        }

        public static bool Wait__m190(BattleViewSystem self, out bool __result)
        {
            __result = false;
            if (self.m_subSequence != LocalChange)
            {
                // (the game's own form change loads a new model: a Terastallized battler's crystal goes on it as well)
                global::NatDex.TeraCommands.CrownNewModel(self, self.m_comTargetPoke[0]);
                return false;
            }
            var model = self.GetPokeModel(self.m_comTargetPoke[0]);
            if (model != null && model.gameObject.GetComponent<PcMegaSequence>()?.Busy == true) return true;     // (binding or playing)
            self.m_subSequence = 0;
            self.GetHUD().OnHUDEvent(HUDEventID.kPokeChangeEnd, self);
            __result = true;
            return true;
        }
    }
}
