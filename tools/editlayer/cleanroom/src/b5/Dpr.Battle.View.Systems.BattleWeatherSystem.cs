// Clean-room implementation of the coroutine Dpr.Battle.View.Systems.BattleWeatherSystem.ChangeWeather(BtlvWeather), written
// only from the clean-room batch 5 spec and
// its interface.
// A C# iterator method; replaces the compiler state machine <ChangeWeather>d__15 and the setter lambda <ChangeWeather>b__15_0
// (now an ordinary lambda).

namespace Dpr.Battle.View.Systems
{
    public sealed partial class BattleWeatherSystem
    {
        /// <summary>Changes the weather presentation: stop old effect, load params, play effect + sound, fade colours, commit, notify.</summary>
        private System.Collections.IEnumerator ChangeWeather(BtlvWeather weather)
        {
            if (weather == _currentWeatherParam.weather)
            {
                yield break;
            }

            BtlvWeather before = _currentWeatherParam.weather;

            // Reference test.
            if (_iPtrWeatherEffectMain is not null)
            {
                yield return EffectStop(weather);
            }

            if (!LoadWeatherParam(weather))
            {
                yield break;
            }

            // Never reset here.
            if (_currentWeatherParam.weather == BtlvWeather.BTLV_WEATHER_NONE)
            {
                _shortMode = true;
            }

            // CLOUD: no effect, no sound. NONE: no effect, sound still runs.
            BtlvWeather reservation = _reservationWeatherParam.weather;
            if (reservation != BtlvWeather.BTLV_WEATHER_CLOUD)
            {
                if (reservation != BtlvWeather.BTLV_WEATHER_NONE)
                {
                    yield return LoadWeatherEffect(
                        _reservationWeatherParam.mainFileName,
                        x => _iPtrWeatherEffectMain = x,
                        global::Dpr.SequenceEditor.SEQ_DEF_EFF_DRAWTYPE.SEQ_DEF_EFF_DRAWTYPE_NORAML);
                    yield return PlayWeatherEffect();
                }

                uint playEventId = global::Audio.AudioManager.Instance.GetIdByName(_reservationWeatherParam.registerName);
                _audio = global::Audio.AudioManager.Instance.CreateSe(playEventId);
                if (_audio != null)
                {
                    _audio.Play(null, false);
                }
            }

            // Ours: one-argument FrameToSecond (fixed 30 Hz logic rate on PC) instead of reading Application.targetFrameRate.
            int frames = _shortMode ? _reservationWeatherParam.shortTime : _reservationWeatherParam.time;
            SetColors(global::Dpr.Battle.View.Mathe.FrameToSecond(frames));

            _currentWeatherParam.SetParam(_reservationWeatherParam);

            if (_onChanged != null)
            {
                _onChanged(before, _currentWeatherParam.weather);
            }
        }
    }
}
