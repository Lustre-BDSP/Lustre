// Linux: Wwise's main output through ALSA instead of PulseAudio - the Wwise side (in Wwise's own assembly, beside
// PcWwisePlatform.cs). PcPlatform.PcWwiseOutput (the game side) decides at start-up (settings.ini audio_api, ALSA's "default"
// being a sound server's plugin) and sets UseAlsa; Apply, called from AkBasePathGetter.GetCustomPlatformName, then replaces the
// advanced settings of Wwise's settings in use on Linux (its "Windows" ones, and the global ones) with copies whose
// CopyTo(AkPlatformInitSettings) sets eAudioAPI = AkAPI_ALSA, and gives the main output two channels. Why ALSA, why two: see
// PcWwiseOutput.cs.
#if UNITY_EDITOR_LINUX || (UNITY_STANDALONE_LINUX && !UNITY_EDITOR)
using System.Reflection;

public static class PcWwiseLinuxOutput
{
    /// <summary>Set by the game side before Wwise starts: the main output goes through ALSA.</summary>
    public static bool UseAlsa;
    /// <summary>Set by the game side: how many channels the main output opens with (2), or 0 to leave it to Wwise and the device.</summary>
    public static uint Channels;
    /// <summary>The game side's log (PcConfig.Log), for the one line that says the setting reached Wwise.</summary>
    public static System.Action<string> Log;

    static bool _applied, _reported;

    internal static void Apply()
    {
        if (!UseAlsa || _applied)
            return;
        var found = UnityEngine.Resources.FindObjectsOfTypeAll<AkWwiseInitializationSettings>();
        if (found == null || found.Length == 0)
            return;     // not loaded yet: the next lookup tries again
        _applied = true;
        int n = 0;
        foreach (var settings in found)
        {
            foreach (var p in settings.PlatformSettingsList)
                if (p is AkWindowsSettings w && w.AdvancedSettings != null && !(w.AdvancedSettings is AlsaWindowsAdvanced))
                {
                    w.AdvancedSettings = Copy(w.AdvancedSettings, new AlsaWindowsAdvanced());
                    SetChannels(w.UserSettings);
                    n++;
                }
            if (settings.AdvancedSettings != null && !(settings.AdvancedSettings is AlsaCommonAdvanced))
            {
                settings.AdvancedSettings = Copy(settings.AdvancedSettings, new AlsaCommonAdvanced());
                SetChannels(settings.UserSettings);
                n++;
            }
        }
        Log?.Invoke("audio output: ALSA set in " + n + " of Wwise's settings");
    }

    // (settings that name a layout of their own keep it)
    static void SetChannels(AkCommonUserSettings user)
    {
        var layout = user?.m_MainOutputSettings?.m_ChannelConfig;
        if (Channels != 2 || layout == null || layout.m_NumberOfChannels != 0 ||
            layout.m_ChannelConfigType != AkCommonOutputSettings.ChannelConfiguration.ChannelConfigType.Anonymous)
            return;
        layout.m_ChannelConfigType = AkCommonOutputSettings.ChannelConfiguration.ChannelConfigType.Standard;
        layout.m_ChannelMask = AkCommonOutputSettings.ChannelConfiguration.ChannelMask.SETUP_STEREO;
    }

    /// <summary>The settings to open the main output again with (the sound server dropped it): the same channels.</summary>
    public static AkOutputSettings Again()
    {
        var output = new AkOutputSettings();
        if (Channels == 2)
        {
            var layout = new AkChannelConfig();
            layout.SetStandard((uint)AkCommonOutputSettings.ChannelConfiguration.ChannelMask.SETUP_STEREO);
            output.channelConfig = layout;
        }
        return output;
    }

    /// <summary>The serialized settings object copied into one of the subclasses: every instance field of its type and the bases.</summary>
    static T Copy<T>(object from, T to) where T : class
    {
        for (var t = from.GetType(); t != null && t != typeof(object); t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (f.DeclaringType.IsAssignableFrom(typeof(T)))
                    f.SetValue(to, f.GetValue(from));
        return to;
    }

    static void SetAlsa(AkPlatformInitSettings settings)
    {
        settings.eAudioAPI = AkAudioAPI.AkAPI_ALSA;
        if (!_reported)
        {
            _reported = true;
            Log?.Invoke("audio output: Wwise starts on ALSA");
        }
    }

    sealed class AlsaWindowsAdvanced : AkWindowsSettings.PlatformAdvancedSettings
    {
        public override void CopyTo(AkPlatformInitSettings settings)
        {
            base.CopyTo(settings);
            SetAlsa(settings);
        }
    }

    sealed class AlsaCommonAdvanced : AkCommonAdvancedSettings
    {
        public override void CopyTo(AkPlatformInitSettings settings)
        {
            base.CopyTo(settings);
            SetAlsa(settings);
        }
    }
}
#endif
