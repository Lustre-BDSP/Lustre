using System;
using System.IO;
using System.Runtime.InteropServices;

namespace PcPlatform
{
    /// <summary>The memory this process can still use, for sizing the first start's workers (PcPrepare.Target) and its
    /// collector (PcPrepareGc). Total RAM says little: other programs share it, and a container or a systemd scope may cap the
    /// process far below it. So this is the least of:
    ///   - what the system has available: MemAvailable (Linux, Android), the available physical memory (Windows),
    ///     the free, purgeable and file-backed pages (macOS);
    ///   - what each memory cgroup around the process leaves: its limit minus what it uses without the page cache (cgroup v2
    ///     memory.max / memory.current / memory.stat, v1 memory.limit_in_bytes / memory.usage_in_bytes / memory.stat). The
    ///     page cache is left out because the kernel reclaims it under the limit: the conversion reads and writes gigabytes,
    ///     and memory.current alone would soon say the cgroup is full.
    ///   - what iOS still allows this app before it ends it (os_proc_available_memory, native/ios_app).
    /// Elsewhere the runtime's own view, which knows container limits too.</summary>
    public static class PcMemory
    {
        /// <summary>Bytes still available to this process; -1 when nothing tells.</summary>
        public static long Available() => Available(false);

        /// <summary>liveOnly: the system's current figure only, -1 when it cannot be read (no fallback to the runtime's view as of
        /// its last collection: a watcher polling it would act on a stale number).</summary>
        public static long Available(bool liveOnly)
        {
            long best = -1;
            void Take(long v) { if (v >= 0 && (best < 0 || v < best)) best = v; }
            if (HasMemInfo)
            {
                try { Take(MemInfo("MemAvailable:")); } catch (Exception) { }
                try { Take(CgroupLeft()); } catch (Exception) { }
            }
            else if (IsWindows)
                try { Take(WindowsAvailable()); } catch (Exception) { }
            else if (IsMac)
                try { Take(MacAvailable()); } catch (Exception) { }
#if UNITY_IOS && !UNITY_EDITOR
            Take(lustre_phone_memory(1));
#endif
            if (best < 0 && !liveOnly)
                try
                {
                    var gc = GC.GetGCMemoryInfo();                    // (as of the last collection)
                    if (gc.TotalAvailableMemoryBytes > 0) Take(Math.Max(0, gc.TotalAvailableMemoryBytes - gc.MemoryLoadBytes));
                }
                catch (Exception) { }                                 // (a runtime without it)
            return best;
        }

        /// <summary>Whether Available() reads the system's own current figure (Linux, Android, Windows, macOS) rather than the
        /// runtime's view as of its last collection, which is too stale to watch.</summary>
#if UNITY_IOS && !UNITY_EDITOR
        public static bool FromSystem => true;
        [DllImport("__Internal")] static extern long lustre_phone_memory(int what);
#else
        public static bool FromSystem => HasMemInfo || IsWindows || IsMac;
#endif

        /// <summary>What this process holds, in bytes; -1 where the system does not tell.</summary>
        public struct Use
        {
            /// <summary>Its own memory, which nobody can take back: what iOS counts against the app (phys_footprint); on Linux and Android the
            /// anonymous and shared memory with what lies in swap. Files that are only mapped are not in it.</summary>
            public long Used;
            /// <summary>The most of Used in the process's whole life, as the system noted it (iOS only).</summary>
            public long Most;
            /// <summary>Linux and Android: everything in RAM (RSS) | of that anonymous | of that files | in swap (Android's zram).</summary>
            public long Resident, Anonymous, Files, Swap;
        }

        /// <summary>What this process holds now. Quick enough to ask many times a second.</summary>
        public static Use Now()
        {
            var u = new Use { Used = -1, Most = -1, Resident = -1, Anonymous = -1, Files = -1, Swap = -1 };
#if UNITY_IOS && !UNITY_EDITOR
            u.Used = lustre_phone_memory(0); u.Most = lustre_phone_memory(2);
#else
            if (!HasMemInfo) return u;
            lock (statusText)
            {
                int n;
                try
                {
                    status ??= new FileStream("/proc/self/status", FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1);
                    status.Position = 0;
                    n = status.Read(statusText, 0, statusText.Length);
                }
                catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { return u; }
                u.Resident = Field(n, "VmRSS:"); u.Anonymous = Field(n, "RssAnon:"); u.Files = Field(n, "RssFile:"); u.Swap = Field(n, "VmSwap:");
                if (u.Anonymous >= 0) u.Used = u.Anonymous + Math.Max(0, Field(n, "RssShmem:")) + Math.Max(0, u.Swap);
            }
#endif
            return u;
        }

        /// <summary>This process's share of the memory it has together with others (PSS), or -1. Linux and Android; it looks at every page, so
        /// not many times a second.</summary>
        public static long Share()
        {
            if (!HasMemInfo) return -1;
            try
            {
                foreach (var l in File.ReadLines("/proc/self/smaps_rollup"))
                    if (l.StartsWith("Pss:", StringComparison.Ordinal)) return long.Parse(l.Substring(4).Trim().Split(' ')[0]) * 1024;
            }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { }
            return -1;
        }

        /// <summary>All swap of the system and what is free of it, or -1.</summary>
        public static (long all, long free) Swap()
        {
            if (!HasMemInfo) return (-1, -1);
            try { return (MemInfo("SwapTotal:"), MemInfo("SwapFree:")); } catch (Exception) { return (-1, -1); }
        }

        static FileStream status;                                        // (kept open: it is read many times a second while converting)
        static readonly byte[] statusText = new byte[8192];

        // a "Name:   123 kB" line of statusText in bytes, or -1
        static long Field(int length, string name)
        {
            for (int at = 0; at + name.Length < length; at++)
            {
                int i = 0;
                while (i < name.Length && statusText[at + i] == name[i]) i++;
                if (i == name.Length)
                {
                    long v = 0;
                    for (at += i; at < length && statusText[at] != '\n'; at++) if (statusText[at] >= '0' && statusText[at] <= '9') v = v * 10 + statusText[at] - '0';
                    return v * 1024;
                }
                while (at < length && statusText[at] != '\n') at++;
            }
            return -1;
        }

        static readonly bool HasMemInfo = File.Exists("/proc/meminfo");
        static readonly bool IsWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        static readonly bool IsMac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);

        /// <summary>The tightest memory cgroup limit around this process in bytes; -1 without one (or off Linux).</summary>
        public static long Limit()
        {
            long best = -1;
            try { foreach (var (limit, _) in Cgroups()) if (best < 0 || limit < best) best = limit; }
            catch (Exception) { }
            return best;
        }

        /// <summary>A line of /proc/meminfo in bytes, or -1.</summary>
        static long MemInfo(string key)
        {
            foreach (var l in File.ReadLines("/proc/meminfo"))
                if (l.StartsWith(key, StringComparison.Ordinal))
                    return long.Parse(l.Substring(key.Length).Trim().Split(' ')[0]) * 1024;
            return -1;
        }

        /// <summary>The least that any limited cgroup around this process leaves, or -1.</summary>
        static long CgroupLeft()
        {
            long best = -1;
            foreach (var (limit, used) in Cgroups())
            {
                if (used < 0) continue;                                   // (a limit without a usage sample)
                long left = Math.Max(0, limit - used);
                if (best < 0 || left < best) best = left;
            }
            return best;
        }

        /// <summary>(limit, use without the page cache) of each memory cgroup from this process's up to the root that has a limit;
        /// use is -1 when that level's usage cannot be read. A level that cannot be read is skipped, not the others.</summary>
        static System.Collections.Generic.List<(long limit, long used)> Cgroups()
        {
            var found = new System.Collections.Generic.List<(long, long)>();
            if (!File.Exists("/proc/self/cgroup")) return found;
            foreach (var line in File.ReadAllLines("/proc/self/cgroup"))
            {
                var parts = line.Split(new[] { ':' }, 3);
                if (parts.Length < 3) continue;
                bool v2 = parts[0] == "0" && parts[1] == "";
                bool v1 = !v2 && Array.IndexOf(parts[1].Split(','), "memory") >= 0;
                if (!v1 && !v2) continue;
                string mount = v2 ? "/sys/fs/cgroup" : "/sys/fs/cgroup/memory";
                if (!Directory.Exists(mount)) continue;
                string rel = parts[2].Trim();
                for (string dir = mount + (rel == "/" ? "" : rel); dir.Length >= mount.Length; dir = Path.GetDirectoryName(dir))
                {
                    long limit = -1;
                    try { limit = Number(Path.Combine(dir, v2 ? "memory.max" : "memory.limit_in_bytes")); } catch (Exception) { }
                    if (limit > 0 && limit < (1L << 60))              // (v1 says "no limit" with a huge number, v2 with "max")
                    {
                        long current = -1, cache = -1, shmem = -1;
                        try { current = Number(Path.Combine(dir, v2 ? "memory.current" : "memory.usage_in_bytes")); } catch (Exception) { }
                        if (current >= 0)
                            try
                            {
                                cache = Stat(Path.Combine(dir, "memory.stat"), v2 ? "file" : "total_cache");
                                shmem = Stat(Path.Combine(dir, "memory.stat"), v2 ? "shmem" : "total_shmem");
                            }
                            catch (Exception) { cache = -1; shmem = -1; }   // (the usage as it is, page cache included)
                        found.Add((limit, current < 0 ? -1 : Math.Max(0, current - Math.Max(0, cache - Math.Max(0, shmem)))));
                    }
                    if (dir.Length == mount.Length) break;
                }
            }
            return found;
        }

        static long Number(string file)
        {
            if (!File.Exists(file)) return -1;
            string s = File.ReadAllText(file).Trim();
            return long.TryParse(s, out long v) ? v : -1;              // ("max": no limit)
        }

        static long Stat(string file, string key)
        {
            if (!File.Exists(file)) return -1;
            foreach (var l in File.ReadLines(file))
                if (l.Length > key.Length && l[key.Length] == ' ' && l.StartsWith(key, StringComparison.Ordinal))
                    return long.TryParse(l.Substring(key.Length + 1).Trim(), out long v) ? v : -1;
            return -1;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MemoryStatusEx
        {
            public uint Length, MemoryLoad;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
        }

        // <mach/host_info.h>, <mach/vm_statistics.h>: host_statistics64(HOST_VM_INFO64) fills a vm_statistics64 of `count` 32-bit
        // words (the kernel writes no more than asked for and says how many it wrote). The words used here: 0 free (speculative
        // pages included), 22 purgeable, 23 speculative, 34 external = file-backed.
        const int HostVmInfo64 = 4, VmInfo64Words = 38, FreeWord = 0, PurgeableWord = 22, SpeculativeWord = 23, ExternalWord = 34;
        [DllImport("libSystem.dylib")] static extern uint mach_host_self();
        [DllImport("libSystem.dylib")] static extern int host_page_size(uint host, out UIntPtr bytes);
        [DllImport("libSystem.dylib")] static extern int host_statistics64(uint host, int flavor, [Out] uint[] words, ref uint count);

        /// <summary>macOS gives no "available" figure: the free pages plus those it gives up without writing to swap (purgeable,
        /// file-backed). Not run on a Mac yet.</summary>
        static long MacAvailable()
        {
            uint host = mach_host_self(), count = VmInfo64Words;
            var w = new uint[VmInfo64Words];
            if (host_page_size(host, out UIntPtr page) != 0 || host_statistics64(host, HostVmInfo64, w, ref count) != 0) return -1;
            return count > ExternalWord ? MacAvailable(w, (long)page.ToUInt64()) : -1;
        }

        /// <summary>(speculative pages are file-backed and in the free count: counted once)</summary>
        internal static long MacAvailable(uint[] words, long pageBytes) =>
            Math.Max(0L, (long)words[FreeWord] - words[SpeculativeWord] + words[PurgeableWord] + words[ExternalWord]) * pageBytes;

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

        static long WindowsAvailable()
        {
            var s = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            return GlobalMemoryStatusEx(ref s) ? (long)Math.Min(s.AvailPhys, long.MaxValue) : -1;
        }
    }
}
