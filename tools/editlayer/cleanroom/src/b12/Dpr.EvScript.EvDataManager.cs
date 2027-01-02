// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.EvScript.EvDataManager.EvCmdAddPokemonUI() and EvCmdNameInPoke(), written only from
// the clean-room batch 12 spec, .EvCmdNameInPoke.spec.md and its interface.
// Ours parts (Luminescent mode, randomizer gift option) are compiled only without SWITCH (#if !SWITCH); with SWITCH defined the
// methods are the game's. Source lambdas are written inline; the compiler generates their closure / cache types.

namespace Dpr.EvScript
{
    public partial class EvDataManager
    {
        /// <summary>_ADD_POKEMON_UI: gives a Pokemon made from the script arguments and shows the register window until it completes.</summary>
        private bool EvCmdAddPokemonUI()
        {
            if (_azukariyaSequence == 0)
            {
                global::Dpr.UI.UIZukanRegister window = global::Dpr.UI.UIManager.Instance
                    .CreateUIWindow<global::Dpr.UI.UIZukanRegister>(global::UIWindowID.ZUKAN_REGISTER);

                window.OnComplete += result =>
                {
                    // Argument 4 (raw data = work index) is read when the window completes; the result value is ignored.
                    global::FlagWork.SetWork((global::Dpr.EvScript.EvWork.WORK_INDEX)_evArg[4].data, 0);
                    _azukariyaSequence = -1;
                };

                int monsNo = GetArgInt(_evArg[1]);
                ushort level = unchecked((ushort)GetArgInt(_evArg[2]));
                ushort itemNo = unchecked((ushort)GetArgInt(_evArg[3]));

#if !SWITCH
                // Ours (Luminescent mode): the mod's scripts may pass a form number as a seventh argument.
                global::Pml.PokePara.InitialSpec spec = global::Lumi.LumiMode.On
                    ? global::Lumi.ItemsUI.FormAdd_InitialSpec_ctor(_evArg)
                    : new global::Pml.PokePara.InitialSpec();

                // Ours (randomizer gift option): scripted gifts are randomized, revived fossils are not.
                if (!KasekiFukugenTable.ContainsValue((global::Pml.MonsNo)monsNo))
                {
                    int giftMonsNo = global::PcRandomizer.Gift(monsNo, (int)global::PlayerWork.zoneID);
                    if (giftMonsNo != monsNo)
                    {
                        monsNo = giftMonsNo;
                        spec.formno = 0; // the replacement comes in its base form (also over a Lumi form)
                    }
                }
#else
                global::Pml.PokePara.InitialSpec spec = new global::Pml.PokePara.InitialSpec();
#endif

                spec.monsno = (global::Pml.MonsNo)monsNo;
                spec.level = level;
                if (_evArg.Length > 5)
                {
                    spec.talentVNum = unchecked((byte)GetArgInt(_evArg[5]));
                }

                global::Lumi.ShinyOdds.Give();         // ours: the rarer steps of the option "Shiny odds" leave gifts alone
                global::Pml.PokePara.PokemonParam pokemonParam = new global::Pml.PokePara.PokemonParam(spec);
                global::Lumi.ShinyOdds.Given();
                if (itemNo != 0)
                {
                    pokemonParam.SetItem(itemNo);
                }

                global::poketool.poke_memo.poketool_poke_memo.SetFromCapture(pokemonParam, in global::PlayerWork.playerStatus,
                    global::PlayerWork.zoneID);

                if (global::FlagWork.GetWork(global::Dpr.EvScript.EvWork.WORK_INDEX.WK_SCENE_KASEKI_MONSNO) == monsNo)
                {
                    global::PlayerWork.playReportDataRef.fossil_restore++;
                }

                window.Open(pokemonParam, false);
                _azukariyaSequence = 1;
            }

            return _azukariyaSequence < 0;
        }

        /// <summary>_NAMEIN_POKE: opens the software keyboard to nickname a party or box Pokemon and waits until it closes.</summary>
        private bool EvCmdNameInPoke()
        {
            if (_softwareKeyboardSubState != 0)
            {
                return false;
            }

            _softwareKeyboardSubState = 1;
            int slotIndex = GetArgInt(_evArg[1]);
            int trayIndex = GetArgInt(_evArg[2]);
            global::Pml.PokePara.PokemonParam pokemonParam = GetPokemonParam(trayIndex, slotIndex);

            string messageLabel;
            switch (pokemonParam.GetSex())
            {
                case global::Pml.Sex.MALE:
                    messageLabel = global::PcPlatform.PcGameText.Lit(12919);
                    break;
                case global::Pml.Sex.FEMALE:
                    messageLabel = global::PcPlatform.PcGameText.Lit(12920);
                    break;
                default:
                    messageLabel = global::PcPlatform.PcGameText.Lit(12921);
                    break;
            }

            string headerText = global::Dpr.UI.SoftwareKeyboard.GetMessageText(messageLabel);

            global::Dpr.UI.SoftwareKeyboard.Param param = new global::Dpr.UI.SoftwareKeyboard.Param();
            param.text = "";
            param.textMinLength = 1;
            param.textMaxLength = global::Dpr.UI.SoftwareKeyboard.LanguageMaxLength(6);
            param.headerText = headerText;
            param.subText = null;
            param.guideText = null;
            param.okText = null;
            param.invalidCharFlag = global::Dpr.UI.SoftwareKeyboard.InvalidChar.AtMark;

            global::Dpr.UI.SoftwareKeyboard.Open(param,
                (resultText, errorState) => global::Dpr.UI.SoftwareKeyboard.InputCheck(resultText, errorState),
                (isSuccess, resultText) =>
                {
                    if (isSuccess)
                    {
#if !SWITCH
                        if (global::Lumi.LumiMode.On)
                        {
                            // Ours (Luminescent mode): a nickname equal to the species name counts as no nickname.
                            global::Lumi.PartyUI.DisplayClass772_0_EvCmdNameInPoke_b__1(pokemonParam, isSuccess, resultText, true);
                        }
                        else
                        {
                            pokemonParam.SetNickName(resultText);
                        }
#else
                        pokemonParam.SetNickName(resultText);
#endif
                        if (trayIndex >= 0)
                        {
                            // A box Pokemon is a copy: write it back.
                            global::Dpr.Box.BoxPokemonWork.UpdatePokemon(pokemonParam, trayIndex, slotIndex);
                        }
                    }

                    // Argument 3 (raw data = work index) is read when the keyboard completes.
                    SetWork(_evArg[3].data, (!isSuccess || string.IsNullOrEmpty(resultText)) ? 1 : 0);
                    _softwareKeyboardSubState = 0;
                });

            return _softwareKeyboardSubState == 0;
        }
    }
}
