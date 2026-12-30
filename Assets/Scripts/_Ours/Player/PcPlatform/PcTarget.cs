#if !SWITCH
// PC platform layer: which system this run prepares the game for.
//
// Normally the one it runs on. "--prepare --for mac --data <folder>" prepares the game on Linux or Windows for a Mac player: a data file with
// Metal shaders, the Mac's number in its bundles, the Mac's sound folder and the game's code, which the player chooses on the Mac at its first
// start (PcPreparedFile). For tests, --for-app <Lustre.app> also puts the code into an app; it is signed afterwards (setup/lib/macsign.py).
// "--for ios" the same for an iPhone or iPad: its number, the iOS sound folder, ASTC textures as they are and no BC ones (only the newest iPhones read
// those), and the game's code as the interpreter there needs it (Lustre.Graft.PhoneReferences). The code stays in the data file: an app on iOS
// cannot take files in, and the interpreter reads it where it lies.
// "--for android" the same for an Android phone: the Vulkan shaders of Linux and Windows, ASTC textures as they are, and ETC2 for the rest, since no phone
// can be relied on to read BC.
using System.IO;
using UnityEngine;

namespace PcPlatform
{
    public static class PcTarget
    {
        /// <summary>--for as given, on a --prepare run; null without.</summary>
        public static string For => PcArgs.Has("--prepare") ? PcArgs.Get("--for") : null;

        // (what --for names goes before the system this runs on: a Mac can make a phone's files)
        static bool Is(string name, bool here) => For == null ? here : For == name;

        /// <summary>The run prepares for, or is, a Mac player.</summary>
        public static bool Mac => Is("mac", Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor);

        /// <summary>The run prepares for, or is, a player on an iPhone or iPad.</summary>
        public static bool Ios => Is("ios", Application.platform == RuntimePlatform.IPhonePlayer);

        /// <summary>The run prepares for, or is, an Android player.</summary>
        public static bool Android => Is("android", Application.platform == RuntimePlatform.Android);

        /// <summary>The player runs on a phone or tablet: its game file is made on a PC and put into the app's folder (PcPreparedFile), one app does
        /// not start another or itself again, and there is a log for the player (PcPhoneLog). LUSTRE_AS_PHONE=1 (or =iphone): a test of these on a PC.</summary>
        public static bool Phone => asPhone ??= Application.platform == RuntimePlatform.IPhonePlayer || Application.platform == RuntimePlatform.Android || PcEnvironment.Get("AS_PHONE") is "1" or "iphone";
        static bool? asPhone;

        /// <summary>The session list of the own network works: a host is heard by its broadcasts (MpBeacon). iOS gives an app those, sent or received, only with
        /// Apple's permission (the entitlement com.apple.developer.networking.multicast, Apple's technote TN3179), which Lustre's app does not have.</summary>
        public static bool LanList => lanList ??= Application.platform != RuntimePlatform.IPhonePlayer && PcEnvironment.Get("AS_PHONE") != "iphone";
        static bool? lanList;

        /// <summary>Shaders for Metal.</summary>
        public static bool Metal => Mac || Ios;

        /// <summary>The game's code is interpreted there (no code made at run time): Lustre.Graft.PhoneReferences.</summary>
#if ENABLE_IL2CPP && !UNITY_EDITOR
        public static bool Interpreted => true;                 // (also the test player on Linux)
#else
        public static bool Interpreted => Ios || Android;
#endif

        /// <summary>The system the data is for.</summary>
        public static RuntimePlatform Platform => Ios ? RuntimePlatform.IPhonePlayer : Android ? RuntimePlatform.Android : Mac ? RuntimePlatform.OSXPlayer : Application.platform;

        /// <summary>Prepares for another system than the one it runs on.</summary>
        public static bool Other => (For == "mac" && Application.platform != RuntimePlatform.OSXPlayer) || (For == "ios" && Application.platform != RuntimePlatform.IPhonePlayer) ||
            (For == "android" && Application.platform != RuntimePlatform.Android);

        /// <summary>What is wrong with --for / --for-app, or null.</summary>
        public static string Problem()
        {
            if (For == null) return null;
            if (For != "mac" && For != "ios" && For != "android") return "--for takes only: mac, ios, android";
            if (!Other) return null;
            if (string.IsNullOrWhiteSpace(PcArgs.Get("--data"))) return "--for " + For + " needs --data <folder>: this player's own data stays as it is.";
            if (For != "mac" && PcArgs.Get("--for-app") != null) return "--for-app is for a Mac app: on a phone the game's code stays in the data file.";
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
