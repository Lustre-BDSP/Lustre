// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.UI.UIContestPhoto.LoadWazaFx(), written only from
// the clean-room batch 8 spec and its interface.
// The two predicates are inline lambdas (the compiler makes <>c__DisplayClass50_0 / 50_1).

namespace Dpr.UI
{
    public partial class UIContestPhoto
    {
        /// <summary>Shows the cached move effects of the selected category, or loads those visible at the photographed frame.</summary>
        private void LoadWazaFx()
        {
            if (_photoData.seqType != 1)
            {
                return;
            }

            if (_wazaEffectsTable == null)
            {
                _wazaEffectsTable = new global::System.Collections.Generic.Dictionary<int,
                    global::System.Collections.Generic.List<global::Dpr.UI.UIContestPhoto.PhotoWazaEffect>>();
            }

            int key = (int)_selectCategoryID;
            if (_wazaEffectsTable.ContainsKey(key))
            {
                foreach (global::Dpr.UI.UIContestPhoto.PhotoWazaEffect effect in _wazaEffectsTable[key])
                {
                    effect.Show();
                }
                return;
            }

            // Registered before loading: a category whose effects all fail still counts as loaded.
            _wazaEffectsTable.Add(key, new global::System.Collections.Generic.List<global::Dpr.UI.UIContestPhoto.PhotoWazaEffect>());

            global::System.Collections.Generic.List<global::Dpr.SequenceEditor.CommandParam> commands =
                _iPtrSequenceSystem.FindCommands(global::Dpr.SequenceEditor.CommandNo.ParticleCreate);
            global::XLSXContent.EffectDatabase.SheetBattleEffectData[] sheets =
                global::Effect.EffectManager.Instance.dbEffects.BattleEffectData;

            foreach (global::Dpr.SequenceEditor.CommandParam command in commands)
            {
                if (command.StartFrame > _photoData.seqFrame || command.EndFrame < _photoData.seqFrame)
                {
                    continue;
                }

                global::Dpr.SequenceEditor.ParticleCreate particle = command.Macro as global::Dpr.SequenceEditor.ParticleCreate;
                if (particle == null)
                {
                    continue;
                }

                string assetBundleName =
                    (global::PcPlatform.PcGameText.Lit(14948) + global::System.IO.Path.GetFileNameWithoutExtension(particle.file)).ToLower();
                global::XLSXContent.EffectDatabase.SheetBattleEffectData sheet =
                    global::System.Array.Find(sheets, x => x.AssetBundleName == assetBundleName);
                if (sheet == null)
                {
                    global::Dpr.Contest.ContestUtils.EmitLog(global::PcPlatform.PcGameText.Lit(17865) + assetBundleName, global::UnityEngine.LogType.Error);
                    continue;
                }

                // No match: the all-zero default value is used as is (shipped).
                global::DPData.CON_PHOTO_FX_DATA fxData = global::System.Array.Find(_photoData.fxDatas, x => x.groupNo == command.GroupNo);
                CreateEffectByFilePath(fxData, sheet);
            }
        }
    }
}
