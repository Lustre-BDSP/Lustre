#if !SWITCH
// PC platform layer: HDR10 output on Linux, where Unity's player makes no HDR swapchain (PcHdr).
//
// The native plugin (native/lustre_fsr4/hdr_present.cpp, in liblustre_fsr4.so) does it below Unity: with the setting on and a
// surface that offers HDR10 (gamescope --hdr-enabled; the plugin sets DXVK_HDR=1 for gamescope's WSI layer), Unity's swapchain
// is made HDR10 and Unity's SDR picture is encoded into it at present (sRGB -> linear x paper white -> Rec.2020 -> PQ).
// settings.ini hdr_nits = paper white in nits (80..1000, default 203). Highlights (AutoHDR-like, the encode lifts the
// brightest SDR parts): hdr_peak_nits = what SDR white is lifted to (default 600; 0 or at most paper white = none), hdr_knee =
// the linear luminance the lift starts at (default 0.5 - about 73 % on screen; below it nothing changes), hdr_saturation = how
// coloured a pixel must be to be lifted (default 0.15; the menus and text boxes are neutral white / grey and are never lifted;
// 0 = lift neutral pixels too). Whether the surface
// offers HDR10 is known once Unity has made its swapchain (start-up).
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PcPlatform
{
    public static class PcHdrLinux
    {
        [DllImport("lustre_fsr4")] static extern int udpr_hdr_state();
        [DllImport("lustre_fsr4")] static extern void udpr_hdr_set(int on, float paperWhiteNits);
        [DllImport("lustre_fsr4")] static extern void udpr_hdr_set_highlights(float peakNits, float knee);
        [DllImport("lustre_fsr4")] static extern void udpr_hdr_set_neutral(float saturation);

        static bool broken;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (Application.platform != RuntimePlatform.LinuxPlayer || SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Vulkan)
                return;
            PcHdr.PlatformState = State;
            PcHdr.PlatformSet = Set;
        }

        static int State()
        {
            if (broken)
                return 0;
            try
            {
                return udpr_hdr_state();
            }
            catch (Exception e)          // (no plugin, or one without HDR: the row stays greyed out)
            {
                broken = true;
                UnityEngine.Debug.Log("[PcPlatform] HDR (Linux): the plugin has no HDR output - " + e.GetType().Name);
                return 0;
            }
        }

        static float Setting(string key, float fallback)
        {
            string v = PcSettingsIni.Get(key);
            return v != null && float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float n)
                ? n : fallback;
        }

        static void Set(bool on)
        {
            if (broken)
                return;
            float nits = Mathf.Clamp(Setting("hdr_nits", 203f), 80f, 1000f);
            float peak = Mathf.Clamp(Setting("hdr_peak_nits", 600f), 0f, 10000f);
            float knee = Mathf.Clamp(Setting("hdr_knee", 0.5f), 0f, 0.95f);
            float saturation = Mathf.Clamp(Setting("hdr_saturation", 0.15f), 0f, 0.5f);
            try
            {
                udpr_hdr_set_neutral(saturation);
                udpr_hdr_set_highlights(peak, knee);
                udpr_hdr_set(on ? 1 : 0, nits);
                UnityEngine.Debug.Log("[PcPlatform] HDR (Linux): " + (on ? "on" : "off") + ", paper white " + nits + " nits, highlights "
                    + (peak > nits ? "to " + peak + " nits from luminance " + knee + ", saturation " + saturation : "off") + ", state " + udpr_hdr_state());
            }
            catch (Exception e)
            {
                broken = true;
                UnityEngine.Debug.Log("[PcPlatform] HDR (Linux): the plugin has no HDR output - " + e.GetType().Name);
            }
        }
    }
}
#endif
