#if !SWITCH
// PC platform layer: HDR display output - the Options row's setting (settings.ini hdr=1 / 0, default 0).
//
// Offered only when the system reports an HDR display (SystemInfo.hdrDisplaySupportFlags and HDROutputSettings.main.available,
// which need Player Settings' allowHDRDisplaySupport) AND a scriptable render pipeline runs: the built-in pipeline has no HDR
// output. Otherwise the row is greyed out. Unity 6.7's Linux player reports no HDR support at all - measured 2026-11-19 under
// gamescope with an HDR display (--hdr-enabled --hdr-debug-force-support): flags None, not available, an 8-bit sRGB swapchain -
// Unity's own path is never offered on Linux: its player passes hdr = 0 to every swapchain it makes (UnityPlayer.so).
//
// A platform layer can offer HDR where Unity does not (PlatformState / PlatformSet; Linux URP builds: PcHdrLinux - the native
// plugin makes the swapchain HDR10 itself when the surface offers it, e.g. under gamescope --hdr-enabled).
// Unity's own path: what the pipeline does for HDR is its own business (PipelineHook; URP: PcUpscaling turns the asset's HDR
// rendering on). NOT verified: no system here reports Unity support, and URP's HDR encoding assumes linear colour (this game
// is gamma).
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace PcPlatform
{
    public static class PcHdr
    {
        // the setting (settings.ini hdr, or --set hdr=1 for a session)
        public static bool Wanted { get; private set; }
        // the pipeline's part, called with the wanted state before HDR output is switched (URP: PcUpscaling)
        public static Action<bool> PipelineHook;
        // a platform's own HDR output (bit 0: available, bit 1: on now) and its switch (Linux: PcHdrLinux)
        public static Func<int> PlatformState;
        public static Action<bool> PlatformSet;

        public static bool Supported { get { return UnitySupported || PlatformAvailable; } }

        static bool PlatformAvailable { get { return PlatformState != null && (PlatformState() & 1) != 0; } }

        // Unity's own HDR output (Windows, macOS ...). Not offered while the project renders in gamma colour space - this game
        // does: URP's HDR encode (UberPost / FinalPost) turns gamma-space colour back to sRGB values and then applies the PQ curve
        // to them as if they were linear, so every mid-tone would come out far too bright and washed out. It needs its own encode
        // (as the Linux path has, PcHdrLinux) and a Windows machine to test on; until then the row stays greyed out there.
        static bool UnitySupported
        {
            get
            {
                if (GraphicsSettings.currentRenderPipeline == null || QualitySettings.activeColorSpace != ColorSpace.Linear)
                    return false;
                if ((SystemInfo.hdrDisplaySupportFlags & HDRDisplaySupportFlags.Supported) == 0)
                    return false;
                var main = HDROutputSettings.main;
                return main != null && main.available;
            }
        }

        public static bool Active
        {
            get { return UnitySupported ? HDROutputSettings.main.active : PlatformState != null && (PlatformState() & 2) != 0; }
        }

        // the Options row is offered (Supported, or test runs with --set hdr_force_row=1: the row's look and saving can be checked
        // where no system reports HDR - nothing is switched then)
        public static bool RowEnabled { get { return Supported || PcSettingsIni.Get("hdr_force_row") == "1"; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            string v = PcSettingsIni.Get("hdr");
            Wanted = v != null && v.Trim() == "1";
            PcConfig.Log("HDR: " + (UnitySupported ? "Unity reports an HDR display"
                : PlatformAvailable ? "the display offers HDR10 (the platform's own output)"
                : "not available (Unity reports " + SystemInfo.hdrDisplaySupportFlags + (GraphicsSettings.currentRenderPipeline == null ? ", built-in pipeline" : "")
                  + (QualitySettings.activeColorSpace != ColorSpace.Linear ? ", gamma colour space" : "")
                  + (PlatformState != null ? ", platform state " + PlatformState() : "") + ")") + ", setting " + (Wanted ? "on" : "off"));
            Apply();
        }

        public static void Set(bool on, bool save)
        {
            Wanted = on;
            PcConfig.Log("HDR: " + (on ? "on" : "off") + (Supported ? "" : " (not available here)") + (save ? " (saved to settings.ini)" : ""));
            if (save)
                PcSettingsIni.Set("# hdr: 1 = HDR output on an HDR display (when the system reports one), 0 = off", "hdr=" + (on ? 1 : 0));
            Apply();
        }

        static void Apply()
        {
            if (!UnitySupported)
            {
                PlatformSet?.Invoke(Wanted);      // (also where its surface is not known yet: it applies when it is)
                return;
            }
            PipelineHook?.Invoke(Wanted);
            var main = HDROutputSettings.main;
            if (main.active != Wanted)
                main.RequestHDRModeChange(Wanted);
        }
    }
}
#endif
