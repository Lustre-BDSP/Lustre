#if !SWITCH
// PC platform layer, phones: the player's own copy of the game, chosen with the phone's folder or file chooser for "Convert here" (PcFirstRun). It is read where it lies, so
// it takes no room a second time, and the choice is remembered: a conversion that was ended goes on without asking again.
//   Android - native/android_app, LustreCopy: files have no path there, only descriptors. They are mounted (PcConvert.MountedCopy) and read through those.
//   iOS     - native/ios_app, LustreChooser: ordinary paths; the right to them over a restart is a bookmark.
// Tests: LUSTRE_PICK_FOLDER / LUSTRE_PICK_FILE answer without a chooser; with LUSTRE_PICK_MOUNTED=1 the files are read through descriptors as on Android.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using PcConvert;
using UnityEngine;

namespace PcPlatform
{
    public sealed class PcChosenCopy
    {
        const string Key = "chosen_copy";           // settings.ini

        /// <summary>What to convert: a folder or a .nup file; null: nothing is chosen, or what was is no copy of the game (Problem).</summary>
        public string Path { get; private set; }
        public string Name { get; private set; }
        public long Bytes { get; private set; }
        public string Problem { get; private set; }
        /// <summary>The chooser is open, or what was chosen is looked at.</summary>
        public bool Busy { get; private set; }

        /// <summary>This phone has such choosers.</summary>
        public static bool Possible => PcFilePicker.ForGames;

        PcFilePicker.Request request;
        MountedCopy mounted;
        bool before;                                // (it is the choice of an earlier run)

        /// <summary>The choice of an earlier run, if there is one and it is still there.</summary>
        public void Again()
        {
            string kept = PcSettingsIni.Get(Key);
            if (Busy || Path != null || string.IsNullOrEmpty(kept)) return;
            before = true;
            Start(kept, false);
        }

        /// <summary>Opens the chooser. Main thread, as everything here; Update until Busy is over.</summary>
        public void Choose(bool file)
        {
            if (Busy) return;
            before = false;
            Problem = null;
            Start(null, file);
        }

        void Took(string path, string name, long bytes, string keep)
        {
            Path = path; Name = name; Bytes = bytes;
            UnityEngine.Debug.Log("[PcChosenCopy] " + name + ", " + (bytes >> 20) + " MB" + (before ? " (chosen before)" : ""));
            // (also the choice of an earlier run, when what is kept of it was renewed: iOS)
            if (PcSettingsIni.Get(Key) != keep) PcSettingsIni.Set("# your copy of the game, as you chose it last", Key + "=" + keep);
        }

        void Refused(string why)
        {
            Path = null;
            Problem = before ? "The copy of the game you chose before cannot be read any more. Please choose it again." : why;
            UnityEngine.Debug.Log("[PcChosenCopy] " + (before ? "the choice of before: " : "") + why);
            PcSettingsIni.Remove(Key);
        }

        // what Android and the tests' descriptors give: a list of files, no folder
        void Mount(string name, List<(string path, string id, long size)> files, Func<string, int> open, string keep)
        {
            var copy = new Descriptors("/chosen copy/" + name, files, open);
            string package = files.Count == 1 && files[0].path.EndsWith(NupFile.Extension, StringComparison.OrdinalIgnoreCase) ? files[0].path : null;
            mounted?.Dispose();
            mounted = copy;
            copy.Mount();
            string path = package == null ? copy.Root : copy.Root + "/" + package;
            if (PcPrepare.Accepts(path, out string problem)) { Took(path, package ?? name, copy.Size, keep); return; }
            copy.Dispose();
            mounted = null;
            Refused(problem);
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaClass java;

        void Start(string kept, bool file)
        {
            java ??= new AndroidJavaClass("org.lustre.app.LustreCopy");
            using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
            if (kept != null) java.CallStatic("again", activity, kept);
            else java.CallStatic<bool>("open", activity, file);
            Busy = true;
        }

        public void Update()
        {
            if (!Busy || java.GetStatic<bool>("busy")) return;
            Busy = false;
            string wrong = java.GetStatic<string>("problem"), chosen = java.GetStatic<string>("chosen");
            if (wrong != null) { Refused("What you chose cannot be read: " + wrong); return; }
            if (chosen == null) return;                                             // (the chooser was closed: what was chosen before stays)
            var files = new List<(string, string, long)>();
            foreach (string line in java.GetStatic<string>("files").Split('\n'))
            {
                var f = line.Split(new[] { '\t' }, 3);
                if (f.Length == 3) files.Add((f[2], f[1], long.Parse(f[0], System.Globalization.CultureInfo.InvariantCulture)));
            }
            int main = Thread.CurrentThread.ManagedThreadId;
            Mount(java.GetStatic<string>("name"), files, id =>
            {
                // (a thread of ours is made known to Java for the call, and must not end while it is)
                bool own = Thread.CurrentThread.ManagedThreadId != main;
                if (own) AndroidJNI.AttachCurrentThread();
                try { return java.CallStatic<int>("descriptor", id); }
                catch (AndroidJavaException e) { throw new IOException("Your copy of the game cannot be read any more: " + e.Message); }
                finally { if (own) AndroidJNI.DetachCurrentThread(); }
            }, chosen);
        }
#else
        // What was chosen is looked at beside the page: a network drive or a service like iCloud can take long to answer, and iOS ends an app whose page stands still.
        sealed class Look { public string Path, Keep, Problem, Unread; public long Bytes; public volatile bool Done; }
        Look look;

        void Start(string kept, bool file)
        {
            Busy = true;
            if (kept != null) { LookAt(null, kept); return; }
            request = file ? PcFilePicker.PickPackage() : PcFilePicker.PickGameFolder(new string[0], 0);
        }

        public void Update()
        {
            if (!Busy) return;
            if (look != null) { if (look.Done) Looked(); return; }
            if (!request.Done) return;
            Busy = false;
            if (request.Problem != null) { Refused(request.Problem); return; }
            if (string.IsNullOrEmpty(request.Path)) return;
            string keep = request.Path;
#if UNITY_IOS && !UNITY_EDITOR
            keep = lustre_choose_keep() ?? "";
#endif
            LookAt(request.Path, keep);
        }

        // path: null when only what was kept of it is known
        void LookAt(string path, string keep)
        {
            Busy = true;
            var l = look = new Look { Path = path, Keep = keep };
            new Thread(() =>
            {
                try
                {
                    l.Path ??= Found(l);
                    if (l.Unread == null && (l.Path == null || !Directory.Exists(l.Path) && !File.Exists(l.Path))) l.Problem = "it is not there";
                    else if (l.Unread == null && !Mounts && PcPrepare.Accepts(l.Path, out l.Problem))
                    {
                        l.Problem = null;
                        l.Bytes = File.Exists(l.Path) ? new FileInfo(l.Path).Length : 0;         // (a folder's 18,000 files are not counted for it)
                    }
                }
                catch (Exception e) { l.Problem = "What you chose cannot be read: " + e.Message; }
                l.Done = true;
            }) { IsBackground = true, Name = "Lustre chosen copy" }.Start();
        }

        // where the choice of an earlier run is now
        static string Found(Look l)
        {
#if UNITY_IOS && !UNITY_EDITOR
            string path = lustre_choose_kept(l.Keep, out string renewed, out l.Unread);
            l.Keep = renewed ?? l.Keep;
            return path;
#else
            return l.Keep;
#endif
        }

        void Looked()
        {
            var l = look;
            look = null;
            Busy = false;
            if (l.Unread != null)                       // (it is still there: the choice stays for the next time, and the page says what to do)
            {
                Path = null;
                Problem = l.Unread;
                UnityEngine.Debug.Log("[PcChosenCopy] " + l.Unread);
                if (before) PcSettingsIni.Set("# your copy of the game, as you chose it last", Key + "=" + l.Keep);
            }
            else if (l.Problem != null) Refused(l.Problem);
            else if (Mounts) Behind(l.Path, l.Keep);
            else Took(l.Path, System.IO.Path.GetFileName(l.Path.TrimEnd('/')), l.Bytes, l.Keep);
        }

        static bool Mounts => Application.platform == RuntimePlatform.LinuxPlayer && PcEnvironment.Get("PICK_MOUNTED") == "1";     // (tests)

        void Behind(string path, string keep)
        {
#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR
            bool one = File.Exists(path);
            string top = one ? System.IO.Path.GetDirectoryName(path) : path.TrimEnd('/');
            var files = (one ? new[] { path } : Directory.GetFiles(top, "*", SearchOption.AllDirectories)).Select(f => (f.Substring(top.Length + 1), f, new FileInfo(f).Length)).ToList();
            Mount(System.IO.Path.GetFileName(top), files, f => open(f, 0), keep);
#endif
        }
#endif

        /// <summary>An iPhone, while the game is converted: a file of the copy that iOS has taken off the phone again (it does that by itself when room is short) is an error at once, which the page tells,
        /// not a wait for each of thousands.</summary>
        public static void WaitForFiles(bool wait)
        {
#if UNITY_IOS && !UNITY_EDITOR
            lustre_wait_for_files(wait ? 1 : 0);
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern string lustre_choose_keep();
        [DllImport("__Internal")] static extern string lustre_choose_kept(string bookmark, out string renewed, out string why);
        [DllImport("__Internal")] static extern void lustre_wait_for_files(int wait);
#endif

        // ------------------------------------------------------------------ files behind descriptors

#if UNITY_ANDROID && !UNITY_EDITOR
        const string Libc = "libc";
#else
        const string Libc = "libc.so.6";
#endif
#if (UNITY_ANDROID || UNITY_STANDALONE_LINUX) && !UNITY_EDITOR
        [DllImport(Libc, SetLastError = true)] static extern IntPtr pread64(int file, IntPtr to, IntPtr count, long at);
        [DllImport(Libc)] static extern int close(int file);
        [DllImport(Libc)] static extern int open(string path, int how);
#else
        static IntPtr pread64(int file, IntPtr to, IntPtr count, long at) => throw new NotSupportedException();
        static int close(int file) => 0;
#endif

        sealed class Descriptors : MountedCopy
        {
            readonly Dictionary<string, string> ids;
            readonly Func<string, int> open;

            public Descriptors(string root, List<(string path, string id, long size)> files, Func<string, int> open) : base(root, files.Select(f => (f.path, f.size)))
            {
                ids = files.ToDictionary(f => f.path, f => f.id, StringComparer.Ordinal);
                this.open = open;
            }

            protected override Stream Start(string name)
            {
                int file = open(ids[name]);
                if (file < 0) throw new IOException("Your copy of the game cannot be read any more: " + name);
                return new Descriptor(file, name, Length(name));
            }
        }

        sealed class Descriptor : Stream
        {
            int file;
            readonly string name;
            readonly long length;
            long at;
            public Descriptor(int file, string name, long length) { this.file = file; this.name = name; this.length = length; }

            public override unsafe int Read(byte[] buffer, int offset, int count)
            {
                if (offset < 0 || count < 0 || count > buffer.Length - offset) throw new ArgumentOutOfRangeException(nameof(count));
                if (file < 0) throw new ObjectDisposedException(name);
                if (count == 0) return 0;
                fixed (byte* to = &buffer[offset])
                    while (true)
                    {
                        long got = (long)pread64(file, (IntPtr)to, (IntPtr)count, at);
                        if (got >= 0) { at += got; return (int)got; }
                        int error = Marshal.GetLastWin32Error();
                        if (error != 4) throw new IOException("Your copy of the game cannot be read any more (" + name + ", error " + error + ")");       // (4: a signal came between)
                    }
            }
            public override long Seek(long offset, SeekOrigin origin)
            {
                long to = offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? at : length);
                return to >= 0 ? at = to : throw new IOException("before the start of a file");
            }
            public override long Position { get => at; set => Seek(value, SeekOrigin.Begin); }
            public override long Length => length;
            public override bool CanRead => true;
            public override bool CanSeek => true;
            public override bool CanWrite => false;
            public override void Flush() { }
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            protected override void Dispose(bool disposing) { if (file >= 0) close(file); file = -1; base.Dispose(disposing); }
            ~Descriptor() => Dispose(false);
        }
    }
}
#endif
