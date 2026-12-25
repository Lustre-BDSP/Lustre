// Clean-room implementation (pilot 2, batch 4; round 4). Written from
// specs/Dpr.UI.PoketchWindow.OnUpdate.spec.md and interface/Dpr.UI.PoketchWindow.interface.md only.
using UnityEngine;

namespace Dpr.UI
{
    public partial class PoketchWindow
    {
        private void OnUpdate(float deltaTime)
        {
            if (_voiceTimer > 0f)
                _voiceTimer -= Time.deltaTime;

            if (FieldPoketch.IsRejectPoketch())
            {
                Close(onClosed);
                return;
            }
            if (FieldPoketch.IsCloseOncePoketch())
            {
                Close(null);
                return;
            }

            // Not focused.
            bool focused = UIManager.Instance.GetCurrentUIWindow<UIWindow>() == this
                           && !global::Dpr.EvScript.EvDataManager.Instanse.IsRunningEvent()
                           && !global::Dpr.MsgWindow.MsgWindowManager.IsOpenWindow;
            if (!focused)
            {
                if (IsLarge)
                    ChangePoketchSize(false, null);
#if !SWITCH
                // Ours: losing focus ends a captured gesture without a Push, and the touch keeps being
                // sampled, so a release (or a press) made while a message or event had focus does not reach a button
                // afterwards (shipped kept _preButton and the stale touch, and could push the held button when focus returned).
                if (_preButton != null)
                {
                    _preButton.SetRelease();
                    _preButton = null;
                }
                _isTouch = global::PcPlatform.PcMouseTouch.touchCount > 0
                           && global::PcPlatform.PcMouseTouch.GetTouch(0).position != Vector2.zero;
#endif
                if (CurrentApp != null)
                    CurrentApp.OnUpdate(false, null, PoketchWindow.TouchState.None);
                return;
            }

            // Focused.
            if (_isSizeChanging)
                return;
            if (PlayerWork.isPlayerInputActive && IsLarge)
            {
                ChangePoketchSize(false, null);
                return;
            }
            _buttonR.OnUpdate(deltaTime);
            _buttonSR.OnUpdate(deltaTime);

            // Ours: the mouse counts as a touch.
            Vector2 touchPos = global::PcPlatform.PcMouseTouch.touchCount > 0
                ? global::PcPlatform.PcMouseTouch.GetTouch(0).position
                : Vector2.zero;
            bool touching = touchPos != Vector2.zero; // Unity's vector comparison (closer than 0.00001 = equal)
            bool isTouchOld = _isTouch;
            _isTouch = touching;

            // Small.
            if (!IsLarge && !IsPauseContinue)
            {
                if (touching && !isTouchOld && IsInRange(_changeButton, touchPos.x, touchPos.y))
                    _changeButton.OnPush();
                if (CurrentApp != null)
                    CurrentApp.OnUpdate(false, null, PoketchWindow.TouchState.None);
                return;
            }

            // Large or paused-continue: cursor movement.
            float unit = PcUnit;
            float moveX, moveY;
            Vector2 stick = GameController.analogStickL;
            if (stick != Vector2.zero) // Unity's vector comparison: a near-zero stick is centred
            {
                // Ours: analog speed per shipped 30 Hz frame.
                float f = global::PcPlatform.PcFrameClock.Frames;
                moveX = stick.x * _cursolMoveValue * f;
                moveY = stick.y * _cursolMoveValue * f;
            }
            else
            {
                int accel = GameController.accel;
                if ((accel & UIManager.StickLLeft) != 0)
                    moveX = -_cursolMoveValue;
                else if ((accel & UIManager.StickLRight) != 0)
                    moveX = _cursolMoveValue;
                else
                    moveX = 0f;
                if ((accel & UIManager.StickLUp) != 0)
                    moveY = _cursolMoveValue;
                else if ((accel & UIManager.StickLDown) != 0)
                    moveY = -_cursolMoveValue;
                else
                    moveY = 0f;
            }
            // Ours: UI units to world units.
            moveX *= unit;
            moveY *= unit;

            if (touching)
                SetCursorPosition(touchPos.x, touchPos.y);
            else if (moveX != 0f || moveY != 0f)
                SetCursorPosition(CursorX + moveX, CursorY + moveY);

            // Buttons.
            PoketchButton current = null;
            PoketchWindow.TouchState state = PoketchWindow.TouchState.None;
            PoketchAppBase app = CurrentApp;
            if (app != null && app.Buttons != null)
            {
                PoketchButton[] buttons = app.Buttons;
                int candidates = buttons.Length + 1;
                for (int i = 0; i < candidates; i++)
                {
                    PoketchButton button = i < buttons.Length ? buttons[i] : _changeButton;

                    if (!IsInRange(button, CursorX, CursorY))
                    {
                        if (button == _preButton)
                        {
                            bool held = touching || (GameController.on & UIManager.ButtonA) != 0;
                            // Ours: the drag limit's 1-unit margin in world units.
                            if (held && button.CanDrag && CursorX < _cursorMaxX + 1f * unit)
                            {
                                button.transform.position = new Vector3(CursorX, CursorY, 0f);
                                state = PoketchWindow.TouchState.Hold;
                                current = button;
                            }
                            else
                            {
                                button.SetRelease();
                                _preButton = null;
                                state = PoketchWindow.TouchState.Release; // shipped: the released button is not reported
                            }
                            break;
                        }
                        current = button;
                        continue;
                    }

                    // In range.
                    bool toD = false;
                    // (a) Ours: the offset in world units.
                    if (touchPos.x > _cursorMaxX && touchPos.y < _cursorMaxY - _changeButtonUnderOffset * unit)
                    {
                        _preButton = null;
                        toD = true;
                    }
                    else if (touching)
                    {
                        // (b)
                        if (!isTouchOld)
                        {
                            _preButton = button;
                            button.SetTouch();
                            state = PoketchWindow.TouchState.Touch;
                            current = button;
                            break;
                        }
                        if (button == _preButton)
                        {
                            if (button.CanDrag)
                                button.transform.position = new Vector3(Mathf.Min(CursorX, _cursorMaxX), CursorY, 0f);
                            state = PoketchWindow.TouchState.Hold;
                            current = button;
                            break;
                        }
                        toD = true;
                    }
                    else if (isTouchOld)
                    {
                        // (c) A release.
                        if (button == _preButton)
                        {
                            _preButton = null;
                            button.SetRelease();
                            if (_isSizeChanging)
                                return; // the whole update ends here
                            button.OnPush();
                            state = PoketchWindow.TouchState.Push;
                        }
                        else
                        {
                            // Not the pressed one (another, or none pressed at all).
#if !SWITCH
                            // Ours: the gesture ends for the pressed button too (shipped left a button
                            // dragged over an earlier one pressed and captured). Not reported, as in the out-of-range release.
                            if (_preButton != null)
                            {
                                _preButton.SetRelease();
                                _preButton = null;
                            }
#endif
                            state = PoketchWindow.TouchState.Release;
                        }
                        current = button;
                        break;
                    }
                    else
                    {
                        toD = true;
                    }

                    if (toD)
                    {
                        // (d) The A button.
                        if ((GameController.push & UIManager.ButtonA) != 0)
                        {
                            _preButton = button;
                            button.SetTouch();
                            state = PoketchWindow.TouchState.Touch;
                            current = button;
                            break;
                        }
                        bool aHeld = (GameController.on & UIManager.ButtonA) != 0;
                        if (aHeld && button == _preButton)
                        {
                            if (button.CanDrag)
                                button.transform.position = new Vector3(Mathf.Min(CursorX, _cursorMaxX), CursorY, 0f);
                            state = PoketchWindow.TouchState.Hold;
                            current = button;
                            break;
                        }
                        if (!aHeld && (GameController.release & UIManager.ButtonA) != 0)
                        {
                            if (button == _preButton)
                            {
                                _preButton = null;
                                button.SetRelease();
                                if (_isSizeChanging)
                                    return; // the whole update ends here
                                button.OnPush();
                                state = PoketchWindow.TouchState.Push;
                            }
                            else
                            {
                                // Not the pressed one (another, or none pressed at all).
#if !SWITCH
                                // Ours: as in (c), the pressed button is released and forgotten too.
                                if (_preButton != null)
                                {
                                    _preButton.SetRelease();
                                    _preButton = null;
                                }
#endif
                                state = PoketchWindow.TouchState.Release;
                            }
                            current = button;
                            break;
                        }
                    }

                    // (e)
                    current = button;
                }
            }

            if (CurrentApp != null)
                CurrentApp.OnUpdate(false, current, state);
            _cursorX = CursorX;
            _cursorY = CursorY;
            _touchState = state;
        }
    }
}
