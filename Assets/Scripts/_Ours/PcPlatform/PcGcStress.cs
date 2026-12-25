#if !SWITCH
// PC platform layer: a garbage-collector self-test for new platforms. Off unless LUSTRE_GC_STRESS=<seconds>
// (Android: a LUSTRE_GC_STRESS=<seconds> line in args.txt).
//
// Why (2026-11-22): on the Android emulator (arm64 player under the x86_64 image's ARM translation) prepare's convert workers died
// on dictionaries whose insides were garbage, sooner the more often the collector ran, with plain managed code that converts the
// same data on Linux without fault. This asks whether the collector itself keeps what worker threads hold: workers fill
// dictionaries of byte arrays with known contents, churn garbage and check them, while another thread collects every few ms.
// Every check failing, an exception or a crash means the runtime loses live objects there - no conversion involved.
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace PcPlatform
{
    public static class PcGcStress
    {
        [ThreadStatic] static byte[] scratch;                 // as UnityFs.allCache / Lz4.tableCache: a per-thread buffer kept between rounds
        [ThreadStatic] static int[] table;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            if (!int.TryParse(PcEnvironment.Get("GC_STRESS") ?? "", out int seconds) || seconds <= 0) return;
            new Thread(() => Run(seconds)) { IsBackground = true, Name = "Lustre GC stress" }.Start();
        }

        static void Run(int seconds)
        {
            int workers = Math.Max(1, Math.Min(4, Environment.ProcessorCount - 1));
            long checks = 0, bad = 0, collections = 0, ioFailed = 0;
            string firstBad = null, firstIo = null;
            // LUSTRE_GC_STRESS_DIR=<folder> (2026-11-28): the workers also do what prepare's index does - open a file of <folder>, read
            // its head, seek, read more - and keep the paths they built (Path.Combine) in the checked dictionary
            string dir = PcEnvironment.Get("GC_STRESS_DIR");
            bool sleepMode = PcEnvironment.Get("GC_STRESS_SLEEP") == "1";
            string[] files = null;
            if (!string.IsNullOrEmpty(dir))
            {
                try { files = System.IO.Directory.GetFiles(dir, "*", System.IO.SearchOption.AllDirectories); }
                catch (Exception x) { UnityEngine.Debug.Log("[PcGcStress] listing " + dir + ": " + x.GetType().Name + ": " + x.Message); }
                UnityEngine.Debug.Log("[PcGcStress] file reads from " + dir + ": " + (files != null ? files.Length : 0) + " files");
            }
            var stop = DateTime.UtcNow.AddSeconds(seconds);
            UnityEngine.Debug.Log($"[PcGcStress] {workers} workers, a full collection every 5 ms, {seconds} s");
            var threads = new List<Thread>();
            for (int t = 0; t < workers; t++)
            {
                int id = t;
                var th = new Thread(() =>
                {
                    var rnd = new System.Random(id * 7919 + 1);
                    try
                    {
                        int round = 0;
                        while (DateTime.UtcNow < stop)
                        {
                            round++;
                            if (scratch == null || rnd.Next(8) == 0) scratch = new byte[(1 << 20) + rnd.Next(4 << 20)];
                            if (table == null) table = new int[1 << 16];
                            byte tag = (byte)round;
                            for (int j = 0; j < scratch.Length; j += 4096) scratch[j] = tag;
                            for (int j = 0; j < table.Length; j += 64) table[j] = round;
                            var d = new Dictionary<string, byte[]>();
                            string expectPath = null, gotPath = null;
                            if (files != null && files.Length > 0)
                            {
                                string f = files[rnd.Next(files.Length)];
                                string rel = System.IO.Path.GetRelativePath(dir, f);      // (either separator, with or without a trailing one)
                                gotPath = System.IO.Path.Combine(dir, rel);
                                expectPath = f;
                                try
                                {
                                    using (var fs = System.IO.File.OpenRead(gotPath))
                                    {
                                        var head = new byte[Math.Min(4096, (int)Math.Max(1, fs.Length))];
                                        fs.Read(head, 0, head.Length);
                                        if (fs.Length > 8192) { fs.Seek(fs.Length / 2, System.IO.SeekOrigin.Begin); var more = new byte[(int)Math.Min(1 << 20, fs.Length / 2)]; fs.Read(more, 0, more.Length); }
                                    }
                                    long len = new System.IO.FileInfo(gotPath).Length;
                                    if (len < 0) Interlocked.Increment(ref bad);
                                }
                                catch (Exception x) when (x is System.IO.IOException || x is UnauthorizedAccessException)
                                {
                                    // (the file went or cannot be read: not the collector's doing - counted apart)
                                    if (Interlocked.Increment(ref ioFailed) == 1) firstIo = $"worker {id}: {x.GetType().Name}: {x.Message}";
                                }
                            }
                            for (int i = 0; i < 256; i++)
                            {
                                var b = new byte[64 + rnd.Next(4096)];
                                for (int j = 0; j < b.Length; j++) b[j] = (byte)(i * 31 + j);
                                d["k" + i] = b;
                                if ((i & 7) == 0) { var junk = new List<int[]>(); for (int g = 0; g < 32; g++) junk.Add(new int[rnd.Next(512)]); }
                            }
                            // LUSTRE_GC_STRESS_SLEEP=1: a system call (a 1 ms sleep) while the dictionary is live - file reads without files
                            if (sleepMode) Thread.Sleep(1);
                            int n = 0;
                            foreach (var kv in d)                                // (the enumerator Uncovered died in)
                            {
                                int i = int.Parse(kv.Key.Substring(1));
                                var b = kv.Value;
                                bool ok = b != null && b.Length >= 64;
                                for (int j = 0; ok && j < b.Length; j++) ok = b[j] == (byte)(i * 31 + j);
                                if (!ok) { Interlocked.Increment(ref bad); if (firstBad == null) firstBad = $"worker {id}: entry {kv.Key} wrong"; }
                                n++;
                            }
                            if (n != 256) { Interlocked.Increment(ref bad); if (firstBad == null) firstBad = $"worker {id}: {n} entries"; }
                            if (gotPath != null && (gotPath != expectPath || gotPath.IndexOf('\0') >= 0))
                            { Interlocked.Increment(ref bad); if (firstBad == null) firstBad = $"worker {id}: path changed: {gotPath.Replace("\0", "\\0")}"; }
                            bool sOk = true;
                            for (int j = 0; sOk && j < scratch.Length; j += 4096) sOk = scratch[j] == tag;
                            for (int j = 0; sOk && j < table.Length; j += 64) sOk = table[j] == round;
                            if (!sOk) { Interlocked.Increment(ref bad); if (firstBad == null) firstBad = $"worker {id}: the [ThreadStatic] buffer changed in round {round}"; }
                            Interlocked.Increment(ref checks);
                        }
                    }
                    catch (Exception x)
                    {
                        Interlocked.Increment(ref bad);
                        if (firstBad == null) firstBad = $"worker {id}: {x.GetType().Name}: {x.Message}";
                    }
                }) { IsBackground = true, Name = "Lustre GC stress " + t };
                threads.Add(th);
                th.Start();
            }
            while (DateTime.UtcNow < stop) { Thread.Sleep(5); GC.Collect(); collections++; }
            foreach (var th in threads) th.Join();
            // (PASS needs a check done: workers that started after the deadline ran none)
            string verdict = bad != 0 ? "FAIL" : checks == 0 ? "INCONCLUSIVE" : "PASS";
            UnityEngine.Debug.Log($"[PcGcStress] {verdict}: {checks} dictionary checks, {bad} bad, {collections} collections" + (firstBad != null ? " - first: " + firstBad : "")
                + (ioFailed > 0 ? $"; {ioFailed} file reads failed (not counted as bad) - first: {firstIo}" : ""));
        }
    }
}
#endif
