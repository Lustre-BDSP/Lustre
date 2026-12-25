// Clean-room implementation of Dpr.UI.BoxWindow.SetNavigateBoxSelect, DropToBox and MoveRangeTeamByTeam, written only from
// the clean-room batch 3 spec, DropToBox, MoveRangeTeamByTeam}.spec.md and
// its interface.

using System.Collections.Generic;
using System.Linq;

namespace Dpr.UI
{
    public partial class BoxWindow
    {
        /// <summary>Moves the box cursor one step; true only when it landed on a multi navigator.</summary>
        private bool SetNavigateBoxSelect(global::Dpr.UI.UINavigator.NavigateType type, global::Dpr.UI.UINavigator navigator, bool isSE = true)
        {
            bool result = false;

            if (navigator != null)
            {
                _navigator = navigator;
            }

            // None: no step.
            if (type != global::Dpr.UI.UINavigator.NavigateType.None)
            {
                if (_navigator == null)
                {
                    return false;
                }

                global::Dpr.UI.UINavigator next = _navigator.GetNavigate(type);
                if (next == null)
                {
                    return false;
                }

                _navigator = next;
                global::Dpr.UI.BoxWindow.NaviParam naviParam = _navigator.userParam as global::Dpr.UI.BoxWindow.NaviParam;
                if (naviParam != null && naviParam.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Box)
                {
                    _lastNaviBoxTrayItem = _navigator;
                }

                if (_navigator is global::Dpr.UI.BoxMultiNavigator multi)
                {
                    // a. Row of several targets.
                    int width = _boxListPanel.CurrentNavigates.Width;
                    int half = width / 2;
                    int lastIndex = _lastNaviBoxTrayItem == null
                        ? 0
                        : (_lastNaviBoxTrayItem.userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
                    int offset = multi == _multiNavis[(int)global::Dpr.UI.BoxWindow.MultiNaviType.BoxLook] ? 0 : half;

                    // Modulo by zero yields the dividend unchanged (shipped ARM64 behaviour).
                    int column = (width == 0 ? lastIndex : lastIndex % width) - offset;
                    int count = half;
                    if (width % 2 != 0 && (column < 0 || column >= half))
                    {
                        count++;
                    }

                    int index;
                    if (type == global::Dpr.UI.UINavigator.NavigateType.Left)
                    {
                        index = count - 1;
                    }
                    else if (type == global::Dpr.UI.UINavigator.NavigateType.Right)
                    {
                        index = 0;
                    }
                    else
                    {
                        index = count == 0 ? column : column % count;
                    }

                    if (index < 0)
                    {
                        index = 0;
                    }

                    multi.SetNavigate(global::Dpr.UI.UINavigator.NavigateType.Top, index);
                    multi.SetNavigate(global::Dpr.UI.UINavigator.NavigateType.Bottom, index);
                    _lastNaviBoxTrayItem = multi.top;
                    result = true;
                }
                else if (_fromNavigator != null
                    && (_fromNavigator.userParam as global::Dpr.UI.BoxWindow.NaviParam).itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Tray)
                {
                    // b. Pick-up from a tray item in progress (naviParam must exist).
                    int tray = naviParam.index;
                    int fromTray = _fromTrayIndex;
                    _trayScroll.Apply(tray, null, _param, _searchData, _selected);
                    _trayScroll.Jump(naviParam.index);
                    if (fromTray == tray)
                    {
                        ApplyTrayAtBoxList();
                    }
                }
                else
                {
                    // c. naviParam must exist (null throws, as shipped).
                    _trayScroll.Apply(naviParam.index, null, _param, _searchData, _selected);
                    _trayScroll.Jump(naviParam.index);
                }
            }

            // Always (also for None).
            SetCursor(isSE);
            SetSelectIcons(type);
            return result;
        }

        /// <summary>
        /// Puts what the player carries into the first free places of a box picked from the list of boxes.
        /// Returns false, with the carry still going on, for the box it came from and for a box without enough room.
        /// </summary>
        private bool DropToBox(int toTrayIndex)
        {
            var start = (global::Dpr.UI.BoxWindow.NaviParam)_fromNavigator.userParam;
            bool isFromParty = start.itemType == global::Dpr.UI.BoxWindow.NaviParam.ItemType.Party;
            if (!isFromParty && toTrayIndex == _fromTrayIndex)
                return false;

            var scratch = new global::Pml.PokePara.PokemonParam();
            List<int> freeSlots = FindFreeSlotsForDrop(toTrayIndex, scratch);
            bool isRange = IsRangeSwap();
            int carriedCount = isRange ? _existSwapIndexes.Count : 1;
            if (freeSlots.Count < carriedCount)
            {
                global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_BEEP, null);
                return false;
            }

            // A single Pokemon has only _swapIcon; a rectangle has one more icon for each of its places.
            int rectangleIconCount = isRange ? _fromNavigators.Count : 0;

            // Ending the carry moves this to the box shown; the list of boxes should stay where the player was.
            int listedTrayIndex = _currentTrayIndex;

            // The box is shown while the places are still free, so that no Pokemon is there before its icon.
            _trayScroll.Jump(toTrayIndex);
            ListPlacesOfDrop(freeSlots);

            // Off before the animations start: their end turns it on again.
            _input.inputEnabled = false;

            if (isFromParty)
            {
                MoveRangeTrayByParty();
            }
            else
            {
                MoveCarriedToOtherBox(toTrayIndex, freeSlots, scratch);
                _trayScroll.Apply(toTrayIndex, null, _param, _searchData, _selected);
                RestoreRangeSelect(true, false, true, null, () => _currentTrayIndex = listedTrayIndex);
            }

            // Last, because ending the carry shows the icons once more.
            HideIconsAfterDrop(rectangleIconCount);
            global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.S_ME055, null);
            return true;
        }

        /// <summary>The slots of a box that hold neither a Pokemon nor an egg, lowest first.</summary>
        private static List<int> FindFreeSlotsForDrop(int trayIndex, global::Pml.PokePara.PokemonParam scratch)
        {
            return Enumerable.Range(0, global::Dpr.Box.BoxWork.TRAY_POKE_MAX)
                .Where(slot => !global::Dpr.Box.BoxPokemonWork.CheckPokemon(trayIndex, slot, scratch, true))
                .ToList();
        }

        /// <summary>
        /// Fills the lists that the end of the carry works with. A single Pokemon is written as a rectangle of one place.
        /// </summary>
        private void ListPlacesOfDrop(List<int> freeSlots)
        {
            if (!IsRangeSwap())
            {
                _fromNavigators ??= new List<global::Dpr.UI.UINavigator>();
                _fromNavigators.Clear();
                _fromNavigators.Add(_fromNavigator);

                _existSwapIndexes ??= new HashSet<int>();
                _existSwapIndexes.Clear();
                _existSwapIndexes.Add(0);
            }

            _toNavigators ??= new List<global::Dpr.UI.UINavigator>();
            _toNavigators.Clear();
            _toNavigators.AddRange(freeSlots.Select(slot => _boxTray.Items[slot].navigator));
        }

        /// <summary>Moves the carried Pokemon, and the records that name their places, from their box to the free slots.</summary>
        private void MoveCarriedToOtherBox(int toTrayIndex, List<int> freeSlots, global::Pml.PokePara.PokemonParam scratch)
        {
            int filled = 0;
            foreach (int carried in _existSwapIndexes.OrderBy(index => index))
            {
                int fromSlot = ((global::Dpr.UI.BoxWindow.NaviParam)_fromNavigators[carried].userParam).index;
                int toSlot = freeSlots[filled++];

                global::Dpr.Box.BoxPokemonWork.MovePokemon(_fromTrayIndex, fromSlot, toTrayIndex, toSlot, 1, 1, scratch);
                global::Dpr.Box.BoxWork.ChangePokemon(_fromTrayIndex, fromSlot, toTrayIndex, toSlot);
                global::Dpr.BallDeco.BallDecoWork.MoveCapsuleExtraData(_fromTrayIndex, fromSlot, toTrayIndex, toSlot);
            }
        }

        /// <summary>
        /// Turns off what was drawn at the cursor during the carry. The icons behind the rectangle's own stay as they
        /// are: party members that slide forward are using them.
        /// </summary>
        private void HideIconsAfterDrop(int rectangleIconCount)
        {
            _swapIcon.SetActive(false);
            _numberPlate.SetActive(false);
            for (int i = 0; i < rectangleIconCount; i++)
                _swapIcons[i].SetActive(false);
        }

        /// <summary>Finishes a range move inside the battle-team view.</summary>
        private void MoveRangeTeamByTeam()
        {
            // (_fromNavigators[0] must exist; an empty list throws, as shipped.)
            global::Dpr.UI.BoxParty toTeam = GetCurrentParty();
            int toTeamIndex = toTeam.Param.paramIndex;
            int firstTargetSlot = (_toNavigators[0].userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
            int memberCount = global::Dpr.Box.BoxWork.GetTeamPokeCount(toTeamIndex);
            int moveCount = _fromNavigators.Count;
            int firstFromSlot = (_fromNavigators[0].userParam as global::Dpr.UI.BoxWindow.NaviParam).index;

            // Dropped back where it came from.
            if (_fromTeamIndex == toTeamIndex && firstTargetSlot == firstFromSlot)
            {
                RestoreRangeSelect(false, true, true, null, null);
                return;
            }

            // Locations before the move, and of the moved members (in the FROM team).
            (int tray, int pos)[] before = new (int tray, int pos)[memberCount];
            for (int i = 0; i < memberCount; i++)
            {
                before[i] = (global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(toTeamIndex, i), global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(toTeamIndex, i));
            }

            (int tray, int pos)[] moved = new (int tray, int pos)[moveCount];
            for (int i = 0; i < moveCount; i++)
            {
                int fromSlot = (_fromNavigators[i].userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
                moved[i] = (global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(_fromTeamIndex, fromSlot), global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(_fromTeamIndex, fromSlot));
            }

            for (int i = 0; i < moveCount; i++)
            {
                int toSlot = (_toNavigators[i].userParam as global::Dpr.UI.BoxWindow.NaviParam).index;
                global::Dpr.Box.BoxWork.SetTeamPokePos(toTeamIndex, toSlot, moved[i].tray, moved[i].pos);
            }

            global::Dpr.Box.BoxWork.PackTeam(toTeamIndex);

            // Target positions (length 2 x move count; only the first move-count entries are filled).
            UnityEngine.Vector3[] toPositions = new UnityEngine.Vector3[moveCount * 2];
            for (int i = 0; i < moveCount; i++)
            {
                global::Dpr.UI.BoxPartyItem item = toTeam.Items[firstTargetSlot + i];
                toPositions[i] = item.GetSwapRoot().transform.position;
                item.SetIconDefault(false);
                for (int j = 0; j < memberCount; j++)
                {
                    if (before[j] == moved[i])
                    {
                        toTeam.Items[j].SetIconDefault(false);
                    }
                }
            }

            // Icon flight; onDone uses this call's captured count / locations (count re-read inside).
            _twSequence = SetIconMoveSequence(moveCount, _swapIcons.ToArray(), toPositions, () =>
            {
                int currentCount = global::Dpr.Box.BoxWork.GetTeamPokeCount(toTeamIndex);
                var navigators = new System.Collections.Generic.List<global::Dpr.UI.UINavigator>(6);
                var hits = new System.Collections.Generic.List<int>();

                for (int i = 0; i < currentCount; i++)
                {
                    (int tray, int pos) location = (global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(toTeamIndex, i), global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(toTeamIndex, i));
                    for (int m = 0; m < moved.Length; m++)
                    {
                        if (moved[m] == location)
                        {
                            hits.Add(i);
                            navigators.Add(toTeam.Items[i].navigator);
                            break;
                        }
                    }
                }

                for (int i = 0; i < currentCount; i++)
                {
                    (int tray, int pos) location = (global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(toTeamIndex, i), global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(toTeamIndex, i));
                    for (int j = 0; j < before.Length; j++)
                    {
                        // Every match adds; no break.
                        if (!hits.Contains(i) && j != i && before[j] == location)
                        {
                            navigators.Add(toTeam.Items[i].navigator);
                            global::Dpr.UI.BoxPartyItem item = GetNaviItem(toTeam.Items[j].navigator) as global::Dpr.UI.BoxPartyItem;
                            SetRangeSwapIcon(navigators.Count - 1, item.GetSwapRoot());
                            item.SetIconDefault(false);
                        }
                    }
                }

                RestoreRangeSelect(true, false, true, navigators, null);
                _hideIconIndexes.Clear();
                ApplyTray(false);
            });
        }
    }
}
