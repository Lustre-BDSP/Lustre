// The iOS part of the product build (LustreProductBuild with -buildTarget iOS): the settings of the app, and what the exported Xcode project
// needs before it goes to a Mac. The code of the app is LustreProductHybrid's (IL2CPP, the game's code interpreted), the sound
// native/ios_sound's, and setup/lib/xcode_fix.py goes over the project afterwards (setup/stages/product.py).
using System;
using System.IO;
using System.Text.RegularExpressions;
using HybridCLR;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace LustreProduct
{
    internal static class LustreProductIos
    {
        /// <summary>Before BuildPlayer.</summary>
        public static void Settings(string identifier)
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, identifier);
            PlayerSettings.iOS.buildNumber = PlayerSettings.bundleVersion;
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
            PlayerSettings.iOS.appleEnableAutomaticSigning = true;          // (whoever builds it chooses their own team in Xcode)
            PlayerSettings.iOS.hideHomeButton = false;
            PlayerSettings.iOS.deferSystemGesturesMode = UnityEngine.iOS.SystemGestureDeferMode.All;   // (a swipe from the edge is the stick, not the system)
            PlayerSettings.iOS.requiresFullScreen = true;                    // (landscape only, and no part of a divided iPad screen)
            LustreProductHybrid.PhoneSettings();
        }

        const string LocalNetwork = "Only for multiplayer: Lustre connects to the players on your network that you host or join.";

        /// <summary>After BuildPlayer, on the exported project.</summary>
        public static void Finish(string project)
        {
            // Unity puts its own runtime sources into the project; the interpreter's in their place (UNITY_IL2CPP_PATH, what the build itself used)
            string lib = Path.Combine(project, "Il2CppOutputProject", "IL2CPP", "libil2cpp"), patched = Path.Combine(SettingsUtil.LocalIl2CppDir, "libil2cpp");
            if (!File.Exists(Path.Combine(patched, "hybridclr", "generated", "MethodBridge.inc")))
                throw new Exception("no patched runtime in " + patched);
            if (Directory.Exists(lib))
                Directory.Delete(lib, true);
            Copy(patched, lib);

            // the app's folder in the Files app: that is where the prepared game file is put. 120 Hz where the phone has it.
            // (Unity puts the app's own folder beside the project or into MainApp, by the project's settings)
            string plist = Path.Combine(project, "MainApp", "Info.plist");
            if (!File.Exists(plist))
                plist = Path.Combine(project, "Info.plist");
            string text = File.ReadAllText(plist);
            foreach (var key in new[] { "UIFileSharingEnabled", "LSSupportsOpeningDocumentsInPlace", "CADisableMinimumFrameDurationOnPhone" })
            {
                text = Regex.Replace(text, @"[ \t]*<key>" + key + @"</key>\s*<(true|false)\s*/>\r?\n?", "");
                text = text.Insert(text.LastIndexOf("</dict>", StringComparison.Ordinal), "    <key>" + key + "</key>\n    <true/>\n");
            }
            // iOS asks the player before an app reaches others on the same network (multiplayer), and shows this
            text = Regex.Replace(text, @"[ \t]*<key>NSLocalNetworkUsageDescription</key>\s*<string>[^<]*</string>\r?\n?", "");
            text = text.Insert(text.LastIndexOf("</dict>", StringComparison.Ordinal), "    <key>NSLocalNetworkUsageDescription</key>\n    <string>" + LocalNetwork + "</string>\n");
            File.WriteAllText(plist, text);
        }

        static void Copy(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(to + d.Substring(from.Length));
            foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                File.Copy(f, to + f.Substring(from.Length));
        }
    }
}
