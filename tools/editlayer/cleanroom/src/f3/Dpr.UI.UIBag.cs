// Clean-room implementation of Dpr.UI.UIBag.Lumi_UseWazaMachineNoBreak(PokemonParam, WazaNo), written only from
// the clean-room fast 3 spec and its interface.
// OUR member (Luminescent "reusetm": TMs are not used up); compiled only outside the Switch build.

namespace Dpr.UI
{
    public partial class UIBag
    {
#if !SWITCH
        /// <summary>
        /// Reusable-TM version of UseWazaMachine's "compatible, move not yet known" branch: one question, then teach;
        /// the learn results close with nothing, so the TM is not consumed and the party selection stays open.
        /// </summary>
        private void Lumi_UseWazaMachineNoBreak(global::Pml.PokePara.PokemonParam pokeParam, global::Pml.WazaNo wazaNo)
        {
            // Only the bag's first question; the word buffers are left as the caller left them.
            msgWindowController.OpenMsgWindow(global::Dpr.UI.UIMsgWindowController.MessageFileType.Bag,
                QuestionUseWazaMachine1MessageLabel, true, false, null, () =>
                {
                    // The "break" questions are skipped: SkipTMBreak answers 0 (yes) at once.
                    global::Lumi.ItemsUI.SkipTMBreak((int selectIndex) =>
                    {
                        // The pack's stub does nothing; the window is already closed here (kept as today).
                        global::Lumi.ItemsUI.Dpr_UI_UIMsgWindowController_CloseMsgWindow(msgWindowController);

                        if (selectIndex != 0)
                        {
                            // Never reached today (the answer is always yes).
                            GetUseItemToNothingAction().Invoke();
                            return;
                        }

                        for (byte slot = 0; slot < 4; slot++)
                        {
                            if (pokeParam.GetWazaNo(slot) != global::Pml.WazaNo.NULL)
                            {
                                continue;
                            }

                            // First empty slot: learn directly.
                            pokeParam.SetWaza(slot, wazaNo);
                            global::PlayerWork.playReportDataRef.use_skill_record++;
                            global::Dpr.Message.MessageWordSetHelper.SetPokemonNickNameWord(0, pokeParam, true);
                            global::Dpr.Message.MessageWordSetHelper.SetWazaNameWord(1, wazaNo);
                            // Ours: empty close callback (the game ends the item use and consumes the TM here).
                            msgWindowController.OpenMsgWindow(global::Dpr.UI.UIMsgWindowController.MessageFileType.Bag,
                                ResultLearnWazaMessageLabel, true, false, null, () => { });
                            return;
                        }

                        // All four slots taken: let the player pick a move to forget.
                        ShowWazaOboeWindow(pokeParam, wazaNo, (global::Pml.WazaNo learnWazaNo, global::Pml.WazaNo forgetWazaNo) =>
                        {
                            if (learnWazaNo == global::Pml.WazaNo.NULL)
                            {
                                // Gave up: same as the game.
                                global::Dpr.Message.MessageWordSetHelper.SetPokemonNickNameWord(0, pokeParam, true);
                                global::Dpr.Message.MessageWordSetHelper.SetWazaNameWord(1, wazaNo);
                                msgWindowController.OpenMsgWindow(global::Dpr.UI.UIMsgWindowController.MessageFileType.Bag,
                                    ResultNotLearnWazaMessageLabel, true, false, null, EndSelectPokemonParty);
                                return;
                            }

                            byte forgetIndex = pokeParam.GetWazaIndex(forgetWazaNo);
                            pokeParam.SetWaza(forgetIndex, learnWazaNo);
                            global::PlayerWork.playReportDataRef.use_skill_record++;
                            global::Dpr.Message.MessageWordSetHelper.SetPokemonNickNameWord(0, pokeParam, true);
                            global::Dpr.Message.MessageWordSetHelper.SetWazaNameWord(1, forgetWazaNo);
                            global::Dpr.Message.MessageWordSetHelper.SetWazaNameWord(2, learnWazaNo);
                            // Ours: empty close callback (the game ends the item use and consumes the TM here).
                            msgWindowController.OpenMsgWindow(global::Dpr.UI.UIMsgWindowController.MessageFileType.Bag,
                                ResultUnlernToLearnWazaMessageLabel, true, false, null, () => { });
                        });
                    });
                });
        }
#endif
    }
}
