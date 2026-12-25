"""Operating-system helpers for the setup stages: the same answers on Windows (the original code paths) and on Linux.

  memory_gb()        (free physical RAM, free commit) in GB - Windows: GlobalMemoryStatusEx; Linux: MemAvailable, and
                     MemAvailable + SwapFree as what the system can still hand out
  total_ram_gb()     installed RAM in GB
  proc_mem_gb(pid)   (peak commit, peak working set, current working set) of one process in GB, or None
  popen_kwargs()     Popen arguments that let kill_tree() stop the whole process tree
  kill_tree(p)       stop a process and everything it started
  disk_root(path)    the path to give shutil.disk_usage for the drive that holds `path`
  system_root()      the drive Unity and the system write their caches to
  same_drive(a, b)   whether a move from a to b is a rename (no copy)
  exe(path)          path of a helper program built from source: <path>.exe on Windows, <path> elsewhere
"""
import ctypes
import os
import signal
import subprocess
import sys

WINDOWS = sys.platform == "win32"


def _win_status():
    class M(ctypes.Structure):
        _fields_ = [("l", ctypes.c_ulong), ("ml", ctypes.c_ulong)] + [(n, ctypes.c_ulonglong) for n in
                                                                       ("t", "a", "tp", "ap", "tv", "av", "x")]
    m = M()
    m.l = ctypes.sizeof(M)
    ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(m))
    return m


def _meminfo():
    out = {}
    with open("/proc/meminfo", encoding="ascii") as f:
        for line in f:
            k, v = line.split(":", 1)
            out[k] = int(v.split()[0]) * 1024           # kB -> bytes
    return out


def memory_gb():
    if WINDOWS:
        m = _win_status()
        return m.a / 2 ** 30, m.ap / 2 ** 30
    mi = _meminfo()
    return mi["MemAvailable"] / 2 ** 30, (mi["MemAvailable"] + _disk_swap_free()) / 2 ** 30


def _disk_swap_free():
    """Free swap on disk-backed devices only: zram swap is compressed RAM, so it is no headroom beyond MemAvailable."""
    free = 0
    try:
        with open("/proc/swaps", encoding="ascii") as f:
            next(f)
            for line in f:
                name, _type, size, used = line.split()[:4]
                if not name.startswith("/dev/zram"):
                    free += (int(size) - int(used)) * 1024
    except (OSError, StopIteration, ValueError):
        pass
    return free


def total_ram_gb():
    if WINDOWS:
        return _win_status().t / 2 ** 30
    return _meminfo()["MemTotal"] / 2 ** 30


def proc_mem_gb(pid):
    if WINDOWS:
        class PMC(ctypes.Structure):
            _fields_ = [("cb", ctypes.c_ulong), ("faults", ctypes.c_ulong)] + [(n, ctypes.c_size_t) for n in
                                                                                ("pws", "ws", "qppp", "qpp", "qpnp", "qnp", "pf",
                                                                                 "ppf")]
        h = ctypes.windll.kernel32.OpenProcess(0x1000, False, pid)        # PROCESS_QUERY_LIMITED_INFORMATION
        if not h:
            return None
        try:
            c = PMC()
            c.cb = ctypes.sizeof(PMC)
            if not ctypes.windll.kernel32.K32GetProcessMemoryInfo(h, ctypes.byref(c), c.cb):
                return None
            return c.ppf / 2 ** 30, c.pws / 2 ** 30, c.ws / 2 ** 30
        finally:
            ctypes.windll.kernel32.CloseHandle(h)
    try:
        st = {}
        with open("/proc/%d/status" % pid, encoding="ascii") as f:
            for line in f:
                k, _, v = line.partition(":")
                if k in ("VmHWM", "VmRSS"):
                    st[k] = int(v.split()[0]) * 1024
    except OSError:
        return None
    if "VmRSS" not in st:
        return None
    # Linux has no per-process "private commit" counter; the peak resident set is the closest measure of what it needed
    return st["VmHWM"] / 2 ** 30, st["VmHWM"] / 2 ** 30, st["VmRSS"] / 2 ** 30


def popen_kwargs():
    return {} if WINDOWS else {"start_new_session": True}


def kill_tree(p):
    if WINDOWS:
        subprocess.run(["taskkill", "/PID", str(p.pid), "/T", "/F"], capture_output=True)
        return
    try:
        os.killpg(os.getpgid(p.pid), signal.SIGKILL)       # the process was started in its own session (popen_kwargs)
    except (ProcessLookupError, PermissionError):
        pass


def disk_root(path):
    if WINDOWS:
        return os.path.splitdrive(os.path.abspath(path))[0] + "\\"
    p = os.path.abspath(path)
    while not os.path.exists(p):
        p = os.path.dirname(p)
    return p


def system_root():
    if WINDOWS:
        return os.environ.get("SystemDrive", "C:") + "\\"
    return os.path.expanduser("~")                        # Unity's caches: ~/.cache/unity3d, ~/.local/share/unity3d


def same_drive(a, b):
    if WINDOWS:
        return os.path.splitdrive(a)[0].lower() == os.path.splitdrive(b)[0].lower()
    return os.stat(disk_root(a)).st_dev == os.stat(disk_root(b)).st_dev


def exe(path):
    return path + ".exe" if WINDOWS else path
