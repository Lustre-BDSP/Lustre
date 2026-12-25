// Clean-room implementation (pilot 2, batch 3; round 3). Written from specs/Dpr.UI.BoxWindow.UpdateSelect.spec.md and
// interface/Dpr.UI.BoxWindow.interface.md only.
using System.Collections.Generic;
using UnityEngine.Events;

namespace Dpr.UI
{
    public partial class BoxWindow
    {
        private void UpdateSelect(float deltaTime, UnityAction onMoveComplete = null)
        {
            // A diagonal: nothing this frame. Round 3: one query for (left or right), and only when that is true one for
            // (up or down); every later rule asks its own queries where it needs them, in the order written.
            if (IsRepeatButton(UIManager.StickLLeft | UIManager.StickLRight, false)
                && IsRepeatButton(UIManager.StickLUp | UIManager.StickLDown, false))
                return;

            int teamTurn = 0;
            int boxTurn = 0;
            UINavigator.NavigateType direction = UINavigator.NavigateType.None;

            // Horizontal input, by the current navigator.
            if (_navigator == _naviPartySelect && _displayMode == BoxWindow.DisplayMode.Battle)
            {
                if (IsRepeatButton(UIManager.StickLLeft, false))
                    teamTurn = -1;
                if (IsRepeatButton(UIManager.StickLRight, false))
                    teamTurn = 1;
            }
            else if (_navigator == _multiNavis[(int)BoxWindow.MultiNaviType.BoxSelect])
            {
                if (IsRepeatButton(UIManager.StickLLeft, false))
                    boxTurn = -1;
                if (IsRepeatButton(UIManager.StickLRight, false))
                    boxTurn = 1;
            }
            else
            {
                if (IsPushButton(UIManager.StickLRight, false))
                    direction = UINavigator.NavigateType.Right;
                else if (IsRepeatButton(UIManager.StickLRight, false) && !_navigator.IsStop(UINavigator.NavigateType.Right))
                    direction = _isRepeatCancel ? UINavigator.NavigateType.None : UINavigator.NavigateType.Right;

                if (IsPushButton(UIManager.StickLLeft, false))
                    direction = UINavigator.NavigateType.Left;
                else if (IsRepeatButton(UIManager.StickLLeft, false) && !_navigator.IsStop(UINavigator.NavigateType.Left)
                    && !_isRepeatCancel)
                    direction = UINavigator.NavigateType.Left;
            }

            // Vertical input (overrides a horizontal direction; up wins over down).
            if (IsPushButton(UIManager.StickLDown, false))
                direction = UINavigator.NavigateType.Bottom;
            else if (IsRepeatButton(UIManager.StickLDown, false) && !_navigator.IsStop(UINavigator.NavigateType.Bottom)
                && !_isRepeatCancel)
                direction = UINavigator.NavigateType.Bottom;

            if (IsPushButton(UIManager.StickLUp, false))
                direction = UINavigator.NavigateType.Top;
            else if (IsRepeatButton(UIManager.StickLUp, false) && !_navigator.IsStop(UINavigator.NavigateType.Top)
                && !_isRepeatCancel)
                direction = UINavigator.NavigateType.Top;

            // No direction: page turns.
            if (direction == UINavigator.NavigateType.None)
            {
                int pageTurn = 0;
                if (IsPushButton((int)GameController.ButtonMask.L, false))
                    pageTurn = -1;
                if (IsPushButton((int)GameController.ButtonMask.R, false))
                    pageTurn = 1;

                if (pageTurn != 0)
                {
                    // Round 3: the team turns only in battle display mode (party-select navigator current, or the current
                    // navigator's item type Party); outside it L / R always turn the box.
                    bool toTeam = false;
                    if (_displayMode == BoxWindow.DisplayMode.Battle)
                    {
                        if (_navigator == _naviPartySelect)
                        {
                            toTeam = true;
                        }
                        else
                        {
                            BoxWindow.NaviParam currentParam = _navigator.userParam as BoxWindow.NaviParam;
                            toTeam = currentParam != null && currentParam.itemType == BoxWindow.NaviParam.ItemType.Party;
                        }
                    }
                    if (toTeam)
                        teamTurn = pageTurn;
                    else
                        boxTurn = pageTurn;
                }

                // Ours: a pending click on a tray arrow turns the box as L / R does; cleared on every frame reaching here.
                if (teamTurn == 0 && boxTurn == 0 && _pcTrayDir != 0)
                    boxTurn = _pcTrayDir;
                _pcTrayDir = 0;

                bool fromNavigator = _fromNavigator != null;
                BoxWindow.NaviParam fromParam = fromNavigator ? _fromNavigator.userParam as BoxWindow.NaviParam : null;

                if (teamTurn != 0)
                {
                    global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_SLIDE, null);
                    int teamCount = _battleTeamScroll.baseParams.Count;
                    // Ours: the Switch's integer rules (a zero count gives the dividend).
                    int teamIndex = global::PcPlatform.PcIntDiv.Rem(teamCount + teamTurn + _battleTeamScroll.GetParamIndex(), teamCount);
                    _battleTeamScroll.Apply(teamIndex, null, _param, _searchData, _selected);
                    if (fromNavigator && fromParam != null && fromParam.itemType == BoxWindow.NaviParam.ItemType.Party
                        && teamIndex == _fromTeamIndex)
                    {
                        _battleTeamScroll.SetSelect(teamIndex, _hideIconIndexes);
                    }
                    _battleTeamScroll.Move(teamTurn, onMoveComplete);
                    if (!fromNavigator)
                        _currentTeamIndex = teamIndex;
                    if (teamTurn < 0)
                        UITweener.PlayArrowTween(_partyArrows[0].rectTransform, UITweener.ArrowDirection.Left);
                    else
                        UITweener.PlayArrowTween(_partyArrows[1].rectTransform, UITweener.ArrowDirection.Right);
                }

                if (_displayMode == BoxWindow.DisplayMode.Battle && fromNavigator)
                    boxTurn = 0;

                if (boxTurn == 0 || _controlType == BoxWindow.ControlType.SelectBox || _boxListPanel.SelectedIndex >= 0)
                    return;

                global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_SLIDE, null);
                int trayCount = _trayScroll.baseParams.Count;
                int trayIndex = global::PcPlatform.PcIntDiv.Rem(trayCount + boxTurn + _trayScroll.GetParamIndex(), trayCount);
                List<int> hidden = null;
                if (fromNavigator && fromParam != null && fromParam.itemType == BoxWindow.NaviParam.ItemType.Tray
                    && trayIndex == _fromTrayIndex)
                {
                    hidden = _hideIconIndexes;
                }
                _trayScroll.Apply(trayIndex, hidden, _param, _searchData, _selected);
                _trayScroll.Move(boxTurn, onMoveComplete);
                if (!fromNavigator)
                    _currentTrayIndex = trayIndex;
                if (boxTurn < 0)
                    UITweener.PlayArrowTween(_trayArrows[0].rectTransform, UITweener.ArrowDirection.Left);
                else
                    UITweener.PlayArrowTween(_trayArrows[1].rectTransform, UITweener.ArrowDirection.Right);
                return;
            }

            // A direction: move the cursor.
            bool moved = SetNavigate(direction, null, true);
            _isRepeatCancel = false;
            if ((_displayMode == BoxWindow.DisplayMode.Battle && _fromNavigator != null) || _boxListPanel.SelectedIndex >= 0)
            {
                if (moved)
                {
                    if (SetNavigate(direction, null, false))
                        SetNavigate(direction, null, false);
                }
                else if (_navigator.GetNavigate(direction) is BoxMultiNavigator)
                {
                    _isRepeatCancel = true;
                }
            }

            if (onMoveComplete != null)
                onMoveComplete.Invoke();
        }
    }
}
