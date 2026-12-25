#if !SWITCH
// PC platform layer, Linux players: which audio API Wwise's main output uses, and getting its sound back when the sound server
// drops it. NOT shipped code (the Switch has no such choice).
//
// The supplied Wwise SDK (2019.2.5) outputs through PulseAudio first (AkAPI_Default = PulseAudio, then ALSA). Its PulseAudio sink
// does not check pa_stream_begin_write: once the sound server kills the stream (a PipeWire or PulseAudio restart, the output device
// removed, a routing rule whose target goes away - WirePlumber destroys a node.dont-fallback stream when its target is lost) the
// audio thread copies the next buffer into a null pointer and the game crashes (SIGSEGV in libAkSoundEngine.so).
// Its ALSA sink gets an error code from snd_pcm_writei instead and the game plays on. So on Linux the main output uses ALSA, which
// on a desktop with a sound server is still that server (pipewire-alsa or the PulseAudio ALSA plugin): sound works as before.
//
// ALSA only through a sound server's plugin (ALSA type ioplug / extplug), never a hardware device: Wwise opens "default", and a hw
// device would take the DAC away from every other program. In order:
//   1. "default" is such a plugin (pipewire-alsa or pulseaudio-alsa installed): ALSA.
//   2. "default" is not, but ALSA has the "pipewire" or the "pulse" PCM (the plugin is installed, only the package that makes it
//      the default is not - e.g. alsa-plugins without pulseaudio-alsa): this process's "default" is pointed at it (ALSA_CONFIG_PATH
//      set to <user folder>/alsa_default.conf = the configuration in use + pcm.!default "<that PCM>"), checked, then ALSA.
//   3. None: Wwise keeps its own default - PulseAudio (the crash above can come back), then ALSA, then no output at all (Wwise runs
//      with a dummy output and the game stays silent). The log says which and why, and the Sound Output row's description says
//      that no ALSA route was found (NoAlsaRoute).
// Two channels are asked for: left to itself, Wwise's ALSA sink takes the first channel map the device offers, and PipeWire's plugin
// offers MONO first (PulseAudio's offers none) - the whole game was one channel, and 3 dB louder than on Windows. A device that
// refuses two is left to Wwise as before (TakesTwoChannels).
// settings.ini `audio_api` (Options > Sound > Sound Output, PcSoundOptions): alsa (default) | pulse (Wwise's own default).
//
// Sound back after a drop: Wwise's ALSA sink does not reopen its device, so once the server dropped the stream the engine stops
// (its buffer tick, AkSoundEngine.GetBufferTick, stands still) and the game stays silent. With ALSA, a Recovery component watches the
// tick; standing still for StallSeconds while the engine is not suspended, the output is reopened with
// AkSoundEngine.ReplaceOutput(the same channels, main output 0) as soon as ALSA's "default" opens again (a restarting server:
// tried every RetrySeconds). Reopened again soon after (a rule that keeps dropping the stream), the wait doubles up to
// MaxRetrySeconds. mute=1 is applied again to the new output (PcBackgroundAudio.OutputReplaced).
//
// How the ALSA choice reaches Wwise: this side decides at start-up and sets PcWwiseLinuxOutput.UseAlsa (Wwise's own assembly,
// _Ours/Wwise); that side changes Wwise's settings when Wwise first looks them up, right before it starts (the settings asset only
// exists from the AudioManager prefab on, so nothing can be changed here at start-up).
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PcPlatform
{
    public static class PcWwiseOutput
    {
        /// <summary>ALSA was asked for but has no route to a sound server: Wwise's own default (PulseAudio) is used.</summary>
        public static bool NoAlsaRoute { get; private set; }

        static MethodInfo again;                     // PcWwiseLinuxOutput.Again: the settings to open the output with a second time

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            var report = new GameObject("PcWwiseOutput report") { hideFlags = HideFlags.HideInHierarchy };
            UnityEngine.Object.DontDestroyOnLoad(report);
            report.AddComponent<Report>();
            if (!PcSystem.LinuxPlayer)
                return;                              // (ALSA and PulseAudio are Linux's; Wwise's output elsewhere is left alone)
            string api = (PcSettingsIni.Get(PcSoundOptions.IniKey) ?? "alsa").Trim().ToLowerInvariant();
            if (api == "pulse")
            {
                PcConfig.Log("audio output: Wwise's default (PulseAudio first; audio_api=pulse)");
                return;
            }
            if (api != "alsa")
                PcConfig.Log("audio output: audio_api=" + api + " is not alsa or pulse; using alsa");
            string route;
            if (AlsaPluginOpens("default", out string why))
                route = "ALSA (\"default\" is a sound server's plugin)";
            else if ((route = PcAudioRecovery.NamedRoute(name => PointDefaultAt(name, why))) == null)
            {
                NoAlsaRoute = true;
                PcConfig.Log("audio output: ALSA \"default\" " + why + ", no \"pipewire\" or \"pulse\" PCM either; " +
                             "Wwise's default (PulseAudio first)");
                return;
            }
            // PcWwiseLinuxOutput is in Wwise's own assembly, which the player brings: found by name, so this side also builds
            // against a player made before it (that player then keeps Wwise's default, and says so)
            var hook = typeof(AkSoundEngine).Assembly.GetType("PcWwiseLinuxOutput");
            var useAlsa = hook?.GetField("UseAlsa", BindingFlags.Public | BindingFlags.Static);
            var log = hook?.GetField("Log", BindingFlags.Public | BindingFlags.Static);
            if (useAlsa == null || log == null)
            {
                PcConfig.Log("audio output: this player's Wwise has no output hook (PcWwiseLinuxOutput); Wwise's default (PulseAudio first)");
                return;
            }
            log.SetValue(null, (Action<string>)PcConfig.Log);
            bool two = TakesTwoChannels("default");
            hook.GetField("Channels", BindingFlags.Public | BindingFlags.Static)?.SetValue(null, two ? 2u : 0u);
            again = hook.GetMethod("Again", BindingFlags.Public | BindingFlags.Static);
            useAlsa.SetValue(null, true);
            if (!two) PcConfig.Log("audio output: ALSA \"default\" does not take two channels; the number is left to Wwise");
            PcConfig.Log("audio output: " + route);
            var go = new GameObject("PcWwiseOutput");
            go.hideFlags = HideFlags.HideInHierarchy;
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Recovery>();
        }

        // "default" is no sound server's plugin: point it at the "pipewire" or the "pulse" PCM when ALSA has one, for this process only
        static string PointDefaultAt(string name, string defaultWhy)
        {
            if (!AlsaPluginOpens(name, out _))
                return null;
            string file = Path.Combine(PcPaths.Cache, "alsa_default.conf");
            string previous = Environment.GetEnvironmentVariable("ALSA_CONFIG_PATH");
            try
            {
                string current = string.IsNullOrEmpty(previous) ? Path.Combine(AlsaTopDir(), "alsa.conf") : previous;
                var text = new System.Text.StringBuilder("# written by Lustre at each start (PcWwiseOutput): ALSA's \"default\" for the game only\n");
                foreach (string part in current.Split(':'))
                    if (part.Length > 0)
                        text.Append('<').Append(part).Append(">\n");
                text.Append("pcm.!default \"").Append(name).Append("\"\n");
                File.WriteAllText(file, text.ToString());
                if (setenv("ALSA_CONFIG_PATH", file, 1) != 0)
                    throw new IOException("could not set ALSA_CONFIG_PATH");
                if (AlsaPluginOpens("default", out string after))
                {
                    return "ALSA through its \"" + name + "\" PCM (\"default\" " + defaultWhy + "; " + file + ")";
                }
                PcConfig.Log("audio output: pointing ALSA \"default\" at \"" + name + "\" did not take (it " + after + ")");
            }
            catch (Exception e)
            {
                PcConfig.Log("audio output: could not point ALSA \"default\" at \"" + name + "\": " + e.Message);
            }
            if (string.IsNullOrEmpty(previous))
                unsetenv("ALSA_CONFIG_PATH");
            else
                setenv("ALSA_CONFIG_PATH", previous, 1);
            return null;
        }

        // ---- libasound / libc -----------------------------------------------------------------------------------------------------
        const int SND_PCM_STREAM_PLAYBACK = 0, SND_PCM_NONBLOCK = 1, SND_PCM_TYPE_IOPLUG = 28, SND_PCM_TYPE_EXTPLUG = 29;

        [DllImport("libasound.so.2")]
        static extern int snd_pcm_open(out IntPtr pcm, string name, int stream, int mode);

        [DllImport("libasound.so.2")]
        static extern int snd_pcm_close(IntPtr pcm);

        [DllImport("libasound.so.2")]
        static extern IntPtr snd_strerror(int errnum);

        [DllImport("libasound.so.2")]
        static extern int snd_pcm_type(IntPtr pcm);

        [DllImport("libasound.so.2")]
        static extern int snd_pcm_hw_params_malloc(out IntPtr hw);

        [DllImport("libasound.so.2")]
        static extern void snd_pcm_hw_params_free(IntPtr hw);

        [DllImport("libasound.so.2")]
        static extern int snd_pcm_hw_params_any(IntPtr pcm, IntPtr hw);

        [DllImport("libasound.so.2")]
        static extern int snd_pcm_hw_params_test_channels(IntPtr pcm, IntPtr hw, uint channels);

        [DllImport("libasound.so.2")]
        static extern IntPtr snd_config_topdir();

        // the process environment itself (Environment.SetEnvironmentVariable does not reach native code on every runtime): libasound
        // reads ALSA_CONFIG_PATH again at each open and reloads its configuration when it changed
        [DllImport("libc.so.6")]
        static extern int setenv(string name, string value, int overwrite);

        [DllImport("libc.so.6")]
        static extern int unsetenv(string name);

        static string AlsaTopDir()
        {
            try
            {
                return Marshal.PtrToStringAnsi(snd_config_topdir()) ?? "/usr/share/alsa";
            }
            catch (EntryPointNotFoundException)
            {
                return "/usr/share/alsa";
            }
        }

        /// <summary>ALSA's playback device <paramref name="name"/> opens (and is closed again at once) and is a plugin of a sound
        /// server, not hardware.</summary>
        static bool AlsaPluginOpens(string name, out string why)
        {
            why = null;
            try
            {
                int r = snd_pcm_open(out IntPtr pcm, name, SND_PCM_STREAM_PLAYBACK, SND_PCM_NONBLOCK);
                if (r < 0)
                {
                    why = "does not open: " + (Marshal.PtrToStringAnsi(snd_strerror(r)) ?? r.ToString());
                    return false;
                }
                int type = snd_pcm_type(pcm);
                snd_pcm_close(pcm);
                if (type == SND_PCM_TYPE_IOPLUG || type == SND_PCM_TYPE_EXTPLUG)
                    return true;
                why = "is ALSA type " + type + ", not a sound server's plugin";
                return false;
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                why = "no libasound.so.2";
                return false;
            }
        }

        // Whether ALSA's PCM of this name can be opened with two channels (asked, not opened for good)
        static bool TakesTwoChannels(string name)
        {
            IntPtr pcm = IntPtr.Zero, hw = IntPtr.Zero;
            try
            {
                return snd_pcm_open(out pcm, name, SND_PCM_STREAM_PLAYBACK, SND_PCM_NONBLOCK) >= 0 && snd_pcm_hw_params_malloc(out hw) >= 0 &&
                       snd_pcm_hw_params_any(pcm, hw) >= 0 && snd_pcm_hw_params_test_channels(pcm, hw, 2) == 0;
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException) { return false; }
            finally
            {
                if (hw != IntPtr.Zero) snd_pcm_hw_params_free(hw);
                if (pcm != IntPtr.Zero) snd_pcm_close(pcm);
            }
        }

        /// <summary>The channels Wwise's main output has now: "2 channels" (Wwise's C# side does not tell the sample rate).</summary>
        public static string Now(out uint channels)
        {
            var config = AkSoundEngine.GetSpeakerConfiguration();
            channels = config.uNumChannels;
            return channels + (channels == 1 ? " channel" : " channels");
        }

        // One line, on every system, once Wwise plays: what it opened. It says it again when that changes (an output opened again).
        sealed class Report : MonoBehaviour
        {
            string said;
            float next;

            void Update()
            {
                if (Time.unscaledTime < next || !AkSoundEngine.IsInitialized() || AkSoundEngine.GetBufferTick() == 0) return;
                next = Time.unscaledTime + 2f;
                string now = Now(out _);
                if (now == said) return;
                said = now;
                PcConfig.Log("audio output: Wwise plays " + now);
            }
        }

        // ---- sound back after the server dropped the stream ------------------------------------------------------------------------
        sealed class Recovery : MonoBehaviour
        {
            const float StallSeconds = 1.5f, RetrySeconds = 2f;
            bool _seen, _stalled, _waitLogged;
            uint _tick;
            float _moved, _nextTry;
            int _reopens;
            PcAudioRecovery _recovery;

            // Unity's FMOD stream uses Pulse even when Wwise uses ALSA. Only a new local
            // server warrants resetting Unity audio. Losing one Wwise stream does not.
            static DateTime? PulseStart()
            {
                string socket = Environment.GetEnvironmentVariable("PULSE_SERVER");
                if (string.IsNullOrEmpty(socket))
                {
                    var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
                    if (string.IsNullOrEmpty(runtime)) return null;
                    socket = Path.Combine(runtime, "pulse", "native");
                }
                if (socket.StartsWith("unix:", StringComparison.Ordinal)) socket = socket.Substring(5);
                if (!socket.StartsWith("/", StringComparison.Ordinal)) return null;
                try
                {
                    var f = new FileInfo(socket);
                    return f.Exists ? f.LastWriteTimeUtc : (DateTime?)null;
                }
                catch (IOException) { return null; }
                catch (UnauthorizedAccessException) { return null; }
            }

            void Awake() => _recovery = new PcAudioRecovery(PulseStart());

            static bool ResetUnityOutput()
            {
                float volume = AudioListener.volume;
                try
                {
                    bool ok = AudioSettings.Reset(AudioSettings.GetConfiguration());
                    PcConfig.Log("audio output: Unity reset after local Pulse server restart: " + ok);
                    return ok;
                }
                finally { AudioListener.volume = volume; }
            }

            void Update()
            {
                if (!AkSoundEngine.IsInitialized())
                {
                    _seen = _stalled = _waitLogged = false;
                    _nextTry = 0;
                    _recovery.Stop();
                    return;
                }
                float now = Time.realtimeSinceStartup;
                if (_recovery.PollDue(now))
                    _recovery.CheckServer(now, PulseStart(), ResetUnityOutput);
                uint tick = AkSoundEngine.GetBufferTick();
                // a moving tick, a first look, or an engine that Wwise suspends while the window is not in front (background_audio=0)
                if (!_seen || tick != _tick || (!Application.isFocused && PcBackgroundAudio.StopsWhenUnfocused))
                {
                    if (_stalled && _seen && tick != _tick)
                        PcConfig.Log("audio output: Wwise's output runs again");
                    _stalled = _waitLogged = false;
                    _seen = true;
                    _tick = tick;
                    _moved = now;
                    return;
                }
                if (now - _moved < StallSeconds || now < _nextTry)
                    return;
                if (!_stalled)
                {
                    _stalled = true;
                    PcConfig.Log("audio output: Wwise's output stopped (the sound server dropped its stream); reopening it");
                }
                if (!AlsaPluginOpens("default", out string why))
                {
                    if (!_waitLogged)
                        PcConfig.Log("audio output: waiting for the sound server (ALSA \"default\" " + why + ")");
                    _waitLogged = true;
                    _nextTry = now + RetrySeconds;
                    return;
                }
                // reopened again soon after the last time: a rule that keeps dropping the stream - wait longer each time
                float retry = _recovery.Requested(now);
                _nextTry = now + retry;
                var result = AkSoundEngine.ReplaceOutput((again?.Invoke(null, null) as AkOutputSettings) ?? new AkOutputSettings(), 0, out ulong replacement);
                // A failed request leaves the existing output in place. Keep the retry
                // deadline and leave its volume alone until Wwise accepts a replacement.
                if (result != AKRESULT.AK_Success)
                {
                    PcConfig.Log("audio output: Wwise rejected the replacement (" + result + "), retry in " + retry + " s");
                    return;
                }
                PcBackgroundAudio.OutputReplaced(replacement);
                // The Pulse compatibility service may come back after PipeWire itself.
                _recovery.Replaced(now);
                _reopens++;
                PcConfig.Log("audio output: Wwise accepted ALSA replacement (" + result + ", " + _reopens + (_reopens == 1 ? " time" : " times") +
                             (retry > RetrySeconds ? "; next try after " + retry + " s" : "") + ")");
                _moved = now;
            }
        }
    }
}
#endif
