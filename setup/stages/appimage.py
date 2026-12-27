#!/usr/bin/env python3
"""Makes the AppImage of a finished Linux package (setup/appimage/README.md): the same files, in one that can be started.

  python3 setup/stages/appimage.py <Lustre-linux64-....tar.gz>      writes Lustre-linux64-....AppImage beside it
"""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile
import tempfile

ROOT = Path(__file__).resolve().parents[2]
PARTS = ROOT / "setup" / "appimage"
ICON = ROOT / "Assets" / "_Ours" / "Icon" / "icon_256.png"
RUNTIME_SHA256 = "617aa77314d57c8b8e4fae9c3f0b35af7b30d5529cb69e98f64f92510ed98a46"


def make(package):
    package = Path(package).resolve()
    if not package.name.startswith("Lustre-linux64-") or not package.name.endswith(".tar.gz"):
        raise ValueError("a Linux package is needed (Lustre-linux64-....tar.gz), not " + package.name)
    name = package.name[:-len(".tar.gz")]
    runtime = (PARTS / "runtime-x86_64").read_bytes()
    if hashlib.sha256(runtime).hexdigest() != RUNTIME_SHA256:
        raise ValueError("setup/appimage/runtime-x86_64 is not the file this script names")
    squash = shutil.which("mksquashfs")
    if squash is None:
        raise ValueError("mksquashfs is missing (package squashfs-tools)")
    with tempfile.TemporaryDirectory(prefix=".appimage-", dir=package.parent) as temp:
        tree = Path(temp) / "AppDir"
        tree.mkdir()
        with tarfile.open(package) as t:
            t.extractall(temp, filter="data")
        (Path(temp) / name).rename(tree / "package")
        for needed in ("Lustre", "Read me.txt", "program/Lustre.x86_64", "recomplauncher.json"):
            if not (tree / "package" / needed).is_file():
                raise ValueError("%s has no %s" % (package.name, needed))
        shutil.move(tree / "package" / "recomplauncher.json", tree / "recomplauncher.json")            # (RecompLauncher looks for it here)
        shutil.copyfile(PARTS / "AppRun", tree / "AppRun")
        (tree / "AppRun").chmod(0o755)
        shutil.copyfile(PARTS / "lustre.desktop", tree / "lustre.desktop")
        shutil.copyfile(ICON, tree / "lustre.png")
        os.symlink("lustre.png", tree / ".DirIcon")
        (tree / "version").write_text(name + "\n", encoding="utf-8")
        tree.chmod(0o755)
        packed = Path(temp) / "packed"
        # (nobody's name and one date in it, whoever makes it)
        when = str(int(package.stat().st_mtime))
        subprocess.run([squash, str(tree), str(packed), "-root-owned", "-noappend", "-comp", "zstd", "-Xcompression-level", "19", "-b", "1M",
                        "-mkfs-time", when, "-all-time", when, "-no-xattrs", "-no-progress", "-quiet"], check=True)
        done = Path(temp) / "done"
        with open(done, "wb") as out, open(packed, "rb") as data:
            out.write(runtime)
            shutil.copyfileobj(data, out)
        done.chmod(0o755)
        final = package.with_name(name + ".AppImage")
        os.replace(done, final)
    return final


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    try:
        made = make(sys.argv[1])
    except ValueError as e:
        sys.exit("appimage: %s" % e)
    print("appimage OK: %s (%.0f MB)" % (made, made.stat().st_size / 1e6))
