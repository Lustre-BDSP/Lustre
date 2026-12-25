// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of 19 members of Dpr.UI.BoxWindow, written only from the clean-room batch 7 spec and
// its interface (parts 1 and 2):
//   AddRegistTeam, BeginIconSelect, BeginPartyByParty, BeginRangeCursorMove (Ours: PcUiRoot.UnitScale), BeginRegistTeamByTray,
//   BeginTeamPartyByParty, FillPartyGap, GetStatusParams(ItemType, int), MoveLastTeamPartyByParty, MoveLastTeamPartyByTray,
//   MoveRangePartyByParty, MoveTrayByTray, OpOpen (C# iterator replacing <OpOpen>d__200), RangeUnregistTeam,
//   SetRangeNavigateInTray, SwapPartyByParty, SwapRegistTeamByTray, SwapTeamPartyByParty, SwapTrayByTray.
// All lambdas are inline source lambdas (closures / <>c caches are compiler generated).
// "Hidden" / "shown" for components = ExtensionMethods.SetActive (game object active state), called in its static form so it
// cannot bind to an instance member of the same name; Dpr.UI.Cursor uses its own SetActive where the spec says so.

using System;

namespace Dpr.UI
{
    public partial class BoxWindow
    {
        // ------------------------------------------------------------------------------------------------------------------
        // AddRegistTeam
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Drop onto an EMPTY slot of the shown team: register the carried box location as the next member.</summary>
        private void AddRegistTeam(global::Dpr.UI.UINavigator fromNavigator, global::Dpr.UI.UINavigator toNavigator)
        {
            global::Dpr.UI.BoxWindow.NaviParam naviParam = fromNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam;
            int teamIndex = GetCurrentParty().Param.paramIndex;

            // Box location of the carried Pokemon.
            int tray;
            int pos;
            if (naviParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray)
            {
                tray = _fromTrayIndex;
                pos = naviParam.index;
            }
            else
            {
                tray = global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(_fromTeamIndex, naviParam.index);
                pos = global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(_fromTeamIndex, naviParam.index);
            }

            // Eggs may not join a team.
            global::Pml.PokePara.PokemonParam pokemonParam = global::Dpr.Box.BoxPokemonWork.GetPokemon(tray, pos);
            if (pokemonParam != null && pokemonParam.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG))
            {
                SetMessage((string)null, global::PcPlatform.PcGameText.Lit(3418), true, null, null, false);
                RestoreSelect(false, true, true, null, null);
                return;
            }

            // Shipped quirk: outside Battle mode the team position is the PLAYER PARTY's member count.
            int teamPos = _displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Battle
                ? global::Dpr.Box.BoxWork.GetTeamPokeCount(teamIndex)
                : (int)global::PlayerWork.playerParty.GetMemberCount();
            global::Dpr.Box.BoxWork.SetTeamPokePos(teamIndex, teamPos, tray, pos);

            if (IsRangeSwap())
            {
                return;
            }

            SetPartyLast(toNavigator, (global::Dpr.UI.UINavigator navigator) =>
            {
                RestoreSelect(true, true, true, navigator, null);
                _hideIconIndexes.Clear();
                ApplyTray(false);
            });
        }

        // ------------------------------------------------------------------------------------------------------------------
        // BeginIconSelect
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Starts carrying the Pokemon under navigator, or (isRemoveByTeam) removes it from its team at once.</summary>
        private void BeginIconSelect(global::Dpr.UI.UINavigator navigator, bool isRemoveByTeam = false)
        {
            // Carrying look of the cursor.
            global::ExtensionMethods.SetActive(_cursorBody, true);
            _cursor.SetFrameSprite((int)_operationType + 3);
            global::UnityEngine.Vector3 bodyPos = _cursorBody.localPosition;
            _cursorBody.localPosition = new global::UnityEngine.Vector3(bodyPos.x, 42f, 0f);
            _currentTrayIndex = _trayScroll.GetParamIndex();

            global::Dpr.UI.BoxItem item = GetNaviItem(navigator);
            global::Dpr.UI.BoxWindow.NaviParam naviParam = navigator.userParam as global::Dpr.UI.BoxWindow.NaviParam;

            // Carry source.
            if (naviParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
            {
                _fromTray = GetCurrentParty();
                _fromTrayIndex = -1;
                _fromTeamIndex = ((global::Dpr.UI.BoxParty)_fromTray).Param.paramIndex;
            }
            else
            {
                _fromTray = _boxTray;
                _fromTrayIndex = _boxTray.Param.paramIndex;
                _fromTeamIndex = -1;
            }
            _fromNavigator = navigator;

            if (isRemoveByTeam)
            {
                UnregistTeam(navigator);
                ApplyTray(false);
                ApplyPokemonStatusAndModel(_navigator, false, true);
                SetupKeyguide();
                return;
            }

            _matSearchButton.SetFloat(global::UnityEngine.Shader.PropertyToID(global::PcPlatform.PcGameText.Lit(3433)), 1f);
            SetIconSelect(_swapIcon, navigator, true, true, null);
            global::ExtensionMethods.SetActive(_namePlate, false);
            _currentPokeParam = item.pokemonParam;

            global::Dpr.UI.BoxWindow.NaviParam fromParam = _fromNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam;
            bool isBattle = _displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Battle;
            if ((fromParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party && isBattle)
                || (fromParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray && !isBattle))
            {
                _hideIconIndexes.Add(fromParam.index);
            }
        }

        // ------------------------------------------------------------------------------------------------------------------
        // BeginPartyByParty
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Dispatcher: party slot dropped onto a party slot.</summary>
        private void BeginPartyByParty(global::Dpr.UI.UINavigator fromNavigator, global::Dpr.UI.UINavigator toNavigator)
        {
            global::Dpr.UI.BoxItem toItem = GetNaviItem(toNavigator);
            int partyIndex = GetCurrentParty().Param.paramIndex;

            if (_fromTeamIndex == partyIndex && toNavigator == fromNavigator)
            {
                RestoreSelect(false, true, true, null, null);
            }
            else if (toItem.pokemonParam != null)
            {
                SwapPartyByParty(fromNavigator, toNavigator);
            }
            else
            {
                MoveLastPartyByParty(fromNavigator, toNavigator);
            }
        }

        // ------------------------------------------------------------------------------------------------------------------
        // BeginRangeCursorMove
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Range confirmed: pick up every Pokemon of the rectangle and switch the cursor into range carrying.</summary>
        private void BeginRangeCursorMove()
        {
            global::Dpr.UI.BoxWindow.NaviParam naviParam = _navigator.userParam as global::Dpr.UI.BoxWindow.NaviParam;
            bool isPartySource = naviParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party;
            if (isPartySource)
            {
                _fromTray = GetCurrentParty();
                _fromTrayIndex = -1;
                _fromTeamIndex = ((global::Dpr.UI.BoxParty)_fromTray).Param.paramIndex;
            }
            else
            {
                _fromTray = _boxTray;
                _fromTrayIndex = _boxTray.Param.paramIndex;
                // _fromTeamIndex left unchanged (shipped quirk).
            }

            GetRangeFromNavigators(ref _fromNavigators, _rangeBeginNavigator);
            int count = System.Linq.Enumerable.Count(_fromNavigators,
                (global::Dpr.UI.UINavigator navi) => GetNaviItem(navi).pokemonParam != null);

            if (count < 1)
            {
                global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_BEEP, null);
                return;
            }

            global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.S_ME054, null);
            _navigator = _fromNavigators[0];
            _fromNavigator = _navigator;
            SetCursor(false, null);

            _cursor.SetFrameSprite((int)_operationType + 3);
            global::UnityEngine.Vector3 bodyPos = _cursorBody.localPosition;
            _cursorBody.localPosition = new global::UnityEngine.Vector3(bodyPos.x, 42f, 0f);

            global::ExtensionMethods.SetActive(_namePlate, false);
            _numberPlate.Setup(count);
            _matSearchButton.SetFloat(global::UnityEngine.Shader.PropertyToID(global::PcPlatform.PcGameText.Lit(3433)), 1f);

            // Range plate: size in UI units (unscaled).
            global::ExtensionMethods.SetActive(_rangePlate, true);
            _rangePlate.rectTransform.sizeDelta = new global::UnityEngine.Vector2(_trayCellSizeX * _rangeWidth, _trayCellSizeY * _rangeHeight);

            // Ours: the UI-unit constants are scaled by the canvas unit (== shipped at 1280x720, unit 1).
            float offsetX = isPartySource ? _cursorPartyOffsetX : _cursorOffsetX;
            float unit = global::PcPlatform.PcUiRoot.UnitScale(this);
            global::UnityEngine.Vector3 itemPos = GetNaviItem(_navigator).transform.position;
            float x = itemPos.x + (offsetX - _trayCellSizeX / 2f) * unit;
            float y = itemPos.y + (_trayCellSizeY / 2f + global::Dpr.UI.BoxItem._selectIconOffset.y) * unit;
            _rangePlate.rectTransform.position = new global::UnityEngine.Vector3(x, y, 0f);

            SetRangeIcons(_fromNavigators);
            ApplyPokemonStatusAndModel(_navigator, false, false);
        }

        // ------------------------------------------------------------------------------------------------------------------
        // BeginRegistTeamByTray
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// A Pokemon from the box shown is let go over a slot of the battle team shown: picks what happens to the
        /// team, by whether the Pokemon is already in it and whether the slot is taken.
        /// </summary>
        private void BeginRegistTeamByTray(global::Dpr.UI.UINavigator fromNavigator, global::Dpr.UI.UINavigator toNavigator)
        {
            global::Dpr.UI.BoxParty teamPanel = GetCurrentParty();
            int boxSlot = ((global::Dpr.UI.BoxWindow.NaviParam)fromNavigator.userParam).index;
            int teamPosition = global::Dpr.Box.BoxWork.GetPokeTeamPos(_fromTrayIndex, boxSlot, teamPanel.Param.paramIndex);

            bool isInTeam = teamPosition != global::Dpr.Box.BoxWork.TEAM_POKE_MAX;
            bool isSlotTaken = GetNaviItem(toNavigator).pokemonParam != null;

            Action<global::Dpr.UI.UINavigator, global::Dpr.UI.UINavigator> changeTeam = (isInTeam, isSlotTaken) switch
            {
                (false, true) => SwapRegistTeamByTray,
                (false, false) => AddRegistTeam,
                (true, true) => SwapAndPackRegistTeamByTray,
                (true, false) => MoveLastTeamPartyByTray,
            };

            // Its icon is in the player's hand; the one in the panel would show it a second time.
            if (isInTeam)
                teamPanel.Items[teamPosition].SetIconDefault(false);

            changeTeam(fromNavigator, toNavigator);
        }

        // ------------------------------------------------------------------------------------------------------------------
        // BeginTeamPartyByParty
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Dispatcher: team slot (team _fromTeamIndex) dropped onto a slot of the shown team.</summary>
        private void BeginTeamPartyByParty(global::Dpr.UI.UINavigator fromNavigator, global::Dpr.UI.UINavigator toNavigator)
        {
            global::Dpr.UI.BoxWindow.NaviParam fromParam = fromNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam;
            int tray = global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(_fromTeamIndex, fromParam.index);
            int pos = global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(_fromTeamIndex, fromParam.index);

            global::Dpr.UI.BoxParty party = GetCurrentParty();
            int teamIndex = party.Param.paramIndex;
            global::Dpr.UI.BoxItem toItem = GetNaviItem(toNavigator);

            bool targetHasPokemon = toItem.pokemonParam != null;
            bool isMember = global::Dpr.Box.BoxWork.IsPokeTeam(tray, pos, teamIndex);

            if (!isMember && !targetHasPokemon)
            {
                AddRegistTeam(fromNavigator, toNavigator);
                return;
            }

            global::Dpr.UI.UINavigator source = fromNavigator;
            if (isMember)
            {
                // Its own slot takes over as the source (shipped: navigator from _battleTeam).
                int memberPos = global::Dpr.Box.BoxWork.GetPokeTeamPos(tray, pos, teamIndex);
                party.Items[memberPos].SetIconDefault(false);
                source = _battleTeam.GetNavigator(memberPos);
                _fromTeamIndex = teamIndex;
            }

            if (source == toNavigator && _fromTeamIndex == teamIndex)
            {
                // Shipped: decided in place (isDecide true).
                RestoreSelect(true, true, true, toNavigator, null);
                return;
            }

            if (targetHasPokemon)
            {
                SwapTeamPartyByParty(source, toNavigator);
            }
            else
            {
                MoveLastTeamPartyByParty(source, toNavigator);
            }
        }

        // ------------------------------------------------------------------------------------------------------------------
        // FillPartyGap
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Animates the members behind a gap sliding forward by packCount slots (no game data change).</summary>
        private void FillPartyGap(global::Dpr.UI.UINavigator blankNavigator, int packCount = 1, bool isExceptLast = true, System.Action callback = null)
        {
            global::Dpr.UI.BoxParty party;
            int memberCount;
            if (_displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Battle)
            {
                party = _battleTeam;
                if (_fromTeamIndex != _battleTeam.Param.paramIndex)
                {
                    if (callback != null)
                    {
                        callback();
                    }
                    return;
                }
                memberCount = global::Dpr.Box.BoxWork.GetTeamPokeCount(_fromTeamIndex);
            }
            else
            {
                party = _partyNormal;
                memberCount = (int)global::PlayerWork.playerParty.GetMemberCount();
            }

            int gapIndex = (blankNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            int slideCount = memberCount - gapIndex - (isExceptLast ? 1 : 0);

            var targetPositions = new System.Collections.Generic.List<global::UnityEngine.Vector3>();
            for (int i = 0; i < slideCount; i++)
            {
                int targetIndex = gapIndex + i;
                int sourceIndex = targetIndex + packCount;
                global::Dpr.UI.BoxPartyItem sourceItem = party.Items[sourceIndex];
                global::Dpr.UI.BoxPartyItem targetItem = party.Items[targetIndex];
                global::Dpr.UI.PokemonIcon helper = _swapIcons[PartyMemberNum + i];

                global::ExtensionMethods.SetActive(sourceItem.GetSwapRoot(), false);
                sourceItem.ShowName(false);

                targetPositions.Add(targetItem.GetSwapRoot().transform.position);

                // Shipped quirk: target item's Pokemon with the SOURCE slot index.
                bool hasBallDeco = false;
                global::Pml.PokePara.PokemonParam targetPokemon = targetItem.pokemonParam;
                if (targetPokemon != null)
                {
                    hasBallDeco = global::Dpr.BallDeco.BallDecoWork.GetAttachCapsuleId(
                        targetPokemon.GetID(), targetPokemon.GetPersonalRnd(), -1, sourceIndex) >= 0;
                }

                helper.transform.SetParent(_cursorCanvas.transform, false);
                global::ExtensionMethods.SetActive(helper, true);
                helper.Copy(sourceItem.GetSwapRoot());
                global::ExtensionMethods.SetActive(helper.itemIcon, false);
                global::ExtensionMethods.SetActive(helper.ballDecoIcon, hasBallDeco);

                helper.transform.position = sourceItem.GetSwapRoot().transform.position;
                global::ExtensionMethods.SetActive(sourceItem.GetSwapRoot(), false);
            }

            // Negative count throws here (ArgumentOutOfRangeException).
            global::Dpr.UI.PokemonIcon[] helpers = _swapIcons.GetRange(PartyMemberNum, slideCount).ToArray();
            global::UnityEngine.Vector3[] targets = targetPositions.ToArray();

            // Count 0: SetIconMoveSequence returns null and the callback never runs (shipped quirk).
            _twSequence = SetIconMoveSequence(slideCount, helpers, targets, () =>
            {
                for (int i = 0; i < slideCount; i++)
                {
                    global::ExtensionMethods.SetActive(helpers[i], false);
                }
                if (callback != null)
                {
                    callback();
                }
            });
        }

        // ------------------------------------------------------------------------------------------------------------------
        // GetStatusParams
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Parameter object for the Pokemon status window opened from the box.</summary>
        private global::Dpr.UI.PokemonStatusWindow.Param GetStatusParams(global::Dpr.UI.BoxWindow.NaviParam.ItemType type, int index)
        {
            global::Dpr.UI.PokemonStatusWindow.Param result = new global::Dpr.UI.PokemonStatusWindow.Param();
            if (type == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray || _displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Battle)
            {
                result.boxParams = new System.Collections.Generic.List<global::Dpr.UI.PokemonStatusWindow.Param.BoxParam>();
            }
            result.limitType = global::Dpr.UI.PokemonStatusWindow.Param.LimitType.BoxSelect;

            // Net trade: just the one Pokemon.
            if (_tradeParam != null && _tradeParam.tradePhase >= global::Dpr.UI.BoxWindow.NetTradePhase.OtherPokeConfirm)
            {
                if (type == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
                {
                    result.pokemonParams.Add(GetCurrentParty().Items[index].pokemonParam);
                }
                else if (type == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray)
                {
                    result.pokemonParams.Add(_boxTray.Items[index].pokemonParam);
                    global::Dpr.UI.PokemonStatusWindow.Param.BoxParam boxParam = new global::Dpr.UI.PokemonStatusWindow.Param.BoxParam();
                    boxParam.tray = _boxTray.Param.paramIndex;
                    boxParam.pos = index;
                    result.boxParams.Add(boxParam);
                }
                _tradeParam.selectIndex = index;
                result.selectIndex = 0;
                return result;
            }

            if (type == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
            {
                global::Dpr.UI.BoxPartyItem[] kept = System.Linq.Enumerable.ToArray(
                    System.Linq.Enumerable.Where(GetCurrentParty().Items, (global::Dpr.UI.BoxPartyItem partyItem) => partyItem.pokemonParam != null));
                if (kept.Length > 0)
                {
                    // Read once, in any display mode (shipped).
                    int teamIndex = _battleTeam.Param.paramIndex;
                    for (int i = 0; i < kept.Length; i++)
                    {
                        result.pokemonParams.Add(kept[i].pokemonParam);
                        if (_displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Battle)
                        {
                            global::Dpr.UI.PokemonStatusWindow.Param.BoxParam boxParam = new global::Dpr.UI.PokemonStatusWindow.Param.BoxParam();
                            boxParam.tray = global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(teamIndex, i);
                            boxParam.pos = global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(teamIndex, i);
                            result.boxParams.Add(boxParam);
                        }
                    }
                }
                // Shipped quirk: raw slot index.
                result.selectIndex = index;
            }
            else if (type == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray)
            {
                System.Collections.Generic.List<global::Dpr.UI.BoxTrayItem> items = _boxTray.Items;
                for (int slot = 0; slot < items.Count; slot++)
                {
                    global::Pml.PokePara.PokemonParam pokemonParam = items[slot].pokemonParam;
                    if (pokemonParam == null || pokemonParam.GetMonsNo() == global::Pml.MonsNo.NULL)
                    {
                        continue;
                    }
                    if (slot == index)
                    {
                        result.selectIndex = result.pokemonParams.Count;
                    }
                    result.pokemonParams.Add(pokemonParam);
                    global::Dpr.UI.PokemonStatusWindow.Param.BoxParam boxParam = new global::Dpr.UI.PokemonStatusWindow.Param.BoxParam();
                    boxParam.tray = _boxTray.Param.paramIndex;
                    boxParam.pos = slot;
                    result.boxParams.Add(boxParam);
                }
            }

            return result;
        }

        // ------------------------------------------------------------------------------------------------------------------
        // MoveLastTeamPartyByParty
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// A member of the battle team shown is let go behind the last one: it becomes the last member and the
        /// others move up.
        /// </summary>
        private void MoveLastTeamPartyByParty(global::Dpr.UI.UINavigator fromNavigator, global::Dpr.UI.UINavigator toNavigator)
        {
            int position = ((global::Dpr.UI.BoxWindow.NaviParam)fromNavigator.userParam).index;
            SendTeamMemberToEnd(GetCurrentParty().Param.paramIndex, position);

            // For a rectangle the caller moves the icons, once for all of them.
            if (IsRangeSwap())
                return;

            _hideIconIndexes.Clear();
            SetPartyLast(toNavigator, lastPlace =>
            {
                RestoreSelect(true, false, true, lastPlace, null);

                // Started last: the window remembers only the latest animation, and it has to be this one.
                FillPartyGap(fromNavigator, 1, true, null);
            });
        }

        /// <summary>Takes a member out of a team and adds the box place it stands for behind the remaining ones.</summary>
        private static void SendTeamMemberToEnd(int team, int position)
        {
            int tray = global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(team, position);
            int traySlot = global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(team, position);

            global::Dpr.Box.BoxWork.DeletePackTeam(team, position);
            int firstEmpty = global::Dpr.Box.BoxWork.GetTeamPokeCount(team);
            global::Dpr.Box.BoxWork.SetTeamPokePos(team, firstEmpty, tray, traySlot);
        }

        // ------------------------------------------------------------------------------------------------------------------
        // MoveLastTeamPartyByTray
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Box Pokemon (already a member of the shown team) dropped after the last member: moved to the end.</summary>
        private void MoveLastTeamPartyByTray(global::Dpr.UI.UINavigator fromNavigator, global::Dpr.UI.UINavigator toNavigator)
        {
            int teamIndex = GetCurrentParty().Param.paramIndex;
            int lastSlot = global::Dpr.Box.BoxWork.GetTeamPokeCount(teamIndex) - 1;
            int pos = (fromNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            int formerSlot = global::Dpr.Box.BoxWork.GetPokeTeamPos(_fromTrayIndex, pos, teamIndex);

            global::Dpr.Box.BoxWork.DeletePackTeam(teamIndex, formerSlot);
            global::Dpr.Box.BoxWork.SetTeamPokePos(teamIndex, lastSlot, _fromTrayIndex, pos);

            if (IsRangeSwap())
            {
                return;
            }

            _hideIconIndexes.Clear();
            _hideIconIndexes.Add((toNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index);
            SetPartyLast(toNavigator, (global::Dpr.UI.UINavigator navigator) =>
            {
                RestoreSelect(true, false, true, navigator, null);
                _hideIconIndexes.Clear();
                _fromTeamIndex = teamIndex;
                FillPartyGap(_battleTeam.GetNavigator(formerSlot), 1, true, () => ApplyTray(false));
            });
        }

        // ------------------------------------------------------------------------------------------------------------------
        // MoveRangePartyByParty
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Range of party members dropped inside the normal party (into the empty area: moved to the end).</summary>
        private void MoveRangePartyByParty()
        {
            global::Dpr.UI.BoxParty party = GetCurrentParty();
            int rangeBegin = (_fromNavigators[0].userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            int dropBegin = (_toNavigators[0].userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            int memberCount = (int)global::PlayerWork.playerParty.GetMemberCount();
            int rangeSize = _fromNavigators.Count;
            int behindBegin = rangeBegin + rangeSize;
            var reselect = new System.Collections.Generic.List<global::Dpr.UI.UINavigator>(rangeSize);
            bool isDataChanged = dropBegin >= memberCount;

            if (isDataChanged)
            {
                global::Pml.PokeParty pokeParty = global::PlayerWork.playerParty;

                // Walking partner handed back first.
                int pairIndex = GetPairPokemonIndex();
                if (pairIndex >= 0)
                {
                    ReturnPairPokemon(GetPartyPokemonParam(pairIndex));
                }

                // Snapshot (copies + capsules; partner offset).
                var copies = new global::Pml.PokePara.PokemonParam[rangeSize];
                var capsuleIds = new int[rangeSize];
                int pairOffset = -1;
                for (int i = 0; i < rangeSize; i++)
                {
                    int slot = rangeBegin + i;
                    global::Pml.PokePara.PokemonParam original = GetPartyPokemonParam(slot);
                    copies[i] = new global::Pml.PokePara.PokemonParam(original);
                    capsuleIds[i] = global::Dpr.BallDeco.BallDecoWork.GetAttachCapsuleId(original.GetID(), original.GetPersonalRnd(), -1, slot);
                    if (slot == pairIndex)
                    {
                        pairOffset = i;
                    }
                }

                // Members behind the range move forward by rangeSize.
                for (int slot = behindBegin; slot < memberCount; slot++)
                {
                    pokeParty.ExchangePosition((byte)slot, (byte)(slot - rangeSize));
                    if (slot == pairIndex)
                    {
                        SetPairPokemon(GetPartyPokemonParam(slot - rangeSize));
                    }
                }

                // Range written back into the last rangeSize slots.
                for (int i = 0; i < rangeSize; i++)
                {
                    int slot = memberCount - rangeSize + i;
                    pokeParty.ReplaceMember((uint)slot, copies[i]);
                    reselect.Add(party.Items[slot].navigator);
                    if (i == pairOffset)
                    {
                        SetPairPokemon(GetPartyPokemonParam(slot));
                    }
                    if (capsuleIds[i] >= 0)
                    {
                        global::Dpr.BallDeco.BallDecoWork.SetAttachCapsule(capsuleIds[i], copies[i].GetID(), copies[i].GetPersonalRnd(), -1, slot);
                    }
                }
            }

            // Shipped: targets are the drop slots (after a data change: drop slots in the empty area).
            var targets = new global::UnityEngine.Vector3[rangeSize];
            for (int i = 0; i < rangeSize; i++)
            {
                targets[i] = party.Items[dropBegin + i].GetSwapRoot().transform.position;
            }

            _twSequence = SetIconMoveSequence(rangeSize, _swapIcons.ToArray(), targets, () =>
            {
                if (isDataChanged)
                {
                    for (int slot = behindBegin, step = 0; slot < memberCount; slot++, step++)
                    {
                        reselect.Add(party.Items[rangeBegin + step].navigator);
                        global::Dpr.UI.PokemonIcon swapRoot = party.Items[slot].GetSwapRoot();
                        SetRangeSwapIcon(rangeSize + step, swapRoot);
                        global::ExtensionMethods.SetActive(swapRoot, false);
                    }
                    RestoreRangeSelect(true, false, true, reselect, null);
                }
                else
                {
                    RestoreRangeSelect(true, false, true, _fromNavigators, null);
                }
            });
        }

        // ------------------------------------------------------------------------------------------------------------------
        // MoveTrayByTray
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>One Pokemon carried from a tray cell onto an EMPTY tray cell (move, not swap).</summary>
        private void MoveTrayByTray(global::Dpr.UI.UINavigator fromNavigator, global::Dpr.UI.UINavigator toNavigator)
        {
            int fromPos = (fromNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            int toTray = _boxTray.Param.paramIndex;
            int toPos = (toNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;

            global::Dpr.Box.BoxPokemonWork.MovePokemon(_fromTrayIndex, fromPos, toTray, toPos, 1, 1, new global::Pml.PokePara.PokemonParam());
            global::Dpr.Box.BoxWork.ChangePokemon(_fromTrayIndex, fromPos, toTray, toPos);
            global::Dpr.BallDeco.BallDecoWork.MoveCapsuleExtraData(_fromTrayIndex, fromPos, toTray, toPos);

            if (!IsRangeSwap())
            {
                RestoreSelect(true, true, true, null, null);
            }
        }

        // ------------------------------------------------------------------------------------------------------------------
        // OpOpen
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Builds the whole box screen when the window opens (nine pauses).</summary>
        public System.Collections.IEnumerator OpOpen(global::UIWindowID prevWindowId)
        {
            // ---- Start-up state and box data ----
            _isControlEnable = false;
            isCancelFormChange = false;
            base.OnOpen(prevWindowId);

            _controlType = global::Dpr.UI.BoxWindow.ControlType.SelectPoke;
            _operationType = global::Dpr.UI.BoxWindow.OperationType.Default;
            _displayMode = _param.dispMode;
            _statusType = (global::Dpr.UI.BoxWindow.StatusType)global::Dpr.Box.BoxWork.GetStatusPut();

            // Number of trays (captured by the execute callback below).
            int trayCount = global::Dpr.Box.BoxWork.GetOpenTrayMax();
            if (trayCount < global::Dpr.Box.BoxWork.GetTrayMax())
            {
                bool isAllFilled = true;
                for (int tray = 0; tray < trayCount; tray++)
                {
                    if (global::Dpr.Box.BoxPokemonWork.GetPokemonCount(tray, true) < 1)
                    {
                        isAllFilled = false;
                        break;
                    }
                }
                if (isAllFilled)
                {
                    trayCount = global::Dpr.Box.BoxPokemonWork.UpdateTrayMax();
                }
            }

            SearchIndexData = global::Dpr.UI.UIManager.Instance.searchIndexData;
            global::ExtensionMethods.SetActive(_namePlate, false);
            global::ExtensionMethods.SetActive(_numberPlate, false);

            // Trade info.
            if ((_param.openType == global::Dpr.UI.BoxWindow.OpenType.TradeNPC || _param.openType == global::Dpr.UI.BoxWindow.OpenType.TradeNetwork)
                && !string.IsNullOrEmpty(_param.tradeName))
            {
                _tradeInfo.SetActive(true);
                _isTradeInfoEnable = true;
                _tradeInfoCanvasGroup = _tradeInfo.GetComponent<global::UnityEngine.CanvasGroup>();
                if (_param.openType == global::Dpr.UI.BoxWindow.OpenType.TradeNetwork)
                {
                    global::Dpr.Message.MessageWordSetHelper.SetStringWord(0, _param.tradeName, _targetLangId);
                }
                else
                {
                    global::Dpr.Message.MessageWordSetHelper.SetStringWord(0, _param.tradeName);
                }
                _traderName.SetupMessage(BoxMsgFileName, global::PcPlatform.PcGameText.Lit(3445));
            }
            else
            {
                _tradeInfo.SetActive(false);
                _isTradeInfoEnable = false;
            }

            if (_param.isShowSelectCount)
            {
                _selectCountPlate.SetActive(true);
                SetSelectCountPlate();
            }
            else
            {
                _selectCountPlate.SetActive(false);
            }

            // Normal party panel.
            global::Dpr.UI.BoxParty.BoxPartyParam partyParam = new global::Dpr.UI.BoxParty.BoxPartyParam();
            partyParam.partyType = global::Dpr.UI.BoxParty.BoxPartyParam.PartyType.Normal;
            partyParam.itemParams = new System.Collections.Generic.List<global::Dpr.UI.BoxInfinityScrollItem.BaseParam.ItemParam>();
            uint memberCount = global::PlayerWork.playerParty.GetMemberCount();
            for (int slot = 0; slot < PartyMemberNum; slot++)
            {
                global::Dpr.UI.BoxInfinityScrollItem.BaseParam.ItemParam itemParam = new global::Dpr.UI.BoxInfinityScrollItem.BaseParam.ItemParam();
                itemParam.pokemonParam = slot < memberCount ? global::PlayerWork.playerParty.GetMemberPointerConst((uint)slot) : null;
                itemParam.itemParam = new global::Dpr.UI.BoxItem.Param();
                itemParam.itemParam.scrollParam = partyParam;
                itemParam.itemParam.index = slot;
                partyParam.itemParams.Add(itemParam);
            }
            _partyNormal.Setup(partyParam);

            // Battle teams.
            var teamParams = new System.Collections.Generic.List<global::Dpr.UI.BoxInfinityScrollItem.BaseParam>();
            for (int team = 0; team < global::Dpr.Box.BoxWork.TEAM_MAX; team++)
            {
                global::Dpr.UI.BoxParty.BoxPartyParam teamParam = new global::Dpr.UI.BoxParty.BoxPartyParam();
                teamParam.partyType = global::Dpr.UI.BoxParty.BoxPartyParam.PartyType.BattleTeam;
                teamParam.paramIndex = team;
                teamParam.itemParams = new System.Collections.Generic.List<global::Dpr.UI.BoxInfinityScrollItem.BaseParam.ItemParam>();
                for (int slot = 0; slot < PartyMemberNum; slot++)
                {
                    global::Pml.PokePara.PokemonParam pokemonParam = global::Dpr.UI.UIManager.GetTeamPokemon(team, slot);
                    if (pokemonParam != null && pokemonParam.GetMonsNo() == global::Pml.MonsNo.NULL)
                    {
                        // Shipped quirk: the packed-in member of this slot is not looked at again.
                        global::Dpr.Box.BoxWork.DeletePackTeam(team, slot);
                        pokemonParam = null;
                    }
                    global::Dpr.UI.BoxInfinityScrollItem.BaseParam.ItemParam itemParam = new global::Dpr.UI.BoxInfinityScrollItem.BaseParam.ItemParam();
                    itemParam.pokemonParam = pokemonParam;
                    itemParam.itemParam = new global::Dpr.UI.BoxItem.Param();
                    itemParam.itemParam.scrollParam = teamParam;
                    itemParam.itemParam.index = slot;
                    teamParam.itemParams.Add(itemParam);
                }
                teamParams.Add(teamParam);
            }

            _battleTeamScroll.onSelectChanged = new global::UnityEngine.Events.UnityAction<global::Dpr.UI.BoxInfinityScrollItem>(OnPartySelectChanged);
            yield return _battleTeamScroll.OpSetup(teamParams); // pause 1

            // Tray list.
            var trayParams = new System.Collections.Generic.List<global::Dpr.UI.BoxInfinityScrollItem.BaseParam>();
            for (int tray = 0; tray < trayCount; tray++)
            {
                global::Dpr.UI.BoxTray.BoxTrayParam trayParam = new global::Dpr.UI.BoxTray.BoxTrayParam();
                trayParam.paramIndex = tray;
                trayParam.itemParams = new System.Collections.Generic.List<global::Dpr.UI.BoxInfinityScrollItem.BaseParam.ItemParam>();
                for (int pos = 0; pos < global::Dpr.Box.BoxWork.TRAY_POKE_MAX; pos++)
                {
                    global::Pml.PokePara.PokemonParam pokemonParam = global::Dpr.Box.BoxPokemonWork.GetPokemon(tray, pos);
                    global::Dpr.UI.BoxInfinityScrollItem.BaseParam.ItemParam itemParam = new global::Dpr.UI.BoxInfinityScrollItem.BaseParam.ItemParam();
                    itemParam.pokemonParam = pokemonParam.IsNull() ? null : pokemonParam;
                    itemParam.itemParam = new global::Dpr.UI.BoxItem.Param();
                    itemParam.itemParam.scrollParam = trayParam;
                    itemParam.itemParam.index = pos;
                    trayParam.itemParams.Add(itemParam);
                    // Shipped assigns the callback again for every position (no visible effect).
                    trayParam.setupAction = (global::Dpr.UI.BoxTray trayItem, int wallNo) => SetWallPaperImage(trayItem, wallNo);
                }
                trayParams.Add(trayParam);
            }

            _trayScroll.onSelectChanged = new global::UnityEngine.Events.UnityAction<global::Dpr.UI.BoxInfinityScrollItem>(OnTraySelectChanged);
            yield return _trayScroll.OpSetup(trayParams); // pause 2

            // ---- Layout ----
            MarkColorSet = new global::UnityEngine.Color32[]
            {
                global::Dpr.UI.UIManager.Instance.GetMarkColor(0),
                global::Dpr.UI.UIManager.Instance.GetMarkColor(1),
                global::Dpr.UI.UIManager.Instance.GetMarkColor(2),
            };
            _statusPanel.Initialize();

            _modelOpenPosX = _modelSideRoot.localPosition.x;
            _modelClosePosX = _modelOpenPosX + _modelSideRoot.sizeDelta.x;
            _modelTradeOpenPosX = _modelTradeRoot.localPosition.x;
            _modelTradeClosePosX = _modelTradeOpenPosX - _modelTradeRoot.sizeDelta.x * 2f;
            SetModelPanel(false, true, null);
            global::UnityEngine.Vector3 tradeRootPos = _modelTradeRoot.localPosition;
            _modelTradeRoot.localPosition = new global::UnityEngine.Vector3(_modelTradeClosePosX, tradeRootPos.y, tradeRootPos.z);

            // Navigator params.
            for (int i = 0; i < PartyMemberNum; i++)
            {
                global::Dpr.UI.BoxWindow.NaviParam naviParam = new global::Dpr.UI.BoxWindow.NaviParam();
                naviParam.itemType = global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party;
                naviParam.index = i;
                _naviPartyRoot.GetChild(i).GetComponent<global::Dpr.UI.UINavigator>().userParam = naviParam;
            }
            for (int i = 0; i < TrayCellWidth * TrayCellHeight; i++)
            {
                global::Dpr.UI.BoxWindow.NaviParam naviParam = new global::Dpr.UI.BoxWindow.NaviParam();
                naviParam.itemType = global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray;
                naviParam.index = i;
                _naviTrayRoot.GetChild(i).GetComponent<global::Dpr.UI.UINavigator>().userParam = naviParam;
            }

            // Start position (shipped quirk: _battleTeam when teamIndex is negative).
            global::Dpr.UI.UINavigator startNavigator;
            if (_param.isSelectParty)
            {
                global::Dpr.UI.BoxParty startParty = _param.teamIndex < 0 ? _battleTeam : _partyNormal;
                startNavigator = startParty.Items[_param.index].navigator;
            }
            else
            {
                startNavigator = _boxTray.Items[_param.index].navigator;
            }
            SetNavigate(global::Dpr.UI.UINavigator.NavigateType.None, startNavigator, false);
            _currentPokeParam = GetNaviItem(_navigator).pokemonParam;

            _cursor.SetActive(true); // Dpr.UI.Cursor's own SetActive
            global::ExtensionMethods.SetActive(_cursorBody, false);
            global::ExtensionMethods.SetActive(_rangeCursor, false);
            global::ExtensionMethods.SetActive(_rangePlate, false);
            _cursorCanvas.sortingOrder = GetComponent<global::UnityEngine.Canvas>().sortingOrder + _cursorSortOrderAddValue;
            _effectRoot.GetComponent<global::UnityEngine.Canvas>().sortingOrder = _cursorCanvas.sortingOrder + 1;

            global::UnityEngine.Rect cellRect = ((global::UnityEngine.RectTransform)_boxTray.Items[0].navigator.transform).rect;
            _trayCellSizeX = cellRect.width;
            _trayCellSizeY = cellRect.height;
            SetWallPaperImage(_boxTray, global::Dpr.Box.BoxWork.GetWallPaper(_boxTray.Param.paramIndex));

            if (_param.dispMode == global::Dpr.UI.BoxWindow.DisplayMode.Battle && _param.teamIndex > 0)
            {
                _battleTeamScroll.Jump(_param.teamIndex);
            }
            _currentTrayIndex = _param.tray;
            _currentTeamIndex = _param.teamIndex < 0 ? 0 : _param.teamIndex;
            SetOperationType(_operationType);
            SetDisplayMode(_displayMode);

            global::Dpr.UI.Keyguide keyguide = global::Dpr.UI.UIManager.Instance.GetKeyguide(null, true);
            keyguide.transform.SetParent(transform, false);
            SetupKeyguide();
            global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.S_ME047, null);
            if (_isDuckOn)
            {
                global::Audio.AudioManager.Instance.SetBgmEvent(global::AK.EVENTS.DUCKON_BGM, false);
            }

            _partyOpenPosX = _partyTrayRoot.localPosition.x;
            _partyClosePosX = _partyOpenPosX - _partyTrayRoot.sizeDelta.x;
            _boxTrayPosX = _boxTrayRoot.localPosition.x;
            _boxTraySlideX = _boxTrayPosX - _boxTrayRoot.sizeDelta.x / 2f - 8f;

            yield return OpPlayOpenWindowAnimation(prevWindowId, null); // pause 3

            // ---- After the open animation ----
            global::SmartPoint.AssetAssistant.Sequencer.update += new global::SmartPoint.AssetAssistant.Sequencer.TickCallback(OnUpdate);
            yield return null; // pause 4

            _modelView = _modelViewSide;
            _modelView.Clear(false);
            if (_tradeParam == null || _tradeParam.tradePhase < global::Dpr.UI.BoxWindow.NetTradePhase.OtherPokeConfirm)
            {
                ApplyPokemonStatusAndModel(_navigator, false, true);
                global::ExtensionMethods.SetActive(_cursorBody, true);
            }
            else
            {
                ApplyModel(_tradeParam.otherPokeParam, false);
            }
            yield return null; // pause 5

            _boxListPanel.Initialize(trayCount, _searchData);
            yield return null; // pause 6

            // Marking panel.
            _markSettingPanel.Initialize((global::Pml.PokePara.PokemonParam pokemonParam, int tray, int pos) =>
            {
                UpdatePokemonPaaram(tray, pos, pokemonParam);
                SetMarkingMode(false);
                _statusPanel.SetMarks(pokemonParam);
                global::ExtensionMethods.SetActive(_cursorBody, true);
                SetTrayNamePlate(_navigator);
                GetNaviItem(_navigator).Select(false, false);
                ApplyTray(tray < 0);
                if (tray >= 0)
                {
                    ApplyBoxList(tray);
                }
            });

            // Wall-paper selector.
            global::ExtensionMethods.SetActive(_wallPaperSelector, true);
            _wallPaperSelector.Initialize(
                () =>
                {
                    SetWallPaperSelectMode(false);
                    SetWallPaperImage(_boxTray, _wallNo);
                },
                () =>
                {
                    SetWallPaperSelectMode(false);
                    global::Dpr.Box.BoxWork.SetWallPaper(_boxTray.Param.paramIndex, _wallPaperSelector.CurrentIndex + 1);
                    _boxListPanel.SetBoxWallcolor(_boxTray.Param.paramIndex);
                },
                () =>
                {
                    SetWallPaperImage(_boxTray, _wallPaperSelector.CurrentIndex + 1);
                });
            yield return null; // pause 7

            // Search panel.
            global::ExtensionMethods.SetActive(_searchPanel, true);
            _searchPanel.Initialize(_searchData,
                () =>
                {
                    _searchDescription.Close();
                    global::ExtensionMethods.SetActive(_cursorBody, true);
                    SetSearchMode(false);
                    SetPanelsToSearchMode(false);
                },
                () =>
                {
                    _searchPanel.CreateSearchDataList(0, 0);
                    _searchSubPanel.Open(_searchPanel.SearchType, _searchPanel.CurrentDepth, _searchPanel.GetSubIndex(), _searchPanel.SearchItemList);
                    _searchData = _searchPanel.SearchData;
                    SetSearchMode(false);
                    SetSearchSubMode(true);
                    ApplyDescription();
                },
                () =>
                {
                    _searchPanel.SearchData.SetActive();
                    _searchData = _searchPanel.SearchData;
                    ApplyBoxTrayBySearch();
                    ApplyPartyTrayBySearch();
                    ApplyTeamTrayBySearch();
                    ApplyBoxListBySearch(trayCount);
                },
                () => { });

            // Search sub panel.
            global::ExtensionMethods.SetActive(_searchSubPanel, true);
            _searchSubPanel.Initialize(
                () =>
                {
                    if (_searchPanel.CurrentDepth == _searchPanel.MaxDepth)
                    {
                        _searchPanel.Open(_searchPanel.CurrentIndex, _searchSubPanel.GetMarkColors());
                        _searchSubPanel.Close();
                        SetSearchSubMode(false);
                        _searchDescription.Apply(_searchPanel.SearchData, -1, -1);
                    }
                    else
                    {
                        int subIndex;
                        if (_searchPanel.MaxDepth - _searchPanel.CurrentDepth > 1)
                        {
                            subIndex = _searchPanel.DepthIndexes[_searchPanel.CurrentDepth + 2];
                        }
                        else
                        {
                            subIndex = _searchPanel.GetSubIndex();
                        }
                        _searchPanel.CreateSearchDataList(1, subIndex);
                        _searchSubPanel.Setup(_searchPanel.SearchType, _searchPanel.CurrentDepth, _searchPanel.GetSubIndex(), _searchPanel.SearchItemList);
                        ApplyDescription();
                    }
                },
                () =>
                {
                    int chosen;
                    if (_searchPanel.CurrentDepth == 0)
                    {
                        chosen = _searchSubPanel.CurrentIndex;
                    }
                    else if (_searchPanel.CurrentDepth == _searchPanel.MaxDepth && _searchSubPanel.CurrentIndex == 0)
                    {
                        chosen = 0;
                    }
                    else
                    {
                        _searchPanel.CreateSearchDataList(-1, _searchSubPanel.CurrentIndex);
                        _searchSubPanel.Setup(_searchPanel.SearchType, _searchPanel.CurrentDepth, 0, _searchPanel.SearchItemList);
                        ApplyDescription();
                        return;
                    }
                    _searchPanel.SetSearchData(_searchPanel.SearchData, chosen, true);
                    _searchPanel.Open(_searchPanel.CurrentIndex, _searchData.mark);
                    _searchSubPanel.Close();
                    SetSearchSubMode(false);
                    _searchDescription.Apply(_searchData, -1, -1);
                },
                () =>
                {
                    ApplyDescription();
                });

            global::ExtensionMethods.SetActive(_searchDescription, true);
            _searchDescription.Initialize();
            yield return null; // pause 8

            // Swap icons.
            _swapIcon = global::UnityEngine.Object.Instantiate<global::Dpr.UI.PokemonIcon>(_swapRootPrefab, transform, false);
            _swapIcon.transform.localPosition = global::UnityEngine.Vector3.zero;
            _swapIcon.name = global::PcPlatform.PcGameText.Lit(17461);
            global::ExtensionMethods.SetActive(_swapIcon, false);
            _swapIcons = new System.Collections.Generic.List<global::Dpr.UI.PokemonIcon>(30);
            for (int i = 0; i < 30; i++)
            {
                global::Dpr.UI.PokemonIcon icon = global::UnityEngine.Object.Instantiate<global::Dpr.UI.PokemonIcon>(_swapRootPrefab, transform, false);
                icon.transform.localPosition = global::UnityEngine.Vector3.zero;
                icon.name = "SwapIcon_" + i.ToString();
                global::ExtensionMethods.SetActive(icon, false);
                _swapIcons.Add(icon);
            }
            _existSwapIndexes = new System.Collections.Generic.HashSet<int>();
            _hideIconIndexes = new System.Collections.Generic.List<int>();
            _effectIndexes = new System.Collections.Generic.List<int>();
            yield return null; // pause 9

            // ---- Finish ----
            global::UnityEngine.Shader grayShader = global::SmartPoint.AssetAssistant.AssetManager.FindShader(global::PcPlatform.PcGameText.Lit(15294));
            _matBoxButton = new global::UnityEngine.Material(grayShader);
            SetBoxButtonGray(false);
            _boxButtunImage.material = _matBoxButton;
            _boxIconImage.material = _matBoxButton;
            _matSearchButton = new global::UnityEngine.Material(grayShader);
            SetSearchButtonGray(false);
            _searchButtunImage.material = _matSearchButton;
            _searchIconImage.material = _matSearchButton;

            _input.inputEnabled = true;
            _isControlEnable = true;

            if (_param.openType == global::Dpr.UI.BoxWindow.OpenType.TradeNetwork && TradePhase == global::Dpr.UI.BoxWindow.NetTradePhase.WaitSave)
            {
                // State read once per comparison.
                if (global::UnionWork.GetBoxState() != global::UnionWork.BoxState.ERROR_OTHER
                    && global::UnionWork.GetBoxState() != global::UnionWork.BoxState.CANCEL)
                {
                    global::UnionWork.SetBoxState(global::UnionWork.BoxState.NONE);
                }
            }

            _coOpen = null;
        }

        // ------------------------------------------------------------------------------------------------------------------
        // RangeUnregistTeam
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Removes a range-selected block of members from team _fromTeamIndex and closes the gap.</summary>
        private void RangeUnregistTeam()
        {
            int startSlot = (_fromNavigators[0].userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            int length = _fromNavigators.Count;
            global::Dpr.UI.BoxParty party = GetCurrentParty();

            // Always the same slot (each deletion packs the team).
            for (int i = 0; i < length; i++)
            {
                global::Dpr.Box.BoxWork.DeletePackTeam(_fromTeamIndex, startSlot);
            }

            if (_fromTeamIndex == _battleTeam.Param.paramIndex)
            {
                for (int i = 0; i < length; i++)
                {
                    (GetNaviItem(party.Items[startSlot + i].navigator) as global::Dpr.UI.BoxPartyItem).SetIconDefault(false);
                }
            }

            // 3.-5.
            _hideIconIndexes.Clear();
            RestoreRangeSelect(true, false, false, null, null);
            FillPartyGap(_fromNavigators[0], length, false, () => ApplyTray(true));
        }

        // ------------------------------------------------------------------------------------------------------------------
        // SetRangeNavigateInTray
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>One cursor step while carrying a range; true when the cursor lands on a BoxMultiNavigator.</summary>
        private bool SetRangeNavigateInTray(global::Dpr.UI.UINavigator.NavigateType dirType, bool isSE = true)
        {
            if (dirType == global::Dpr.UI.UINavigator.NavigateType.None)
            {
                return false;
            }
            if (_navigator == null)
            {
                return false;
            }
            global::Dpr.UI.UINavigator next = _navigator.GetNavigate(dirType);
            if (next == null)
            {
                return false;
            }

            global::Dpr.UI.BoxWindow.NaviParam currentParam = _navigator.userParam as global::Dpr.UI.BoxWindow.NaviParam;
            global::Dpr.UI.BoxWindow.NaviParam nextParam = next.userParam as global::Dpr.UI.BoxWindow.NaviParam;

            // Tray <-> party crossings refused unless the range is one column wide.
            if (nextParam != null && _rangeWidth != 1)
            {
                bool isCrossing =
                    ((currentParam == null || currentParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray)
                        && nextParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party)
                    || (currentParam != null && currentParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party
                        && nextParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray);
                if (isCrossing)
                {
                    return false;
                }
            }

            global::Dpr.UI.UINavigator previous = _navigator;

            _navigator = next;
            SetNavigateFunction(dirType);

            bool isPartyTarget = nextParam != null && nextParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party;
            global::UnityEngine.Vector3 bodyPos = _cursorBody.localPosition;
            _cursorBody.localPosition = new global::UnityEngine.Vector3(isPartyTarget ? _cursorPartyOffsetX : _cursorOffsetX, bodyPos.y, 0f);

            SetCursor(isSE, null);

            // Same world delta as the cursor (no Ours change).
            global::UnityEngine.RectTransform rangeTransform = _rangeCursor.rectTransform;
            global::UnityEngine.Vector3 rangePos = rangeTransform.position;
            global::UnityEngine.Vector3 nextPos = next.transform.position;
            global::UnityEngine.Vector3 previousPos = previous.transform.position;
            rangeTransform.position = new global::UnityEngine.Vector3(
                rangePos.x + (nextPos.x - previousPos.x), rangePos.y + (nextPos.y - previousPos.y), 0f);

            bool isMulti = _navigator is global::Dpr.UI.BoxMultiNavigator;
            bool showNumber = isMulti || _navigator == _naviPartySelect;
            global::ExtensionMethods.SetActive(_numberPlate, showNumber);
            global::ExtensionMethods.SetActive(_rangePlate, !showNumber);

            return isMulti;
        }

        // ------------------------------------------------------------------------------------------------------------------
        // SwapPartyByParty
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Two normal-party members trade places.</summary>
        private void SwapPartyByParty(global::Dpr.UI.UINavigator fromNavigator, global::Dpr.UI.UINavigator toNavigator)
        {
            int fromIndex = (fromNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            int toIndex = (toNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            global::PlayerWork.playerParty.ExchangePosition((byte)fromIndex, (byte)toIndex);

            if (IsRangeSwap())
            {
                return;
            }

            RestoreSelect(true, true, true, null, null);
            SetTrayIconSwap(_swapIcons[1], toNavigator, fromNavigator, null);
        }

        // ------------------------------------------------------------------------------------------------------------------
        // SwapRegistTeamByTray
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Box Pokemon dropped on an OCCUPIED team slot: the slot is re-pointed to it.</summary>
        private void SwapRegistTeamByTray(global::Dpr.UI.UINavigator fromNavigator, global::Dpr.UI.UINavigator toNavigator)
        {
            int teamIndex = GetCurrentParty().Param.paramIndex;
            int teamSlot = (toNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            int replacedTray = global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(teamIndex, teamSlot);
            int replacedPos = global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(teamIndex, teamSlot);
            int fromPos = (fromNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;

            global::Pml.PokePara.PokemonParam pokemonParam = global::Dpr.Box.BoxPokemonWork.GetPokemon(_fromTrayIndex, fromPos);
            if (pokemonParam != null && pokemonParam.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG))
            {
                SetMessage((string)null, global::PcPlatform.PcGameText.Lit(3418), true, null, null, false);
                RestoreSelect(false, true, true, null, null);
                return;
            }

            global::Dpr.Box.BoxWork.SetTeamPokePos(teamIndex, teamSlot, _fromTrayIndex, fromPos);

            if (IsRangeSwap())
            {
                return;
            }

            RestoreSelect(true, true, true, null, null);
            _hideIconIndexes.Clear();
            ApplyTray(false);

            if (replacedTray == _currentTrayIndex)
            {
                global::Dpr.UI.UINavigator trayNavigator = _boxTray.Items[replacedPos].navigator;
                SetTrayIconSwap(_swapIcons[1], toNavigator, trayNavigator, () => ApplyTray(false));
                global::ExtensionMethods.SetActive(GetNaviItem(trayNavigator).GetSwapRoot(), true);
            }
        }

        // ------------------------------------------------------------------------------------------------------------------
        // SwapTeamPartyByParty
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>Team member dropped on an occupied team slot (same or other team): references rewritten.</summary>
        private void SwapTeamPartyByParty(global::Dpr.UI.UINavigator fromNavigator, global::Dpr.UI.UINavigator toNavigator)
        {
            int fromSlot = (fromNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            int teamIndex = GetCurrentParty().Param.paramIndex;
            int toSlot = (toNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;

            int fromTray = global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(_fromTeamIndex, fromSlot);
            int fromPos = global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(_fromTeamIndex, fromSlot);
            int toTray = global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(teamIndex, toSlot);
            int toPos = global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(teamIndex, toSlot);

            global::Dpr.Box.BoxWork.SetTeamPokePos(teamIndex, toSlot, fromTray, fromPos);
            bool isSameTeam = _fromTeamIndex == teamIndex;
            if (isSameTeam)
            {
                global::Dpr.Box.BoxWork.SetTeamPokePos(_fromTeamIndex, fromSlot, toTray, toPos);
            }
            // Shipped quirk: across two teams the source keeps its reference.

            if (IsRangeSwap())
            {
                return;
            }

            RestoreSelect(true, true, true, null, null);
            _hideIconIndexes.Clear();
            ApplyTray(false);
            if (isSameTeam)
            {
                SetTrayIconSwap(_swapIcons[1], toNavigator, fromNavigator, null);
            }
        }

        // ------------------------------------------------------------------------------------------------------------------
        // SwapTrayByTray
        // ------------------------------------------------------------------------------------------------------------------

        /// <summary>One Pokemon carried from a tray cell onto an OCCUPIED tray cell: the two trade places.</summary>
        private void SwapTrayByTray(global::Dpr.UI.UINavigator fromNavigator, global::Dpr.UI.UINavigator toNavigator)
        {
            int fromPos = (fromNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            int toTray = _boxTray.Param.paramIndex;
            int toPos = (toNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            bool isSameTray = _fromTrayIndex == toTray;

            global::Dpr.Box.BoxPokemonWork.SwapPokemon(_fromTrayIndex, fromPos, toTray, toPos);
            global::Dpr.Box.BoxWork.ChangePokemon(_fromTrayIndex, fromPos, toTray, toPos);
            global::Dpr.BallDeco.BallDecoWork.SwapCapsuleExtraData(_fromTrayIndex, fromPos, toTray, toPos);

            if (IsRangeSwap())
            {
                return;
            }

            RestoreSelect(true, true, true, null, null);
            if (isSameTray)
            {
                // Reversed: the displaced icon flies from the drop cell back to the start cell.
                SetTrayIconSwap(_swapIcons[1], toNavigator, fromNavigator, null);
            }
        }
    }
}
