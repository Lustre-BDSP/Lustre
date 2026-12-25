"""setup/lib/sdl3.py and its use: Windows packages carry the pinned SDL3 and its licence, Linux ones none."""
import hashlib
import importlib.util
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

SETUP = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SETUP / "lib"))
import sdl3  # noqa: E402

spec = importlib.util.spec_from_file_location("product_under_sdl3_test", SETUP / "stages/product.py")
product = importlib.util.module_from_spec(spec)
spec.loader.exec_module(product)


class Sdl3Tests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.player = Path(temp.name)
        (self.player / "Lustre.exe").write_bytes(b"")
        self.library = self.player / "Lustre_Data/Plugins/x86_64/SDL3.dll"
        self.library.parent.mkdir(parents=True)

    def refused(self, **options):
        with self.assertRaises(SystemExit) as e:
            product.check_pads(str(self.player), **options)
        return str(e.exception)

    def test_the_committed_library_is_the_pinned_one(self):
        data = json.loads((SETUP / "data/sdl3.json").read_text(encoding="utf-8"))
        entry = data["files"]["win64"]
        library = SETUP.parent / entry["path"]
        self.assertEqual(hashlib.sha256(library.read_bytes()).hexdigest(), entry["sha256"])
        meta = Path(str(library) + ".meta").read_text(encoding="utf-8")
        self.assertIn("Win64:\n      enabled: 1", meta)             # (Unity puts it into Windows players only)
        self.assertNotIn("Linux64", meta)
        self.assertTrue((SETUP.parent / "docs/licenses" / sdl3.LICENCE).is_file())
        for archive in data["archives"].values():
            self.assertIn(data["version"], archive["name"])
            self.assertEqual(len(archive["sha256"]), 64)

    def test_a_windows_player_needs_the_pinned_library_once(self):
        self.assertIn("no SDL3.dll", self.refused())
        self.library.write_bytes(b"another build")
        self.assertIn("not the pinned SDL3", self.refused())
        with mock.patch.object(sdl3, "pin", lambda target: hashlib.sha256(b"another build").hexdigest()):
            product.check_pads(str(self.player))
            self.assertIn(sdl3.LICENCE, self.refused(licence=True))
            (self.player / "licenses").mkdir()
            (self.player / "licenses" / sdl3.LICENCE).write_text("zlib")
            product.check_pads(str(self.player), licence=True)
            (self.player / "SDL3.dll").write_bytes(b"another build")
            self.assertIn("more than one", self.refused())

    def test_a_linux_player_uses_the_systems(self):
        (self.player / "Lustre.exe").unlink()
        product.check_pads(str(self.player), licence=True)


if __name__ == "__main__":
    unittest.main()
