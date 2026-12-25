"""native/ios_sound_on_mac: the step that marks our own iOS-linked library as a macOS one and signs it again. Needs clang and lld; no
Wwise file, no Apple file."""
import hashlib
import importlib.util
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("ios_sound_build", ROOT / "native/ios_sound_on_mac/build.py")
build = importlib.util.module_from_spec(spec)


@unittest.skipUnless(sys.platform.startswith("linux") and shutil.which("clang") and shutil.which("ld64.lld"), "needs clang and lld, on Linux")
class Marked(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        spec.loader.exec_module(build)
        with tempfile.TemporaryDirectory() as d:
            d = Path(d)
            (d / "a.c").write_text("__attribute__((visibility(\"default\"))) int seven(void) { return 7; }\n")
            subprocess.run(["clang", "-target", "arm64-apple-ios14.0", "-c", str(d / "a.c"), "-o", str(d / "a.o")], check=True)
            subprocess.run(["ld64.lld", "-dylib", "-arch", "arm64", "-platform_version", "ios", "14.0", "14.0", "-adhoc_codesign", "-undefined", "dynamic_lookup",
                            "-install_name", "@rpath/a.dylib", "-o", str(d / "a.dylib"), str(d / "a.o"), *build.stubs(d, "ios")], check=True)
            cls.ios = (d / "a.dylib").read_bytes()
        cls.mac = build.to_macos(cls.ios)

    def marks(self, data):
        return [struct.unpack_from("<2I", data, at + 8) for at, command, _ in build.macsign.commands(data) if command == build.LC_BUILD_VERSION]

    def test_only_the_mark_and_the_signature_change(self):
        self.assertEqual(self.marks(self.ios), [(2, 14 << 16)])
        self.assertEqual(self.marks(self.mac), [(1, 12 << 16)])
        start = next(struct.unpack_from("<I", self.mac, at + 8)[0] for at, c, _ in build.macsign.commands(self.mac) if c == build.macsign.LC_CODE_SIGNATURE)
        changed = [i for i in range(start) if self.ios[i] != self.mac[i]]
        self.assertTrue(changed and len(changed) <= 12 and max(changed) - min(changed) < 12, changed)

    def test_every_page_hash_is_right(self):
        data = self.mac
        blob = next(struct.unpack_from("<I", data, at + 8)[0] for at, c, _ in build.macsign.commands(data) if c == build.macsign.LC_CODE_SIGNATURE)
        directory = blob + struct.unpack_from(">I", data, blob + 16)[0]
        hashes, count, limit = (struct.unpack_from(">I", data, directory + o)[0] for o in (16, 28, 32))
        page = 1 << data[directory + 39]
        self.assertEqual(limit, blob)
        for i in range(count):
            at = directory + hashes + 32 * i
            self.assertEqual(data[at:at + 32], hashlib.sha256(data[i * page:min((i + 1) * page, limit)]).digest())

    def test_refuses_anything_else(self):
        with self.assertRaises(ValueError):
            build.to_macos(self.mac)                             # (a macOS library already)
        with self.assertRaises(ValueError):
            build.to_macos(b"\x7fELF" + bytes(64))


if __name__ == "__main__":
    unittest.main()
