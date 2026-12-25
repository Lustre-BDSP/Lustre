#if !SWITCH
// PC platform layer: the system's own file picker, to choose a mod's archive (PcStartMenu's Add a mod) or a save file (a game's
// Import save, PcSaveFiles).
//
//   Windows - the standard Open dialog (comdlg32 GetOpenFileNameW) on a thread of its own, owned by the game's window.
//   macOS   - the Finder's chooser (osascript: choose file).
//   Linux   - the desktop's picker: kdialog on KDE (SteamOS's desktop), else zenity (GNOME), yad or qarma, whichever is
//             installed. (A Flatpak / portal-only system without them gets "no file picker": the menu then explains where to put
//             mods instead.)
// The picker runs beside the game, which keeps drawing; Request.Done turns true when it closes (Path null: cancelled). There is one at a
// time: asked again while it is open (or still opening), the same request goes on; Request.Cancel closes it.
// Tests: LUSTRE_PICK_FILE=<path> answers at once without a picker.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;

namespace PcPlatform
{
    public static class PcFilePicker
    {
        public sealed class Request
        {
            public volatile bool Done;
            public string Path;         // the file chosen; null: cancelled or no picker
            public string Problem;      // why there is no answer (no picker on this system)
            public string Tool;         // the picker used
            internal string Kind;
            internal int Process;       // the picker program while it runs (Linux, macOS)
            internal bool Cancelled;

            /// <summary>The answer is not wanted any more: the picker closes. (Windows' dialog stays until the player closes it, and is the one
            /// the next Pick of that kind goes on with.)</summary>
            public void Cancel()
            {
#if (UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX) && !UNITY_EDITOR
                lock (this)
                {
                    Cancelled = true;
                    if (Process > 0) kill(Process, 15);
                }
                if (open == this) open = null;
#endif
            }
        }

        static Request open;            // the picker on the screen (main thread)

        static readonly string[] Patterns = { "zip", "7z", "rar", "tar", "gz", "tgz", "xz", "txz", "bz2", "tbz2", "zst", "lz" };

        /// <summary>Opens the system's picker for a mod archive (call on the main thread); poll the request's Done.</summary>
        public static Request PickArchive(string title) => Pick(title, "Mod archives", Patterns);

        /// <summary>Opens the system's picker for a save file (SaveData.bin).</summary>
        public static Request PickSave(string title) => Pick(title, "Save files", new[] { "bin" });

        /// <summary>Opens the system's picker for a prepared game file.</summary>
        public static Request PickData(string title) => Pick(title, "Lustre files", new[] { PcConvert.PackFile.Extension.TrimStart('.') });

        static Request Pick(string title, string kind, string[] patterns)
        {
            if (open != null && !open.Done)
            {
                if (open.Kind == kind) return open;
                open.Cancel();
                if (open != null) return new Request { Done = true };         // (Windows: the other dialog is still there, nothing is chosen)
            }
            var req = new Request { Kind = kind };
            string test = PcEnvironment.Get("PICK_FILE");
            if (!string.IsNullOrEmpty(test))
            {
                req.Path = test == "-" ? null : test;
                req.Tool = "LUSTRE_PICK_FILE";
                req.Done = true;
                return req;
            }
            string start = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string dl = System.IO.Path.Combine(start, "Downloads");
            if (Directory.Exists(dl)) start = dl;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            IntPtr owner = GetActiveWindow();
            var t = new Thread(() => Windows(req, title, start, owner, kind, patterns)) { IsBackground = true, Name = "Lustre file picker" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
#elif (UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX) && !UNITY_EDITOR
            string[] argv = Command(title, start, kind, patterns, out string tool);
            if (argv == null)
            {
                req.Problem = "No file picker found on this system (kdialog, zenity, yad or qarma).";
                req.Done = true;
                return req;
            }
            req.Tool = tool;
            new Thread(() => Spawn(req, argv)) { IsBackground = true, Name = "Lustre file picker" }.Start();
#else
            req.Problem = "No file picker on this platform yet.";
            req.Done = true;
#endif
            open = req;
            UnityEngine.Debug.Log("[PcFilePicker] " + (req.Tool ?? "-") + (req.Problem != null ? ": " + req.Problem : ": open"));
            return req;
        }

        // ------------------------------------------------------------------ Linux / macOS: a picker program, its answer on stdout

#if (UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX) && !UNITY_EDITOR
        static string Which(string name)
        {
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin").Split(':'))
            {
                if (d.Length == 0) continue;
                string p = System.IO.Path.Combine(d, name);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        static string[] Command(string title, string start, string kind, string[] patterns, out string tool)
        {
            tool = null;
            if (Application.platform == RuntimePlatform.OSXPlayer)
            {
                tool = "osascript";
                return new[] { "/usr/bin/osascript", "-e", "POSIX path of (choose file with prompt \"" + title.Replace("\\", "/").Replace("\"", "'") + "\")" };
            }
            string globs = string.Join(" ", Array.ConvertAll(patterns, p => "*." + p));
            bool kde = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").IndexOf("KDE", StringComparison.OrdinalIgnoreCase) >= 0;
            var order = kde ? new[] { "kdialog", "zenity", "yad", "qarma" } : new[] { "zenity", "kdialog", "yad", "qarma" };
            foreach (var name in order)
            {
                string exe = Which(name);
                if (exe == null) continue;
                tool = name;
                switch (name)
                {
                    case "kdialog":
                        return new[] { exe, "--title", title, "--getopenfilename", start, globs + "|" + kind };
                    case "yad":
                        return new[] { exe, "--file", "--title=" + title, "--filename=" + start + "/", "--file-filter=" + kind + " | " + globs, "--file-filter=All files | *" };
                    default:    // zenity, qarma
                        return new[] { exe, "--file-selection", "--title=" + title, "--filename=" + start + "/", "--file-filter=" + kind + " | " + globs, "--file-filter=All files | *" };
                }
            }
            return null;
        }

#if UNITY_STANDALONE_LINUX
        const string Libc = "libc.so.6";
#else
        const string Libc = "libSystem.dylib";
#endif
        [DllImport(Libc, SetLastError = true)] static extern int pipe(int[] fds);
        [DllImport(Libc)] static extern int posix_spawn_file_actions_init(IntPtr fa);
        [DllImport(Libc)] static extern int posix_spawn_file_actions_adddup2(IntPtr fa, int fd, int newfd);
        [DllImport(Libc)] static extern int posix_spawn_file_actions_addclose(IntPtr fa, int fd);
        [DllImport(Libc)] static extern int posix_spawn_file_actions_destroy(IntPtr fa);
        [DllImport(Libc)] static extern int posix_spawnp(out int pid, string file, IntPtr fa, IntPtr attr, IntPtr[] argv, IntPtr[] envp);
        [DllImport(Libc)] static extern IntPtr read(int fd, byte[] buf, IntPtr count);
        [DllImport(Libc)] static extern int close(int fd);
        [DllImport(Libc)] static extern int waitpid(int pid, out int status, int options);
        [DllImport(Libc)] static extern int kill(int pid, int signal);

        static IntPtr Utf8(string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            var p = Marshal.AllocHGlobal(b.Length + 1);
            Marshal.Copy(b, 0, p, b.Length);
            Marshal.WriteByte(p, b.Length, 0);
            return p;
        }

        static void Spawn(Request req, string[] args)
        {
            var allocated = new List<IntPtr>();
            IntPtr fa = Marshal.AllocHGlobal(512);
            try
            {
                for (int i = 0; i < 512; i++) Marshal.WriteByte(fa, i, 0);
                var fds = new int[2];
                if (pipe(fds) != 0) throw new IOException("pipe failed");
                posix_spawn_file_actions_init(fa);
                posix_spawn_file_actions_adddup2(fa, fds[1], 1);           // its standard output into the pipe
                posix_spawn_file_actions_addclose(fa, fds[0]);
                posix_spawn_file_actions_addclose(fa, fds[1]);
                var argv = new IntPtr[args.Length + 1];
                for (int i = 0; i < args.Length; i++) { argv[i] = Utf8(args[i]); allocated.Add(argv[i]); }
                var env = new List<IntPtr>();
                foreach (System.Collections.DictionaryEntry kv in Environment.GetEnvironmentVariables())
                {
                    var p = Utf8(kv.Key + "=" + kv.Value);
                    env.Add(p);
                    allocated.Add(p);
                }
                env.Add(IntPtr.Zero);
                int rc = posix_spawnp(out int pid, args[0], fa, IntPtr.Zero, argv, env.ToArray());
                close(fds[1]);
                if (rc != 0)
                {
                    close(fds[0]);
                    req.Problem = req.Tool + " could not be started (error " + rc + ")";
                    return;
                }
                lock (req)
                {
                    req.Process = pid;
                    if (req.Cancelled) kill(pid, 15);
                }
                var output = new MemoryStream();
                var buf = new byte[4096];
                while (true)
                {
                    long n = (long)read(fds[0], buf, (IntPtr)buf.Length);
                    if (n <= 0) break;
                    output.Write(buf, 0, (int)n);
                }
                close(fds[0]);
                lock (req) req.Process = 0;                                // (its number may be another program's once it was waited for)
                waitpid(pid, out _, 0);                                    // (may fail if the runtime reaps children: the output decides)
                string path = Encoding.UTF8.GetString(output.ToArray()).Trim('\n', '\r', ' ');
                if (path.Length > 0 && File.Exists(path)) req.Path = path;
            }
            catch (Exception e)
            {
                req.Problem = "The file picker failed: " + e.Message;
            }
            finally
            {
                posix_spawn_file_actions_destroy(fa);
                Marshal.FreeHGlobal(fa);
                foreach (var p in allocated) Marshal.FreeHGlobal(p);
                req.Done = true;
                UnityEngine.Debug.Log("[PcFilePicker] " + req.Tool + ": " + (req.Path ?? "nothing chosen") + (req.Problem != null ? " (" + req.Problem + ")" : ""));
            }
        }
#endif

        // ------------------------------------------------------------------ Windows: the standard Open dialog

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OpenFileName
        {
            public int lStructSize;
            public IntPtr hwndOwner, hInstance;
            public string lpstrFilter;
            public IntPtr lpstrCustomFilter;
            public int nMaxCustFilter, nFilterIndex;
            public IntPtr lpstrFile;
            public int nMaxFile;
            public IntPtr lpstrFileTitle;
            public int nMaxFileTitle;
            public string lpstrInitialDir, lpstrTitle;
            public int Flags;
            public short nFileOffset, nFileExtension;
            public string lpstrDefExt;
            public IntPtr lCustData, lpfnHook;
            public string lpTemplateName;
            public IntPtr pvReserved;
            public int dwReserved, FlagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetOpenFileNameW(ref OpenFileName ofn);
        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, int coInit);

        static void Windows(Request req, string title, string start, IntPtr owner, string kind, string[] patterns)
        {
            req.Tool = "comdlg32";
            const int Max = 4096;
            IntPtr file = Marshal.AllocHGlobal(Max * 2);
            try
            {
                CoInitializeEx(IntPtr.Zero, 2);
                for (int i = 0; i < Max * 2; i++) Marshal.WriteByte(file, i, 0);
                string globs = string.Join(";", Array.ConvertAll(patterns, p => "*." + p));
                var ofn = new OpenFileName
                {
                    lStructSize = Marshal.SizeOf(typeof(OpenFileName)), hwndOwner = owner,
                    lpstrFilter = kind + " (" + globs + ")\0" + globs + "\0All files\0*.*\0\0",
                    nFilterIndex = 1, lpstrFile = file, nMaxFile = Max, lpstrInitialDir = start, lpstrTitle = title,
                    Flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008 | 0x00000004,   // explorer, file + path must exist, no chdir, no read-only box
                };
                if (GetOpenFileNameW(ref ofn)) req.Path = Marshal.PtrToStringUni(file);
            }
            catch (Exception e) { req.Problem = "The file picker failed: " + e.Message; }
            finally
            {
                Marshal.FreeHGlobal(file);
                req.Done = true;
            }
        }
#endif
    }
}
#endif
