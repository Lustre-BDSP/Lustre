#if !SWITCH
// The game's code for this run: the game assembly (Assembly-CSharp), generated from the player's own dump on first start and
// grafted with Lustre's code that hooks into the game (docs/PLAYER_PACKAGING.md 1a). This assembly (Lustre.Player) never
// references it; it finds or loads it:
//
// - Desktops (CoreCLR): it is Managed/Assembly-CSharp.dll, which Unity loads at start like any script assembly and whose start-up
//   hooks ([RuntimeInitializeOnLoadMethod]) Unity runs itself. Nothing to do here.
// - Phones (IL2CPP, no JIT): it is not part of the build. It is loaded here, at the first start-up phase, through HybridCLR's
//   interpreter: first the metadata of the AOT assemblies (StreamingAssets/Lustre/aot/*.dll.bytes, the build's own stripped engine /
//   package / Lustre assemblies - generics the game instantiates over its own types need it), then the game assembly. Unity knows
//   nothing of its start-up hooks, so this file runs them, each in its own phase.
//
// Where the game assembly is looked for: <data folder>/code/Assembly-CSharp.dll (written by the first start), then
// StreamingAssets/Lustre/code/Assembly-CSharp.dll (test builds only: the Linux IL2CPP test player carries the project's own).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Reflection;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    public static class PcGameAssembly
    {
        public const string Name = "Assembly-CSharp";

        /// <summary>The game assembly of this run; null before the first start made one (phones) or when none was found.</summary>
        public static Assembly Game { get; private set; }

        /// <summary>True when this file loaded it (phones): then it also runs the game's start-up hooks.</summary>
        public static bool LoadedHere { get; private set; }

        /// <summary>The player's managed assembly folder (CoreCLR desktops), or null (IL2CPP): Linux keeps it in Lustre_Data/Managed,
        /// Windows beside Lustre.exe, macOS in Lustre.app/Contents/Resources/Data/Managed (Application.dataPath is Lustre.app/Contents
        /// there). Main thread (Unity's paths).</summary>
        public static string ManagedDir()
        {
            foreach (var dir in new[] { Path.Combine(Application.dataPath, "Managed"),
                                        Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", "Managed"),
                                        Path.Combine(Application.dataPath, "Resources", "Data", "Managed") })
                if (Directory.Exists(dir) && File.Exists(Path.Combine(dir, "Lustre.Player.dll")))
                    return dir;
            return null;
        }

        /// <summary>The game assembly the first start made, and the game's texts read with it: in the game's data file.</summary>
        public static string CodeDir => CodeDirOf(PcData.Root);
        internal static string CodeDirOf(string root) => Path.Combine(root, "code");

        static bool looked;
        static readonly List<RuntimeInitializeLoadType> phasesRun = new List<RuntimeInitializeLoadType>();

        // Command-only starts intentionally skip Find, so inspect the loaded assemblies rather than the cached Game property.
        // A product player (bootstrap.txt) also needs the game's Resources converted and opened by this run: a conversion stopped
        // after the install, or one made in this process, holds the first-run screen / restarts like a missing game assembly.
        // It also needs Managed/ to hold what the first start built for THIS player (PcGenerate.Installed): a new release
        // unpacked over an installed one brings a new index, registry and edit layer and keeps the old game assembly + data.
        internal static bool NeedsInstall => File.Exists(Path.Combine(PcShipped.Dir, "bootstrap.txt")) &&
            (!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == Name) || !PcResources.Installed || !InstalledAtStart);

        static bool? installedAtStart;
        /// <summary>PcGenerate.Installed, checked once per run (an install in this run takes effect after the restart it asks for).</summary>
        static bool InstalledAtStart
        {
            get
            {
                if (installedAtStart == null)
                {
                    string managed = ManagedDir();
                    if (managed == null) installedAtStart = true;                   // (IL2CPP: nothing installed into Managed/)
                    else
                    {
                        installedAtStart = PcGenerate.Installed(CodeDir, managed, out string reason);
                        if (installedAtStart == false)
                            UnityEngine.Debug.Log("[PcGameAssembly] the game's code needs installing again: " + reason);
                    }
                }
                return installedAtStart.Value;
            }
        }

        // one hook per start-up phase, in Unity's order; the first finds / loads the game assembly
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void PhaseSubsystemRegistration() => Phase(RuntimeInitializeLoadType.SubsystemRegistration);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void PhaseAfterAssembliesLoaded() => Phase(RuntimeInitializeLoadType.AfterAssembliesLoaded);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void PhaseBeforeSplashScreen() => Phase(RuntimeInitializeLoadType.BeforeSplashScreen);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void PhaseBeforeSceneLoad() => Phase(RuntimeInitializeLoadType.BeforeSceneLoad);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void PhaseAfterSceneLoad() => Phase(RuntimeInitializeLoadType.AfterSceneLoad);

        static void Phase(RuntimeInitializeLoadType phase)
        {
            if (Application.isEditor)
                return;
            // These commands run before a game assembly exists in a game-free player.
            // Their own entry points validate inputs and report failures without starting the game.
            if (PcArgs.Has("--help") || PcArgs.Has("--prepare") || PcArgs.Has("--generate-only") || PcArgs.Has("--build-editlayer") || PcArgs.Has("--source-workspace"))
                return;
            if (!looked)
            {
                looked = true;
                Find();
            }
            if (LoadedHere)
                RunHooks(phase);
            phasesRun.Add(phase);
            // No game startup code exists to call Hold yet. Use this already registered owned callback to show its screen.
            if (phase == RuntimeInitializeLoadType.AfterSceneLoad && NeedsInstall)
                PcFirstRun.Hold(null);
        }

        static void Find()
        {
            Game = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == Name);
            if (Game != null)
                return;                                   // the desktops: Unity loaded it and runs its hooks
#if ENABLE_IL2CPP && !UNITY_EDITOR
            Load();
#else
            if (!NeedsInstall)
                UnityEngine.Debug.LogError("[PcGameAssembly] no " + Name + " is loaded");
#endif
        }

        /// <summary>The game assembly file this run would load (phones), or null.</summary>
        public static string FindFile()
        {
            foreach (var dir in new[] { CodeDir, Path.Combine(PcShipped.Dir, "code") })
            {
                string p = Path.Combine(dir, Name + ".dll");
                if (File.Exists(p))
                    return p;
            }
            return null;
        }

#if ENABLE_IL2CPP && !UNITY_EDITOR
        static readonly List<IDisposable> mapped = new List<IDisposable>();   // (for as long as the program runs)

        /// <summary>A file, or an entry of a data file, mapped read-only where it lies. The interpreter reads code and metadata in place: as clean file pages they do not count against
        /// a phone's memory limit (23 MB for the game assembly, which a copy would take twice).</summary>
        static (IntPtr, int) Map(string file)
        {
            if (!File.Locate(file, out string real, out long offset, out long length)) throw new FileNotFoundException("There is no " + file, file);
            int size = checked((int)length);
            var stream = new FileStream(real, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);      // (others may have the data file open)
            mapped.Add(stream);
            var map = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, true);
            mapped.Add(map);
            var view = map.CreateViewAccessor(offset, size, MemoryMappedFileAccess.Read);
            mapped.Add(view);
            return (IntPtr.Add(view.SafeMemoryMappedViewHandle.DangerousGetHandle(), (int)view.PointerOffset), size);
        }

        /// <summary>Loads the game assembly through the interpreter; false when there is none yet (the first start makes it, then
        /// calls this again and catches up on the start-up phases already past).</summary>
        public static bool Load()
        {
            if (Game != null)
                return true;
            string file = FindFile();
            if (file == null)
            {
                UnityEngine.Debug.Log("[PcGameAssembly] no game assembly yet (" + Path.Combine(CodeDir, Name + ".dll") + ")");
                return false;
            }
            var t0 = DateTime.UtcNow;
            int aot = 0;
            string aotDir = Path.Combine(PcShipped.Dir, "aot");
            if (Directory.Exists(aotDir))
                foreach (var f in Directory.GetFiles(aotDir, "*.dll.bytes").OrderBy(x => x, StringComparer.Ordinal))
                {
                    var (at, size) = Map(f);
                    var err = HybridCLR.RuntimeApi.LoadMappedMetadataForAOTAssembly(at, size, HybridCLR.HomologousImageMode.SuperSet);
                    if (err != HybridCLR.LoadImageErrorCode.OK)
                        UnityEngine.Debug.LogError("[PcGameAssembly] AOT metadata " + Path.GetFileName(f) + ": " + err);
                    else
                        aot++;
                }
            try
            {
                var (at, size) = Map(file);
                Game = HybridCLR.RuntimeApi.LoadMappedAssembly(at, size);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is BadImageFormatException)
            {
                // Game stays null: the first start's recovery makes the game assembly again
                UnityEngine.Debug.LogError("[PcGameAssembly] could not load " + file + ": " + e.GetType().Name + ": " + e.Message);
                return false;
            }
            LoadedHere = true;
            UnityEngine.Debug.Log("[PcGameAssembly] " + file + " loaded through HybridCLR (" + aot + " AOT metadata assemblies, " +
                                  (int)(DateTime.UtcNow - t0).TotalMilliseconds + " ms)");
            foreach (var past in phasesRun.ToArray())     // a load after the first start: the phases already past
                RunHooks(past);
            return true;
        }
#endif

        // the game's [RuntimeInitializeOnLoadMethod] methods of one phase, in metadata order (types, then methods); a hook without a
        // load type is AfterSceneLoad, as in Unity
        static void RunHooks(RuntimeInitializeLoadType phase)
        {
            Type[] types;
            try { types = Game.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            int n = 0;
            foreach (var type in types.OrderBy(t => t.MetadataToken))
                foreach (var m in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                                      .OrderBy(x => x.MetadataToken))
                {
                    var attr = m.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>();
                    if (attr == null || attr.loadType != phase || m.GetParameters().Length != 0 || m.ContainsGenericParameters)
                        continue;
                    try { m.Invoke(null, null); n++; }
                    catch (TargetInvocationException e) { UnityEngine.Debug.LogException(e.InnerException ?? e); }
                }
            UnityEngine.Debug.Log("[PcGameAssembly] " + phase + ": " + n + " start-up hooks of the game assembly");
        }
    }
}
#endif
