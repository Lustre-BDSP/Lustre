#!/usr/bin/env python3
"""Run one Unity editor method on this project for the setup, under a watchdog (was tools/import_watchdog.py).

  python -I setup/lib/unity.py --method <Class.Method> [--marker <log text that proves success>] [--quit] [--timeout <min>]

Unity = config key `unity`. Windowed by default (a window opens and closes by itself); config `unity_batchmode: true` adds
-batchmode -nographics (needs a licence that allows it). The editor scripts get BDSP_SETUP_WORK = the setup's work folder.
Every 20 s: free space on the project's drive and on the system drive (Unity's caches), and the memory Windows can still hand out
(RAM + page file - free physical RAM alone is not a floor: on a 16 GB PC paging is normal); below a floor the editor's whole
process tree is stopped. Success = exit code 0, no "Scripts have compiler errors", and the marker in the log when one is given.
Log: <work>/logs/unity_<method>.log.
"""
import argparse
import ctypes
import os
import shutil
import subprocess
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import osutil  # noqa: E402
import paths  # noqa: E402


def memory_gb():
    """(free physical RAM, free commit = what Windows can still hand out from RAM + page file) in GB."""
    return osutil.memory_gb()


def free_ram_gb():
    return memory_gb()[0]


def free_gb(path):
    return shutil.disk_usage(path).free / 2 ** 30


NO_LICENCE = "No valid Unity Editor license found"
STOP_WAIT = 60                                     # seconds for the editor's process tree to go after a stop
LICENCE_RETRIES = 2


def run(method, marker=None, quit_after=False, timeout_min=0, min_disk=3.0, min_sys=1.0, min_commit=3.0, extra=()):
    """Run once; when the editor quits at startup for want of a licence (Unity's licensing client sometimes fails its own
    check for a moment - seen in the dry run between two good runs), wait and try again, then explain what to do."""
    for attempt in range(LICENCE_RETRIES + 1):
        ok, txt, log, stopped = _run_once(method, marker, quit_after, timeout_min, min_disk, min_sys, min_commit, extra)
        if ok or NO_LICENCE not in txt or not stopped:
            # (an editor whose stop was never confirmed may still run: no second one beside it, whatever its log says)
            return ok
        kept = "%s.no_licence_%d" % (log, attempt + 1)
        os.replace(log, kept)
        if attempt < LICENCE_RETRIES:
            print("unity: the editor found no valid licence at startup (log kept as %s) - trying again in 60 s" % kept, flush=True)
            time.sleep(60)
    print("PROBLEM Unity found no valid licence. Open Unity Hub, sign in, and check Preferences > Licenses shows an active "
          "licence (a free Personal licence is enough); then run setup.cmd again.", flush=True)
    return False


def _run_once(method, marker, quit_after, timeout_min, min_disk, min_sys, min_commit, extra=()):
    unity = paths.unity()
    log = paths.work("logs", "unity_%s.log" % method.replace(".", "_"))
    cmd = [unity, "-projectPath", paths.PROJECT, "-logFile", log, "-executeMethod", method]
    if quit_after:
        cmd.append("-quit")
    cmd += list(extra)                               # e.g. -buildTarget Linux64 (build stage, build_target linux64)
    if paths.CFG.get("unity_batchmode"):
        cmd += ["-batchmode"]
        # unity_nographics false = batch mode WITH the GPU (still no window): render textures, shaders and the play test work as
        # in the windowed reference runs. -nographics leaves the editor without a graphics device.
        if paths.CFG.get("unity_nographics", True):
            cmd += ["-nographics"]
        elif sys.platform.startswith("linux"):
            # The Linux editor takes its graphics API from the ACTIVE build target: after a Linux64 build that is Vulkan, and a
            # windowless batch-mode editor on Vulkan dies in the driver at the first back-buffer acquire (Shader.WarmupAllShaders
            # in the play test: vk::SwapChain::AcquireNextImage, SIGSEGV). OpenGL Core, as with the Windows target, works.
            cmd += ["-force-glcore"]
        # Wwise's AkSoundEngineController.Init skips the sound engine under -batchmode / -nographics unless this is passed.
        cmd += ["-wwiseEnableWithNoGraphics"]
    env = dict(os.environ, BDSP_SETUP_WORK=paths.WORK, BDSP_DUMP_DATA=paths.DATA or "")
    proj_drive = osutil.disk_root(paths.PROJECT)
    sys_drive = osutil.system_root()
    t0 = time.time()
    print("unity: %s (log %s)" % (method, log), flush=True)
    time.sleep(3)                                    # never launch right after another editor exited
    p = subprocess.Popen(cmd, env=env, **osutil.popen_kwargs())
    started = time.monotonic()
    last = 0
    reason = None
    try:
        while True:
            # wait for Unity's exit until the next check (or the deadline): limits apply only while it still runs
            step = 20 if not timeout_min else max(0.0, min(20, timeout_min * 60 - (time.monotonic() - started)))
            try:
                p.wait(timeout=step)
                break
            except subprocess.TimeoutExpired:
                pass
            d, s = free_gb(proj_drive), free_gb(sys_drive)
            r, c = memory_gb()
            if d < min_disk:
                reason = "project drive %.1f GB free" % d
            elif s < min_sys:
                reason = "system drive %.1f GB free" % s
            elif c < min_commit:
                reason = "the system is about to run out of memory (%.1f GB of RAM + page file left)" % c
            elif timeout_min and time.monotonic() - started >= timeout_min * 60:
                reason = "timeout %g min" % timeout_min
            if reason:
                print("STOPPING Unity: " + reason, flush=True)
                osutil.kill_tree(p)
                break
            if time.time() - last >= 300:
                last = time.time()
                print("  %5.1f min | project drive %.1f GB free | RAM %.1f GB free | RAM + page file %.1f GB free" % (
                    (time.time() - t0) / 60, d, r, c), flush=True)
    except BaseException:
        # (Ctrl+C or a failed check) the editor runs in its own session: stop the one this run started before giving up
        osutil.kill_tree(p)
        try:
            p.wait(timeout=STOP_WAIT)
        except subprocess.TimeoutExpired:
            print("unity: could not confirm that Unity (pid %d) stopped; close it before running the setup again" % p.pid,
                  flush=True)
        raise
    try:
        rc = p.wait(timeout=STOP_WAIT if reason else None)
    except subprocess.TimeoutExpired:
        rc = None
        print("unity: the watchdog could not confirm that Unity (pid %d) stopped; close it before running the setup again"
              % p.pid, flush=True)
    txt = open(log, encoding="utf-8", errors="replace").read() if os.path.exists(log) else ""
    ok = rc == 0 and not reason and "Scripts have compiler errors" not in txt and (marker is None or marker in txt)
    print("unity: %s exit %s after %.1f min; compiler errors %s; marker %s -> %s" % (
        method, rc, (time.time() - t0) / 60, "Scripts have compiler errors" in txt,
        "-" if marker is None else (marker in txt), "OK" if ok else "FAILED"), flush=True)
    return ok, txt, log, rc is not None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--method", required=True)
    ap.add_argument("--marker")
    ap.add_argument("--quit", action="store_true")
    ap.add_argument("--timeout", type=float, default=0)
    a = ap.parse_args()
    sys.exit(0 if run(a.method, a.marker, a.quit, a.timeout) else 1)


if __name__ == "__main__":
    main()
