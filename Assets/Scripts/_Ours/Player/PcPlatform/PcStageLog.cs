#if !SWITCH
// PC platform layer: how much memory converting takes, stage by stage.
//
// A phone's system ends an app that takes too much memory without a word. While Lustre converts (the game, a mod, the National Dex, music) every stage
// writes a line when it starts and one when it ends, at once: what the process holds, the most it held during the stage, the least that was left, the
// workers, the seconds. PcMemory says what "used" and "left" are on each system. They go into Unity's log, so on a phone into Lustre-log.txt
// (PcPhoneLog), and into Lustre-memory.txt beside it, which keeps the last conversions when the log has begun anew twice.
// Lustre-converting.txt is there only while a conversion runs and says which stage it is in, renewed four times a second: when it is there at a
// start, the conversion before was ended from outside, and Stopped says where and with how much memory. An exception during a conversion is written
// too, with the calls that led to it: this file is what a player sends.
// How to read a line: docs/PORTING_ANDROID.md. Always on on phones; elsewhere with LUSTRE_STAGE_LOG=1.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using UnityEngine;

namespace PcPlatform
{
    public static class PcStageLog
    {
        /// <summary>A conversion that was ended from outside.</summary>
        public sealed class Ended
        {
            /// <summary>What was made | the stage(s) at work, several with " + " between them | when it was last alive.</summary>
            public string What, Stage, At;
            /// <summary>Megabytes at that moment, and the most and the least before it; -1: not known.</summary>
            public long UsedMb = -1, LeftMb = -1, MostMb = -1, LeastLeftMb = -1;
            /// <summary>The app was in the background: the system may have ended it for that, not for its memory.</summary>
            public bool Away;
            /// <summary>What the system says: Lustre ended by an error of its own, or not; null: it does not say.</summary>
            public bool? Fault;
            /// <summary>Lustre ended by an error of its own. Where the system does not say it: there was much memory left all the time, and it was in front.</summary>
            public bool OwnFault => Fault ?? !Away && LeftMb >= 1024 && LeastLeftMb >= 1024;
            /// <summary>Little memory was left at the end or before it: only then is the memory the likely cause.</summary>
            public bool ShortOfMemory => LeftMb >= 0 && LeftMb < 1024 || LeastLeftMb >= 0 && LeastLeftMb < 1024;
            public override string ToString() => "The last conversion stopped during " + Stage + ", with " + UsedMb + " MB used and " + LeftMb + " MB left" + (Away ? ", while Lustre was in the background" : "") + ".";
        }

        /// <summary>One stage; several can be at work side by side. Disposed: it is over.</summary>
        sealed class Stage : IDisposable
        {
            public string Name;
            public int Workers, Asked;
            public long Began, Most, LeastLeft, LifeMost;
            public void Dispose() { lock (gate) if (open.Remove(this)) { Look(); Close(this); Mark(); } }
        }

        sealed class Nothing : IDisposable { public void Dispose() { } }

        public const string FileName = "Lustre-memory.txt", MarkName = "Lustre-converting.txt";
        const int LookEvery = 50, MarkEvery = 5, MarkBytes = 512, KeepBytes = 256 << 10;

        /// <summary>Whether this run writes it.</summary>
        public static bool On => on ??= PcTarget.Phone || PcEnvironment.Get("STAGE_LOG") == "1";
        static bool? on;

        /// <summary>The conversion of an earlier run that was ended from outside, or null. (For the pages; known from the first scene on.)</summary>
        public static Ended Stopped { get; private set; }

        static readonly object gate = new object();
        static readonly List<Stage> open = new List<Stage>();
        static readonly List<string> works = new List<string>();        // (the National Dex installs itself as a mod: one in the other)
        static Stage inLine;                                             // the stage Next ends
        static Stage whole;
        static string mostDuring;
        static FileStream file, mark;
        static PcMemory.Use now;
        static long left = -1;
        static int looks;
        static volatile bool away;
        static bool looked;
        static Thread watcher;

        // ---- what the converting code calls (any thread)

        /// <summary>A conversion starts. End has to follow.</summary>
        public static void Begin(string what, int workers = 0)
        {
            if (!On) return;
            Before();
            lock (gate)
            {
                works.Add(what);
                if (works.Count > 1) { Say("begins inside it: " + what); return; }
                OpenFiles();
                Look();
                whole = new Stage { Name = what, Workers = workers, Began = Stopwatch.GetTimestamp(), Most = now.Used, LeastLeft = left, LifeMost = now.Most };
                mostDuring = "the start";
                var (swap, free) = PcMemory.Swap();
                Say("CONVERTING " + what + " | " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " | Lustre " + PcFolder.Release + " | " + Environment.ProcessorCount + " cores | used " + MB(now.Used) +
                    ", left " + MB(left) + (PcMemory.Limit() is long limit && limit > 0 ? ", limit " + MB(limit) : "") + (swap >= 0 ? " | swap of the system " + MB(swap) + ", free " + MB(free) : ""));
                Application.lowMemory += Asked;
                Application.quitting += Quit;
                errors = 0;
                Application.logMessageReceivedThreaded += Logged;
                watcher = new Thread(Watch) { IsBackground = true, Name = "Lustre memory log" };
                watcher.Start();
            }
        }

        /// <summary>The next stage, one after the other: the one before it ends here. workers 0: the conversion's.</summary>
        public static void Next(string stage, int workers = 0)
        {
            if (!On) return;
            lock (gate)
            {
                if (whole == null || inLine?.Name == stage) return;
                Look();
                if (inLine != null && open.Remove(inLine)) Close(inLine);
                inLine = Start(stage, workers);
                Mark();
            }
        }

        /// <summary>A stage beside the others, until it is disposed.</summary>
        public static IDisposable Beside(string stage, int workers = 0)
        {
            if (On)
                lock (gate)
                    if (whole != null) { Look(); var s = Start(stage, workers); Mark(); return s; }
            return new Nothing();
        }

        /// <summary>The conversion is over: done, stopped or failed (how).</summary>
        public static void End(string how)
        {
            if (!On) return;
            Thread watched;
            lock (gate)
            {
                if (works.Count == 0) return;
                string what = works[works.Count - 1];
                works.RemoveAt(works.Count - 1);
                if (works.Count > 0) { Say("ends inside it: " + what + ", " + how); return; }
                Look();
                foreach (var s in open) Close(s);
                open.Clear();
                inLine = null;
                Say("CONVERTED " + what + ", " + how + " | most " + MB(whole.Most) + " during " + mostDuring + " | least left " + MB(whole.LeastLeft) + " | now used " + MB(now.Used) + ", left " + MB(left) +
                    " | asked for memory " + whole.Asked + " times | " + Seconds(whole.Began));
                Application.lowMemory -= Asked;
                Application.quitting -= Quit;
                Application.logMessageReceivedThreaded -= Logged;
                whole = null;
                watched = watcher; watcher = null;
                CloseFiles();
            }
            watched?.Join();
        }

        /// <summary>The end of a conversion in words, from its last phase.</summary>
        public static string How(string phase, string status) => phase == "Done" ? "done" : phase == "Cancelled" ? "stopped by the player" : "FAILED: " + status;

        // the generator's own messages, each written when that part is over
        static readonly (string over, string next)[] Parts =
        {
            ("Stage model: concrete generic methods", "code generation: exceptions and imports"), ("Stage before stubs", "code generation: types and members"),
            ("Stage hierarchy, members, attributes", "code generation: preparing the methods"), ("Stage prepare method bodies", "code generation: method bodies"),
            ("Stage largest methods", "code generation: the other method bodies"),
            ("Stage method bodies", "code generation: writing and checking"),
        };

        /// <summary>Reads the code generator's messages for the parts of its work.</summary>
        public static void Generator(string message, int workers = 0)
        {
            if (!On || message == null) return;
            foreach (var (over, next) in Parts) if (message.Contains(over)) { Next(next, workers); return; }
        }

        // ---- the log

        static Stage Start(string name, int workers)
        {
            var s = new Stage { Name = name, Workers = workers > 0 ? workers : whole.Workers, Began = Stopwatch.GetTimestamp(), Most = now.Used, LeastLeft = left, LifeMost = now.Most };
            open.Add(s);
            Say("start " + name + " | " + State() + Workers(s));
            return s;
        }

        static void Close(Stage s)
        {
            Say("end   " + s.Name + " | most " + MB(s.Most) + ", least left " + MB(s.LeastLeft) + " | " + State() + Workers(s) + " | " + Seconds(s.Began) + (s.Asked > 0 ? " | THE SYSTEM ASKED FOR MEMORY " + s.Asked + " times" : ""));
        }

        static string State()
        {
            long share = PcMemory.Share();
            return "now used " + MB(now.Used) + ", left " + MB(left) + " | of it managed " + MB(GC.GetTotalMemory(false)) +
                   (now.Anonymous >= 0 ? " | anonymous " + MB(now.Anonymous) + ", in swap " + MB(now.Swap) + ", files " + MB(now.Files) + ", RSS " + MB(now.Resident) + (share >= 0 ? ", PSS " + MB(share) : "") : "");
        }

        static string Workers(Stage s) => s.Workers > 0 ? " | " + s.Workers + (s.Workers == 1 ? " worker" : " workers") : "";
        static string Seconds(long since) => ((Stopwatch.GetTimestamp() - since) / (double)Stopwatch.Frequency).ToString("0.0", CultureInfo.InvariantCulture) + " s";
        static string MB(long bytes) => bytes < 0 ? "?" : (bytes >> 20).ToString(CultureInfo.InvariantCulture) + " MB";

        static readonly object writing = new object();                  // (its own: Logged is called while others hold the gate or Unity's log)
        const int MostErrors = 20, ErrorLength = 6000;
        static int errors;

        // (into the file first, and handed to the system at once: what ends the app does not take it away)
        static void Say(string line)
        {
            Write(line);
            UnityEngine.Debug.Log("[Memory] " + line);
        }

        static void Write(string line)
        {
            lock (writing)
                try
                {
                    if (file == null) return;
                    byte[] b = Encoding.UTF8.GetBytes(DateTime.Now.ToString("HH:mm:ss.fff ", CultureInfo.InvariantCulture) + line + "\n");
                    file.Write(b, 0, b.Length);
                    file.Flush();
                }
                catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { file = null; }
        }

        // every exception that is logged while a conversion runs (any thread)
        static void Logged(string message, string calls, LogType type)
        {
            if (type == LogType.Exception) Failure(message, calls);
        }

        /// <summary>What went wrong in the conversion that runs, and the calls that led to it (null: not known). Into the file only: the log has it.</summary>
        public static void Failure(string message, string calls = null)
        {
            if (On && Interlocked.Increment(ref errors) <= MostErrors) Write(Error(message, calls));
        }

        internal static string Error(string message, string calls)
        {
            string all = "ERROR: " + message + "\n" + calls;
            return (all.Length > ErrorLength ? all.Substring(0, ErrorLength) : all).TrimEnd().Replace("\n", "\n             ");
        }

        /// <summary>A conversion that could not even begin: into the file and the log.</summary>
        public static void NotBegun(string what, Exception x)
        {
            UnityEngine.Debug.LogException(x);
            if (!On) return;
            try { File.AppendAllText(Path.Combine(PcPaths.UserDir, FileName), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ", CultureInfo.InvariantCulture) + what + " could not begin. " + Error(x.GetType().Name + ": " + x.Message, x.StackTrace) + "\n"); }
            catch (Exception y) when (y is IOException || y is UnauthorizedAccessException) { UnityEngine.Debug.LogWarning("[Memory] " + y.Message); }
        }

        // ---- the looking

        // (under the lock) what is used and left now, into every open stage
        static void Look()
        {
            now = PcMemory.Now();
            left = PcMemory.Available(true);
            looks = 0;
            Count();
        }

        static void Count()
        {
            if (whole == null) return;
            bool more = Take(whole);
            foreach (var s in open) Take(s);
            if (more && open.Count > 0) mostDuring = Names();
        }

        static bool Take(Stage s)
        {
            // (iOS notes the app's highest ever itself: when that rose since the stage began, it is the stage's, also between two looks)
            long most = Math.Max(now.Used, now.Most > s.LifeMost ? now.Most : -1);
            if (left >= 0 && (s.LeastLeft < 0 || left < s.LeastLeft)) s.LeastLeft = left;
            if (most <= s.Most) return false;
            s.Most = most;
            return true;
        }

        static string Names() => string.Join(" + ", open.Select(s => s.Name));

        static void Watch()
        {
            var me = Thread.CurrentThread;
            while (true)
            {
                Thread.Sleep(LookEvery);
                lock (gate)
                {
                    if (watcher != me) return;
                    now = PcMemory.Now();
                    bool full = ++looks >= MarkEvery;
                    if (full) { left = PcMemory.Available(true); looks = 0; }
                    Count();
                    if (full) Mark();
                }
            }
        }

        static void Asked()
        {
            lock (gate)
            {
                if (whole == null) return;
                whole.Asked++;
                foreach (var s in open) s.Asked++;
                Look();
                Say("THE SYSTEM ASKS FOR MEMORY during " + Names() + " | " + State());
            }
        }

        // (closed by the player: nothing was ended from outside)
        static void Quit()
        {
            lock (gate) { if (whole == null) return; Look(); Say("Lustre is closed during " + Names() + " | " + State()); CloseFiles(); }
        }

        // ---- the file that says a conversion runs

        /// <summary>The app goes into the background (true) or is in front again.</summary>
        public static void InBackground(bool gone)
        {
            if (!On || away == gone) return;
            away = gone;
            lock (gate) { if (whole == null) return; Look(); Say((gone ? "in the background" : "in front again") + " during " + Names() + " | " + State()); Mark(); }
        }

        // (one write of always the same length over the old text: whoever ends the app, what is there is whole)
        static void Mark()
        {
            if (mark == null || whole == null) return;
            var t = new StringBuilder();
            t.Append("converting: ").Append(open.Count > 0 ? Names() : "the start").Append("\nwhat: ").Append(whole.Name).Append("\nused: ").Append(now.Used >> 20).Append("\nleft: ").Append(left >> 20)
             .Append("\nmost: ").Append(whole.Most >> 20).Append("\nleast left: ").Append(whole.LeastLeft >> 20).Append("\nat: ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
             .Append("\naway: ").Append(away ? 1 : 0).Append('\n');
            byte[] b = new byte[MarkBytes];
            for (int i = 0; i < b.Length - 1; i++) b[i] = (byte)' ';
            b[b.Length - 1] = (byte)'\n';
            Encoding.UTF8.GetBytes(t.ToString(), 0, Math.Min(t.Length, MarkBytes / 2), b, 0);
            try { mark.Position = 0; mark.Write(b, 0, b.Length); mark.Flush(); }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { mark = null; }
        }

        static void OpenFiles()
        {
            string at = Path.Combine(PcPaths.UserDir, FileName);
            try
            {
                if (File.Exists(at) && new FileInfo(at).Length > KeepBytes)
                {
                    string old = File.ReadAllText(at);
                    int cut = old.IndexOf('\n', old.Length / 2);
                    File.WriteAllText(at, cut < 0 ? "" : old.Substring(cut + 1));
                }
                file = new FileStream(at, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 1);
                mark = new FileStream(Path.Combine(PcPaths.UserDir, MarkName), FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 1);
            }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { UnityEngine.Debug.LogWarning("[Memory] " + x.Message); }
        }

        static void CloseFiles()
        {
            lock (writing)
            {
                try { file?.Dispose(); mark?.Dispose(); File.Delete(Path.Combine(PcPaths.UserDir, MarkName)); }
                catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { UnityEngine.Debug.LogWarning("[Memory] " + x.Message); }
                file = mark = null;
            }
        }

        /// <summary>How the conversion before ended, when it was not by itself: into the log, and kept for the pages.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Before()
        {
            if (!On) return;
            lock (gate)
            {
                if (looked) return;
                looked = true;
                string at = Path.Combine(PcPaths.UserDir, MarkName);
                try
                {
                    if (!File.Exists(at)) return;
                    Stopped = Read(File.ReadAllText(at));
                    File.Delete(at);
                    if (Stopped == null) return;
                    Stopped.Fault = Said();
                    string line = Stopped + (Stopped.OwnFault ? " It ended by an error of its own." : "") + " It was last alive " + Stopped.At + "; the most it had used was " + Stopped.MostMb + " MB, the least left " + Stopped.LeastLeftMb + " MB (" + Stopped.What + ").";
                    UnityEngine.Debug.LogWarning("[Memory] " + line);
                    File.AppendAllText(Path.Combine(PcPaths.UserDir, FileName), DateTime.Now.ToString("HH:mm:ss.fff ", CultureInfo.InvariantCulture) + line + "\n");
                }
                catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { UnityEngine.Debug.LogWarning("[Memory] " + x.Message); }
            }
        }

        // Android's word on the run before this one (LustreApp.before)
        static bool? Said()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { using (var app = new AndroidJavaClass("org.lustre.app.LustreApp")) { int how = app.GetStatic<int>("before"); return how == 0 ? (bool?)null : how == 1; } }
            catch (AndroidJavaException x) { UnityEngine.Debug.LogException(x); }
#endif
            return null;
        }

        /// <summary>What a mark says, or null when it is none.</summary>
        internal static Ended Read(string text)
        {
            var e = new Ended();
            foreach (string line in text.Split('\n'))
            {
                int colon = line.IndexOf(": ", StringComparison.Ordinal);
                if (colon < 0) continue;
                string v = line.Substring(colon + 2).Trim();
                long Number() => long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) ? n : -1;
                switch (line.Substring(0, colon))
                {
                    case "converting": e.Stage = v; break;
                    case "what": e.What = v; break;
                    case "used": e.UsedMb = Number(); break;
                    case "left": e.LeftMb = Number(); break;
                    case "most": e.MostMb = Number(); break;
                    case "least left": e.LeastLeftMb = Number(); break;
                    case "at": e.At = v; break;
                    case "away": e.Away = v == "1"; break;
                }
            }
            return e.Stage == null ? null : e;
        }
    }
}
#endif
