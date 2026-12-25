#if !SWITCH
// PC platform layer: which system this run prepares the game for.
//
// Normally the one it runs on. "--prepare --for mac --data <folder>" prepares the game on Linux or Windows for a Mac player: a data file with
// Metal shaders, the Mac's number in its bundles, the Mac's sound folder and the game's code, which the player chooses on the Mac at its first
// start (PcPreparedFile). For tests, --for-app <Lustre.app> also puts the code into an app; it is signed afterwards (setup/lib/macsign.py).
using System.IO;
using UnityEngine;

namespace PcPlatform
{
    public static class PcTarget
    {
        /// <summary>--for as given, on a --prepare run; null without.</summary>
        public static string For => PcArgs.Has("--prepare") ? PcArgs.Get("--for") : null;

        /// <summary>The run prepares for, or is, a Mac player: shaders for Metal.</summary>
        public static bool Mac => Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor || For == "mac";

        /// <summary>Prepares for another system than the one it runs on.</summary>
        public static bool Other => For == "mac" && Application.platform != RuntimePlatform.OSXPlayer;

        /// <summary>What is wrong with --for / --for-app, or null.</summary>
        public static string Problem()
        {
            if (For == null) return null;
            if (For != "mac") return "--for takes only: mac";
            if (Application.platform == RuntimePlatform.OSXPlayer) return null;
            if (PcArgs.Get("--data") == null) return "--for mac needs --data <folder>: this player's own data stays as it is.";
            return PcArgs.Get("--for-app") != null && Managed() == null ? "--for-app takes a Lustre.app." : null;
        }

        /// <summary>Managed/ of the player named by --for-app, or null.</summary>
        public static string Managed()
        {
            string app = PcArgs.Get("--for-app");
            if (string.IsNullOrEmpty(app)) return null;
            string dir = Path.Combine(Path.GetFullPath(app), "Contents", "Resources", "Data", "Managed");
            return File.Exists(Path.Combine(dir, "Lustre.Player.dll")) ? dir : null;
        }
    }
}
#endif
