#if !SWITCH
// PC platform layer: process-level nn::oe services for the game natives (RestartUtility, SwitchNativeUtils).
using UnityEngine;

namespace PcPlatform
{
    public static class PcProgram
    {
        // nn::oe::SetExpectedVolumeBalance / GetExpectedVolumeBalance: the console mixes the application against system sounds; the
        // PC has no system mix, the pair is only kept for the getter.
        static float applicationVolume = 1.0f;
        static float sdkVolume = 1.0f;

        public static void SetExpectedVolumeBalance(float application, float sdk)
        {
            applicationVolume = application;
            sdkVolume = sdk;
        }

        public static void GetExpectedVolumeBalance(out float application, out float sdk)
        {
            application = applicationVolume;
            sdk = sdkVolume;
        }

        // nn::oe::RestartProgram (after nn::account::PushOpenUsers): the console relaunches the title. In the editor the program
        // ends: Play mode stops. A Windows player starts itself again with its own command line (PcProcessLaunch - CreateProcessW,
        // because IL2CPP 2019.4 does not implement Process.Start), then quits.
        public static void Restart()
        {
#if UNITY_EDITOR
            PcConfig.Log("RestartProgram requested - ending the program (Play mode stops; no relaunch in the editor)");
            UnityEditor.EditorApplication.isPlaying = false;
#elif UNITY_STANDALONE_WIN
            int error;
            int pid = PcProcessLaunch.Relaunch(out error);
            if (pid != 0)
                PcConfig.Log("RestartProgram requested - relaunched the player as process " + pid + ", quitting this one");
            else
                UnityEngine.Debug.LogWarning("[PcPlatform] RestartProgram: relaunch failed (Win32 error " + error + "), the player only quits");
            Application.Quit();
#else
            PcConfig.Log("RestartProgram requested - quitting (no relaunch on this platform)");
            Application.Quit();
#endif
        }

        // ---- starting the player again with other flags (PcStartMenu: another game, other mods)
        // Linux / macOS: execv - the same process (same PID: Steam, Lutris and gamescope keep following it) becomes a fresh player;
        // every open file is marked close-on-exec first so nothing of this run (window, GPU, sound) stays open in the new one.
        // Windows: a new process (PcProcessLaunch), then this one quits. The editor: Play mode stops.
#if UNITY_STANDALONE_LINUX
        const string Libc = "libc.so.6";
#else
        const string Libc = "libSystem.dylib";
#endif
#if UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX
        [System.Runtime.InteropServices.DllImport(Libc, SetLastError = true)] static extern int execv(string path, System.IntPtr[] argv);
#endif
        // Close-on-exec. macOS: fcntl takes its third argument as a variadic one, which Apple silicon passes on the stack and a DllImport does not:
        // the flag then was whatever lay there, and the new player kept this one's files and locks open. ioctl's FIOCLEX needs no argument.
#if UNITY_STANDALONE_OSX
        [System.Runtime.InteropServices.DllImport(Libc)] static extern int ioctl(int fd, System.UIntPtr request);
        static void CloseOnExec(int fd) => ioctl(fd, (System.UIntPtr)0x20006601u /* FIOCLEX */);
#elif UNITY_STANDALONE_LINUX
        [System.Runtime.InteropServices.DllImport(Libc)] static extern int fcntl(int fd, int cmd, int arg);
        static void CloseOnExec(int fd) => fcntl(fd, 2 /* F_SETFD */, 1 /* FD_CLOEXEC */);
#endif

        /// <summary>The player's command line without its program name, minus the given flags (each with its value when it takes
        /// one), plus `add`. -logFile &lt;f&gt; becomes &lt;f&gt; with ".relaunch" before its extension (the first run's log stays);
        /// -logFile - (the terminal) stays.</summary>
        public static System.Collections.Generic.List<string> ArgsFor(string[] drop, string[] dropWithValue, params string[] add)
        {
            var src = System.Environment.GetCommandLineArgs();
            var l = new System.Collections.Generic.List<string>();
            for (int i = 1; i < src.Length; i++)
            {
                string a = src[i], name = a.Split('=')[0];
                if (System.Array.IndexOf(drop, name) >= 0) continue;
                if (System.Array.IndexOf(dropWithValue, name) >= 0) { if (!a.Contains("=")) i++; continue; }
                l.Add(a);
                if (a == "-logFile" && i + 1 < src.Length)
                {
                    string f = src[++i];
                    if (f != "-" && !f.Contains(".relaunch")) f = System.IO.Path.ChangeExtension(f, null) + ".relaunch" + System.IO.Path.GetExtension(f);
                    l.Add(f);
                }
            }
            l.AddRange(add);
            return l;
        }

        /// <summary>Starts the player again with `args` (no program name); program: another one in its place (Linux, macOS). Returns only when that failed.</summary>
        public static void Relaunch(System.Collections.Generic.IList<string> args, string program = null)
        {
            PcConfig.Log("relaunching the player: " + string.Join(" ", args));
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#elif UNITY_STANDALONE_WIN
            var sb = new System.Text.StringBuilder();
            sb.Append('"').Append(System.Environment.GetCommandLineArgs()[0]).Append('"');
            foreach (var a in args) AppendQuoted(sb.Append(' '), a);
            PcPhoneLog.StartsAnew();
            int pid = PcProcessLaunch.Launch(sb.ToString(), System.IO.Directory.GetCurrentDirectory(), out int error);
            if (pid == 0) { PcPhoneLog.StartsAnew(false); UnityEngine.Debug.LogWarning("[PcPlatform] relaunch failed (Win32 error " + error + ")"); return; }
            Application.Quit();
#elif UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX
            string exe = program ?? (Application.platform == RuntimePlatform.LinuxPlayer ? "/proc/self/exe"
                : System.Environment.ProcessPath ?? System.Environment.GetCommandLineArgs()[0]);    // (macOS: the program inside the .app)
#if UNITY_STANDALONE_OSX
            PcMacLog.EndLog();
#endif
            PcPhoneLog.StartsAnew();
            foreach (int fd in OpenDescriptors())
                CloseOnExec(fd);
            var argv = new System.IntPtr[args.Count + 2];                  // (zeroed: the last stays the terminator)
            int errno = 0;
            try
            {
                argv[0] = Utf8(program ?? System.Environment.GetCommandLineArgs()[0]);
                for (int i = 0; i < args.Count; i++) argv[i + 1] = Utf8(args[i]);
                execv(exe, argv);
                errno = System.Runtime.InteropServices.Marshal.GetLastWin32Error();    // (execv returned: it failed)
            }
            finally
            {
                foreach (var p in argv) if (p != System.IntPtr.Zero) System.Runtime.InteropServices.Marshal.FreeHGlobal(p);
            }
            PcPhoneLog.StartsAnew(false);
            UnityEngine.Debug.LogWarning("[PcPlatform] relaunch failed (errno " + errno + ")");
#elif UNITY_ANDROID
            PcAndroid.StartAnew(args);
            System.Threading.Thread.Sleep(8000);                           // (the other process ends this one long before that)
            PcPhoneLog.StartsAnew(false);
            UnityEngine.Debug.LogWarning("[PcPlatform] relaunch failed: Android did not open the app again");
#else
            UnityEngine.Debug.LogWarning("[PcPlatform] relaunch: not on this platform");
#endif
        }

        /// <summary>a as one argument of a Windows command line (CommandLineToArgvW / the C runtime's rules): quoted, a quote
        /// escaped with the backslashes before it doubled, the backslashes before the closing quote doubled (a folder given with
        /// a trailing backslash would otherwise swallow the quote and run into the next argument).</summary>
        static System.Text.StringBuilder AppendQuoted(System.Text.StringBuilder sb, string a)
        {
            sb.Append('"');
            int slashes = 0;
            foreach (char c in a)
            {
                if (c == '\\') { slashes++; continue; }
                sb.Append('\\', c == '"' ? slashes * 2 + 1 : slashes);
                slashes = 0;
                sb.Append(c);
            }
            return sb.Append('\\', slashes * 2).Append('"');
        }

#if UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX
        /// <summary>This process's open descriptors above stderr (/proc/self/fd, /dev/fd on macOS); 3..4095 when they cannot be listed.</summary>
        static System.Collections.Generic.List<int> OpenDescriptors()
        {
            var fds = new System.Collections.Generic.List<int>();
            try
            {
                string dir = System.IO.Directory.Exists("/proc/self/fd") ? "/proc/self/fd" : "/dev/fd";
                foreach (var e in System.IO.Directory.GetFileSystemEntries(dir))
                    if (int.TryParse(System.IO.Path.GetFileName(e), out int fd) && fd > 2) fds.Add(fd);
            }
            catch (System.Exception) { fds.Clear(); }
            if (fds.Count == 0) for (int fd = 3; fd < 4096; fd++) fds.Add(fd);
            return fds;
        }

        static System.IntPtr Utf8(string s)
        {
            var b = System.Text.Encoding.UTF8.GetBytes(s);
            var p = System.Runtime.InteropServices.Marshal.AllocHGlobal(b.Length + 1);
            System.Runtime.InteropServices.Marshal.Copy(b, 0, p, b.Length);
            System.Runtime.InteropServices.Marshal.WriteByte(p, b.Length, 0);
            return p;
        }
#endif
    }
}
#endif
