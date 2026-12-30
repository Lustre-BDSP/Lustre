#if !SWITCH
// The game always ends when it is closed.
//
// About one closing in 400 never ended: the main thread waited inside Wwise, for its bank thread, which waited for its output thread.
// Whatever the reason, a game that is gone from the screen but still runs keeps the save folder's lock, the sound device and Steam's
// "running". So once closing has really begun - nobody can call it off any more - a thread of its own waits until it has stood still
// for five seconds (PcClosingWatch) and then ends the process.
//   - Never while something of ours is written (Writing: saves with their backups, settings, multiplayer's files; the commit of
//     a data file): however long. Between two commits a preparation or an import may be ended: its file goes on from there (PackFile).
//   - Unity's own preferences are written first, so nothing it would still do is missed.
//   - A crash while closing stays a crash: Unity gets the time to report it, and the exit code says so.
//   - The line in the log says that this happened.
// Closing that is held back or called off (PcExitGuard, PcSaveNotice) never comes here. Starting the player again on Linux and macOS
// replaces the process and does not close; on Windows the new one is started before this one closes.
using System;
using System.IO;
using System.Threading;
using UnityEngine;

namespace PcPlatform
{
    public static class PcClosing
    {
        /// <summary>What the process ends with (Application.Quit's code, which Unity tells nobody).</summary>
        public static int ExitCode;

        /// <summary>Tests: the game as it was.</summary>
        public static bool Off;

        const int CrashCode = 134;          // (SIGABRT's, as a shell reports it)

        static int begun;
        static readonly PcWriters writers = new PcWriters();
        static string logPath;

        /// <summary>using (PcClosing.Writing()) around the writing of a file that must not be cut off.</summary>
        public static IDisposable Writing()
        {
            Hold();
            return new Held();
        }

        sealed class Held : IDisposable
        {
            int over;
            public void Dispose() { if (Interlocked.Exchange(ref over, 1) == 0) Release(); }
        }

        public static void Hold() { writers.Begin(); }
        public static void Release() { writers.Over(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Install()
        {
            if (Application.isEditor) return;           // (Play mode ends, the editor goes on)
            logPath = Application.consoleLogPath;
            Application.quitting += Begin;
            PcConvert.PackFile.CommitBegins = Hold;
            PcConvert.PackFile.CommitEnds = Release;
        }

        /// <summary>Closing has begun and cannot be called off any more (main thread; once).</summary>
        public static void Begin()
        {
            if (Application.isEditor || Off || Interlocked.Exchange(ref begun, 1) != 0) return;
            try { PlayerPrefs.Save(); } catch (Exception) { }
            long from = LogSize();              // (here: a crash may be reported before the thread runs)
            new Thread(() => Watch(from)) { IsBackground = true, Name = "Lustre closing" }.Start();
        }

        static long Now => System.Diagnostics.Stopwatch.GetTimestamp() / (System.Diagnostics.Stopwatch.Frequency / 1000);

        static void Watch(long from)
        {
#if !ENABLE_IL2CPP || UNITY_EDITOR
            // (looked up now: the thread that stands still may hold the loader's lock later. Not with IL2CPP: its PrelinkAll reads a
            // pointer as an object and ends the process with SIGSEGV - so every closing was a crash. iOS links _exit itself; elsewhere
            // it is looked up when it is called, in the C library that is always loaded)
            try { System.Runtime.InteropServices.Marshal.PrelinkAll(typeof(PcArgs)); } catch (Exception) { }
#endif
            var watch = new PcClosingWatch(Now);
            var report = new PcCrashReport(from);
            long size = from;
            while (true)
            {
                Thread.Sleep(200);
                long now = LogSize();
                if (now != size) Look(report);
                size = now;
                // (the last word: from End on no file is begun)
                if (watch.Step(Now, writers.Any, size, report.Found) && writers.End()) break;
            }
            bool crash = report.Found;
            // (in a thread of its own: the one that stands still may hold the log)
            string line = "exit: closing stood still - ending the process now (code " + (crash ? CrashCode : ExitCode) + ")"
                + (crash ? ", after a crash while closing" : "");
            var say = new Thread(() => PcConfig.Log(line)) { IsBackground = true };
            say.Start();
            say.Join(1000);
            PcArgs.Exit(crash ? CrashCode : ExitCode);
        }

        static void Look(PcCrashReport report)
        {
            try
            {
                using var f = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                report.Look(f);
            }
            catch (Exception) { }
        }

        static long LogSize()
        {
            try { return string.IsNullOrEmpty(logPath) ? 0 : new FileInfo(logPath).Length; }
            catch (Exception) { return 0; }
        }
    }
}
#endif
