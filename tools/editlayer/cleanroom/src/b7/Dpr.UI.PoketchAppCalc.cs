// Clean-room implementation of Dpr.UI.PoketchAppCalc.OnUpdateControl(bool, PoketchButton, PoketchWindow.TouchState), written only
// from the clean-room batch 7 spec and its interface.

namespace Dpr.UI
{
    public partial class PoketchAppCalc
    {
        /// <summary>Stick moves the key cursor over _buttonMap (wrapping, wide keys skipped); A presses the key when large.</summary>
        protected override void OnUpdateControl(bool isAppControlEnable = false, global::Dpr.UI.PoketchButton targetButton = null,
            global::Dpr.UI.PoketchWindow.TouchState state = global::Dpr.UI.PoketchWindow.TouchState.None)
        {
            if (!isAppControlEnable)
            {
                return;
            }

            if (_poketchInstance.IsLarge && (global::GameController.push & global::GameController.ButtonMask.A) != 0)
            {
                Buttons[_currentIndex].OnPush();
                return;
            }

            // One direction per frame: left, right, up, down.
            int step = 0;
            if ((global::GameController.push & global::Dpr.UI.UIManager.StickLLeft) != 0)
            {
                _cursorX--;
                step = -1;
            }
            else if ((global::GameController.push & global::Dpr.UI.UIManager.StickLRight) != 0)
            {
                _cursorX++;
                step = 1;
            }
            else if ((global::GameController.push & global::Dpr.UI.UIManager.StickLUp) != 0)
            {
                _cursorY--;
            }
            else if ((global::GameController.push & global::Dpr.UI.UIManager.StickLDown) != 0)
            {
                _cursorY++;
            }

            // Wrap once ("below zero" tested first).
            if (_cursorX < 0)
            {
                _cursorX = _btmMapWidth - 1;
            }
            else if (_cursorX >= _btmMapWidth)
            {
                _cursorX = 0;
            }
            if (_cursorY < 0)
            {
                _cursorY = _btnMapHeight - 1;
            }
            else if (_cursorY >= _btnMapHeight)
            {
                _cursorY = 0;
            }

            // Selection from the cell [row, column].
#if !SWITCH
            int movedX = _cursorX;
#endif
            global::Dpr.UI.PoketchAppCalc.CalcCode code = _buttonMap[_cursorY, _cursorX];
            if (code == global::Dpr.UI.PoketchAppCalc.CalcCode.CalcCode_Null)
            {
                _currentIndex = (int)_buttonMap[_cursorY, _cursorX - 1];
                _cursorX += step;
            }
            else
            {
                int previous = _currentIndex;
                _currentIndex = (int)code;
                if (_currentIndex == previous)
                {
                    _cursorX += step;
                }
            }
#if !SWITCH
            // Ours: after a horizontal skip the key under the cursor is selected now, as the next idle
            // call would do (shipped kept the previous key, and its marker, for one more call, so an A press right after the
            // move pressed the old key). Same wrap and wide-key rule as above, without a further step.
            if (step != 0 && _cursorX != movedX)
            {
                if (_cursorX < 0)
                {
                    _cursorX = _btmMapWidth - 1;
                }
                else if (_cursorX >= _btmMapWidth)
                {
                    _cursorX = 0;
                }
                global::Dpr.UI.PoketchAppCalc.CalcCode under = _buttonMap[_cursorY, _cursorX];
                _currentIndex = under == global::Dpr.UI.PoketchAppCalc.CalcCode.CalcCode_Null
                    ? (int)_buttonMap[_cursorY, _cursorX - 1]
                    : (int)under;
            }
#endif

            // Marker onto the selected key (every enabled frame).
            global::Dpr.UI.PoketchButton key = Buttons[_currentIndex];
            global::UnityEngine.Vector2 size = (key.transform as global::UnityEngine.RectTransform).sizeDelta;
            _cursor.transform.SetParent(key.transform);
            _cursor.transform.localPosition = new global::UnityEngine.Vector3(
                _cursorOffset.Item1 - size.x / 2f, size.y / 2f + _cursorOffset.Item2, 0f);
        }
    }
}
