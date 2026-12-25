#if !SWITCH
// What PcClosing goes by: when it may end a process whose closing stands still, that nobody writes then, and whether the log tells of a
// crash. No Unity types and no clock of its own: tools/tests/test_closing.py.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace PcPlatform
{
    public sealed class PcClosingWatch
    {
        /// <summary>Nothing has happened for this long: it stands still.</summary>
        public const long Quiet = 5000;
        /// <summary>The longest wait while it still shows signs of life, or while Unity reports a crash.</summary>
        public const long Longest = 30000;

        long since, last, log = -1;

        public PcClosingWatch(long now) { since = last = now; }

        /// <summary>True: end the process now. writing: something of ours is being written - never then, however long it takes, and the
        /// wait begins anew after it. logSize: Unity's log; a line more is a sign of life. crash: the log says that the game crashed
        /// while closing.</summary>
        public bool Step(long now, bool writing, long logSize, bool crash)
        {
            if (writing)
            {
                since = last = now;
                log = logSize;
                return false;
            }
            if (logSize != log)
            {
                log = logSize;
                last = now;
            }
            if (now - since >= Longest) return true;
            return !crash && now - last >= Quiet;
        }
    }

    /// <summary>The writers the end of the process waits for. Once it is decided (End), nobody begins to write any more: a writer that comes
    /// later stops in Begin, and the process ends with its files untouched.</summary>
    public sealed class PcWriters
    {
        readonly object gate = new object();
        int writing;
        bool ended;

        public void Begin()
        {
            lock (gate)
            {
                while (ended) Monitor.Wait(gate);
                writing++;
            }
        }
        public void Over() { lock (gate) writing--; }
        public bool Any { get { lock (gate) return writing > 0; } }

        /// <summary>True: nobody writes, and from now on nobody can.</summary>
        public bool End() { lock (gate) return ended = writing == 0; }
    }

    /// <summary>Looks for the report of a crash in what a log gets from a place on, each part once, however much it is.</summary>
    public sealed class PcCrashReport
    {
        // (Linux: "Caught fatal signal", "Got a SIG..."; Windows: "Crash!!!"; CoreCLR: "Fatal error."; IL2CPP)
        static readonly string[] Marks = { "Caught fatal signal", "Crash!!!", "Got a SIG", "Fatal error.", "Native Crash Reporting" };
        static readonly int Overlap = Marks.Max(m => m.Length) - 1;

        long at;
        string before = "";
        public bool Found { get; private set; }

        public PcCrashReport(long from) { at = from; }

        public bool Look(Stream log)
        {
            var part = new byte[64 * 1024];
            if (log.Length < at) { at = 0; before = ""; }          // (begun anew)
            log.Position = at;
            for (int n; !Found && (n = log.Read(part, 0, part.Length)) > 0; at += n)
            {
                string text = before + Encoding.ASCII.GetString(part, 0, n);
                Found = Marks.Any(m => text.Contains(m, StringComparison.Ordinal));
                before = text.Substring(Math.Max(0, text.Length - Overlap));    // (a mark may lie across two parts)
            }
            return Found;
        }
    }
}
#endif
