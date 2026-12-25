// PcClosingWatch, stepped by hand every 200 ms (test_closing.py).
using System;
using PcPlatform;

static class ClosingChecks
{
    static int bad;

    // when: the state at a time since closing began (ms); returns when the process is ended, -1 not within ten minutes
    static long Ends(Func<long, (bool writing, long log, bool crash)> at)
    {
        const long Start = 1_000_000;
        var w = new PcClosingWatch(Start);
        for (long t = 200; t <= 600_000; t += 200)
        {
            var (writing, log, crash) = at(t);
            if (w.Step(Start + t, writing, log, crash)) return t;
        }
        return -1;
    }

    static void Is(string name, long got, long from, long to)
    {
        if (got >= from && got <= to) return;
        bad++;
        Console.Error.WriteLine(name + ": ended after " + got + " ms, not " + from + " to " + to);
    }

    static void Say(string name, bool ok) { if (!ok) { bad++; Console.Error.WriteLine(name); } }

    // many threads that write without a pause, and the end at any moment: nobody is in the middle of a file then
    static void Writers()
    {
        for (int round = 0; round < 200; round++)
        {
            var w = new PcWriters();
            int inside = 0;
            for (int i = 0; i < 4; i++)
                new System.Threading.Thread(() =>
                {
                    while (true)
                    {
                        w.Begin();
                        System.Threading.Interlocked.Increment(ref inside);
                        System.Threading.Thread.SpinWait(50);
                        System.Threading.Interlocked.Decrement(ref inside);
                        w.Over();
                        System.Threading.Thread.SpinWait(200);
                    }
                }) { IsBackground = true }.Start();
            while (!w.End()) System.Threading.Thread.Yield();
            for (int i = 0; i < 20; i++)
            {
                if (System.Threading.Volatile.Read(ref inside) != 0 || w.Any) { Say("a writer began after the end was decided", false); return; }
                System.Threading.Thread.Yield();
            }
        }
    }

    static void Reports()
    {
        byte[] T(string s) => System.Text.Encoding.ASCII.GetBytes(s);
        var log = new System.IO.MemoryStream();
        log.Write(T("Crash!!! of an earlier run\n"));
        var r = new PcCrashReport(log.Length);
        Say("nothing new", !r.Look(log));
        log.Write(new byte[3 << 20]);
        Say("3 MB of other lines", !r.Look(log));
        log.Write(T("Caught fatal sig"));
        Say("half a mark", !r.Look(log));
        log.Write(T("nal - signo:11"));
        Say("a mark in two parts, behind 3 MB", r.Look(log));
        for (int before = 65536 - 12; before <= 65536; before++)
        {
            log = new System.IO.MemoryStream();
            log.Write(new byte[before]); log.Write(T("Crash!!!")); log.Write(new byte[100]);
            Say("across two blocks, at " + before, new PcCrashReport(0).Look(log));
        }
    }

    static int Main()
    {
        Is("nothing happens", Ends(t => (false, 100, false)), 5000, 5400);
        Is("a line at 4 s", Ends(t => (false, t < 4000 ? 100 : 200, false)), 9000, 9400);
        Is("lines without end", Ends(t => (false, t, false)), 30000, 30200);
        Is("a save of 12 s", Ends(t => (t <= 12000, 100, false)), 17000, 17400);
        Is("a save begun after 3 s, of 40 s", Ends(t => (t > 3000 && t <= 43000, 100, false)), 48000, 48400);
        Is("a save without end", Ends(t => (true, 100, false)), -1, -1);
        Is("a crash that is reported", Ends(t => (false, 100, true)), 30000, 30200);
        Is("a crash during a save", Ends(t => (t <= 10000, 100, true)), 40000, 40200);
        Writers();
        Reports();
        if (bad == 0) Console.Write("ok");
        return bad == 0 ? 0 : 1;
    }
}
