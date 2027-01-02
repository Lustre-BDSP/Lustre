"""Libraries built for Lustre must run on every x86-64 processor, not only on the builder's.

The C++ library a Linux distribution links in statically may itself be built for newer processors: in Lustre 1 to 1.2.0
libffx_vk_linux.so carried AVX-512 that way, and the game ended with "Illegal instruction" at its start on a Steam Deck and every
other processor without it (issue 23). This test disassembles the tracked x86-64 libraries and fails on AVX and AVX-512 registers.
It needs binutils' objdump and is skipped without it.
"""
from concurrent.futures import ThreadPoolExecutor
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import unittest

ROOT = Path(__file__).resolve().parents[2]
NEWER = re.compile(rb"%zmm\d|%ymm\d|%xmm(?:1[6-9]|2\d|3[01])\b|\{%k[1-7]\}")
# Made by others, who ask the processor before they use such code: file names
ASKS_FIRST = {"SDL3.dll", "amd_fidelityfx_loader_vk.dll", "amd_fidelityfx_upscaler_vk.dll"}


def x86_64_code(path):
    """Whether the file is native x86-64 code: an ELF file, or a PE file without .NET code."""
    try:
        with open(path, "rb") as f:
            head = f.read(4096)
    except (OSError, IsADirectoryError):
        return False
    if head[:5] == b"\x7fELF\x02":
        return struct.unpack_from("<H", head, 18)[0] == 62
    if head[:2] == b"MZ" and len(head) >= 64:
        pe = struct.unpack_from("<I", head, 60)[0]
        if pe + 24 + 240 <= len(head) and head[pe:pe + 4] == b"PE\0\0" and struct.unpack_from("<H", head, pe + 4)[0] == 0x8664:
            return struct.unpack_from("<I", head, pe + 24 + 112 + 14 * 8)[0] == 0      # (no CLR header)
    return False


def newer_code(path):
    """The first instructions of the file that not every x86-64 processor has."""
    found = []
    with subprocess.Popen(["objdump", "-d", "--no-show-raw-insn", str(path)], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL) as p:
        for line in p.stdout:
            if len(found) < 3 and NEWER.search(line):
                found.append(line.decode("ascii", "replace").strip())
    if p.returncode:
        raise RuntimeError("objdump could not read " + str(path))
    return found


def tracked():
    names = subprocess.run(["git", "ls-files", "-z"], cwd=ROOT, capture_output=True, check=True).stdout.split(b"\0")
    return [ROOT / os.fsdecode(n) for n in names if n]


@unittest.skipUnless(shutil.which("objdump"), "needs binutils' objdump")
class ProcessorBaseline(unittest.TestCase):
    def test_the_pattern(self):
        for line in (b"vmovdqu8 %zmm0,0x1596c1(%rip)", b"vmovdqu %ymm1,(%rax)", b"vmovdqu64 %xmm17,(%rax)", b"vmovdqu8 %xmm1,(%rax){%k1}"):
            self.assertTrue(NEWER.search(line), line)
        for line in (b"movdqu %xmm15,(%rax)", b"movups %xmm1,0x10(%rax)"):
            self.assertFalse(NEWER.search(line), line)

    def test_tracked_libraries_run_on_every_processor(self):
        files = [p for p in tracked() if p.name not in ASKS_FIRST and x86_64_code(p)]
        self.assertIn("libffx_vk_linux.so", [p.name for p in files])
        with ThreadPoolExecutor(4) as pool:
            bad = {str(p.relative_to(ROOT)): code for p, code in zip(files, pool.map(newer_code, files)) if code}
        self.assertEqual(bad, {}, "built for newer processors than Lustre asks for (native/lustre_fsr4/redist/README.md)")


if __name__ == "__main__":
    unittest.main()
