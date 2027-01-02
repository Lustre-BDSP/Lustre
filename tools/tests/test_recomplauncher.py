"""recomplauncher.json names what is there: its programs, arguments, settings and folders are the ones the player and the packages have."""
import json
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]
PLAYER = ROOT / "Assets/Scripts/_Ours"


class RecompLauncherFile(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.file = json.loads((ROOT / "recomplauncher.json").read_text(encoding="utf-8"))
        cls.flags = set(re.findall(r'^\s*\{ "(--[a-z-]+)", "', (PLAYER / "Player/PcPlatform/PcArgs.cs").read_text(encoding="utf-8"), re.MULTILINE))
        cls.code = "\n".join(p.read_text(encoding="utf-8") for p in PLAYER.glob("**/PcPlatform/*.cs"))

    def test_every_argument_is_one_the_player_knows(self):
        given = list(self.file["prepare"]["args"])
        for game in self.file["games"]:
            given += game["args"]
        for setting in self.file["settings"]:
            for choice in setting["choices"]:
                given += choice.get("args", [])
        for argument in given:
            self.assertIn(argument.split("=")[0], self.flags | {"-batchmode", "-nographics"})       # (the last two are Unity's)

    def test_every_setting_is_read_from_the_settings_file(self):
        for setting in self.file["settings"]:
            for choice in setting["choices"]:
                for key, value in choice.get("set", {}).items():
                    self.assertRegex(self.code, r'(PcSettingsIni\.Get\("%s"\)|StartsWith\("%s=")' % (key, key))
                    self.assertTrue(value.replace(".", "").isdigit() or '"%s"' % value in self.code, value)
                    self.assertIn(key, setting["defaults"])

    def test_play_opens_the_game_the_last_game_or_the_start_menu(self):
        choices = next(s for s in self.file["settings"] if s["id"] == "start")["choices"]
        self.assertEqual([c["args"] for c in choices], [[], ["--last-game"], ["--start-menu"]])        # (the first is the launcher's default)

    def test_inputs_belong_to_the_games(self):
        ids = [i["id"] for i in self.file["inputs"]]
        self.assertEqual([game["inputs"] for game in self.file["games"]], [[i] for i in ids])
        for i in ids:
            self.assertIn("--dump-%s={input:%s}" % (i, i), self.file["prepare"]["args"])
        self.assertIn("--ready-file=" + self.file["prepare"]["done"][0], self.file["prepare"]["args"])

    def test_programs_are_the_ones_the_packages_have(self):
        release = (ROOT / "setup/stages/release.py").read_text(encoding="utf-8")
        targets = (ROOT / "setup/lib/targets.py").read_text(encoding="utf-8")
        for step in ("prepare", "start"):
            image, linux, windows, mac = self.file[step]["program"]
            self.assertTrue(image.endswith(".AppImage"))
            self.assertIn('LAUNCH = "%s" if TARGET == "linux64" else "%s"' % (linux, windows), release)
            self.assertIn('APP = "%s"' % mac, targets)


if __name__ == "__main__":
    unittest.main()
