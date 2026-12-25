"""setup/stages/wwise.py: what of the Launcher's integration is copied, and the .meta files it writes with this project's GUIDs."""
import hashlib
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "stages"))
import wwise  # noqa: E402


class WwiseMetaTests(unittest.TestCase):
    def test_wanted_leaves_out_what_the_game_does_not_ship(self):
        for rel in ("Deployment/Components/AkInitializer.cs", "Deployment/Plugins/Linux/x86_64/DSP/libAkSoundEngine.so",
                    "Deployment/Plugins/Windows/x86_64/DSP/AkMeterFX.dll"):
            self.assertTrue(wwise.wanted(rel), rel)
        for rel in ("ScriptableObjects", "ScriptableObjects/WwiseSettings.asset", "Editor/ProjectData", "LauncherInfo.json",
                    "Deployment/Plugins/Android", "Deployment/Plugins/Linux/x86", "Deployment/Plugins/Linux/x86/Profile/a.so",
                    "Deployment/Plugins/Windows/x86_64/Profile/AkSoundEngine.pdb",
                    "Deployment/Plugins/Linux/x86_64/DSP/libResonanceAudio.so", "Deployment/Plugins/Windows/x86_64/DSP/ASIO.dll"):
            self.assertFalse(wwise.wanted(rel), rel)

    def test_meta_guid_is_the_product_rule_and_an_existing_meta_is_kept(self):
        with tempfile.TemporaryDirectory() as folder:
            src, dst = Path(folder, "launcher"), Path(folder, "Wwise")
            (src / "Deployment").mkdir(parents=True)
            (src / "Deployment/A.cs.meta").write_text("fileFormatVersion: 2\nguid: " + "1" * 32 + "\nMonoImporter:\n  x: 1\n")
            dst.mkdir()
            self.assertEqual(wwise.write_meta(str(src), str(dst), "Deployment/A.cs", False), 1)
            guid = hashlib.md5(b"lustre-product:Assets/Wwise/Deployment/A.cs.meta").hexdigest()
            self.assertEqual((dst / "Deployment/A.cs.meta").read_text(),
                             "fileFormatVersion: 2\nguid: " + guid + "\nMonoImporter:\n  x: 1\n")      # the Launcher's settings kept
            self.assertEqual(wwise.write_meta(str(src), str(dst), "Deployment", True), 1)            # no Launcher meta: a folder's
            self.assertIn("folderAsset: yes", (dst / "Deployment.meta").read_text())
            (dst / "Deployment/A.cs.meta").write_text("ours")
            self.assertEqual(wwise.write_meta(str(src), str(dst), "Deployment/A.cs", False), 0)
            self.assertEqual((dst / "Deployment/A.cs.meta").read_text(), "ours")


if __name__ == "__main__":
    unittest.main()
