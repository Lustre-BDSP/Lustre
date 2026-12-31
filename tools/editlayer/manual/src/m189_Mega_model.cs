// PC platform layer: leave battle state and timing on the original entity.
namespace Dpr.Battle.View.Objects
{
    internal static class patch_BOPokemon_m189
    {
        public static void Model__m189(BOPokemon self)
        {
            global::PcPlatform.PcBattleModel.Detach(self.gameObject);
            if (self.Param == null) return;
            global::NatDex.patch_Missing_m263.Model__m263(self);
            var core = global::Dpr.Battle.View.BattleViewCore.Instance;
            if (global::Mega.MegaOptions.On && core != null)
                global::PcPlatform.PcPrimalWeather.Watch(core.gameObject, () =>
                {
                    var view = core.ViewSystem as global::Dpr.Battle.Logic.BattleViewBase;
                    var field = view?.m_pMainModule?.m_battleEnvForClient?.m_fieldStatus;
                    return field == null ? 0 : (int)field.GetWeather();
                });
            var pokemon = self.Param;
            int species = (int)pokemon.GetMonsNo(), form = pokemon.GetFormNo();
            bool mega = global::Mega.MegaOptions.On && global::Mega.MegaTable.IsGimmickForm(species, form, true);
            if (!mega && !global::ZukanFormEx.Active)
            {
                global::PcPlatform.PcBattleFraming.Watch(self.gameObject);
                return;
            }
            global::PcPlatform.PcBattleModel.Attach(self.gameObject, species, form, pokemon.IsRare(), pokemon.GetSex() == global::Pml.Sex.FEMALE,
                () => (int)self.CurrentAnimationState, !mega, global::PlayerWork.isContest || global::PlayerWork.isSealPreview);
        }
    }
}
