"""setup/stages/wwise.py: what of the Launcher's integration is copied, and the .meta files it writes with this project's GUIDs."""
import hashlib
from pathlib import Path
import struct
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

    def test_desktop_setup_requires_the_editor_and_target_but_not_unrelated_platforms(self):
        windows = "Deployment/Plugins/Windows/x86_64/Release/AkSoundEngine.dll"
        linux = "Deployment/API/Generated/Linux/AkSoundEngine_Linux.cs"
        mac = "Deployment/API/Generated/Mac/AkSoundEngine_Mac.cs"
        common = "Deployment/API/Generated/Common/AkSoundEngine.cs"
        needed = wwise.needs_integration_file
        self.assertTrue(needed(common, "win64", "win32"))
        self.assertTrue(needed(windows, "win64", "win32"))
        self.assertFalse(needed(linux, "win64", "win32"))
        self.assertTrue(needed(windows, "linux64", "win32"))
        self.assertTrue(needed(linux, "linux64", "win32"))
        self.assertFalse(needed(mac, "linux64", "win32"))
        self.assertTrue(needed(linux, "linux64", "linux"))
        self.assertFalse(needed(windows, "linux64", "linux"))
        self.assertTrue(needed("Deployment/API/Generated/Android/AkSoundEngine_Android.cs", "android", "win32"))

    def test_android_check_only_needs_windows_sdk_on_windows(self):
        with tempfile.TemporaryDirectory() as folder:
            deployment = Path(folder) / "Deployment"
            for part in ("Generated", "Handwritten"):
                api = deployment / "API" / part / "Android"
                api.mkdir(parents=True)
                (api / "Fixture.cs").touch()
            elf = bytearray(120)
            elf[:6] = b"\x7fELF\x02\x01"
            struct.pack_into("<H", elf, 18, 183)
            struct.pack_into("<Q", elf, 32, 64)
            struct.pack_into("<HH", elf, 54, 56, 1)
            struct.pack_into("<I", elf, 64, 1)
            struct.pack_into("<Q", elf, 112, 16384)
            for relative in ("Release/libAkSoundEngine.so", "DSP/libAkFlanger.so"):
                plugin = deployment / "Plugins/Android/arm64-v8a" / relative
                plugin.parent.mkdir(parents=True)
                plugin.write_bytes(elf)
            version = "Unity Integration Bundle: 2019.2.5.1831"
            wwise.check_android(folder, version, windows_host=False)
            with self.assertRaisesRegex(SystemExit, r"Generated[/\\]Windows"):
                wwise.check_android(folder, version, windows_host=True)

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
