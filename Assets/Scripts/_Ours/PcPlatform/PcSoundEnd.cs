#if !SWITCH
// PC platform layer: a wait for the end of a sound always ends.
//
// The game waits for sounds in many places (a jingle inside a message, a cry, the healing, received item and caught fanfares, the
// evolution's music) and goes on when Wwise reports the end. On the Switch that report always comes. On a computer it can stay out:
// the output device disappears and the engine stands still with it, or the report itself is lost. The game then waited forever, with
// the buttons off: "grew to Lv. 19!" after a Rare Candy (2026-12-23).
//
// All of these waits go through two callbacks, Audio.AudioInstance's onFinished and AudioManager.onFinishBgm (the evolution's). For
// every sound somebody waits for, this ends the wait itself
//   - half a second after Wwise has stopped playing it without a report;
//   - while the engine stands still (its buffer tick, as in PcWwiseOutput), when the sound would be over by now.
// Wwise's own report comes first whenever it comes, and a sound that is still played is never cut short.
using System.Collections.Generic;
using Audio;
using UnityEngine;

namespace PcPlatform
{
    public sealed class PcSoundEnd : MonoBehaviour
    {
        const float Grace = .5f, StallSeconds = 1f, LongestWait = 20f;

        sealed class Wait
        {
            public uint Id;
            public float Since, Gone;
            public bool Seen;
        }

        /// <summary>Tests: Wwise's reports are thrown away, as when they are lost; and nothing is done about it (the game as it was).</summary>
        public static bool LoseReports, Off;

        readonly Dictionary<AudioInstance, Wait> _waits = new Dictionary<AudioInstance, Wait>();
        readonly List<AudioInstance> _over = new List<AudioInstance>();
        readonly uint[] _playing = new uint[32];
        UnityEngine.Events.UnityAction<uint> _music;
        uint _musicEvent;
        float _musicSince, _musicGone, _tickMoved;
        uint _tick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            LoseReports = Off = false;
            var go = new GameObject("PcSoundEnd") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            go.AddComponent<PcSoundEnd>();
        }

        // after AkInitializer's LateUpdate has delivered this frame's reports, or a frame later: Grace covers both
        void LateUpdate()
        {
            var manager = AudioManager._instance;
            float now = Time.realtimeSinceStartup;
            if (manager == null || !AkSoundEngine.IsInitialized())
            {
                _waits.Clear();
                _music = null;
                return;
            }
            uint tick = AkSoundEngine.GetBufferTick();
            // (an engine that is stopped on purpose while the window is not in front: the wait goes on with it)
            bool paused = !Application.isFocused && PcBackgroundAudio.StopsWhenUnfocused;
            if (tick != _tick || paused)
            {
                _tick = tick;
                _tickMoved = now;
            }
            bool stands = now - _tickMoved >= StallSeconds;
            Sounds(manager, now, stands, paused);
            Music(manager, now, stands, paused);
        }

        void Sounds(AudioManager manager, float now, bool stands, bool paused)
        {
            foreach (var w in _waits.Values) w.Seen = false;
            foreach (var sound in manager._audioInstances)
            {
                if (sound._onFinished == null || sound._playId == 0 || (sound._stateBits & AudioInstance.StateBits.PlayEnded) != 0) continue;
                if (!_waits.TryGetValue(sound, out var w) || w.Id != sound._playId)
                {
                    _waits[sound] = w = new Wait { Id = sound._playId, Since = now };
                    if (LoseReports) AkSoundEngine.CancelEventCallback(w.Id);
                }
                w.Seen = true;
                if (paused) w.Since = now;
                if (Over(AkSoundEngine.GetEventIDFromPlayingID(w.Id) != 0, now, stands, w.Since, sound._duration, ref w.Gone)) _over.Add(sound);
            }
            if (_waits.Count > 0)
            {
                List<AudioInstance> done = null;
                foreach (var w in _waits) if (!w.Value.Seen) (done ??= new List<AudioInstance>()).Add(w.Key);
                if (done != null) foreach (var sound in done) _waits.Remove(sound);
            }
            foreach (var sound in _over)
            {
                _waits.Remove(sound);
                Report("sound " + sound._playEventId, stands);
                AkSoundEngine.CancelEventCallback(sound._playId);       // (a late report would meet the next sound of this pooled object)
                AudioInstance.OnPostEvent(sound, AkCallbackType.AK_EndOfEvent, null);
            }
            _over.Clear();
        }

        // onFinishBgm stays set after its music has ended: each delegate is served once, for the event that was started before it was set
        void Music(AudioManager manager, float now, bool stands, bool paused)
        {
            if (manager.onFinishBgm != _music)
            {
                var theirs = manager.onFinishBgm;
                _music = null;
                _musicEvent = 0;
                if (theirs != null)
                {
                    _musicEvent = manager._eventId;
                    _musicSince = now;
                    _musicGone = 0f;
                    manager.onFinishBgm = _music = id =>
                    {
                        if (id == _musicEvent) _musicEvent = 0;
                        theirs(id);
                    };
                }
            }
            if (_musicEvent == 0) return;
            if (paused) _musicSince = now;
            uint count = (uint)_playing.Length;
            if (AkSoundEngine.GetPlayingIDsFromGameObject(manager.gameObject, ref count, _playing) != AKRESULT.AK_Success) count = 0;
            bool plays = false;
            for (uint i = 0; i < count && i < _playing.Length; i++)
            {
                if (AkSoundEngine.GetEventIDFromPlayingID(_playing[i]) != _musicEvent) continue;
                plays = true;
                if (LoseReports) AkSoundEngine.CancelEventCallback(_playing[i]);
            }
            if (!Over(plays, now, stands, _musicSince, manager._duration, ref _musicGone)) return;
            Report("music " + _musicEvent, stands);
            _music(_musicEvent);
        }

        static bool Over(bool plays, float now, bool stands, float since, float duration, ref float gone)
        {
            if (Off) return false;
            if (stands) return now - since >= Mathf.Clamp(duration, 1f, LongestWait) + Grace;
            if (plays) gone = 0f;
            else if (gone == 0f) gone = now;
            return gone != 0f && now - gone >= Grace;
        }

        static void Report(string what, bool stands)
        {
            PcTest.Probe("sound_end_made_up");
            PcConfig.Log("audio: no report of the end of " + what + (stands ? " (the sound engine stands still)" : "") + "; the game goes on");
        }
    }
}
#endif
