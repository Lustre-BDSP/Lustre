from pathlib import Path
import hashlib
import importlib.util
import tempfile
import unittest
from unittest.mock import patch
import zipfile


STAGE = Path(__file__).resolve().parents[1] / "stages" / "dotween_standard.py"
SPEC = importlib.util.spec_from_file_location("dotween_standard", STAGE)
dotween = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(dotween)


class StandardDotweenTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        settings = self.root / "ProjectSettings"
        settings.mkdir()
        (settings / "ProjectVersion.txt").touch()
        self.archive = self.root / "sample.zip"
        with zipfile.ZipFile(self.archive, "w") as archive:
            for name in dotween.MEMBERS:
                archive.writestr("DOTween/" + name, name.encode())
            archive.writestr("DOTween/Editor/DOTweenEditor.dll", b"not needed")
            archive.writestr("DOTween/DOTweenPro/DOTweenPro.dll", b"do not stage")
        digest = hashlib.sha256(self.archive.read_bytes()).hexdigest()
        pinned = patch.object(dotween, "ARCHIVE_SHA256", digest)
        pinned.start()
        self.addCleanup(pinned.stop)

    def test_only_allowlisted_vendor_bytes_are_installed_and_repeat_is_a_noop(self):
        self.assertEqual(dotween.install(self.root, self.archive), 2 * len(dotween.MEMBERS))
        destination = self.root / dotween.DESTINATION
        for member in dotween.MEMBERS:
            self.assertEqual((destination / member).read_bytes(), member.encode())
        self.assertFalse((destination / "Editor").exists())
        self.assertFalse((destination / "DOTweenPro").exists())
        self.assertEqual(dotween.install(self.root, self.archive), 0)

    def test_bad_archive_and_legacy_checkout_are_rejected_before_publication(self):
        with patch.object(dotween, "ARCHIVE_SHA256", "0" * 64):
            with self.assertRaisesRegex(ValueError, "official"):
                dotween.install(self.root, self.archive)
        self.assertFalse((self.root / dotween.DESTINATION).exists())
        (self.root / "Assets/DOTweenProSources").mkdir(parents=True)
        with self.assertRaisesRegex(ValueError, "fresh checkout"):
            dotween.install(self.root, self.archive)
        self.assertFalse((self.root / dotween.DESTINATION).exists())

    def test_legacy_library_is_rejected_without_opening_it(self):
        stray = self.root / "Assets/Plugins/old-inputs"
        stray.mkdir(parents=True)
        (stray / "DemiLib.dll").touch()
        with self.assertRaisesRegex(ValueError, "legacy DOTween input"):
            dotween.install(self.root, self.archive)
        self.assertFalse((self.root / dotween.DESTINATION).exists())

    def test_conflicting_file_is_not_overwritten_and_no_other_files_are_added(self):
        destination = self.root / dotween.DESTINATION
        destination.mkdir(parents=True)
        readme = destination / "readme.txt"
        readme.write_bytes(b"existing notice")
        with self.assertRaisesRegex(ValueError, "differs"):
            dotween.install(self.root, self.archive)
        self.assertEqual(list(destination.iterdir()), [readme])
        self.assertEqual(readme.read_bytes(), b"existing notice")


if __name__ == "__main__":
    unittest.main()
