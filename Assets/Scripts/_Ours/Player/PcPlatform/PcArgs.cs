#if !SWITCH
// PC platform layer: the player's command-line flags.
//
// Every setting a launcher (Steam, Lutris, Heroic, Bazzite's tools, a script) may want to set has a flag, so the game can be
// started without clicking through menus. Flags are written --name value or --name=value (a single dash works too); unknown
// flags are left alone (Unity reads its own: -screen-*, -logFile, ...). `--help` prints the list and quits.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PcPlatform
{
    public static class PcArgs
    {
        // name, value shown in the help ("" = a switch), what it does
        static readonly string[,] Flags =
        {
            { "--user-dir", "<folder>", "another Lustre folder: saves, settings, data, mods and logs are there (created if missing)" },
            { "--fullscreen", "", "exclusive full screen" },
            { "--borderless", "", "borderless full-screen window" },
            { "--windowed", "", "a window" },
            { "--width", "<pixels>", "window / screen width (with --height)" },
            { "--height", "<pixels>", "window / screen height (with --width)" },
            { "--set", "<key>=<value>", "a settings.ini setting for this run only (repeatable), e.g. --set vsync=0" },
            { "--data", "<folder>", "the folder of the data files (default: data/ in the Lustre folder; the game is prepared on the first start)" },
            { "--loose", "<folder>", "(tests) files in <folder>/Brilliant Diamond.lustre/... go over the entries of that data file for this run" },
            { "--prepare", "", "convert the game data (--dump) and import mods (--mod), then quit; no window (exit 0 done, 1 failed, 2 bad arguments, 4 the game folder cannot be written, 5 done, but the National Dex could not be brought up to date)" },
            { "--dump", "<folder|.nup>", "your Brilliant Diamond or Shining Pearl v1.3.0, for --prepare: the folder holding exefs/ and romfs/, or a .nup file with both" },
            { "--dump-diamond", "<folder|.nup>", "with --prepare: your Brilliant Diamond (skipped when it is prepared already)" },
            { "--dump-pearl", "<folder|.nup>", "with --prepare: your Shining Pearl (skipped when it is prepared already)" },
            { "--progress", "", "with --prepare, for launchers: also print lines like 'progress 0.4 Converting...' (docs/RECOMPLAUNCHER.md)" },
            { "--ready-file", "<file>", "with --prepare, for launchers: written when the game is ready, and removed while it is being prepared" },
            { "--for", "<system>", "with --prepare: prepare the game for a player of another system (mac, ios, android); needs --data" },
            { "--for-list", "<file>", "with --for: make everything that is listed there for a phone (the menu's Prepare for a phone writes it)" },
            { "--progress-file", "<file>", "with --prepare: keep writing there how far it is (the menu's Prepare for a phone reads it)" },
            { "--for-app", "<Lustre.app>", "(tests) with --prepare --for mac: also puts the game's code into this app (sign it afterwards)" },
            { "--exefs", "<folder>", "the ExeFS folder when it is not beside the RomFS (the game's code is generated from it)" },
            { "--romfs", "<folder>", "the RomFS's Data folder when it is not under --dump (for --generate-only)" },
            { "--generate-only", "", "(tests) generate the game's code from --dump into --out, check it against this release's hashes, quit" },
            { "--out", "<folder>", "generation output, or the private source workspace inside the checkout's SetupWork" },
            { "--graft", "", "(tests) --generate-only also grafts the generated code into this player's game assembly (no install)" },
            { "--record", "", "(developers) --generate-only --graft of a game this player records no game assembly for: build it, print its SHA-256" },
            { "--build-editlayer", "", "(developers, desktop) build the edit layer's bundle into this player from --dump (tools/editlayer/README.md), quit" },
            { "--source-workspace", "", "(developers, desktop) export, inspect or build local generated-source edits, quit" },
            { "--source-action", "export|status|build", "(developers) source workspace action (default: export); --out stays inside SetupWork" },
            { "--build-out", "<folder>", "(developers) new private SetupWork folder for the source edit build; never overwrites an existing output" },
            { "--source-dll", "<file>", "(developers) your generated game DLL for the source workspace" },
            { "--decompiler", "<file>", "(developers) an already installed ICSharpCode.Decompiler.dll; nothing is downloaded" },
            { "--reference-dir", "<folder>", "(developers) extra assembly search directory for source export (repeatable)" },
            { "--project", "<folder>", "(developers) the Lustre checkout containing the command's own source" },
            { "--work", "<folder>", "(developers) command compilation and scratch folder" },
            { "--dotween", "pro|free", "(developers) --build-editlayer: the DOTween the project has (default pro; setup/lib/tween_route.py)" },
            { "--refpack", "<folder>", "(developers) the .NET reference pack (its SDK's Roslyn compiles the command and the patch)" },
            { "--sdk", "<folder>", "(developers) with --build-editlayer: the .NET SDK folder (<dotnet>/sdk/<version>) whose C# compiler to use" },
            { "--generated", "<folder>", "(developers) --build-editlayer or --generate-only --graft on these generated assemblies (no generation)" },
            { "--no-bundle", "", "(developers) --build-editlayer stops after the patch assembly (no bundle written)" },
            { "--mod", "<zip|folder>", "import a Switch mod as downloaded (repeatable); with --prepare without a window" },
            { "--natdex-lumi", "<folder>", "a Luminescent folder for the National Dex import; needed only when the installed Luminescent lacks its original files" },
            { "--natdex-forget", "", "with --prepare: remove the remembered National Dex dump folders from the local settings (a Lustre extension)" },
            { "--natdex-species", "<ids>", "optionally restrict National Dex models to a comma-separated list of national numbers, including their forms" },
            { "--natdex-xy", "<image>", "your decrypted X or Y image or extracted RomFS" },
            { "--natdex-oras", "<image>", "your decrypted Omega Ruby or Alpha Sapphire image or extracted RomFS" },
            { "--natdex-sm", "<image>", "your decrypted Sun or Moon image or extracted RomFS" },
            { "--natdex-usum", "<image>", "your decrypted Ultra Sun or Ultra Moon image or extracted RomFS" },
            { "--natdex-sv", "<folder>", "your Scarlet or Violet dump for National Dex species, models and text" },
            { "--natdex-home-blueprints", "<folder>", "optional local HOME material animation blueprints for Violet panels" },
            { "--natdex-swsh", "<folder>", "your Sword or Shield dump for National Dex battle models" },
            { "--natdex-la", "<folder>", "your Legends Arceus dump for National Dex battle models" },
            { "--natdex-letsgo", "<folder>", "your Let's Go dump for battle models, Mega rules and battle text" },
            { "--natdex-za", "<folder>", "your Legends Z-A dump for National Dex and Mega models and effects" },
            { "--mega-lumi", "<folder>", "alias for --natdex-lumi" },
            { "--mega-letsgo", "<folder>", "alias for --natdex-letsgo" },
            { "--mega-ultrasun", "<path>", "alias for --natdex-usum" },
            { "--mega-za", "<folder>", "alias for --natdex-za" },
            { "--mod-for", "<game>", "the game an imported mod without code belongs to: vanilla (default) or a game mod's id" },
            { "--game", "<id>", "start this game without the start menu: vanilla, or an installed game mod (e.g. luminescent)" },
            { "--last-game", "", "start the game started last from the start menu, mods included, without the menu; --game counts only when there is none that can start" },
            { "--start-menu", "", "show the start menu, also with --game or start_menu=0" },
            { "--relaunched", "", "(set by the start menu when it starts the player again)" },
            { "--softreset", "", "(set by a soft reset: the game goes straight into its save, no opening - Options, Game page, Soft reset)" },
            { "--firstrun-dump", "<folder>", "the first start's conversion from <folder> right away, with its window (tests; Android: in args.txt)" },
            { "--help", "", "print this list and quit" },
        };

        static Dictionary<string, List<string>> parsed;

        // Android: args.txt's LUSTRE_* switches (and legacy UDPR_* names) are environment variables before anything reads them
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ReadEarly() { if (UnityEngine.Application.platform == UnityEngine.RuntimePlatform.Android) Parse(); }

        static void Parse()
        {
            if (parsed != null)
                return;
            parsed = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var args = new List<string>(Environment.GetCommandLineArgs());
            // Android: no command line to speak of - arguments one per line in persistentDataPath/args.txt (tests: adb push)
            if (UnityEngine.Application.platform == UnityEngine.RuntimePlatform.Android)
            {
                try
                {
                    string file = System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "args.txt");
                    // a real phone: adb's shell can't put a file the app may read there (SELinux) - a debuggable build reads the
                    // app's internal folder first, where `adb shell run-as <id>` writes files the app owns
                    string inner = "/data/data/" + UnityEngine.Application.identifier + "/files/args.txt";
                    if (System.IO.File.Exists(inner)) { file = inner; UnityEngine.Debug.Log("[PcArgs] args from " + inner); }
                    if (System.IO.File.Exists(file))
                        foreach (var l in System.IO.File.ReadAllLines(file))
                        {
                            string t = l.Trim();
                            int eq = t.IndexOf('=');
                            if ((t.StartsWith("LUSTRE_", StringComparison.Ordinal) || t.StartsWith("UDPR_", StringComparison.Ordinal)) && eq > 0)
                            {
                                Environment.SetEnvironmentVariable(t.Substring(0, eq), t.Substring(eq + 1));
                                UnityEngine.Debug.Log("[PcArgs] args.txt: " + t);
                            }
                            else if (t.Length > 0) args.Add(t);
                        }
                }
                catch (Exception x) { UnityEngine.Debug.Log("[PcArgs] args.txt not read: " + x.GetType().Name + ": " + x.Message); }
                again ??= Again();
                args.AddRange(again);
                // (a real phone: a file adb's shell put in the app's folder can be unreadable to the app - SELinux labels; the
                // switches then come with the launch: adb shell am start -n org.udpr.dpr/com.unity3d.player.UnityPlayerActivity
                // -e unity "LUSTRE_PREPARE_GC=default LUSTRE_PREPARE_GC_PEAKS=1" - Unity hands the "unity" extra over as the command line)
                foreach (var a0 in args.ToArray())
                {
                    int eq = a0.IndexOf('=');
                    if ((a0.StartsWith("LUSTRE_", StringComparison.Ordinal) || a0.StartsWith("UDPR_", StringComparison.Ordinal)) && eq > 0)
                    {
                        Environment.SetEnvironmentVariable(a0.Substring(0, eq), a0.Substring(eq + 1));
                        UnityEngine.Debug.Log("[PcArgs] command line: " + a0);
                    }
                }
            }
            Raw = args.ToArray();
            for (int i = 1; i < args.Count; i++)
            {
                string a = args[i];
                if (!a.StartsWith("-"))
                    continue;
                string name = "--" + a.TrimStart('-'), value = null;
                int eq = name.IndexOf('=');
                if (eq > 0)
                {
                    value = name.Substring(eq + 1);
                    name = name.Substring(0, eq);
                }
                if (!Known(name, out bool takesValue))
                    continue;
                if (takesValue && value == null && i + 1 < args.Count)
                    value = args[++i];
                if (!parsed.TryGetValue(name, out var list))
                    parsed[name] = list = new List<string>();
                list.Add(value ?? "");
            }
        }

        // Android: what the run before this one gave its restart (PcAndroid.StartAnew), for this run only
        static string[] again;
        internal static string AgainFile => System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "again.txt");

        static string[] Again()
        {
            try
            {
                if (!System.IO.File.Exists(AgainFile))
                    return new string[0];
                bool now = Math.Abs((DateTime.UtcNow - System.IO.File.GetLastWriteTimeUtc(AgainFile)).TotalSeconds) < 60;
                var lines = System.IO.File.ReadAllLines(AgainFile);
                System.IO.File.Delete(AgainFile);
                if (!now)
                    return new string[0];                       // (that restart never came: a start by hand is an ordinary one)
                UnityEngine.Debug.Log("[PcArgs] started again with " + string.Join(" ", lines));
                return lines;
            }
            catch (Exception x)
            {
                UnityEngine.Debug.Log("[PcArgs] again.txt not read: " + x.GetType().Name + ": " + x.Message);
                return new string[0];
            }
        }

        static bool Known(string name, out bool takesValue)
        {
            for (int i = 0; i < Flags.GetLength(0); i++)
                if (string.Equals(Flags[i, 0], name, StringComparison.OrdinalIgnoreCase))
                {
                    takesValue = Flags[i, 1].Length > 0;
                    return true;
                }
            takesValue = false;
            return false;
        }

        public static bool Has(string name) { Parse(); return parsed.ContainsKey(name); }

        /// <summary>Every argument as given: the command line, on Android with args.txt's lines (PcInput's -pcinput reads it).</summary>
        public static string[] AllArgs { get { Parse(); return Raw; } }
        static string[] Raw = new string[0];

        public static string Get(string name)
        {
            Parse();
            return parsed.TryGetValue(name, out var list) && list.Count > 0 ? list[list.Count - 1] : null;
        }

        public static IList<string> All(string name)
        {
            Parse();
            return parsed.TryGetValue(name, out var list) ? (IList<string>)list : new string[0];
        }

        public static int Int(string name, int fallback)
        {
            return int.TryParse(Get(name), out int v) ? v : fallback;
        }

        public static string Help()
        {
            var sb = new System.Text.StringBuilder("Lustre command line:\n");
            for (int i = 0; i < Flags.GetLength(0); i++)
                sb.Append("  ").Append((Flags[i, 0] + " " + Flags[i, 1]).PadRight(26)).Append(Flags[i, 2]).Append('\n');
            sb.Append("  (Unity's own flags work too, e.g. -logFile <file>, -screen-fullscreen 0)\n");
            return sb.ToString();
        }

        // --help: the list, then the process ends at once - before the game starts anything (no file opened or written yet).
        // Quitting through Unity this early fails: Application.Quit ends with exit code 1 here and crashes once the game's
        // start-up is under way; Environment.Exit deadlocks the player.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void HelpAndQuit()
        {
            parsed = null;          // a new run (the editor keeps statics between Play sessions)
            if (Application.isEditor || !Has("--help"))
                return;
            ToTerminal(Help());
#if UNITY_STANDALONE_WIN
            LauncherCleanUp();
            TerminateProcess(GetCurrentProcess(), 0);
#elif UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX
            _exit(0);
#else
            Application.Quit(0);
#endif
        }

        // Unity sends Console output to its log, not to the terminal the game was started from: write to the process's own
        // standard output (Linux / macOS), or the console of the program that started it (Windows; untested here)
#if UNITY_STANDALONE_WIN
        [System.Runtime.InteropServices.DllImport("kernel32")] static extern bool AttachConsole(int pid);
        [System.Runtime.InteropServices.DllImport("kernel32")] static extern IntPtr GetStdHandle(int which);
        [System.Runtime.InteropServices.DllImport("kernel32")] static extern bool WriteFile(IntPtr h, byte[] b, int n, out int written, IntPtr overlapped);
        [System.Runtime.InteropServices.DllImport("kernel32")] static extern IntPtr GetCurrentProcess();
        [System.Runtime.InteropServices.DllImport("kernel32")] static extern bool TerminateProcess(IntPtr process, uint code);
        [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr GetModuleHandleW(string name);
        [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Ansi, ExactSpelling = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);
        [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.Cdecl)]
        delegate void AfterRun();

        /// <summary>What our Lustre.exe (native/windows_launcher) does after the player ends - the engine prefs taken back into
        /// the user folder, their registry keys and Unity's empty profile folder removed - done here because ending the process at
        /// once ends the launcher too: its exported LustreLauncherAfterRun (it runs once). Unity's own executable has none, so a
        /// player started otherwise touches nothing.</summary>
        static void LauncherCleanUp()
        {
            try
            {
                IntPtr f = GetProcAddress(GetModuleHandleW(null), "LustreLauncherAfterRun");
                if (f != IntPtr.Zero)
                    System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer<AfterRun>(f)();
            }
            catch (Exception) { }
        }
#elif UNITY_STANDALONE_LINUX
        [System.Runtime.InteropServices.DllImport("libc.so.6")] static extern IntPtr write(int fd, byte[] b, IntPtr n);
        [System.Runtime.InteropServices.DllImport("libc.so.6")] static extern void _exit(int code);
#elif UNITY_STANDALONE_OSX
        [System.Runtime.InteropServices.DllImport("libSystem.dylib")] static extern IntPtr write(int fd, byte[] b, IntPtr n);
        [System.Runtime.InteropServices.DllImport("libSystem.dylib")] static extern void _exit(int code);
#elif UNITY_ANDROID && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("c")] static extern void _exit(int code);
#elif UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void _exit(int code);
#endif
        /// <summary>Ends the process at once with `code` (the way --help ends it; see HelpAndQuit).</summary>
        internal static void Exit(int code)
        {
#if UNITY_STANDALONE_WIN
            LauncherCleanUp();
            TerminateProcess(GetCurrentProcess(), (uint)code);
#elif UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || ((UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR)
            _exit(code);
#else
            Application.Quit(code);
#endif
        }

        internal static string ToTerminal(string text)
        {
            var b = System.Text.Encoding.UTF8.GetBytes(text);
#if UNITY_STANDALONE_WIN
            try
            {
                // a file or a launcher's pipe it was started with: Lustre.exe keeps it under another handle (Unity puts its log in its place)
                if (long.TryParse(PcEnvironment.Get("STDOUT"), out long kept) && kept > 0 && WriteFile((IntPtr)kept, b, b.Length, out _, IntPtr.Zero))
                    return "standard output";
                AttachConsole(-1);   // ATTACH_PARENT_PROCESS
                return WriteFile(GetStdHandle(-11), b, b.Length, out _, IntPtr.Zero) ? "the parent console" : "no console";
            }
            catch (Exception e) { return "no console (" + e.Message + ")"; }
#elif UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX
            // Unity's player has redirected standard output to its log by now. For the runs that only tell something Lustre.sh keeps the
            // one it was started with (a terminal, a launcher's pipe) under another number; without it: the terminal the game was started from
            if (int.TryParse(PcEnvironment.Get("STDOUT"), out int kept) && kept > 2)
                try { if ((long)write(kept, b, (IntPtr)b.Length) == b.Length) return "standard output"; }
                catch (Exception) { }
#if UNITY_STANDALONE_OSX
            // (a Mac: in batch mode Unity leaves standard output where it was, and its log goes there too)
            if (Application.isBatchMode)
                try { if ((long)write(1, b, (IntPtr)b.Length) == b.Length) return "standard output"; }
                catch (Exception) { }
#endif
            try
            {
                using (var tty = new System.IO.FileStream("/dev/tty", System.IO.FileMode.Open, System.IO.FileAccess.Write))
                    tty.Write(b, 0, b.Length);
                return "/dev/tty";
            }
            catch (Exception)
            {
                try { return (long)write(1, b, (IntPtr)b.Length) > 0 ? "standard output" : "no terminal"; }
                catch (Exception e) { return "no terminal (" + e.Message + ")"; }
            }
#else
            return "the log only";
#endif
        }
    }
}
#endif
