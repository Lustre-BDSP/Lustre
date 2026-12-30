// The product player: Lustre's desktop player with no game code and no game data in it (docs/PLAYER_PACKAGING.md 1, 8).
//
// Runs only in the product project that setup/stages/product.py assembles from this checkout's own sources (Lustre.Player, the
// vendor plugins, the Wwise integration, the URP settings, the generator profiles, the owned shader resources) - never in the
// development project, whose Assets also hold the developer's exported game and the compiled base game code.
//
//   Unity -batchmode -projectPath <the product project: setup/lib/paths.py product_project> -buildTarget Linux64|Win64|OSXUniversal
//         -executeMethod LustreProduct.LustreProductBuild.Build    (env LUSTRE_PRODUCT_OUT = the player folder to create)
//
// What the player gets: one owned scene (Bootstrap: an empty object "Suspend", the shape of the original boot scene, which the game
// leaves to its own start-up code), CoreCLR without managed stripping, Vulkan only (Metal on a Mac), the Wwise native plugins, the Linux launcher,
// the first-run marker StreamingAssets/Lustre/bootstrap.txt and Wwise's empty bank folder. Its first start generates the game's code
// from the player's own dump, grafts the edit layer, installs the game assembly and its start-up callbacks, converts the game's
// data (including its Resources, served by PcResources) and restarts into the game. Beside the player, never packaged:
// converter_layouts/layouts, this editor's layouts of the converter's script pack (ConverterLayouts.cs, release.py).
// Marker in the log: LUSTRE_PRODUCT_BUILD OK <folder> | LUSTRE_PRODUCT_BUILD FAILED <reason>. Exit code 0 / 1.
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LustreProduct
{
    public static class LustreProductBuild
    {
        const string Marker = "lustre-product.json";            // written by setup/stages/product.py beside Assets/
        const string ScenePath = "Assets/LustreProduct/Bootstrap.unity";
        internal const string Company = "Lustre";               // PlayerSettings.companyName of product players (see Build)
        // compiled game code must never be in this player; the vendor DOTween modules (Assembly-CSharp-firstpass) are not game code
        static readonly string[] GameAssemblies = { "Assembly-CSharp", "AssetAssistant", "nn", "DebugLog", "DOTweenPro.Scripts" };
        // Wwise's own build step ships its Profile engine, which listens on the network for the authoring tool (UDP 24024 and two TCP
        // ports): a player gets the Release one. Flanger is the one effect of the game's Init.bnk that is a library of its own.
        static readonly string[] LinuxWwisePlugins = { "Release/libAkSoundEngine.so", "DSP/libAkFlanger.so" };
        static readonly string[] WindowsWwisePlugins = { "Release/AkSoundEngine.dll", "DSP/AkFlanger.dll" };

        static string Project => Path.GetDirectoryName(Application.dataPath);

        public static void Build()
        {
            int code = 1;
            try
            {
                string done = Run();
                Debug.Log("LUSTRE_PRODUCT_BUILD OK " + done);
                code = 0;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Debug.Log("LUSTRE_PRODUCT_BUILD FAILED " + e.Message);
            }
            if (Application.isBatchMode)
                EditorApplication.Exit(code);
        }

        static string Run()
        {
            if (!File.Exists(Path.Combine(Project, Marker)))
                throw new Exception("not the product project (no " + Marker + "): setup/stages/product.py makes it");
            var target = EditorUserBuildSettings.activeBuildTarget;
            bool linux = target == BuildTarget.StandaloneLinux64;
            bool mac = target == BuildTarget.StandaloneOSX;         // (a test player so far: docs/PORTING_MACOS.md)
            bool ios = target == BuildTarget.iOS;                   // (an Xcode project: docs/PORTING_IOS.md)
            bool android = target == BuildTarget.Android;           // (a Gradle project: docs/PORTING_ANDROID.md)
            bool phone = ios || android;
            if (!linux && !mac && !phone && target != BuildTarget.StandaloneWindows64)
                throw new Exception("active build target " + target + " - start the editor with -buildTarget Linux64, Win64, OSXUniversal, iOS or Android");
            string outDir = Environment.GetEnvironmentVariable("LUSTRE_PRODUCT_OUT");
            if (string.IsNullOrEmpty(outDir))
                throw new Exception("LUSTRE_PRODUCT_OUT is not set");
            if (Directory.Exists(outDir) && Directory.EnumerateFileSystemEntries(outDir).Any())
                throw new Exception("the output folder is not empty: " + outDir);
            var scripts = CompilationPipeline();
            if (scripts.Length > 0)
                throw new Exception("game assemblies are part of this project: " + string.Join(", ", scripts));

            var group = ios ? NamedBuildTarget.iOS : android ? NamedBuildTarget.Android : NamedBuildTarget.Standalone;
            // Unity names its per-user places after the company (~/.config/unity3d/<company>/<product>, %USERPROFILE%\AppData\
            // LocalLow\<company>\<product>, HKEY_CURRENT_USER\Software\<company>\<product>): a name of Lustre's own, so that
            // the launchers' clean-up there (Lustre.sh, native/windows_launcher) never touches another game's
            PlayerSettings.companyName = Company;
            string version = Environment.GetEnvironmentVariable("LUSTRE_PRODUCT_VERSION");      // (native/windows_launcher/VERSION)
            if (string.IsNullOrEmpty(version))
                throw new Exception("LUSTRE_PRODUCT_VERSION is not set");
            PlayerSettings.bundleVersion = version;                 // (what the Finder shows for the Mac app)
            PlayerSettings.macOS.buildNumber = version;
            if (!phone)                                             // (a phone: LustreProductHybrid.Prepare)
            {
                PlayerSettings.SetScriptingBackend(group, ScriptingImplementation.CoreCLR);
                PlayerSettings.SetManagedStrippingLevel(group, ManagedStrippingLevel.Disabled);
            }
            PlayerSettings.stripEngineCode = false;
            HybridCLR.Settings.HybridCLRSettings.instance.enable = false;   // (the phones' interpreter; in memory only: its build checks stand down)
            string hybrid = LustreProductHybrid.CodeDir;                    // (a developer's phone-style test player; else null)
            if (hybrid != null && !linux && !phone)
                throw new Exception("LUSTRE_PRODUCT_HYBRID is for Linux64, iOS and Android only");
            if (hybrid == null && phone)
                throw new Exception("a phone's build needs LUSTRE_PRODUCT_HYBRID (the game's code decides what the player keeps for it)");
            PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
            PlayerSettings.SetGraphicsAPIs(target, new[] { mac || ios ? GraphicsDeviceType.Metal : GraphicsDeviceType.Vulkan });
            if (mac)
                PlayerSettings.SetApplicationIdentifier(group, "org." + Company.ToLowerInvariant() + ".lustre");
            if (ios)
                LustreProductIos.Settings("org." + Company.ToLowerInvariant() + ".lustre");
#if UNITY_ANDROID
            if (android)
                LustreProductAndroid.Settings("org." + Company.ToLowerInvariant() + ".lustre");
#endif
            AssetDatabase.SaveAssets();

            MakeScene();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            if (hybrid != null)
                LustreProductHybrid.Prepare(hybrid, group);
            string exe = phone ? outDir : Path.Combine(outDir, linux ? "Lustre.x86_64" : mac ? "Lustre.app" : "Lustre.exe");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = exe,
                target = target,
                targetGroup = ios ? BuildTargetGroup.iOS : android ? BuildTargetGroup.Android : BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            });
            var sum = report.summary;
            Debug.Log(string.Format("[LustreProduct] BuildPlayer {0}: {1}, {2:F1} min, {3:F0} MiB, errors {4}", exe, sum.result,
                sum.totalTime.TotalMinutes, sum.totalSize / 1048576.0, sum.totalErrors));
            if (sum.result != BuildResult.Succeeded)
                throw new Exception("BuildPlayer did not succeed (" + sum.result + ")");

            // (what is added to the app from here on breaks the seal Unity made: product.py's last step signs it again)
            string data = ios ? Path.Combine(outDir, "Data") : mac ? Path.Combine(exe, "Contents", "Resources", "Data") : Path.Combine(outDir, "Lustre_Data");
            string streaming = Path.Combine(data, ios ? "Raw" : "StreamingAssets");
#if UNITY_ANDROID
            if (android)
                streaming = LustreProductAndroid.Streaming(outDir);
#endif
            // (Windows CoreCLR players keep Managed/ beside Lustre.exe, Linux ones under Lustre_Data)
            string managed = Directory.Exists(Path.Combine(outDir, "Managed")) ? Path.Combine(outDir, "Managed") : Path.Combine(data, "Managed");
            if (hybrid != null)
                LustreProductHybrid.Finish(outDir, streaming, target);
            foreach (var name in GameAssemblies)
                if (File.Exists(Path.Combine(managed, name + ".dll")))
                    throw new Exception("the player carries a game assembly: " + name + ".dll");
            if (hybrid == null && !File.Exists(Path.Combine(managed, "Lustre.Player.dll")))
                throw new Exception("the player is missing Lustre.Player.dll");
            string shipped = Path.Combine(streaming, "Lustre");
            Directory.CreateDirectory(shipped);
            File.WriteAllText(Path.Combine(shipped, "bootstrap.txt"), "Lustre desktop game-free bootstrap v1\n", new UTF8Encoding(false));
            if (ios)
            {
                LustreProductIos.Finish(outDir);
                return outDir;
            }
#if UNITY_ANDROID
            if (android)
            {
                LustreProductAndroid.Finish(outDir);
                return outDir;
            }
#endif
            if (linux)
            {
                // The Linux player looks in Plugins/, not in x86_64/, where Wwise's build step leaves its Profile engine.
                CopyWwisePlugins("Linux", LinuxWwisePlugins, Path.Combine(data, "Plugins"));
                File.Delete(Path.Combine(data, "Plugins", "x86_64", "libAkSoundEngine.so"));
                WriteLinuxLauncher(outDir);
            }
            else if (!mac)                                             // (the Mac's libraries are given to product.py, --mac-sound)
                CopyWwisePlugins("Windows", WindowsWwisePlugins, Path.Combine(data, "Plugins", "x86_64"));
            // this editor's script layouts for the converter's pack (release.py: scripts relayout; not part of a release)
            ConverterLayouts.Build(outDir, target);
            return outDir;
        }

        /// <summary>Script assemblies of this project that would be game code (must be none).</summary>
        static string[] CompilationPipeline()
        {
            // (GetProjects(Player): the player's script projects without test assemblies - GetAssemblies(Player) is obsolete in Unity 7)
            return UnityEditor.Compilation.CompilationPipeline.GetProjects(UnityEditor.Compilation.ProjectTarget.Player)
                .Select(p => p.name).Where(n => GameAssemblies.Contains(n)).ToArray();
        }

        static void MakeScene()
        {
            Directory.CreateDirectory(Path.Combine(Project, Path.GetDirectoryName(ScenePath)));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Suspend");
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new Exception("could not save " + ScenePath);
            AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceUpdate);
        }

        static void CopyWwisePlugins(string system, string[] plugins, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var plugin in plugins)
            {
                string src = Path.Combine(Project, "Assets", "Wwise", "Deployment", "Plugins", system, "x86_64", plugin);
                if (!File.Exists(src))
                    throw new Exception("Wwise " + system + " plugin missing: " + src);
                File.Copy(src, Path.Combine(dst, Path.GetFileName(plugin)), true);
            }
        }

        /// <summary>Lustre.sh, the Linux launcher: Lustre keeps everything beside the game, and Unity's own files can only be placed
        /// before the engine starts. Its log (-logFile, unless the command line names one) and its temporary cache (TMPDIR: the
        /// Vulkan pipeline cache vulkan_pso_cache.bin, which in /tmp - RAM on many distributions - was lost at every reboot) go
        /// into logs/ and cache/ of the Lustre folder: the script's own, or what BDSP_USER_DIR / --user-dir / RecompLauncher's RECOMPLAUNCHER_DATA
        /// name, in PcPaths' order (the first variable
        /// first; flags spelt as PcArgs takes them: any number of dashes, any case, `=value`). The .NET runtime's debugger pipes
        /// stay off (they were left in TMPDIR). The script execs the game, so every signal reaches the game itself. The game lies
        /// beside the script, or in program/ (a release: release.py).
        /// With `keepPrefs` Unity's engine prefs (PlayerPrefs: the game's own values, and the window's size and mode, which Unity
        /// reads at start and writes when it quits) are kept in settings.ini, as the line engine_prefs=: put where Unity
        /// reads them before the start, and after the game ends (a small watcher waits for it: the game's own restarts exec in
        /// the same process) the copy Unity wrote last is taken back and Unity's copies go, with the folders made for them when
        /// empty. Unity's place is ~/.config/unity3d/&lt;company&gt;/&lt;product&gt;/prefs, but this Unity reads and writes
        /// unity3d/unknown/unknown/prefs; both are handled. Those places are the desktop user's, whichever copy of the game runs:
        /// a start while a run of the same user folder goes joins it (the last to end takes them back), a start of another user
        /// folder while one runs is refused. A file another program had there is set aside beside the state and put back after the
        /// run; a run whose clean-up never ran (the watcher killed) is finished at the next start. When the user folder cannot
        /// be written there is nowhere to keep them: the run's own files are removed, nothing else. Product players only:
        /// development players keep Unity's default company name, whose prefs other Unity programs share.</summary>
        internal static string LinuxLauncher(string company, string product, bool keepPrefs)
        {
            return "#!/bin/sh\n" +
                "# Lustre on Linux. Lustre keeps everything beside the game: Unity's log and its temporary cache (the Vulkan pipeline\n" +
                "# cache) go to logs/ and cache/ here (or in the BDSP_USER_DIR / --user-dir folder)" +
                (keepPrefs ? ", and so do the engine prefs\n# (PlayerPrefs) to settings.ini: Unity's copies in ~/.config/unity3d go after the game ends" : "") +
                ". Start the game with this script.\n" +
                "here=$(cd \"$(dirname \"$0\")\" && pwd)\n" +
                "user=${BDSP_USER_DIR:-}\n" +
                "log=yes quiet= tells=\n" +
                "want=\n" +
                "for a in \"$@\"; do\n" +
                "  if [ -n \"$want\" ]; then want=; [ -n \"${BDSP_USER_DIR:-}\" ] || user=$a; continue; fi\n" +
                "  case $a in -*) ;; *) continue ;; esac\n" +
                "  k=$(printf '%s' \"$a\" | sed 's/^-*//' | tr '[:upper:]' '[:lower:]')\n" +
                "  case $k in\n" +
                "    user-dir) want=1 ;;\n" +
                "    user-dir=*) [ -n \"${BDSP_USER_DIR:-}\" ] || user=${a#*=} ;;\n" +
                "    logfile|logfile=*) log=no ;;\n" +
                "    batchmode|prepare) quiet=yes ;;\n" +
                "    help|help=*) tells=yes ;;\n" +
                "  esac\n" +
                "done\n" +
                "[ -z \"$want\" ] || [ -n \"${BDSP_USER_DIR:-}\" ] || user=   # (a last --user-dir with no folder: the default, as PcPaths)\n" +
                "[ -n \"$user\" ] || user=${RECOMPLAUNCHER_DATA:-$here}\n" +
                "case $user in /*) ;; *) user=$PWD/$user ;; esac\n" +
                "ok=no\n" +
                "if mkdir -p \"$user/cache\" \"$user/logs\" 2>/dev/null && [ -w \"$user\" ] && [ -w \"$user/cache\" ]; then\n" +
                "  ok=yes\n" +
                "  export TMPDIR=\"$user/cache\"\n" +
                "  [ $log = yes ] && set -- -logFile \"$user/logs/Lustre.log\" \"$@\"\n" +
                "else\n" +
                "  [ $log = yes ] && set -- -logFile - \"$@\"   # (the game says why it cannot start here; its log goes to the terminal)\n" +
                "fi\n" +
                "export DOTNET_EnableDiagnostics_Debugger=0\n" +
                "# (the desktop remembers volume and mute per program, and Unity's stream has the same name in every Unity game: an id of Lustre's own)\n" +
                "export PULSE_PROP=\"application.id=Lustre${PULSE_PROP:+ $PULSE_PROP}\"\n" +
                "# (a run without a window, --prepare: engine prefs of its own that nobody keeps, so it may run beside a game)\n" +
                "[ -z \"$quiet\" ] || [ $ok = no ] || export XDG_CONFIG_HOME=\"$user/cache/config\"\n" +
                (keepPrefs ? LinuxPrefs.Replace("<company>", company).Replace("<product>", product) : "") +
                "exe=$here/Lustre.x86_64\n" +
                "[ -f \"$exe\" ] || exe=$here/program/Lustre.x86_64\n" +
                "# (what a run without a window or --help tells goes to this output: Unity turns its own into the log. PcArgs.ToTerminal)\n" +
                "[ -z \"$quiet$tells\" ] || { exec 7>&1; export LUSTRE_STDOUT=7; }\n" +
                "exec \"$exe\" \"$@\"\n";
        }

        // Lustre.sh's engine prefs part (see LinuxLauncher and the comments in the script).
        const string LinuxPrefs =
@"# Unity's engine prefs: kept in settings.ini (engine_prefs=, base64) between runs, in ~/.config/unity3d only while the game
# runs. This Unity reads and writes them under unknown/unknown rather than the game's names: both places are handled. They
# are the desktop user's, whichever copy of Lustre runs, so their state (unity3d/lustre_prefs.state: the user folder that
# owns them, or - when it cannot be written; the phase; the places left alone; the runs using them) sits beside them and
# is changed only under a lock every copy shares. Each step is recorded before it is made: a run whose clean-up never ran
# is finished at the next start. Without flock (util-linux) none of this is done.
if [ -z ""$quiet"" ] && command -v flock >/dev/null 2>&1; then
cfg=""${XDG_CONFIG_HOME:-$HOME/.config}/unity3d""
p1=""$cfg/<company>/<product>""
p2=""$cfg/unknown/unknown""
state=""$cfg/lustre_prefs.state""
lockf=""${XDG_RUNTIME_DIR:-/tmp}/lustre-unity-prefs-$(id -u).lock""
game=$$
me=-
[ $ok = yes ] && me=$user
say() {
  printf 'Lustre: %s\n' ""$1"" >&2
  [ -t 2 ] || [ -z ""${DISPLAY:-}${WAYLAND_DISPLAY:-}"" ] || ! command -v zenity >/dev/null 2>&1 ||
    zenity --error --no-wrap --title=Lustre --text=""$1"" >/dev/null 2>&1
}
lock() { { command exec 9>>""$lockf""; } 2>/dev/null && flock -w 30 9; }
unlock() { exec 9>&-; }
refuse() { unlock; say ""$1""; exit 1; }
alive() { kill -0 ""$1"" 2>/dev/null && case $(tr '\0' ' ' < ""/proc/$1/cmdline"" 2>/dev/null) in *Lustre*) true ;; *) false ;; esac; }
load() { owner=$(sed -n 1p ""$state""); phase=$(sed -n 2p ""$state""); leave=$(sed -n 3p ""$state""); [ -n ""$owner"" ] || owner=-; }
others() { sed '1,3d' ""$state"" | while read -r r; do [ ""$r"" != $game ] && alive ""$r"" && echo ""$r""; done; }
put() { printf '%s\n' ""$@"" > ""$state.new"" && mv -f ""$state.new"" ""$state""; }      # owner phase leave runs...
skip() { case $leave in *""|$1|""*) true ;; *) false ;; esac; }
# the kept copy (an owner folder's settings.ini) to stdout; false: none
kept_prefs() { [ -f ""$1/settings.ini"" ] && grep -q '^engine_prefs=.' ""$1/settings.ini"" && sed -n 's/^engine_prefs=//p' ""$1/settings.ini"" | head -n 1 | base64 -d; }
# a file becomes the kept copy; the other settings stay as they are, and all of it when it cannot be written
keep_prefs() {
  ini=""$1/settings.ini""
  if [ -f ""$ini"" ]; then grep -v '^engine_prefs=' ""$ini"" > ""$ini.new""; [ $? -le 1 ]; else : > ""$ini.new""; fi &&
    printf 'engine_prefs=%s\n' ""$(base64 < ""$2"" | tr -d '\n')"" >> ""$ini.new"" && mv -f ""$ini.new"" ""$ini"" || { rm -f ""$ini.new""; return 1; }
}
drop() { for p in ""$p1"" ""$p2""; do skip ""$p"" || rm -f ""$p/prefs"" || return 1; done; }
# run -> back: Unity's copy (one that differs from the kept copy; the newer of two) becomes the owner's kept one, then
# Unity's copies go; nothing changes when it cannot be saved (it is tried again at the next start)
capture() {
  if [ ""$owner"" != - ] && [ -d ""$owner"" ]; then   # (an owner folder that is gone: nowhere to keep them)
    old= new=
    kept_prefs ""$owner"" >/dev/null 2>&1 && old=$(kept_prefs ""$owner"" | cksum)
    for p in ""$p1"" ""$p2""; do
      skip ""$p"" && continue
      [ -f ""$p/prefs"" ] && [ ""$(cksum < ""$p/prefs"")"" != ""$old"" ] || continue
      [ -n ""$new"" ] && [ ""$new"" -nt ""$p/prefs"" ] && continue
      new=$p/prefs
    done
    if [ -n ""$new"" ]; then keep_prefs ""$owner"" ""$new"" || return 1; fi
  fi
  drop
}
# back: another program's files return, then the state goes
restore() {
  n=0
  for p in ""$p1"" ""$p2""; do
    n=$((n + 1))
    skip ""$p"" && continue
    o=""$cfg/lustre_prefs.other$n""
    if [ -f ""$o"" ]; then mkdir -p ""$p"" && mv -f ""$o"" ""$p/prefs"" || return 1; fi
    rmdir ""$p"" ""${p%/*}"" 2>/dev/null
  done
  rm -f ""$state""
  rmdir ""$cfg"" 2>/dev/null
  return 0
}
# finishes what the state's run left, from its phase on: setup (another program's files being set aside: they return),
# install (the kept copy being put in place: it goes), run (the game had them: taken back), back
finish() {
  load
  case $phase in
    install) drop || return 1 ;;
    run) capture || return 1 ;;
  esac
  case $phase in install|run) put ""$owner"" back ""$leave"" || return 1 ;; esac
  restore
}
lock || refuse ""Another start of Lustre holds the engine prefs' lock ($lockf). Try again in a moment.""
joined=
if [ -f ""$state"" ]; then
  load
  running=
  [ ""$phase"" = run ] && running=$(others)
  if [ -n ""$running"" ]; then
    [ ""$owner"" = ""$me"" ] || refuse ""Another copy of Lustre is running (its files are in $owner), and both would use the engine prefs in $cfg. Close it, then start this one.""
    put ""$owner"" run ""$leave"" $running $game || refuse ""Lustre could not write $state.""
    joined=yes   # (a run of this user folder has them in place: this one joins it)
  else
    finish || refuse ""Lustre could not take back the engine prefs of its last run (to $owner). Make room there, or make it writable, and start again.""
  fi
fi
if [ -z ""$joined"" ]; then
  owner=$me leave=
  n=0
  for p in ""$p1"" ""$p2""; do   # another program's file: set aside for the run; left alone when nothing can be kept, or no copy fits
    n=$((n + 1))
    [ -f ""$p/prefs"" ] && { [ $ok = no ] || [ -e ""$cfg/lustre_prefs.other$n"" ]; } && leave=""$leave|$p|""
  done
  { mkdir -p ""$cfg"" && put ""$owner"" setup ""$leave"" $game; } 2>/dev/null || refuse ""Lustre could not write $state.""
  n=0
  for p in ""$p1"" ""$p2""; do
    n=$((n + 1))
    o=""$cfg/lustre_prefs.other$n""
    skip ""$p"" || [ ! -f ""$p/prefs"" ] || mv ""$p/prefs"" ""$o"" 2>/dev/null || [ ! -f ""$p/prefs"" ] || {
      rm -f ""$o""
      leave=""$leave|$p|""
      put ""$owner"" setup ""$leave"" $game || { finish; refuse ""Lustre could not write $state.""; }
    }
  done
  put ""$owner"" install ""$leave"" $game || { finish; refuse ""Lustre could not write $state.""; }
  if [ $ok = yes ] && kept_prefs ""$user"" >/dev/null 2>&1; then
    for p in ""$p1"" ""$p2""; do
      skip ""$p"" || { mkdir -p ""$p"" && kept_prefs ""$user"" > ""$p/prefs""; } || { finish; refuse ""Lustre could not put its engine prefs in $p.""; }
    done
  fi
  put ""$owner"" run ""$leave"" $game || { finish; refuse ""Lustre could not write $state.""; }
fi
unlock
# after the game (this process, once exec'd) ends: the last run using the prefs takes them back
( trap '' HUP INT TERM
  while kill -0 $game 2>/dev/null; do sleep 1; done
  lock || exit 0   # (the state stays: the next start finishes it)
  if [ -f ""$state"" ]; then
    load
    running=
    [ ""$phase"" = run ] && running=$(others)
    if [ -n ""$running"" ]; then put ""$owner"" run ""$leave"" $running
    else finish; fi
  fi
  unlock ) </dev/null >/dev/null 2>&1 &
fi
";

        // Lustre.sh: see LinuxLauncher.
        static void WriteLinuxLauncher(string outDir)
        {
            string path = Path.Combine(outDir, "Lustre.sh");
            File.WriteAllText(path, LinuxLauncher(PlayerSettings.companyName, PlayerSettings.productName, true), new UTF8Encoding(false));
            var chmod = System.Diagnostics.Process.Start("chmod", "755 \"" + path + "\"");
            chmod.WaitForExit();
        }
    }
}
