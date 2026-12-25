"""Committed binaries must not name the machine they were built on.

A compiler writes source and debug-file paths into what it builds (a .NET assembly's PDB path, a native library's source
paths) unless the build maps them (`<PathMap>`, `-ffile-prefix-map`). Such a path names the builder's disk and login, and
release.py refuses the file. This test reads every tracked file that starts like an executable (ELF, PE, Mach-O), whatever
its name, and fails on a home or removable-media path, or on this machine's login or home folder.
"""
import getpass
import hashlib
import os
from pathlib import Path
import subprocess
import unittest

ROOT = Path(__file__).resolve().parents[2]
MAGIC = (b"\x7fELF", b"MZ", b"\xcf\xfa\xed\xfe", b"\xce\xfa\xed\xfe", b"\xca\xfe\xba\xbe", b"\xfe\xed\xfa\xcf")
MARKERS = ["/" + "run/media/", "/" + "home/", "/" + "Users/", "C:\\" + "Users\\", "C:/" + "Users/"]   # (from parts: see private_refs)
# Third-party files as their upstream ships them, naming the upstream author's machine, never part of a release: path ->
# sha256 (a changed file is checked again). HybridCLR's MonoHookUtils is an Editor-only macOS plugin built on its author's Mac.
UPSTREAM = {
    "Packages/com.code-philosophy.hybridclr/Editor/3rds/UnityHook/Plugins/x86_64/libMonoHookUtils_OSX.dylib": "d39f3eb28b09e218e680610f4eb27e032b6874f75a2109f510cb25bdd80e6a9f",
}


def markers():
    found = list(MARKERS)
    try:
        login = getpass.getuser()
    except Exception:
        login = ""
    if len(login) >= 4:
        found.append(login)
    home = os.path.expanduser("~")
    if home not in ("~", "/", "/root") and len(home) > 4:
        found.append(home)
    out = []
    for m in found:
        out.append(m.encode("utf-8"))
        out.append(m.encode("utf-16-le"))       # (.NET string literals)
    return out


def tracked_binaries():
    names = subprocess.run(["git", "ls-files", "-z"], cwd=ROOT, capture_output=True, check=True).stdout.split(b"\0")
    for n in names:
        if not n:
            continue
        p = ROOT / os.fsdecode(n)
        try:
            with open(p, "rb") as f:
                head = f.read(4)
        except (OSError, IsADirectoryError):
            continue
        if any(head.startswith(m) for m in MAGIC):
            yield p


def leaks(data, wanted):
    return sorted({m.decode("utf-8", "replace").replace("\0", "") for m in wanted if m in data})


class BinaryBuildPathsTest(unittest.TestCase):
    def test_no_build_machine_paths(self):
        wanted = markers()
        bad = []
        count = 0
        for p in tracked_binaries():
            count += 1
            data = p.read_bytes()
            if UPSTREAM.get(p.relative_to(ROOT).as_posix()) == hashlib.sha256(data).hexdigest():
                continue
            hit = leaks(data, wanted)
            if hit:
                bad.append("%s: %s" % (p.relative_to(ROOT), ", ".join(hit)))
        self.assertGreater(count, 0, "no tracked binaries found (is this a git checkout?)")
        self.assertEqual(bad, [], "committed binaries name a build machine; rebuild them with the paths mapped:\n  " + "\n  ".join(bad))

    def test_markers_are_found(self):
        # the fixed markers only (this machine's login could be any word, e.g. one inside the mapped path below)
        wanted = [m.encode(e) for m in MARKERS for e in ("utf-8", "utf-16-le")]
        self.assertTrue(leaks(("x" + MARKERS[1] + "someone/obj/a.pdb").encode() + b"\0", wanted))
        self.assertTrue(leaks((MARKERS[3] + "a\\b.pdb").encode("utf-16-le"), wanted))
        self.assertFalse(leaks(b"/_/source/Translator.cs", wanted))


if __name__ == "__main__":
    unittest.main()
