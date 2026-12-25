"""sprite_untag --apply / --restore with authored sprite assets."""
import contextlib
import importlib.util
import io
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

SOURCE = Path(__file__).resolve().parents[1] / "stages/sprite_untag.py"
spec = importlib.util.spec_from_file_location("lustre_sprite_untag_tests", SOURCE)
untag = importlib.util.module_from_spec(spec)
spec.loader.exec_module(untag)

SPRITE = (b"%YAML 1.1\n--- !u!213 &21300000\nSprite:\n  m_Name: toy\n  m_AtlasTags:\n  - toy_atlas\n"
          b"  m_RD:\n    serializedVersion: 2\n    texture: {fileID: 2800000, guid: " + b"a" * 32 + b", type: 3}\n")


class SpriteUntagTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        root = Path(self.temp.name)
        self.project, self.backup, self.work = root / "project", root / "backup", root / "work"
        self.asset = self.project / "Assets/Sprites/toy.asset"
        self.asset.parent.mkdir(parents=True)
        self.asset.write_bytes(SPRITE)
        (self.work / "build").mkdir(parents=True)

    def run_stage(self, *args):
        argv = ["sprite_untag.py", "--project", str(self.project), "--backup", str(self.backup), *args]
        with mock.patch.object(sys, "argv", argv), \
             mock.patch.object(untag.paths, "work", side_effect=lambda *parts: str(self.work.joinpath(*parts))), \
             contextlib.redirect_stdout(io.StringIO()):
            return untag.main()

    def test_a_backup_an_interrupted_run_cut_short_is_written_again_before_it_is_recorded(self):
        # A partial copy left without a manifest row must not become the recorded original
        partial = self.backup / "Assets/Sprites/toy.asset"
        partial.parent.mkdir(parents=True)
        partial.write_bytes(SPRITE[:20])
        self.assertEqual(self.run_stage("--apply"), 0)
        self.assertIn(b"m_AtlasTags: []", self.asset.read_bytes())
        self.assertEqual(partial.read_bytes(), SPRITE)
        self.assertFalse(Path(str(partial) + ".tmp").exists())
        self.assertEqual(self.run_stage("--restore"), 0)
        self.assertEqual(self.asset.read_bytes(), SPRITE)

    def test_a_recorded_backup_keeps_the_oldest_original(self):
        self.run_stage("--apply")
        retagged = SPRITE.replace(b"toy_atlas", b"later_atlas")
        self.asset.write_bytes(retagged)
        self.run_stage("--apply")
        self.run_stage("--restore")
        self.assertEqual(self.asset.read_bytes(), SPRITE)


if __name__ == "__main__":
    unittest.main()
