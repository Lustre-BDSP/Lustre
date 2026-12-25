#!/usr/bin/env python3
"""Stage merge: MOVE the normalised export's asset folders into Assets/ (same drive - nothing is copied).

- every top-level entry of <work>/export/ExportedProject/Assets except Scripts/ (scripts come from git);
- an entry that already exists in Assets/ (StreamingAssets/ holds the tracked AK/ marker) is merged one level down;
- nothing in Assets/ is ever overwritten: any clash stops the stage before anything moves - except a folder's .meta the project
  already has (Assets/StreamingAssets.meta is tracked): the project's wins, the export's folder GUID is referenced by nothing;
- then the sound banks: StreamingAssets/Audio/GeneratedSoundBanks/Switch -> .../Windows (the Switch-built banks play in the
  Windows Wwise runtime). Existing Windows banks or a Windows.meta the rename would replace stop the stage before anything
  moves; a run interrupted between the folder and .meta renames finishes the .meta on the next run.

  python -I setup/stages/merge.py [--export <ExportedProject/Assets>]
"""
import argparse
import os
import shutil
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib"))
import osutil  # noqa: E402
import paths  # noqa: E402

SKIP = {"Scripts"}
BANKS = os.path.join("StreamingAssets", "Audio", "GeneratedSoundBanks")


def plan(src_root, dst_root):
    moves, clashes = [], []
    for name in sorted(os.listdir(src_root)):
        if name in SKIP or name in ("Scripts.meta",):
            continue
        s, d = os.path.join(src_root, name), os.path.join(dst_root, name)
        if not os.path.exists(d):
            moves.append((s, d))
        elif os.path.isdir(s) and os.path.isdir(d):
            for sub in sorted(os.listdir(s)):
                ss, dd = os.path.join(s, sub), os.path.join(d, sub)
                if os.path.exists(dd):
                    clashes.append(dd)
                else:
                    moves.append((ss, dd))
        elif name.endswith(".meta") and os.path.isfile(s) and os.path.isfile(d) and folder_meta(d):
            continue                    # the project's own folder meta (the export's copy stays in the export folder)
        else:
            clashes.append(d)
    return moves, clashes


def bank_clashes(src_root, dst_root):
    """What the Switch -> Windows sound-bank rename would meet after the moves, checked before anything moves."""
    def present(name):
        return [os.path.join(root, BANKS, name) for root in (src_root, dst_root) if os.path.lexists(os.path.join(root, BANKS, name))]
    switch = present("Switch")
    if not switch:
        return []
    return present("Windows") + (present("Windows.meta") if present("Switch.meta") else [])


def folder_meta(path):
    with open(path, encoding="utf-8", errors="replace") as f:
        return any(line.strip() == "folderAsset: yes" for line in f)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--export", default=paths.EXPORT_ASSETS)
    a = ap.parse_args()
    src = a.export
    if not os.path.exists(os.path.join(os.path.dirname(os.path.dirname(src)), "NORMALISED")):
        sys.exit("the export is not normalised yet (stage normalise)")
    if not os.path.isdir(src):
        sys.exit("no export at " + src)
    moves, clashes = plan(src, paths.ASSETS)
    if clashes:
        for c in clashes[:20]:
            print("  already in Assets/: " + c)
        sys.exit("%d export entries would overwrite existing files in Assets/ - nothing moved" % len(clashes))
    banks = bank_clashes(src, paths.ASSETS)
    if banks:
        for c in banks:
            print("  sound banks: " + c)
        sys.exit("GeneratedSoundBanks/Switch would replace existing Windows banks or their .meta - nothing moved, resolve by hand")
    if not osutil.same_drive(src, paths.ASSETS):
        print("WARNING: the work folder is on another drive - the export is copied, which needs its size again in free space")
    for s, d in moves:
        shutil.move(s, d)
    print("moved %d entries into Assets/" % len(moves))
    sw, win = os.path.join(paths.ASSETS, BANKS, "Switch"), os.path.join(paths.ASSETS, BANKS, "Windows")
    if os.path.isdir(sw):
        if os.path.lexists(win) or (os.path.lexists(sw + ".meta") and os.path.lexists(win + ".meta")):
            sys.exit("both GeneratedSoundBanks/Switch and /Windows (or their .meta) exist - resolve by hand")
        os.rename(sw, win)
        if os.path.exists(sw + ".meta"):
            os.rename(sw + ".meta", win + ".meta")
        print("sound banks: GeneratedSoundBanks/Switch -> Windows (%d files)" % len(os.listdir(win)))
    elif os.path.isdir(win):
        if os.path.lexists(sw + ".meta") and not os.path.lexists(win + ".meta"):
            os.rename(sw + ".meta", win + ".meta")      # an interrupted run renamed the folder but not yet its .meta
            print("sound banks: finished moving GeneratedSoundBanks/Switch.meta -> Windows.meta")
        elif os.path.lexists(sw + ".meta"):
            print("WARNING: GeneratedSoundBanks/Switch.meta is left over next to Windows.meta - not touched")
        print("sound banks already in GeneratedSoundBanks/Windows")
    else:
        sys.exit("no GeneratedSoundBanks/Switch in the export")
    left = [n for n in os.listdir(src) if n not in SKIP and n != "Scripts.meta"]
    print("left in the export folder: %s" % (", ".join(left) or "nothing but Scripts/"))


if __name__ == "__main__":
    main()
