// The Android part of the product build (LustreProductBuild with -buildTarget Android): the settings of the app, and the interpreter's runtime
// sources in the exported Gradle project. The code of the app is LustreProductHybrid's (IL2CPP, the game's code interpreted); setup/lib/android_app.py
// finishes the project (native/android_app, permissions, the edit layer's list) and makes the APK of it, without a network.
#if UNITY_ANDROID
using System;
using System.IO;
using System.Linq;
using HybridCLR;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace LustreProduct
{
    internal static class LustreProductAndroid
    {
        /// <summary>Before BuildPlayer.</summary>
        public static void Settings(string identifier)
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, identifier);
            EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
            EditorUserBuildSettings.development = false;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;          // (Vulkan 1.1; files in Downloads without a permission)
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel36;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;           // (GameActivity needs a library from the network)
            PlayerSettings.Android.optimizedFramePacing = false;                                  // (the same)
            PlayerSettings.Android.predictiveBackSupport = false;                                 // (the back gesture stays a key: PcInput)
            PlayerSettings.Android.splitApplicationBinary = false;
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.Android.minifyRelease = false;
            PlayerSettings.Android.renderOutsideSafeArea = true;                                  // (PcSafeArea keeps the interface clear of cameras)
            PlayerSettings.Android.startInFullscreen = true;
            PlayerSettings.Android.resizeableActivity = true;
            PlayerSettings.Android.androidIsGame = true;
            PlayerSettings.Android.androidTVCompatibility = false;
            PlayerSettings.Android.forceSDCardPermission = false;
            // Android installs an update only over a lower number: 0.1 = 100, 1.2.3 = 10203
            var version = PlayerSettings.bundleVersion.Split('.').Select(int.Parse).Concat(new[] { 0, 0, 0 }).Take(3).ToArray();
            if (version.Any(n => n < 0 || n > 99) || version.All(n => n == 0))
                throw new Exception("no version number for Android in " + PlayerSettings.bundleVersion);
            PlayerSettings.Android.bundleVersionCode = version[0] * 10000 + version[1] * 100 + version[2];
            // A thread of its own for the graphics commands
            PlayerSettings.SetMobileMTRendering(NamedBuildTarget.Android, true);
            LustreProductHybrid.PhoneSettings();
        }

        /// <summary>Where the exported project keeps what is StreamingAssets elsewhere.</summary>
        public static string Streaming(string project) => Path.Combine(project, "unityLibrary", "src", "main", "assets");

        /// <summary>After BuildPlayer, on the exported project.</summary>
        public static void Finish(string project)
        {
            // Unity puts its own runtime sources into the project; the interpreter's in their place (UNITY_IL2CPP_PATH, what the build itself used)
            string patched = Path.Combine(SettingsUtil.LocalIl2CppDir, "libil2cpp");
            if (!File.Exists(Path.Combine(patched, "hybridclr", "generated", "MethodBridge.inc")))
                throw new Exception("no patched runtime in " + patched);
            var found = Directory.GetDirectories(project, "libil2cpp", SearchOption.AllDirectories);
            if (found.Length != 1)
                throw new Exception("the exported project has " + found.Length + " libil2cpp folders: " + string.Join(", ", found));
            Directory.Delete(found[0], true);
            foreach (var d in Directory.GetDirectories(patched, "*", SearchOption.AllDirectories).Append(patched))
                Directory.CreateDirectory(found[0] + d.Substring(patched.Length));
            foreach (var f in Directory.GetFiles(patched, "*", SearchOption.AllDirectories))
                File.Copy(f, found[0] + f.Substring(patched.Length));
            Debug.Log("[LustreProduct] the interpreter's runtime is in " + found[0].Substring(project.Length));
        }
    }
}
#endif
