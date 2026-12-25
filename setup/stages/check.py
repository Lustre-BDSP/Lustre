#!/usr/bin/env python3
"""Stage check: everything the setup needs, verified before anything is written.

Fails (exit 1) on: a dump that is not BDSP v1.3.0 (fingerprints of three files), no Unity editor of the project's version (ProjectSettings/ProjectVersion.txt), no Wwise 2019.2.5 integration,
no AssetRipper, missing Python packages, not enough free disk on the project's drive (and on the work folder's drive, when that is
another one). Warns on low RAM.
"""
import ctypes
import hashlib
import json
import importlib
import os
import shutil
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib"))
import export_provenance  # noqa: E402
import osutil  # noqa: E402
import paths  # noqa: E402
import native_crunch  # noqa: E402

# BDSP v1.3.0 (Switch): sha1, size of files every correct dump has byte-identical
FINGERPRINTS = [
    ("exefs/main", "c99edea638aef0b4a253a74cd3e777ba4770b648", 37895896),
    ("romfs/Data/globalgamemanagers", "761d0eacb7181b42079dabcf92187e2306496c33", 177356),
    ("romfs/Data/StreamingAssets/AssetAssistant/Dpr.bin", "9c8159aa1aed650b9187d74b4e4d93d3174e7102", 5278300),
]
MIN_FREE_GB = 60          # export 23 -> assets ~31, Unity Library ~15-20, D7 work files, margin
MIN_WORK_FREE_GB = 50     # a work folder on another drive: the export (~23) and normalise's staged copy of it, margin
MIN_RAM_GB = 24           # the export needs ~21 GB (AssetRipper, heap capped at 20 GB - ar_export.HEAP_GB); Unity's first import
                          # peaked ~16 GB (atlas build); below this Windows' page file makes up the difference
PY_PACKAGES = ["UnityPy", "numpy", "PIL", "texture2ddecoder"]


def sha1(path):
    h = hashlib.sha1()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def total_ram_gb():
    return osutil.total_ram_gb()


def main():
    bad, warn = [], []
    cfg = paths.CFG
    # dump
    if not paths.DUMP:
        bad.append("no --dump given (the folder holding exefs\\ and romfs\\)")
    else:
        # Mod layers (config "dump_layers": [{"name", "list": <json: path under root -> [size, sha1]>, "root": "romfs/Data/"}]):
        # the dump folder is the base dump with the layers' files placed over it (e.g. Luminescent Platinum 2.2F). Every layer
        # file must be the listed one; a fingerprint file a layer replaces is checked against the layer, not BDSP v1.3.0.
        layered = {}
        for layer in cfg.get("dump_layers") or []:
            try:
                with open(layer["list"], encoding="utf-8") as f:
                    files = json.load(f)
            except (OSError, ValueError, KeyError) as e:
                bad.append("dump layer %s: its file list cannot be read (%s)" % (layer.get("name"), e))
                continue
            wrong = 0
            for rel, (size, want) in files.items():
                try:            # (the dump path as export provenance spells it: "./romfs/Data", "romfs/Data/" are one root)
                    full = (export_provenance.relative(layer.get("root", "romfs/Data/")) /
                            export_provenance.relative(rel)).as_posix()
                except ValueError as e:
                    bad.append("dump layer %s: %s" % (layer.get("name"), e))
                    continue
                p = os.path.join(paths.DUMP, *full.split("/"))
                layered[full] = layer.get("name")
                if not os.path.isfile(p) or os.path.getsize(p) != size or sha1(p) != want:
                    wrong += 1
                    if wrong <= 5:
                        bad.append("dump layer %s: %s is missing or not the listed file" % (layer.get("name"), full))
            print("dump layer %s: %d files, %d wrong" % (layer.get("name"), len(files), wrong))
        for rel, want, size in FINGERPRINTS:
            if rel in layered:
                continue
            p = os.path.join(paths.DUMP, *rel.split("/"))
            if not os.path.isfile(p):
                bad.append("dump: %s is missing (expected <dump>\\exefs\\main and <dump>\\romfs\\Data\\...)" % rel)
            elif os.path.getsize(p) != size or sha1(p) != want:
                bad.append("dump: %s is not the BDSP v1.3.0 file (a different game version or a damaged dump)" % rel)
        print("dump: %s" % paths.DUMP)
    # Unity
    unity = cfg.get("unity")
    if not unity or not os.path.isfile(unity):
        bad.append("Unity %s: the editor (Unity.exe / Editor/Unity) not found (--unity <...\\%s\\Editor\\Unity.exe>)"
                   % (paths.UNITY_VERSION, paths.UNITY_VERSION))
    elif paths.UNITY_VERSION and paths.UNITY_VERSION not in unity:
        # (paths.unity() refuses it in every later stage)
        bad.append("Unity path does not name %s (the project's version): %s - run setup.py --unity <the %s editor>"
                   % (paths.UNITY_VERSION, unity, paths.UNITY_VERSION))
    else:
        print("unity: %s" % unity)
    # Wwise integration (the Launcher's Integrate step into any Unity project)
    w = cfg.get("wwise")
    ver = os.path.join(w, "Assets", "Wwise", "Version.txt") if w else None
    if not ver or not os.path.isfile(ver):
        bad.append("Wwise: no Unity project with the Launcher's Wwise integration (--wwise <project folder>)")
    elif "2019.2.5 Build 7349" not in open(ver, encoding="utf-8", errors="replace").read():
        bad.append("Wwise: the integration in %s is not Wwise 2019.2.5 Build 7349" % w)
    else:
        print("wwise: %s" % w)
    # AssetRipper
    ar = cfg.get("assetripper")
    if not ar or not os.path.isfile(ar):
        bad.append("AssetRipper 1.3.14: AssetRipper.GUI.Free(.exe) not found (--assetripper)")
    else:
        print("assetripper: %s" % ar)
    # Python packages
    for mod in PY_PACKAGES:
        try:
            importlib.import_module(mod)
        except ImportError:
            bad.append("Python package missing: %s (pip install -r setup/requirements.txt)" % mod)
    # Native texture helper: Linux builds only this small included decoder, not the CoreCLR game, with a local compiler.
    crn = os.path.join(paths.SETUP, "bin", "crn_levels.exe") if sys.platform == "win32" else os.path.join(paths.BIN, "crn_levels")
    try:
        print("texture decoder: " + native_crunch.requirements(crn))
    except RuntimeError as error:
        bad.append(str(error))
    # disk + RAM
    free = shutil.disk_usage(paths.PROJECT).free / 2 ** 30
    need_gb = float(cfg.get("min_free_gb", MIN_FREE_GB))     # config override for partial developer runs only
    if os.path.exists(paths.EXPORT_ASSETS) or os.path.exists(os.path.join(paths.ASSETS, "Texture2D")):
        print("disk: %.1f GB free (a previous run's files are present; not checked against %d GB)" % (free, need_gb))
    elif free < need_gb:
        bad.append("disk: %.1f GB free on the project's drive, %d GB needed" % (free, need_gb))
    else:
        print("disk: %.1f GB free" % free)
    # the export (and normalise's staged copy of it) goes to the work folder: check its drive too when it is another one
    work_root = osutil.disk_root(paths.WORK)
    if os.stat(work_root).st_dev != os.stat(osutil.disk_root(paths.PROJECT)).st_dev:
        work_free = shutil.disk_usage(work_root).free / 2 ** 30
        work_need = float(cfg.get("min_free_gb", MIN_WORK_FREE_GB))
        if os.path.exists(paths.EXPORT_ASSETS):
            print("work drive: %.1f GB free (a previous run's export is present; not checked against %d GB)"
                  % (work_free, work_need))
        elif work_free < work_need:
            bad.append("disk: %.1f GB free on the work folder's drive (%s), %d GB needed" % (work_free, paths.WORK, work_need))
        else:
            print("work drive: %.1f GB free" % work_free)
    ram = total_ram_gb()
    if ram < MIN_RAM_GB:
        sysfree = shutil.disk_usage(osutil.system_root()).free / 2 ** 30
        warn.append("RAM: %.0f GB installed; the asset export needs about 21 GB, so Windows will use its page file (slower). Keep "
                    "the page file system-managed and about 15 GB free on the system drive (now %.0f GB free)" % (ram, sysfree))
    for w_ in warn:
        print("WARNING " + w_)
    for b in bad:
        print("PROBLEM " + b)
    if bad:
        sys.exit(1)
    # the player's switch for the layers' code (Lumi.LumiMode): StreamingAssets/Lustre/layers.txt names the layers; no layers,
    # no file (git ignores StreamingAssets, so the marker stays with this project). Written once the check passed.
    marker = os.path.join(paths.PROJECT, "Assets", "StreamingAssets", "Lustre", "layers.txt")
    names = [layer.get("name", "") for layer in cfg.get("dump_layers") or []]
    if names:
        os.makedirs(os.path.dirname(marker), exist_ok=True)
        with open(marker, "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(names) + "\n")
        print("layers marker: %s" % marker)
    elif os.path.exists(marker):
        os.remove(marker)
    print("check OK")


if __name__ == "__main__":
    main()
