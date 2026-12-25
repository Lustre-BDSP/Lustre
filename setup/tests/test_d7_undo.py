"""d7_build --undo with authored files: an undone conversion leaves no record a later --apply could act on."""
import contextlib
import importlib.util
import io
import json
import os
from pathlib import Path
import sys
import tempfile
import types
import unittest
from unittest import mock

SOURCE = Path(__file__).resolve().parents[1] / "stages/d7_build.py"
sys.path.insert(0, str(SOURCE.parents[1] / "lib"))
import paths  # noqa: E402
spec = importlib.util.spec_from_file_location("lustre_d7_build_undo_tests", SOURCE)
d7 = importlib.util.module_from_spec(spec)
# (UnityPy only for the texture reads; the dump only for conversions: neither is needed by --undo)
with mock.patch.dict(sys.modules, {"UnityPy": types.ModuleType("UnityPy")}), mock.patch.object(paths, "data_path", return_value=""):
    spec.loader.exec_module(d7)


class D7UndoTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        root = Path(self.temp.name)
        self.assets, self.aside, self.manifest = root / "Assets", root / "aside", root / "d7_manifest.jsonl"
        for name, value in (("ASSETS", self.assets), ("ASIDE", self.aside), ("MANIFEST", self.manifest)):
            patcher = mock.patch.object(d7, name, str(value))
            patcher.start()
            self.addCleanup(patcher.stop)
        work = mock.patch.object(d7.paths, "work", side_effect=lambda *parts: str(root.joinpath("work", *parts)))
        work.start()
        self.addCleanup(work.stop)

    def write(self, path, text):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)

    def test_undone_conversion_leaves_no_pending_record_for_a_later_apply(self):
        # A converted texture (pending, then done), undone; afterwards an unrelated asset takes the name
        self.write(self.aside / "t/a.png", "png")
        self.write(self.aside / "t/a.png.meta", "png meta")
        self.write(self.assets / "t/a.asset", "converted")
        self.write(self.assets / "t/a.asset.meta", "converted meta")
        self.write(self.assets / "t/b.png", "other png")
        rows = [{"png": "t/a.png", "asset": "t/a.asset", "state": "pending"},
                {"png": "t/a.png", "asset": "t/a.asset", "state": "done"},
                {"png": "t/b.png", "state": "error", "reason": "authored"}]
        self.manifest.write_text("".join(json.dumps(r) + "\n" for r in rows))
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(d7.undo(), 0)
        self.assertEqual((self.assets / "t/a.png").read_text(), "png")
        self.assertFalse((self.assets / "t/a.asset").exists())
        left = [json.loads(line) for line in self.manifest.read_text().splitlines()]
        self.assertEqual(left, [rows[2]])                         # every record of the restored PNG gone, others kept
        self.write(self.assets / "t/a.asset", "unrelated asset made later")
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(d7.recover(str(self.manifest), str(self.aside)), 0)
        self.assertEqual((self.assets / "t/a.asset").read_text(), "unrelated asset made later")


if __name__ == "__main__":
    unittest.main()
