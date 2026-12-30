"""The Kraken decoder (native/kraken): the committed libraries are the pinned builds of the committed source, offer its one function only, and a player, package or app
without exactly them is refused."""
import hashlib
import json
from pathlib import Path
import re
import shutil
import struct
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "setup/lib"))
import kraken  # noqa: E402

PINS = json.loads((ROOT / "setup/data/kraken.json").read_text(encoding="utf-8"))
TARGETS = ("linux64", "win64", "macos", "android", "android-x86_64", "ios")


class KrakenTests(unittest.TestCase):
    def test_the_committed_files_are_the_pinned_ones(self):
        self.assertEqual(set(PINS["files"]), set(TARGETS))
        for target, entry in PINS["files"].items():
            with self.subTest(target):
                data = (ROOT / entry["path"]).read_bytes()
                self.assertEqual((len(data), hashlib.sha256(data).hexdigest()), (entry["size"], entry["sha256"]))
                self.assertIn(b"lustre_kraken", data)
                self.assertTrue((ROOT / (entry["path"] + ".meta")).is_file())
        # a changed source needs new libraries (native/kraken/build.py)
        for name, digest in PINS["source"].items():
            self.assertEqual(hashlib.sha256((ROOT / "native/kraken" / name).read_bytes()).hexdigest(), digest, name)

    def test_which_system_each_file_is_for(self):
        def data(target):
            return (ROOT / PINS["files"][target]["path"]).read_bytes()
        for target, machine in (("linux64", 62), ("android", 183), ("android-x86_64", 62)):
            self.assertEqual((data(target)[:6], struct.unpack_from("<HH", data(target), 16)), (b"\x7fELF\2\1", (3, machine)), target)
        for target in ("android", "android-x86_64"):
            at, n = struct.unpack_from("<Q", data(target), 32)[0], struct.unpack_from("<H", data(target), 56)[0]
            loaded = [struct.unpack_from("<Q", data(target), at + 56 * i + 48)[0] for i in range(n) if struct.unpack_from("<I", data(target), at + 56 * i)[0] == 1]
            self.assertGreaterEqual(min(loaded), 16384)
        self.assertEqual(data("win64")[:2], b"MZ")
        self.assertEqual(struct.unpack_from(">IIIIIIIIIIII", data("macos"))[0:2], (0xCAFEBABE, 2))
        self.assertEqual({struct.unpack_from(">I", data("macos"), 8 + 20 * i)[0] for i in range(2)}, {0x0100000C, 0x01000007})
        self.assertEqual(data("ios")[:8], b"!<arch>\n")

    def test_a_player_carries_exactly_it(self):
        for target in ("linux64", "win64", "ios"):
            path = ROOT / PINS["files"][target]["path"]
            with self.subTest(target), tempfile.TemporaryDirectory() as t:
                self.assertIn("no " + path.name, kraken.problem(t, target))
                inside = Path(t, "Lustre_Data", "Plugins", path.name)
                inside.parent.mkdir(parents=True)
                shutil.copyfile(path, inside)
                self.assertIsNone(kraken.problem(t, target))
                shutil.copyfile(path, Path(t, path.name))
                self.assertIn("more than one", kraken.problem(t, target))
                Path(t, path.name).unlink()
                inside.write_bytes(b"another build")
                self.assertIn("not the build", kraken.problem(t, target))

    def test_the_made_up_cases_say_that_they_are(self):
        """Blocks from games are never in the repository: only the two files native/kraken/test/README.md describes."""
        have = {p.name for p in (ROOT / "native/kraken/test").iterdir()}
        self.assertEqual({n for n in have if ".test" in n}, {"made_blocks.test.xz", "made_lists.test.xz"})

    def test_no_other_decoder_is_left(self):
        for folder in ("native", "Assets/Plugins", "setup/data"):
            self.assertEqual([p.name for p in (ROOT / folder).rglob("*ooz*")], [])
        for source in (ROOT / "Assets/Scripts/_Ours/Player").rglob("*.cs"):
            self.assertIsNone(re.search(r'DllImport\("[^"]*ooz', source.read_text(encoding="utf-8")), source)


if __name__ == "__main__":
    unittest.main()
