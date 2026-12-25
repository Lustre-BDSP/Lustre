// BDSP PC rebuild - the real Windows build. Editor only. NOTHING here runs by itself:
// menu BDSP/Windows Build/..., or `-executeMethod BdspWinBuild.WinBuild.<Method>` (the editor then exits with 0 = OK, 1 = failed).
//
// The editor play path loads every asset through UnityEditorProxy + AssetDatabase (StartupSettings._assetBundleTarget = 0); a player
// has no AssetDatabase. What the player needs, as the shipped game had it:
//   1. Windows x64 AssetBundles for the 13,651 shipped bundles (bundle_plan.tsv in the work folder, from setup/stages/winbuild_plan.py):
//      shipped names, shipped language variants, the SHIPPED container keys as addressable names (AssetBundle.LoadAsset(
//      "assets/...png") keeps matching although AssetRipper renamed files). ONE BuildAssetBundles call - 7,327 shipped dependency
//      edges cross the sub-projects. Output build/bundles_win64/ (outside the project; the legacy pipeline rebuilds incrementally).
//   2. The Windows Dpr.bin from the game's own AssetBundleDownloadManifest.Load(targetPath, AssetBundleManifest, callback) (the
//      developers' tool path); each record keeps the SHIPPED projectName / assetPaths / scene flag, the shipped record order and
//      variant list; the 9 shipped records whose bundles never shipped (debug / tool scenes) are carried unchanged.
//      -> build/manifest_win64/Dpr.bin, re-read with the game's own loader and compared with the shipped one.
//   3. The player: level0 only (the shipped build's one scene), CoreCLR on the desktops (HybridCLR is for iOS and
//      Android only; the generated game assembly is installed into Managed/ at first run, so no
//      managed stripping: it may call anything), engine code stripping off, the bundle build's manifest as
//      assetBundleManifestPath, IL2CPP / cl.exe temp on E:, Vulkan on Windows, StartupSettings target StreamingAssets (3) for the build only, Wwise's pre-build bank copy OFF for the build (its post-build
//      step DELETES the destination folder = our shipped banks), the Switch bundles in Assets/StreamingAssets/AssetAssistant moved
//      aside for the build (Unity copies StreamingAssets whole), then the Windows bundles HARD-LINKED (no extra disk) into
//      <player>/Lustre_Data/StreamingAssets/AssetAssistant/<projectName>/<bundle> + Dpr.bin. Every change is restored in `finally`.
// Optional: "Editor play: from Windows bundles" = StartupSettings target RuntimeLocation (2) + URI on a hard-link layout, the
// developers' own editor-against-bundles mode; "back to AssetDatabase" restores the exact StartupSettings bytes.
// Reports: reports/<step>_<stamp>.txt in the work folder; the last log line is "BDSP_WINBUILD_DONE <step> OK|FAILED".
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using SmartPoint.AssetAssistant;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace BdspWinBuild
{
    public static class WinBuild
    {
        // ---- layout ------------------------------------------------------------------------------------------------------------
        static string Project { get { return Path.GetFullPath(Directory.GetCurrentDirectory()); } }
        static string Root { get { return Path.GetFullPath(Path.Combine(Project, "..")); } }
        // the automated setup (setup/setup.py) passes BDSP_SETUP_WORK (its work folder) and BDSP_DUMP_DATA (the dump's romfs/Data):
        // inputs + reports then live in <work>/build, output in <project>/Builds; without them the workspace layout (Root = ..)
        static string SetupWork { get { return Environment.GetEnvironmentVariable("BDSP_SETUP_WORK"); } }
        static string Work { get { return string.IsNullOrEmpty(SetupWork) ? Path.Combine(Root, "work", "winbuild") : Path.Combine(SetupWork, "build"); } }
        static string Reports { get { return Path.Combine(Work, "reports"); } }
        static string Backups { get { return Path.Combine(Work, "backup"); } }
        static string StateFile { get { return Path.Combine(Work, "STATE.txt"); } }
        static string Plan(bool subset) { return Path.Combine(Work, subset ? "bundle_plan_subset.tsv" : "bundle_plan.tsv"); }
        static string ShippedManifest
        {
            get
            {
                var data = Environment.GetEnvironmentVariable("BDSP_DUMP_DATA");
                return Path.Combine(string.IsNullOrEmpty(data) ? Path.Combine(Root, "romfs", "Data") : data, "StreamingAssets", "AssetAssistant", "Dpr.bin");
            }
        }
        static string BuildRoot { get { return string.IsNullOrEmpty(SetupWork) ? Path.Combine(Root, "build") : Path.Combine(Project, "Builds"); } }
        // ---- target: Windows x64 (default, unchanged) or Linux x64 (BDSP_BUILD_TARGET=linux64 - setup config build_target) ---------
        // Linux: the same bundles, manifest and CoreCLR player steps for StandaloneLinux64 into *_linux64 folders; Vulkan only
        // (desktop graphics are Vulkan only). Bundles carry shaders compiled for that same graphics API.
        // The Wwise Linux plugins are copied into the player (AkPluginActivator only deploys plugins a PluginInfo.xml of
        // the platform lists, and the project's banks have the Windows one only).
        // The optional .NET 10 compilation (com.bovinelabs.unity7net10, a local tool until Unity 7 offers it itself; not part of
        // this repository): once its Setup has run (.unity7-net10/profile.json), the assemblies it marks (csc.rsp with
        // /define:UNITY7_NET10) are compiled against .NET 10, gated by its define UNITY7_NET10_ENABLED. That define is
        // project-wide and comes and goes with the editor's start and quit, so the player build names it itself. Without the
        // tool nothing changes: those assemblies are optional and nothing depends on them.
        static string[] Net10Defines()
        {
            string profile = Path.Combine(Path.GetDirectoryName(Application.dataPath), ".unity7-net10", "profile.json");
            return File.Exists(profile) ? new[] { "UNITY7_NET10_ENABLED" } : null;
        }

        static bool Linux { get { return string.Equals(Environment.GetEnvironmentVariable("BDSP_BUILD_TARGET"), "linux64", StringComparison.OrdinalIgnoreCase); } }
        // BDSP_BUILD_TARGET=android: the 8 bundles holding shaders (for the Android shader pack, through the subset plan) and a
        // player without game content (BuildPlayerAndroid); the project for it holds only the player's own assets
        static bool Android { get { return string.Equals(Environment.GetEnvironmentVariable("BDSP_BUILD_TARGET"), "android", StringComparison.OrdinalIgnoreCase); } }
        static BuildTarget Target { get { return Android ? BuildTarget.Android : Linux ? BuildTarget.StandaloneLinux64 : BuildTarget.StandaloneWindows64; } }
        static string Tag { get { return Android ? "android" : Linux ? "linux64" : "win64"; } }
        static readonly GraphicsDeviceType[] AndroidApis = { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 };
        const string AndroidId = "org.udpr.dpr";

        // the active target, IL2CPP arm64 (the phones; the Wwise libs have no x86_64), Vulkan then GLES3, an APK
        static bool EnsureAndroid(Report r)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                r.Line("switching the active build target to Android");
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                {
                    r.Error("could not switch the active build target to Android (is Unity's Android module installed?)");
                    return false;
                }
            }
            if (PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android) != ScriptingImplementation.IL2CPP)
                PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            // BDSP_ANDROID_ABI=x86_64 (or arm64+x86_64): an emulator test build that runs on an x86_64 AVD natively - arm64-only APKs go
            // through the emulator's ARM translation (libndk_translation), which phones don't have. Wwise ships no x86_64 Android
            // library: such a build has no sound.
            string abi = Environment.GetEnvironmentVariable("BDSP_ANDROID_ABI") ?? "arm64";
            var arch = abi == "x86_64" ? AndroidArchitecture.X86_64 : abi == "arm64+x86_64" ? AndroidArchitecture.ARM64 | AndroidArchitecture.X86_64 : AndroidArchitecture.ARM64;
            if (PlayerSettings.Android.targetArchitectures != arch)
                PlayerSettings.Android.targetArchitectures = arch;
            if (PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android) || !PlayerSettings.GetGraphicsAPIs(BuildTarget.Android).SequenceEqual(AndroidApis))
            {
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, AndroidApis);
            }
            string id = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);
            if (string.IsNullOrEmpty(id) || id.StartsWith("com.DefaultCompany", StringComparison.Ordinal) || id.StartsWith("com.Unity", StringComparison.Ordinal))
                PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, AndroidId);
            EditorUserBuildSettings.buildAppBundle = false;
            // landscape only, either way up (the game is laid out for a landscape screen)
            if (PlayerSettings.defaultInterfaceOrientation != UIOrientation.AutoRotation || !PlayerSettings.allowedAutorotateToLandscapeLeft
                || !PlayerSettings.allowedAutorotateToLandscapeRight || PlayerSettings.allowedAutorotateToPortrait || PlayerSettings.allowedAutorotateToPortraitUpsideDown)
            {
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
                PlayerSettings.allowedAutorotateToLandscapeLeft = true;
                PlayerSettings.allowedAutorotateToLandscapeRight = true;
                PlayerSettings.allowedAutorotateToPortrait = false;
                PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            }
            if (PlayerSettings.Android.bundleVersionCode < 1)
                PlayerSettings.Android.bundleVersionCode = 1;           // (Gradle refuses 0)
            AssetDatabase.SaveAssets();
            r.Line("Android: IL2CPP arm64, " + string.Join(",", AndroidApis.Select(x => x.ToString()).ToArray()) + ", id " +
                   PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android));
            return true;
        }
        static string PlayerFile { get { return Linux ? "Lustre.x86_64" : "Lustre.exe"; } }
        static readonly GraphicsDeviceType[] LinuxApis = { GraphicsDeviceType.Vulkan };
        static readonly GraphicsDeviceType[] WindowsApis = { GraphicsDeviceType.Vulkan };
        static readonly string[] LinuxWwisePlugins = { "Release/libAkSoundEngine.so", "DSP/libAkFlanger.so" };   // Flanger: the one DSP plugin the banks use

        static void EnsureLinuxApis(Report r)
        {
            var now = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneLinux64);
            if (!PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64) && now.SequenceEqual(LinuxApis))
                return;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64, LinuxApis);
            AssetDatabase.SaveAssets();
            r.Line("Linux64 graphics APIs set to " + string.Join(",", LinuxApis.Select(x => x.ToString()).ToArray()) + " (kept: only Linux builds read them; the tracked ProjectSettings.asset holds the same)");
        }
        // BDSP_BUILD_FLAVOUR=<name> builds into build/bundles_win64_<name>[_side], build/manifest_win64_<name> and
        // build/win64_<name>_<stamp>, so a rebuild never rewrites the bundle files an existing player folder hard-links.
        // Unset = the original folders.
        static string Flavour
        {
            get
            {
                string f = Environment.GetEnvironmentVariable("BDSP_BUILD_FLAVOUR");
                return string.IsNullOrEmpty(f) ? "" : "_" + f.Trim();
            }
        }
        static string BundleOut(bool subset) { return Path.Combine(BuildRoot, subset ? "bundles_" + Tag + "_subset" : "bundles_" + Tag + Flavour); }
        static string ManifestOut(bool subset) { return Path.Combine(BuildRoot, subset ? "manifest_" + Tag + "_subset" : "manifest_" + Tag + Flavour, "Dpr.bin"); }
        // A bundle whose name is a FOLDER of another bundle's name ("masterdatas" (Dpr) vs "masterdatas/uimasterdatas" (UIs),
        // "masterdatas/effectdatabase" (Effects)) cannot share one output directory (measured: "Cannot create folder .../masterdatas").
        // Shipped, every sub-project had its own folder. Those bundles are built by a SECOND BuildAssetBundles call into
        // <BundleOut>_side - exact only for bundles without dependencies and dependents, which Check verifies on the shipped graph.
        static string SideOut(bool subset) { return BundleOut(subset) + "_side"; }
        static string BuiltFile(bool subset, string bundle)
        {
            string main = Path.Combine(BundleOut(subset), bundle);
            if (File.Exists(main))
                return main;
            string side = Path.Combine(SideOut(subset), bundle);
            return File.Exists(side) ? side : main;
        }
        static string SwitchAside { get { return Path.Combine(Project, "_winbuild_aside", "AssetAssistant"); } } // outside Assets/

        const string StartupAsset = "Assets/Resources/StartupSettings.asset";
        const string SwitchBundles = "Assets/StreamingAssets/AssetAssistant";
        const string BanksDir = "Assets/StreamingAssets/Audio/GeneratedSoundBanks/Windows";
        const string BootScene = "Assets/Scenes/level0.unity";            // the shipped build's only scene (globalgamemanagers)
        const string ManifestFileName = "Dpr.bin";                         // the game's own name for it (its product name + ".bin")
        const int ShippedRecordCount = 13660;
        const long GiB = 1L << 30;
        // The shipped variant list of the `shaders` bundle as a ShaderVariantCollection packed INTO that bundle - BuildAssetBundles
        // keeps a shader_feature variant only when a material / collection in the shader's own bundle asks for it (measured: Map/Standard
        // 6 sub-programs vs 5,140 shipped; fxparticle, which carries the developers' own collections, = shipped exactly). Derived asset
        // in the git-ignored SharedAssets tree; input shipped_shader_variants.tsv in the work folder (setup/stages/shader_variants_shipped.py)
        const string ShadersBundle = "shaders";
        const string VariantsAsset = "Assets/SharedAssets/shaders/WinBuildShippedVariants.shadervariants";
        const string VariantsKey = "assets/winbuild/shippedshadervariants.shadervariants";   // one extra container key (game ignores it: `is Shader`)
        static string VariantsTsv { get { return Path.Combine(Work, "shipped_shader_variants.tsv"); } }

        // ---- entry points (menu + -executeMethod) ------------------------------------------------------------------------------
        [MenuItem("BDSP/Windows Build/1  Check plan + project (builds nothing)", false, 1)]
        public static void Check() { Run("check", r => CheckCore(r, false, false)); }

        [MenuItem("BDSP/Windows Build/2  Build AssetBundles - SUBSET (bundle_plan_subset.tsv)", false, 20)]
        public static void BuildBundlesSubset() { if (Confirm("Build the SUBSET bundles (work/winbuild/bundle_plan_subset.tsv) into build/bundles_win64_subset?")) Run("bundles_subset", r => BuildBundles(r, true)); }

        [MenuItem("BDSP/Windows Build/3  Build AssetBundles - FULL (13,651 bundles, hours, ~7 GB)", false, 21)]
        public static void BuildBundlesFull() { if (Confirm("Build ALL 13,651 Windows bundles into build/bundles_win64? This takes hours and ~7 GB on E:.")) Run("bundles_full", r => BuildBundles(r, false)); }

        [MenuItem("BDSP/Windows Build/4  Rewrite Dpr.bin from the last FULL bundle build", false, 22)]
        public static void RewriteManifestFull() { Run("manifest_full", r => RewriteManifest(r, false)); }

        [MenuItem("BDSP/Windows Build/4a Rewrite Dpr.bin from the last SUBSET bundle build", false, 23)]
        public static void RewriteManifestSubset() { Run("manifest_subset", r => RewriteManifest(r, true)); }

        [MenuItem("BDSP/Windows Build/5  Build player - DEVELOPMENT (full bundles)", false, 40)]
        public static void BuildPlayerDev() { if (Confirm("Build the Windows player (development) into build/win64_<time>?")) Run("player_dev", r => BuildPlayer(r, true, false)); }

        [MenuItem("BDSP/Windows Build/6  Build player - RELEASE (full bundles)", false, 41)]
        public static void BuildPlayerRelease() { if (Confirm("Build the Windows player (release) into build/win64_<time>?")) Run("player_release", r => BuildPlayer(r, false, false)); }

        // a release player on the SUBSET bundles: the quick build for iterating (screenshots without the development watermark)
        [MenuItem("BDSP/Windows Build/5b Build player - RELEASE (SUBSET bundles)", false, 43)]
        public static void BuildPlayerSubsetRelease() { if (Confirm("Build a release player with the SUBSET bundles into build/win64_<time>_subset?")) Run("player_subset_release", r => BuildPlayer(r, false, true)); }

        [MenuItem("BDSP/Windows Build/5a Build player - DEVELOPMENT (SUBSET bundles)", false, 42)]
        // The Linux IL2CPP + HybridCLR test player (BDSP_PLAYER_HYBRID=1 in setup/stages/build.py): the phones' code path on the
        // desktop - IL2CPP, the game assembly (Assembly-CSharp) left out of the build as HybridCLR's hot-update assembly and loaded
        // at run time by PcGameAssembly from StreamingAssets/Lustre/code, the AOT assemblies' metadata from StreamingAssets/Lustre/aot.
        // Not a shipped player: the desktops are CoreCLR. Into build/linux64_hybrid_<time>.
        public static void BuildPlayerHybridTest()
        {
            Run("player_hybrid_test", r =>
            {
                if (!Linux) { r.Error("the HybridCLR test player is Linux only (BDSP_BUILD_TARGET=linux64)"); return false; }
                HybridTest = true;
                try { return BuildPlayer(r, false, false); }
                finally { HybridTest = false; }
            });
        }
        static bool HybridTest;
        public static void BuildPlayerSubsetDev() { if (Confirm("Build a development player with the SUBSET bundles into build/win64_<time>_subset?")) Run("player_subset_dev", r => BuildPlayer(r, true, true)); }

        // BDSP_BUILD_TARGET=android; StreamingAssets/Lustre/converter holds the Android packs
        public static void BuildPlayerAndroid() { Run("player_android", r => BuildAndroidPlayer(r)); }

        static bool BuildAndroidPlayer(Report r)
        {
            if (!Android)
            {
                r.Error("BDSP_BUILD_TARGET=android is not set");
                return false;
            }
            if (!EnsureAndroid(r))
                return false;
            string conv = Path.Combine(Project, "Assets", "StreamingAssets", "Lustre", "converter");
            foreach (var f in new[] { "shaders.pack", "scripts.pack", "bundles.txt" })
                if (!File.Exists(Path.Combine(conv, f)))
                    r.Error("missing " + Path.Combine(conv, f));
            if (Directory.Exists(Path.Combine(Project, SwitchBundles)))
                r.Error("the Android player carries no game content, but " + SwitchBundles + " exists");
            if (r.Errors > 0)
                return false;
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            string outDir = Path.Combine(Project, "Builds", "android_" + stamp);
            Directory.CreateDirectory(outDir);
            string apk = Path.Combine(outDir, "Dpr.apk");
            byte[] startupBytes = File.ReadAllBytes(Path.Combine(Project, StartupAsset));
            byte[] urpBytes = ReadUrpGlobalSettings();
            bool prevWwiseCopy = AkWwiseEditorSettings.Instance.CopySoundBanksAsPreBuildStep;
            bool prevStripEngine = PlayerSettings.stripEngineCode;
            var prevStrip = PlayerSettings.GetManagedStrippingLevel(BuildTargetGroup.Android);
            bool prevGcIncremental = PlayerSettings.gcIncremental;                     // LUSTRE_GC_INCREMENTAL=1/0 (old name UDPR_GC_INCREMENTAL) as the desktop builds
            string gcEnv = (Environment.GetEnvironmentVariable("LUSTRE_GC_INCREMENTAL") ?? Environment.GetEnvironmentVariable("UDPR_GC_INCREMENTAL"));
            try
            {
                if (gcEnv == "1" || gcEnv == "0") PlayerSettings.gcIncremental = gcEnv == "1";
                r.Line("incremental GC: " + PlayerSettings.gcIncremental);
                AkWwiseEditorSettings.Instance.CopySoundBanksAsPreBuildStep = false;   // the banks come from the dump (PcPrepare)
                SetStartupFields(3, null);                                             // StreamingAssets, as shipped
                PlayerSettings.stripEngineCode = false;                                // as the desktop builds: bundles use any class
                if (prevStrip != ManagedStrippingLevel.Minimal)
                    PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Minimal);
                bool dev = Environment.GetEnvironmentVariable("BDSP_BUILD_DEV") == "1";
                var opts = new BuildPlayerOptions
                {
                    scenes = new[] { BootScene },
                    locationPathName = apk,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = dev ? BuildOptions.Development : BuildOptions.None,
                    extraScriptingDefines = Net10Defines(),
                };
                r.Line("BuildPlayer -> " + apk + (dev ? " (development)" : " (release)"));
                BuildReport rep = BuildPipeline.BuildPlayer(opts);
                var sum = rep.summary;
                r.Line(string.Format("result {0}, {1:F1} min, size {2:F0} MiB, errors {3}, warnings {4}", sum.result, sum.totalTime.TotalMinutes,
                    sum.totalSize / (double)(1 << 20), sum.totalErrors, sum.totalWarnings));
                int shown = 0;
                foreach (var st in rep.steps)
                    foreach (var msg in st.messages)
                        if ((msg.type == LogType.Error || msg.type == LogType.Exception) && shown++ < 40)
                            r.Line("  build " + msg.type + ": " + msg.content);
                if (sum.result != BuildResult.Succeeded || !File.Exists(apk))
                {
                    r.Error("BuildPlayer did not succeed");
                    return false;
                }
                r.Line("player: " + apk);
                return r.Errors == 0;
            }
            finally
            {
                RestoreUrpGlobalSettings(urpBytes);                                    // first: a later step that throws must not skip it
                File.WriteAllBytes(Path.Combine(Project, StartupAsset), startupBytes);
                AssetDatabase.ImportAsset(StartupAsset, ImportAssetOptions.ForceUpdate);
                AkWwiseEditorSettings.Instance.CopySoundBanksAsPreBuildStep = prevWwiseCopy;
                PlayerSettings.stripEngineCode = prevStripEngine;
                PlayerSettings.gcIncremental = prevGcIncremental;
                if (prevStrip != ManagedStrippingLevel.Minimal)
                    PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, prevStrip);
            }
        }

        [MenuItem("BDSP/Windows Build/Editor play: from Windows bundles (FULL)", false, 60)]
        public static void EditorPlayFromBundlesFull() { Run("editor_bundles_full", r => EditorPlayFromBundles(r, false)); }

        [MenuItem("BDSP/Windows Build/Editor play: from Windows bundles (SUBSET)", false, 61)]
        public static void EditorPlayFromBundlesSubset() { Run("editor_bundles_subset", r => EditorPlayFromBundles(r, true)); }

        [MenuItem("BDSP/Windows Build/Editor play: back to AssetDatabase (default)", false, 62)]
        public static void EditorPlayFromAssetDatabase() { Run("editor_assetdatabase", r => EditorPlayBack(r)); }

        [MenuItem("BDSP/Windows Build/Recover after a crash (Switch bundles + StartupSettings)", false, 80)]
        public static void Recover() { Run("recover", r => RecoverCore(r)); }

        // ---- run / report ------------------------------------------------------------------------------------------------------
        sealed class Report
        {
            readonly StringBuilder sb = new StringBuilder();
            public int Errors, Warnings;
            public void Line(string s) { sb.Append(s).Append('\n'); UnityEngine.Debug.Log("[WinBuild] " + s); }
            public void Error(string s) { Errors++; Line("ERROR " + s); }
            public void Warn(string s) { Warnings++; Line("WARN  " + s); }
            public string Text { get { return sb.ToString(); } }
        }

        static bool FromCommandLine { get { return Environment.GetCommandLineArgs().Any(a => a == "-executeMethod"); } }

        static bool Confirm(string question)
        {
            return FromCommandLine || EditorUtility.DisplayDialog("BDSP Windows build", question, "Go", "Cancel");
        }

        static void Run(string step, Func<Report, bool> body)
        {
            var r = new Report();
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            r.Line(step + " " + stamp + " (Unity " + Application.unityVersion + ", project " + Project + ")");
            bool ok;
            try
            {
                ok = body(r) && r.Errors == 0;
            }
            catch (Exception e)
            {
                r.Error("exception: " + e);
                ok = false;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            r.Line(string.Format("errors {0}, warnings {1}", r.Errors, r.Warnings));
            Directory.CreateDirectory(Reports);
            string path = Path.Combine(Reports, step + "_" + stamp + ".txt");
            File.WriteAllText(path, r.Text, new UTF8Encoding(false));
            UnityEngine.Debug.Log("BDSP_WINBUILD_DONE " + step + " " + (ok ? "OK" : "FAILED") + " report " + path);
            if (FromCommandLine)
                EditorApplication.Exit(ok ? 0 : 1);
            else if (!ok)
                EditorUtility.DisplayDialog("BDSP Windows build", step + " FAILED - see " + path, "OK");
        }

        // ---- the plan ----------------------------------------------------------------------------------------------------------
        sealed class PlanRow
        {
            public string Project, Bundle, Variant;
            public bool Scene;
            public string[] Paths, Keys;
            public string FullName { get { return Variant.Length == 0 ? Bundle : Bundle + "." + Variant; } }
        }

        static List<PlanRow> ReadPlan(Report r, bool subset)
        {
            string path = Plan(subset);
            var rows = new List<PlanRow>();
            if (!File.Exists(path))
            {
                r.Error("no plan " + path + " - run: py -3.13 tools/winbuild/winbuild_plan.py" + (subset ? " --subset <names>" : ""));
                return rows;
            }
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            var head = lines.Length > 0 ? lines[0].Split('\t') : new string[0];
            if (head.Length < 3 || head[0] != "#bdsp-winbuild-plan" || head[1] != "1")
            {
                r.Error("not a plan file: " + path);
                return rows;
            }
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Length == 0)
                    continue;
                var c = lines[i].Split('\t');
                int n = int.Parse(c[4]);
                if (c.Length != 5 + 2 * n)
                {
                    r.Error("plan line " + (i + 1) + ": " + c.Length + " cells for " + n + " assets");
                    continue;
                }
                var row = new PlanRow { Project = c[0], Bundle = c[1], Variant = c[2], Scene = c[3] == "1", Paths = new string[n], Keys = new string[n] };
                for (int k = 0; k < n; k++)
                {
                    row.Paths[k] = c[5 + 2 * k];
                    row.Keys[k] = c[6 + 2 * k];
                }
                rows.Add(row);
            }
            if (rows.Count != int.Parse(head[2]))
                r.Error("plan says " + head[2] + " rows, read " + rows.Count);
            r.Line(string.Format("plan {0}: {1} bundles, {2} assets", Path.GetFileName(path), rows.Count, rows.Sum(x => x.Paths.Length)));
            return rows;
        }

        // the bundles of the second build call: some '/'-prefix of the name is itself a bundle name (see SideOut)
        static HashSet<string> SideNames(IEnumerable<PlanRow> rows)
        {
            var names = new HashSet<string>(rows.Select(x => x.FullName), StringComparer.OrdinalIgnoreCase);
            var side = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var n in names)
            {
                var parts = n.Split('/');
                for (int i = 1; i < parts.Length; i++)
                    if (names.Contains(string.Join("/", parts, 0, i)))
                    {
                        side.Add(n);
                        break;
                    }
            }
            return side;
        }

        static AssetBundleDownloadManifest LoadShipped(Report r)
        {
            // the game's own loader (BinaryFormatter + IgnoreVersionBinder) on the shipped file - a live test of the player path
            var m = AssetBundleDownloadManifest.Load(ShippedManifest);
            // a project set up with mod layers (setup check.py writes StreamingAssets/Lustre/layers.txt) ships the mod's own,
            // larger manifest (Luminescent 2.2F: 25,058 records): any record count is accepted there
            bool layered = File.Exists(Path.Combine(Application.streamingAssetsPath, "Lustre", "layers.txt"));
            if (m == null || m.records == null || (!layered && m.recordCount != ShippedRecordCount))
            {
                r.Error("the shipped manifest did not load through AssetBundleDownloadManifest.Load: " + ShippedManifest +
                        " (records " + (m == null || m.records == null ? -1 : m.recordCount) + ", expected " + ShippedRecordCount + ")");
                return null;
            }
            r.Line(string.Format("shipped Dpr.bin: {0} records, {1} variant names, project '{2}'", m.recordCount,
                m.GetAssetBundleNamesWithVariant().Length, m.projectName));
            return m;
        }

        // ---- 1. check ----------------------------------------------------------------------------------------------------------
        static bool CheckCore(Report r, bool subset, bool forPlayer)
        {
            var shipped = LoadShipped(r);
            var rows = ReadPlan(r, subset);
            if (shipped == null || rows.Count == 0)
                return false;

            // plan vs the shipped manifest
            foreach (var row in rows)
            {
                var rec = shipped.GetAssetBundleRecord(row.FullName);
                if (rec == null)
                    r.Error("plan bundle not in the shipped manifest: " + row.FullName);
                else if (rec.projectName != row.Project)
                    r.Error("plan project " + row.Project + " != shipped " + rec.projectName + " for " + row.FullName);
                else if (rec.isStreamingSceneAssetBundle != row.Scene)
                    r.Error("scene flag differs for " + row.FullName);
            }

            // the second build call: only bundles with no dependencies and no dependents in the shipped graph
            var sideNames = SideNames(rows);
            foreach (var n in sideNames.OrderBy(x => x, StringComparer.Ordinal))
            {
                var rec = shipped.GetAssetBundleRecord(n);
                var deps = rec == null || rec.allDependencies == null ? new string[0] : rec.allDependencies;
                var users = shipped.records.Where(x => x.allDependencies != null && x.allDependencies.Contains(n, StringComparer.OrdinalIgnoreCase))
                    .Select(x => x.assetBundleName).ToArray();
                if (deps.Length > 0 || users.Length > 0)
                    r.Error("bundle " + n + " must be built by a second call (its name is under another bundle's name) but has dependencies [" +
                            string.Join(",", deps) + "] / dependents [" + string.Join(",", users) + "]");
            }
            if (sideNames.Count > 0)
                r.Line("second build call into " + SideOut(subset) + " (name under another bundle's name; no dependencies either way): " +
                       string.Join(", ", sideNames.OrderBy(x => x, StringComparer.Ordinal).ToArray()));

            // every asset is a project asset of the right kind, in one bundle only
            var owner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int i = 0, total = rows.Sum(x => x.Paths.Length);
            foreach (var row in rows)
            {
                if (!FromCommandLine && (i % 500 == 0))
                    EditorUtility.DisplayProgressBar("BDSP Windows build", "checking " + row.FullName, (float)i / total);
                foreach (var p in row.Paths)
                {
                    i++;
                    if (string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(p)))
                    {
                        r.Error("not an imported asset: " + p + " (" + row.FullName + ")");
                        continue;
                    }
                    var t = AssetDatabase.GetMainAssetTypeAtPath(p);
                    if (t == null)
                        r.Error("asset without a main object: " + p);
                    else if ((t == typeof(SceneAsset)) != row.Scene)
                        r.Error("scene / asset mix: " + p + " (" + t.Name + ") in " + row.FullName);
                    string prev;
                    if (owner.TryGetValue(p, out prev) && prev != row.FullName)
                        r.Error("asset in two bundles: " + p + " -> " + prev + ", " + row.FullName);
                    owner[p] = row.FullName;
                }
            }
            EditorUtility.ClearProgressBar();

            // variant groups: Unity swaps members by asset name
            foreach (var g in rows.Where(x => x.Variant.Length > 0).GroupBy(x => x.Bundle))
            {
                var sets = g.Select(x => string.Join("|", x.Paths.Select(p => Path.GetFileName(p).ToLowerInvariant()).OrderBy(s => s, StringComparer.Ordinal))).Distinct().Count();
                if (sets != 1)
                    r.Error("variant group " + g.Key + ": members differ in asset names");
            }
            r.Line(string.Format("assets checked {0}, variant groups {1}, scene bundles {2}", i,
                rows.Where(x => x.Variant.Length > 0).Select(x => x.Bundle).Distinct().Count(), rows.Count(x => x.Scene)));

            // the build environment
            var active = EditorUserBuildSettings.activeBuildTarget;
            if (active != Target)
                r.Error("active build target is " + active + ", not " + Target + " - switching would re-import every asset; switch it deliberately first" +
                        (Linux ? " (setup: the build stage starts Unity with -buildTarget Linux64)" : ""));
            else
                r.Line("active build target " + Target);
            var drive = new DriveInfo(Path.GetPathRoot(BuildRoot));
            r.Line(string.Format("free on {0}: {1:F1} GiB (full bundles ~7 GiB + Library growth; player ~1.2 GiB)", drive.Name, drive.AvailableFreeSpace / (double)GiB));
            r.Line("StartupSettings _assetBundleTarget: " + ReadStartupField("_assetBundleTarget") + "  URI: '" + ReadStartupField("_assetBundleTargetURI") + "'");
            r.Line("Wwise CopySoundBanksAsPreBuildStep: " + AkWwiseEditorSettings.Instance.CopySoundBanksAsPreBuildStep + " (the build turns it off for its own run)");
            r.Line("sound banks in " + BanksDir + ": " + CountFiles(Path.Combine(Project, BanksDir)));
            r.Line("Switch bundles in " + SwitchBundles + ": " + (Directory.Exists(Path.Combine(Project, SwitchBundles)) ? CountFiles(Path.Combine(Project, SwitchBundles)).ToString() : "MISSING") +
                   (Directory.Exists(SwitchAside) ? "  - AND an aside copy exists at " + SwitchAside + " (run Recover)" : ""));
            if (!File.Exists(Path.Combine(Project, BootScene)))
                r.Error("boot scene missing: " + BootScene);
            r.Line(string.Format("player settings now: backend {0}, C++ {1}, stripping {2}, engine stripping {3}, " + Tag + " graphics APIs {4} (default {5}); " +
                "the player build uses CoreCLR + no managed stripping + engine stripping off + Vulkan",
                PlayerSettings.GetScriptingBackend(BuildTargetGroup.Standalone), PlayerSettings.GetIl2CppCompilerConfiguration(BuildTargetGroup.Standalone),
                PlayerSettings.GetManagedStrippingLevel(BuildTargetGroup.Standalone), PlayerSettings.stripEngineCode,
                string.Join(",", PlayerSettings.GetGraphicsAPIs(Target).Select(x => x.ToString()).ToArray()),
                PlayerSettings.GetUseDefaultGraphicsAPIs(Target)));
            r.Line("scripting defines (Standalone): " + PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Standalone));
            // the Linux player variations are linux64_withgfx_* up to Unity 2021 and linux64_player_* from 2022 on (Android: its own module)
#if UNITY_2022_1_OR_NEWER
            if (!Android)
            foreach (var variation in Linux ? (HybridTest ? new[] { "linux64_player_nondevelopment_il2cpp", "linux64_player_development_il2cpp" }
                                                           : new[] { "linux64_player_nondevelopment_coreclr", "linux64_player_development_coreclr" })
#else
            if (!Android)
            foreach (var variation in Linux ? new[] { "linux64_withgfx_nondevelopment_il2cpp", "linux64_withgfx_development_il2cpp" }
#endif
                                            : new[] { "win64_player_nondevelopment_coreclr", "win64_player_development_coreclr" })
            {
                string v = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines", Linux ? "LinuxStandaloneSupport" : "WindowsStandaloneSupport", "Variations", variation);
                if (!Directory.Exists(v))
                    r.Error("no " + (HybridTest ? "IL2CPP " : "CoreCLR ") + Tag + " player variation at " + v);
            }
            if (Linux)
                foreach (var plugin in LinuxWwisePlugins)
                    if (!File.Exists(Path.Combine(Project, "Assets", "Wwise", "Deployment", "Plugins", "Linux", "x86_64", plugin)))
                        r.Error("Wwise Linux plugin missing: " + plugin + " (setup stage wwise with a Launcher integration that includes Linux)");
            string cl = Environment.GetEnvironmentVariable("_CL_");
            if (HybridTest && !Linux && cl != null && cl.Contains(":/"))
                r.Line("_CL_ in this editor is path-mangled ('" + cl + "', started through Git Bash) - the player build sets the registry value '" + RegistryClOptions() + "'");
            if (File.Exists(StateFile) && File.ReadAllText(StateFile).Contains("ACTIVE"))
                r.Warn("work/winbuild/STATE.txt says a build step did not finish - run Recover first:\n" + File.ReadAllText(StateFile));
            return r.Errors == 0;
        }

        // ---- 2/3. bundles ------------------------------------------------------------------------------------------------------
        static bool BuildBundles(Report r, bool subset)
        {
            if (!CheckCore(r, subset, false))
                return false;
            var rows = ReadPlan(r, subset);
            long need = subset ? 1 * GiB : 12 * GiB;
            var drive = new DriveInfo(Path.GetPathRoot(BuildRoot));
            if (drive.AvailableFreeSpace < need)
            {
                r.Error(string.Format("refusing: {0:F1} GiB free on {1}, the build needs >= {2} GiB", drive.AvailableFreeSpace / (double)GiB, drive.Name, need / GiB));
                return false;
            }
            string outDir = BundleOut(subset), sideDir = SideOut(subset);
            Directory.CreateDirectory(outDir);
            if (Linux)
                EnsureLinuxApis(r);
            else if (Android && !EnsureAndroid(r))
                return false;
            var sideNames = SideNames(rows);
            var shadersRow = rows.FirstOrDefault(x => x.FullName == ShadersBundle);
            if (shadersRow != null && !WriteShippedVariants(r, shadersRow))
                return false;
            // the legacy incremental build does not see a GraphicsSettings change (instancing below) or a regenerated collection with
            // the same content - the shaders bundle (~1.6 MB) is always rebuilt: its previous output is moved aside first
            if (shadersRow != null)
            {
                string stale = Path.Combine(BuildRoot, "stale", Path.GetFileName(outDir) + "_" + ShadersBundle + "_" +
                    DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture));
                foreach (var f in new[] { ShadersBundle, ShadersBundle + ".manifest" })
                    if (File.Exists(Path.Combine(outDir, f)))
                    {
                        Directory.CreateDirectory(stale);
                        File.Move(Path.Combine(outDir, f), Path.Combine(stale, f));
                    }
                if (Directory.Exists(stale))
                    r.Line("previous shaders bundle moved aside to " + stale + " (forces its rebuild)");
            }
            Func<IEnumerable<PlanRow>, AssetBundleBuild[]> toBuilds = list => list.Select(x => new AssetBundleBuild
            {
                assetBundleName = x.Bundle,
                assetBundleVariant = x.Variant.Length == 0 ? null : x.Variant,
                assetNames = x == shadersRow ? x.Paths.Concat(new[] { VariantsAsset }).ToArray() : x.Paths,
                addressableNames = x.Scene ? null : x == shadersRow ? x.Keys.Concat(new[] { VariantsKey }).ToArray() : x.Keys,  // scenes register by path (SceneDatabase._scenePath)
            }).ToArray();
            var builds = toBuilds(rows.Where(x => !sideNames.Contains(x.FullName)));
            var sideBuilds = toBuilds(rows.Where(x => sideNames.Contains(x.FullName)));
            // ChunkBasedCompression = LZ4 chunks as shipped (UnityFS flags 0x43). The SUBSET runs StrictMode (fail fast); the FULL build
            // does not - one bad variant must not throw hours away - and instead every error logged during the build is collected
            // and reported (the step fails if there is any).
            var options = BuildAssetBundleOptions.ChunkBasedCompression | (subset ? BuildAssetBundleOptions.StrictMode : BuildAssetBundleOptions.None);
            r.Line(string.Format("BuildAssetBundles -> {0} ({1} bundles, {2}, {3})", outDir, builds.Length, options, Target));
            var logged = new List<string>();
            int loggedErrors = 0;
            Application.LogCallback grab = (msg, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                    lock (logged) { loggedErrors++; if (logged.Count < 200) logged.Add(type + ": " + msg); }
            };
            var t0 = DateTime.Now;
            // each call's result is tested RIGHT AFTER it: the second call unloads unused assets, which destroys the first call's
            // AssetBundleManifest object (it then compares == null - measured). The Dpr.bin is written from the manifests re-read
            // from disk (RewriteManifest).
            bool mainOk, sideOk = true;
            // GraphicsSettings "Instancing Variants" = Keep All FOR THE BUILD ONLY. Strip Unused keeps INSTANCING_ON only when a
            // material in the shader's own bundle enables instancing - none in `shaders` -> every instancing variant was stripped
            // (measured: Map/Standard 1,292 forward variants vs 2,562 shipped, the missing 1,280 = all INSTANCING_ON). Shipped has them.
            string graphicsPath = Path.Combine(Project, "ProjectSettings", "GraphicsSettings.asset");
            byte[] graphicsBytes = File.ReadAllBytes(graphicsPath);   // written back after the build: Unity re-serializes the file
            var graphics = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").FirstOrDefault();
            var graphicsSo = graphics == null ? null : new SerializedObject(graphics);
            var instancing = graphicsSo == null ? null : graphicsSo.FindProperty("m_InstancingStripping");
            int prevInstancing = instancing == null ? -1 : instancing.intValue;
            if (instancing == null)
                r.Warn("GraphicsSettings m_InstancingStripping not found - instancing variants follow the project setting");
            else if (prevInstancing != 2)
            {
                instancing.intValue = 2;   // InstancingKeepAll
                graphicsSo.ApplyModifiedPropertiesWithoutUndo();
                r.Line("GraphicsSettings instancing stripping " + prevInstancing + " -> 2 (Keep All) for the build");
            }
            // Asset bundles compile shaders for the selected APIs too; they must match the Vulkan Windows player.
            bool windows = !Linux && !Android;
            var previousWindowsApis = windows ? PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64) : null;
            bool previousWindowsDefaults = windows && PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64);
            bool windowsApisChanged = windows && (previousWindowsDefaults || !previousWindowsApis.SequenceEqual(WindowsApis));
            Application.logMessageReceivedThreaded += grab;
            try
            {
                if (windowsApisChanged)
                {
                    PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
                    PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, WindowsApis);
                    r.Line("Windows bundle graphics APIs: Vulkan (editor settings restored after build)");
                }
                mainOk = BuildPipeline.BuildAssetBundles(outDir, builds, options, Target) != null;
                if (sideBuilds.Length > 0)
                {
                    Directory.CreateDirectory(sideDir);
                    r.Line(string.Format("second BuildAssetBundles -> {0} ({1} bundles: {2})", sideDir, sideBuilds.Length,
                        string.Join(", ", sideBuilds.Select(x => x.assetBundleName).ToArray())));
                    var sideManifest = BuildPipeline.BuildAssetBundles(sideDir, sideBuilds, options, Target);
                    sideOk = sideManifest != null;
                    if (sideOk)
                        foreach (var n in sideManifest.GetAllAssetBundles())
                            if (sideManifest.GetAllDependencies(n).Length > 0)
                                r.Error("second-call bundle " + n + " came out WITH dependencies: " + string.Join(",", sideManifest.GetAllDependencies(n)));
                }
            }
            finally
            {
                Application.logMessageReceivedThreaded -= grab;
                if (windowsApisChanged)
                {
                    PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, previousWindowsApis);
                    PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, previousWindowsDefaults);
                }
                if (instancing != null && prevInstancing != 2)
                {
                    instancing.intValue = prevInstancing;
                    graphicsSo.ApplyModifiedPropertiesWithoutUndo();
                    AssetDatabase.SaveAssets();
                    // same values, but Unity's re-serialization reorders / re-wraps lines: write the original bytes back (nothing is
                    // dirty any more, so the editor does not save it again)
                    bool same = File.ReadAllBytes(graphicsPath).SequenceEqual(graphicsBytes);
                    if (!same)
                        File.WriteAllBytes(graphicsPath, graphicsBytes);
                    r.Line("GraphicsSettings instancing stripping restored -> " + prevInstancing + (same ? "" : " (file bytes written back)"));
                }
            }
            r.Line(string.Format("BuildAssetBundles took {0:F1} min; errors logged during the build: {1}", (DateTime.Now - t0).TotalMinutes, loggedErrors));
            int alphaAsserts = 0;
            foreach (var e in logged)
            {
#if UNITY_7000_0_OR_NEWER
                // Unity 7.0 alpha (7000.0.0a16): BuildAssetBundles logs this assert ~125 times on the full plan yet writes every
                // bundle; counted, not fatal (the suites check the game plays from them), until a later Unity 7 is checked again
                if (e.Contains("Target object has disappeared during dependency calculation"))
                {
                    alphaAsserts++;
                    continue;
                }
#endif
                r.Error("build log " + e);
            }
            if (alphaAsserts > 0)
                r.Warn("Unity 7 alpha: \"Target object has disappeared during dependency calculation\" logged " + alphaAsserts + " times (not fatal)");
            if (!mainOk || !sideOk)
            {
                r.Error("BuildAssetBundles returned null (" + (mainOk ? "second call" : "main call") + "; see the Console / Editor.log for the failing asset)");
                return false;
            }
            long bytes = 0;
            int missing = 0;
            foreach (var x in rows)
            {
                var f = new FileInfo(sideNames.Contains(x.FullName) ? Path.Combine(sideDir, x.FullName) : Path.Combine(outDir, x.FullName));
                if (f.Exists) bytes += f.Length; else { missing++; if (missing <= 20) r.Error("bundle not written: " + x.FullName); }
            }
            r.Line(string.Format("bundles written {0}/{1}, {2:F2} GiB", rows.Count - missing, rows.Count, bytes / (double)GiB));
            return missing == 0 && r.Errors == 0 && RewriteManifest(r, subset);
        }

        // a shipped variant as setup/stages/shaders.py rewrote its pass for URP (URP_TAGS there): ForwardBase -> UniversalForward (a
        // ScriptableRenderPipeline pass), SHADOWS_SCREEN -> _MAIN_LIGHT_SHADOWS_SCREEN; ShadowCaster and the rest are unchanged
        static void UrpVariant(ref PassType passType, string[] keywords)
        {
            if (passType == PassType.ForwardBase)
                passType = PassType.ScriptableRenderPipeline;
            for (int i = 0; i < keywords.Length; i++)
                if (keywords[i] == "SHADOWS_SCREEN")
                    keywords[i] = "_MAIN_LIGHT_SHADOWS_SCREEN";
        }

        static PassType PassTypeOf(string lightMode)
        {
            switch (lightMode)
            {
                case "": case "ALWAYS": return PassType.Normal;
                case "VERTEX": return PassType.Vertex;
                case "VERTEXLM": return PassType.VertexLM;
                case "FORWARDBASE": return PassType.ForwardBase;
                case "FORWARDADD": return PassType.ForwardAdd;
                case "PREPASSBASE": return PassType.LightPrePassBase;
                case "PREPASSFINAL": return PassType.LightPrePassFinal;
                case "SHADOWCASTER": return PassType.ShadowCaster;
                case "DEFERRED": return PassType.Deferred;
                case "META": return PassType.Meta;
                case "MOTIONVECTORS": return PassType.MotionVectors;
                case "SRPDEFAULTUNLIT": return PassType.ScriptableRenderPipelineDefaultUnlit;
                default: return PassType.ScriptableRenderPipeline;
            }
        }

        // the shipped (shader, LightMode, keywords) list -> VariantsAsset; a row the project shader cannot express is reported
        static bool WriteShippedVariants(Report r, PlanRow shadersRow)
        {
            if (!File.Exists(VariantsTsv))
            {
                r.Error("no " + VariantsTsv + " - run: py -3.13 -I tools/winbuild/shader_variants_shipped.py");
                return false;
            }
            var byName = new Dictionary<string, Shader>();
            foreach (var p in shadersRow.Paths)
            {
                var s = AssetDatabase.LoadAssetAtPath<Shader>(p);
                if (s != null)
                    byName[s.name] = s;
            }
            var svc = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(VariantsAsset);
            bool create = svc == null;
            if (create)
                svc = new ShaderVariantCollection();
            else
                svc.Clear();
            int rows = 0, added = 0, invalid = 0, noShader = 0;
            // under the Universal Render Pipeline setup/stages/shaders.py installed the shaders with URP's pass tags and keyword names:
            // the shipped (built-in pipeline) variants are translated the same way, or every forward-base one is refused (the shader
            // has no ForwardBase pass any more) and the build compiles only the variants of materials in the shaders bundle - none
            bool urp = UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline != null;
            if (urp)
                r.Line("shipped shader variants: translated for the Universal Render Pipeline (ForwardBase -> its forward pass, SHADOWS_SCREEN -> _MAIN_LIGHT_SHADOWS_SCREEN)");
            foreach (var line in File.ReadAllLines(VariantsTsv, Encoding.UTF8).Skip(1))
            {
                var c = line.Split('\t');
                if (c.Length < 3)
                    continue;
                rows++;
                Shader shader;
                if (!byName.TryGetValue(c[0], out shader))
                {
                    if (++noShader <= 10)
                        r.Warn("shipped variant of a shader the shaders bundle does not hold: " + c[0]);
                    continue;
                }
                try
                {
                    var keywords = c[2].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    PassType passType = PassTypeOf(c[1]);
                    if (urp)
                        UrpVariant(ref passType, keywords);
                    if (svc.Add(new ShaderVariantCollection.ShaderVariant(shader, passType, keywords)))
                        added++;
                    // the DepthOnly copy shaders.py gives every ShadowCaster pass under URP (its depth pre-pass): the same variants
                    if (urp && passType == PassType.ShadowCaster && svc.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.ScriptableRenderPipeline, keywords)))
                        added++;
                }
                catch (Exception e)
                {
                    if (++invalid <= 20)
                        r.Warn("shipped variant the project shader cannot express: " + c[0] + " / " + (c[1].Length == 0 ? "-" : c[1]) + " / [" + c[2] + "]: " + e.Message);
                }
            }
            if (create)
                AssetDatabase.CreateAsset(svc, VariantsAsset);
            else
                EditorUtility.SetDirty(svc);
            AssetDatabase.SaveAssets();
            r.Line(string.Format("shipped shader variants -> {0}: {1} rows, {2} added ({3} shaders, {4} variants in the collection), not expressible {5}, shader missing {6}",
                VariantsAsset, rows, added, svc.shaderCount, svc.variantCount, invalid, noShader));
            if (added == 0)
                r.Error("the shipped variant collection is empty");
            return added > 0;
        }

        static bool RewriteManifest(Report r, bool subset)
        {
            string outDir = BundleOut(subset);
            string mb = Path.Combine(outDir, Path.GetFileName(outDir));
            if (!File.Exists(mb))
            {
                r.Error("no bundle build at " + outDir);
                return false;
            }
            var ab = AssetBundle.LoadFromFile(mb);
            if (ab == null)
            {
                r.Error("cannot load " + mb);
                return false;
            }
            string sideMb = Path.Combine(SideOut(subset), Path.GetFileName(SideOut(subset)));
            var sideAb = File.Exists(sideMb) ? AssetBundle.LoadFromFile(sideMb) : null;
            try
            {
                var m = ab.LoadAsset<AssetBundleManifest>("AssetBundleManifest");
                var sm = sideAb == null ? null : sideAb.LoadAsset<AssetBundleManifest>("AssetBundleManifest");
                return m != null && WriteManifest(r, subset, m, sm);
            }
            finally
            {
                ab.Unload(false);
                if (sideAb != null)
                    sideAb.Unload(false);
            }
        }

        static readonly FieldInfo F_records = typeof(AssetBundleDownloadManifest).GetField("_records", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo F_variants = typeof(AssetBundleDownloadManifest).GetField("_assetBundleNamesWithVariant", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly MethodInfo M_lookup = typeof(AssetBundleDownloadManifest).GetMethod("BuildLookupTables", BindingFlags.NonPublic | BindingFlags.Instance);

        static bool WriteManifest(Report r, bool subset, AssetBundleManifest unityManifest, AssetBundleManifest sideManifest)
        {
            if (F_records == null || F_variants == null || M_lookup == null)
            {
                r.Error("AssetBundleDownloadManifest members changed (_records / _assetBundleNamesWithVariant / BuildLookupTables)");
                return false;
            }
            var shipped = LoadShipped(r);
            if (shipped == null)
                return false;
            string outDir = BundleOut(subset);
            var unknown = new List<string>();
            // the developers' tool path: records from Unity's manifest (hash, size, lastWriteTime, allDependencies of the WINDOWS build)
            AssetBundleDownloadManifest.OnRecordCreated fill = rec =>
            {
                var s = shipped.GetAssetBundleRecord(rec.assetBundleName);
                if (s == null)
                {
                    unknown.Add(rec.assetBundleName);
                    return;
                }
                rec.projectName = s.projectName;
                rec.assetPaths = s.assetPaths;
                rec.isStreamingSceneAssetBundle = s.isStreamingSceneAssetBundle;
            };
            var built = AssetBundleDownloadManifest.Load(outDir, unityManifest, fill);
            var allBuilt = built.records.ToList();
            if (sideManifest != null)   // the second build call: its records from its own manifest + folder
                allBuilt.AddRange(AssetBundleDownloadManifest.Load(SideOut(subset), sideManifest, fill).records);
            foreach (var u in unknown)
                r.Error("built bundle not in the shipped manifest: " + u);

            // shipped order; shipped records without a build are carried unchanged (copy ctor: no editor proxy involved)
            var byName = allBuilt.ToDictionary(x => x.assetBundleName);
            var ordered = new List<AssetBundleRecord>(shipped.recordCount);
            var carried = new List<string>();
            foreach (var s in shipped.records)
            {
                AssetBundleRecord b;
                if (byName.TryGetValue(s.assetBundleName, out b))
                {
                    ordered.Add(b);
                    byName.Remove(s.assetBundleName);
                }
                else
                {
                    ordered.Add(new AssetBundleRecord(s));
                    carried.Add(s.assetBundleName);
                }
            }
            F_records.SetValue(built, ordered.ToArray());
            var builtVariants = unityManifest.GetAllAssetBundlesWithVariant();
            var shippedVariants = shipped.GetAssetBundleNamesWithVariant();
            if (!subset && (builtVariants.Length != shippedVariants.Length || builtVariants.Except(shippedVariants).Any()))
                r.Error(string.Format("variant bundles built {0} != shipped {1}", builtVariants.Length, shippedVariants.Length));
            F_variants.SetValue(built, shippedVariants.ToArray());
            built.projectName = shipped.projectName;
            M_lookup.Invoke(built, null);
            r.Line(string.Format("records: {0} from this build, {1} carried from the shipped manifest{2}", ordered.Count - carried.Count, carried.Count,
                carried.Count <= 12 ? " (" + string.Join(", ", carried.ToArray()) + ")" : ""));

            string path = ManifestOut(subset);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (File.Exists(path))
            {
                string aside = path + "." + File.GetLastWriteTime(path).ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
                File.Move(path, aside);
                r.Line("previous Dpr.bin moved to " + aside);
            }
            built.Save(path, true);
            return VerifyManifest(r, path, shipped, outDir, subset);
        }

        static bool VerifyManifest(Report r, string path, AssetBundleDownloadManifest shipped, string outDir, bool subset)
        {
            var back = AssetBundleDownloadManifest.Load(path);   // the game's own loader, as the player will read it
            if (back == null || back.records == null || back.recordCount != shipped.recordCount)
            {
                r.Error("the written Dpr.bin did not read back with " + shipped.recordCount + " records");
                return false;
            }
            int depDiff = 0, sizeBad = 0, unresolved = 0;
            var examples = new List<string>();
            for (int i = 0; i < back.recordCount; i++)
            {
                var b = back.records[i];
                var s = shipped.records[i];
                if (b.assetBundleName != s.assetBundleName || b.projectName != s.projectName || b.isStreamingSceneAssetBundle != s.isStreamingSceneAssetBundle
                    || !(b.assetPaths ?? new string[0]).SequenceEqual(s.assetPaths ?? new string[0]))
                    r.Error("record " + i + " differs from the shipped one in name / project / scene / assetPaths: " + b.assetBundleName);
                foreach (var d in b.allDependencies ?? new string[0])
                    if (back.GetAssetBundleRecord(d) == null) { unresolved++; if (unresolved <= 10) r.Error("unresolved dependency " + b.assetBundleName + " -> " + d); }
                var f = new FileInfo(BuiltFile(subset, b.assetBundleName));
                if (f.Exists && f.Length != b.size) sizeBad++;
                var bd = (b.allDependencies ?? new string[0]).OrderBy(x => x, StringComparer.Ordinal);
                var sd = (s.allDependencies ?? new string[0]).OrderBy(x => x, StringComparer.Ordinal);
                if (f.Exists && !bd.SequenceEqual(sd))
                {
                    depDiff++;
                    if (examples.Count < 25)
                        examples.Add(b.assetBundleName + ": windows [" + string.Join(",", bd.ToArray()) + "] shipped [" + string.Join(",", sd.ToArray()) + "]");
                }
            }
            if (sizeBad > 0)
                r.Error(sizeBad + " records whose size != the file");
            if (!back.GetAssetBundleNamesWithVariant().SequenceEqual(shipped.GetAssetBundleNamesWithVariant()))
                r.Error("variant list differs from the shipped one");
            // fidelity signal, not an error: the Windows dependency graph vs the shipped (Switch) one
            r.Line(string.Format("Dpr.bin verified: {0} records, variants as shipped, dependency lists differing from the shipped graph: {1}{2}",
                back.recordCount, depDiff, subset ? " (subset: carried records keep shipped deps)" : ""));
            foreach (var e in examples)
                r.Line("  dep " + e);
            r.Line("Dpr.bin -> " + path + " (" + new FileInfo(path).Length + " bytes)");
            return r.Errors == 0;
        }

        // ---- hard-link layout --------------------------------------------------------------------------------------------------
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

        // <dir>/<projectName>/<bundle> for every record whose bundle was built, + <dir>/Dpr.bin. The directory must be NEW: nothing in
        // it is ever replaced (a stale link would keep an old bundle).
        static bool LinkLayout(Report r, string dir, bool subset, string[] editorBundles, string editorDir)
        {
            string manifest = ManifestOut(subset);
            if (!File.Exists(manifest))
            {
                r.Error("no Dpr.bin at " + manifest + " - build the bundles first");
                return false;
            }
            var m = AssetBundleDownloadManifest.Load(manifest);
            if (m == null || m.records == null || m.recordCount == 0)
            {
                r.Error("Dpr.bin unreadable: " + manifest);
                return false;
            }
            if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any())
            {
                r.Error("layout target is not empty: " + dir);
                return false;
            }
            int links = 0, copies = 0, absent = 0;
            foreach (var rec in m.records)
            {
                string src = BuiltFile(subset, rec.assetBundleName);   // main or second-call folder
                if (!File.Exists(src)) { absent++; continue; }
                links += Link(src, Path.Combine(dir, rec.projectName, rec.assetBundleName), ref copies);
                if (editorBundles != null && editorBundles.Contains(rec.assetBundleName))
                    links += Link(src, Path.Combine(editorDir, rec.assetBundleName), ref copies);
            }
            File.Copy(manifest, Path.Combine(dir, ManifestFileName));
            r.Line(string.Format("layout {0}: {1} hard links, {2} copies (link failed), {3} records without a built file (carried / subset), + {4}",
                dir, links, copies, absent, ManifestFileName));
            return true;
        }

        [DllImport("libc", EntryPoint = "link", SetLastError = true)]
        static extern int PosixLink(string oldpath, string newpath);

        static int Link(string src, string dst, ref int copies)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            bool linked;
            try { linked = Application.platform == RuntimePlatform.WindowsEditor ? CreateHardLink(dst, src, IntPtr.Zero) : PosixLink(src, dst) == 0; }
            catch (Exception) { linked = false; }
            if (linked)
                return 1;
            File.Copy(src, dst);
            copies++;
            return 0;
        }

        // ---- 5/6. player -------------------------------------------------------------------------------------------------------
        static bool BuildPlayer(Report r, bool development, bool subset)
        {
            if (!CheckCore(r, subset, true))
                return false;
            if (!File.Exists(ManifestOut(subset)))
            {
                r.Error("no Windows Dpr.bin (" + ManifestOut(subset) + ") - build the bundles first");
                return false;
            }
            // the legacy pipeline's text manifest of the whole output folder (every bundle's ClassTypes): with it the player build's
            // stripping keeps the engine / managed classes that only the bundles use (BuildPlayerOptions.assetBundleManifestPath)
            string bundleManifest = Path.Combine(BundleOut(subset), Path.GetFileName(BundleOut(subset)) + ".manifest");
            if (!File.Exists(bundleManifest))
            {
                r.Error("no bundle build manifest " + bundleManifest + " - build the bundles first");
                return false;
            }
            var drive = new DriveInfo(Path.GetPathRoot(BuildRoot));
            if (drive.AvailableFreeSpace < 10 * GiB)
            {
                r.Error(string.Format("refusing: {0:F1} GiB free on {1}, a player build needs >= 10 GiB (player, build cache)",
                    drive.AvailableFreeSpace / (double)GiB, drive.Name));
                return false;
            }
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            string outDir = Path.Combine(BuildRoot, Tag + (HybridTest ? "_hybrid" : "") + Flavour + "_" + stamp + (subset ? "_subset" : ""));
            if (Directory.Exists(outDir))
            {
                r.Error("output exists: " + outDir);
                return false;
            }
            string exe = Path.Combine(outDir, PlayerFile);
            string dataDir = Path.Combine(outDir, "Lustre_Data");
            string il2cppTemp = Path.Combine(Work, "il2cpp_tmp");
            Directory.CreateDirectory(il2cppTemp);
            int banksBefore = CountFiles(Path.Combine(Project, BanksDir));

            // remember everything this step changes
            string bdir = Path.Combine(Backups, "player_" + stamp);
            Directory.CreateDirectory(bdir);
            byte[] startupBytes = File.ReadAllBytes(Path.Combine(Project, StartupAsset));
            File.WriteAllBytes(Path.Combine(bdir, "StartupSettings.asset"), startupBytes);
            File.Copy(Path.Combine(Project, "ProjectSettings", "ProjectSettings.asset"), Path.Combine(bdir, "ProjectSettings.asset"));
            byte[] urpBytes = ReadUrpGlobalSettings();
            var prevBackend = PlayerSettings.GetScriptingBackend(BuildTargetGroup.Standalone);
            var hclr = HybridCLR.Settings.HybridCLRSettings.instance;
            bool prevHybridClr = hclr.enable;                                     // the phones' interpreter: off on the desktops
            bool prevHybridGlobal = hclr.useGlobalIl2cpp;
            string[] prevHotUpdate = hclr.hotUpdateAssemblies;
            var prevCppConfig = PlayerSettings.GetIl2CppCompilerConfiguration(BuildTargetGroup.Standalone);
            var prevStripLevel = PlayerSettings.GetManagedStrippingLevel(BuildTargetGroup.Standalone);
            bool prevStripEngine = PlayerSettings.stripEngineCode;
            bool prevDefaultApis = PlayerSettings.GetUseDefaultGraphicsAPIs(Target);
            var prevApis = PlayerSettings.GetGraphicsAPIs(Target);
            bool prevWwiseCopy = AkWwiseEditorSettings.Instance.CopySoundBanksAsPreBuildStep;
            // LUSTRE_GC_INCREMENTAL=1/0 (old name UDPR_GC_INCREMENTAL): incremental garbage collection for this build only (2026-11-21 profile: with it off each
            // collection is one ~18 ms frame - a dropped 60 Hz frame about every 36 s in a battle); unset: as the project is set
            bool prevGcIncremental = PlayerSettings.gcIncremental;
            string gcEnv = (Environment.GetEnvironmentVariable("LUSTRE_GC_INCREMENTAL") ?? Environment.GetEnvironmentVariable("UDPR_GC_INCREMENTAL"));
            bool gcChanged = (gcEnv == "1" || gcEnv == "0") && (gcEnv == "1") != prevGcIncremental;
            var envNames = new[] { "IL2CPP_CUSTOM_TEMP_DIR", "TMP", "TEMP", "_CL_" };
            var prevEnv = envNames.ToDictionary(n => n, n => Environment.GetEnvironmentVariable(n));
            // Wwise's AkPluginActivator re-flags its plugin importers for every build and does not put all of them back (measured:
            // 24 plugin .meta files left changed) - each one is written back byte for byte afterwards
            string pluginDir = Path.Combine(Project, "Assets", "Wwise", "Deployment", "Plugins");
            var pluginMetas = Directory.Exists(pluginDir)
                ? Directory.GetFiles(pluginDir, "*.meta", SearchOption.AllDirectories).ToDictionary(p => p, p => File.ReadAllBytes(p))
                : new Dictionary<string, byte[]>();
            // set only what differs: setting a value equal to the default still writes an explicit entry into ProjectSettings.asset
            var wantBackend = HybridTest ? ScriptingImplementation.IL2CPP : ScriptingImplementation.CoreCLR;
            // the HybridCLR test: IL2CPP's minimum stripping + the link.xml HybridCLR generates from the game assembly's references
            var wantStrip = HybridTest ? ManagedStrippingLevel.Minimal : ManagedStrippingLevel.Disabled;
            bool stripChanged = prevStripLevel != wantStrip;
            bool apisChanged = false, movedAside = false;
            WriteState("ACTIVE player build " + stamp + "\nstartup_backup=" + Path.Combine(bdir, "StartupSettings.asset") + "\n");

            bool ok = false;
            try
            {
                // Engine code stripping OFF for this run - a class only a bundle uses must never be missing at runtime ("Could not
                // produce class"). CoreCLR on the desktops (IL2CPP + HybridCLR is for the phones only). No managed stripping: the
                // game assembly generated at first run replaces Managed/Assembly-CSharp.dll and may call anything in the others.
                if (prevBackend != wantBackend)
                    PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, wantBackend);
                hclr.enable = HybridTest;                                       // in memory only: off -> its build steps stand down
                if (stripChanged)
                    PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Standalone, wantStrip);
                if (HybridTest)
                {
                    PlayerSettings.SetIl2CppCompilerConfiguration(BuildTargetGroup.Standalone, Il2CppCompilerConfiguration.Release);
                    hclr.useGlobalIl2cpp = false;                               // the project-local patched SDK (see the package's LUSTRE.md)
                    hclr.hotUpdateAssemblies = new[] { "Assembly-CSharp" };
                    // HybridCLR's generation: the hot-update DLL, link.xml + AOT generic references from it, the AOT assemblies
                    // stripped (a scripts-only build), the interpreter <-> AOT bridges (struct names hashed: Packages/.../LUSTRE.md)
                    r.Line("HybridCLR: GenerateAll (hot update: Assembly-CSharp)");
                    HybridCLR.Commands.PrebuildCommand.GenerateAll();
                }
                PlayerSettings.stripEngineCode = false;
                if (gcChanged)
                    PlayerSettings.gcIncremental = gcEnv == "1";
                r.Line("incremental GC: " + PlayerSettings.gcIncremental + (gcChanged ? " (LUSTRE_GC_INCREMENTAL, this build only)" : ""));
                if (Linux)
                    EnsureLinuxApis(r);
                else if (prevDefaultApis || !prevApis.SequenceEqual(WindowsApis))
                {
                    // Both desktop players need Vulkan for the FSR loader. Restore the editor's choice in finally.
                    apisChanged = true;
                    PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
                    PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, WindowsApis);
                }
                // il2cpp.exe and cl.exe inherit this process's environment: their temp files on E: (C: is nearly full), and _CL_ as the
                // registry holds it - an editor started through Git Bash inherits it path-mangled ("/D..." -> "C:/Program Files/Git/D...")
                if (HybridTest)
                    Environment.SetEnvironmentVariable("IL2CPP_CUSTOM_TEMP_DIR", il2cppTemp);
                Environment.SetEnvironmentVariable("TMP", il2cppTemp);
                Environment.SetEnvironmentVariable("TEMP", il2cppTemp);
                if (HybridTest && !Linux)
                {
                    Environment.SetEnvironmentVariable("_CL_", RegistryClOptions());
                    r.Line("C++ toolchain IL2CPP will pick: " + PickedMsvc() + "; _CL_ for the build '" + RegistryClOptions() + "'");
                }
                AkWwiseEditorSettings.Instance.CopySoundBanksAsPreBuildStep = false;   // in memory only (never saved)
                SetStartupFields(3, null);                                             // StreamingAssets, as shipped
                movedAside = MoveSwitchBundlesAside(r);
                if (!movedAside)
                    return false;

                var opts = new BuildPlayerOptions
                {
                    scenes = new[] { BootScene },
                    locationPathName = exe,
                    target = Target,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = development ? BuildOptions.Development : BuildOptions.None,
                    assetBundleManifestPath = bundleManifest,
                    extraScriptingDefines = Net10Defines(),
                };
                r.Line(string.Format("BuildPlayer -> {0} ({1}, " + (HybridTest ? "IL2CPP + HybridCLR (Assembly-CSharp interpreted), stripping Minimal + HybridCLR link.xml" : "CoreCLR, no managed stripping") + ", engine stripping off, {4}, scenes [{2}], bundle manifest {3})",
                    exe, development ? "development" : "release", BootScene, bundleManifest, "Vulkan"));
                BuildReport rep = BuildPipeline.BuildPlayer(opts);
                var sum = rep.summary;
                r.Line(string.Format("result {0}, {1:F1} min, size {2:F2} GiB, errors {3}, warnings {4}", sum.result, sum.totalTime.TotalMinutes,
                    sum.totalSize / (double)GiB, sum.totalErrors, sum.totalWarnings));
                int shown = 0;
                foreach (var st in rep.steps)
                    foreach (var msg in st.messages)
                        if ((msg.type == LogType.Error || msg.type == LogType.Exception) && shown++ < 40)
                            r.Line("  build " + msg.type + ": " + msg.content);
                if (sum.result != BuildResult.Succeeded)
                {
                    r.Error("BuildPlayer did not succeed");
                    return false;
                }
                ok = LinkLayout(r, Path.Combine(dataDir, "StreamingAssets", "AssetAssistant"), subset, null, null);
                int playerBanks = CountFiles(Path.Combine(dataDir, "StreamingAssets", "Audio", "GeneratedSoundBanks", "Windows"));
                if (playerBanks != banksBefore)
                    r.Error("player sound banks " + playerBanks + " != project " + banksBefore);
                if (HybridTest)
                {
                    if (!File.Exists(Path.Combine(outDir, "GameAssembly.so")))
                        r.Error("player is missing GameAssembly.so (IL2CPP)");
                    // the game assembly compiled for the player, where PcGameAssembly looks in a test build; the AOT assemblies as
                    // this build stripped them, for HybridCLR's metadata of generics over the game's types
                    HybridCLR.Commands.CompileDllCommand.CompileDll(BuildTarget.StandaloneLinux64);
                    string code = Path.Combine(dataDir, "StreamingAssets", "Lustre", "code"), aot = Path.Combine(dataDir, "StreamingAssets", "Lustre", "aot");
                    Directory.CreateDirectory(code);
                    Directory.CreateDirectory(aot);
                    File.Copy(Path.Combine(HybridCLR.SettingsUtil.GetHotUpdateDllsOutputDirByTarget(BuildTarget.StandaloneLinux64), "Assembly-CSharp.dll"),
                              Path.Combine(code, "Assembly-CSharp.dll"), true);
                    int aots = 0;
                    foreach (var f in Directory.GetFiles(HybridCLR.SettingsUtil.GetAssembliesPostIl2CppStripDir(BuildTarget.StandaloneLinux64), "*.dll"))
                    {
                        File.Copy(f, Path.Combine(aot, Path.GetFileName(f) + ".bytes"), true);
                        aots++;
                    }
                    r.Line("HybridCLR: game assembly -> " + code + ", " + aots + " AOT metadata assemblies -> " + aot);
                }
                else if (!File.Exists(Path.Combine(dataDir, "Managed", "Assembly-CSharp.dll")))
                    r.Error("player is missing Managed/Assembly-CSharp.dll (CoreCLR)");
                if (Linux)
                {
                    CopyLinuxWwisePlugins(r, dataDir);
                    WriteLinuxLauncher(r, outDir);
                }
                foreach (var need in new[] { "level0", "resources.assets", "StreamingAssets/Movie" })
                    if (!File.Exists(Path.Combine(dataDir, need)) && !Directory.Exists(Path.Combine(dataDir, need)))
                        r.Error("player is missing " + need);
                r.Line("player: " + exe);
                return ok && r.Errors == 0;
            }
            finally
            {
                r.Line("URP global settings written back: " + RestoreUrpGlobalSettings(urpBytes));   // first: a later step that throws must not skip it
                if (movedAside)
                    RestoreSwitchBundles(r);
                File.WriteAllBytes(Path.Combine(Project, StartupAsset), startupBytes);
                AssetDatabase.ImportAsset(StartupAsset, ImportAssetOptions.ForceUpdate);
                AkWwiseEditorSettings.Instance.CopySoundBanksAsPreBuildStep = prevWwiseCopy;
                foreach (var kv in prevEnv)
                    Environment.SetEnvironmentVariable(kv.Key, kv.Value);
                if (apisChanged)
                {
                    PlayerSettings.SetGraphicsAPIs(Target, prevApis);
                    PlayerSettings.SetUseDefaultGraphicsAPIs(Target, prevDefaultApis);
                }
                PlayerSettings.stripEngineCode = prevStripEngine;
                if (gcChanged)
                    PlayerSettings.gcIncremental = prevGcIncremental;
                if (stripChanged)
                    PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Standalone, prevStripLevel);
                int metasBack = 0;
                foreach (var kv in pluginMetas)
                {
                    if (File.Exists(kv.Key) && File.ReadAllBytes(kv.Key).SequenceEqual(kv.Value))
                        continue;
                    File.WriteAllBytes(kv.Key, kv.Value);
                    string asset = kv.Key.Substring(Project.Length + 1).Replace('\\', '/');
                    AssetDatabase.ImportAsset(asset.Substring(0, asset.Length - ".meta".Length), ImportAssetOptions.ForceUpdate);
                    metasBack++;
                }
                r.Line("Wwise plugin .meta files written back: " + metasBack + " of " + pluginMetas.Count);
                if (prevBackend != wantBackend)
                    PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, prevBackend);
                if (HybridTest)
                    PlayerSettings.SetIl2CppCompilerConfiguration(BuildTargetGroup.Standalone, prevCppConfig);
                hclr.enable = prevHybridClr;
                hclr.useGlobalIl2cpp = prevHybridGlobal;
                hclr.hotUpdateAssemblies = prevHotUpdate;
                int banksAfter = CountFiles(Path.Combine(Project, BanksDir));
                if (banksAfter != banksBefore)
                    r.Error("PROJECT sound banks changed during the build: " + banksBefore + " -> " + banksAfter + " (restore from romfs/Data/StreamingAssets/Audio/GeneratedSoundBanks/Switch)");
                bool startupSame = File.ReadAllBytes(Path.Combine(Project, StartupAsset)).SequenceEqual(startupBytes);
                if (!startupSame)
                    r.Error("StartupSettings.asset is not byte-identical to its backup " + bdir);
                r.Line("restored: StartupSettings (byte-identical " + startupSame + "), Wwise copy flag " + prevWwiseCopy + ", backend " + prevBackend +
                       ", stripping " + prevStripLevel + ", engine stripping " + prevStripEngine + ", environment" +
                       (apisChanged ? ", graphics APIs" : "") + (movedAside ? ", Switch bundles back in " + SwitchBundles : ""));
                WriteState("clean (last: player build " + stamp + ", " + (ok ? "OK" : "FAILED") + ")\n");
            }
        }

        // URP fills its global settings' player list (m_RuntimeSettings) for a player build and saves the asset with it; every Editor
        // save empties it again, so the tracked file holds it empty and each player build writes the file back byte for byte
        const string UrpGlobalSettings = "Assets/UniversalRenderPipelineGlobalSettings.asset";

        static byte[] ReadUrpGlobalSettings() { return File.ReadAllBytes(Path.Combine(Project, UrpGlobalSettings)); }

        static bool RestoreUrpGlobalSettings(byte[] before)
        {
            string path = Path.Combine(Project, UrpGlobalSettings);
            if (File.ReadAllBytes(path).SequenceEqual(before))
                return false;
            File.WriteAllBytes(path, before);
            AssetDatabase.ImportAsset(UrpGlobalSettings, ImportAssetOptions.ForceUpdate);
            return true;
        }

        // <player>/Lustre.sh: the product players' launcher (LustreProduct.LustreProductBuild.LinuxLauncher) without its handling of
        // the engine prefs: a development player keeps Unity's default company name, whose prefs other Unity programs share
        static void WriteLinuxLauncher(Report r, string outDir)
        {
            string path = Path.Combine(outDir, "Lustre.sh");
            File.WriteAllText(path, LustreProduct.LustreProductBuild.LinuxLauncher(PlayerSettings.companyName, PlayerSettings.productName, false),
                new UTF8Encoding(false));
            try
            {
                var chmod = System.Diagnostics.Process.Start("chmod", "755 \"" + path + "\"");
                chmod.WaitForExit();
            }
            catch (Exception e)
            {
                r.Error("Lustre.sh: chmod failed: " + e.Message);
            }
            r.Line("launcher: " + path);
        }

        // The Wwise Linux plugins into <player>/Lustre_Data/Plugins, where the Linux player's native plugin lookup finds them.
        static void CopyLinuxWwisePlugins(Report r, string dataDir)
        {
            string dst = Path.Combine(dataDir, "Plugins");
            Directory.CreateDirectory(dst);
            foreach (var plugin in LinuxWwisePlugins)
            {
                string src = Path.Combine(Project, "Assets", "Wwise", "Deployment", "Plugins", "Linux", "x86_64", plugin);
                string to = Path.Combine(dst, Path.GetFileName(plugin));
                if (!File.Exists(src)) { r.Error("Wwise Linux plugin missing: " + src); continue; }
                if (File.Exists(to)) { r.Line("Wwise plugin already in the player: " + to); continue; }
                File.Copy(src, to);
                r.Line("Wwise plugin copied into the player: " + plugin + " -> " + to);
            }
        }

        // _CL_ (extra cl.exe options) as Windows builds a fresh process environment: the user value wins over the machine value
        static string RegistryClOptions()
        {
            return Environment.GetEnvironmentVariable("_CL_", EnvironmentVariableTarget.User)
                ?? Environment.GetEnvironmentVariable("_CL_", EnvironmentVariableTarget.Machine);
        }

        // IL2CPP 2019.4.27f1 (Unity.IL2CPP.Building Msvc15SystemInstallation) takes the HIGHEST "VC Tools x64" over every Visual
        // Studio instance on the machine - there is no option to choose. This mirrors it for the report.
        static string PickedMsvc()
        {
            try
            {
                string vswhere = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Visual Studio", "Installer", "vswhere.exe");
                var psi = new System.Diagnostics.ProcessStartInfo(vswhere, "-all -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                };
                string best = null;
                Version bestV = null;
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    foreach (var line in p.StandardOutput.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string f = Path.Combine(line.Trim(), "VC", "Auxiliary", "Build", "Microsoft.VCToolsVersion.default.txt");
                        Version v;
                        if (File.Exists(f) && Version.TryParse(File.ReadAllText(f).Trim(), out v) && (bestV == null || v > bestV))
                        {
                            bestV = v;
                            best = line.Trim();
                        }
                    }
                    p.WaitForExit();
                }
                return best == null ? "NONE FOUND (IL2CPP cannot compile)" : "MSVC " + bestV + " in " + best;
            }
            catch (Exception e)
            {
                return "unknown (" + e.Message + ")";
            }
        }

        // ---- the Switch bundles out of the player's StreamingAssets ------------------------------------------------------------
        static bool MoveSwitchBundlesAside(Report r)
        {
            string src = Path.Combine(Project, SwitchBundles);
            if (Directory.Exists(SwitchAside))
            {
                r.Error("an aside copy already exists at " + SwitchAside + " - run Recover first");
                return false;
            }
            if (!Directory.Exists(src))
            {
                r.Warn("no Switch bundles at " + SwitchBundles + " (already out of the project)");
                return true;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(SwitchAside));
            AppendState("switch_bundles_aside=" + SwitchAside + "\n");
            Directory.Move(src, SwitchAside);
            if (File.Exists(src + ".meta"))
                File.Move(src + ".meta", SwitchAside + ".meta");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            r.Line("Switch bundles moved aside: " + SwitchBundles + " -> " + SwitchAside);
            return true;
        }

        static void RestoreSwitchBundles(Report r)
        {
            string dst = Path.Combine(Project, SwitchBundles);
            if (!Directory.Exists(SwitchAside))
                return;
            if (Directory.Exists(dst))
            {
                r.Error("cannot restore the Switch bundles: " + dst + " exists again (the aside copy stays at " + SwitchAside + ")");
                return;
            }
            Directory.Move(SwitchAside, dst);
            if (File.Exists(SwitchAside + ".meta") && !File.Exists(dst + ".meta"))
                File.Move(SwitchAside + ".meta", dst + ".meta");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            r.Line("Switch bundles restored to " + SwitchBundles);
        }

        // ---- editor play against the Windows bundles (developer mode, optional) ------------------------------------------------
        static bool EditorPlayFromBundles(Report r, bool subset)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                r.Error("leave Play mode first");
                return false;
            }
            if (ReadStartupField("_assetBundleTarget") != "0")
            {
                r.Error("StartupSettings target is " + ReadStartupField("_assetBundleTarget") + ", not 0 - run 'back to AssetDatabase' / Recover first");
                return false;
            }
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            string root = Path.Combine(BuildRoot, "editor_bundles_" + stamp + (subset ? "_subset" : ""));
            string platform = ReadStartupField("_platformName");
            // RuntimeLocation (2): cachePath = <URI>/AssetBundles/<platformName>; the _assetBundlesForEditor names load from
            // <URI>/AssetBundles/Editor in the editor (AssetManager.editorPath)
            string cache = Path.Combine(root, "AssetBundles", platform);
            string editorDir = Path.Combine(root, "AssetBundles", "Editor");
            var forEditor = StartupSettings.assetBundlesForEditor ?? new string[0];
            if (!LinkLayout(r, cache, subset, forEditor, editorDir))
                return false;
            Directory.CreateDirectory(Backups);
            string backup = Path.Combine(Backups, "StartupSettings.asset.editor_bundles_" + stamp);
            File.Copy(Path.Combine(Project, StartupAsset), backup);
            File.WriteAllText(Path.Combine(Backups, "StartupSettings.editor_bundles.latest.txt"), backup);
            WriteState("ACTIVE editor bundle mode " + stamp + "\nstartup_backup=" + backup + "\n");
            SetStartupFields(2, root.Replace('\\', '/'));
            r.Line("StartupSettings: target RuntimeLocation (2), URI " + root.Replace('\\', '/') + " - press Play; 'back to AssetDatabase' restores " + backup);
            return true;
        }

        static bool EditorPlayBack(Report r)
        {
            string latest = Path.Combine(Backups, "StartupSettings.editor_bundles.latest.txt");
            if (!File.Exists(latest))
            {
                r.Error("no editor-bundle backup recorded (" + latest + ")");
                return false;
            }
            string backup = File.ReadAllText(latest).Trim();
            File.WriteAllBytes(Path.Combine(Project, StartupAsset), File.ReadAllBytes(backup));
            AssetDatabase.ImportAsset(StartupAsset, ImportAssetOptions.ForceUpdate);
            WriteState("clean (editor back on AssetDatabase)\n");
            r.Line("StartupSettings restored byte for byte from " + backup + " (target " + ReadStartupField("_assetBundleTarget") + ")");
            return true;
        }

        static bool RecoverCore(Report r)
        {
            RestoreSwitchBundles(r);
            if (File.Exists(StateFile))
            {
                var m = Regex.Match(File.ReadAllText(StateFile), @"startup_backup=(.+)");
                if (File.ReadAllText(StateFile).Contains("ACTIVE") && m.Success && File.Exists(m.Groups[1].Value.Trim()))
                {
                    File.WriteAllBytes(Path.Combine(Project, StartupAsset), File.ReadAllBytes(m.Groups[1].Value.Trim()));
                    AssetDatabase.ImportAsset(StartupAsset, ImportAssetOptions.ForceUpdate);
                    r.Line("StartupSettings restored from " + m.Groups[1].Value.Trim());
                }
            }
            r.Line("StartupSettings target now " + ReadStartupField("_assetBundleTarget") + "; Switch bundles " +
                   (Directory.Exists(Path.Combine(Project, SwitchBundles)) ? "in place" : "MISSING") + "; aside copy " + (Directory.Exists(SwitchAside) ? "PRESENT" : "none"));
            WriteState("clean (recovered)\n");
            return true;
        }

        // ---- StartupSettings as TEXT (one line each; byte-exact restore from the backup) ---------------------------------------
        static string ReadStartupField(string field)
        {
            var m = Regex.Match(File.ReadAllText(Path.Combine(Project, StartupAsset)), "(?m)^  " + Regex.Escape(field) + ":[ ]?([^\r\n]*)");
            return m.Success ? m.Groups[1].Value.Trim() : "<missing>";
        }

        static void SetStartupFields(int target, string uri)
        {
            string path = Path.Combine(Project, StartupAsset);
            string text = File.ReadAllText(path);
            text = Regex.Replace(text, @"(?m)^(  _assetBundleTarget:) \d+", "${1} " + target);
            if (uri != null)
                text = Regex.Replace(text, @"(?m)^(  _assetBundleTargetURI:)[^\r\n]*", "${1} " + uri);
            File.WriteAllText(path, text, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(StartupAsset, ImportAssetOptions.ForceUpdate);
        }

        // ---- small helpers -----------------------------------------------------------------------------------------------------
        static int CountFiles(string dir)
        {
            return Directory.Exists(dir) ? Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Count(f => !f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) : -1;
        }

        static void WriteState(string s)
        {
            Directory.CreateDirectory(Work);
            File.WriteAllText(StateFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + " " + s);
        }

        static void AppendState(string s)
        {
            Directory.CreateDirectory(Work);
            File.AppendAllText(StateFile, s);
        }
    }
}
