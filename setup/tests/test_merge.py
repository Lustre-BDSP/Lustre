"""setup/stages/merge.py: the export never overwrites the project, except that the project's own folder .meta wins."""
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "stages"))
import merge  # noqa: E402

FOLDER = "fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\n"


class MergePlanTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(tempfile.mkdtemp())
        self.src, self.dst = self.root / "export", self.root / "Assets"
        for path, text in {"export/StreamingAssets.meta": FOLDER % ("9" * 32), "export/StreamingAssets/Audio.meta": FOLDER % ("1" * 32),
                           "export/chara.meta": FOLDER % ("2" * 32), "export/Scripts.meta": FOLDER % ("3" * 32),
                           "Assets/StreamingAssets.meta": FOLDER % ("a" * 32), "Assets/StreamingAssets/AK.meta": FOLDER % ("b" * 32)}.items():
            (self.root / path).parent.mkdir(parents=True, exist_ok=True)
            (self.root / path).write_text(text)
        (self.src / "chara").mkdir()

    def test_the_projects_folder_meta_wins_and_everything_else_moves(self):
        moves, clashes = merge.plan(str(self.src), str(self.dst))
        self.assertEqual(clashes, [])
        self.assertEqual(sorted(Path(d).relative_to(self.dst).as_posix() for _s, d in moves),
                         ["StreamingAssets/Audio.meta", "chara", "chara.meta"])

    def test_any_other_clash_stops_the_stage(self):
        (self.dst / "chara.meta").write_text("fileFormatVersion: 2\nguid: " + "c" * 32 + "\nNativeFormatImporter:\n")
        (self.dst / "StreamingAssets/Audio.meta").write_text(FOLDER % ("d" * 32))
        moves, clashes = merge.plan(str(self.src), str(self.dst))
        self.assertEqual(sorted(Path(c).relative_to(self.dst).as_posix() for c in clashes), ["StreamingAssets/Audio.meta", "chara.meta"])


if __name__ == "__main__":
    unittest.main()
