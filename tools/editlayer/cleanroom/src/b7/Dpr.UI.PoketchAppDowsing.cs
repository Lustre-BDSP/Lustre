// Clean-room implementation of Dpr.UI.PoketchAppDowsing.UpdateDowsing(float), written only from
// the clean-room batch 7 spec and its interface.

namespace Dpr.UI
{
    public partial class PoketchAppDowsing
    {
        /// <summary>Sonar ring animation after a tap; pulsing ring + found-item dots until the player changes grid cell.</summary>
        private void UpdateDowsing(float deltaTime)
        {
            if (_state == global::Dpr.UI.PoketchAppDowsing.PoketchAppDowsingState.None)
            {
                return;
            }

            _sonarTimeCount += deltaTime;

            float rate;
            switch (_state)
            {
                case global::Dpr.UI.PoketchAppDowsing.PoketchAppDowsingState.OnSonar:
                    rate = global::UnityEngine.Mathf.Clamp(_sonarTimeCount / _sonarTime, 0f, 1f);
                    if (!(rate >= 1f))
                    {
                        break; // draw (any rate below 1, NaN included; only a rate of 1 or more ends the pass)
                    }
                    // First pass over: nothing drawn this frame.
                    if (_result.ExistItem)
                    {
                        _state = _result.ItemPoints.Count > 0
                            ? global::Dpr.UI.PoketchAppDowsing.PoketchAppDowsingState.SonarFindItem
                            : global::Dpr.UI.PoketchAppDowsing.PoketchAppDowsingState.SonarFindItemSomewhere;
                    }
                    else
                    {
                        SetSonarAlpha(0f);
                        _state = global::Dpr.UI.PoketchAppDowsing.PoketchAppDowsingState.None;
                    }
                    return;

                case global::Dpr.UI.PoketchAppDowsing.PoketchAppDowsingState.SonarFindItem:
                case global::Dpr.UI.PoketchAppDowsing.PoketchAppDowsingState.SonarFindItemSomewhere:
                {
                    global::UnityEngine.Vector2Int position = global::EntityManager.activeFieldPlayer.gridPosition;
                    if (position != _playerPosition)
                    {
                        _findItemImageList.Clear();
                        for (int i = 0; i < _itemImages.Length; i++)
                        {
                            global::ExtensionMethods.SetActive(_itemImages[i], false);
                        }
                        SetSonarAlpha(0f);
                        _state = global::Dpr.UI.PoketchAppDowsing.PoketchAppDowsingState.None;
                        return;
                    }
                    rate = global::UnityEngine.Mathf.Clamp(_sonarTimeCount % _sonarTime / _sonarTime, 0f, 1f);
                    _playerPosition = position;
                    break;
                }

                default:
                    rate = 0f;
                    break;
            }

            // Drawing (single precision; float pi = 3.14159274).
            float angle = rate * 3.14159274f;
            float size = System.MathF.Sin(angle / 2f) * _sonarSize;
            float innerSize = System.Math.Max(size - _sonarThicness, 0f);
            _circleInner.sizeDelta = new global::UnityEngine.Vector2(innerSize, innerSize);
            _circleOuter.sizeDelta = new global::UnityEngine.Vector2(size, size);

            SetSonarAlpha(rate > 0.75f ? 1f - (rate - 0.75f) * 4f : 1f);

            float itemAlpha = System.MathF.Sin(angle);
            for (int i = 0; i < _findItemImageList.Count; i++)
            {
                _findItemImageList[i].color = new global::UnityEngine.Color(1f, 1f, 1f, itemAlpha);
            }
        }
    }
}
