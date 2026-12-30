using System;
using System.IO;
using System.Threading;
using UnityEngine.Scripting;

namespace PcPlatform
{
    /// <summary>Begin and End run on the converting thread while the main thread pumps (PcMainThread): the owners report
    /// Finished only after End, so the drivers keep pumping until play's collector is back.
    ///
    /// The garbage collector while the first start converts (prepare, a mod import), play keeps its own.
    ///
    /// The player is built with incremental GC (smooth frames in play), and IL2CPP makes that a build setting. The converter's
    /// worker threads allocate far faster than the collector's per-frame slices keep up with: measured 2026-11-21, prepare
    /// took 60 s with it against 42 s without (convert 40 s against 25 s, three times the collections). What a running player
    /// can change is the mode and the slice, so for the conversion only:
    ///   LUSTRE_PREPARE_GC=default          leave the collector alone
    ///   LUSTRE_PREPARE_GC=slice:&lt;ms&gt;       incremental slices of that length
    ///   LUSTRE_PREPARE_GC=manual:&lt;MB&gt;      no automatic collections; a full one whenever the heap grew that much
    ///   LUSTRE_PREPARE_GC=induced:&lt;MB&gt;     automatic collections stay on, plus a full one whenever the heap grew that much
    /// The default is manual with a step per worker: the workers are sized by RAM (PcPrepare.Target), so the heap's extra growth
    /// stays a small part of their budget. Measured 2026-11-21 (15 workers, the game's prepare, peaks vary by ~250 MB a run):
    /// incremental as it is 62 s, peak 4.54 GB | slice:50 55 s, 4.26 GB | manual:128 58 s, 4.28 GB | manual:256 50 s,
    /// 4.36 GB | manual:512 44 s, 4.91 GB | a build without incremental GC 42 s.
    ///
    /// Memory first (phones, iOS's jetsam limit sits well under the device's RAM): phones and tablets take half the step; a
    /// low-memory warning (Application.lowMemory, iOS's memory warning) or little memory left (PcMemory: the system or the memory cgroup)
    /// collects at once and halves the step for the rest of the conversion; End collects once, so play starts on a clean heap.
    /// Boehm keeps the heap it grew to, so End logs the heap's peak and what stays reserved for play.
    ///
    /// CoreCLR (the desktops) cannot switch its collector off ("not supported on this platform"), and left alone it lets the
    /// heap grow with the room it sees: measured 2026-12-12 (build 16, the game's first start, 11 workers, 28 GB cap), a managed
    /// heap peak of 20 GB of which about 1.4 GB was live, the process at 20.8 GB. So manual becomes induced there: the same
    /// step-wise full collections with the automatic ones still on, from the conversion on (Induce: the code generation before it
    /// keeps about 1 GB live, its own collector copes, and induced ones there cost minutes), and with a step of at least what was
    /// live after the last one (what the generation leaves live is walked by every full collection). The low-memory check reads
    /// PcMemory, which counts the memory cgroup's limit as well as the system's available memory. IL2CPP, the phones, also turns to
    /// manual only then, and a low-memory collection before it leaves the step as it is.
    /// </summary>
    public static class PcPrepareGc
    {
        public const int GrowthMbPerWorker = 32, MinGrowthMb = 64, MaxGrowthMb = 512;
        public const int MobileGrowthMbPerWorker = 16, MobileMinGrowthMb = 32, MobileMaxGrowthMb = 128;   // (without /proc/meminfo: iOS)
        // phones and tablets with /proc/meminfo: a step of RAM / 30, 64-384 MB. Measured 2026-11-29 on the Pixel 9 (11.5 GB, 7
        // workers, the base game): manual:112 = 932 collections taking 54 s of a 202 s first start; manual:384 = 288 taking 17 s,
        // 155 s, the process peak 3.0 -> 3.4 GB and the heap Boehm keeps for play 470 -> 843 MB. A 4 GB phone stays near 128.
        public const int MobileRamDivisor = 30, MobileRamMinMb = 64, MobileRamMaxMb = 384;
        const long LowMemoryLeft = 512L << 20;                       // less than this left (PcMemory) collects at once
        // A full collection walks all that is live, however small the step was. So in manual mode the step also follows what is live and what the
        // app may still take: measured 2026-12-27 (the phones' player under 3,376 MB, 600-800 MB live, a step of 64 MB) 5,966 collections
        // took 918 of the 1,490 s the bundles needed.
        const long RoomKept = 900L << 20, RoomyStep = 128L << 20;

        /// <summary>The step of manual mode: what was set, or up to what is live (at least 128 MB) while a quarter of the memory left, less a reserve, allows it.</summary>
        internal static long Step(long set, long live, long left) => left <= RoomKept ? set : Math.Max(set, Math.Min(Math.Max(live, RoomyStep), (left - RoomKept) / 4));
        static int depth;
        static ulong oldSlice;
        static GarbageCollector.Mode oldMode;
        static Thread watcher;
        static volatile bool stop, warned, manual, manualLater, induced, inducing, startInducing, sliced;
        static bool mobile;
        static long growth, ramMb, inducedGrowth;   // (growth: the watcher's alone once it runs; Induce hands it inducedGrowth)
        public static int Collections, LowMemory;   // the watcher's full collections, the low-memory moments
        public static long CollectTicks;            // their time (every thread stops for each one)
        public static long PeakUsed;                 // the managed heap's peak use (GC.GetTotalMemory)
        public static string Describe = "default";
        static volatile string note;                 // the bundle started last (with one worker: the one in flight)
        static readonly System.Collections.Generic.Dictionary<string, long> peaks = new System.Collections.Generic.Dictionary<string, long>();
        public static void Note(string what) { note = what; }

        /// <summary>LUSTRE_PREPARE_GC_PEAKS=1: the live managed heap here (a full collection first) in the log.</summary>
        public static void Live(string where)
        {
            if (PcEnvironment.Get("PREPARE_GC_PEAKS") != "1") return;
            UnityEngine.Debug.Log($"[PcPrepareGc] live managed heap, {where}: {GC.GetTotalMemory(true) >> 20} MB");
        }

        /// <summary>inducing: induced collections from the start (a mod import); false: from Induce on (the first start, after the
        /// code generation).</summary>
        public static void Begin(int workers, bool inducing = true)
        {
            if (Interlocked.Increment(ref depth) != 1) return;
            mobile = PcTarget.Phone;
            ramMb = mobile ? Total() >> 20 : -1;
            string spec = PcEnvironment.Get("PREPARE_GC");
            if (string.IsNullOrEmpty(spec))
                spec = "manual:" + StepMb(workers);
            Describe = spec;
            Collections = 0; CollectTicks = 0; LowMemory = 0; PeakUsed = 0; warned = false; manual = false; induced = false; sliced = false; note = null; peaks.Clear();
            PcPrepareGc.inducing = inducing; startInducing = false; inducedGrowth = 0;
            int colon = spec.IndexOf(':');
            string kind = colon < 0 ? spec : spec.Substring(0, colon);
            int.TryParse(colon < 0 ? "" : spec.Substring(colon + 1), out int n);
            switch (kind)
            {
                case "slice":
                    sliced = PcMainThread.Run(() =>
                    {
                        oldSlice = GarbageCollector.incrementalTimeSliceNanoseconds;
                        GarbageCollector.incrementalTimeSliceNanoseconds = (ulong)Math.Max(1, n) * 1000000UL;
                        return true;
                    }, false);
                    break;
                case "manual":
                case "induced":
                    growth = (long)Math.Max(16, n > 0 ? n : MinGrowthMb) << 20;
                    manualLater = kind == "manual" && !inducing;
                    manual = kind == "manual" && inducing && SetManual();
                    induced = !manual;
                    Describe = (manual ? "manual:" : "induced:") + (growth >> 20);
                    break;
                case "off":
                    // DIAGNOSTIC (2026-11-28, Android emulator: memory corruption once the workers start): no collections at all
                    // during the conversion - a test of the collector, not a mode to play with (the heap only grows)
                    bool off = PcMainThread.Run(() =>
                    {
                        oldMode = GarbageCollector.GCMode;
                        GarbageCollector.GCMode = GarbageCollector.Mode.Disabled;
                        return GarbageCollector.GCMode == GarbageCollector.Mode.Disabled;
                    }, false);
                    Describe = off ? "off" : "off (not set)";
                    break;
                default:
                    Describe = "default";
                    break;
            }
            UnityEngine.Application.lowMemory += OnLowMemory;
            stop = false;
            watcher = new Thread(Watch) { IsBackground = true, Name = "Lustre prepare GC" };
            watcher.Start();
        }

        static void OnLowMemory() { warned = true; }

        /// <summary>Gives the system back what nothing holds any more: after a stage that took much, before one that counts what is left.</summary>
        public static void HandBack()
        {
            try { GC.Collect(2, GCCollectionMode.Aggressive, true, true); }
            catch (ArgumentException) { GC.Collect(); }                    // (a runtime without the aggressive mode)
#if ENABLE_IL2CPP && !UNITY_EDITOR
            // its collector gives a block back only when it was still free after six more collections (bdwgc allchblk.c, UNMAP_THRESHOLD)
            GC.WaitForPendingFinalizers();
            for (int i = 0; i < 8; i++) GC.Collect();
#endif
        }

        /// <summary>No collections but the watcher's. False where the collector cannot be switched off.</summary>
        static bool SetManual() => PcMainThread.Run(() =>
        {
            oldMode = GarbageCollector.GCMode;
            try { GarbageCollector.GCMode = GarbageCollector.Mode.Manual; }
            catch (InvalidOperationException) { return false; }            // (CoreCLR: "not supported on this platform")
            return GarbageCollector.GCMode == GarbageCollector.Mode.Manual;
        }, false);

        /// <summary>The default step in MB: phones by their RAM (or workers when it is unknown), desktops by workers.</summary>
        static long StepMb(int workers) =>
            mobile && ramMb > 0 ? Math.Max(MobileRamMinMb, Math.Min(MobileRamMaxMb, ramMb / MobileRamDivisor))
            : mobile ? Math.Max(MobileMinGrowthMb, Math.Min(MobileMaxGrowthMb, MobileGrowthMbPerWorker * Math.Max(1, workers)))
            : Math.Max(MinGrowthMb, Math.Min(MaxGrowthMb, GrowthMbPerWorker * Math.Max(1, workers)));

        /// <summary>Induced collections from here on (the conversion starts, with this many workers). The caller has just
        /// collected, so the first comes a step later.</summary>
        public static void Induce(int workers)
        {
            if (inducing) return;
            if (manualLater)
            {
                manualLater = false;
                if (SetManual()) { induced = false; manual = true; Describe = "manual:" + (growth >> 20); }
            }
            if (induced && string.IsNullOrEmpty(PcEnvironment.Get("PREPARE_GC")))      // (the default step follows the workers)
            {
                inducedGrowth = StepMb(workers) << 20;
                Describe = "induced:" + StepMb(workers);
            }
            startInducing = true;
        }

        /// <summary>The machine's RAM (MemTotal), or -1.</summary>
        static long Total()
        {
            try
            {
                foreach (var l in File.ReadLines("/proc/meminfo"))
                    if (l.StartsWith("MemTotal:"))
                        return long.Parse(l.Substring(9).Trim().Split(' ')[0]) * 1024;
            }
            catch (Exception) { }
            return -1;
        }

        /// <summary>Notes the heap's peak; in manual mode collects at every step of growth, and at once when memory runs low.</summary>
        static void Watch()
        {
            long base_ = GC.GetTotalMemory(false), live = 0, step = 0;     // (step: manual mode's, 0 = not worked out yet)
            int tick = 0;
            bool measured = PcMemory.FromSystem;                       // (elsewhere, iOS and macOS, the OS warning only)
            while (!stop)
            {
                Thread.Sleep(5);
                long now = GC.GetTotalMemory(false);
                if (now > PeakUsed) PeakUsed = now;
                string at = note;
                if (at != null && (!peaks.TryGetValue(at, out long p) || now > p)) peaks[at] = now;
                bool low = warned;
                if (!low && measured && ++tick > 0 && tick % 50 == 0)                  // (every quarter second)
                {
                    long left = PcMemory.Available(true);                  // (live figures only)
                    low = left >= 0 && left < LowMemoryLeft;
                }
                if (low)
                {
                    warned = false;
                    LowMemory++;
                    GC.Collect();                                          // (any mode: the conversion's garbage goes first)
                    if (manual || induced && inducing) growth = Math.Max(16L << 20, growth / 2);
                    base_ = GC.GetTotalMemory(false);
                    step = growth;
                    tick = -400;                                           // (checked again in 2 s: a busy machine stays low)
                    continue;
                }
                if (startInducing)
                {
                    startInducing = false; inducing = true;
                    if (inducedGrowth > 0) growth = LowMemory > 0 ? Math.Min(growth, inducedGrowth) : inducedGrowth;   // (a halving stays)
                    base_ = live = now;                                    // (the caller has just collected)
                }
                if (manual && step == 0) step = Step(growth, now, measured ? PcMemory.Available(true) : -1);
                if (!manual && !(induced && inducing) || now - base_ < (induced ? Math.Max(growth, live) : step)) continue;
                long g0 = System.Diagnostics.Stopwatch.GetTimestamp();
                GC.Collect();
                CollectTicks += System.Diagnostics.Stopwatch.GetTimestamp() - g0;
                Collections++;
                base_ = live = GC.GetTotalMemory(false);
                if (manual) step = Step(growth, live, measured ? PcMemory.Available(true) : -1);
            }
        }

        public static void End()
        {
            if (Interlocked.Decrement(ref depth) != 0) return;
            if (watcher != null) { stop = true; watcher.Join(); watcher = null; }
            UnityEngine.Application.lowMemory -= OnLowMemory;
            GC.Collect();                                                  // play starts on a clean heap
            string kind = Describe.Split(':')[0];
            // play's settings back; a main thread that did not answer in time gets them at its next pump (never left changed)
            if (manual || Describe == "off")
            {
                var mode = oldMode;
                if (!PcMainThread.Run(() => { GarbageCollector.GCMode = mode; return true; }, false))
                    PcMainThread.Post(() => GarbageCollector.GCMode = mode);
            }
            else if (kind == "slice" && sliced)
            {
                ulong slice = oldSlice;
                if (!PcMainThread.Run(() => { GarbageCollector.incrementalTimeSliceNanoseconds = slice; return true; }, false))
                    PcMainThread.Post(() => GarbageCollector.incrementalTimeSliceNanoseconds = slice);
            }
            string play = PcMainThread.Run(() =>
                GarbageCollector.GCMode + $", heap reserved {UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() >> 20} MB, " +
                $"used {UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() >> 20} MB", "(main thread busy)");
            UnityEngine.Debug.Log("[PcPrepareGc] " + Summary() + "; play's collector again: " + play);
            if (PcEnvironment.Get("PREPARE_GC_PEAKS") == "1")     // (with LUSTRE_PREPARE_WORKERS=1: each bundle's own)
            {
                var top = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, long>>(peaks);
                top.Sort((x, y) => y.Value.CompareTo(x.Value));
                var sb = new System.Text.StringBuilder("[PcPrepareGc] managed heap peaks by the bundle started last:");
                for (int i = 0; i < Math.Min(25, top.Count); i++) sb.Append($"\n  {top[i].Value >> 20,6} MB  {top[i].Key}");
                UnityEngine.Debug.Log(sb.ToString());
            }
        }

        public static string Summary() =>
            $"prepare GC {Describe}" + (manual || induced ? $", {Collections} full collections ({CollectTicks / (double)System.Diagnostics.Stopwatch.Frequency:F1} s)" : "") +
            $", managed heap peak {PeakUsed >> 20} MB" + (LowMemory > 0 ? $", {LowMemory} low-memory collections" : "");
    }
}
