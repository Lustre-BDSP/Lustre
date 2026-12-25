// Clean-room implementation of Dpr.UI.PokemonStatusPanelAbility.Setup(PokemonParam), written only from
// the clean-room batch 4 spec and its interface.

namespace Dpr.UI
{
    public partial class PokemonStatusPanelAbility
    {
        /// <summary>Summary "ability/stats" page: key guide, three radar charts, value texts and the ability texts.</summary>
        public override void Setup(global::Pml.PokePara.PokemonParam pokemonParam)
        {
            // Key guide.
            Keyguide keyguide = UIManager.Instance.GetKeyguide(null, true);
            Keyguide.Param keyguideParam = new Keyguide.Param();
            if (statusParam.training != null)
            {
                keyguideParam.itemParams.Add(new KeyguideItem.Param { keyguideId = KeyguideID.TRAINING_DECIDE });
                keyguideParam.itemParams.Add(new KeyguideItem.Param { keyguideId = KeyguideID.TRAINING_BACK });
            }
            else
            {
                keyguideParam.itemParams.Add(new KeyguideItem.Param { keyguideId = KeyguideID.STATUS_ABILITY_BACK });
            }

            keyguide.Setup(keyguideParam);

            // No null checks on the delegates.
            onChangeMemberSelectArrow.Invoke(true);
            onChangeAbuttonGuide.Invoke(false, null, null);

            PlayEffortEffects(pokemonParam);

            // Same Pokemon (reference): charts and texts are not rebuilt.
            if (ReferenceEquals(_pokemonParam, pokemonParam))
            {
                return;
            }

            // Base behaviour: remember the Pokemon shown.
            base.Setup(pokemonParam);

            SelectRaderChartIndex(_selectRaderChartIndex, true);

            // Radar charts 0, 1, 2.
            RaderChart.Param abilityParam = new RaderChart.Param();
            abilityParam.isSetColor = true;
            abilityParam.color = _raderColors[0];
            abilityParam.values = new float[(int)global::Pml.PokePara.PowerID.NUM];
            for (int i = 0; i < abilityParam.values.Length; i++)
            {
                abilityParam.values[i] = GetAbilityRaderValue(pokemonParam.GetPower(_powerIdMap[i]));
            }

            _raders[0].Setup(abilityParam);

            RaderChart.Param basicParam = new RaderChart.Param();
            basicParam.isSetColor = true;
            basicParam.color = _raderColors[1];
            basicParam.values = new float[(int)global::Pml.PokePara.PowerID.NUM];
            for (int i = 0; i < basicParam.values.Length; i++)
            {
                global::Pml.PokePara.PowerID powerId = _powerIdMap[i];
                basicParam.values[i] = GetBasicAndTalentRaderValue(pokemonParam.GetBasicPower(powerId) + pokemonParam.GetTalentPower(powerId));
            }

            _raders[1].Setup(basicParam);

            RaderChart.Param effortParam = new RaderChart.Param();
            effortParam.isSetColor = true;
            effortParam.values = new float[(int)global::Pml.PokePara.PowerID.NUM];
            uint effortTotal = 0;
            for (int i = 0; i < effortParam.values.Length; i++)
            {
                uint effort = pokemonParam.GetEffortPower(_powerIdMap[i]);
                effortParam.values[i] = GetEfforttRaderValue(effort);
                effortTotal += effort;
            }

            // EV total cap 510.
            effortParam.color = effortTotal >= 510 ? _raderColors[3] : _raderColors[2];
            _raders[2].Setup(effortParam);

            // Value texts; the callbacks capture the argument, and each loop callback its own index.
            _chartItems[0].text.SetFormattedText(() =>
            {
                global::Dpr.Message.MessageWordSetHelper.SetDigitWord(0, (int)pokemonParam.GetHp());
                global::Dpr.Message.MessageWordSetHelper.SetDigitWord(1, (int)pokemonParam.GetMaxHp());
            }, null, null);

            for (int i = 1; i < 6; i++)
            {
                int index = i;
                _chartItems[i].text.SetFormattedText(() =>
                {
                    global::Dpr.Message.MessageWordSetHelper.SetDigitWord(0, (int)pokemonParam.GetPower(_powerIdMap[index]));
                }, null, null);
                SetupUpDownState(_chartItems[i], _powerIdMap[i]);
            }

            // Ability, read once and captured by value.
            global::Pml.TokuseiNo tokuseiNo = pokemonParam.GetTokuseiNo();
            _tokuseiName.SetFormattedText(() => global::Dpr.Message.MessageWordSetHelper.SetTokuseiWord(0, tokuseiNo), null, null);
            _tokuseiDescription.SetupMessage(null, (int)tokuseiNo);
        }
    }
}
