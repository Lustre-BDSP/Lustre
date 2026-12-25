// Clean-room implementation of Dpr.UI.BoxWindow.OnUpdate(float), written only from
// the clean-room fast 2 spec and its interface.

namespace Dpr.UI
{
    public partial class BoxWindow
    {
        /// <summary>Per-frame update of the box screen: input gates, then the handler of the current control mode.</summary>
        private void OnUpdate(float deltaTime)
        {
            // Forced close.
            if (IsCheckCloseForce())
            {
                ExecCloseForce();
                return;
            }

            // Not the front window (Unity object inequality).
            if (global::Dpr.UI.UIManager.Instance.GetCurrentUIWindow<global::Dpr.UI.UIWindow>() != this)
            {
                return;
            }

            // Control disabled.
            if (!_isControlEnable)
            {
                return;
            }

            // Something is moving.
            if (global::Dpr.UI.BoxWindow.IsPanelTrasition || _battleTeamScroll.IsMoving || _trayScroll.IsMoving)
            {
                return;
            }

            // Open animation (an active but paused sequence does not block; an inactive one is dropped).
            if (_twSequence != null)
            {
                if (global::DG.Tweening.TweenExtensions.IsActive(_twSequence))
                {
                    if (global::DG.Tweening.TweenExtensions.IsPlaying(_twSequence))
                    {
                        return;
                    }
                }
                else
                {
                    _twSequence = null;
                }
            }

            // Network trade.
            if (UpdateNetworkTrade(deltaTime))
            {
                return;
            }

            // Message window (Unity non-null).
            if (_messageWindow != null && _messageWindow.IsEnabledInput)
            {
                return;
            }

            switch (_controlType)
            {
                case global::Dpr.UI.BoxWindow.ControlType.SelectPoke:
#if !SWITCH
                    // Ours (PC port mouse support): hover selects the slot under the pointer; the tray-arrow click handler is
                    // registered again every frame this case is reached.
                    PcHoverSlot();
                    global::PcPlatform.PcMouseHover.SetClickHandler(this, PcClickTrayArrow);
#endif
                    if (UpdateFunctionButton(deltaTime))
                    {
                        return;
                    }

                    if (UpdatePlusMinusButton(deltaTime))
                    {
                        return;
                    }

                    if (IsSwap())
                    {
                        if (UpdateSwap())
                        {
                            return;
                        }
                    }
                    else
                    {
                        if (UpdateTray(deltaTime))
                        {
                            return;
                        }
                    }

                    // Callback A (fresh UnityAction every call, shipped).
                    UpdateSelect(deltaTime, () =>
                    {
                        if (IsSwap())
                        {
                            return;
                        }

                        ApplyPokemonStatusAndModel(_navigator, false, true);
                        SetupKeyguide();
                    });
                    return;

                case global::Dpr.UI.BoxWindow.ControlType.SelectBox:
                    if (UpdateFunctionButton(deltaTime))
                    {
                        return;
                    }

                    if (UpdateBoxList(deltaTime))
                    {
                        return;
                    }

                    // Callback B (fresh UnityAction every call, shipped).
                    UpdateSelect(deltaTime, () =>
                    {
                        if (_navigator == _multiNavis[(int)global::Dpr.UI.BoxWindow.MultiNaviType.BoxLook]
                            || _navigator == _multiNavis[(int)global::Dpr.UI.BoxWindow.MultiNaviType.BoxSearch])
                        {
                            _trayScroll.Apply(_currentTrayIndex, null, _param, _searchData, _selected);
                            _trayScroll.Jump(_currentTrayIndex);
                            ApplyTrayAtBoxList();
                        }
                    });
                    return;

                case global::Dpr.UI.BoxWindow.ControlType.SetMark:
                    _markSettingPanel.OnUpdate();
                    return;

                case global::Dpr.UI.BoxWindow.ControlType.SelectWallPaper:
                    _wallPaperSelector.OnUpdate();
                    return;

                case global::Dpr.UI.BoxWindow.ControlType.SelectSearch:
                    _searchPanel.OnUpdate();
                    return;

                case global::Dpr.UI.BoxWindow.ControlType.SelectSearchSub:
                    _searchSubPanel.OnUpdate();
                    return;

                default:
                    return;
            }
        }
    }
}
