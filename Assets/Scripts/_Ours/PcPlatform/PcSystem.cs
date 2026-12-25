#if !SWITCH
// PC platform layer: which system the game runs on.
//
// The game side of Lustre (everything under _Ours except Player/ and Wwise/, and the edit layer's hooks) is compiled ONCE, into the
// edit layer bundle, and that one bundle goes into the Linux and the Windows package alike (setup/stages/product.py). So
// `#if UNITY_STANDALONE_WIN` / `_LINUX` / `_OSX` there does not mean the system the player runs on, only the one the bundle was
// compiled for: ask here instead, at run time. tools/tests/test_platform_symbols.py refuses the symbols in game-side files.
// The player's own assembly (_Ours/Player) is compiled for each system and may use them, but what the game side calls there has to
// exist on every one (PcXInput, PcSwkbdNative, PcFsr4Native).
using UnityEngine;

namespace PcPlatform
{
    public static class PcSystem
    {
        /// <summary>The Linux player (not the Linux editor).</summary>
        public static bool LinuxPlayer => Application.platform == RuntimePlatform.LinuxPlayer;

        /// <summary>The Windows player (not the Windows editor); true under Wine and Proton too.</summary>
        public static bool WindowsPlayer => Application.platform == RuntimePlatform.WindowsPlayer;

        /// <summary>The macOS player (not the macOS editor).</summary>
        public static bool MacPlayer => Application.platform == RuntimePlatform.OSXPlayer;
    }
}
#endif
