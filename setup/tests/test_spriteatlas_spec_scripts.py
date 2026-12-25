"""spriteatlas_spec's script-class index, without Unity or game data: a generated-first setup's game scripts are only in the export."""
import importlib.util
from pathlib import Path
import sys
import tempfile
import unittest

SOURCE = Path(__file__).resolve().parents[1] / "stages/spriteatlas_spec.py"
sys.path.insert(0, str(SOURCE.parents[1] / "lib"))
spec = importlib.util.spec_from_file_location("spriteatlas_spec_fixture", SOURCE)
stage = importlib.util.module_from_spec(spec)
spec.loader.exec_module(stage)


def script(folder, name, guid):
    folder.mkdir(parents=True, exist_ok=True)
    (folder / (name + ".cs")).write_text("// stub\n")
    (folder / (name + ".cs.meta")).write_text("fileFormatVersion: 2\nguid: %s\n" % guid)


class ScriptClassIndexTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name); self.project = self.root / "project"; self.export = self.root / "export/Scripts"
        (self.project / "Assets").mkdir(parents=True)

    def test_export_scripts_name_the_game_classes(self):
        script(self.export / "Assembly-CSharp/Dpr/DigFossil", "DigDepositViewManager", "c" * 32)
        script(self.export / "Assembly-CSharp/Dpr/DigFossil", "DigBuildupViewManager", "b" * 32)
        index = stage.index_script_classes(str(self.project), str(self.export))
        self.assertEqual(index["c" * 32], "DigDepositViewManager")
        self.assertEqual(index["b" * 32], "DigBuildupViewManager")

    def test_the_project_own_script_wins(self):
        script(self.project / "Assets/Scripts", "Ours", "a" * 32)
        script(self.export / "Assembly-CSharp", "Theirs", "a" * 32)
        self.assertEqual(stage.index_script_classes(str(self.project), str(self.export))["a" * 32], "Ours")

    def test_no_export_folder(self):
        script(self.project / "Assets/Scripts", "Ours", "a" * 32)
        self.assertEqual(stage.index_script_classes(str(self.project), str(self.root / "missing")), {"a" * 32: "Ours"})
        self.assertEqual(stage.index_script_classes(str(self.project), None), {"a" * 32: "Ours"})


if __name__ == "__main__":
    unittest.main()
