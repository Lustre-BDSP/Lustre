#if !SWITCH
// The [DllImport]s of Lustre code that is compiled with the game (PcFsr4, PcTest). They are declared here, in Lustre.Player, so the
// phones compile them ahead of time: there the game assembly runs in HybridCLR's interpreter, which passes P/Invoke arguments raw,
// without marshaling (a string would reach C as a managed object). The callers import them with `using static`. The rest of
// Lustre's native calls live in files that are in Lustre.Player as a whole (PcSdlPad, PcFilePicker, PcHdrLinux, ...).
using System;
using System.Runtime.InteropServices;

namespace PcPlatform
{
    internal static class PcFsr4Native
    {
        // Declared on every system: the game side is one build for all of them, and CoreCLR resolves guarded callers while JITting.
        // PcFsr4 checks the system before calling the plugin; declaring the entry points does not load it.
        // the FSR 4 plugin (native/lustre_fsr4): liblustre_fsr4.so / lustre_fsr4.dll
        [DllImport("lustre_fsr4")] internal static extern int udpr_fsr4_state();
        [DllImport("lustre_fsr4")] internal static extern IntPtr udpr_fsr4_problem();
        [DllImport("lustre_fsr4")] internal static extern IntPtr udpr_fsr4_version();
        [DllImport("lustre_fsr4")] internal static extern IntPtr udpr_fsr4_event();
        [DllImport("lustre_fsr4")] internal static extern int udpr_fsr4_frame_size();
        [DllImport("lustre_fsr4")] internal static extern void udpr_fsr4_set_model(string model);
        [DllImport("lustre_fsr4")] internal static extern int udpr_fsr4_providers();
        [DllImport("lustre_fsr4")] internal static extern IntPtr udpr_fsr4_fsr4_problem();
        // NVIDIA's DLSS through Lustre's DLSS module (native/lustre_dlss): liblustre_fsr4.so only - the Windows DLL has none
        // (Windows runs Unity's own DLSS), so PcFsr4 calls them on the Linux player alone
        [DllImport("lustre_fsr4")] internal static extern int udpr_dlss_state();
        [DllImport("lustre_fsr4")] internal static extern IntPtr udpr_dlss_problem();
        [DllImport("lustre_fsr4")] internal static extern IntPtr udpr_dlss_version();
    }

    internal static class PcLibc
    {
        [DllImport("libc.so.6", EntryPoint = "readlink")]
        internal static extern IntPtr ReadLink(string path, byte[] buf, IntPtr size);
    }
}
#endif
