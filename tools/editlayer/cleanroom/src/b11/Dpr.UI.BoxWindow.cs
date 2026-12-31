// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of six Dpr.UI.BoxWindow methods (whole-method replacements: the game's behaviour plus our edits),
// written only from the clean-room batch 11 spec and its interface
// BeginSwap, BeginRangeSwap, MoveRangeTrayByParty, OnContextMenu, SetupKeyguide, UpdatePlusMinusButton.
// Ours parts (Nuzlocke, Luminescent mode, PcJudgeOn) are compiled only without SWITCH (#if !SWITCH).
// Source lambdas are written inline; the compiler generates their closure / cache types.

using System.Collections.Generic;
using System.Linq;

namespace Dpr.UI
{
    public partial class BoxWindow
    {
        /// <summary>Drop of ONE carried Pokemon (or, in Item mode, a held item) on the slot under the cursor: picks the move / swap / item / team method.</summary>
        private void BeginSwap()
        {
            _input.inputEnabled = false;

            global::Dpr.UI.BoxWindow.NaviParam.ItemType fromType = (_fromNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).itemType;
            global::Dpr.UI.BoxWindow.NaviParam.ItemType toType = (_navigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).itemType;

            if (_displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Item)
            {
                if (GetNaviItem(_navigator).pokemonParam != null)
                {
                    // Shipped: the tray-index half is compared even when the target is a party slot; only matters with the identity test.
                    if (_navigator == _fromNavigator
                        && ((fromType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party && toType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
                            || _fromTrayIndex == _boxTray.Param.paramIndex))
                    {
                        RestoreSelect(false, true, true, null, null);
                        return;
                    }

                    // pokemonParam read again (GetNaviItem asked twice, as shipped).
                    if (GetNaviItem(_navigator).pokemonParam.GetItem() == 0)
                    {
                        MoveItem(_fromNavigator, _navigator);
                    }
                    else
                    {
                        SwapItem(_fromNavigator, _navigator);
                    }
                }
                else
                {
                    // Shipped: Item mode on an empty slot is refused with a beep.
                    global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_BEEP, null);
                    _input.inputEnabled = true;
                }
                return;
            }

            if (fromType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party || toType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
            {
#if !SWITCH
                // Ours (Nuzlocke): a refused box-to-party move has already shown its reason and put the carry back.
                if (_displayMode != global::Dpr.UI.BoxWindow.DisplayMode.Battle && NzWithdrawRefused(fromType, toType))
                {
                    return;
                }
#endif
                bool isBattle = _displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Battle;

                if (fromType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party && toType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
                {
                    if (isBattle)
                    {
                        BeginTeamPartyByParty(_fromNavigator, _navigator);
                    }
                    else
                    {
                        BeginPartyByParty(_fromNavigator, _navigator);
                    }
                }
                else if (toType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
                {
                    if (isBattle)
                    {
                        BeginRegistTeamByTray(_fromNavigator, _navigator);
                    }
                    else if (GetNaviItem(_navigator).pokemonParam == null)
                    {
                        MoveLastPartyByTray(_fromNavigator, _navigator);
                    }
                    else
                    {
                        SwapPartyByTray(_fromNavigator, _navigator);
                    }
                }
                else
                {
                    if (isBattle)
                    {
                        UnregistTeam(_fromNavigator);
                    }
                    else if (GetNaviItem(_navigator).pokemonParam == null)
                    {
                        MoveTrayByParty(_fromNavigator, _navigator);
                    }
                    else
                    {
                        SwapTrayByParty(_fromNavigator, _navigator);
                    }
                }
                return;
            }

            if (_displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Battle)
            {
                // Battle mode, tray to tray: refused (teams are not edited tray to tray).
                global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_BEEP, null);
                _input.inputEnabled = true;
            }
            else
            {
                // Any mode but Battle (in practice Arrangement; the never-set Num too, shipped).
                BeginTrayByTray(_navigator);
            }
        }

        /// <summary>Drop of a carried RANGE of Pokemon: picks the range method by from type, to type and display mode.</summary>
        private void BeginRangeSwap()
        {
            _input.inputEnabled = false;

            global::Dpr.UI.BoxWindow.NaviParam.ItemType fromType = (_fromNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).itemType;
            global::Dpr.UI.BoxWindow.NaviParam.ItemType toType = (_navigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).itemType;
            bool isBattle = _displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Battle;

            if (toType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
            {
                if (fromType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray)
                {
                    if (isBattle)
                    {
                        MoveRangeTeamByTray();
                    }
                    else
                    {
#if !SWITCH
                        // Ours (Nuzlocke): refused range withdrawal -> beep, raw reason text, carry put back.
                        string refusal = NzRangeWithdrawRefusal();
                        if (refusal != null)
                        {
                            global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_BEEP, null);
                            SetRawMessage(refusal, null, null);
                            RestoreRangeSelect(false, true, true, null, null);
                            return;
                        }
#endif
                        MoveRangePartyByTray();
                    }
                }
                else if (fromType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
                {
                    if (isBattle)
                    {
                        MoveRangeTeamByTeam();
                    }
                    else
                    {
                        MoveRangePartyByParty();
                    }
                }
                // Box-type from: nothing more (input stays off, shipped).
            }
            else if (toType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray)
            {
                if (fromType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
                {
                    if (isBattle)
                    {
                        RangeUnregistTeam();
                    }
                    else
                    {
                        MoveRangeTrayByParty();
                    }
                }
                else if (fromType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray)
                {
                    if (isBattle)
                    {
                        // Shipped: tray range on a tray in Battle mode is refused.
                        global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_BEEP, null);
                        _input.inputEnabled = true;
                    }
                    else
                    {
                        BeginRangeTrayByTray();
                    }
                }
                // Box-type from: nothing more (input stays off, shipped).
            }
            // Dropped on a Box-type slot: nothing more (input stays off, shipped).
        }

        /// <summary>
        /// Puts the carried party Pokemon into the box shown and closes the gap they leave.
        /// Refused when nobody who can battle would stay behind.
        /// </summary>
        private void MoveRangeTrayByParty()
        {
            global::Pml.PokeParty party = global::PlayerWork.playerParty;
            List<global::Pml.PokePara.PokemonParam> members =
                Enumerable.Range(0, (int)party.GetMemberCount()).Select(GetPartyPokemonParam).ToList();
            List<int> leavingSlots = _fromNavigators.ConvertAll(ReadPlaceNumberForDeposit);

            if (WouldDepositLastFighters(members, leavingSlots))
            {
                SetMessage(global::PcPlatform.PcGameText.Lit(3421));
                RestoreRangeSelect(false, true, true, null, null);
                return;
            }

            int trayIndex = _boxTray.Param.paramIndex;
            List<int> boxSlots = _toNavigators.Take(leavingSlots.Count).Select(ReadPlaceNumberForDeposit).ToList();
            global::Dpr.UI.UINavigator firstPlace = _fromNavigators[0];

            // Read now: a removed member is empty afterwards and no longer tells whose capsule it was.
            var capsuleNotes = ListCapsuleNotesAfterDeposit(members, leavingSlots, trayIndex, boxSlots);

            // The partner's slot is remembered with it, so it goes home before the slots change.
            global::Pml.PokePara.PokemonParam partner =
                global::FieldManager.fwMng == null ? null : global::FieldManager.fwMng.PartnerPokeParam;
            int partnerSlot = members.FindIndex(member => ReferenceEquals(member, partner));
            bool isPartnerMoved = partnerSlot >= leavingSlots[0];
            if (isPartnerMoved)
                ReturnPairPokemon(partner);

            for (int i = 0; i < leavingSlots.Count; i++)
            {
                global::Pml.PokePara.PokemonParam leaving = members[leavingSlots[i]];
#if !SWITCH
                // May mark the Pokemon, so it comes before the data is written.
                global::Nuzlocke.NzUi.OnDeposit(leaving);
#endif
                global::Dpr.Box.BoxPokemonWork.PutPokemon(leaving, trayIndex, boxSlots[i]);
            }

            // From the back, so that the slots still to be removed keep their numbers.
            foreach (int slot in leavingSlots.OrderByDescending(slot => slot))
                party.RemoveMember((uint)slot);

            foreach (var (capsuleId, pokemonId, personalRnd, tray, slot) in capsuleNotes)
                global::Dpr.BallDeco.BallDecoWork.SetAttachCapsule(capsuleId, pokemonId, personalRnd, tray, slot);

            if (isPartnerMoved && !leavingSlots.Contains(partnerSlot))
                SetPairPokemon(partner);

            RestoreRangeSelect(true, false, true, null, null);

            // The gap's animation is started last because the window remembers only the latest one. Its callback may
            // come at once and draws the party, which must not leave out any icon by then.
            _hideIconIndexes.Clear();
            FillPartyGap(firstPlace, leavingSlots.Count, false, () => ApplyTray(true));
        }

        /// <summary>The slot number of a place on the screen.</summary>
        private static int ReadPlaceNumberForDeposit(global::Dpr.UI.UINavigator place)
        {
            return ((global::Dpr.UI.BoxWindow.NaviParam)place.userParam).index;
        }

        /// <summary>
        /// True when the party has members that can battle and every one of them is leaving.
        /// A party in which nobody can battle has nothing to lose.
        /// </summary>
        private bool WouldDepositLastFighters(List<global::Pml.PokePara.PokemonParam> members, List<int> leavingSlots)
        {
            List<int> fighterSlots = Enumerable.Range(0, members.Count)
                .Where(slot => CanBattlePokemon(members[slot]))
                .ToList();
            return fighterSlots.Count > 0 && fighterSlots.TrueForAll(leavingSlots.Contains);
        }

        /// <summary>
        /// For each capsule on a Pokemon that changes its place: whose it is and the place it has to be noted at
        /// once the party is final (tray -1 is the party). Members in front of the gap keep their place.
        /// </summary>
        private static List<(int capsuleId, uint pokemonId, uint personalRnd, int tray, int slot)> ListCapsuleNotesAfterDeposit(
            List<global::Pml.PokePara.PokemonParam> members, List<int> leavingSlots, int trayIndex, List<int> boxSlots)
        {
            const int PartyTray = -1;

            var notes = new List<(int capsuleId, uint pokemonId, uint personalRnd, int tray, int slot)>();
            for (int slot = leavingSlots[0]; slot < members.Count; slot++)
            {
                uint pokemonId = members[slot].GetID();
                uint personalRnd = members[slot].GetPersonalRnd();
                int capsuleId = global::Dpr.BallDeco.BallDecoWork.GetAttachCapsuleId(pokemonId, personalRnd, PartyTray, slot);
                if (capsuleId < 0)
                    continue;

                int carried = leavingSlots.IndexOf(slot);
                if (carried >= 0)
                    notes.Add((capsuleId, pokemonId, personalRnd, trayIndex, boxSlots[carried]));
                else
                    notes.Add((capsuleId, pokemonId, personalRnd, PartyTray, slot - leavingSlots.Count(left => left < slot)));
            }

            return notes;
        }

        /// <summary>Click handler of the box's per-Pokemon context menu; always returns true.</summary>
        private bool OnContextMenu(global::Dpr.UI.ContextMenuItem menuItem)
        {
            if (_messageWindow != null)
            {
                _messageWindow.CloseWindow();
                _messageWindow = null;
            }

            global::Dpr.UI.BoxWindow.NaviParam naviParam = _navigator.userParam as global::Dpr.UI.BoxWindow.NaviParam;
            global::Dpr.UI.BoxItem naviItem = GetNaviItem(_navigator);

            switch (menuItem.param.menuId)
            {
                case global::ContextMenuID.BOX_MOVE:
                case global::ContextMenuID.BOX_REGISTER:
                    global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.S_ME054, null);
                    BeginIconSelect(_navigator, false);
                    break;

                case global::ContextMenuID.BOX_STATUS:
                {
                    global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
                    global::Dpr.UI.PokemonStatusWindow.Param statusParams = GetStatusParams(naviParam);
                    global::Dpr.UI.BoxWindow.OpenParam reopenParam = GetReOpenParam(naviParam);
                    OpenStatusWindow(statusParams, reopenParam);
                    break;
                }

                case global::ContextMenuID.BOX_ITEMS:
                    // Shipped: the Pokemon is read without a null test (menu only offered on a Pokemon).
                    if (naviItem.pokemonParam.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG))
                    {
                        global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_BEEP, null);
                        if (naviItem != null)
                        {
                            naviItem.Select(false, false);
                        }
                        SetMessage(global::PcPlatform.PcGameText.Lit(3420));
                    }
                    else if (naviItem.pokemonParam.GetItem() != 0)
                    {
                        RemoveItem(naviItem);
                    }
                    else
                    {
                        global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
                        SetItem(naviParam, naviItem);
                    }
                    break;

                case global::ContextMenuID.BOX_MARKING:
                {
                    global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
                    global::Pml.PokePara.PokemonParam pokemon = naviItem.pokemonParam;
                    global::ExtensionMethods.SetActive(_cursorBody, false);
                    _markSettingPanel.Open(
                        pokemon,
                        naviParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray ? _boxTray.Param.paramIndex : -1,
                        naviParam.index);
                    SetMarkingMode(true);
                    break;
                }

                case global::ContextMenuID.BOX_ESCAPE:
                {
#if !SWITCH
                    // Ours (Luminescent mode): the egg refusal also asks Lumi.SaveDex.Allow_Release_Egg (only
                    // for an egg; the last battle-able test looks at the member's own egg status in every mode).
                    bool isLumi = global::Lumi.LumiMode.On;
#endif
                    // Rule 1: egg.
                    string refusalId;
#if !SWITCH
                    if (isLumi)
                    {
                        refusalId = naviItem.pokemonParam.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG) && global::Lumi.SaveDex.Allow_Release_Egg()
                            ? global::PcPlatform.PcGameText.Lit(3422) : "";
                    }
                    else
#endif
                    {
                        // Shipped: no null test on the Pokemon.
                        refusalId = naviItem.pokemonParam.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG) ? global::PcPlatform.PcGameText.Lit(3422) : "";
                    }

                    // Rule 2: box slot in a battle team.
                    global::Dpr.UI.BoxWindow.SelectedPokemon selected = GetSelected();
                    if (selected.TrayIndex >= 0 && global::Dpr.Box.BoxWork.IsPokeTeam(selected.TrayIndex, selected.IndexInTray))
                    {
                        refusalId = global::PcPlatform.PcGameText.Lit(3423);
                    }

                    // Rule 3: last battle-able party member.
                    if (naviParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
                    {
                        global::Pml.PokePara.PokemonParam pokemon = naviItem.pokemonParam;
                        if (pokemon != null
                            && !pokemon.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG)
                            && !pokemon.IsHpZero()
                            && !global::NatDex.Missing.SitsOut(pokemon, global::PlayerWork.playerParty)
                            && global::PlayerWork.playerParty.GetMemberCountEx(global::Pml.PokeParty.CountType.BATTLE_ENABLE) < 2)
                        {
                            refusalId = global::PcPlatform.PcGameText.Lit(3421);
                        }
                    }

#if !SWITCH
                    // Ours, National Dex: a fused Pokemon holds another one (NatDex.Fusion), so it cannot be released.
                    if (global::NatDex.Fusion.IsFused(naviItem.pokemonParam))
                    {
                        global::Dpr.Message.MessageWordSetHelper.SetPokemonNickNameWord(0, naviItem.pokemonParam, true);
                        refusalId = "SS_box_057";
                    }
#endif

                    if (!string.IsNullOrEmpty(refusalId))
                    {
                        global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_BEEP, null);
                        if (naviItem != null)
                        {
                            naviItem.Select(false, false);
                        }
                        SetMessage(refusalId);
                        SetTrayNamePlate(_navigator);
                        global::ExtensionMethods.SetActive(_cursorBody, true);
                        break;
                    }

                    SetMessage(global::PcPlatform.PcGameText.Lit(3424));
                    // Cursor starts on No (entry 1), shipped.
                    OpenYesNoContextMenu(item =>
                    {
                        if (naviItem != null)
                        {
                            naviItem.Select(false, false);
                        }
                        // Shipped: no null test (the question message is open).
                        _messageWindow.CloseWindow();
                        _messageWindow = null;

                        if (item.param.menuId == global::ContextMenuID.BOX_YES)
                        {
                            global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
                            if (naviItem.pokemonParam.GetItem() != 0)
                            {
                                naviItem.ReturnItemInBag();
                            }
                            global::Pml.PokePara.PokemonParam released = new global::Pml.PokePara.PokemonParam(naviItem.pokemonParam);
#if !SWITCH
                            // Ours (Nuzlocke): release counting, before the Pokemon leaves the party / box.
                            global::Nuzlocke.NzUi.OnRelease(released);
#endif
                            switch (naviParam.itemType)
                            {
                                case global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party:
                                    global::PlayerWork.playerParty.RemoveMember((uint)naviParam.index);
                                    FillPartyGap(_navigator, 1, false, () => ApplyTray(true));
                                    break;
                                case global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray:
                                {
                                    int shownTray = _boxTray.Param.paramIndex;
                                    global::Dpr.Box.BoxWork.DeleteTeam(shownTray, naviParam.index, true);
                                    global::Dpr.Box.BoxPokemonWork.ClearPokemon(shownTray, naviParam.index);
                                    break;
                                }
                                // Box: no removal.
                            }

                            global::Dpr.Message.MessageWordSetHelper.SetPokemonNickNameWord(0, released, true);
                            SetMessage(global::PcPlatform.PcGameText.Lit(17698));
                            naviItem.Clear();
                            ApplyPokemonStatusAndModel(_navigator, false, true);
                            SetupKeyguide();
                        }
                        else if (IsPushButton(global::Dpr.UI.UIManager.ButtonA))
                        {
                            global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
                        }

                        SetTrayNamePlate(_navigator);
                        global::ExtensionMethods.SetActive(_cursorBody, true);
                        return true;
                    }, null, 1);
                    break;
                }

                case global::ContextMenuID.BOX_CANCEL:
                    // A cancel by B is silent.
                    if (IsPushButton(global::Dpr.UI.UIManager.ButtonA))
                    {
                        global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
                    }
                    if (naviItem != null)
                    {
                        naviItem.Select(false, false);
                        naviItem.SetItemState(_displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Item);
                    }
                    SetTrayNamePlate(_navigator);
                    global::ExtensionMethods.SetActive(_cursorBody, true);
                    break;

                case global::ContextMenuID.BOX_TO_BAG:
                    RemoveItem(naviItem);
                    break;

                case global::ContextMenuID.BOX_HAVE_ITEM:
                    if (naviItem != null)
                    {
                        naviItem.SetItemState(_displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Item);
                    }
                    // Shipped: the Pokemon is read without a null test.
                    if (naviItem.pokemonParam.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG))
                    {
                        global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_BEEP, null);
                        if (naviItem != null)
                        {
                            naviItem.Select(false, false);
                        }
                        SetMessage(global::PcPlatform.PcGameText.Lit(3420));
                    }
                    else
                    {
                        global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
                        SetItem(naviParam, naviItem);
                    }
                    break;

                case global::ContextMenuID.BOX_REMOVE:
                    global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
                    if (_displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Battle)
                    {
                        if (naviItem != null)
                        {
                            naviItem.Select(false, false);
                        }
                        BeginIconSelect(_navigator, true);
                    }
                    else if (_displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Arrangement
                             && _param.openType != global::Dpr.UI.BoxWindow.OpenType.Normal)
                    {
                        ResetSendPokemon(GetSelected());
                    }
                    break;

                case global::ContextMenuID.BOX_JUMP:
                    global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
                    SetSelectBoxPanel(true, _boxTray.Param.paramIndex);
                    break;

                case global::ContextMenuID.BOX_WALLPAPER:
                    global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
                    _wallNo = global::Dpr.Box.BoxWork.GetWallPaper(_boxTray.Param.paramIndex);
                    _wallPaperSelector.Open(_wallNo > 0 ? _wallNo - 1 : 0);
                    SetWallPaperSelectMode(true);
                    break;

                case global::ContextMenuID.BOX_NAME:
                {
                    global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_DECIDE, null);
                    global::Dpr.UI.SoftwareKeyboard.Param keyboardParam = new global::Dpr.UI.SoftwareKeyboard.Param();
                    keyboardParam.text = global::Dpr.Box.BoxWork.GetTrayName(_boxTray.Param.paramIndex);
                    keyboardParam.textMaxLength = global::Dpr.UI.SoftwareKeyboard.LanguageMaxLength(8);
                    keyboardParam.invalidCharFlag = global::Dpr.UI.SoftwareKeyboard.InvalidChar.AtMark;
                    keyboardParam.initialCursorPos = global::Dpr.UI.SoftwareKeyboard.InitialCursorPos.Last;
                    global::Dpr.UI.SoftwareKeyboard.Open(
                        keyboardParam,
                        (text, errorState) => global::Dpr.UI.SoftwareKeyboard.InputCheck(text, errorState),
                        (isSuccess, resultText) =>
                        {
                            // Shipped: the success flag is ignored, the returned text is always written.
                            global::Dpr.Box.BoxWork.SetTrayName(resultText, _boxTray.Param.paramIndex);
                            _boxTray.SetTitle();
                            global::ExtensionMethods.SetActive(_cursorBody, true);
                        });
                    break;
                }

                case global::ContextMenuID.BOX_TRADE:
                    SetSendPokemon(GetSelected(), true, _param.isGMS);
                    break;

                case global::ContextMenuID.BOX_SELECT:
                    SetSendPokemon(GetSelected(), _param.isExternalTrade, _param.isGMS);
                    break;
            }

            return true;
        }

        /// <summary>Rebuilds the key guide (button-hint bar) for the current control state and shows it.</summary>
        private void SetupKeyguide()
        {
            if (_isForceClosing)
            {
                return;
            }

            if (_keyguideParam == null)
            {
                _keyguideParam = new global::Dpr.UI.Keyguide.Param();
            }
            else
            {
                _keyguideParam.itemParams.Clear();
            }

            switch (_controlType)
            {
                case global::Dpr.UI.BoxWindow.ControlType.SelectPoke:
                {
                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_TOP_DECIDE });
                    if (_param.openType == global::Dpr.UI.BoxWindow.OpenType.Normal)
                    {
                        _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_TOP_MODESWITCH });
                    }
                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_TOP_OPERATIONSWITCH });

                    global::Pml.PokePara.PokemonParam current;
                    if (IsSwap())
                    {
                        current = _currentPokeParam;
                    }
                    else
                    {
                        global::Dpr.UI.BoxItem item = GetNaviItem(_navigator);
                        current = item != null ? item.pokemonParam : null;
                    }

                    if (current != null)
                    {
                        bool isJudge = _statusType == global::Dpr.UI.BoxWindow.StatusType.Status
#if !SWITCH
                            // Ours: PcJudgeOn instead of the judge-talk flag; in Luminescent mode the Plus/Minus action needs
                            // no judge talk, so the hint follows it.
                            && (global::Lumi.LumiMode.On || PcJudgeOn())
#else
                            // Game: the player has talked to the IV judge.
                            && global::FlagWork.GetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FE_D31R0201_JUDGE_TALK)
#endif
                            && !current.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG);
                        _keyguideParam.itemParams.Add(new global::KeyguideItem.Param
                        {
                            keyguideId = isJudge ? global::KeyguideID.BOX_TOP_JUDGE : global::KeyguideID.BOX_TOP_STATUS
                        });
                    }

                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_TOP_BACK });
                    break;
                }

                case global::Dpr.UI.BoxWindow.ControlType.SelectBox:
                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_LIST_DECIDE });
                    if (!_param.isDisableUseful)
                    {
                        _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_LIST_USEFUL });
                    }
                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_LIST_BACK });
                    break;

                case global::Dpr.UI.BoxWindow.ControlType.SetMark:
                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_TOP_MARKING });
                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_TOP_BACK });
                    break;

                case global::Dpr.UI.BoxWindow.ControlType.SelectWallPaper:
                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_TOP_DECIDE });
                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_TOP_BACK });
                    break;

                case global::Dpr.UI.BoxWindow.ControlType.SelectSearch:
                case global::Dpr.UI.BoxWindow.ControlType.SelectSearchSub:
                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_SEARCH_DECIDE });
                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_SEARCH_RESET });
                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_SEARCH_FIND });
                    _keyguideParam.itemParams.Add(new global::KeyguideItem.Param { keyguideId = global::KeyguideID.BOX_SEARCH_BACK });
                    break;
            }

            global::Dpr.UI.Keyguide keyguide = global::Dpr.UI.UIManager.Instance.GetKeyguide(null, true);
            keyguide.transform.SetParent(transform, false);
            keyguide.Setup(_keyguideParam);
        }

        /// <summary>Plus/Minus press in Pokemon picking: cycles the side panel None -> Status -> Judge -> None. True when pressed.</summary>
        private bool UpdatePlusMinusButton(float deltaTime)
        {
            if (!IsPushButton(global::Dpr.UI.UIManager.ButtonPlusMinus, false))
            {
                return false;
            }

            global::Pml.PokePara.PokemonParam current;
            global::Dpr.UI.BoxItem item;
            if (IsSwap() || (item = GetNaviItem(_navigator)) == null)
            {
                current = _currentPokeParam;
            }
            else
            {
                current = item.pokemonParam;
            }

            if (current == null)
            {
                SetupKeyguide();
                return true;
            }

            global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_SLIDE, null);

            switch (_statusType)
            {
                case global::Dpr.UI.BoxWindow.StatusType.Judge:
                    _statusType = global::Dpr.UI.BoxWindow.StatusType.None;
                    break;
                case global::Dpr.UI.BoxWindow.StatusType.None:
                    _statusType = global::Dpr.UI.BoxWindow.StatusType.Status;
                    break;
                case global::Dpr.UI.BoxWindow.StatusType.Status:
                {
                    bool isRefused;
#if !SWITCH
                    if (global::Lumi.LumiMode.On)
                    {
                        // Ours (Luminescent mode): only an egg is refused; no judge talk needed.
                        isRefused = current.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG);
                    }
                    else
                    {
                        // Ours: PcJudgeOn (EV / IV option, else the judge-talk flag) instead of the flag alone.
                        isRefused = !PcJudgeOn() || current.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG);
                    }
#else
                    // Game: refused without the IV-judge talk flag (asked first) or for an egg; Luminescent mode not looked at.
                    isRefused = !global::FlagWork.GetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FE_D31R0201_JUDGE_TALK)
                                || current.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG);
#endif
                    _statusType = isRefused ? global::Dpr.UI.BoxWindow.StatusType.None : global::Dpr.UI.BoxWindow.StatusType.Judge;
                    break;
                }
            }

            switch (_statusType)
            {
                case global::Dpr.UI.BoxWindow.StatusType.None:
                    _statusPanel.Close();
                    SetModelPanel(true, false, null);
                    SetTradeInfo(true);
                    ApplyModel(current, false);
                    break;
                case global::Dpr.UI.BoxWindow.StatusType.Status:
                    _statusPanel.gameObject.SetActive(false);
                    _statusPanel.SetUp(global::Dpr.UI.BoxWindow.StatusType.Status, current);
                    SetTradeInfo(false);
                    SetModelPanel(false, false, null);
                    break;
                case global::Dpr.UI.BoxWindow.StatusType.Judge:
                    _statusPanel.SetUp(global::Dpr.UI.BoxWindow.StatusType.Judge, current);
                    break;
            }

            SetupKeyguide();
            return true;
        }
    }
}
