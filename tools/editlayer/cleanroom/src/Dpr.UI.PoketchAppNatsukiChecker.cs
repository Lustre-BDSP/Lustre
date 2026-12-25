// Clean-room implementation (pilot 2, batch 3; round 3). Written from specs/Dpr.UI.PoketchAppNatsukiChecker.OnUpdate.spec.md and
// interface/Dpr.UI.PoketchApps.interface.md only.
using UnityEngine;

namespace Dpr.UI
{
    public partial class PoketchAppNatsukiChecker
    {
        private void OnUpdate(float deltaTime)
        {
            // Touching: A pushed or held, or (ours) a touch / held mouse button.
            bool touching = (GameController.push & UIManager.ButtonA) != 0
                            || (GameController.on & UIManager.ButtonA) != 0
                            || global::PcPlatform.PcMouseTouch.touchCount > 0;

            float cursorX = _poketchInstance.CursorX;
            float cursorY = _poketchInstance.CursorY;

            // Canvas rectangle in world units (the canvas object is _pokeCanvas).
            RectTransform rect = _pokeCanvas;
            Vector3 position = rect.position;
            Vector2 size = rect.sizeDelta;
            Vector2 pivot = rect.pivot;
            Vector3 scale = rect.lossyScale;
            float lowX = position.x - size.x * pivot.x * scale.x;
            float lowY = position.y - size.y * pivot.y * scale.y;
            float highX = position.x + size.x * (1f - pivot.x) * scale.x;
            float highY = position.y + size.y * (1f - pivot.y) * scale.y;

            // Ours: the margin converted from UI units to world units.
            float margin = _displayMargin * _poketchInstance.PcUnit;

            bool inside = cursorX >= lowX - margin && cursorX <= highX + margin
                          && cursorY >= lowY - margin && cursorY <= highY + margin;
            if (!inside)
            {
#if !SWITCH
                // Ours: a release outside the canvas still ends the hold (shipped skipped it, so the
                // pets kept their touch pose and the next touch inside counted as the old hold, long-press time included).
                // Time not touching outside counts toward the double-tap window too, so a touch long after such a release is
                // not taken for a second tap.
                if (!touching)
                {
                    _releaseTimeCount += deltaTime;
                    if (_isTouchOld)
                    {
                        _touchTimeCount = 0f;
                        for (int i = 0; i < _activePokeIcons.Count; i++)
                            _activePokeIcons[i].OnReleaseDispaly();
                        _isTouchOld = false;
                    }
                }
#endif
                return; // otherwise timers and _isTouchOld keep their values
            }

            if (touching)
            {
                // Round 3: the ratio size / (size x lossy scale) is computed first, then multiplied.
                float ratioX = size.x / (size.x * scale.x);
                float localX = (cursorX - lowX) * ratioX;
                float ratioY = size.y / (size.y * scale.y);
                float localY = (cursorY - lowY) * ratioY;
                float rateX = localX / size.x;
                float rateY = localY / size.y;
                Vector2 centred = new Vector2(size.x * (rateX - 0.5f), size.y * (rateY - 0.5f));

                _touchTimeCount += deltaTime;
                if (_isTouchOld)
                {
                    if (_touchTimeCount > _touchTime)
                    {
                        for (int i = 0; i < _activePokeIcons.Count; i++)
                            _activePokeIcons[i].OnTouchDispaly(centred);
                    }
                }
                else
                {
                    if (_releaseTimeCount <= _touchTime)
                    {
                        global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.S_FI302, null);
                        for (int i = 0; i < _activePokeIcons.Count; i++)
                            _activePokeIcons[i].OnDoubleTap();
                    }
                    _releaseTimeCount = 0f;
                }
            }
            else
            {
                _releaseTimeCount += deltaTime;
                if (_isTouchOld)
                {
                    _touchTimeCount = 0f;
                    for (int i = 0; i < _activePokeIcons.Count; i++)
                        _activePokeIcons[i].OnReleaseDispaly();
                }
            }

            _isTouchOld = touching;
        }
    }
}
