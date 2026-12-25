"""Build the included all-mip Crunch decoder locally on Linux; use the bundled executable on Windows."""
import hashlib
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys
import tempfile

SOURCE = Path(__file__).resolve().parents[1] / "bin/crunch_src"
FILES = ("crn_levels.cpp", "crn_decomp.h", "crn_defs.h", "crnlib.h")


def fingerprint():
    digest = hashlib.sha256((sys.platform + ":" + platform.machine()).encode())
    for name in FILES:
        digest.update(name.encode())
        digest.update((SOURCE / name).read_bytes())
    return digest.hexdigest()


def ready(output):
    output = Path(output)
    try:
        with output.open("rb") as stream:
            magic = stream.read(4)
        if sys.platform == "win32":
            return magic.startswith(b"MZ")
        return magic == b"\x7fELF" and os.access(output, os.X_OK) \
            and output.with_suffix(".sha256").read_text().strip() == fingerprint()
    except (OSError, ValueError):
        return False


def requirements(output):
    """Read-only preflight: fail before the expensive export when no local compiler/decoder is available."""
    if ready(output):
        return "Crunch decoder ready"
    if sys.platform == "win32":
        raise RuntimeError("Crunch decoder missing or invalid: " + str(output))
    if not sys.platform.startswith("linux"):
        raise RuntimeError("Local Crunch decoder setup is supported on Windows and Linux")
    try:
        fingerprint()
    except OSError as error:
        raise RuntimeError("Included Crunch decoder sources are missing: " + str(error)) from error
    compiler = shutil.which("g++") or shutil.which("clang++") or shutil.which("c++")
    if not compiler:
        raise RuntimeError("Linux texture setup needs a local C++ compiler (g++, clang++ or c++) for the included Crunch decoder")
    return compiler


def ensure(output):
    output = Path(output)
    compiler = requirements(output)
    if ready(output):
        return str(output)
    stamp = fingerprint()
    output.parent.mkdir(parents=True, exist_ok=True)
    # A failed compile must leave the previous decoder and its stamp intact.
    with tempfile.TemporaryDirectory(prefix="crunch-build-", dir=output.parent) as scratch:
        candidate = Path(scratch) / "crn_levels"
        subprocess.run([compiler, "-O2", "-include", "cstdint", str(SOURCE / "crn_levels.cpp"), "-o", str(candidate)], check=True)
        with candidate.open("rb") as stream:
            if stream.read(4) != b"\x7fELF":
                raise RuntimeError("Compiler did not produce a Linux Crunch decoder")
        candidate.chmod(0o755)
        stamp_file = Path(scratch) / "source.sha256"
        stamp_file.write_text(stamp + "\n", encoding="ascii")
        os.replace(candidate, output)
        os.replace(stamp_file, output.with_suffix(".sha256"))
    print("Built local Crunch decoder: " + str(output), flush=True)
    return str(output)
