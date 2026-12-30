// The phones' way to build the product player, for iOS (LustreProductIos) and as a test player on Linux (docs/PLAYER_PACKAGING.md 1a "Phones"): IL2CPP, no JIT, the game's code
// left out of the build and interpreted by HybridCLR when it is loaded at run time (PcGameAssembly). A developer's test build only:
// LustreProductBuild takes this way when LUSTRE_PRODUCT_HYBRID names a folder; without it nothing here runs and the desktop players
// are CoreCLR as before.
//
// LUSTRE_PRODUCT_HYBRID = a folder with the game assemblies a first start generated from the developer's own dump
//   (Assembly-CSharp.dll + the helper DLLs beside it), their references pointed at the assemblies that define the types. HybridCLR
//   reads them to decide what the player must keep (link.xml), which calls between interpreted and compiled code need a bridge
//   (struct names only as hashes) and which compiled generics need their metadata at run time. They are never copied into the player.
// The project needs the patched IL2CPP sources in Library/HybridCLR/LocalIl2CppData-<editor platform>.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HybridCLR;
using HybridCLR.Settings;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace LustreProduct
{
    internal static class LustreProductHybrid
    {
        const string GeneratedDir = "HybridCLRGenerate";        // under Assets; product.py does not know it, so each project step removes it

        /// <summary>The folder with the generated game assemblies, or null: the ordinary desktop build.</summary>
        public static string CodeDir
        {
            get
            {
                string dir = Environment.GetEnvironmentVariable("LUSTRE_PRODUCT_HYBRID");
                if (string.IsNullOrEmpty(dir))
                    return null;
                if (!File.Exists(Path.Combine(dir, "Assembly-CSharp.dll")))
                    throw new Exception("LUSTRE_PRODUCT_HYBRID has no Assembly-CSharp.dll: " + dir);
                return Path.GetFullPath(dir);
            }
        }

        /// <summary>Before BuildPlayer (the scene list is set): IL2CPP, and what HybridCLR generates from the game assemblies.</summary>
        public static void Prepare(string codeDir, NamedBuildTarget group)
        {
            PlayerSettings.SetScriptingBackend(group, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(group, ManagedStrippingLevel.Minimal);
            PlayerSettings.SetIl2CppCompilerConfiguration(group, Il2CppCompilerConfiguration.Release);
            // one compiled body per generic method instead of one per type: else 2.4 GB of C++, most of it copies, which a phone build
            // hands to the developer's Mac
            // (LUSTRE_PRODUCT_GENERICS=speed: a body per type after all, three times the C++)
            PlayerSettings.SetIl2CppCodeGeneration(group, Environment.GetEnvironmentVariable("LUSTRE_PRODUCT_GENERICS") == "speed"
                                                          ? Il2CppCodeGeneration.OptimizeSpeed : Il2CppCodeGeneration.OptimizeSize);
            string collector = Environment.GetEnvironmentVariable("LUSTRE_GC_INCREMENTAL");
            if (collector == "0" || collector == "1") PlayerSettings.gcIncremental = collector == "1";
            var settings = HybridCLRSettings.instance;           // (in memory only)
            settings.enable = true;
            settings.useGlobalIl2cpp = false;
            settings.hotUpdateAssemblies = Directory.GetFiles(codeDir, "*.dll").Select(Path.GetFileNameWithoutExtension)
                                                    .OrderBy(n => n, StringComparer.Ordinal).ToArray();
            settings.externalHotUpdateAssembliyDirs = new[] { codeDir };
            settings.outputLinkFile = GeneratedDir + "/link.xml";
            // (outside Assets: as a script of the project it would make an Assembly-CSharp of its own, and it names game types)
            settings.outputAOTGenericReferenceFile = "../Library/" + GeneratedDir + "/AOTGenericReferences.cs";
            Debug.Log("[LustreProduct] hybrid: interpreted assemblies " + string.Join(", ", settings.hotUpdateAssemblies));
            HybridCLR.Commands.PrebuildCommand.GenerateAll();
        }

        /// <summary>What a phone's app is set to, whichever phone (after its platform is chosen, before BuildPlayer).</summary>
        public static void PhoneSettings()
        {
            // the game is made for a wide screen: both ways round, never upright; unfolded it gets the inner screen
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.enableFrameTimingStats = true;                   // (PcPhoneLog)
            // The picture is made with at most this many pixels per inch and the system enlarges it: an iPhone Duo's inner screen has 5.7 million
            // pixels, twice a television's. (No property of PlayerSettings; mode 1 = Fixed DPI, it follows folding by itself.)
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            var mode = settings.FindProperty("resolutionScalingMode");
            var density = settings.FindProperty("targetPixelDensity");
            if (mode == null || density == null)
                throw new Exception("this Unity names its resolution scaling differently");
            mode.intValue = 1;
            density.intValue = PixelsPerInch;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        const int PixelsPerInch = 326;

        /// <summary>After BuildPlayer: the metadata of the compiled assemblies whose generics the game instantiates over its own types
        /// (StreamingAssets/Lustre/aot, read by PcGameAssembly).</summary>
        public static void Finish(string outDir, string streaming, BuildTarget target)
        {
            string list = File.ReadAllText(Path.Combine(Application.dataPath, "..", "Library", GeneratedDir, "AOTGenericReferences.cs"));
            list = list.Substring(list.IndexOf("PatchedAOTAssemblyList", StringComparison.Ordinal));
            list = list.Substring(0, list.IndexOf("};", StringComparison.Ordinal));
            string from = SettingsUtil.GetAssembliesPostIl2CppStripDir(target);
            string to = Path.Combine(streaming, "Lustre", "aot");
            Directory.CreateDirectory(to);
            long bytes = 0;
            int n = 0;
            foreach (Match m in Regex.Matches(list, "\"([^\"]+\\.dll)\""))
            {
                string src = Path.Combine(from, m.Groups[1].Value);
                if (!File.Exists(src))
                    throw new Exception("no stripped assembly " + src);
                File.Copy(src, Path.Combine(to, m.Groups[1].Value + ".bytes"), true);
                bytes += new FileInfo(src).Length;
                n++;
            }
            if (target == BuildTarget.StandaloneLinux64 && !File.Exists(Path.Combine(outDir, "GameAssembly.so")))
                throw new Exception("the player has no GameAssembly.so (IL2CPP)");
            Debug.Log("[LustreProduct] hybrid: metadata of " + n + " compiled assemblies, " + bytes / 1024 + " KB");
        }
    }
}
