from io import BytesIO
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

    def test_a_missing_archive_is_named_and_never_fetched_unasked(self):
        with patch.object(dotween, "standard_archive", return_value=self.root / "no-copy.zip"), patch.object(dotween, "urlopen") as request:
            with self.assertRaisesRegex(ValueError, "--download-dotween"):
                dotween.local_archive(None, self.root)
        request.assert_not_called()
        self.assertFalse((self.root / "downloads").exists())

    def test_an_asked_for_zip_is_downloaded_once_and_verified_before_caching(self):
        default = self.root / "no-copy.zip"
        with patch.object(dotween, "standard_archive", return_value=default), \
                patch.object(dotween, "urlopen", return_value=BytesIO(self.archive.read_bytes())) as request:
            cached = dotween.local_archive(None, self.root, download=True)
            self.assertEqual(cached.read_bytes(), self.archive.read_bytes())
            self.assertEqual(dotween.local_archive(None, self.root), cached)
            request.assert_called_once_with(dotween.ARCHIVE_URL, timeout=60)

    def test_incorrect_download_is_not_cached(self):
        with patch.object(dotween, "standard_archive", return_value=self.root / "no-copy.zip"), \
                patch.object(dotween, "urlopen", return_value=BytesIO(b"wrong ZIP")):
            with self.assertRaisesRegex(ValueError, "official"):
                dotween.local_archive(None, self.root, download=True)
        self.assertFalse((self.root / "downloads").exists())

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
        with self.assertRaisesRegex(ValueError, "a file of DOTween Pro"):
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
