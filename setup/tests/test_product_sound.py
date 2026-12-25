"""The player's Wwise libraries (setup/stages/product.py check_sound): Release builds only, with the one effect library the game's banks name."""
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "stages"))
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "lib"))
import product


class Sound(unittest.TestCase):
    def player(self, folder, files):
        for name, data in files.items():
            path = Path(folder) / "Lustre_Data" / "Plugins" / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        return folder

    def test_release_builds_pass(self):
        with tempfile.TemporaryDirectory() as t:
            self.player(t, {"x86_64/AkSoundEngine.dll": b"MZ StartProfilerCapture", "x86_64/AkFlanger.dll": b"MZ"})
            self.assertIsNone(product.sound_problem(t, "win64"))
        with tempfile.TemporaryDirectory() as t:
            self.player(t, {"libAkSoundEngine.so": b"ELF", "libAkFlanger.so": b"ELF"})
            self.assertIsNone(product.sound_problem(t, "linux64"))

    def test_the_mac_app(self):
        with tempfile.TemporaryDirectory() as t:
            app = Path(t) / "Lustre.app" / "Contents" / "PlugIns"
            app.mkdir(parents=True)
            self.assertIn("no sound library", product.sound_problem(t, "macos"))
            (app / "libAkSoundEngine.dylib").write_bytes(b"CSharp_AkCommunicationSettings_uCommandPort_get")
            self.assertIsNone(product.sound_problem(t, "macos"))
            (app / "libLustreSound.dylib").write_bytes(b".." + product.SOUND_LISTENS[0])
            self.assertIn("network ports", product.sound_problem(t, "macos"))

    def test_a_build_that_listens_is_refused(self):
        for mark in product.SOUND_LISTENS:
            with tempfile.TemporaryDirectory() as t:
                self.player(t, {"x86_64/AkSoundEngine.dll": b"MZ.." + mark, "x86_64/AkFlanger.dll": b"MZ"})
                self.assertIn("network ports", product.sound_problem(t, "win64"))

    def test_a_missing_library_is_named(self):
        with tempfile.TemporaryDirectory() as t:
            self.player(t, {"x86_64/AkSoundEngine.dll": b"MZ"})
            self.assertIn("AkFlanger.dll", product.sound_problem(t, "win64"))
            (Path(t) / "Lustre.exe").write_bytes(b"MZ")
            with self.assertRaises(SystemExit):
                product.check_sound(t)


if __name__ == "__main__":
    unittest.main()
