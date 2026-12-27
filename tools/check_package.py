#!/usr/bin/env python3
"""Checks a finished Lustre package on the system it is for: what lies in it, and that the program starts there.

  python tools/check_package.py <Lustre-....tar.gz | .AppImage | .zip> [--sums SHA256SUMS] [--no-start]

No game is needed. The program is started three times without a window: --help, --prepare without a game, and --prepare with an empty
folder instead of one. The answers show that Unity, .NET and Lustre's own code run on this system. That the game runs is NOT shown.
"""
import argparse
import hashlib
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys
import tarfile
import tempfile
import zipfile

SYSTEM = {"Linux": "linux64", "Windows": "win64", "Darwin": "macos"}[platform.system()]
PROGRAM = {"linux64": "Lustre", "win64": "Lustre.exe", "macos": "Lustre.app/Contents/MacOS/Lustre"}[SYSTEM]
GAME_FILES = (".lustre", ".nso", ".npdm", ".nca", ".nsp", ".xci", ".bnk", ".wem", ".pck", ".nup")      # (never in a package)
WAIT = 300


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for part in iter(lambda: f.read(1 << 20), b""):
            h.update(part)
    return h.hexdigest()


def names(archive):
    if archive.name.endswith(".zip"):
        with zipfile.ZipFile(archive) as z:
            return z.namelist()
    if archive.name.endswith(".AppImage"):                        # (it can unpack itself)
        with tempfile.TemporaryDirectory() as temp:
            subprocess.run([str(copied(archive, temp)), "--appimage-extract"], cwd=temp, check=True, stdout=subprocess.DEVNULL)
            package = Path(temp) / "squashfs-root"
            return [p.relative_to(package).as_posix() for p in package.rglob("*")]
    with tarfile.open(archive) as t:
        return t.getnames()


def copied(program, folder):
    """A downloaded AppImage does not say yet that it is a program."""
    to = Path(folder) / program.name
    shutil.copyfile(program, to)
    to.chmod(0o755)
    return to


def problems(entries):
    """What must not be in a package, as lines."""
    out = []
    for n in entries:
        parts = n.replace("\\", "/").split("/")
        if n.startswith(("/", "\\")) or ".." in parts or ":" in parts[0]:
            out.append("leaves its folder: " + n)
        if n.lower().endswith(GAME_FILES):
            out.append("a game file: " + n)
        if parts[-1] == "NOT_FOR_RELEASE.txt":
            out.append("marked as a test package: " + n)
    return out


def launcher_file(entries):
    """recomplauncher.json where RecompLauncher looks for it: at the top, or in the one folder that is there."""
    files = [n.rstrip("/").removeprefix("./") for n in entries]
    tops = {n.split("/")[0] for n in files} - {"", "."}
    top = tops.pop() + "/" if len(tops) == 1 else ""
    return [n for n in files if n.count("/") <= 1 and n.split("/")[-1] == "recomplauncher.json"] == [top + "recomplauncher.json"]


def unpack(archive, to):
    if SYSTEM == "macos":                                         # (as the Finder does: keeps which files are programs)
        subprocess.run(["ditto", "-x", "-k", str(archive), str(to)], check=True)
    elif archive.name.endswith(".zip"):
        with zipfile.ZipFile(archive) as z:
            z.extractall(to)
    else:
        with tarfile.open(archive) as t:
            t.extractall(to, filter="data")


def start(program, user, *args):
    command = [str(program), "-batchmode", "-nographics", "--user-dir", str(user), *args]
    run = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=WAIT)
    return run.returncode, run.stdout + run.stderr


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("archive", type=Path)
    parser.add_argument("--sums", type=Path, help="a SHA256SUMS file that must name this package")
    parser.add_argument("--no-start", action="store_true", help="only look at the files")
    a = parser.parse_args()
    failed = []

    def check(ok, what):
        print(("PASS " if ok else "FAIL ") + what, flush=True)
        if not ok:
            failed.append(what)

    if a.sums:
        said = dict(reversed(line.split(maxsplit=1)) for line in a.sums.read_text(encoding="utf-8").splitlines() if line.strip())
        said = {k.lstrip("*").strip(): v for k, v in said.items()}
        check(said.get(a.archive.name) == sha256(a.archive), "the checksum in " + a.sums.name)
    entries = names(a.archive)
    bad = problems(entries)
    check(not bad, "%d entries, nothing that does not belong there" % len(entries) + "".join("\n     " + b for b in bad[:20]))
    check(launcher_file(entries), "recomplauncher.json at the top")
    if a.no_start or bad:
        raise SystemExit(1 if failed else 0)

    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as temp:
        out, user = Path(temp) / "package", Path(temp) / "user"
        out.mkdir()
        user.mkdir()
        if a.archive.name.endswith(".AppImage"):
            image = copied(a.archive, out)
        else:
            image = None
            unpack(a.archive, out)
        found = [image] if image else [p for p in (out / PROGRAM, *(d / PROGRAM for d in out.iterdir() if d.is_dir())) if p.is_file()]
        check(len(found) == 1, "one program for this system (%s)" % PROGRAM)
        if len(found) != 1:
            raise SystemExit(1)
        program = found[0]
        if SYSTEM == "macos":
            app = program.parents[2]
            run = subprocess.run(["codesign", "--verify", "--deep", "--strict", "--verbose=2", str(app)], capture_output=True, text=True)
            check(run.returncode == 0, "the app's seal is whole (codesign)" + ("" if run.returncode == 0 else "\n" + run.stderr))
        empty = Path(temp) / "not a game"
        (empty / "exefs").mkdir(parents=True)
        (empty / "romfs").mkdir()
        for what, args, wanted in (("--help", ("--help",), 0), ("--prepare without a game", ("--prepare",), 2),
                                   ("--prepare with an empty folder", ("--prepare", "--dump", str(empty)), 2)):
            try:
                code, text = start(program, user, *args)
            except subprocess.TimeoutExpired as e:
                code, text = "none after %d s" % WAIT, str(e.stdout or "")
            check(code == wanted, "%s: exit code %s (%d expected)" % (what, code, wanted))
            if code != wanted:
                print(text[-4000:])
        for log in sorted(user.glob("logs/*.log")):
            text = log.read_text(encoding="utf-8", errors="replace")
            print("--- %s, last lines" % log.name)
            print("\n".join(text.splitlines()[-25:]))
        check(any(user.glob("logs/*.log")), "it wrote its log")
        if image:
            check((out / "Lustre" / "program" / "Lustre.x86_64").is_file(), "its folder lies beside it")
    raise SystemExit(1 if failed else 0)


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    os.environ.setdefault("PYTHONUTF8", "1")
    main()
