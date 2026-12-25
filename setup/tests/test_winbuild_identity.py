"""winbuild_plan's layered copies and case-twin renames never take over another asset's identity (authored files)."""
import contextlib
import importlib.util
import io
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

SOURCE = Path(__file__).resolve().parents[1] / "stages/winbuild_plan.py"
spec = importlib.util.spec_from_file_location("lustre_winbuild_identity_tests", SOURCE)
plan = importlib.util.module_from_spec(spec)
spec.loader.exec_module(plan)


def meta(guid):
    return "fileFormatVersion: 2\nguid: %s\nNativeFormatImporter:\n  mainObjectFileID: 2100000\n" % guid


class WinbuildIdentityTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.project = Path(self.temp.name)
        patcher = mock.patch.object(plan, "PROJ", str(self.project))
        patcher.start()
        self.addCleanup(patcher.stop)
        (self.project / "Assets").mkdir()

    def write(self, rel, text):
        path = self.project / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)
        return path

    def test_duplicate_copies_and_repairs_its_own_copy(self):
        self.write("Assets/foo.mat", "material")
        self.write("Assets/foo.mat.meta", meta("1" * 32))
        dup = plan.duplicate_for("Assets/foo.mat", "b")
        self.assertEqual(dup, "Assets/foo__b.mat")
        first = plan.meta_guid(str(self.project / dup))
        self.assertNotEqual(first, "1" * 32)
        self.write(dup + ".meta", meta("2" * 32))                    # Unity's own .meta for the copy: repaired
        plan.duplicate_for("Assets/foo.mat", "b")
        self.assertEqual(plan.meta_guid(str(self.project / dup)), first)

    def test_an_unrelated_asset_at_the_copys_path_is_never_taken_over(self):
        # An exported Assets/foo__b.mat of its own (other bytes, other GUID) keeps its identity
        self.write("Assets/foo.mat", "material")
        self.write("Assets/foo.mat.meta", meta("1" * 32))
        self.write("Assets/foo__b.mat", "another material")
        self.write("Assets/foo__b.mat.meta", meta("3" * 32))
        with contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit) as stop:
            plan.duplicate_for("Assets/foo.mat", "b")
        self.assertIn("another asset", str(stop.exception))
        self.assertEqual((self.project / "Assets/foo__b.mat").read_text(), "another material")
        self.assertEqual(plan.meta_guid(str(self.project / "Assets/foo__b.mat")), "3" * 32)

    def test_case_twin_reuses_only_its_own_earlier_rename(self):
        (self.project / "case").touch()
        if (self.project / "CASE").exists():
            self.skipTest("this disk cannot hold two names that differ in case only")
        # bag__case3.mat has the same bytes but another GUID - an independent asset, left alone
        self.write("Assets/Bag.mat", "game bag")
        self.write("Assets/Bag.mat.meta", meta("a" * 32))
        self.write("Assets/bag.mat", "mod bag")
        self.write("Assets/bag.mat.meta", meta("b" * 32))
        self.write("Assets/bag__case2.mat", "something else")
        self.write("Assets/bag__case3.mat", "mod bag")
        self.write("Assets/bag__case3.mat.meta", meta("c" * 32))
        renamed = plan.fix_case_twins()
        self.assertEqual(len(renamed), 1)
        self.assertEqual(plan.meta_guid(str(self.project / "Assets/bag__case3.mat")), "c" * 32)
        target = self.project / renamed[0]
        self.assertNotIn(target.name, ("bag__case2.mat", "bag__case3.mat"))
        self.assertEqual(plan.meta_guid(str(target)), "b" * 32)
        # the same rename put back by a later export: its earlier rename (same bytes and GUID) is the one reused
        self.write("Assets/bag.mat", "mod bag")
        self.write("Assets/bag.mat.meta", meta("b" * 32))
        self.assertEqual(plan.fix_case_twins(), renamed)
        self.assertEqual(plan.meta_guid(str(self.project / "Assets/bag__case3.mat")), "c" * 32)


if __name__ == "__main__":
    unittest.main()
