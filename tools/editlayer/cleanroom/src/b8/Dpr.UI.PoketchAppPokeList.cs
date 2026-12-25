// Clean-room implementation of Dpr.UI.PoketchAppPokeList.OnUpdateControl(bool, PoketchButton, PoketchWindow.TouchState) and
// .SetPokeIcons(), written only from the clean-room batch 8 spec,
// the clean-room batch 8 spec and its interface.

namespace Dpr.UI
{
    public partial class PoketchAppPokeList
    {
        /// <summary>
        /// One frame of the watch's party list: a touched Pokemon cries, and shakes for as long as it is held.
        /// </summary>
        protected override void OnUpdateControl(bool isAppControlEnable = false, global::Dpr.UI.PoketchButton targetButton = null, global::Dpr.UI.PoketchWindow.TouchState state = 0)
        {
            var touched = targetButton as global::Dpr.UI.PoketchPokeListButton;
            bool isShaking = false;

            if (touched != null)
            {
                global::Pml.PokePara.PokemonParam pokemon = touched.PokeParam;
                switch (state)
                {
                    case global::Dpr.UI.PoketchWindow.TouchState.Push when pokemon == null:
                        global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.S_FI302, null);
                        break;

                    case global::Dpr.UI.PoketchWindow.TouchState.Touch when pokemon != null && LooksWellOnWatch(touched):
                        _poketchInstance.PlayPokemonVoice(pokemon.GetMonsNo(), pokemon.GetFormNo());
                        isShaking = true;
                        break;

                    // Sliding onto a Pokemon with the finger down does not start it.
                    case global::Dpr.UI.PoketchWindow.TouchState.Hold when pokemon != null:
                        isShaking = _selecteButton == touched;
                        break;
                }
            }

            PassVibrationTo(isShaking ? touched : null);
        }

        /// <summary>No egg, and some HP left on the bar. The bar counts because it is what the player sees.</summary>
        private static bool LooksWellOnWatch(global::Dpr.UI.PoketchPokeListButton button)
        {
            return !button.PokeParam.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG) && button.HpGauge.value > 0f;
        }

        /// <summary>Makes the given button the only one that shakes; null for none.</summary>
        private void PassVibrationTo(global::Dpr.UI.PoketchPokeListButton button)
        {
            if (_selecteButton != button)
            {
                if (_selecteButton != null)
                    _selecteButton.StopVibration();
                if (button != null)
                    button.SetVibration();
            }

            // Also when both count as null: this drops a destroyed button.
            _selecteButton = button;
        }

        /// <summary>Refreshes the party slot buttons (all but the last): shown state, icon, item mark, HP bar, tint.</summary>
        private void SetPokeIcons()
        {
            _zoneId = global::FieldManager.Instance.zoneID;

            uint memberCount = global::PlayerWork.playerParty.GetMemberCount();
            for (int i = 0; i < Buttons.Length - 1; i++)
            {
                if ((uint)i < memberCount)
                {
                    global::Pml.PokePara.PokemonParam member = global::PlayerWork.playerParty.GetMemberPointerConst((uint)i);
                    global::Dpr.UI.PoketchPokeListButton button = Buttons[i] as global::Dpr.UI.PoketchPokeListButton;
                    global::ExtensionMethods.SetActive(button, true);
                    button.PokeParam = member;
                    button.PokeIcon.Load(member, -1, -1);
                    global::ExtensionMethods.SetActive(button.ItemIcon, member.GetItem() != 0);

                    uint hp;
                    uint maxHp;
                    if (member.IsEgg(global::Pml.PokePara.EggCheckType.ONLY_ILLEGAL_EGG))
                    {
                        hp = 1;
                        maxHp = 1;
                    }
                    else
                    {
                        hp = member.GetHp();
                        maxHp = member.GetMaxHp();
                    }
                    button.HpGauge.minValue = 0f;
                    button.HpGauge.maxValue = (float)maxHp;
                    button.HpGauge.value = (float)hp;

                    // Shipped mapping: healthy = grey scale, sick or fainted = solid colour.
                    if (member.GetSick() == global::Pml.PokePara.Sick.NONE && hp != 0)
                    {
                        button.MonsIcon.material = _matGrayScale;
                    }
                    else
                    {
                        button.MonsIcon.material = _matSolidColor;
                    }
                }
                else
                {
                    global::ExtensionMethods.SetActive(Buttons[i], false);
                }
            }
        }
    }
}
